using System;
using System.Collections.Generic;
using System.Linq;
using DuskersAPI;

// The game broadcasts an ExecutedCommand carrying the original definition.
interface ICommandable
{
    List<CommandDefinition> QueryAvailableCommands();
    List<CommandDefinition> QueryContextCommands();
    void ExecuteCommand(ExecutedCommand command, bool partOfMultiCommand);
}

record CommandDefinition(string CommandName, string Description = "", string Example = "");

class ExecutedCommand(CommandDefinition definition)
{
    public CommandDefinition Command = definition;
    public bool Handled;
    public bool RequestConfirmation, RequestConfirmed = false;
    public List<string> Arguments = new();
    public List<int> DroneNumbers = new();
    public string RawCommandLine;
}

enum ConsoleMessageType { Info, Warning, Error }

class ConsoleWindow3 : UnityObject
{
    public static ConsoleWindow3 Instance;
    public List<ICommandable> Providers = new();
    public List<(string, ConsoleMessageType)> Replies = new();
    public void AddCommandableObject(ICommandable provider) => Providers.Add(provider);
    public void RemoveCommandableObject(ICommandable provider) => Providers.Remove(provider);
    public static void SendConsoleResponse(string message, ConsoleMessageType type) =>
        Instance.Replies.Add((message, type));
}

static class CommandHelper
{
    private static Dictionary<string, List<CommandDefinition>> _commandLookup;
    public static void Initialize() => _commandLookup ??= new() { ["Upgrade"] = new() { new("Scan") } };
    private static readonly List<CommandDefinition> aliases = new();
    public static List<CommandDefinition> GetAliasCommands() => aliases;
}

static class CommandTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    public static void CheckAliases(ModContext first, ModContext second)
    {
        using var a = Aliases.Register(first, "roster", "greet $1;greet $2");
        using var b = Aliases.Register(second, "pair", "roster $*");
        Check(Aliases.Expand("pair 1 2", out string text) && text == "greet 1;greet 2", "Alias substitution");
        Check(!Aliases.Expand("pair 1", out _) && Aliases.Expand("greet 1; ", out text) && text == "greet 1; ",
            "Missing argument or altered native line");
        Throws<InvalidOperationException>(() => Aliases.Register(first, "GREET", "roster 1 2"));
        Throws<InvalidOperationException>(() => Terminal.Register("other", "pAir", "", "", _ => { }));
        Throws<ArgumentException>(() => b.Set("two\nlines"));
        a.Set("PAIR $*");
        Check(!Aliases.Expand("pair 1 2", out _), "Alias cycle");
        a.Set("greet $*");
        CommandHelper.GetAliasCommands().Add(new("ROSTER"));
        Check(!a.Active && Aliases.Expand("roster 1", out text) && text == "roster 1", "Player alias shadowed");
        CommandHelper.GetAliasCommands().Clear();
        using var occupied = Aliases.Register(first, "scan", "greet");
        Check(!occupied.Active && a.Active, "Inactive upgrade alias conflict");
        b.Dispose();
        Throws<ObjectDisposedException>(() => b.Set("expired"));
        Console.WriteLine("Alias edits, collision handling, expansion and loop guards passed.");
    }

    private static void CheckConfirmations(ICommandable provider)
    {
        var fleet = DroneManager.Instance;
        var first = fleet.dronesList[0];
        var second = fleet.dronesList[1];
        int accepted = 0;
        bool fail = false;
        IDisposable Register() => Terminal.Register("two", "review", "", "", context =>
        {
            if (context.Confirm("Confirm this target?")) accepted++;
            if (fail) throw new Exception("Request failed");
        });
        ExecutedCommand Submit(bool repeated, bool sequence = false, params int[] targets)
        {
            var definition = provider.QueryAvailableCommands().Single(c => c.CommandName == "review");
            var command = new ExecutedCommand(definition)
            {
                RequestConfirmed = repeated, RawCommandLine = targets.Length == 0 ? "review" : "review 1",
                DroneNumbers = new(targets)
            };
            provider.ExecuteCommand(command, sequence);
            Check(command.Handled, "Review command missing");
            return command;
        }
        using (Register())
        {
            Check(Submit(false).RequestConfirmation, "Missing prompt");
            // No monitor tick between commands. The selected drone changes within the cache interval.
            fleet.CurrentDrone = second;
            Check(Submit(true).RequestConfirmation && accepted == 0, "Implicit target changed during confirmation");
            Check(Submit(true).RequestConfirmed && accepted == 1, "Same implicit target rejected");
            Submit(false, false, 1);
            fleet.CurrentDrone = first;
            Check(Submit(true, false, 1).RequestConfirmed && accepted == 2, "Explicit target changed with selection");
            Submit(false, false, 1);
            fleet.dronesList[0] = new Drone { Id = 93, DroneNumber = 1 };
            Check(Submit(true, false, 1).RequestConfirmation && accepted == 2, "Replacement inherited confirmation");
            fleet.dronesList[0] = first;
            Submit(false, false, 1);
            Check(Submit(true, false, 2).RequestConfirmation && accepted == 2, "Changed parsed target accepted");
            Check(!Submit(true, true, 2).RequestConfirmation && accepted == 2, "Confirmed in sequence");
            Submit(false);
        }
        using (Register())
        {
            Check(Submit(true).RequestConfirmation && accepted == 2, "Replaced handler inherited confirmation");
            fail = true;
            Check(!Submit(false).RequestConfirmation, "Failed handler left a pending confirmation");
            fail = false;
            Check(Submit(true).RequestConfirmation && accepted == 2, "Accepted a failed request");
        }
    }

    public static void Run()
    {
        var errors = new List<Exception>();
        Mission.ReportError = errors.Add;
        var monitor = new MissionMonitor();
        foreach (string name in new[] { null, "", "1", "two words", "x;y", "h", "help", "Clear", "D12", "a1" })
            Throws<ArgumentException>(() => Terminal.Register("mod", name, "", "", _ => { }));
        Throws<ArgumentNullException>(() => Terminal.Register("mod", "fleet", "", "", null));

        CommandContext received = null;
        int calls = 0;
        var first = Terminal.Register("one", "Fleet", "Fleet status", "fleet 1", context =>
        {
            received = context;
            calls++;
            context.Reply("ready");
            context.Alert("low health");
        });
        Throws<InvalidOperationException>(() => Terminal.Register("two", "FLEET", "", "", _ => { }));
        var scan = Terminal.Register("two", "scan", "", "", _ => calls++);
        var console = ConsoleWindow3.Instance = new ConsoleWindow3();
        monitor.Update(0);
        Check(console.Providers.Count == 0, "Registered outside a mission");
        var dungeon = DungeonManager.Instance = new DungeonManager { rooms = new[] { new Room() } };
        var drone = new Drone { Id = 10, DroneNumber = 1 };
        DroneManager.Instance = new DroneManager
        {
            dronesList = new() { drone, new Drone { Id = 11, DroneNumber = 2 } }, CurrentDrone = drone
        };
        monitor.Update(1);
        monitor.Update(2);
        var provider = console.Providers.Single();
        var commands = provider.QueryAvailableCommands();
        var fleet = commands.Single();
        Check(fleet == new CommandDefinition("fleet", "Fleet status", "fleet 1"), "Wrong help metadata");
        commands.Add(new CommandDefinition("global"));
        Check(provider.QueryContextCommands().Single() == fleet && errors.Count == 1,
            "Help mutated the registry or built-in conflict repeated");

        var foreign = new ExecutedCommand(fleet with { });
        provider.ExecuteCommand(foreign, false);
        Check(!foreign.Handled && calls == 0, "Claimed another provider's command");
        var input = new ExecutedCommand(fleet)
        {
            DroneNumbers = new() { 1, 2 }, Arguments = new() { "status" }, RawCommandLine = "fleet status 1 2"
        };
        CommandHelper.GetAliasCommands().Add(new("FLEET"));
        provider.ExecuteCommand(input, false);
        Check(!input.Handled && provider.QueryAvailableCommands().Count == 0 && errors.Count == 2,
            "Reloaded alias did not take precedence");
        CommandHelper.GetAliasCommands().Clear();

        var broken = Terminal.Register("two", "broken", "", "", _ => throw new Exception("test"));
        var failure = new ExecutedCommand(provider.QueryAvailableCommands().Single(c => c.CommandName == "broken"));
        provider.ExecuteCommand(failure, false);
        Check(failure.Handled && errors.Last().InnerException?.Message == "test" &&
            errors.Last().Message.Contains("two") && console.Replies.Single().Item2 == ConsoleMessageType.Error,
            "Broken handler was not isolated or attributed");
        provider.ExecuteCommand(input, true);
        provider.ExecuteCommand(input, true);
        Check(input.Handled && calls == 1 && received.Name == "fleet" && received.IsPartOfSequence &&
            received.RawCommandLine == input.RawCommandLine && received.Arguments.Single() == "status" &&
            received.DroneNumbers.SequenceEqual(new[] { 1, 2 }), "Command dispatch lost parsed arguments");
        Check(console.Replies[1] == ("ready", ConsoleMessageType.Info) &&
            console.Replies[2] == ("low health", ConsoleMessageType.Warning), "Reply types lost");
        Throws<InvalidOperationException>(() => received.Reply("late"));
        Check(received.TryGetDrones(out var both) && both.Count == 2 && both[1].Number == 2,
            "Explicit targets did not resolve");

        bool visible = false;
        int accepted = 0;
        using (Terminal.Register("one", "health", "", "health 1", context =>
        {
            if (context.CheckArgumentCount(0, 0) && context.TryGetDrones(out var targets))
                accepted += targets.Single().Number;
        }, mission => visible && mission.SelectedDrone != null))
        {
            Check(provider.QueryAvailableCommands().Count == 2, "Hidden command suggested");
            visible = true;
            var health = provider.QueryContextCommands().Single(c => c.CommandName == "health");
            provider.ExecuteCommand(new ExecutedCommand(health), false);
            provider.ExecuteCommand(new ExecutedCommand(health) { DroneNumbers = new() { 2 } }, false);
            Check(accepted == 3, "Selection fallback or explicit target failed");
            provider.ExecuteCommand(new ExecutedCommand(health) { DroneNumbers = new() { 1, 99 } }, false);
            Check(console.Replies.Last().Item1 == "Unknown drone: 99", "Invalid target silently accepted");
            provider.ExecuteCommand(new ExecutedCommand(health) { Arguments = new() { "extra" } }, false);
            Check(console.Replies.Last().Item1 == "Usage: health 1", "Missing usage example");
            visible = false;
            provider.ExecuteCommand(new ExecutedCommand(health), false);
            Check(accepted == 3, "Invalid or hidden command executed");
        }
        int before = errors.Count;
        using (Terminal.Register("two", "badfilter", "", "", _ => { }, _ => throw new Exception()))
        {
            Check(provider.QueryAvailableCommands().Count == 2 && provider.QueryAvailableCommands().Count == 2 &&
                errors.Count == before + 1, "Broken visibility filter affected other commands or spammed logs");
        }
        IDisposable once = null;
        once = Terminal.Register("two", "once", "", "", _ => { }, _ => { once.Dispose(); return true; });
        Check(provider.QueryAvailableCommands().Count == 2, "Disposed command leaked from visibility check");

        CheckConfirmations(provider);
        DroneManager.Instance.CurrentDrone = null;
        monitor.Update(2.5f);
        using (Terminal.Register("one", "selected", "", "", context =>
        {
            if (context.TryGetDrones(out _)) calls++;
        }))
        {
            var selected = provider.QueryAvailableCommands().Single(c => c.CommandName == "selected");
            provider.ExecuteCommand(new ExecutedCommand(selected), false);
            Check(calls == 1 && console.Replies.Last().Item1.Contains("Select a drone"),
                "Missing selection silently accepted");
        }

        first.Dispose();
        var replacement = Terminal.Register("two", "fleet", "", "", _ => calls++);
        first.Dispose();
        provider.ExecuteCommand(new ExecutedCommand(fleet), false);
        Check(calls == 1, "Stale definition executed the new handler");
        scan.Dispose();
        broken.Dispose();
        var fresh = provider.QueryAvailableCommands().Single();
        dungeon.IsExiting = true;
        monitor.Update(3);
        provider.ExecuteCommand(new ExecutedCommand(fresh), false);
        Check(console.Providers.Count == 0 && calls == 1, "Commands outlived mission exit");

        DungeonManager.Instance = new DungeonManager { rooms = dungeon.rooms };
        monitor.Update(4);
        provider.ExecuteCommand(new ExecutedCommand(fresh), false);
        console.Providers.Single().ExecuteCommand(new ExecutedCommand(fresh), false);
        Check(calls == 2, "Wrong adapter active after console reuse");
        var next = ConsoleWindow3.Instance = new ConsoleWindow3();
        monitor.Update(5);
        Check(console.Providers.Count == 0 && next.Providers.Count == 1, "Console replacement leaked provider");
        next.Destroyed = true;
        monitor.Update(6);
        ConsoleWindow3.Instance = new ConsoleWindow3();
        monitor.Update(7);
        Check(ConsoleWindow3.Instance.Providers.Count == 1, "Late console did not attach");
        replacement.Dispose();
        monitor.Update(8);
        Check(ConsoleWindow3.Instance.Providers.Count == 0, "Empty provider still attached");
        Terminal.Register("one", "fleet", "", "", _ => { });
        monitor.Update(9);
        Terminal.Shutdown();
        Check(ConsoleWindow3.Instance.Providers.Count == 0 && Terminal.Commands.Count == 0,
            "Shutdown retained commands");
        monitor.Unload();
        Mission.ReportError = null;
        DungeonManager.Instance = null;
        DroneManager.Instance = null;
        ConsoleWindow3.Instance = null;
        Console.WriteLine("Terminal command checks passed.");
    }
}
