using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class ReferenceGuide
{
    private sealed record Topic(string Name, string Title, string[] Guides, string[] Types);
    private sealed record Entry(int Order, string Key, string Text, string? Note, string[]? Accessors = null);

    // The syntax trees retain game-specific enum default expressions without requiring
    // copies of game DLLs. The semantic model resolves constants declared in the API.
    internal static SortedSet<string> Check(bool write, IEnumerable<string>? binaryTypes)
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
        index.AppendLine("[Guide index](README.md) · [Build your first mod](starters.md) · [Find a type](#find-a-type) · [Fix a missing method](compatibility.md)").AppendLine();
        index.AppendLine("Choose a system for method signatures or an example for code you can run.");
        index.AppendLine("For instance, [CommandContext](reference/terminal.md#commandcontext) lists the arguments a handler receives.");
        index.AppendLine("[Add a terminal command](terminal-commands.md) shows how to use them to find a drone.").AppendLine();
        index.AppendLine("| System | Working examples |").AppendLine("| --- | --- |");
        var destinations = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var declarations = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var topic in topics)
        {
            var path = "reference/" + topic.Name + ".md";
            var guides = topic.Guides.Select(name =>
                (Name: name, Title: File.ReadLines($"docs/{name}.md").First().TrimStart('#', ' '))).ToArray();
            string Guides(string prefix) => string.Join(" · ", guides.Select(guide => $"[{guide.Title}]({prefix}{guide.Name}.md)"));
            index.AppendLine($"| [{topic.Title}]({path}) | {Guides("")} |");
            var page = new StringBuilder();
            page.AppendLine("# " + topic.Title).AppendLine();
            page.AppendLine("[All systems](../api-reference.md) · [Guide index](../README.md)").AppendLine();
            page.AppendLine("**Examples** · " + Guides("../")).AppendLine();
            page.AppendLine(string.Join(" · ", topic.Types.Select(name => $"[`{name}`](#{name.ToLowerInvariant()})")));
            foreach (string name in topic.Types)
            {
                destinations.Add(name, $"{path}#{name.ToLowerInvariant()}");
                Describe(page, name, types[name], source, declarations);
            }
            Output("docs/" + path, page, write);
        }
        index.AppendLine().AppendLine("## Find a type").AppendLine();
        index.AppendLine("Use `using DuskersAPI;` in your plugin. Select a type for its overloads,");
        index.AppendLine("defaults and writable properties. Look under the base type for inherited");
        index.AppendLine("members. Native game types require the [game libraries](../README.md#building-from-source).").AppendLine();
        index.AppendLine("| Initial | Types |").AppendLine("| --- | --- |");
        foreach (var group in destinations.GroupBy(pair => pair.Key[0]))
        {
            var links = group.Select(pair => $"[`{pair.Key}`]({pair.Value})");
            index.AppendLine($"| **{group.Key}** | {string.Join(", ", links)} |");
        }
        Output("docs/api-reference.md", index, write);
        Console.WriteLine($"Verified the reference for {types.Count} public types in {topics.Length} topics.");
        return declarations;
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

    internal static void Describe(StringBuilder page, string name, MemberDeclarationSyntax[] parts, CSharpCompilation source,
        SortedSet<string> declarations)
    {
        // Keep the contract independent of links, prose, ordering and Markdown line wrapping.
        var type = source.GetSemanticModel(parts[0].SyntaxTree).GetDeclaredSymbol(parts[0])
            ?? throw new InvalidDataException("Unresolved type " + name);
        string qualified = type.ToDisplayString();
        void Record(string text) => declarations.Add(qualified + " " + Regex.Replace(text, @"\r?\n\s*", " "));
        page.AppendLine().AppendLine("## " + name).AppendLine();
        var summary = parts.Select(Summary).FirstOrDefault(s => s != null);
        if (summary != null) page.AppendLine(summary).AppendLine();
        page.AppendLine("```csharp");
        if (parts[0] is EnumDeclarationSyntax choices)
        {
            var model = source.GetSemanticModel(choices.SyntaxTree);
            if (choices.AttributeLists.Any())
            {
                var attributes = choices.AttributeLists.Select(Signature).ToArray();
                foreach (string attribute in attributes) Record(attribute);
                page.AppendLine(string.Join(" ", attributes));
            }
            string header = "public enum " + name + choices.BaseList;
            Record(header);
            page.AppendLine(header).AppendLine("{");
            foreach (var entry in choices.Members)
            {
                var field = model.GetDeclaredSymbol(entry);
                if (field?.ConstantValue == null) throw new InvalidDataException("Unresolved enum " + name);
                string value = $"{entry.Identifier} = {field.ConstantValue}";
                Record(value);
                page.AppendLine($"    {value},");
            }
            page.AppendLine("}");
        }
        else if (parts[0] is DelegateDeclarationSyntax function)
        {
            Record(Signature(function));
            page.AppendLine(Signature(function) + ";");
        }
        else
        {
            var classes = parts.Cast<ClassDeclarationSyntax>().ToArray();
            var main = classes.FirstOrDefault(c => c.BaseList != null) ?? classes[0];
            var header = Signature(main.WithMembers(default).WithAttributeLists(default));
            header = header[..header.IndexOf('{')].TrimEnd().Replace("partial ", "");
            Record(header);
            page.AppendLine(header).AppendLine("{");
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
                // Adding a public setter preserves existing callers of the getter.
                if (entry.Accessors == null) Record(entry.Text);
                else foreach (string accessor in entry.Accessors) Record(entry.Text + " { " + accessor + " }");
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
                page.Append("    ").Append(entry.Text);
                if (entry.Accessors != null) page.Append(" { ").AppendJoin(" ", entry.Accessors).Append(" }");
                page.AppendLine();
            }
            page.AppendLine("}");
        }
        page.AppendLine("```").AppendLine();
        var paths = parts.Select(p => p.SyntaxTree.FilePath).Distinct().Order(StringComparer.Ordinal);
        page.AppendLine(string.Join(" · ", paths.Select(path => $"[{Path.GetFileName(path)}](../../{path})")));
    }

    private static string[] Accessors(AccessorListSyntax? list) =>
        list == null ? new[] { "get;" } : list.Accessors
            .Where(a => a.Modifiers.Count == 0).Select(a => a.Keyword.Text + ";").ToArray();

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
                return new Entry(2, p.Identifier.Text, p.Modifiers + " " + p.Type + " " + p.Identifier, note, Accessors(p.AccessorList));
            case IndexerDeclarationSyntax i:
                return new Entry(2, "this", i.Modifiers + " " + i.Type + " this" + i.ParameterList, note, Accessors(i.AccessorList));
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
