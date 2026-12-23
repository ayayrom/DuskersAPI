using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using Discovery = System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<BepInEx.PluginInfo>>;

namespace DuskersAPI.Profiles
{
    /// <summary>Runs before plugin Awake. Only the in-memory loader entry point changes.</summary>
    public static class ProfilePatcher
    {
        private static readonly ManualLogSource log = Logger.CreateLogSource("DuskersAPI profiles");

        public static IEnumerable<string> TargetDLLs => new[] { "UnityEngine.dll" };

        // Do not compile Chainloader.Start in a preloader finalizer. Unity 5's native
        // bindings are not registered yet. Wait until Chainloader.Initialize returns.
        public static void Patch(Mono.Cecil.AssemblyDefinition assembly)
        {
            var module = assembly.MainModule;
            foreach (var type in module.Types)
            foreach (var method in type.Methods)
            {
                if (!method.HasBody) continue;
                foreach (var instruction in method.Body.Instructions)
                {
                    if (!(instruction.Operand is Mono.Cecil.MethodReference call) ||
                        call.DeclaringType.FullName != "BepInEx.Bootstrap.Chainloader" || call.Name != "Start") continue;
                    var hook = module.ImportReference(typeof(ProfilePatcher).GetMethod(nameof(Install)));
                    var il = method.Body.GetILProcessor();
                    il.InsertBefore(instruction, il.Create(Mono.Cecil.Cil.OpCodes.Call, hook));
                    return;
                }
            }
            Warn("No BepInEx entry point in UnityEngine.dll. Using normal plugin discovery.");
        }

        public static void Install()
        {
            try
            {
                new Harmony(LoadProfileStore.ApiId + ".profiles").Patch(
                    AccessTools.Method(typeof(Chainloader), nameof(Chainloader.Start)),
                    transpiler: new HarmonyMethod(typeof(ProfilePatcher), nameof(InsertFilter)));
            }
            catch (Exception error) { Warn("Using normal plugin discovery. " + error.Message); }
        }

        private static IEnumerable<CodeInstruction> InsertFilter(IEnumerable<CodeInstruction> instructions)
        {
            // Insert after the discovery call returns. Filtering ToPluginInfo would miss
            // cached entries and could poison the cache used by later profiles.
            int matches = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode != OpCodes.Call || !(instruction.operand is MethodInfo method) ||
                    method.DeclaringType != typeof(TypeLoader) || method.Name != "FindPluginTypes" ||
                    method.ReturnType != typeof(Discovery)) continue;
                matches++;
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ProfilePatcher), nameof(Filter)));
            }
            if (matches != 1) throw new NotSupportedException("Unknown BepInEx 5 discovery method.");
        }

        private static bool Applies(PluginInfo plugin)
        {
            bool restricted = false;
            foreach (var process in plugin.Processes)
            {
                restricted = true;
                if (string.Equals(process.ProcessName.Replace(".exe", ""), Paths.ProcessName,
                    StringComparison.InvariantCultureIgnoreCase)) return true;
            }
            return !restricted;
        }

        private static void Warn(string message)
        {
            AppDomain.CurrentDomain.SetData(LoadProfileStore.WarningKey, message);
            log.LogWarning(message);
        }

        private static Discovery Filter(Discovery discovered)
        {
            try
            {
                var latest = new Dictionary<string, PluginInfo>(StringComparer.Ordinal);
                foreach (var assembly in discovered.Values)
                    foreach (var plugin in assembly)
                    {
                        if (!Applies(plugin)) continue;
                        string id = plugin.Metadata.GUID;
                        if (!latest.TryGetValue(id, out var other) || plugin.Metadata.Version > other.Metadata.Version)
                            latest[id] = plugin;
                    }
                // A leftover patcher must have no effect if the user removes the API.
                if (!latest.ContainsKey(LoadProfileStore.ApiId)) return discovered;
                var required = new Dictionary<string, string[]>(StringComparer.Ordinal);
                foreach (var entry in latest)
                {
                    var dependencies = new List<string>();
                    foreach (var dependency in entry.Value.Dependencies)
                        if ((dependency.Flags & BepInDependency.DependencyFlags.HardDependency) != 0)
                            dependencies.Add(dependency.DependencyGUID);
                    required[entry.Key] = dependencies.ToArray();
                }
                AppDomain.CurrentDomain.SetData(LoadProfileStore.CatalogKey, required);
                var store = new LoadProfileStore(Paths.ConfigPath);
                string name = store.Selected();
                if (name == null) return discovered;
                var enabled = new HashSet<string>(LoadProfileStore.Resolve(store.Read(name), required), StringComparer.Ordinal);
                var missing = new List<string>();
                foreach (var id in enabled)
                    if (!required.ContainsKey(id)) missing.Add(id);
                var result = new Discovery(discovered.Comparer);
                foreach (var assembly in discovered)
                {
                    var keep = assembly.Value.FindAll(plugin => enabled.Contains(plugin.Metadata.GUID));
                    if (keep.Count != 0) result.Add(assembly.Key, keep);
                }
                if (missing.Count != 0) Warn("Missing from " + name + ": " + string.Join(", ", missing.ToArray()));
                AppDomain.CurrentDomain.SetData(LoadProfileStore.ActiveKey, name);
                log.LogInfo("Using load profile " + name + ". BepInEx will check versions and dependencies.");
                return result;
            }
            catch (Exception error)
            {
                Warn("Could not apply load profile. Using all installed plugins. " + error.Message);
                return discovered;
            }
        }
    }
}
