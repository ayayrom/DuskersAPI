using System;
using System.Collections.Generic;
using System.IO;
using DuskersAPI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Navigation = DuskersAPI.Navigation;

public sealed partial class Probe
{
    private const int SharedSeed = 53121;
    private SimulationSystem suspended;
    private IDisposable controller;
    private int polls, launches, sharedHits, briefings;
    private byte sharedValue = 7;
    private HazardTimer sharedTimer;
    private ModItem mapUpgrade;
    private EntityKey sharedShot;
    private Action expiredRestore;
    private float capturedTimer, capturedHealth;
    private MissionCheckpoint sharedMission;
    private bool receiving;

    [HarmonyPatch(typeof(DialogUI), nameof(DialogUI.DoTestKeyInput))]
    private static class DialogKey
    {
        internal static KeyCode Pressed;
        private static bool GetKeyDown(KeyCode key) => key == Pressed;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
            Transpilers.MethodReplacer(instructions,
                AccessTools.Method(typeof(Input), nameof(Input.GetKeyDown), new[] { typeof(KeyCode) }),
                AccessTools.Method(typeof(DialogKey), nameof(GetKeyDown)));
    }

    private void StartSharedCampaign()
    {
        foreach (string feature in new[] { "session-profiles", "multiplayer", "checkpoints", "determinism",
            "native-actions", "terminal-output", "presentation" }) Check(Api.Supports(feature), feature);
        var solo = mod.Storage(SaveScope.Profile);
        string root = ModdedRun.ProfileDirectory;
        solo.Write("shared", "solo");
        // Aliases.Player requires a mission console. Inspect the native cache at the menu.
        bool HasAlias(string name) => CommandHelper.GetAliasCommands().Exists(alias => alias.CommandName == name);
        Check(HasAlias("vanillacheck"), "solo alias cache");
        if (!HasAlias("solocheck")) File.AppendAllText(GameFileHelper.AliasFullPath(), "\nsolocheck=time\n");
        var id = Guid.NewGuid();
        var previousState = GlobalSettings.GameStateIsLoaded;
        // Include a slot whose pending record paths exceed MAX_PATH.
        var group = new string('p', Math.Min(64, Math.Max(5, 176 - root.Length - 34)));
        using (var first = SessionProfile.Open(mod, group, id))
        {
            Check(GameSaveFile.Get("GAME_VER", 0f) == GlobalSettings.Constants.GAME_VERSION,
                "session ship generation requires the current game version");
            Check(SessionProfile.Current == first && !GlobalSettings.GameStateIsLoaded && !solo.IsCurrent && ModdedRun.RootDirectory == root &&
                GameFileHelper.GetBaseGameFileLocation() == first.Directory, "temporary profile");
            Check(GameSaveFile.Get("O_UI_SCALE", -1) == 3 && ConfigFile.GetSetting("ConsoleFontSize") == "16" &&
                File.ReadAllText(Path.Combine(first.Directory, "dronenames.txt")).Contains("Robin") &&
                File.Exists(Path.Combine(Path.Combine(first.Directory, "GameBoards"), "Test.xml")), "session preferences");
            GameSaveFile.Save("O_UI_SCALE", 1);
            Check(HasAlias("solocheck") && HasAlias("vanillacheck"), "session alias cache");
            File.AppendAllText(GameFileHelper.AliasFullPath(), "\nslotcheck=status\n");
            CommandHelper.ReloadAliasFile(false);
            Check(HasAlias("slotcheck"), "session edit");
            var slot = mod.Storage(SaveScope.Profile);
            Check(slot.Read("shared") == null, "solo profile leak");
            slot.Write("shared", "online");
        }
        Check(GlobalSettings.GameStateIsLoaded == previousState && !solo.IsCurrent &&
            mod.Storage(SaveScope.Profile).Read("shared") == "solo" &&
            GameFileHelper.GetBaseGameFileLocation() == root, "restore solo slot");
        Check(GameSaveFile.Get("O_UI_SCALE", -1) == 3, "session option leaked into solo");
        Check(!HasAlias("slotcheck") && HasAlias("solocheck"), "restored solo alias cache");
        SessionProfile.Open(mod, group, id);
        Check(HasAlias("slotcheck") && GameSaveFile.Get("O_UI_SCALE", -1) == 1, "resumed session preferences");
        Check(mod.Storage(SaveScope.Profile).Read("shared") == "online",
            "resume session slot");

        var field = DialogUI.Instance.inputBox.GetComponent<InputField>();
        var filter = field.onValidateInput;
        var type = field.inputType;
        var limit = field.characterLimit;
        DialogAnswer result = null;
        Check(!Dialogs.Prompt(mod, "Test", "Code", a => result = a, 8, true, "a!", char.IsLetter).Succeeded,
            "validate initial input");
        Ok(Dialogs.Prompt(mod, "Test", "Code", a => result = a, 8, true, "secret", char.IsLetter), "prompt");
        Check(field.inputType == InputField.InputType.Password && field.characterLimit == 8 &&
            field.onValidateInput("", 0, '!') == '\0' && field.onValidateInput("", 0, 'x') == 'x' &&
            !field.textComponent.text.Contains("secret"), "masked prompt");
        using (mod.Patch(typeof(DialogKey)))
        {
            var dialog = DialogUI.Instance;
            var delay = AccessTools.Field(typeof(DialogUI), "delayClose");
            DialogKey.Pressed = KeyCode.O;
            dialog.DoTestKeyInput();
            Check(!(bool)AccessTools.Field(typeof(DialogUI), "hasResult").GetValue(dialog), "O submitted a text prompt");
            Answer(ModalWindowResult.OK);
            foreach (var key in new[] { KeyCode.O, KeyCode.Return })
            {
                Ok(Dialogs.Warn("Online Play", "Invalid lobby code"), "warning after prompt");
                DialogKey.Pressed = key;
                dialog.DoTestKeyInput();
                delay.SetValue(dialog, 0f);
                Check(dialog.DoTestKeyInput() && !Dialogs.Visible, key + " did not dismiss the warning");
            }
        }
        Check(result?.Input == "secret" && field.inputType == type && field.onValidateInput == filter &&
            field.characterLimit == limit && !field.text.Contains("secret"), "masked text and cleanup");
        result = null;
        Ok(Dialogs.Prompt(mod, "Test", "Cancel", a => result = a, initial: "ignore"), "second prompt");
        Answer(ModalWindowResult.Cancel);
        Check(result != null && result.Input == null && !Dialogs.Visible, "cancel prompt");

        Multiplayer.Register(mod, configuration: () => "test", stateVersion: 1,
            capture: () => new byte[] { sharedValue }, prepare: data =>
            {
                if (data.Length != 1) throw new InvalidDataException("Wrong test state.");
                return () => sharedValue = data[0];
            });
        Determinism.Begin(mod, SharedSeed);
        controller = Simulation.Control(mod, () => suspended, drone => { polls++; return SteeringInput.Native; });
        GameSaveFile.Save("O_RIB", true);
        GameSaveFile.Save("WS_NEVRVWD_TUT", true);
        GameSaveFile.Save("VIEWED_TUT", true);
        Ok(Campaign.StartSeeded(SharedSeed), "shared seed");
    }

    private void CheckSharedMap()
    {
        Check(Campaign.UniverseSeed == SharedSeed && Determinism.Seed == SharedSeed, "shared campaign seed");
        int denied = 0;
        using (NativeActions.Navigating.Subscribe(mod, request =>
        {
            if (request.Action != NavigationAction.BoardOrTravel) return;
            denied++;
            request.Cancel("Test veto");
        }))
            Check(!Boarding.Open().Succeeded && denied == 1 && !Boarding.Preparing, "boarding veto");
        Equipment.Items.Register(mod, "mapclock", new ItemSpec("Map test", ItemKind.DroneUpgrade,
            upgrade: new UpgradeSpec(capacity: 3, duration: 1, cooldown: 2)));
        var bag = Equipment.Current;
        var id = mod.ContentIdFor("mapclock");
        Ok(bag.Grant(id), "map upgrade");
        mapUpgrade = bag.First(id);
        Ok(bag.Install(mapUpgrade, GlobalSettings.GameState.ThePlayer.Drones[1].InternalID, 0), "map mount");
        Ok(bag.Activate(mapUpgrade), "map activation");
        suspended = SimulationSystem.All;
        Check(Simulation.Suspended == SimulationSystem.Equipment, "only equipment is suspended on the map");
    }

    // The second game process creates a different session profile. Share only the
    // same bytes an authority would send, never native files or Unity objects.
    private byte[] Exchange(string name, byte[] data)
    {
        var path = Path.Combine(Root, name + ".bin");
        if (receiving) return File.ReadAllBytes(path);
        File.WriteAllBytes(path, data);
        return data;
    }

    private void CheckSharedBoard(DungeonInfo ship)
    {
        // EquipCampaign grants more keyed items after opening the boarding panel.
        // Synchronize the final loadout before either peer enters the mission.
        var content = Exchange("inventory", CampaignContent.Capture());
        var clocks = Exchange("clocks", CampaignContent.CaptureClocks());
        CampaignContent.Restore(content);
        CampaignContent.RestoreClocks(clocks, true);
        mapUpgrade = Equipment.Current.First(mod.ContentIdFor("mapclock"));
        Check(mapUpgrade.IsActive && mapUpgrade.Remaining == 1 && mapUpgrade.Cooldown == 2 &&
            mapUpgrade.Charges == 2, "map replica advanced equipment");
        suspended = SimulationSystem.None;
        int swaps = 0;
        using (NativeActions.EditingFleet.Subscribe(mod, request =>
        {
            if (request.Operation != FleetOperation.Swap) return;
            if (request.Slot == 1 && request.OtherSlot == 2) swaps++;
            request.Cancel("Test veto");
        }))
            AccessTools.Method(typeof(BoardingConfigUi), "SwapDroneSlots").Invoke(BoardingConfigUi.Instance, new object[] { 0, 1 });
        Check(swaps == 1, "native fleet swap veto");
        int veto = 0;
        using (NativeActions.Navigating.Subscribe(mod, request =>
        {
            if (request.Action != NavigationAction.Ready) return;
            request.Cancel("Test veto");
            veto++;
        }))
            Check(!Boarding.Ready().Succeeded && Boarding.Preparing && veto == 1, "ready veto");
        bool deferred = false;
        using (NativeActions.Navigating.Subscribe(mod, request =>
        {
            if (request.Action == NavigationAction.Launch) request.DeferLaunch(() => deferred = true);
        }))
            Check(Boarding.Ready(true).Succeeded && deferred && Boarding.Preparing, "defer approved launch");
        MissionControl.GeneratingBriefing.Subscribe(mod, request =>
        {
            briefings++;
            request.Cancel("Recovering a mission");
        });
        Ok(ShipGeneration.Infest(ship, SharedSeed, 0, 0, 0, 0), "empty seeded ship");
        Ok(ShipGeneration.Generate(ship), "generated ship");
    }

    private void SpawnForCheckpoint()
    {
        den = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Waypoints.Length > 0);
        var other = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Native != den.Native && r.Waypoints.Length > 0);
        Ok(Enemies.Spawn(EnemyKind.Brute, den, out guard), "checkpoint enemy");
        Ok(Enemies.Spawn(EnemyKind.PatrolBot, den, out sentry), "checkpoint patrol");
        Ok(Enemies.Spawn(EnemyKind.Swarm, other, out swarm, 3), "checkpoint swarm");
        Ok(Enemies.Spawn(EnemyKind.Slime, other, out slime), "checkpoint slime");
    }

    private void CaptureSharedMission()
    {
        Check(!Simulation.Faulted && Simulation.Controller == mod.Id && polls > 0, "steering callback");
        int regular = 0, banners = 0, sounds = 0;
        using (Terminal.Output.Subscribe(mod, line =>
        {
            if (line.Text != "probe") return;
            if (line.IsBanner) banners++;
            else { regular++; line.Cancel("Test veto"); }
        }))
        {
            ConsoleWindow3.SendConsoleResponse("probe", ConsoleMessageType.Warning);
            SystemMessageManager.ShowSystemMessage("probe", ConsoleMessageType.Warning);
        }
        using (PresentationEvents.Playing.Subscribe(mod, sound =>
        {
            if (sound.Sound != GameAudio.SoundEnum.Notification) return;
            sounds++;
            sound.Cancel("Test veto");
        }))
            Sounds.Play(GameAudio.SoundEnum.Notification, position: World.Drones[0].Position);
        Check(regular == 1 && banners == 1 && sounds == 1, "single presentation event per cue");

        var pilot = World.Drones[0];
        victim = World.Drones[1];
        Check(MissionEntities.Resolve(pilot.Key) == pilot.Native && MissionEntities.Resolve(den.Key) == den.Native &&
            MissionEntities.Resolve(guard.Key) == guard.Native && MissionEntities.Resolve(World.Doors[0].Key) == World.Doors[0].Native,
            "stable identity round trip");
        var route = new RouteQueue(new[] { new RouteStop(den, null, 12), new RouteStop(den) }, true, 3);
        Navigation.RestoreQueue(pilot, route);
        Check(Navigation.QueueFor(pilot).Stops.Length == 2, "route restored");
        var queued = MissionCheckpoint.Capture(CheckpointParts.Routes);
        Navigation.RestoreQueue(pilot, null);
        Check(Navigation.QueueFor(pilot) == null, "route cleared");
        Ok(MissionCheckpoint.FromBytes(queued.ToBytes()).Restore(), "route checkpoint");
        var restored = Navigation.QueueFor(pilot);
        Check(restored?.Stops.Length == 2 && restored.Reached && restored.WaitingSince == 3 &&
            restored.Stops[0].Room.Native == den.Native && restored.Stops[0].DoorTimeout == 12,
            "route queue lost room or door timer");
        Navigation.RestoreQueue(pilot, null);

        var courier = World.Drones[2];
        var doorway = Array.Find(Navigation.Waypoints, w => w != null && w.AuxWaypoint != null);
        Check(doorway != null && Navigation.FindWaypoint(doorway.AuxWaypoint.transform.position,
            WaypointTypeEnum.AuxDoor) == doorway.AuxWaypoint, "auxiliary door waypoint not found");
        var root = courier.Native.GetDronePosition();
        var offset = courier.Native.transform.localPosition;
        var actors = MissionCheckpoint.Capture(CheckpointParts.Drones);
        courier.Native.MoveToPosition(root + Vector3.right);
        Ok(actors.Restore(), "restore drone position");
        Check(courier.Native.GetDronePosition() == root && courier.Native.transform.localPosition == offset,
            "restored drone body separately from its moving root");
        var idle = MissionCheckpoint.Capture(CheckpointParts.Routes);
        var partial = idle.ToBytes();
        // A zero-count routes section is well framed but invalid for a live fleet.
        Array.Resize(ref partial, 68);
        Buffer.BlockCopy(BitConverter.GetBytes(4), 0, partial, 60, 4);
        Array.Clear(partial, 64, 4);
        bool missing = false;
        try { MissionCheckpoint.FromBytes(partial).Prepare(); }
        catch (InvalidDataException) { missing = true; }
        Check(missing, "empty route roster accepted");
        Vector2 destination = courier.Room.Center;
        Ok(courier.Follow(new RouteStop(courier.Room, destination, 7), new RouteStop(den)), "start active route");
        Check(courier.MovementState == "NavigatingPath", "missing active leg");
        var moving = MissionCheckpoint.Capture(CheckpointParts.Routes);
        Ok(courier.CancelMovement(), "interrupt active route");
        Ok(moving.Restore(), "resume active route");
        var resumed = Navigation.QueueFor(courier);
        Check(courier.MovementState == "NavigatingPath" && resumed?.Stops.Length == 2 &&
            resumed.Stops[0].Point == destination && !resumed.Reached && resumed.Stops[1].Room.Native == den.Native,
            "active path and point waypoint");
        Ok(idle.Restore(), "return to idle");
        Check(courier.MovementState == "Idle" && courier.Native.IsUnderPlayerControl &&
            !(bool)AccessTools.Field(typeof(Drone), "currentlyProcessingACommand").GetValue(courier.Native) &&
            !courier.Native.brain.IsRotating && courier.Native.brain.Target == null &&
            Navigation.QueueFor(courier) == null, "stale controls after returning to idle");

        var stream = AccessTools.Field(typeof(DungeonManager), "_random");
        var random = MissionCheckpoint.Capture(CheckpointParts.Random);
        int roll = ((System.Random)stream.GetValue(DungeonManager.Instance)).Next();
        courier.Native.Stun(1, 5);
        float duration = courier.Native.TimeStunned;
        courier.Native.ClearStun();
        Ok(random.Restore(), "restore random streams");
        Check(((System.Random)stream.GetValue(DungeonManager.Instance)).Next() == roll, "restored dungeon random roll");
        UnityEngine.Random.Range(0, 200); // Local visual effects must not affect the next native decision.
        courier.Native.Stun(1, 5);
        Check(courier.Native.TimeStunned == duration && duration >= 1 && duration <= 5, "restored native stun roll");
        courier.Native.ClearStun();
        sharedTimer = Hazards.Schedule(mod, "sync", timer => { }, 30);
        var next = Hazards.Schedule(mod, "sync", timer => { }, 45);
        Check(next.Sequence == sharedTimer.Sequence + 1, "per-name schedule sequence");
        capturedTimer = sharedTimer.Remaining;
        damage = mod.ContentIdFor("kinetic");
        RegisterWeapons();
        Combat.ProjectileLaunched.Subscribe(mod, launch => { if (ReferenceEquals(launch.Source, pilot.Native)) launches++; });
        Combat.AfterDamage.Subscribe(mod, hit => { if (hit.DamageId == damage && !hit.IsCancelled) sharedHits++; });
        Ok(Combat.Fire(mod.ContentIdFor("cannon"), pilot.Native, victim.Native, out fired), "shared shot");
        sharedShot = MissionEntities.Identify(fired.Native);
        capturedHealth = victim.Native.CurrentHitPoints;
        Check(sharedShot != null && Combat.TrackedShot(fired.Native) == fired && launches == 1, "shot registration");

        var data = MissionCheckpoint.Capture().ToBytes();
        sharedMission = MissionCheckpoint.FromBytes(data);
        Check(sharedMission.Parts == CheckpointParts.All, "all mission sections");
        expiredRestore = sharedMission.Prepare();
        data[28] ^= 1;
        bool refused = false;
        try { MissionCheckpoint.FromBytes(data).Prepare(); }
        catch (InvalidDataException) { refused = true; }
        Check(refused, "layout mismatch accepted");
        suspended = SimulationSystem.All;
        sharedValue = 19;
        Ok(MissionControl.SetTimer(42), "change timer");
        var apply = sharedMission.Prepare();
        Check(sharedValue == 19 && Mathf.Abs(MissionControl.Seconds - 42) < 0.05f, "prepare has no side effects");
        apply();
        Check(sharedValue == 7 && Mathf.Abs(MissionControl.Seconds - 42) > 1, "restore clock and mod state");
        refused = false;
        try { apply(); } catch (InvalidOperationException) { refused = true; }
        Check(refused, "prepared checkpoint replay");
        Combat.Hit(victim.Native, 1, damageId: damage);
        Check(victim.Native.CurrentHitPoints == capturedHealth, "replica combat suppressed");
        SessionProfile.Current.Dispose();
        Check(SessionProfile.Current?.IsActive == true, "defer profile close until return to menu");
    }

    private void CheckReplica()
    {
        bool stale = false;
        try { expiredRestore(); } catch (InvalidOperationException) { stale = true; }
        Check(stale && !Simulation.Faulted && sharedTimer.Remaining == capturedTimer, "frozen timers and stale snapshot");
        Check(victim.Native.CurrentHitPoints == capturedHealth && launches == 1 &&
            Combat.TrackedShot(MissionEntities.Resolve(sharedShot) as Projectile) != null, "paused projectile");
        Ok(sharedMission.Restore(), "resume authority");
        Check(launches == 1 && sharedHits == 0 && !MissionCheckpoint.Restoring, "no restore side effects");
        suspended = SimulationSystem.None;
    }

    private bool CheckResumedShot()
    {
        if (frames < 12 || sharedHits == 0 || sharedTimer.Remaining == capturedTimer) return false;
        Check(sharedHits == 1 && victim.Native.CurrentHitPoints < capturedHealth && launches == 1, "single resumed hit");
        controller.Dispose();
        Check(Simulation.Controller == null && Simulation.Suspended == SimulationSystem.None, "release simulation");
        return true;
    }
}
