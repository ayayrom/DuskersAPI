if (args.Length == 3 && args[0] == "--capture")
{
    Capture(args[2], Contract.Read(args[1]));
    return;
}

if (args is ["--capture-source", var file])
{
    Capture(file, ReferenceGuide.Check(false, null));
    return;
}

if (args is ["--write"])
{
    ReferenceGuide.Check(true, null);
    return;
}
if (args.Length != 2 || args[0] is not ("--assembly" or "--portable"))
    throw new ArgumentException("Run from the repository root with --assembly <DuskersAPI.dll> or --portable <MissionTests.dll>.");
bool portable = args[0] == "--portable";
var actual = Contract.Read(args[1], portable).ToHashSet(StringComparer.Ordinal);
Verify("0.2.1", actual);
Verify("c388eb3", actual);
// The portable assembly implements only part of the game API. Compare NET35
// declarations on every CI platform and binary signatures on the real plugin.
if (!portable)
{
    Verify("1.0.0", actual);
    Verify("1.1.0.additions", actual);
    Verify("1.2.0.additions", actual);
}
ContractTests.Run();
var publicTypes = actual.Where(line => line.StartsWith("type DuskersAPI.", StringComparison.Ordinal))
    .Select(line => line["type DuskersAPI.".Length..].Split(' ', '`')[0]);
var source = ReferenceGuide.Check(false, portable ? null : publicTypes);
Verify("1.0.0.source", source);
Verify("1.1.0.source.additions", source);
Verify("1.2.0.source.additions", source);

static void Verify(string name, ISet<string> current)
{
    var expected = File.ReadAllLines(Path.Combine("tests", "contracts", name + ".txt"));
    if (expected.Length == 0) throw new InvalidDataException("Empty contract " + name);
    // 2.0 retires only the profile backup surface. Keep released baselines
    // intact and continue checking every other declaration and accessor.
    var retired = File.ReadAllLines(Path.Combine("tests", "contracts", "2.0.0.removals.txt"))
        .ToHashSet(StringComparer.Ordinal);
    if (retired.Overlaps(current)) throw new InvalidOperationException("A retired backup member is still public.");
    var retained = expected.Where(line => !retired.Contains(line)).ToArray();
    var missing = retained.Where(line => !current.Contains(line)).ToArray();
    if (missing.Length != 0)
        throw new InvalidOperationException($"Public API differences from {name}:\n" + string.Join("\n", missing));
    Console.WriteLine($"{retained.Length} public entries from {name} are compatible.");
}

static void Capture(string path, ICollection<string> items)
{
    // Updating the reference must never replace a released compatibility baseline.
    using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    using var writer = new StreamWriter(file) { NewLine = "\n" };
    foreach (var item in items) writer.WriteLine(item);
    Console.WriteLine($"Recorded {items.Count} public entries in {path}.");
}
