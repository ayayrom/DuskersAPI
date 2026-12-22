using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class Prediction
    {
        private readonly List<string> added = new List<string>();
        public string Prefix { get; }
        public bool ForHelp { get; }
        internal Prediction(string prefix, bool help) { Prefix = prefix; ForHelp = help; }
        public bool Suggest(string word)
        {
            if (string.IsNullOrEmpty(word) || word.Length > 100 || !word.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (char c in word)
                if (char.IsWhiteSpace(c) || char.IsControl(c) || c == ';') return false;
            foreach (string existing in added)
                if (string.Equals(existing, word, StringComparison.OrdinalIgnoreCase)) return false;
            added.Add(word);
            return true;
        }
        internal List<string> Added => added;
    }

    public static partial class Terminal
    {
        public static GameEvent<Prediction> Predicting { get; } = new GameEvent<Prediction>("console.predicting");
        public static string PredictionText => Read<string>("_predictedCommandNameOnly") ?? "";
        public static string[] Predict(string prefix, bool forHelp = false)
        {
            if (Window == null || !Aliases.Valid(prefix) || PredictionPatch.Predicting) return new string[0];
            var matches = new List<string>();
            PredictionPatch.TargetMethod().Invoke(Window, new object[] { prefix, matches, forHelp, 0 });
            return matches.ToArray();
        }
    }

    [HarmonyPatch]
    internal static class PredictionPatch
    {
        internal static bool Predicting;
        internal static MethodBase TargetMethod() => AccessTools.Method(typeof(ConsoleWindow3),
            "GetUniqueFullCommandTextFromAllObjects", new[] { typeof(string), typeof(List<string>), typeof(bool), typeof(int).MakeByRefType() });

        private static void Postfix(string __0, List<string> __1, bool __2, ref int __3, ref string __result)
        {
            if (Predicting || !GameThread.IsCurrent || string.IsNullOrEmpty(__0)) return;
            string prefix = __0.Substring(__0.LastIndexOfAny(new[] { ' ', '\t' }) + 1);
            if (prefix.Length == 0) return;
            var request = new Prediction(prefix, __2);
            if (!__2)
                foreach (var alias in Aliases.Registered)
                    if (alias.Active) request.Suggest(alias.Name);
            Predicting = true;
            try { Terminal.Predicting.Raise(request); }
            finally { Predicting = false; }
            foreach (var word in request.Added)
            {
                if (string.Equals(word, __result, StringComparison.OrdinalIgnoreCase) ||
                    __1 != null && __1.Exists(name => string.Equals(name, word, StringComparison.OrdinalIgnoreCase))) continue;
                __1?.Add(word);
                __3++;
                __result = __3 == 1 && !string.Equals(word, prefix, StringComparison.OrdinalIgnoreCase) ? word : null;
            }
        }
    }
}
