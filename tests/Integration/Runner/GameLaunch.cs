using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

internal enum GameHost { Windows, Linux, MacOS, Proton }

internal sealed record GameLaunch(GameHost Host, string Executable, string Proton = null, string Steam = null)
{
    internal static GameLaunch Detect(string game, bool proton)
    {
        if (OperatingSystem.IsWindows() && !proton) return new(GameHost.Windows, "Duskers.exe");
        if (OperatingSystem.IsMacOS() && !proton) return DetectMac(game);
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException(
            "Use Windows, Linux or macOS for the installed game. --proton requires a Linux host.");
        if (proton)
        {
            var path = Environment.GetEnvironmentVariable("DUSKERS_PROTON");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new FileNotFoundException("Set DUSKERS_PROTON to your local proton executable.");
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var steam = new[] {
                Environment.GetEnvironmentVariable("STEAM_COMPAT_CLIENT_INSTALL_PATH"),
                Path.Combine(home, ".local", "share", "Steam"), Path.Combine(home, ".steam", "steam"),
                Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", "data", "Steam")
            }.FirstOrDefault(Directory.Exists);
            if (steam == null) throw new DirectoryNotFoundException("Set STEAM_COMPAT_CLIENT_INSTALL_PATH to Steam.");
            return new(GameHost.Proton, "Duskers.exe", Path.GetFullPath(path), Path.GetFullPath(steam));
        }

        return DetectLinux(game);
    }

    internal static GameLaunch DetectLinux(string game)
    {
        string loader = Path.Combine(game, "libdoorstop.so");
        if (!File.Exists(loader)) throw new FileNotFoundException(
            "Use BepInEx 5 for Linux with libdoorstop.so, or --proton for a Windows game.", loader);
        using var input = File.OpenRead(loader);
        Span<byte> header = stackalloc byte[5];
        input.ReadExactly(header);
        if (!header[..4].SequenceEqual("\u007FELF"u8) || header[4] is not (1 or 2))
            throw new InvalidDataException("Expected an ELF libdoorstop.so.");
        string extension = header[4] == 2 ? ".x86_64" : ".x86";
        foreach (string name in new[] { "Duskers_linux", "Duskers" })
            if (File.Exists(Path.Combine(game, name + extension)))
                return new(GameHost.Linux, name + extension);
        throw new FileNotFoundException("No Duskers executable matches the installed Linux loader. Expected " + extension);
    }

    internal static GameLaunch DetectMac(string game)
    {
        foreach (string bundle in new[] { "Duskers_mac.app", "Duskers.app" })
            if (File.Exists(MacBinary(game, bundle))) return new(GameHost.MacOS, bundle);
        throw new FileNotFoundException("Select the directory containing Duskers_mac.app and BepInEx.");
    }

    private static string MacBinary(string game, string bundle) =>
        Path.Combine(game, bundle, "Contents", "MacOS", Path.GetFileNameWithoutExtension(bundle));

    internal string DataDirectory(string game)
    {
        if (Host != GameHost.MacOS) return Path.GetFileNameWithoutExtension(Executable) + "_Data";
        string resources = Path.Combine(Executable, "Contents", "Resources", "Data");
        return File.Exists(Path.Combine(game, resources, "Managed", "Assembly-CSharp.dll"))
            ? resources : Path.Combine(Executable, "Contents", "Data");
    }

    // The copied assembly runs under the Windows runtime in a disposable Proton prefix.
    internal string GamePath(string path) => Host == GameHost.Proton ? "Z:" + path.Replace('/', '\\') : path;

    internal void CopyLauncher(string copy, Action<string> copyFile)
    {
        copyFile(Executable);
        if (Host is GameHost.Linux or GameHost.MacOS)
        {
            copyFile(Host == GameHost.MacOS ? "libdoorstop.dylib" : "libdoorstop.so");
            copyFile("run_bepinex.sh");
            PrepareScript(copy);
        }
        else
        {
            copyFile("winhttp.dll");
            // A locally customized loader config could point back to the original installation.
            File.WriteAllText(Path.Combine(copy, "doorstop_config.ini"),
                "[General]\nenabled = true\ntarget_assembly = BepInEx\\core\\BepInEx.Preloader.dll\n");
        }
    }

    internal void PrepareScript(string copy)
    {
        var script = Path.Combine(copy, "run_bepinex.sh");
        if (!File.ReadAllText(script).Contains("executable_name=\"$1\"", StringComparison.Ordinal))
            throw new InvalidDataException("BepInEx launch script must accept the copied game as its first argument.");
        string binary = Host == GameHost.MacOS ? MacBinary(copy, Executable) : Path.Combine(copy, Executable);
        if (!OperatingSystem.IsWindows())
            foreach (string target in new[] { script, binary })
                File.SetUnixFileMode(target, File.GetUnixFileMode(target) | UnixFileMode.UserExecute);
    }

    internal ProcessStartInfo Start(string copy, string scratch, bool graphics)
    {
        var start = new ProcessStartInfo
        {
            WorkingDirectory = copy,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        if (Host == GameHost.Proton)
        {
            start.FileName = Proton;
            start.ArgumentList.Add("run");
            start.ArgumentList.Add(Path.Combine(copy, Executable));
            start.Environment["STEAM_COMPAT_CLIENT_INSTALL_PATH"] = Steam;
            start.Environment["STEAM_COMPAT_DATA_PATH"] = Directory.CreateDirectory(Path.Combine(scratch, "compat")).FullName;
            start.Environment["WINEDLLOVERRIDES"] = "winhttp=n,b";
            start.Environment.Remove("WINEPREFIX");
        }
        else if (Host is GameHost.Linux or GameHost.MacOS)
        {
            start.FileName = Path.Combine(copy, "run_bepinex.sh");
            start.ArgumentList.Add(Path.Combine(copy, Executable));
            start.Environment["XDG_CONFIG_HOME"] = Path.Combine(scratch, "config");
            start.Environment["XDG_DATA_HOME"] = Path.Combine(scratch, "data");
            if (Host == GameHost.MacOS) start.Environment["HOME"] = scratch;
        }
        else start.FileName = Path.Combine(copy, Executable);

        start.ArgumentList.Add("-batchmode");
        if (!graphics) start.ArgumentList.Add("-nographics");
        start.ArgumentList.Add("-silent-crashes");
        start.ArgumentList.Add("-logFile");
        start.ArgumentList.Add("unity.log");
        start.Environment["DUSKERS_API_TRACE_PATCHES"] = "1";
        return start;
    }
}
