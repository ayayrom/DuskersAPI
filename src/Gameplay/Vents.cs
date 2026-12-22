using System;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed partial class RoomHandle
    {
        public VentHandle[] Vents => Array.ConvertAll(ItemsOfType<SwamSpawnVent>(), value => new VentHandle(value));
    }

    public sealed class VentHandle : MissionObject<SwamSpawnVent>
    {
        private static readonly FieldInfo delay = AccessTools.Field(typeof(SwamSpawnVent), "timeAtNextSpawn");
        private static readonly FieldInfo timer = AccessTools.Field(typeof(SwamSpawnVent), "timer");
        private static readonly FieldInfo released = AccessTools.Field(typeof(SwamSpawnVent), "enemiesReleased");
        internal VentHandle(SwamSpawnVent vent) : base(vent) { }
        internal override bool Contains(SwamSpawnVent value) => value.roomLocation != null &&
            Array.IndexOf(DungeonManager.Instance.rooms, value.roomLocation) >= 0 &&
            value.roomLocation.roomItems.Contains(value);

        public RoomHandle Room => World.Wrap(Native.roomLocation);
        public int Released => (int)released.GetValue(Native);
        public bool Active => !Native.benign && Released < 20;
        public float Remaining => Math.Max(0f, (float)delay.GetValue(Native) - (float)timer.GetValue(Native));

        public ActionResult SetActive(bool active, float seconds = 0, bool resetLimit = false) =>
            Act("vent.schedule", vent =>
            {
                if (!ItemSpec.Valid(seconds)) return ActionResult.Reject("Use a nonnegative delay.");
                if (active && !resetLimit && Released >= 20) return World.Blocked("Vent is exhausted.");
                vent.benign = !active;
                if (resetLimit) released.SetValue(vent, 0);
                timer.SetValue(vent, 0f);
                delay.SetValue(vent, seconds);
                return ActionResult.Success;
            });

        public ActionResult Release(int count) => Act("vent.release", vent =>
        {
            if (!Active || EnemyManager.Instance == null || count <= 0 || count > 20 - Released)
                return World.Blocked("Inactive vent or too many swarm members.");
            var swarm = EnemyManager.Instance.SpawnSwarm(vent.transform.position, count, vent.roomLocation);
            released.SetValue(vent, Released + count);
            swarm.NavigateToRoomMainWaypoint(vent.roomLocation);
            Enemies.Outbreak.Raise(this);
            return ActionResult.Success;
        });
    }

    public static partial class Enemies
    {
        public static GameEvent<VentHandle> Outbreak { get; } = new GameEvent<VentHandle>("vent.outbreak");
    }

    public sealed partial class EnemyHandle
    {
        public ActionResult DirectSwarm(RoomHandle target, float flightSpeed) => Act("swarm.direct", value =>
        {
            if (target == null || !target.IsCurrent) return World.Stale();
            if (!(value is SwarmEnemy member) || member.swarmManager == null ||
                !World.Positive(flightSpeed) || value.IsDead) return World.Blocked("No active swarm or invalid speed.");
            member.swarmManager.SetIndividualFlightSpeed(flightSpeed);
            member.swarmManager.NavigateToRoomMainWaypoint(target.Native);
            return ActionResult.Success;
        });
    }

    [HarmonyPatch(typeof(SwamSpawnVent), "Update")]
    internal static class VentPatch
    {
        private static void Prefix(int ___enemiesReleased, out int __state) => __state = ___enemiesReleased;
        private static void Postfix(SwamSpawnVent __instance, int ___enemiesReleased, int __state)
        {
            if (___enemiesReleased > __state && World.IsLoaded)
                Enemies.Outbreak.Raise(new VentHandle(__instance));
        }
    }
}
