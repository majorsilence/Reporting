// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Threading.Tasks;
using Majorsilence.Forms;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>
    /// One thing a designer or the reader can do, independent of the ribbon item, menu entry or key that asks
    /// for it. The shell registers a command per action and binds its ribbon and menus to them, so
    /// what an action does and when it is enabled or checked is decided in one place.
    /// </summary>
    internal sealed class ShellCommand
    {
        private readonly Action _execute;
        private readonly Func<Task> _executeAsync;
        private readonly Func<bool> _canExecute;
        private readonly Func<bool> _isAvailable;
        private readonly Func<bool> _isChecked;

        /// <param name="id">Stable id, for example "File.Save".</param>
        /// <param name="execute">What the command does.</param>
        /// <param name="canExecute">Whether it can run right now; null means always.</param>
        /// <param name="isChecked">Whether it shows as checked; null for a command that has no checked state.</param>
        /// <param name="isAvailable">See <see cref="IsAvailable"/>; null means the same as <paramref name="canExecute"/>.</param>
        public ShellCommand(string id, Action execute, Func<bool> canExecute = null,
            Func<bool> isChecked = null, Func<bool> isAvailable = null)
            : this(id, canExecute, isChecked, isAvailable)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        }

        /// <summary>A command whose work is asynchronous (it shows a dialog, saves or exports).</summary>
        public ShellCommand(string id, Func<Task> execute, Func<bool> canExecute = null,
            Func<bool> isChecked = null, Func<bool> isAvailable = null)
            : this(id, canExecute, isChecked, isAvailable)
        {
            _executeAsync = execute ?? throw new ArgumentNullException(nameof(execute));
        }

        private ShellCommand(string id, Func<bool> canExecute, Func<bool> isChecked, Func<bool> isAvailable)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A command needs an id.", nameof(id));
            Id = id;
            _canExecute = canExecute;
            _isChecked = isChecked;
            _isAvailable = isAvailable;
        }

        public string Id { get; }

        /// <summary>The keys that run the command from anywhere in the window, <see cref="Keys.None"/> when it has none.</summary>
        public Keys ShortcutKeys { get; set; } = Keys.None;

        /// <summary>Whether the command can run right now.</summary>
        public bool CanExecute => _canExecute == null || _canExecute();

        /// <summary>
        /// Whether the command belongs to the current view at all. A drop-down enables an entry from
        /// <see cref="CanExecute"/> as it opens; a ribbon button is always on screen and is only
        /// re-evaluated when the report, its view or its selection changes, so it is enabled from
        /// this instead. For most commands the two are the same. A few (cut, copy, paste, undo, redo)
        /// are left enabled wherever they could apply, and do nothing when there is nothing to act on.
        /// </summary>
        public bool IsAvailable => _isAvailable != null ? _isAvailable() : CanExecute;

        /// <summary>Whether the command has a checked state at all.</summary>
        public bool IsCheckable => _isChecked != null;

        public bool IsChecked => _isChecked != null && _isChecked();

        /// <summary>
        /// Runs the command. <see cref="CanExecute"/> is not consulted: like the click handlers the
        /// commands replaced, each one does nothing when it has nothing to act on.
        /// </summary>
        public void Execute()
        {
            if (_execute != null)
                _execute();
            else
                ExecuteAndForget();
        }

        /// <summary>Runs the command and completes when its work is done.</summary>
        public Task ExecuteAsync()
        {
            if (_execute == null)
                return _executeAsync();

            _execute();
            return Task.CompletedTask;
        }

        // async void on purpose: a failure surfaces where an event handler's would, instead of being
        // lost in a task nobody observes.
        private async void ExecuteAndForget()
        {
            await _executeAsync();
        }

        public override string ToString() => Id;
    }
}
