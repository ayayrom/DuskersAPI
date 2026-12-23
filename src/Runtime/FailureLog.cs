using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using HarmonyLib;

namespace DuskersAPI
{
    internal sealed class FailureLog : ILogListener
    {
        private static readonly FailureLog instance = new FailureLog();
        private readonly Queue<string> startup = new Queue<string>();

        internal static void Listen() => Logger.Listeners.Add(instance);
        internal static void Stop() => Logger.Listeners.Remove(instance);

        // BepInEx normally flushes every two seconds. An isolation failure exits sooner.
        internal static void Flush()
        {
            foreach (var listener in Logger.Listeners)
                if (listener is DiskLogListener disk)
                {
                    try { disk.LogWriter?.Flush(); }
                    catch (System.IO.IOException) { }
                    catch (ObjectDisposedException) { }
                }
        }

        public void LogEvent(object sender, LogEventArgs args)
        {
            if (Api.IsReady || (args.Level & (LogLevel.Error | LogLevel.Fatal)) == 0) return;
            lock (startup)
            {
                if (startup.Count == 32) startup.Dequeue();
                startup.Enqueue(args.ToString());
            }
        }

        internal static string[] Errors()
        {
            lock (instance.startup) return instance.startup.ToArray();
        }

        public void Dispose() { }
    }

    [HarmonyPatch(typeof(CrashHandler), "ShowFatalErrorDialog")]
    internal static class CrashReport
    {
        private static void Prefix(string __0, string __1)
        {
            // A report must never prevent the native crash dialog.
            try
            {
                if (!Api.IsReady || !GameThread.IsCurrent) return;
                var text = __0 + Environment.NewLine + __1 + Environment.NewLine + ModDiagnostics.Report();
                string filename = "DuskersAPI-crash-" + Guid.NewGuid().ToString("N") + ".log";
                using (var stream = new FileStream(Path.Combine(ModdedRun.ProfileDirectory, filename),
                    FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream)) writer.Write(text);
            }
            catch { }
        }
    }
}
