if (args.Length == 3 && args[0] == "--capture")
{
    var items = Contract.Read(args[1]);
    File.WriteAllText(args[2], string.Join("\n", items) + "\n");
    Console.WriteLine("Recorded " + items.Length + " public entries.");
    return;
}

if (args is ["--write"])
{
    ReferenceGuide.Check(true, null);
    return;
}
if (args.Length != 2 || args[0] is not ("--assembly" or "--portable"))
    throw new ArgumentException("Run from the repository root with --assembly <DuskersAPI.dll> or --portable <MissionTests.dll>.");
var actual = Contract.Read(args[1], args[0] == "--portable").ToHashSet(StringComparer.Ordinal);
foreach (var name in new[] { "0.2.1", "c388eb3" })
{
    var expected = File.ReadAllLines(Path.Combine("tests", "contracts", name + ".txt"));
    if (expected.Length == 0) throw new InvalidDataException("Empty contract " + name);
    var missing = expected.Where(line => !actual.Contains(line)).ToArray();
    if (missing.Length != 0)
        throw new InvalidOperationException($"Public API differences from {name}:\n" + string.Join("\n", missing));
    Console.WriteLine($"{expected.Length} public entries from {name} are compatible.");
}
ContractTests.Run();
var publicTypes = actual.Where(line => line.StartsWith("type DuskersAPI.", StringComparison.Ordinal))
    .Select(line => line["type DuskersAPI.".Length..].Split(' ', '`')[0]);
ReferenceGuide.Check(false, args[0] == "--assembly" ? publicTypes : null);
