using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class ContractTests
{
    private static string[] Compile(string declarations)
    {
        var tree = CSharpSyntaxTree.ParseText("namespace DuskersAPI; public sealed class Sample {" + declarations + "}");
        var compilation = CSharpCompilation.Create("DuskersAPI", new[] { tree },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics));
        stream.Position = 0;
        return Contract.Read(stream);
    }

    internal static void Run()
    {
        const string original = "public int Count {get; set;} public void Set(int value = 2) { }";
        var baseline = Compile(original);
        var additions = Compile(original + " public void Set(string value) { } private void Hidden() { }");
        if (baseline.Except(additions).Any() || additions.Length != baseline.Length + 1)
            throw new Exception("An added overload must be compatible. Private methods must be ignored.");
        foreach (var changed in new[]
        {
            original.Replace("get; set;", "get; private set;"),
            original.Replace("int value", "long value"),
            original.Replace("int value", "int newName"),
            original.Replace("value = 2", "value = 3"),
            original.Replace("public void", "internal void")
        })
            if (!baseline.Except(Compile(changed)).Any())
                throw new Exception("Contract check missed an incompatible change: " + changed);
        Console.WriteLine("API checker detected removed accessors, type, argument name, default and visibility changes.");
    }
}
