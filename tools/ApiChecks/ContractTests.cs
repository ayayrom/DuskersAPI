using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text;

internal static class ContractTests
{
    private static string[] Read(string declarations, bool source, string space = "DuskersAPI")
    {
        var tree = CSharpSyntaxTree.ParseText($"namespace {space}; public sealed class Sample {{" + declarations + "}");
        var compilation = CSharpCompilation.Create("DuskersAPI", new[] { tree },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (source)
        {
            var entries = new SortedSet<string>(StringComparer.Ordinal);
            var sample = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
            ReferenceGuide.Describe(new StringBuilder(), "Sample", new[] { sample }, compilation, entries);
            return entries.ToArray();
        }
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics));
        stream.Position = 0;
        return Contract.Read(stream);
    }

    internal static void Run()
    {
        Check(source: false);
        Check(source: true);
        Console.WriteLine("Source and binary contracts detected changes to visibility, accessors, names, types and defaults.");
    }

    private static void Check(bool source)
    {
        const string original = "public int Count {get; set;} public void Set(int value = 2) { }";
        var baseline = Read(original, source);
        var additions = Read(original + " public void Set(string value) { } private void Hidden() { }", source);
        if (baseline.Except(additions).Any() || additions.Length != baseline.Length + 1)
            throw new Exception("An added overload must be compatible. Private methods must be ignored.");
        if (Read(original.Replace("get; set;", "get;"), source).Except(baseline).Any())
            throw new Exception("An added setter must preserve the previous getter.");
        if (!baseline.Except(Read(original, source, "DuskersAPI.Moved")).Any())
            throw new Exception("Contract check missed a namespace change.");
        foreach (var changed in new[]
        {
            original.Replace("get; set;", "get; private set;"),
            original.Replace("int value", "long value"),
            original.Replace("int value", "int newName"),
            original.Replace("value = 2", "value = 3"),
            original.Replace("public void", "internal void")
        })
            if (!baseline.Except(Read(changed, source)).Any())
                throw new Exception("Contract check missed an incompatible change: " + changed);
    }
}
