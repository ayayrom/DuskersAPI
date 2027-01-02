#nullable enable
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed class Package
{
    internal const string Project = "https://github.com/ayayrom/DuskersAPI";
    private const string ConfigPath = "BepInEx/config/BepInEx.cfg";
    internal static readonly string[] Names = { "DuskersLoader", "DuskersAPI", "Locator", "HazardWatch", "HoldPosition" };

    internal readonly string Name;
    internal readonly string Version;
    internal readonly string Id;
    internal readonly string FileName;
    internal readonly Loader? NativeLoader;
    private readonly SortedDictionary<string, byte[]> files = new(StringComparer.Ordinal);

    // The outer archive only holds reviewed release assets and their checksums.
    internal Package(ReleaseTarget target, string version)
    {
        Name = "DuskersAPI";
        Version = version;
        Id = $"DuskersAPI-{version}-{target.Name}";
        FileName = Id + ".zip";
    }

    // A manual ZIP has a versioned filename and a unique instruction file. It has
    // no Thunderstore namespace, manifest or icon to overwrite in the game folder.
    internal Package(string? team, string name, string version, string description, string instructions,
        byte[] icon, Package? dependency = null, Loader? loader = null)
    {
        if ((team != null && !Regex.IsMatch(team, @"\A[A-Za-z0-9](?:[A-Za-z0-9_]{0,62}[A-Za-z0-9])?\z")) ||
            !Names.Contains(name) || !Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+\z") ||
            description.Length is < 1 or > 250 || string.IsNullOrWhiteSpace(instructions))
            throw new ArgumentException("Invalid team, package name, version or package text.");
        Name = name;
        Version = version;
        NativeLoader = loader;
        string installGuide = team == null ? "INSTALL.md" : "docs/packaging.md#install-the-zips";
        var guide = Encoding.UTF8.GetBytes(
            $"# {name}\n\n{description}\n\n{instructions}\n\n[Installation guide]({Project}/blob/main/{installGuide})\n");
        if (team == null)
        {
            Id = loader?.PackageId ?? $"{name}-{version}";
            FileName = Id + ".zip";
            Add(name + ".md", guide);
            return;
        }
        if (icon.Length < 33 || !icon.AsSpan(0, 8).SequenceEqual(new byte[] {137, 80, 78, 71, 13, 10, 26, 10}) ||
            !icon.AsSpan(12, 4).SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadInt32BigEndian(icon.AsSpan(16)) != 256 ||
            BinaryPrimitives.ReadInt32BigEndian(icon.AsSpan(20)) != 256)
            throw new ArgumentException("Expected a 256 by 256 PNG.");
        FileName = name + ".zip";
        Id = $"{team}-{name}-{version}";
        Add("manifest.json", JsonSerializer.SerializeToUtf8Bytes(new
        {
            name, version_number = version, website_url = Project, description,
            dependencies = dependency == null ? Array.Empty<string>() : new[] { dependency.Id }
        }, new JsonSerializerOptions { WriteIndented = true }));
        Add("icon.png", icon);
        Add("README.md", guide);
    }

    internal void AddEntrypoint() => Add(ConfigPath,
        "[Preloader.Entrypoint]\nAssembly = UnityEngine.dll\nType = MonoBehaviour\nMethod = .cctor\n"u8.ToArray());

    internal void Add(string path, byte[] contents)
    {
        if (contents.Length == 0 || !Regex.IsMatch(path, @"\A[A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)*\z") ||
            path.Split('/').Any(p => p is "." or "..") || files.Keys.Contains(path, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid package entry " + path);
        files.Add(path, contents);
    }

    private static DateTimeOffset EntryTime(string path, byte[] contents)
    {
        var epoch = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
            !(path.StartsWith("BepInEx/plugins/", StringComparison.Ordinal) ||
              path.StartsWith("BepInEx/patchers/", StringComparison.Ordinal)))
            return epoch;

        // BepInEx 5 reuses metadata by path and last write time. Keep builds
        // reproducible with a content-derived time at ZIP's two-second resolution.
        // The 28-bit range stays in 2001–2018, clear of the old fixed timestamp.
        uint slot = BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(contents)) & 0x0fff_ffff;
        return epoch.AddYears(1).AddSeconds(2L * slot);
    }

    internal void Write(string output)
    {
        string path = Path.Combine(output, FileName);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
                foreach (var pair in files)
                {
                    var entry = zip.CreateEntry(pair.Key);
                    entry.LastWriteTime = EntryTime(pair.Key, pair.Value);
                    if (pair.Key == "run_bepinex.sh")
                        entry.ExternalAttributes = unchecked((int)0x81ED0000); // Regular file, 0755.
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
                entry.FullName is not ("winhttp.dll" or "doorstop_config.ini" or ".doorstop_version" or
                    "run_bepinex.sh" or "libdoorstop.so" or "libdoorstop.dylib"))) continue;
            // Only allow known, byte-checked runtime entries in a new test fixture.
            string target = Path.Combine(game, entry.FullName);
            // The loader and API both ship the same config. Reject conflicting files as usual.
            if (entry.FullName == ConfigPath && File.Exists(target) &&
                File.ReadAllBytes(target).AsSpan().SequenceEqual(actual))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                file.Write(actual);
            File.SetLastWriteTimeUtc(target, entry.LastWriteTime.UtcDateTime);
            if (!OperatingSystem.IsWindows() && entry.FullName == "run_bepinex.sh")
                File.SetUnixFileMode(target, File.GetUnixFileMode(target) | UnixFileMode.UserExecute);
        }
    }
}
