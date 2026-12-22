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
        Ok(carrier.Retrieve(DroneUpgradeType.Trap, out int count), "collect trap");
        Check(count == 1 && !testTrap.IsCurrent && inventory.Quantity == charges + 1, "trap restored");
        Log("probe link events " + links + " motion " + testSensor.Motion + " trap charges " + inventory.Quantity);
        Ok(testStun.Detonate(), "stun detonation");
    }

    private void PrepareAbilities(LocalPlayer player)
    {
        Log("upgrade definitions " + string.Join(", ", DroneUpgradeFactory.UpgradeDefinitions.ConvertAll(d => d.Type.ToString()).ToArray()));
        var gear = scenario == "campaign-drops" ?
            new[] { DroneUpgradeType.Sensor, DroneUpgradeType.Probe, DroneUpgradeType.Trap,
                DroneUpgradeType.Lure, DroneUpgradeType.ProximityMine, DroneUpgradeType.Stun } :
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

    private void CheckAbilities()
    {
        var scout = World.FindDroneById(carriers[0]);
        var guard = World.FindDroneById(carriers[1]);
        var gun = World.FindDroneById(carriers[2]);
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
        Ok(gun.Motion(true), "motion");
        Check(gun.Room.Motion != MotionReading.Inactive, "motion reading");
        Log("motion " + gun.Room.Motion + ", shield, stealth, sonic and boosts passed");
        Ok(gun.Motion(false), "motion off");
        var terminal = Devices.Terminals[0];
        Ok(terminal.Room.Discover(), "teleport target");
        Ok(scout.Teleport(terminal.Room), "teleport");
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
