using System;
using System.Collections.Generic;
using System.IO;
using DuskersAPI;

internal static class TranslationTests
{
    internal static void Run(ModContext owner)
    {
        string before = Localization.Language;
        string id = owner.ContentIdFor("status");
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "# French\nstatus=Énergie=2\\nPrêt");
            using var english = Localization.Register(owner, "en", new Dictionary<string, string> { ["status"] = "Ready" });
            using var french = Localization.Load(owner, "fr", path);
            Localization.Select("fr_CA");
            if (Localization.Text(id) != "Énergie=2\nPrêt") throw new Exception("regional fallback");
            french.Dispose();
            if (Localization.Text(id) != "Ready") throw new Exception("language cleanup");
            File.WriteAllText(path, "status=one\nstatus=two");
            try { Localization.Load(owner, "fr", path); throw new Exception("duplicate translation accepted"); }
            catch (InvalidDataException) { }
            if (Localization.Text(id) != "Ready") throw new Exception("partial translation installed");
            english.Dispose();
            if (Localization.Text(id, "missing") != "missing") throw new Exception("no fallback");
        }
        finally { File.Delete(path); Localization.Select(before); }
        Console.WriteLine("Translations, locale fallback and disposal passed.");
    }
}
