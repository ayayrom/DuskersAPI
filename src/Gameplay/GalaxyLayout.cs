using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    /// <summary>Valid during Maps.Building, before the game creates its navigation nodes.</summary>
    public sealed class GalaxyLayout
    {
        private readonly List<StarSystemInfo> systems;
        private readonly Dictionary<string, StarSystemInfo> additions = new Dictionary<string, StarSystemInfo>();
        public int Seed { get; }
        public string Name { get; }
        public Rect Bounds { get; }
        public StarSystemInfo[] Systems => systems.ToArray();
        internal bool Closed;

        internal GalaxyLayout(List<StarSystemInfo> list)
        {
            systems = list;
            Name = GalaxyProcessor.GalaxyFolderName;
            Seed = GalaxySaveFile.GetGalaxySeed(-1);
            var source = GalaxyMapManager.depthMapSourceTexture;
            float width = source != null ? source.width + 36 : 1060;
            float height = source != null ? source.height + 24 : 536;
            Bounds = new Rect(-width / 2, -height / 2, width, height);
        }

        public ActionResult AddSystem(string id, string name, Vector2 position, out StarSystemInfo created,
            int derelicts = 1, int stations = 0, int outposts = 0, int traders = 0, float min = 0.2f, float max = 0.6f)
        {
            StarSystemInfo result = null;
            var action = GameActions.Run("map.create-system", id, () =>
            {
                if (Closed || systems != GlobalSettings.GameState.StarSystems) return World.Stale();
                if (!ContentId.IsValid(id) || additions.ContainsKey(id) || string.IsNullOrEmpty(name) ||
                    name.Trim().Length == 0 || name.Length > 64 || name.Contains("\n") || name.Contains("\r"))
                    return ActionResult.Reject("Use a unique mod content ID and a single-line system name.");
                long total = (long)derelicts + stations + outposts + traders;
                if (derelicts < 0 || stations < 0 || outposts < 0 || traders < 0 || total < 1 || total > 16)
                    return ActionResult.Reject("Use 1 to 16 locations with nonnegative counts.");
                if (!ItemSpec.Valid(min) || !ItemSpec.Valid(max) || min > max || max > 1)
                    return ActionResult.Reject("Use a difficulty range from 0 to 1.");
                if (!Bounds.Contains(position)) return ActionResult.Reject("Choose a point in the galaxy.");
                foreach (var existing in systems)
                    if (Vector2.Distance(existing.Coordinates, position) < 24)
                        return World.Blocked("Too close to an existing system.");

                int seed = UnityEngine.Random.seed;
                StarSystemInfo star;
                try
                {
                    UnityEngine.Random.seed = ModContext.SeedFor(id, "star", Seed);
                    star = new StarSystemInfo(systems);
                }
                finally { UnityEngine.Random.seed = seed; }

                if (systems.Exists(s => s.InternalId == star.InternalId)) return World.Blocked("System ID in use.");
                star.Coordinates = new Vector3(position.x, position.y, 0);
                star.TrueImageCoords = new Vector2((position.x / Bounds.width + 0.5f) * (Bounds.width - 36),
                    (position.y / Bounds.height + 0.5f) * (Bounds.height - 24));
                star.Name = name.Trim();
                star.DifficultyMin = min;
                star.DifficultyMax = max;
                star.NumberOfDungeons = derelicts;
                star.NumberOfStations = stations;
                star.NumberOfOutposts = outposts;
                star.NumberOfTradingPosts = traders;
                star.Refresh();
                systems.Add(star);
                additions.Add(id, star);
                result = star;
                return ActionResult.Success;
            });
            created = result;
            return action;
        }
    }

    [HarmonyPatch(typeof(GalaxyMapManager), "GenerateGalaxyFromImage")]
    internal static class GalaxyLayoutPatch
    {
        private static void Postfix()
        {
            if (Maps.Building.Count == 0 || GlobalSettings.IsTutorial || GlobalSettings.gameMode != GameModeEnum.Normal) return;
            var systems = GlobalSettings.GameState?.StarSystems;
            if (systems == null || systems.Count == 0) return;
            var layout = new GalaxyLayout(systems);
            try { Maps.Building.Raise(layout); }
            finally { layout.Closed = true; }
        }
    }
}
