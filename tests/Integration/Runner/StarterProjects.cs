using System.Diagnostics;
using System.IO.Compression;

internal static class StarterProjects
{
    internal static void Generate(string root, string game, string scratch, string plugins)
    {
        string workspace = Directory.CreateDirectory(Path.Combine(scratch, "starters")).FullName;
        string hive = Path.Combine(workspace, "hive");
        void Dotnet(params string[] args)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = workspace,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            start.Environment["DOTNET_CLI_HOME"] = workspace;
            start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            start.Environment["DOTNET_NOLOGO"] = "1";
            start.Environment["DUSKERS_GAME_DIR"] = game;
            start.Environment["DUSKERS_API_PATH"] = Path.Combine(plugins, "DuskersAPI.dll");
            foreach (var arg in args) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            if (!process.WaitForExit(120000))
            {
                process.Kill(true);
                process.WaitForExit();
                throw new TimeoutException("Template command timed out.");
            }
            if (process.ExitCode != 0) throw new Exception("Failed dotnet " + string.Join(" ", args));
        }

        Dotnet("pack", Path.Combine(root, "examples", "DuskersAPI.Templates.csproj"), "-c", "Release", "-o", workspace);
        var package = Directory.GetFiles(workspace, "*.nupkg").Single();
        using (var archive = ZipFile.OpenRead(package))
            if (archive.Entries.Any(e => e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                e.Name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("Templates must contain source and project files only.");
        Dotnet("new", "install", package, "--debug:custom-hive", hive);
        foreach (var (template, name) in new[] { ("command", "FleetLocator"), ("hazards", "RadiationWatch"), ("controls", "BrakeKey") })
        {
            Dotnet("new", "duskers-" + template, "-n", name, "--id", "org.example." + name.ToLowerInvariant(),
                "--debug:custom-hive", hive);
            Dotnet("build", name, "-c", "Release", "--nologo", "-v", "quiet");
            string output = Path.Combine(workspace, name, "bin", "Release", "net35");
            var dll = Directory.GetFiles(output, "*.dll").Single();
            if (Path.GetFileName(dll) != name + ".dll") throw new Exception("Unexpected plugin output.");
            File.Copy(dll, Path.Combine(plugins, name + ".dll"));
        }
    }
}
