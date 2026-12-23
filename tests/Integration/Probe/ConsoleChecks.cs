using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private void CheckConsole()
    {
        Log("console " + Api.Supports("console") + " available " + Terminal.Available + " input '" + Terminal.InputText +
            "' visible " + ConsoleWindow3.Instance.IsVisible + " disabled " + ConsoleWindow3.Instance.IsDisabled);
        Check(Api.Supports("console") && Terminal.Available, "console hooks");
        int calls = 0, confirmed = 0, sequences = 0, cancelled = 0;
        int confirmedTarget = 0;
        string last = null;
        mod.Command("reporttest", "Test", "reporttest", c =>
        {
            calls++;
            last = c.RawCommandLine;
            if (c.IsPartOfSequence) sequences++;
        });
        mod.Command("checktest", "Test", "checktest", c =>
        {
            if (c.TryGetDrones(out var targets) && c.Confirm("Repeat the same line"))
            {
                confirmed++;
                confirmedTarget = targets[0].Number;
            }
        });
        using (Terminal.Executed.Subscribe(mod, e =>
        {
            if (e.IsCancelled) cancelled++;
            Log("command " + e.Name + " handled " + e.Handled + " cancelled " + e.IsCancelled +
                " pending " + e.ConfirmationRequested);
        }))
        {
            Ok(Terminal.Execute("help apiprobe"), "native help");
            Check(Array.IndexOf(Terminal.History, "help apiprobe") >= 0 && Terminal.Uses("help") == 1,
                "native console history");
            using (Terminal.Sending.Subscribe(mod, e => { if (e.Text == "remaptest") e.Text = "reporttest"; }))
                ConsoleWindow3.Instance.InjectCommandText("remaptest");
            Check(calls == 1, "native input rewrite");
            using (Terminal.Executing.Subscribe(mod, e => { if (e.Name == "reporttest") e.Cancel("No"); }))
                Check(Terminal.Execute("reporttest").Status == ActionStatus.Cancelled, "command cancellation");
            Check(calls == 1 && cancelled == 1, "vetoed handler ran");
            Ok(Terminal.Sequence("reporttest", "reporttest"), "sequence");
            Check(calls == 3 && sequences == 2 && Terminal.Uses("reporttest") == 3, "per-command counts");
            Ok(Terminal.Execute("checktest 1"), "confirm first");
            Check(confirmed == 0 && Terminal.PendingConfirmation != null, "pending confirmation");
            Ok(Terminal.Execute("checktest 2"), "different argument");
            Check(confirmed == 0 && Terminal.PendingConfirmation == "checktest 2", "target changed");
            Ok(Terminal.Confirm(), "explicit confirm");
            Check(confirmed == 1 && confirmedTarget == 2 && Terminal.PendingConfirmation == null && Terminal.Uses("checktest") == 1,
                "confirmation only once");
            Ok(Terminal.Execute("checktest 1"), "request again");
            Ok(Terminal.CancelConfirmation(), "cancel confirm");
            Check(!Terminal.Confirm().Succeeded, "stale confirmation");
            Ok(World.FindDrone(1).Select(), "select first target");
            Ok(Terminal.Execute("checktest"), "prompt for selected drone");
            Ok(World.FindDrone(2).Select(), "switch selected target");
            Ok(Terminal.Execute("checktest"), "repeat after switch");
            Check(confirmed == 1 && Terminal.PendingConfirmation == "checktest" && Terminal.Uses("checktest") == 1,
                "same-frame selection inherited confirmation");
            Ok(Terminal.Confirm(), "confirm new selection");
            Check(confirmed == 2 && confirmedTarget == 2 && Terminal.PendingConfirmation == null &&
                Terminal.Uses("checktest") == 2, "new selection did not confirm");
            Ok(World.FindDrone(1).Select(), "restore first drone");
            Log("changed selection required a fresh confirmation");

            using (var alias = Aliases.Register(mod, "fastreport", "reporttest $1"))
            {
                Check(alias.Active && Array.IndexOf(Terminal.Predict("fastrep"), "fastreport") >= 0, "alias prediction");
                Ok(Terminal.Execute("fastreport 2"), "alias argument");
                Check(last == "reporttest 2", "expanded input " + last);
                alias.Set("reporttest $*;reporttest");
                Ok(Terminal.Execute("fastreport 1"), "edited alias");
                Check(calls == 6, "edited sequence");
                alias.Set("fastreport");
                Check(!Terminal.Execute("fastreport").Succeeded && calls == 6, "cycle rejection");
            }
            Check(Aliases.Find("fastreport") == null, "alias cleanup");
            using (Terminal.Predicting.Subscribe(mod, e => e.Suggest("madeupword")))
                Check(Array.IndexOf(Terminal.Predict("madeup"), "madeupword") >= 0 &&
                    Array.IndexOf(Terminal.Predict("reportte"), "reporttest") >= 0, "completion suggestions");
            bool big = Terminal.Enlarged;
            int size = Terminal.FontSize;
            Ok(Terminal.Layout(!big, 15), "resize");
            Check(Terminal.FontSize == 15 && Terminal.Enlarged != big && Terminal.Bounds.width > 0, "layout");
            Ok(Terminal.Scroll(new Vector2(0.25f, 0.5f)), "scroll");
            Ok(Terminal.Layout(big, size), "restore layout");
            Ok(Aliases.OpenEditor(), "native alias editor");
            Check(AliasUI.Instance.IsShowing && !Terminal.Available && !Terminal.Execute("reporttest").Succeeded,
                "alias editor focus");
            DungeonManager.Instance.CloseAliasWindow();
            Check(!AliasUI.Instance.IsShowing, "alias editor closed");
            Log("terminal history, aliases, confirmations and layout passed");
        }
    }
}
