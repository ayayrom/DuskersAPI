using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using BepInEx.Configuration;

namespace DuskersAPI
{
    /// <summary>Read and edit settings declared by a loaded BepInEx plugin.</summary>
    public static class ModSettings
    {
        private static readonly HashSet<string> changed = new HashSet<string>(StringComparer.Ordinal);

        public static bool Changed(string pluginId) => changed.Contains(pluginId);

        public static ConfigEntryBase[] Entries(string pluginId)
        {
            GameThread.Require();
            if (!Chainloader.PluginInfos.TryGetValue(pluginId, out var plugin) || plugin.Instance == null)
                return new ConfigEntryBase[0];
            var file = plugin.Instance.Config;
            var result = new List<ConfigEntryBase>();
            foreach (var key in file.Keys) result.Add(file[key]);
            result.Sort((a, b) =>
            {
                int order = string.CompareOrdinal(a.Definition.Section, b.Definition.Section);
                return order != 0 ? order : string.CompareOrdinal(a.Definition.Key, b.Definition.Key);
            });
            return result.ToArray();
        }

        public static ActionResult Set(string pluginId, ConfigEntryBase entry, string value)
        {
            return GameActions.Run("settings.set", entry, () =>
            {
                if (entry == null || value == null || Array.IndexOf(Entries(pluginId), entry) < 0)
                    return ActionResult.Reject("Unknown setting or owner.");
                object parsed;
                try { parsed = TomlTypeConverter.ConvertToValue(value, entry.SettingType); }
                catch (Exception error) { return ActionResult.Reject(error.Message); }
                var limits = entry.Description.AcceptableValues;
                if (limits != null && !limits.IsValid(parsed))
                    return ActionResult.Reject(limits.ToDescriptionString());
                if (entry.SettingType.IsEnum && !Enum.IsDefined(entry.SettingType, parsed) &&
                    !entry.SettingType.IsDefined(typeof(FlagsAttribute), false))
                    return ActionResult.Reject("Choose one of " + string.Join(", ", Enum.GetNames(entry.SettingType)));
                if ((parsed is float f && (float.IsNaN(f) || float.IsInfinity(f))) ||
                    (parsed is double d && (double.IsNaN(d) || double.IsInfinity(d))))
                    return ActionResult.Reject("Enter a finite number.");
                if (Equals(entry.BoxedValue, parsed)) return ActionResult.Success;
                entry.BoxedValue = parsed;
                if (!entry.ConfigFile.SaveOnConfigSet) entry.ConfigFile.Save();
                changed.Add(pluginId);
                return ActionResult.Success;
            });
        }
    }
}
