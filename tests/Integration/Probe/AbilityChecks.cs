using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private readonly int[] carriers = new int[3];
    private DeployableHandle testProbe, testSensor, testTrap, testStun;
    private int drops, links;
    private int shotsAimed, shotsRedirected;

    private void CheckDrops()
    {
        Check(Api.Supports("deployables"), "deployable hooks");
        Deployables.Placed.Subscribe(mod, handle => drops++);
        Deployables.ConnectionChanged.Subscribe(mod, handle => links++);
        var first = World.FindDroneById(carriers[0]);
        var second = World.FindDroneById(carriers[1]);
        CheckSpeedRestore(World.FindDroneById(carriers[2]));
        Ok(first.Deploy(DroneUpgradeType.Sensor, out testSensor), "drop sensor");
        Ok(first.Deploy(DroneUpgradeType.Probe, out testProbe), "drop probe");
        Ok(first.Deploy(DroneUpgradeType.Trap, out testTrap), "drop trap");
        Ok(second.Deploy(DroneUpgradeType.Lure, out var lure), "drop lure");
        Ok(second.Deploy(DroneUpgradeType.ProximityMine, out var mine), "drop mine");
        Ok(second.Deploy(DroneUpgradeType.Stun, out testStun), "drop stun");
        Check(lure.Kind == DropItemType.Lure && mine.Kind == DropItemType.ProximityMine && drops == 6,
            "drop events " + drops);
        Log("deployed " + Deployables.All.Length + " devices");
    }

    private void CheckSpeedRestore(DroneHandle pilot)
    {
        var engine = pilot.Upgrade(DroneUpgradeType.SpeedBoost);
        var fast = pilot.Speed;
        var powered = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        engine.PowerDown();
        float slow = pilot.Speed;
        Check(slow < fast && !engine.PoweredUp, "speed upgrade fixture");
        var idle = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        int transitions = 0;
        using (World.DroneUpgradeChanged.Subscribe(mod, _ => transitions++))
        {
            Ok(powered.Restore(), "restore powered speed upgrade");
            Log("powered speed " + fast + " slow " + slow + " restored " + pilot.Speed);
            Check(engine.PoweredUp && Mathf.Approximately(pilot.Speed, fast), "speed modifier not restored");
            Ok(pilot.Boost(mod, 1.5f, out var boost), "stack modifier");
            Check(Mathf.Approximately(pilot.Speed, fast * 1.5f), "boost forgot restored modifier");
            Ok(idle.Restore(), "remove restored speed upgrade");
            Check(!engine.PoweredUp && Mathf.Approximately(pilot.Speed, slow * 1.5f) && transitions == 0,
                "restore lost independent modifier or fired power callbacks");
            boost.Dispose();
            Ok(powered.Restore(), "restore engine");
        }
    }

    private void CheckRetrieval()
    {
        Check(testProbe.IsCurrent && testProbe.Health > 0 && testProbe.Room != null, "live probe");
        bool original = testProbe.Connected;
        Ok(testProbe.SetConnection(!original), "change probe signal");
        Ok(testProbe.SetConnection(original), "restore probe signal");
        Check(links >= 2 && testSensor.Motion != MotionReading.Inactive && !testSensor.Detonate().Succeeded, "signals");
        var carrier = World.FindDroneById(carriers[0]);
        var inventory = (IStorageUpgrade)carrier.Upgrade(DroneUpgradeType.Trap);
        int charges = inventory.Quantity;
        var retrieved = testTrap.Key;
        Ok(carrier.Retrieve(DroneUpgradeType.Trap, out int count), "collect trap");
        Check(count == 1 && !testTrap.IsCurrent && inventory.Quantity == charges + 1 &&
            retrieved != null && MissionEntities.Resolve(retrieved) == null, "trap restored or still resolves");
        Log("probe link events " + links + " motion " + testSensor.Motion + " trap charges " + inventory.Quantity);
        CheckDeviceTeleport(carrier);
        Ok(testStun.Detonate(), "stun detonation");
    }

    private void CheckDeviceTeleport(DroneHandle carrier)
    {
        var pilot = World.FindDroneById(carriers[2]);
        var upgrade = pilot.Upgrade(DroneUpgradeType.Teleporter);
        var room = Array.Find(World.Rooms, r => !r.IsBoardingVessel);
        Ok(room.Discover(), "discover transfer target");
        var origin = pilot.Room.Native;
        pilot.Native.MoveToPosition(testSensor.Position + Vector3.right * 0.5f);
        upgrade.AppliedModifications &= ~ModificationStorageIdEnum.TeleportMod;
        Check(!pilot.TeleportDevice(testSensor, room, out _).Succeeded && pilot.TeleportReady &&
            testSensor.IsCurrent, "unmodified teleporter moved a sensor");
        upgrade.AppliedModifications |= ModificationStorageIdEnum.TeleportMod;
        Check(!pilot.TeleportDevice(testProbe, room, out _).Succeeded && testProbe.IsCurrent,
            "unsupported device teleported");
        var key = testSensor.Key;
        int before = drops;
        Ok(pilot.TeleportDevice(testSensor, room, out var sensor), "send sensor");
        Check(pilot.Room.Native == origin && sensor.IsCurrent && sensor.Room.Native == room.Native &&
            sensor.Kind == DropItemType.Sensor && key != null && MissionEntities.Resolve(key) == null &&
            !testSensor.IsCurrent && drops == before + 1, "sensor teleport identity or destination");
        Check(pilot.TeleportDevice(testSensor, room, out _).Status == ActionStatus.Stale, "reuse teleported sensor");
        Ok(carrier.Deploy(DroneUpgradeType.Trap, out var trap), "new trap");
        var inventory = (IStorageUpgrade)carrier.Upgrade(DroneUpgradeType.Trap);
        int charges = inventory.Quantity;
        pilot.Native.MoveToPosition(trap.Position + Vector3.right * 0.5f);
        key = trap.Key;
        Ok(pilot.TeleportDevice(trap, room, out var moved), "send trap");
        Check(pilot.Room.Native == origin && !trap.IsCurrent && moved.Kind == DropItemType.Trap &&
            moved.Room.Native == room.Native && charges == inventory.Quantity && key != null &&
            MissionEntities.Resolve(key) == null, "trap teleport identity, destination or duplicate charge");
        Log("sensor and trap teleported to " + room.Label + " without moving the pilot");
    }

    private void PrepareAbilities(LocalPlayer player)
    {
        Log("upgrade definitions " + string.Join(", ", DroneUpgradeFactory.UpgradeDefinitions.ConvertAll(d => d.Type.ToString()).ToArray()));
        var gear = scenario == "campaign-drops" ?
            new[] { DroneUpgradeType.Sensor, DroneUpgradeType.Probe, DroneUpgradeType.Trap,
                DroneUpgradeType.Lure, DroneUpgradeType.ProximityMine, DroneUpgradeType.Stun, DroneUpgradeType.Teleporter,
                DroneUpgradeType.SpeedBoost } :
            new[] { DroneUpgradeType.Teleporter, DroneUpgradeType.Scanner, DroneUpgradeType.Repair,
                DroneUpgradeType.StealthField, DroneUpgradeType.Shield, DroneUpgradeType.Sonic,
                DroneUpgradeType.AreaSensor, DroneUpgradeType.BruteTurret, DroneUpgradeType.Teleporter };
        for (int i = 0; i < 3; i++)
        {
            var member = player.Drones[i];
            carriers[i] = member.InternalID;
            Log("carrier " + carriers[i] + " slots " + member.NumberOfUpgradeSlots + "/" + member.Upgrades.Count);
            for (int j = 0; j < 3 && i * 3 + j < gear.Length; j++)
            {
                var type = gear[i * 3 + j];
                if (type == DroneUpgradeType.Repair && !DroneAbilities.Available(type)) continue;
                Ok(DroneAbilities.Grant(type, out var item), "grant " + type);
                Ok(Cargo.Equip(member, j, item), "equip " + type);
            }
        }
    }

    private void CheckDroneSwaps(DroneHandle scout, DroneHandle guard)
    {
        Check(Api.Supports("drone-upgrades"), "native drone upgrade hooks");
        var scanner = scout.Native.Upgrades[1];
        var shield = guard.Native.Upgrades[1];
        int slots = 0, power = 0, activation = 0, cancellation = 0, low = 0, expired = 0;
        using (World.DroneSlotChanged.Subscribe(mod, change =>
        {
            if (change.Slot == 1 && (change.Before == shield || change.After == shield ||
                change.Before == scanner || change.After == scanner)) slots++;
        }))
        using (World.DroneUpgradeChanged.Subscribe(mod, change =>
        {
            if (change.Upgrade != shield || change.Slot != 1 || change.Upgrade.drone != change.Drone.Native) return;
            if (change.Kind == DroneUpgradeEventType.UpgradePoweredDown || change.Kind == DroneUpgradeEventType.UpgradePoweredUp)
                power++;
            if (change.Drone.InstanceId != scout.InstanceId) return;
            if (change.Kind == DroneUpgradeEventType.ActivateAbility) activation++;
            if (change.Kind == DroneUpgradeEventType.CancelAbility) cancellation++;
            if (change.Kind == DroneUpgradeEventType.ActiveUpgradeLow) low++;
            if (change.Kind == DroneUpgradeEventType.AbilityExpired) expired++;
        }))
        {
            Check(!scout.SwapUpgrade(-1, guard, 1).Succeeded && !scout.SwapUpgrade(1, scout, 0).Succeeded &&
                !scout.SwapUpgrade(1, guard, guard.Slots).Succeeded && slots == 0, "invalid swap mutated slots");
            Ok(scout.SwapUpgrade(1, guard, 1), "swap shield and scanner");
            Check(guard.Native.Upgrades[1] == scanner && scout.Native.Upgrades[1] == shield && slots == 4 && power == 2,
                "wrong slots or power events after swap: " + slots + "/" + power);
            Ok(scout.Shield(true), "activate moved shield");
            Ok(scout.Shield(false), "deactivate moved shield");
            shield.OnDroneUpgradeEvent(DroneUpgradeEventType.ActiveUpgradeLow);
            shield.OnDroneUpgradeEvent(DroneUpgradeEventType.AbilityExpired);
            Check(activation == 1 && cancellation == 1 && low == 1 && expired == 1, "upgrade owner did not follow slot");
            Ok(scout.SwapUpgrade(1, guard, 1), "return upgrades");
            Check(scout.Native.Upgrades[1] == scanner && guard.Native.Upgrades[1] == shield && slots == 8 && power == 4,
                "swapped item lost or duplicated");
            var spare = guard.Native.PullUpgrade(2);
            Ok(scout.SwapUpgrade(1, guard, 2), "move scanner to empty slot");
            Check(scout.Native.Upgrades[1] == null && guard.Native.Upgrades[2] == scanner &&
                scanner.drone == guard.Native, "empty slot transfer failed");
            Ok(scout.SwapUpgrade(1, guard, 2), "return scanner from spare slot");
            Check(guard.Native.Upgrades[2] == null && scout.Native.Upgrades[1] == scanner &&
                scanner.drone == scout.Native, "empty receiver transfer failed");
            if (spare != null) Check(guard.Native.AddDroneUpgrade(2, spare), "restore spare slot");
        }
    }

    private void CheckAbilityRecovery(DroneHandle guard)
    {
        var shield = (ShieldUpgrade)guard.Upgrade(DroneUpgradeType.Shield);
        var stealth = guard.Upgrade(DroneUpgradeType.StealthField);
        var live = MissionCheckpoint.Capture(CheckpointParts.Drones | CheckpointParts.Equipment);
        Ok(guard.Stealth(true), "hide before capture");
        var hidden = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        Ok(guard.Stealth(false), "break stealth");
        Ok(hidden.Restore(), "restore stealth");
        bool concealed = guard.Hidden && stealth.IsActivated;
        Ok(live.Restore(), "restore visible drone");
        bool visible = !guard.Hidden && !stealth.IsActivated;
        Ok(guard.Shield(true), "power shield before capture");
        var protectedDrone = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        shield.TakeDamage(shield.TotalHitpoints, DamageType.Physical, null);
        Check(shield.IsDead, "shield survived depletion");
        Ok(protectedDrone.Restore(), "restore shield");
        bool charged = !shield.IsDead && guard.Shielded && guard.ShieldHealth > 0;
        Ok(live.Restore(), "return to idle");
        int deaths = 0, revivals = 0;
        World.DroneDown.Subscribe(mod, _ => deaths++);
        World.DroneRevived.Subscribe(mod, _ => revivals++);
        var sonic = guard.Upgrade(DroneUpgradeType.Sonic);
        sonic.PowerDown();
        Ok(guard.Disable(), "disable guard");
        var disabled = MissionCheckpoint.Capture(live.Parts);
        Ok(guard.Revive(10), "revive guard");
        bool powered = stealth.PoweredUp && !sonic.PoweredUp;
        sonic.PowerUp();
        Check(sonic.PoweredUp, "could not change power before recovery");
        Ok(disabled.Restore(), "restore downed guard");
        bool down = guard.Native.IsDead && guard.Native.IsDisabledButAlive && guard.Native.CanBeTowed && !stealth.PoweredUp;
        Ok(guard.Revive(10), "revive recovered guard");
        Check(stealth.PoweredUp && !sonic.PoweredUp, "recovery lost pre-disable upgrade power");
        Ok(disabled.Restore(), "return to recovered wreck");
        Ok(live.Restore(), "restore operational guard");
        bool working = !guard.Native.IsDead && !guard.Native.IsDisabledButAlive && !guard.Native.CanBeTowed &&
            stealth.PoweredUp && guard.Turn(0).Succeeded;
        int notifications = 0;
        using (World.DroneUpgradeChanged.Subscribe(mod, change =>
        {
            if (change.Upgrade == stealth && change.Kind == DroneUpgradeEventType.ActiveUpgradeLow) notifications++;
        })) stealth.OnDroneUpgradeEvent(DroneUpgradeEventType.ActiveUpgradeLow);
        Log("restored stealth " + concealed + "/" + visible + " shield " + charged + " revive power " + powered +
            " down " + down + " live " + working + " notifications " + notifications);
        Check(concealed && visible && charged && powered && down && working && notifications == 1 &&
            deaths == 1 && revivals == 2, "incomplete drone restoration");
    }

    private void CheckAbilities()
    {
        var scout = World.FindDroneById(carriers[0]);
        var guard = World.FindDroneById(carriers[1]);
        var gun = World.FindDroneById(carriers[2]);
        CheckDroneSwaps(scout, guard);
        CheckAbilityRecovery(guard);
        var speed = scout.Speed;
        Ok(scout.Boost(mod, 1.5f, out var boost), "speed");
        Check(Mathf.Abs(scout.Speed - speed * 1.5f) < 0.01f, "speed boost");
        boost.Dispose();
        Check(Mathf.Abs(scout.Speed - speed) < 0.01f, "remove boost");
        Ok(guard.RadiationProtection(true), "shield mod");
        Ok(guard.Shield(true), "activate shield");
        Check(guard.Shielded && guard.ProtectedFromRadiation && guard.ShieldHealth > 0, "shield active");
        Ok(guard.Shield(false), "deactivate shield");
        Ok(guard.Stealth(true), "stealth");
        Check(guard.Hidden, "hidden");
        Ok(guard.Stealth(false), "reveal");
        Ok(guard.Sonic(true), "sonic");
        Check(guard.SonicActive, "pulse active");
        Ok(guard.Sonic(false), "stop sonic");
        Ok(guard.Charge(DroneUpgradeType.Sonic, 0), "discharge");
        Check(!guard.Sonic(true).Succeeded, "sonic battery empty");
        Ok(gun.Restock(DroneUpgradeType.AreaSensor, 2), "motion charges");
        var quiet = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        Ok(gun.Motion(true), "motion");
        Check(gun.Room.Motion != MotionReading.Inactive, "motion reading");
        var active = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        var readings = Array.ConvertAll(World.Rooms, room => room.Motion);
        Ok(gun.Motion(false), "pause motion");
        Ok(active.Restore(), "restore motion");
        var sensor = (AreaSensorUpgrade)gun.Upgrade(DroneUpgradeType.AreaSensor);
        Log("restored motion active " + sensor.IsActivated + " reading " + gun.Room.Motion);
        Check(sensor.IsActivated && gun.Room.Motion != MotionReading.Inactive, "active sensor left display disabled");
        var rooms = World.Rooms;
        for (int i = 0; i < rooms.Length; i++)
            Check(readings[i] == rooms[i].Motion, "restored reading for " + rooms[i].Label);
        Ok(active.Restore(), "repeat sensor restore");
        Ok(quiet.Restore(), "restore inactive motion");
        Check(!sensor.IsActivated && gun.Room.Motion == MotionReading.Inactive, "stale motion display");
        Ok(active.Restore(), "resume motion");
        Log("motion " + gun.Room.Motion + ", shield, stealth, sonic and boosts passed");
        Ok(gun.Motion(false), "motion off");
        Check(gun.Room.Motion == MotionReading.Inactive, "restored sensor retained duplicate displays");
        var terminal = Devices.Terminals[0];
        Ok(terminal.Room.Discover(), "teleport target");
        var away = Array.FindAll(World.Rooms, r => !r.IsBoardingVessel);
        var origin = scout.Room.Native;
        Ok(away[0].Discover(), "discover first teleport candidate");
        Ok(away[1].Discover(), "discover second teleport candidate");
        string label = away[1].Native.Label;
        away[1].Native.Label = away[0].Native.Label;
        var ambiguous = scout.Teleport(away[1]);
        away[1].Native.Label = label;
        Check(!ambiguous.Succeeded && scout.Room.Native == origin && scout.TeleportReady,
            "ambiguous teleport moved drone to " + scout.Room.Label);
        Ok(scout.Teleport(terminal.Room), "teleport");
        Check(!scout.TeleportReady, "teleporter cooldown");
        Check(!scout.SwapUpgrade(1, guard, 1).Succeeded && scout.Upgrade(DroneUpgradeType.Scanner) != null,
            "out-of-reach swap");
        Ok(Loot.Place(scout.Room, scout.Room.Center, out var salvage, true), "hidden scrap");
        Ok(scout.ScanSalvage(), "scan salvage");
        Check(salvage.Visible || salvage.Native.WasScanned, "hidden loot detected");
        Ok(terminal.Damage(9999), "break terminal");
        scout.Native.MoveToPosition(terminal.Native.transform.position + Vector3.right * 0.4f);
        Ok(scout.FieldRepair((IBreakable)terminal.Native, useKit: DroneAbilities.Available(DroneUpgradeType.Repair)), "field repair");
        Check(!terminal.Destroyed, "restored terminal");
        Log("teleport, hidden loot and field repair passed");
        Check(Api.Supports("turrets"), "turret patch");
        Ok(gun.Restock(DroneUpgradeType.BruteTurret, 10), "reload");
        Ok(gun.Teleport(terminal.Room), "gun placement");
        Ok(gun.SetTurret(true, true), "safety");
        Check(gun.TurretSafety && gun.Bullets == 10, "gun on safe");
        Ok(Enemies.Spawn(EnemyKind.Brute, terminal.Room, out var first), "first turret target");
        Ok(Enemies.Spawn(EnemyKind.PatrolBot, terminal.Room, out var second), "second turret target");
        // Place both enemies inside the native 90-degree firing cone.
        gun.Native.MoveToPosition(terminal.Room.Center - Vector3.up);
        gun.Native.RotateForced(Quaternion.identity);
        var muzzle = gun.Native.transform;
        first.Native.SetPosition(muzzle.position + muzzle.up * 1.4f + muzzle.right * 0.6f);
        second.Native.SetPosition(muzzle.position + muzzle.up * 1.4f - muzzle.right * 0.6f);
        Turrets.Aiming.Subscribe(mod, shot =>
        {
            if (shot.Shooter.PersistentId != gun.PersistentId || shot.AimAt(gun.Native)) return;
            shotsAimed++;
            foreach (var option in shot.Candidates)
                if (option != shot.Original && shot.AimAt(option)) { shotsRedirected++; break; }
        });
        Ok(gun.SetTurret(true), "arm gun");
    }

    private void CheckTurret()
    {
        var gun = World.FindDroneById(carriers[2]);
        Log("native bullets " + gun.Bullets + " aimed " + shotsAimed + " redirects " + shotsRedirected);
        Check(gun.Bullets < 10 && shotsAimed > 0 && shotsRedirected > 0, "turret fire");
        Ok(gun.SetTurret(false), "disarm");
        Check(!gun.TurretArmed, "gun idle");
    }
}
