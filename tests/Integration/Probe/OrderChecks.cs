using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private DroneHandle worker, hacker;
    private PowerInletHandle generator;
    private ActionResult connection;
    private DeviceHandle access;
    private DoorHandle pryTarget;
    private DroneHandle wreck;
    private ShipUpgradeInGameObject hardware;
    private LootHandle firstPile, secondPile;
    private EntityKey pileKey;
    private int priorScrap, priorFuel;
    private float workStart;
    private bool testingPowerRace = true, resumedPump;
    private IDisposable stopOnStart;
    private bool stoppedOnStart, testingPumpRace, pumpStunned;
    private FuelAccess fuelSource;
    private MissionCheckpoint beforeGather, towing;
    private string finishedOrders = "";
    private bool reachedWreck;

    private void CheckOrderQueue()
    {
        Navigation.OrderFinished.Subscribe(mod, step =>
        {
            finishedOrders += step.Order.Kind + "/" + step.Result.Status + " ";
            Log("finished " + step.Order.Kind + " " + step.Result);
            if (step.Order.Kind == DroneOrderKind.Tow)
            {
                reachedWreck = ReferenceEquals(step.Drone.TowTarget, wreck.Native);
                towing = MissionCheckpoint.Capture(CheckpointParts.Equipment);
            }
        });
        var first = DroneOrder.Generator(true);
        var idle = MissionCheckpoint.Capture(CheckpointParts.Routes);
        Ok(worker.QueueOrders(first), "queue generator");
        Ok(worker.QueueOrders(DroneOrder.Generator(false)), "append order");
        Check(!worker.QueueOrders(null).Succeeded && !worker.QueueOrders(new DroneOrder[1025]).Succeeded &&
            !worker.QueueOrders(first, null).Succeeded && worker.PendingOrders.Length == 2 &&
            worker.PendingOrders[0] == first, "invalid append changed existing orders");
        Ok(idle.Restore(), "discard local orders");
        Check(worker.PendingOrders.Length == 0 && finishedOrders == "", "route restore replayed orders");
        Ok(worker.QueueOrders(first, DroneOrder.Generator(false)), "queue for cancellation");
        Ok(worker.CancelMovement(), "stop queued orders");
        Check(worker.PendingOrders.Length == 0 && finishedOrders == "Generator/Cancelled ", "order cancellation");
    }

    private void PrepareOrders(LocalPlayer player)
    {
        var kit = new[] { DroneUpgradeType.Generator, DroneUpgradeType.Gatherer, DroneUpgradeType.Pry,
            DroneUpgradeType.Interface, DroneUpgradeType.Tow, DroneUpgradeType.Scanner };
        for (int i = 0; i < kit.Length; i++)
        {
            var member = player.Drones[i / 3];
            carriers[i / 3] = member.InternalID;
            Ok(DroneAbilities.Grant(kit[i], out var item), "grant " + kit[i]);
            Ok(Cargo.Equip(member, i % 3, item), "install " + kit[i]);
        }
    }

    private static void PlaceOperator(DroneHandle actor, RoomHandle room, Vector3 position)
    {
        Ok(room.Discover(), "discover work area");
        Ok(room.SetExplored(true), "explore work area");
        Ok(room.Scan(false), "locate equipment");
        actor.Native.CurrentRoom = room.Native;
        actor.Native.CurrentCorridor = null;
        actor.Native.MoveToPosition(position);
    }

    private void BeginOrders()
    {
        Check(Api.Supports("drone-orders"), "approach hooks");
        worker = World.FindDroneById(carriers[0]);
        hacker = World.FindDroneById(carriers[1]);
        var source = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Inlet != null && !r.Inlet.IsPowered);
        generator = source.Inlet;
        PlaceOperator(worker, source, source.Center);
        CheckOrderQueue();
        stopOnStart = GameActions.Before.Subscribe(mod, request =>
        {
            if (request.Name != "drone.generator") return;
            stoppedOnStart = worker.CancelMovement().Succeeded;
        });
        Ok(worker.QueueOrders(DroneOrder.Generator(true)), "cancel during dispatch");
        Ok(MissionControl.SetSpeed(2), "order speed");
        workStart = Time.time;
    }

    private void BeginConnections()
    {
        Ok(worker.Follow(new RouteStop(generator.Room)), "initial route");
        Ok(worker.Generator(true), "replace route with approach");
        Check(worker.MovementState == "MoveAndExecuteCommand" && Navigation.QueueFor(worker) == null, "route superseded");
        Ok(worker.Generator(false), "cancel generator approach");
        Check(worker.MovementState == "Idle", "pending generator still walking");
        connection = worker.Generator(true);
        Ok(generator.SetPower(true), "another supplier started first");
        Log("generator " + connection + " state " + worker.MovementState + " power " + generator.IsPowered);
        access = Devices.Terminals[0];
        PlaceOperator(hacker, access.Room, access.Room.Center);
        Ok(access.Room.SetPower(true), "power terminal");
        Ok(hacker.Interface(true), "first terminal order");
        Ok(hacker.Interface(false), "cancel terminal order");
        Check(hacker.MovementState == "Idle" && !access.Connected, "pending interface still walking");
        Ok(hacker.Interface(true), "approach terminal");
        workStart = Time.time;
    }

    private bool CheckOrders()
    {
        if (stopOnStart != null)
        {
            if (!stoppedOnStart && Time.time - workStart < 10) return false;
            stopOnStart.Dispose();
            stopOnStart = null;
            Check(stoppedOnStart && worker.PendingOrders.Length == 0 && !generator.IsPowered &&
                worker.MovementState == "Idle", "cancelled generator order still started " + worker.MovementState);
            BeginConnections();
            return false;
        }
        if (testingPowerRace)
        {
            Ok(connection, "race approach");
            if (Time.time - workStart < 10 && worker.MovementState != "Idle") return false;
            Check(worker.MovementState == "Idle" && generator.IsPowered &&
                !worker.Upgrade(DroneUpgradeType.Generator).IsActivated, "arrival disconnected the other supplier");
            Ok(generator.SetPower(false), "free inlet");
            PlaceOperator(worker, generator.Room, generator.Room.Center);
            connection = worker.QueueOrders(DroneOrder.Generator(true));
            testingPowerRace = false;
            workStart = Time.time;
            return false;
        }
        if (frames < 10 || Time.time - workStart < 10 && (!generator.IsPowered || !access.Connected ||
            worker.PendingOrders.Length != 0)) return false;
        Check(generator.IsPowered && worker.Upgrade(DroneUpgradeType.Generator).IsActivated && worker.PendingOrders.Length == 0,
            "generator not connected after approach, state " + worker.MovementState);
        Ok(connection, "approach generator");
        Check(access.Connected && hacker.Upgrade(DroneUpgradeType.Interface).IsActivated, "interface did not connect");
        var running = MissionCheckpoint.Capture(CheckpointParts.Equipment | CheckpointParts.Environment);
        Ok(hacker.Interface(false), "disconnect terminal");
        Ok(worker.Generator(false), "disconnect generator");
        Check(!generator.IsPowered && !access.Connected, "stale device link");
        Ok(running.Restore(), "restore generator and interface");
        Check(generator.IsPowered && worker.Upgrade(DroneUpgradeType.Generator).IsActivated, "lost generator link");
        Check(access.Connected && hacker.Upgrade(DroneUpgradeType.Interface).IsActivated, "lost terminal connection");
        Ok(worker.Generator(false), "disconnect restored generator");
        Ok(hacker.Interface(false), "disconnect restored interface");
        Check(!generator.IsPowered && !access.Connected, "stale device after restore");
        pryTarget = Array.Find(worker.Room.Doors, d => !d.IsAirlock && d.State == DoorState.Closed && !d.IsWelded);
        Check(pryTarget != null, "closed door");
        Ok(worker.QueueOrders(DroneOrder.Navigate(worker.Room, 5), DroneOrder.Pry(pryTarget),
            DroneOrder.Interface(true), DroneOrder.Generator(true)), "navigate, pry and fail on missing interface");
        workStart = Time.time;
        Ok(World.SpawnSalvage(access.Room, true, out wreck), "create salvage");
        var unit = UnityEngine.Object.Instantiate(ResourceManager.ShipUpgradeObjectPrefab);
        hardware = unit.GetComponent<ShipUpgradeInGameObject>();
        hardware.ThisUpgrade = ShipUpgradeFactory.CreateUpgrade(ShipUpgradeType.PowerManager);
        hardware.roomLocation = generator.Room.Native;
        hardware.ShipUpgradeStatus = ShipUpgradeInGameObject.ShipUpgradeStatusEnum.Loose;
        hardware.MoveToPosition(generator.Room.Center);
        DungeonManager.Instance.ShipUpgrades.Add(hardware);
        var fuel = Array.Find(World.Rooms, r => r.ItemsOfType<FuelAccess>().Length > 0);
        Ok(Loot.Place(fuel, fuel.Center + Vector3.right, out firstPile), "first scrap");
        Ok(Loot.Place(fuel, fuel.Center - Vector3.right, out secondPile), "second scrap");
        pileKey = firstPile.Key;
        Check(pileKey != null, "missing scrap identity");
        var piles = DungeonManager.Instance.LootItems;
        var pile = firstPile.Native;
        int index = Array.IndexOf(piles, pile);
        piles[index] = null;
        try
        {
            Check(!firstPile.IsCurrent && MissionEntities.Resolve(pileKey) == null &&
                MissionEntities.Identify(pile) == null, "detached scrap still resolves");
            bool rejected = false;
            try { MissionEntities.Bind(pileKey, pile); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "detached scrap can be bound");
        }
        finally { piles[index] = pile; }
        Check(firstPile.IsCurrent && MissionEntities.Resolve(pileKey) == pile, "restored scrap lost its binding");
        return true;
    }

    private bool CheckPry()
    {
        if (frames < 10 || Time.time - workStart < 18 && worker.PendingOrders.Length != 0) return false;
        Check(pryTarget.State == DoorState.Open, "pry state " + worker.MovementState + " trying " +
            pryTarget.Native.IsTryingToOpen + " partial " + pryTarget.IsPartial);
        Log("door pried after " + (Time.time - workStart) + " s, " + frames + " frames");
        Check(worker.PendingOrders.Length == 0 && !generator.IsPowered && finishedOrders ==
            "Generator/Cancelled Generator/Cancelled Generator/Success Navigate/Success Pry/Success Interface/Unavailable ",
            "order sequence or failed-step cleanup " + finishedOrders);
        var fuel = firstPile.Room;
        PlaceOperator(worker, fuel, fuel.Center);
        var spare = DroneUpgradeFactory.CreateUpgradeInstance(DroneUpgradeType.Gatherer);
        Check(worker.Native.AddDroneUpgrade(2, spare) && worker.Native.GetUpgrades(DroneUpgradeType.Gatherer).Count == 2,
            "second gatherer fixture");
        fuelSource = fuel.ItemsOfType<FuelAccess>()[0];
        fuelSource.countPropulsionFuel = 1;
        fuelSource.countJumpFuel = 0;
        priorScrap = worker.Scrap;
        priorFuel = worker.PropulsionFuel;
        beforeGather = MissionCheckpoint.Capture(CheckpointParts.Drones | CheckpointParts.Equipment |
            CheckpointParts.Environment | CheckpointParts.Routes);
        fuelSource.Stun(5, 5);
        Check(!worker.GatherAll().Succeeded && !worker.IsGathering && !worker.IsPumpingFuel,
            "started gathering at an offline pump");
        Ok(beforeGather.Restore(), "restore working fuel source");
        PlaceOperator(worker, fuel, fuel.Center + Vector3.right * 2);
        Ok(worker.GatherAll(), "first gathering approach");
        Ok(worker.CancelMovement(), "interrupt gathering");
        Check(!worker.IsGathering && !worker.IsPumpingFuel, "abandoned gatherer still busy");
        testingPumpRace = true;
        Ok(worker.QueueOrders(DroneOrder.GatherAll(), DroneOrder.Interface(true)), "approach pump");
        workStart = Time.time;
        return true;
    }

    private bool CheckGathering()
    {
        if (testingPumpRace)
        {
            if (!pumpStunned && worker.MovementState == "MoveAndExecuteCommand")
            {
                fuelSource.Stun(30, 30);
                pumpStunned = true;
            }
            if (worker.PendingOrders.Length != 0 && !worker.IsPumpingFuel && Time.time - workStart < 12) return false;
            Check(pumpStunned && worker.PendingOrders.Length == 0 && finishedOrders.EndsWith("GatherAll/Cancelled ") &&
                !worker.IsGathering && !worker.IsPumpingFuel && worker.PropulsionFuel == priorFuel &&
                fuelSource.countPropulsionFuel == 1, "pump failed during approach " + finishedOrders + worker.MovementState);
            testingPumpRace = false;
            Ok(beforeGather.Restore(), "return to pump");
            Ok(worker.GatherAll(), "gather fuel and scrap");
            workStart = Time.time;
            return false;
        }
        if (!resumedPump && worker.IsPumpingFuel)
        {
            var pumping = MissionCheckpoint.Capture(beforeGather.Parts);
            int stored = worker.PropulsionFuel, left = fuelSource.countPropulsionFuel;
            Ok(beforeGather.Restore(), "restore before pumping");
            Check(!worker.IsPumpingFuel && !worker.IsGathering, "phantom gatherer");
            Ok(pumping.Restore(CheckpointParts.Drones), "actor-only transfer");
            Check(!worker.IsPumpingFuel && !worker.IsGathering, "pump started without equipment");
            var bag = (GathererUpgrade)worker.Upgrade(DroneUpgradeType.Gatherer);
            bag.propulsionFuel += 2;
            fuelSource.countPropulsionFuel += 3;
            Ok(pumping.Restore(), "restore mid-pump");
            Check(worker.IsPumpingFuel && worker.IsGathering && worker.PropulsionFuel == stored &&
                fuelSource.countPropulsionFuel == left, "pump linkage or totals");
            resumedPump = true;
            Ok(hacker.QueueOrders(DroneOrder.Tow(wreck.Native), DroneOrder.ReleaseTow()), "tow and release");
        }
        if (frames < 10 || Time.time - workStart < 25 && (firstPile.IsCurrent || secondPile.IsCurrent ||
            worker.IsGathering || worker.IsPumpingFuel || hacker.PendingOrders.Length > 0)) return false;
        Log("collected scrap " + (worker.Scrap - priorScrap) + " fuel " + (worker.PropulsionFuel - priorFuel) +
            " state " + worker.MovementState + " tow " + reachedWreck);
        Check(resumedPump && worker.Scrap >= priorScrap + 2 && worker.PropulsionFuel == priorFuel + 1 &&
            !worker.IsGathering && !worker.IsPumpingFuel && !firstPile.IsCurrent && !secondPile.IsCurrent, "native gather sequence");
        Check(MissionEntities.Resolve(pileKey) == null, "collected pile still resolves");
        Check(reachedWreck && hacker.TowTarget == null && finishedOrders.EndsWith("Tow/Success ReleaseTow/Success "),
            "tow approach or release failed " + finishedOrders);
        var released = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        Ok(towing.Restore(), "restore active tow");
        Check(hacker.Upgrade(DroneUpgradeType.Tow).IsActivated && ReferenceEquals(hacker.TowTarget, wreck.Native) &&
            wreck.Native.IsBeingTowed && !wreck.Native.CanBeTowed, "incomplete tow linkage");
        Ok(released.Restore(), "restore released tow");
        Check(hacker.TowTarget == null && !wreck.Native.IsBeingTowed && wreck.Native.CanBeTowed &&
            !hacker.Upgrade(DroneUpgradeType.Tow).IsActivated, "stale tow linkage");
        Ok(towing.Restore(), "reconnect tow");
        Ok(hacker.ReleaseTow(), "release restored tow");
        Check(hacker.TowTarget == null && !wreck.Native.IsBeingTowed, "restored tow cannot release");
        Ok(released.Restore(), "clear towing checkpoint");
        Check(Array.IndexOf(World.TowTargets, hardware) >= 0 && Array.IndexOf(World.TowTargets, wreck.Native) >= 0,
            "missing tow targets");
        // Keep the approach clear of the released wreck and the defense turret.
        PlaceOperator(hacker, generator.Room, generator.Room.Center + Vector3.right * 2);
        Ok(hacker.Tow(hardware), "approach loose ship upgrade");
        workStart = Time.time;
        return true;
    }

    private bool CheckHardwareTow()
    {
        if (Time.time - workStart < 12 && hacker.TowTarget == null) return false;
        var key = MissionEntities.Identify(hardware);
        Log("upgrade tow " + hardware.TowId + " key " + key + " identity " + (MissionEntities.Resolve(key) == hardware) +
            " distance " + Vector3.Distance(hacker.Native.transform.position, hardware.transform.position) +
            " movement " + hacker.MovementState + " target " + hacker.TowTarget?.TowId +
            " flags " + hardware.IsBeingTowed + "/" + hardware.CanBeTowed + " listed " + Array.IndexOf(World.TowTargets, hardware));
        Check(ReferenceEquals(hacker.TowTarget, hardware) && hardware.IsBeingTowed &&
            Array.IndexOf(World.TowTargets, hardware) < 0 && key?.Kind == EntityKind.ShipUpgrade &&
            MissionEntities.Resolve(key) == hardware, "loose upgrade tow identity");
        var linked = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        var position = hardware.transform.position;
        Ok(hacker.ReleaseTow(), "release loose ship upgrade");
        hardware.MoveToPosition(position + Vector3.right);
        Ok(linked.Restore(), "restore loose ship upgrade");
        Check(ReferenceEquals(hacker.TowTarget, hardware) && hardware.IsBeingTowed && !hardware.CanBeTowed &&
            hardware.transform.position == position, "loose ship upgrade link or pose");
        Ok(hacker.ReleaseTow(), "release restored upgrade");
        DungeonManager.Instance.ShipUpgrades.Remove(hardware);
        Check(MissionEntities.Resolve(key) == null && hacker.Tow(hardware).Status == ActionStatus.Stale,
            "removed ship upgrade still usable");
        var room = worker.Room;
        PlaceOperator(worker, room, room.Center);
        priorScrap = worker.Scrap;
        Ok(Loot.Place(room, room.Center + Vector3.right * 2, out firstPile), "queued scrap one");
        Ok(Loot.Place(room, room.Center - Vector3.right * 2, out secondPile), "queued scrap two");
        workStart = Time.time;
        return true;
    }

    private bool CheckGatherStop()
    {
        if (frames < 5) return false;
        if (worker.PendingOrders.Length == 0)
            Ok(worker.QueueOrders(DroneOrder.GatherAll(), DroneOrder.Interface(true)), "interruptible gather queue");
        if (!worker.IsGathering && Time.time - workStart < 8) return false;
        Check(worker.IsGathering && !worker.IsPumpingFuel, "queued gather never started");
        worker.Native.StopPriorNavigation();
        Check(!worker.IsGathering, "native stop left gatherer running");
        return true;
    }

    private bool CheckGatherRestart()
    {
        if (worker.PendingOrders.Length != 0 && Time.time - workStart < 10) return false;
        Check(finishedOrders.EndsWith("GatherAll/Cancelled "), "native stop advanced queue " + finishedOrders);
        Ok(worker.QueueOrders(DroneOrder.GatherAll(), DroneOrder.Interface(true)), "gather then fail");
        workStart = Time.time;
        return true;
    }

    private bool CheckGatherQueue()
    {
        if (worker.PendingOrders.Length != 0 && Time.time - workStart < 25) return false;
        Check(finishedOrders.EndsWith("GatherAll/Cancelled GatherAll/Success Interface/Unavailable ") &&
            worker.Scrap >= priorScrap + 2 && !firstPile.IsCurrent && !secondPile.IsCurrent &&
            !worker.IsGathering && worker.PendingOrders.Length == 0, "gather queue did not finish " + finishedOrders);
        return true;
    }

    private RoomHandle afterPump;
    private int priorJump;
    private bool sawPump, moveRejected;

    private void BeginNativeGather(bool all)
    {
        var room = Array.Find(World.Rooms, r => r.Native == fuelSource.roomLocation);
        var door = Array.Find(room.Doors, d => !d.IsAirlock && !d.IsWelded);
        afterPump = Array.Find(door.Rooms, r => r.Native != room.Native);
        Ok(afterPump.Discover(), "reveal navigation target");
        Ok(door.SetPower(true), "power route from pump");
        Ok(door.Open(), "open route from pump");
        PlaceOperator(worker, room, all ? room.Center + Vector3.right * 2 : fuelSource.transform.position);
        fuelSource.countPropulsionFuel = 1;
        fuelSource.countJumpFuel = 1;
        priorFuel = worker.PropulsionFuel;
        priorJump = worker.JumpFuel;
        priorScrap = worker.Scrap;
        sawPump = false;
        if (all) Terminal.Output.Subscribe(mod, line => moveRejected |= line.Text.Contains("gathering fuel - cannot move"));
        workStart = Time.time;
        string command = "gather " + worker.Number + (all ? " all" : "") + "; navigate " + worker.Number + " " + afterPump.Label;
        Ok(Terminal.Execute(command), command);
    }

    private bool CheckNativeGather(bool all)
    {
        Check(!moveRejected, "queued movement ran during fuel collection");
        if (worker.IsPumpingFuel && !sawPump)
        {
            sawPump = true;
            Ok(Loot.Place(worker.Room, worker.Room.Center + Vector3.right, out firstPile), "scrap discovered during pumping");
        }
        if (worker.IsPumpingFuel) firstPile.Native.Scanned();
        if (Time.time - workStart < 25 && (worker.Room?.Native != afterPump.Native || worker.MovementState != "Idle"))
            return false;
        Check(sawPump && !worker.IsPumpingFuel && !worker.IsGathering && worker.Room?.Native == afterPump.Native &&
            worker.PropulsionFuel == priorFuel + 1 && worker.JumpFuel == priorJump + 1 &&
            worker.Scrap == priorScrap + (all ? 1 : 0), "native gather chain failed, all=" + all);
        Log("native " + (all ? "gather all" : "gather") + " completed before navigation to " + afterPump.Label);
        return true;
    }
}
