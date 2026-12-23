using System.IO.Compression;
using System.Security.Cryptography;

internal sealed class Distribution
{
    private const string Checksums = "SHA256SUMS.txt";
    private static readonly string[] Guides = { "INSTALL.md", "CHANGELOG.md" };
    private readonly string root;
    private readonly Package[] packages;
    private readonly string templates;
    private readonly string[] files;
    internal readonly string Output;

    internal Distribution(string root, Package[] packages)
    {
        this.root = root;
        this.packages = packages;
        string version = packages.Single(p => p.Name == "DuskersAPI").Version;
        Output = Path.Combine(root, "bin", "Release", "Distribution", version);
        templates = $"DuskersAPI.Templates.{version}.nupkg";
        // Only distribute explicit build outputs. Never sweep bin/ for DLLs or ZIPs.
        files = packages.Select(p => p.FileName).Append(templates).Concat(Guides).Order(StringComparer.Ordinal).ToArray();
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

    private string Manifest(string directory)
    {
        string Digest(string file)
        {
            using var input = File.OpenRead(Path.Combine(directory, file));
            return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant() + "  " + file;
        }
        return string.Join("\n", files.Select(Digest)) + "\n";
    }

    internal void Write(string staging)
    {
        CheckTemplates(Path.Combine(staging, templates));
        foreach (var package in packages) package.Write(staging);
        foreach (string guide in Guides) File.Copy(Path.Combine(root, guide), Path.Combine(staging, guide));
        File.WriteAllText(Path.Combine(staging, Checksums), Manifest(staging));
        Directory.CreateDirectory(Output);
        foreach (var name in files.Append(Checksums))
            File.Copy(Path.Combine(staging, name), Path.Combine(Output, name), true);
        Verify();
        Console.WriteLine("Windows release files and SHA-256 checksums: " + Output);
    }

    internal void Verify()
    {
        // Derive paths from the build, never from the contents of an external checksums file.
        if (File.ReadAllText(Path.Combine(Output, Checksums)).ReplaceLineEndings("\n") != Manifest(Output))
            throw new InvalidDataException("Release checksums do not match the files in " + Output);
        CheckTemplates(Path.Combine(Output, templates));
    }
}
