using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>A snapshot of a plugin loaded by BepInEx.</summary>
    public sealed class ModInfo
    {
        public string Id { get; }
        public string Name { get; }
        public Version Version { get; }
        public string Author { get; }
        public string Description { get; }
        public int LoadOrder { get; }
        public bool UsesApi { get; }
        public string[] Dependencies { get; }
        public string[] Issues { get; }

        internal ModInfo(PluginInfo source, Dictionary<string, int> order)
        {
            Id = source.Metadata.GUID;
            Name = source.Metadata.Name;
            Version = source.Metadata.Version;
            LoadOrder = order.TryGetValue(Id, out var position) ? position : -1;
            var owner = Mods.Find(Id);
            var assembly = source.Instance == null ? null : source.Instance.GetType().Assembly;
            Author = owner?.Author;
            Description = owner?.Description;
            UsesApi = owner != null || Id == Plugin.PluginId;
            if (assembly != null)
            {
                if (string.IsNullOrEmpty(Author))
                    Author = Attribute.GetCustomAttribute(assembly, typeof(AssemblyCompanyAttribute))
                        is AssemblyCompanyAttribute company ? company.Company : "";
                if (string.IsNullOrEmpty(Description))
                    Description = Attribute.GetCustomAttribute(assembly, typeof(AssemblyDescriptionAttribute))
                        is AssemblyDescriptionAttribute description ? description.Description : "";
                foreach (var reference in assembly.GetReferencedAssemblies())
                    if (reference.Name == typeof(Api).Assembly.GetName().Name) UsesApi = true;
            }

            var dependencies = new List<string>();
            var issues = new List<string>();
            if (source.Instance == null) issues.Add("Plugin instance unavailable");
            foreach (var dep in source.Dependencies)
            {
                string id = dep.DependencyGUID;
                bool optional = (dep.Flags & BepInDependency.DependencyFlags.HardDependency) == 0;
                string status = "OK";
                if (!Chainloader.PluginInfos.TryGetValue(id, out var loaded)) status = "missing";
                else if (loaded.Metadata.Version < dep.MinimumVersion) status = "needs " + dep.MinimumVersion;
                else if (order.TryGetValue(id, out var other) && LoadOrder >= 0 && other >= LoadOrder)
                    status = "loaded too late";
                dependencies.Add(id + " " + status + (optional ? " (optional)" : ""));
                if (status != "OK" && !optional) issues.Add(id + " " + status);
            }
            foreach (var conflict in source.Incompatibilities)
                if (Chainloader.PluginInfos.ContainsKey(conflict.IncompatibilityGUID))
                    issues.Add("Conflicts with " + conflict.IncompatibilityGUID);
            Dependencies = dependencies.ToArray();
            Issues = issues.ToArray();
        }
    }

    public static class ModDiagnostics
    {
        /// <summary>Uses component order on the loader object, not dictionary enumeration order.</summary>
        public static ModInfo[] Plugins()
        {
            GameThread.Require();
            var order = new Dictionary<string, int>();
            var components = Chainloader.ManagerObject.GetComponents<BaseUnityPlugin>();
            for (int i = 0; i < components.Length; i++)
                if (components[i] != null) order[components[i].Info.Metadata.GUID] = i + 1;
            var results = new List<ModInfo>();
            foreach (var info in Chainloader.PluginInfos.Values)
                results.Add(new ModInfo(info, order));
            results.Sort((a, b) => a.LoadOrder.CompareTo(b.LoadOrder));
            return results.ToArray();
        }

        public static string[] LoaderErrors
        {
            get
            {
                var errors = new List<string>(Chainloader.DependencyErrors);
                errors.AddRange(FailureLog.Errors());
                return errors.ToArray();
            }
        }

        public static string[] PatchOwners(MethodBase method)
        {
            if (method == null) throw new ArgumentNullException(nameof(method));
            var info = Harmony.GetPatchInfo(method);
            return info == null ? new string[0] : new List<string>(info.Owners).ToArray();
        }

        /// <summary>Report shared targets for investigation. Multiple patches can work together.</summary>
        public static string[] SharedTargets()
        {
            var shared = new List<string>();
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                var owners = PatchOwners(method);
                if (owners.Length > 1)
                    shared.Add(method.DeclaringType + "." + method.Name + " — " + string.Join(", ", owners));
            }
            return shared.ToArray();
        }

        public static string Report()
        {
            var report = new StringBuilder();
            report.AppendLine("Duskers " + Api.GameVersion + " / DuskersAPI " + Api.Version);
            report.AppendLine("Load profile " + (ModProfiles.Available ? ModProfiles.Current ?? "all installed" : "patcher unavailable"));
            if (ModProfiles.Warning != null) report.AppendLine(ModProfiles.Warning);
            report.AppendLine("Features " + string.Join(", ", Api.Features));
            foreach (var plugin in Plugins())
            {
                report.AppendLine(plugin.LoadOrder + " " + plugin.Id + " " + plugin.Version +
                    (plugin.UsesApi ? "" : " (independent)"));
                foreach (string dependency in plugin.Dependencies) report.AppendLine("  " + dependency);
                foreach (string issue in plugin.Issues) report.AppendLine("  " + issue);
                var owner = Mods.Find(plugin.Id);
                if (owner != null)
                {
                    report.AppendLine("  Registrations " + owner.RegistrationCount + ", callbacks " + owner.Calls +
                        ", errors " + owner.Errors + ", measured ms " + owner.HandlerMilliseconds.ToString("F3"));
                    foreach (string id in owner.RegisteredContent) report.AppendLine("  Content " + id);
                    foreach (string name in owner.Subscriptions) report.AppendLine("  Listener " + name);
                }
            }
            foreach (string target in SharedTargets()) report.AppendLine("Shared patch " + target);
            foreach (string error in LoaderErrors) report.AppendLine(error);
            foreach (string error in Api.Errors) report.AppendLine(error);
            foreach (string entry in Api.RecentEvents) report.AppendLine(entry);
            return report.ToString();
        }
    }

    public sealed partial class ModContext
    {
        /// <summary>Apply one Harmony patch class. Disposal only removes patches created by this call.</summary>
        public IDisposable Patch(Type patchClass)
        {
            Check();
            if (patchClass == null) throw new ArgumentNullException(nameof(patchClass));
            var patcher = new Harmony(Id + ".patch." + Guid.NewGuid().ToString("N"));
            try { patcher.PatchAll(patchClass); }
            catch
            {
                patcher.UnpatchSelf();
                throw;
            }
            return OnDispose(patcher.UnpatchSelf);
        }
    }
}
