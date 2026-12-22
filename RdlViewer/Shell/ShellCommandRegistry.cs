// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections;
using System.Collections.Generic;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>The commands of one shell (a designer or the reader), by id and in the order they were registered.</summary>
    internal sealed class ShellCommandRegistry : IEnumerable<ShellCommand>
    {
        private readonly Dictionary<string, ShellCommand> _byId = new Dictionary<string, ShellCommand>(StringComparer.Ordinal);
        private readonly List<ShellCommand> _ordered = new List<ShellCommand>();

        public int Count => _ordered.Count;

        /// <summary>The command with this id.</summary>
        /// <exception cref="KeyNotFoundException">No command has the id.</exception>
        public ShellCommand this[string id]
        {
            get
            {
                if (!_byId.TryGetValue(id, out ShellCommand command))
                    throw new KeyNotFoundException($"No command is registered as '{id}'.");
                return command;
            }
        }

        public bool Contains(string id) => _byId.ContainsKey(id);

        public bool TryGet(string id, out ShellCommand command) => _byId.TryGetValue(id, out command);

        /// <exception cref="ArgumentException">A command with the same id is already registered.</exception>
        public ShellCommand Add(ShellCommand command)
        {
            if (command == null)
                throw new ArgumentNullException(nameof(command));
            if (_byId.ContainsKey(command.Id))
                throw new ArgumentException($"A command is already registered as '{command.Id}'.", nameof(command));

            _byId.Add(command.Id, command);
            _ordered.Add(command);
            return command;
        }

        public bool Remove(string id)
        {
            if (!_byId.TryGetValue(id, out ShellCommand command))
                return false;

            _byId.Remove(id);
            _ordered.Remove(command);
            return true;
        }

        public IEnumerator<ShellCommand> GetEnumerator() => _ordered.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
