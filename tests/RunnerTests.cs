using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class RunnerTests
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    internal static void Run()
    {
        var suite = Scenario.Parse(new[] { "--suite" });
        Check(suite.Length == 28 && suite.Select(s => s.Label).Distinct().Count() == suite.Length,
            "Missing or duplicated integration plan");
        Check(suite.Count(s => s.ApiOnly) == 4 && suite.Count(s => !s.Patcher) == 2 &&
            suite.Count(s => s.Reload) == 4 && suite.Count(s => s.Restore) == 1 &&
            suite.Count(s => s.Name.StartsWith("campaign-systems-")) == 4 &&
            suite.Where(s => s.Graphics).Select(s => s.Name).Order().SequenceEqual(new[] { "campaign-assets", "campaign-views" }),
            "Incomplete integration coverage");
        var custom = Scenario.Parse(new[] { "--keep", "--graphics", "--campaign-only", "--generated", "--restore-campaign" }).Single();
        Check(custom.Restore && custom.Graphics && custom.Keep && custom.Name == "campaign-generated", "Campaign options");
        Check(Scenario.Parse(new[] { "--packages" }).Single() is { Name: "campaign-packages", ReleasePackages: false },
            "Package installation fixture");
        Check(Scenario.Parse(new[] { "--release-packages" }).Single() is { Name: "campaign-packages", ReleasePackages: true },
            "Release ZIP installation fixture");
        foreach (string command in new[] { "--campaign", "--api-only --blocked", "--profiles --no-patcher", "--suite --board",
            "--campaign-only --board --trade", "--systems", "--allocations", "--campaign-only --trade --restore-campaign",
            "--packages --no-patcher", "--packages --examples", "--release-packages --no-patcher",
            "--packages --release-packages", "--release-packages --examples" })
        {
            try { Scenario.Parse(command.Split(' ')); }
            catch (ArgumentException) { continue; }
            throw new Exception("Ignored invalid options " + command);
        }

        var scratch = Directory.CreateTempSubdirectory("Duskers launcher ");
        try
        {
            var copy = scratch.CreateSubdirectory("test game").FullName;
            foreach (var host in new[] { GameHost.Windows, GameHost.Linux, GameHost.Proton })
            {
                string exe = host == GameHost.Linux ? "Duskers.x86_64" : "Duskers.exe";
                var launch = new GameLaunch(host, exe, "/steam apps/proton", "/steam apps");
                var start = launch.Start(copy, scratch.FullName, false);
                Check(!start.UseShellExecute && start.WorkingDirectory == copy &&
                    start.ArgumentList.TakeLast(5).SequenceEqual(new[] { "-batchmode", "-nographics", "-silent-crashes", "-logFile", "unity.log" }) &&
                    !launch.Start(copy, scratch.FullName, true).ArgumentList.Contains("-nographics"), "Wrong game arguments");
                if (host == GameHost.Windows)
                    Check(start.FileName == Path.Combine(copy, exe), "Wrong Windows binary");
                if (host == GameHost.Linux)
                    Check(start.FileName == Path.Combine(copy, "run_bepinex.sh") && start.ArgumentList[0] == Path.Combine(copy, exe) &&
                        start.Environment["XDG_CONFIG_HOME"] == Path.Combine(scratch.FullName, "config"), "Wrong Linux game path");
                if (host == GameHost.Proton)
                    Check(start.FileName == launch.Proton && start.ArgumentList[0] == "run" &&
                        start.ArgumentList[1] == Path.Combine(copy, exe) && start.Environment["WINEDLLOVERRIDES"] == "winhttp=n,b" &&
                        start.Environment["STEAM_COMPAT_DATA_PATH"] == Path.Combine(scratch.FullName, "compat") &&
                        !start.Environment.ContainsKey("WINEPREFIX") && launch.GamePath("/test space/Duskers") == @"Z:\test space\Duskers",
                        "Proton launch must use the disposable prefix and profile");
            }
            if (OperatingSystem.IsLinux())
            {
                foreach (byte architecture in new byte[] { 1, 2 })
                {
                    File.WriteAllBytes(Path.Combine(copy, "libdoorstop.so"), new byte[] { 0x7f, 69, 76, 70, architecture });
                    string name = architecture == 1 ? "Duskers.x86" : "Duskers.x86_64";
                    File.WriteAllText(Path.Combine(copy, name), "");
                    Check(GameLaunch.Detect(copy, false).Executable == name, "Wrong Linux loader architecture");
                }
                // Exercise argument quoting and Unix permissions using a local shell fixture.
                // It records the command line in place of loading Unity.
                File.WriteAllText(Path.Combine(copy, "run_bepinex.sh"),
                    "#!/bin/sh\nexecutable_name=\"$1\"\nshift\nexec \"$executable_name\" \"$@\"\n");
                File.WriteAllText(Path.Combine(copy, "Duskers.x86_64"),
                    "#!/bin/sh\nprintf '%s\\n' \"$0\" \"$@\" > arguments.txt\n");
                var launch = GameLaunch.Detect(copy, false);
                var fixture = scratch.CreateSubdirectory("isolated copy").FullName;
                launch.CopyLauncher(fixture, name => File.Copy(Path.Combine(copy, name), Path.Combine(fixture, name)));
                var info = launch.Start(fixture, scratch.FullName, false);
                using var process = Process.Start(info);
                Check(process.WaitForExit(5000) && process.ExitCode == 0 &&
                    File.ReadAllLines(Path.Combine(fixture, "arguments.txt")).SequenceEqual(info.ArgumentList),
                    "Failed to launch the copied Linux executable with all arguments");
            }
        }
        finally { scratch.Delete(true); }
        Console.WriteLine("Scenario selection and Windows, Linux and Proton launch arguments passed.");
    }
}
