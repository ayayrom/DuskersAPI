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
        private Confirmation pending;

        // Native confirmation identifies a command by name. A drone can be selected,
        // replaced or renumbered without changing the line that the player repeats.
        private sealed class Confirmation
        {
            private readonly CommandDefinition definition;
            private readonly string text;
            private readonly string[] arguments;
            private readonly int[] targets;
            private readonly MissionSnapshot mission;

            internal Confirmation(ExecutedCommand command, MissionSnapshot mission)
            {
                definition = command.Command;
                text = command.RawCommandLine;
                arguments = command.Arguments.ToArray();
                targets = command.DroneNumbers.ToArray();
                this.mission = mission;
            }

            private static bool SameDrone(DroneInfo before, DroneInfo after) =>
                before == after || before != null && after != null && before.InstanceId == after.InstanceId &&
                before.PersistentId == after.PersistentId && before.Number == after.Number;

            internal bool Matches(ExecutedCommand command, MissionSnapshot current)
            {
                if (!ReferenceEquals(definition, command.Command) || string.IsNullOrEmpty(text) ||
                    text != command.RawCommandLine || mission.Id != current.Id ||
                    arguments.Length != command.Arguments.Count || targets.Length != command.DroneNumbers.Count) return false;
                for (int i = 0; i < arguments.Length; i++)
                    if (arguments[i] != command.Arguments[i]) return false;
                if (targets.Length == 0) return SameDrone(mission.SelectedDrone, current.SelectedDrone);
                for (int i = 0; i < targets.Length; i++)
                {
                    int number = targets[i];
                    if (number != command.DroneNumbers[i] ||
                        !SameDrone(mission.GetDrone(number), current.GetDrone(number))) return false;
                }
                return true;
            }
        }

        internal void CancelConfirmation() => pending = null;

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
            var request = pending;
            pending = null;
            var mission = Mission.ForCommand();
            if (mission == null || !CanRun(entry, mission)) return;

            command.Handled = true;
            bool confirmed = command.RequestConfirmed && !partOfMultiCommand && request != null &&
                request.Matches(command, mission);
            command.RequestConfirmed = confirmed;
            command.RequestConfirmation = false;
            var context = new CommandContext(console, command, partOfMultiCommand, mission, confirmed);
            bool completed = false;
            try
            {
                var owner = Mods.Find(entry.Owner);
                if (owner == null) entry.Handler(context);
                else if (!owner.Invoke("command " + context.Name, entry.Handler, context))
                {
                    ConsoleWindow3.SendConsoleResponse(entry.Owner + ": command failed.", ConsoleMessageType.Error);
                    return;
                }
                completed = true;
            }
            catch (Exception error)
            {
                string message = entry.Owner + ": command '" + context.Name + "' failed.";
                Mission.ReportError?.Invoke(new InvalidOperationException(message, error));
                ConsoleWindow3.SendConsoleResponse(message, ConsoleMessageType.Error);
            }
            finally
            {
                context.Close();
                if (!completed || !entry.IsRegistered || partOfMultiCommand) command.RequestConfirmation = false;
                if (command.RequestConfirmation) pending = new Confirmation(command, mission);
            }
        }
    }
}
