using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    /// <summary>Register once during plugin startup or on the main thread. Dispose on shutdown.</summary>
    public static partial class Terminal
    {
        internal sealed class Registration : IDisposable
        {
            internal readonly string Owner;
            internal readonly CommandDefinition Definition;
            internal readonly Action<CommandContext> Handler;
            internal readonly Func<MissionSnapshot, bool> AvailableWhen;
            internal bool Blocked;
            internal bool PredicateFailed;

            internal Registration(string owner, string name, string description, string example,
                Action<CommandContext> handler, Func<MissionSnapshot, bool> availableWhen)
            {
                Owner = owner;
                Definition = new CommandDefinition(name, description, example);
                Handler = handler;
                AvailableWhen = availableWhen;
            }

            public void Dispose()
            {
                var name = Definition.CommandName;
                if (IsRegistered)
                {
                    Commands.Remove(name);
                    entries = null;
                }
            }

            internal bool IsRegistered =>
                Commands.TryGetValue(Definition.CommandName, out var current) && current == this;
        }

        internal static readonly Dictionary<string, Registration> Commands =
            new Dictionary<string, Registration>(StringComparer.OrdinalIgnoreCase);
        private static ConsoleWindow3 console;
        private static TerminalAdapter adapter;
        private static Registration[] entries;

        // A visibility callback can dispose a registration during a console query.
        internal static Registration[] Entries
        {
            get
            {
                if (entries == null)
                {
                    entries = new Registration[Commands.Count];
                    Commands.Values.CopyTo(entries, 0);
                }
                return entries;
            }
        }

        /// <summary>
        /// Reserves a name across missions. Duplicate command names throw. A game command
        /// or player alias takes precedence and suppresses the registration while in conflict.
        /// Keep availableWhen fast. The console checks it during completion, help and execution.
        /// </summary>
        public static IDisposable Register(string ownerId, string name, string description,
            string example, Action<CommandContext> handler, Func<MissionSnapshot, bool> availableWhen = null)
        {
            if (string.IsNullOrEmpty(ownerId) || ownerId.Trim().Length == 0)
                throw new ArgumentException("Supply the mod's plugin ID.", nameof(ownerId));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            name = CheckName(name);
            if (Aliases.Find(name) != null) throw new InvalidOperationException(name + " is already an alias.");
            var registration = new Registration(ownerId, name, description ?? "", example ?? "", handler, availableWhen);
            Commands.Add(name, registration);
            entries = null;
            return registration;
        }

        internal static string CheckName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 100)
                throw new ArgumentException("Supply a command name of 1 to 100 characters.", nameof(name));

            name = name.ToLowerInvariant();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c >= 'a' && c <= 'z') continue;
                if (i > 0 && (c == '_' || (c >= '0' && c <= '9'))) continue;
                throw new ArgumentException("Expected a letter followed by letters, digits or underscores.", nameof(name));
            }

            // The console handles help prefixes, clear and door/airlock shortcuts before lookup.
            if ("help".StartsWith(name, StringComparison.Ordinal) || name == "clear" ||
                ((name[0] == 'd' || name[0] == 'a') && int.TryParse(name.Substring(1), out _)))
                throw new ArgumentException("Reserved console input: " + name, nameof(name));
            if (Commands.TryGetValue(name, out var existing))
                throw new InvalidOperationException(name + " is already registered by " + existing.Owner + ".");

            return name;
        }

        // Attach from the mission monitor. Plugin Awake can run on the loader thread.
        internal static void Update()
        {
            if (Commands.Count == 0)
            {
                if (!ReferenceEquals(console, null)) Detach();
                return;
            }
            var current = ConsoleWindow3.Instance;
            if (current == null)
            {
                Detach();
                return;
            }
            if (ReferenceEquals(console, current)) return;
            Detach();

            console = current;
            try
            {
                adapter = new TerminalAdapter(current);
                console.AddCommandableObject(adapter);
            }
            catch (Exception error)
            {
                // Don't retry an incompatible game build every sample.
                Mission.ReportError?.Invoke(error);
            }
        }

        internal static bool IsActive(TerminalAdapter provider) =>
            adapter == provider && console != null && ReferenceEquals(console, ConsoleWindow3.Instance) &&
            DungeonManager.Instance != null && !DungeonManager.Instance.IsExiting;

        internal static void Detach()
        {
            if (adapter != null && console != null) console.RemoveCommandableObject(adapter);
            console = null;
            adapter = null;
        }

        internal static void Shutdown()
        {
            Detach();
            Commands.Clear();
            entries = null;
        }
    }
}
