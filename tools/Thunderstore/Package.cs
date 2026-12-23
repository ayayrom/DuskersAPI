#nullable enable
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed class Package
{
    internal const string Project = "https://github.com/ayayrom/DuskersAPI";
    internal static readonly string[] Names = { "DuskersLoader", "DuskersAPI", "Locator", "HazardWatch", "HoldPosition" };

    internal readonly string Name;
    internal readonly string Id;
    private readonly SortedDictionary<string, byte[]> files = new(StringComparer.Ordinal);

    internal Package(string team, string name, string version, string description, string instructions,
        byte[] icon, Package? dependency = null)
    {
        if (!Regex.IsMatch(team, @"\A[A-Za-z0-9](?:[A-Za-z0-9_]{0,62}[A-Za-z0-9])?\z") ||
            !Names.Contains(name) || !Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+\z") ||
            description.Length is < 1 or > 250 || string.IsNullOrWhiteSpace(instructions))
            throw new ArgumentException("Invalid team, package name, version or package text.");
        if (icon.Length < 33 || !icon.AsSpan(0, 8).SequenceEqual(new byte[] {137, 80, 78, 71, 13, 10, 26, 10}) ||
            !icon.AsSpan(12, 4).SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadInt32BigEndian(icon.AsSpan(16)) != 256 ||
            BinaryPrimitives.ReadInt32BigEndian(icon.AsSpan(20)) != 256)
            throw new ArgumentException("Expected a 256 by 256 PNG.");
        Name = name;
        Id = $"{team}-{name}-{version}";
        Add("manifest.json", JsonSerializer.SerializeToUtf8Bytes(new
        {
            name, version_number = version, website_url = Project, description,
            dependencies = dependency == null ? Array.Empty<string>() : new[] { dependency.Id }
        }, new JsonSerializerOptions { WriteIndented = true }));
        Add("icon.png", icon);
        Add("README.md", Encoding.UTF8.GetBytes(
            $"# {name}\n\n{description}\n\n{instructions}\n\n[Installation and compatibility]({Project}/blob/main/docs/packaging.md)\n"));
    }

    internal void Add(string path, byte[] contents)
    {
        if (contents.Length == 0 || !Regex.IsMatch(path, @"\A[A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)*\z") ||
            path.Split('/').Any(p => p is "." or "..") || files.Keys.Contains(path, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid package entry " + path);
        files.Add(path, contents);
    }

    internal void Write(string output)
    {
        string path = Path.Combine(output, Name + ".zip");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
                foreach (var pair in files)
                {
                    var entry = zip.CreateEntry(pair.Key);
                    entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using var stream = entry.Open();
                    stream.Write(pair.Value);
                }
            ReadBack(temp);
            File.Move(temp, path, true);
            Console.WriteLine($"{Id}  {files.Count} files  {path}");
        }
        finally { File.Delete(temp); }
    }

    internal void ReadBack(string path, string? game = null)
    {
        using var zip = ZipFile.OpenRead(path);
        if (!zip.Entries.Select(e => e.FullName).SequenceEqual(files.Keys))
            throw new InvalidDataException("Unexpected package entries in " + path);
        foreach (var entry in zip.Entries)
        {
            var expected = files[entry.FullName];
            if (entry.Length != expected.Length) throw new InvalidDataException(entry.FullName);
            using var input = entry.Open();
            var actual = new byte[expected.Length];
            input.ReadExactly(actual);
            if (input.ReadByte() != -1 || !actual.AsSpan().SequenceEqual(expected))
                throw new InvalidDataException("Changed package file " + entry.FullName);

            if (game == null || (!entry.FullName.StartsWith("BepInEx/", StringComparison.Ordinal) &&
                entry.FullName is not ("winhttp.dll" or "doorstop_config.ini" or ".doorstop_version"))) continue;
            // Only allow known, byte-checked runtime entries in a new test fixture.
            string target = Path.Combine(game, entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
            file.Write(actual);
        }
    }
}
