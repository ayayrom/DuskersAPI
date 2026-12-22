using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace DuskersAPI
{
    /// <summary>Arguments and explicit drone targets as parsed by the native console.</summary>
    public sealed class CommandContext
    {
        public string Name { get; }
        public MissionSnapshot Mission { get; }
        public string RawCommandLine { get; }
        public ReadOnlyCollection<string> Arguments { get; }
        public ReadOnlyCollection<int> DroneNumbers { get; }
        public bool IsPartOfSequence { get; }
        public bool IsConfirmed { get; }
        private readonly ExecutedCommand native;

        private ConsoleWindow3 console;
        private readonly string example;

        internal CommandContext(ConsoleWindow3 console, ExecutedCommand command, bool partOfSequence,
            MissionSnapshot mission, bool confirmed)
        {
            native = command;
            IsConfirmed = confirmed;
            this.console = console;
            Mission = mission;
            Name = command.Command.CommandName;
            example = command.Command.Example;
            RawCommandLine = command.RawCommandLine;
            Arguments = command.Arguments.AsReadOnly();
            DroneNumbers = command.DroneNumbers.AsReadOnly();
            IsPartOfSequence = partOfSequence;
        }

        public void Reply(string message) => Send(message, ConsoleMessageType.Info);

        /// <summary>Return false until the player repeats the same command and arguments outside a sequence.</summary>
        public bool Confirm(string question)
        {
            if (console == null) throw new InvalidOperationException("Confirm during the command handler only.");
            if (IsConfirmed) return true;
            if (IsPartOfSequence) Alert("Run this command separately to confirm.");
            else
            {
                Alert(question);
                native.RequestConfirmation = true;
            }
            return false;
        }
        public void Alert(string message) => Send(message, ConsoleMessageType.Warning);

        /// <summary>Check non-target arguments and show the command example on failure.</summary>
        public bool CheckArgumentCount(int minimum, int maximum)
        {
            if (minimum < 0) throw new ArgumentOutOfRangeException(nameof(minimum));
            if (maximum < minimum) throw new ArgumentOutOfRangeException(nameof(maximum));
            if (Arguments.Count >= minimum && Arguments.Count <= maximum) return true;
            Alert(string.IsNullOrEmpty(example) ? "Invalid arguments for " + Name : "Usage: " + example);
            return false;
        }

        /// <summary>Resolve all explicit targets, or the selected drone when none were given.</summary>
        public bool TryGetDrones(out ReadOnlyCollection<DroneInfo> drones)
        {
            drones = null;
            var targets = new List<DroneInfo>();
            if (DroneNumbers.Count == 0)
            {
                if (Mission.SelectedDrone == null)
                {
                    Alert("Select a drone or specify its number.");
                    return false;
                }
                targets.Add(Mission.SelectedDrone);
            }
            foreach (int number in DroneNumbers)
            {
                var drone = Mission.GetDrone(number);
                if (drone == null)
                {
                    Alert("Unknown drone: " + number);
                    return false;
                }
                targets.Add(drone);
            }
            drones = targets.AsReadOnly();
            return true;
        }

        private void Send(string message, ConsoleMessageType type)
        {
            if (console == null || !ReferenceEquals(console, ConsoleWindow3.Instance))
                throw new InvalidOperationException("Reply during the command handler only.");
            if (message == null) throw new ArgumentNullException(nameof(message));
            ConsoleWindow3.SendConsoleResponse(message, type);
        }

        internal void Close() => console = null;
    }
}
