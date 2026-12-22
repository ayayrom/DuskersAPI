using System;
using System.Collections.Generic;
using System.Text;

namespace DuskersAPI
{
    public sealed class CommandAlias : IDisposable
    {
        private readonly ModContext owner;
        private IDisposable lease;
        public string OwnerId => owner.Id;
        public string Name { get; }
        public string Template { get; private set; }
        public bool Active => lease != null && GameThread.IsCurrent && Api.IsReady && !Aliases.Reserved(Name);

        internal CommandAlias(ModContext context, string name, string template)
        {
            owner = context;
            Name = name;
            Set(template);
            lease = owner.OnDispose(() =>
            {
                Aliases.Remove(this);
                lease = null;
            });
        }

        public void Set(string template)
        {
            owner.Check();
            if (Template != null && lease == null) throw new ObjectDisposedException(Name);
            if (!Aliases.Valid(template)) throw new ArgumentException("Use a single line of 1 to 100 characters.");
            Template = template.Trim();
        }
        public void Dispose() => lease?.Dispose();
    }

    /// <summary>Runtime aliases owned by mods. Player aliases always win on collision.</summary>
    public static partial class Aliases
    {
        private static readonly Dictionary<string, CommandAlias> entries =
            new Dictionary<string, CommandAlias>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> builtIns;
        public static CommandAlias Find(string name) => name != null && entries.TryGetValue(name, out var alias) ? alias : null;
        public static CommandAlias[] Registered
        {
            get
            {
                var all = new CommandAlias[entries.Count];
                entries.Values.CopyTo(all, 0);
                return all;
            }
        }

        public static CommandAlias Register(ModContext owner, string name, string template)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            name = Terminal.CheckName(name);
            if (entries.ContainsKey(name)) throw new InvalidOperationException("Alias already registered.");
            var entry = new CommandAlias(owner, name, template);
            entries.Add(name, entry);
            return entry;
        }

        internal static bool Reserved(string name)
        {
            if (builtIns == null) builtIns = TerminalAdapter.ReadLibrary();
            if (builtIns.Contains(name)) return true;
            foreach (var command in CommandHelper.GetAliasCommands())
                if (string.Equals(name, command.CommandName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static void Remove(CommandAlias alias)
        {
            if (Find(alias.Name) == alias) entries.Remove(alias.Name);
        }

        internal static bool Valid(string line)
        {
            if (string.IsNullOrEmpty(line) || line.Length > 100) return false;
            bool command = false;
            foreach (char c in line)
            {
                if (char.IsControl(c) && c != '\t') return false;
                if (c != ';' && !char.IsWhiteSpace(c)) command = true;
            }
            return command;
        }

        internal static bool Expand(string line, out string text)
        {
            text = line;
            if (entries.Count == 0) return true;
            var path = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new StringBuilder();
            bool changed = false;
            int budget = 64;
            if (!ExpandInto(line, result, path, ref budget, ref changed) || result.Length == 0) return false;
            if (changed) text = result.ToString();
            return true;
        }

        private static bool ExpandInto(string line, StringBuilder result, HashSet<string> path, ref int budget, ref bool changed)
        {
            foreach (string raw in line.Split(';'))
            {
                string item = raw.Trim();
                if (item.Length == 0) continue;
                if (--budget < 0) return false;
                string[] words = item.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                var alias = Find(words[0]);
                if (alias == null || !alias.Active)
                {
                    if (result.Length > 0) result.Append(';');
                    result.Append(item);
                    if (result.Length > 100) return false;
                    continue;
                }
                changed = true;
                if (!path.Add(alias.Name) || path.Count > 8) return false;
                var expanded = new StringBuilder();
                string template = alias.Template;
                for (int i = 0; i < template.Length; i++)
                {
                    if (template[i] == '$' && i + 1 < template.Length)
                    {
                        char next = template[i + 1];
                        if (next == '*')
                        {
                            expanded.Append(string.Join(" ", words, 1, words.Length - 1));
                            i++;
                            continue;
                        }
                        if (next >= '1' && next <= '9')
                        {
                            int position = next - '0';
                            if (position >= words.Length) return false;
                            expanded.Append(words[position]);
                            i++;
                            continue;
                        }
                    }
                    expanded.Append(template[i]);
                }
                string nested = expanded.ToString();
                if (!Valid(nested) || !ExpandInto(nested, result, path, ref budget, ref changed)) return false;
                path.Remove(alias.Name);
            }
            return true;
        }
    }
}
