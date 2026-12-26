using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

internal sealed class Distribution
{
    private const string Checksums = "SHA256SUMS.txt";
    private static readonly string[] Guides = { "INSTALL.md", "CHANGELOG.md" };
    private readonly string root;
    private readonly ReleaseTarget target;
    private readonly string version;
    private readonly Package[] packages;
    private readonly string templates;
    private readonly string[] files;
    internal readonly string Output;

    internal Distribution(string root, Package[] packages, ReleaseTarget target)
    {
        this.root = root;
        this.packages = packages;
        this.target = target;
        version = packages.Single(p => p.Name == "DuskersAPI").Version;
        // Preserve the existing Windows --release path.
        string folder = target == ReleaseTarget.Windows ? version : $"{version}-{target.Name}";
        Output = Path.Combine(root, "bin", "Release", "Distribution", folder);
        templates = $"DuskersAPI.Templates.{version}.nupkg";
        // Only distribute explicit build outputs. Never sweep bin/ for DLLs or ZIPs.
        files = packages.Select(p => p.FileName).Append(templates).Concat(Guides).Order(StringComparer.Ordinal).ToArray();
    }

    // A published ZIP can pass every checksum and still point players at a
    // nonexistent file. Compare against this build, ignoring stale output files.
    internal static void CheckGuide(string guide, Package[] packages)
    {
        foreach (Match match in Regex.Matches(guide, @"`([\w.-]+\.zip)`"))
        {
            string name = match.Groups[1].Value;
            if (!packages.Any(package => package.FileName == name))
                throw new InvalidDataException($"INSTALL.md names {name}, which is missing from the release.");
        }
    }

    internal static void CheckTemplates(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Any(entry => Path.GetExtension(entry.Name).ToLowerInvariant() is ".exe" or ".dll" or ".pdb"))
            throw new InvalidDataException("The template package cannot contain binaries.");
        foreach (string name in Package.Names.Skip(2))
        {
            string[] required = { ".template.config/template.json", name + ".cs", name + ".csproj",
                "Duskers.Mod.props", "Duskers.Game.props" };
            foreach (string file in required)
                if (zip.GetEntry($"content/{name}/{file}") is not { Length: > 0 })
                    throw new InvalidDataException($"Missing or empty template file: {name}/{file}");
        }
    }

    private static string Manifest(string directory, IEnumerable<string> names)
    {
        string Digest(string file)
        {
            using var input = File.OpenRead(Path.Combine(directory, file));
            return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant() + "  " + file;
        }
        return string.Join("\n", names.Order(StringComparer.Ordinal).Select(Digest)) + "\n";
    }

    internal void Write(string staging)
    {
        CheckTemplates(Path.Combine(staging, templates));
        foreach (var package in packages) package.Write(staging);
        File.Copy(Path.Combine(root, target.Guide), Path.Combine(staging, "INSTALL.md"));
        File.Copy(Path.Combine(root, "CHANGELOG.md"), Path.Combine(staging, "CHANGELOG.md"));
        File.WriteAllText(Path.Combine(staging, Checksums), Manifest(staging, files));
        Directory.CreateDirectory(Output);
        foreach (var name in files.Append(Checksums))
            File.Copy(Path.Combine(staging, name), Path.Combine(Output, name), true);
        Verify();
        Console.WriteLine(target.Name + " release files and SHA-256 checksums: " + Output);
    }

    internal void Verify()
    {
        // Derive paths from the build, never from the contents of an external checksums file.
        if (File.ReadAllText(Path.Combine(Output, Checksums)).ReplaceLineEndings("\n") != Manifest(Output, files))
            throw new InvalidDataException("Release checksums do not match the files in " + Output);
        CheckTemplates(Path.Combine(Output, templates));
    }

    internal static void BundleAll(string root, IReadOnlyList<Distribution> builds)
    {
        if (!builds.Select(b => b.target).SequenceEqual(ReleaseTarget.All) ||
            builds.Select(b => b.version).Distinct().Count() != 1)
            throw new InvalidDataException("Expected a matching build for every release platform.");
        var output = Directory.CreateDirectory(Path.Combine(root, "bin", "Release", "Platforms", builds[0].version));
        var names = new List<string>();
        foreach (var build in builds)
        {
            build.Verify();
            var archive = new Package(build.target, build.version);
            foreach (string name in build.files.Append(Checksums))
                archive.Add(name, File.ReadAllBytes(Path.Combine(build.Output, name)));
            archive.Write(output.FullName);
            names.Add(archive.FileName);
        }
        File.WriteAllText(Path.Combine(output.FullName, Checksums), Manifest(output.FullName, names));
    }
}
