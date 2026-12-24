using System;
using System.Collections.Generic;
using System.Threading;
using BepInEx;
using DuskersAPI;

static class LifecycleTests
{
    private static readonly List<string> calls = new();
    private static ModContext first;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static BaseUnityPlugin Component(string id) =>
        new BaseUnityPlugin { Info = new(new BepInPlugin(id, id, "1.0")) };

    public static void Awake()
    {
        first = Mods.Register(Component("test.a"), start: m => calls.Add("init"), stop: m => calls.Add("stop"));
        Api.Ready.Subscribe(first, v => calls.Add("ready"));
        Api.ShuttingDown.Subscribe(first, v => calls.Add("quit"));
        Api.SceneChanged.Subscribe(first, change => calls.Add(change.After));
        first.OnDispose(() => calls.Add("cleanup"));
        first.Command("greet", "Hi", "greet", c => { });
        first.Post(() => calls.Add("posted"));
        Check(calls.Count == 0 && !Api.IsReady, "Premature plugin startup");
    }

    public static void Start()
    {
        Check(Api.IsReady && GameThread.IsCurrent && Api.Supports("terminal") && !Api.Supports("unknown") &&
            Api.IsCompatible(new Version(0, 1), "1.205") && !Api.IsCompatible(null, "1.0"), "Feature checks");
        Api.Update();
        Check(string.Join(",", calls) == "init,ready,MenuScene,posted", "Startup order");
        var old = Mission.ReportError;
        var errors = new List<Exception>();
        Mission.ReportError = errors.Add;
        var second = Mods.Register(Component("test.b"), start: m => calls.Add("late"));
        Check(second.IsStarted && calls[calls.Count - 1] == "late", "Late startup");
        ContentTests.Run(first, second);
        StoryTests.Run(first);
        ChallengeTests.Run();
        CommandTests.CheckAliases(first, second);
        TranslationTests.Run(first);
        BoardTests.Run(first);
        EquipmentTests.Run(first, second);
        MultiplayerTests.Contracts(first, second);
        var service = new object();
        Services.Provide(second, "demo", service);
        Check(Services.Find<object>("test.b:demo") == service && Services.Find<string>("test.b:demo") == null,
            "Service lookup");
        try { Services.Provide(second, "demo", service); throw new Exception("Duplicate service"); }
        catch (InvalidOperationException) { }

        Api.MeasureHandlers = Api.TraceEvents = true;
        var order = new List<string>();
        Check(GameActions.Run("loop", null, () => GameActions.Run("loop", null,
            () => ActionResult.Success)).Status == ActionStatus.Unavailable, "Reentrant action");
        GameActions.Before.Subscribe(first, e => order.Add("last"), -2);
        var removed = GameActions.Before.Subscribe(second, e => order.Add("removed"));
        GameActions.Before.Subscribe(first, e => { order.Add("first"); removed.Dispose(); e.Cancel("stop"); }, 2);
        GameActions.Before.Subscribe(second, e => { order.Add("second"); e.Cancel("other"); throw new Exception("bad"); }, 2);
        GameActions.After.Subscribe(first, e => order.Add(e.Result.Status.ToString()));
        var action = GameActions.Run("test", null, () => { order.Add("ran"); return ActionResult.Success; });
        Check(action.Reason == "stop" && string.Join(",", order) == "first,second,last,Cancelled",
            "Failed cancellation, priority, mutation or exception handling");
        Check(errors.Count == 1 && errors[0].Message.Contains("test.b") && second.Errors == 1 && second.Calls >= 2 &&
            Api.RecentEvents.Length >= 4 && Api.Errors.Length == 1, "Missing per-owner diagnostics");
        int received = 0;
        ActionResult wrongThread = null;
        var worker = new Thread(() =>
        {
            first.Post(() => { if (GameThread.IsCurrent) received++; });
            first.Post(() => received += 10).Dispose();
            second.Post(() => received += 100);
            wrongThread = GameActions.Run("worker", null, () => ActionResult.Success);
        });
        worker.Start();
        worker.Join();
        second.Dispose();
        second.Dispose();
        Check(received == 0 && wrongThread.Status == ActionStatus.Unavailable && Services.Count == 0,
            "Thread confinement or service cleanup");
        Api.Update();
        Check(received == 1 && GameActions.Before.Count == 2, "Pending task or listener cleanup");
        var broken = Mods.Register(Component("broken"), start: m =>
        {
            Services.Provide(m, "demo", service);
            Multiplayer.Register(m);
            throw new Exception("Initialization failed");
        });
        Check(broken.IsDisposed && Multiplayer.Find("broken") == null && Mods.Find("broken") == null && Services.Count == 0 && errors.Count == 2,
            "Startup failure leaked registrations");
        Api.MeasureHandlers = Api.TraceEvents = false;
        Mission.ReportError = old;
    }

    public static void Shutdown()
    {
        Check(!Api.IsReady && first.IsDisposed && Mods.Registered.Length == 0 && GameActions.Before.Count == 0 &&
            Api.Ready.Count == 0 && !Terminal.Commands.ContainsKey("greet") && !GameThread.IsCurrent &&
            string.Join(",", calls).EndsWith("quit,stop,cleanup"), "Shutdown left resources");
        Console.WriteLine("Mod lifecycle, action, service and thread checks passed.");
    }
}
