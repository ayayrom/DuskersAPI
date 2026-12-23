using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class ReferenceGuide
{
    private sealed record Topic(string Name, string Title, string[] Guides, string[] Types);
    private sealed record Entry(int Order, string Key, string Text, string? Note);

    // The syntax trees retain game-specific enum default expressions without requiring
    // copies of game DLLs. The semantic model resolves constants declared in the API.
    internal static void Check(bool write, IEnumerable<string>? binaryTypes)
    {
        var topics = File.ReadLines("tools/ApiChecks/topics.txt").Select(line => line.Split('|'))
            .Select(row => new Topic(row[0], row[1], row[2].Split(' '), row[3].Split(' '))).ToArray();
        var files = Directory.EnumerateFiles("src", "*.cs", SearchOption.AllDirectories)
            .Select(path => path.Replace('\\', '/'))
            .Where(file => !file.StartsWith("src/Preloader/") && !file.Contains("/obj/") && !file.Contains("/bin/"))
            .Order(StringComparer.Ordinal);
        var options = CSharpParseOptions.Default.WithPreprocessorSymbols("NET35");
        var trees = files.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path)).ToArray();
        foreach (var tree in trees)
            foreach (var diagnostic in tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
                throw new InvalidDataException(diagnostic.ToString());
        var source = CSharpCompilation.Create("DuskersAPI", trees,
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
        var types = trees.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>())
            .Where(item => item is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
            .Where(item => item.Modifiers.Any(SyntaxKind.PublicKeyword) &&
                item.Ancestors().OfType<TypeDeclarationSyntax>().All(p => p.Modifiers.Any(SyntaxKind.PublicKeyword)))
            .GroupBy(item => item is BaseTypeDeclarationSyntax type ? type.Identifier.ValueText :
                ((DelegateDeclarationSyntax)item).Identifier.ValueText)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);

        var assigned = topics.SelectMany(t => t.Types).ToArray();
        if (assigned.Distinct().Count() != assigned.Length) throw new InvalidDataException("Duplicate type in topics.txt.");
        Compare(types.Keys, assigned, "topic list");
        if (binaryTypes != null) Compare(types.Keys, binaryTypes, "compiled assembly");
        var index = new StringBuilder();
        index.AppendLine("# API reference").AppendLine();
        index.AppendLine("Use the `DuskersAPI` namespace. [Build a starter mod](starters.md) or check the");
        index.AppendLine("[compatibility guide](compatibility.md) before updating an existing plugin.").AppendLine();
        index.AppendLine("Find a type by name in this table. Each page lists its public declarations,");
        index.AppendLine("including overloads, optional arguments and settable properties. Inherited");
        index.AppendLine("members appear under their base type. Native game types require local game libraries.").AppendLine();
        index.AppendLine("| System | Types |").AppendLine("| --- | --- |");
        foreach (var topic in topics)
        {
            var path = "reference/" + topic.Name + ".md";
            var links = topic.Types.Select(name => $"[`{name}`]({path}#{name.ToLowerInvariant()})");
            index.AppendLine($"| [{topic.Title}]({path}) | {string.Join(", ", links)} |");
            var page = new StringBuilder();
            page.AppendLine("# " + topic.Title).AppendLine();
            var guides = topic.Guides.Select(page =>
                $"[{File.ReadLines("docs/" + page + ".md").First().TrimStart('#', ' ')}](../{page}.md)");
            page.AppendLine("[API reference](../api-reference.md) · " + string.Join(" · ", guides));
            foreach (string name in topic.Types)
                Describe(page, name, types[name], source);
            Output("docs/" + path, page, write);
        }
        Output("docs/api-reference.md", index, write);
        Console.WriteLine($"Verified the reference for {types.Count} public types in {topics.Length} topics.");
    }

    private static void Compare(IEnumerable<string> source, IEnumerable<string> other, string label)
    {
        var missing = source.Except(other).Concat(other.Except(source)).ToArray();
        if (missing.Length != 0)
            throw new InvalidOperationException($"Types differ between source and {label}: " + string.Join(", ", missing));
    }

    private static void Output(string path, StringBuilder text, bool write)
    {
        var value = text.ToString().ReplaceLineEndings("\n");
        if (write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, value);
        }
        else if (!File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != value)
            throw new InvalidDataException($"Stale {path}. Regenerate with dotnet run --project tools/ApiChecks -- --write.");
    }

    private static string Signature(SyntaxNode node) =>
        node.WithoutTrivia().NormalizeWhitespace("", " ").ToFullString().TrimEnd(' ', ';');
    private static string? Summary(SyntaxNode node)
    {
        var summary = Regex.Match(node.GetLeadingTrivia().ToFullString(), @"<summary>(.*?)</summary>", RegexOptions.Singleline);
        return summary.Success ? Regex.Replace(summary.Groups[1].Value.Replace("///", ""), @"\s+", " ").Trim() : null;
    }

    private static void Describe(StringBuilder page, string name, MemberDeclarationSyntax[] parts, CSharpCompilation source)
    {
        page.AppendLine().AppendLine("## " + name).AppendLine();
        var summary = parts.Select(Summary).FirstOrDefault(s => s != null);
        if (summary != null) page.AppendLine(summary).AppendLine();
        page.AppendLine("```csharp");
        if (parts[0] is EnumDeclarationSyntax choices)
        {
            var model = source.GetSemanticModel(choices.SyntaxTree);
            if (choices.AttributeLists.Any()) page.AppendLine(string.Join(" ", choices.AttributeLists.Select(Signature)));
            page.AppendLine("public enum " + name + choices.BaseList).AppendLine("{");
            foreach (var entry in choices.Members)
            {
                var field = model.GetDeclaredSymbol(entry);
                if (field?.ConstantValue == null) throw new InvalidDataException("Unresolved enum " + name);
                page.AppendLine($"    {entry.Identifier} = {field.ConstantValue},");
            }
            page.AppendLine("}");
        }
        else if (parts[0] is DelegateDeclarationSyntax function) page.AppendLine(Signature(function) + ";");
        else
        {
            var classes = parts.Cast<ClassDeclarationSyntax>().ToArray();
            var main = classes.FirstOrDefault(c => c.BaseList != null) ?? classes[0];
            var header = Signature(main.WithMembers(default).WithAttributeLists(default));
            page.AppendLine(header[..header.IndexOf('{')].TrimEnd().Replace("partial ", "")).AppendLine("{");
            var members = classes.SelectMany(c => c.Members).ToArray();
            var visible = members
                .Where(m => m.Modifiers.Any(SyntaxKind.PublicKeyword) || m.Modifiers.Any(SyntaxKind.ProtectedKeyword))
                .Select(m => Render(m, source)).ToList();
            if (!classes.Any(c => c.Modifiers.Any(SyntaxKind.StaticKeyword) || c.Modifiers.Any(SyntaxKind.AbstractKeyword)) &&
                !members.OfType<ConstructorDeclarationSyntax>().Any(c => !c.Modifiers.Any(SyntaxKind.StaticKeyword)))
                visible.Add(new Entry(0, "", $"public {name}();", name == "Plugin" ? "Created by BepInEx." : null));
            var entries = visible.OrderBy(e => e.Order).ThenBy(e => e.Key, StringComparer.Ordinal)
                .ThenBy(e => e.Text, StringComparer.Ordinal);
            int group = -1;
            foreach (var entry in entries)
            {
                if (group != -1 && group != entry.Order) page.AppendLine();
                group = entry.Order;
                if (entry.Note != null)
                {
                    string note = "    //";
                    foreach (var word in entry.Note.Split(' '))
                    {
                        if (note.Length + 1 + word.Length > 100)
                        {
                            page.AppendLine(note);
                            note = "    //";
                        }
                        note += " " + word;
                    }
                    page.AppendLine(note);
                }
                page.AppendLine("    " + entry.Text);
            }
            page.AppendLine("}");
        }
        page.AppendLine("```").AppendLine();
        var paths = parts.Select(p => p.SyntaxTree.FilePath).Distinct().Order(StringComparer.Ordinal);
        page.AppendLine(string.Join(" · ", paths.Select(path => $"[{Path.GetFileName(path)}](../../{path})")));
    }

    private static string Accessors(AccessorListSyntax? list)
    {
        var available = list == null ? new[] { "get;" } : list.Accessors
            .Where(a => a.Modifiers.Count == 0).Select(a => a.Keyword.Text + ";").ToArray();
        return " { " + string.Join(" ", available) + " }";
    }

    private static string Method(BaseMethodDeclarationSyntax method)
    {
        var text = Signature(method) + ";";
        if (text.Length <= 96 || method.ParameterList.Parameters.Count == 0) return text;
        int offset = text.IndexOf('(') + 1;
        string line = text[..offset];
        var lines = new List<string>();
        var args = method.ParameterList.Parameters;
        for (int i = 0; i < args.Count; i++)
        {
            string arg = Signature(args[i]) + (i + 1 == args.Count ? text[text.LastIndexOf(')')..] : ",");
            if (4 + line.Length + arg.Length + 1 > 100)
            {
                lines.Add(line);
                line = "    ";
            }
            else if (i != 0) line += " ";
            line += arg;
        }
        lines.Add(line);
        return string.Join("\n    ", lines);
    }

    private static Entry Render(MemberDeclarationSyntax member, CSharpCompilation source)
    {
        string? note = Summary(member);
        switch (member)
        {
            case ConstructorDeclarationSyntax c:
                return new Entry(0, "", Method(c.WithBody(null).WithExpressionBody(null).WithInitializer(null)), note);
            case FieldDeclarationSyntax f:
                var model = source.GetSemanticModel(f.SyntaxTree);
                var fields = f.Declaration.Variables.Select(v =>
                {
                    var value = model.GetDeclaredSymbol(v) as IFieldSymbol;
                    return v.Identifier.Text + (value?.IsConst == true ?
                        " = " + SymbolDisplay.FormatPrimitive(value.ConstantValue!, true, false) : "");
                });
                return new Entry(1, f.Declaration.Variables[0].Identifier.Text,
                    f.Modifiers + " " + f.Declaration.Type + " " + string.Join(", ", fields) + ";", note);
            case PropertyDeclarationSyntax p:
                return new Entry(2, p.Identifier.Text, p.Modifiers + " " + p.Type + " " + p.Identifier + Accessors(p.AccessorList), note);
            case IndexerDeclarationSyntax i:
                return new Entry(2, "this", i.Modifiers + " " + i.Type + " this" + i.ParameterList + Accessors(i.AccessorList), note);
            case EventDeclarationSyntax e:
                return new Entry(3, e.Identifier.Text, e.Modifiers + " event " + e.Type + " " + e.Identifier + ";", note);
            case EventFieldDeclarationSyntax e:
                return new Entry(3, e.Declaration.Variables[0].Identifier.Text, Signature(e) + ";", note);
            case MethodDeclarationSyntax m:
                return new Entry(4, m.Identifier.Text, Method(m.WithBody(null).WithExpressionBody(null)), note);
            default: throw new NotSupportedException("Unsupported declaration " + member.Kind() + " in " + member.SyntaxTree.FilePath);
        }
    }
}
