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
            foreach (var host in Enum.GetValues<GameHost>())
            {
                string exe = host switch
                {
                    GameHost.Linux => "Duskers_linux.x86_64",
                    GameHost.MacOS => "Duskers_mac.app",
                    _ => "Duskers.exe"
                };
                var launch = new GameLaunch(host, exe, "/steam apps/proton", "/steam apps");
                var start = launch.Start(copy, scratch.FullName, false);
                Check(!start.UseShellExecute && start.WorkingDirectory == copy &&
                    start.ArgumentList.TakeLast(5).SequenceEqual(new[] { "-batchmode", "-nographics", "-silent-crashes", "-logFile", "unity.log" }) &&
                    !launch.Start(copy, scratch.FullName, true).ArgumentList.Contains("-nographics"), "Wrong game arguments");
                if (host == GameHost.Windows)
                    Check(start.FileName == Path.Combine(copy, exe), "Wrong Windows binary");
                if (host is GameHost.Linux or GameHost.MacOS)
                    Check(start.FileName == Path.Combine(copy, "run_bepinex.sh") && start.ArgumentList[0] == Path.Combine(copy, exe) &&
                        start.Environment["XDG_CONFIG_HOME"] == Path.Combine(scratch.FullName, "config"), "Wrong native game path");
                if (host == GameHost.MacOS) Check(start.Environment["HOME"] == scratch.FullName, "Wrong macOS home");
                if (host == GameHost.Proton)
                    Check(start.FileName == launch.Proton && start.ArgumentList[0] == "run" &&
                        start.ArgumentList[1] == Path.Combine(copy, exe) && start.Environment["WINEDLLOVERRIDES"] == "winhttp=n,b" &&
                        start.Environment["STEAM_COMPAT_DATA_PATH"] == Path.Combine(scratch.FullName, "compat") &&
                        !start.Environment.ContainsKey("WINEPREFIX") && launch.GamePath("/test space/Duskers") == @"Z:\test space\Duskers",
                        "Proton launch must use the disposable prefix and profile");
            }
            CheckNativeLayouts(copy, scratch);
        }
        finally { scratch.Delete(true); }
        Console.WriteLine("Scenario selection and Windows, Linux, macOS and Proton launch arguments passed.");
    }

    private static void CheckNativeLayouts(string game, DirectoryInfo scratch)
    {
        foreach (string stem in new[] { "Duskers", "Duskers_linux" })
        foreach (byte architecture in new byte[] { 1, 2 })
        {
            File.WriteAllBytes(Path.Combine(game, "libdoorstop.so"), new byte[] { 0x7f, 69, 76, 70, architecture });
            string name = stem + (architecture == 1 ? ".x86" : ".x86_64");
            File.WriteAllText(Path.Combine(game, name), "");
            var linux = GameLaunch.DetectLinux(game);
            Check(linux.Executable == name && linux.DataDirectory(game) == stem + "_Data",
                "Wrong Linux executable or data folder");
        }

        const string bundle = "Duskers_mac.app";
        const string binary = "/Contents/MacOS/Duskers_mac";
        var macData = Path.Combine(bundle, "Contents", "Resources", "Data");
        var managed = Directory.CreateDirectory(Path.Combine(game, macData, "Managed"));
        File.WriteAllText(Path.Combine(managed.FullName, "Assembly-CSharp.dll"), "");
        Directory.CreateDirectory(Path.Combine(game, bundle, "Contents", "MacOS"));
        File.WriteAllText(Path.Combine(game, bundle + binary), "");
        Check(GameLaunch.DetectMac(game).DataDirectory(game) == macData, "Wrong macOS application data folder");

        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) return;
        // Record the command line instead of loading Unity. The macOS launcher
        // accepts an app directory and runs the executable inside the bundle.
        var launch = GameLaunch.Detect(game, false);
        string suffix = launch.Host == GameHost.MacOS ? binary : "";
        File.WriteAllText(Path.Combine(game, "libdoorstop.dylib"), "");
        File.WriteAllText(Path.Combine(game, "run_bepinex.sh"),
            "#!/bin/sh\nexecutable_name=\"$1\"\nshift\nexec \"$executable_name" + suffix + "\" \"$@\"\n");
        File.WriteAllText(Path.Combine(game, launch.Executable + suffix),
            "#!/bin/sh\nprintf '%s\\n' \"$0\" \"$@\" > arguments.txt\n");
        var fixture = scratch.CreateSubdirectory("isolated copy").FullName;
        launch.CopyLauncher(fixture, name =>
        {
            if (name == launch.Executable) name += suffix;
            string target = Path.Combine(fixture, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(game, name), target);
        });
        var info = launch.Start(fixture, scratch.FullName, false);
        using var process = Process.Start(info);
        Check(process.WaitForExit(5000) && process.ExitCode == 0 &&
            File.ReadAllLines(Path.Combine(fixture, "arguments.txt")).SequenceEqual(
                info.ArgumentList.Skip(1).Prepend(info.ArgumentList[0] + suffix)),
            "Failed to launch the copied executable with all arguments");
    }
}
