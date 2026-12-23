using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;

namespace DuskersAPI
{
    /// <summary>Named plugin selections. Changes take effect on restart and leave save profiles independent.</summary>
    public static class ModProfiles
    {
        private static LoadProfileStore Store
        {
            get
            {
                GameThread.Require();
                return new LoadProfileStore(Paths.ConfigPath);
            }
        }

        private static IDictionary<string, string[]> Catalog =>
            AppDomain.CurrentDomain.GetData(LoadProfileStore.CatalogKey) as IDictionary<string, string[]>;
        public static bool Available => Catalog != null;
        public static string Current => AppDomain.CurrentDomain.GetData(LoadProfileStore.ActiveKey) as string;
        public static string Warning => AppDomain.CurrentDomain.GetData(LoadProfileStore.WarningKey) as string;

        /// <summary>Null loads all discovered plugins. The current selection can differ until restart.</summary>
        public static string Selected => Store.Selected();
        public static string[] Names => Store.Names();
        public static string[] Installed => Available ? LoadProfileStore.Sorted(Catalog.Keys) : new string[0];

        public static string[] Get(string name) => Store.Read(name);
        public static string[] Resolve(string name)
        {
            if (!Available) throw new InvalidOperationException("Install the DuskersAPI profiles patcher.");
            return LoadProfileStore.Resolve(Get(name), Catalog);
        }

        /// <summary>Save explicit plugin IDs. The loader adds hard dependencies from installed manifests.</summary>
        public static void Save(string name, IEnumerable<string> pluginIds) => Store.Save(name, pluginIds);

        public static void Capture(string name)
        {
            GameThread.Require();
            Save(name, Chainloader.PluginInfos.Keys);
        }

        public static void Select(string name)
        {
            if (!Available && name != null) throw new InvalidOperationException("Install the DuskersAPI profiles patcher.");
            Store.Select(name);
        }

        public static void Delete(string name) => Store.Delete(name);
    }
}
