using System.IO.Compression;
using System.Security.Cryptography;

static partial class PackageTests
{
    private static void TestDistribution(string root, string scratch, string staging)
    {
        const string Checksums = "SHA256SUMS.txt";
        var packages = PackageSet.Create(root, null, test: true);
        var distribution = new Distribution(scratch, packages);
        string output = distribution.Output;
        string game = Directory.CreateDirectory(Path.Combine(scratch, "manual")).FullName;
        string templates = Path.Combine(staging, "DuskersAPI.Templates.1.2.3.nupkg");
        foreach (string guide in new[] { "INSTALL.md", "CHANGELOG.md" })
            File.Copy(Path.Combine(root, guide), Path.Combine(scratch, guide));
        File.WriteAllText(Path.Combine(staging, "unrelated.dll"), "never include");
        distribution.Write(staging);

        var sums = File.ReadAllLines(Path.Combine(output, Checksums));
        if (sums.Length != 8 || Directory.GetFiles(output).Length != 9 ||
            File.Exists(Path.Combine(output, "unrelated.dll")) ||
            !File.Exists(Path.Combine(output, "DuskersLoader-5.4.23.6-win-x86.zip")) ||
            !File.Exists(Path.Combine(output, "DuskersAPI-1.2.3.zip")))
            throw new Exception("Unexpected release contents.");
        foreach (var name in Directory.GetFiles(output).Select(Path.GetFileName).Where(file => file != Checksums))
        {
            var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(output, name!)))).ToLowerInvariant();
            if (!sums.Contains(digest + "  " + name)) throw new Exception("Incorrect checksum for " + name);
        }
        foreach (var package in packages)
        {
            string path = Path.Combine(output, package.FileName);
            package.ReadBack(path, game);
            using var zip = ZipFile.OpenRead(path);
            if (zip.GetEntry(package.Name + ".md") == null || zip.GetEntry("manifest.json") != null ||
                zip.GetEntry("icon.png") != null || zip.GetEntry("README.md") != null)
                throw new Exception("Wrong manual ZIP layout: " + package.Name);
        }
        if (Directory.GetFiles(game, "*.dll", SearchOption.AllDirectories).Length != 5)
            throw new Exception("Incomplete manual install.");
        using (var zip = ZipFile.Open(templates, ZipArchiveMode.Update))
            zip.GetEntry("content/Locator/Locator.cs")!.Delete();
        Reject(() => Distribution.CheckTemplates(templates));
        File.Copy(Path.Combine(output, Path.GetFileName(templates)), templates, true);
        using (var zip = ZipFile.Open(templates, ZipArchiveMode.Update))
            zip.CreateEntry("content/Locator/unexpected.DLL");
        Reject(() => Distribution.CheckTemplates(templates));
        File.AppendAllText(Path.Combine(output, "INSTALL.md"), "corrupt");
        Reject(distribution.Verify);
        Console.WriteLine("Manual release ZIPs, template package and checksums passed.");
    }
}
