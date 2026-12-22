using System;
using System.IO;
using System.Linq;
using DuskersAPI;

static class ContentTests
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    internal static void Run(ModContext a, ModContext b)
    {
        var dir = Directory.CreateTempSubdirectory("DuskersContent-");
        try
        {
            var table = new ContentRegistry<Func<int>>();
            const string id = "test.a:energy";
            var state = new ContentState(id, 3) { ["note"] = "hello\n|Ω:=" };
            state.Set("fuel", 1.25f);
            string encoded = state.Serialize();
            var saved = ContentState.Parse(encoded);
            var reference = saved.Resolve(table, () => -1);
            Check(reference.IsMissing && reference.Value() == -1 && saved.Serialize() == encoded &&
                saved.Number("fuel") == 1.25f && saved.Schema == 3, "Invalid fallback or encoding");
            var replace = table.Override(b, id, () => 9);
            Check(reference.IsMissing, "Override resurrected missing provider");
            string file = Path.Combine(dir.FullName, "entries.xml");
            var schema = new ContentSchema().Integer("charge", 0, 20).Flag("ready", true)
                .Number("cost", 0, 10, 1).Reference("source", "test.b:power");
            void Write(string entry) => File.WriteAllText(file, "<content schema=\"1\">\n" + entry + "\n</content>");
            IDisposable Load() => table.Load(a, file, schema, row =>
            {
                Check(row.Flag("ready") && row.Number("cost") == 1 && row["source"] == "test.b:power", "Defaults");
                return () => row.Integer("charge");
            });
            Write("<entry id=\"energy\" charge=\"4\"/>");
            using (Load())
            {
                Check(table.Providers(id).SequenceEqual(new[] { b.Id, a.Id }) &&
                    reference.Value() == 9 && a.RegisteredContent.Contains(id), "Override resolution");
                replace.Dispose();
                Check(reference.Value() == 4, "Lost original");
                Write("<entry id=\"new\" charge=\"1\"/>\n<entry id=\"energy\" charge=\"1\"/>");
                try { Load(); throw new Exception("Duplicate content accepted"); }
                catch (InvalidDataException error) { Check(error.Message.Contains(file + "(3,"), "File and line lost"); }
                Check(table.Ids.Single() == id && reference.Value() == 4, "Partial batch after duplicate");
            }
            Check(reference.IsMissing && table.Ids.Length == 0 && a.RegisteredContent.Length == 0, "Content leak");
            using (table.Register(a, "energy", () => 42))
                Check(saved.Resolve(table).Value() == 42 && saved["note"] == "hello\n|Ω:=", "Reinstall lost state");
            foreach (var invalid in new[]
            {
                "<entry id=\"energy\" charge=\"-1\"/>",
                "<entry id=\"test.b:energy\" charge=\"1\"/>",
                "<entry id=\"energy\" charge=\"1\" cost=\"NaN\"/>",
                "<entry id=\"energy\" charge=\"1\" source=\"wrong\"/>",
                "<entry id=\"energy\" charge=\"1\" extra=\"1\"/>",
                "<entry id=\"energy\"/>"
            })
            {
                Write(invalid);
                try { Load(); throw new Exception("Invalid file accepted"); }
                catch (InvalidDataException error) { Check(error.Message.Contains(file + "(2,"), "Missing location"); }
            }
            File.WriteAllText(file, "<!DOCTYPE content><content schema=\"1\"/>");
            try { Load(); throw new Exception("DTD accepted"); }
            catch (InvalidDataException) { }
            Check(a.Seed("loot", 7) == a.Seed("loot", 7) && a.Seed("loot", 7) != b.Seed("loot", 7) &&
                a.Seed("loot", 7) != a.Seed("rooms", 7), "Shared random streams");
        }
        finally { dir.Delete(true); }
        Console.WriteLine("Content, fallback, schema and multi-mod override checks passed.");
    }
}
