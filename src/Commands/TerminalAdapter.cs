using System;
using System.Collections.Generic;
using System.Reflection;

namespace DuskersAPI
{
    internal sealed class TerminalAdapter : ICommandable
    {
        private readonly ConsoleWindow3 console;
        private readonly HashSet<string> builtIns;
        private readonly List<CommandDefinition> available = new List<CommandDefinition>();
        private string pending;

        internal TerminalAdapter(ConsoleWindow3 console)
        {
            this.console = console;
            builtIns = ReadLibrary();
        }

        internal static HashSet<string> ReadLibrary()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // GetCommands requires a group name. Read all groups once, including
            // inactive upgrades, without adding anything to the game's library.
            CommandHelper.Initialize();
            var field = typeof(CommandHelper).GetField("_commandLookup", BindingFlags.Static | BindingFlags.NonPublic);
            var library = field?.GetValue(null) as Dictionary<string, List<CommandDefinition>>;
            if (library == null)
                throw new InvalidOperationException("Cannot check Duskers command names. Mod commands disabled.");
            foreach (var group in library.Values)
                foreach (var command in group)
                    names.Add(command.CommandName);
            return names;
        }

        public string CommandHeader => "Mods";
        public bool IsPrimaryCommandContext { get; set; }
        public List<CommandDefinition> QueryDeveloperSpecialCaseCommands() => new List<CommandDefinition>();
        public List<CommandDefinition> QueryContextCommands() => QueryAvailableCommands();

        public List<CommandDefinition> QueryAvailableCommands()
        {
            // Native help appends global commands to the returned list.
            available.Clear();
            if (!Terminal.IsActive(this)) return available;
            foreach (var entry in Terminal.Entries)
                if (entry.IsRegistered && CanRun(entry)) available.Add(entry.Definition);
            return available;
        }

        private bool CanRun(Terminal.Registration entry, MissionSnapshot mission = null)
        {
            string name = entry.Definition.CommandName;
            bool blocked = builtIns.Contains(name);
            // The player can reload aliases without leaving the mission.
            foreach (var alias in CommandHelper.GetAliasCommands())
                if (string.Equals(alias.CommandName, name, StringComparison.OrdinalIgnoreCase))
                {
                    blocked = true;
                    break;
                }
            if (blocked && !entry.Blocked)
                Mission.ReportError?.Invoke(new InvalidOperationException(
                    entry.Owner + ": '" + name + "' conflicts with a game command or alias."));
            entry.Blocked = blocked;
            if (blocked) return false;
            if (entry.AvailableWhen == null) return true;
            if (mission == null) mission = Mission.Current;
            if (mission == null) return false;
            try
            {
                bool visible = entry.AvailableWhen(mission);
                entry.PredicateFailed = false;
                return visible && entry.IsRegistered;
            }
            catch (Exception error)
            {
                if (!entry.PredicateFailed)
                    Mission.ReportError?.Invoke(new InvalidOperationException(
                        entry.Owner + ": availability check for '" + name + "' failed.", error));
                entry.PredicateFailed = true;
                return false;
            }
        }

        public void ExecuteCommand(ExecutedCommand command, bool partOfMultiCommand)
        {
            // Duskers broadcasts commands to providers. Never claim another provider's definition.
            if (command.Handled || !Terminal.Commands.TryGetValue(command.Command.CommandName, out var entry) ||
                !ReferenceEquals(entry.Definition, command.Command) || !Terminal.IsActive(this)) return;
            var mission = Mission.Current;
            if (mission == null || !CanRun(entry, mission)) return;

            command.Handled = true;
            bool confirmed = command.RequestConfirmed && !partOfMultiCommand && !string.IsNullOrEmpty(pending) &&
                string.Equals(pending, command.RawCommandLine, StringComparison.Ordinal);
            pending = null;
            command.RequestConfirmed = confirmed;
            var context = new CommandContext(console, command, partOfMultiCommand, mission, confirmed);
            try
            {
                var owner = Mods.Find(entry.Owner);
                if (owner == null) entry.Handler(context);
                else if (!owner.Invoke("command " + context.Name, entry.Handler, context))
                    ConsoleWindow3.SendConsoleResponse(entry.Owner + ": command failed.", ConsoleMessageType.Error);
            }
            catch (Exception error)
            {
                string message = entry.Owner + ": command '" + context.Name + "' failed.";
                Mission.ReportError?.Invoke(new InvalidOperationException(message, error));
                ConsoleWindow3.SendConsoleResponse(message, ConsoleMessageType.Error);
            }
            finally
            {
                if (command.RequestConfirmation) pending = command.RawCommandLine;
                context.Close();
            }
        }
    }
}
