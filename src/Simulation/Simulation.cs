using System;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>Independently suspend simulation work while menus, rendering and local input keep updating.</summary>
    [Flags]
    public enum SimulationSystem
    {
        None = 0,
        Enemies = 1,
        Navigation = 2,
        Hazards = 4,
        Environment = 8,
        Doors = 16,
        Equipment = 32,
        Combat = 64,
        Projectiles = 128,
        Devices = 256,
        Boarding = 512,
        Scenarios = 1024,
        All = 2047
    }

    /// <summary>Native leaves steering to the game. Manual accepts direction bits, including no buttons for braking.
    /// Blocked disables manual input. Predict permits a local brain update while navigation is suspended.</summary>
    [Flags]
    public enum SteeringInput
    {
        Native = 0, Forward = 1, Reverse = 2, Left = 4, Right = 8, Manual = 16, Blocked = 32, Predict = 64
    }

    /// <summary>Exclusive, mod-owned control of the mission and the map equipment clock. Authority can change between frames.</summary>
    public static class Simulation
    {
        private static ModContext owner;
        private static Func<SimulationSystem> policy;
        private static Func<Drone, SteeringInput> input;
        private static bool failed, polling;

        public static string Controller => owner?.Id;
        public static bool Faulted => failed;
        public static SimulationSystem Suspended
        {
            get
            {
                if (owner == null) return SimulationSystem.None;
                var available = World.IsLoaded ? SimulationSystem.All :
                    GalaxyMapManager.Instance != null ? SimulationSystem.Equipment : SimulationSystem.None;
                if (available == SimulationSystem.None || failed || polling) return available;
                polling = true;
                try
                {
                    var value = policy();
                    if ((value & ~SimulationSystem.All) != 0) throw new ArgumentOutOfRangeException("suspended");
                    return value & available;
                }
                catch (Exception error)
                {
                    Fault(error);
                    return available;
                }
                finally { polling = false; }
            }
        }

        /// <summary>Register from Start. Return a mask of systems that should not advance.
        /// Callbacks run inside native updates and should only read state. Dispose to restore ordinary play.</summary>
        public static IDisposable Control(ModContext mod, Func<SimulationSystem> suspended,
            Func<Drone, SteeringInput> steering = null)
        {
            if (mod == null || suspended == null) throw new ArgumentNullException();
            GameThread.Require();
            mod.Check();
            if (owner != null) throw new InvalidOperationException("Simulation is controlled by " + owner.Id);
            // Do not rewrite the steering loop in games that never request authority.
            var hooks = new Harmony(Plugin.PluginId + ".simulation");
            try
            {
                foreach (var patch in SimulationHooks.Patches) hooks.PatchAll(patch);
                owner = mod;
                policy = suspended;
                input = steering;
                return mod.OnDispose(() =>
                {
                    owner = null;
                    policy = null;
                    input = null;
                    failed = false;
                    hooks.UnpatchSelf();
                });
            }
            catch
            {
                hooks.UnpatchSelf();
                throw;
            }
        }

        private static void Fault(Exception error)
        {
            failed = true;
            owner?.Report("simulation.control", error);
        }

        internal static bool Runs(SimulationSystem system) => (Suspended & system) == 0;

        internal static SteeringInput Read(Drone drone)
        {
            if (owner == null || !World.IsLoaded) return SteeringInput.Native;
            if (failed || polling) return SteeringInput.Blocked;
            var local = Runs(SimulationSystem.Navigation);
            if (input == null || drone == null || failed) return local ? SteeringInput.Native : SteeringInput.Blocked;
            polling = true;
            try
            {
                var value = input(drone);
                if (value == SteeringInput.Native) return local ? value : SteeringInput.Blocked;
                if (value == SteeringInput.Blocked) return value;
                const SteeringInput allowed = SteeringInput.Manual | SteeringInput.Predict | SteeringInput.Forward |
                    SteeringInput.Reverse | SteeringInput.Left | SteeringInput.Right;
                if ((value & SteeringInput.Manual) == 0 || (value & ~allowed) != 0)
                    throw new ArgumentOutOfRangeException("steering");
                return local || (value & SteeringInput.Predict) != 0 ? value : SteeringInput.Blocked;
            }
            catch (Exception error)
            {
                Fault(error);
                return SteeringInput.Blocked;
            }
            finally { polling = false; }
        }
    }
}
