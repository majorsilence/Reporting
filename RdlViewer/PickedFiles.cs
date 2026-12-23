// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// Files chosen in a dialog that have no path. The browser and phones give only a file's name and a stream; what
    /// is opened there is copied to a file of the application's own (in the browser's memory, there), so that
    /// everything that works with paths still can. Saving to such a copy saves nothing for the user: see <see cref="IsCopy"/>.
    /// </summary>
    internal static class PickedFiles
    {
        private static readonly string s_root = Path.Combine(Path.GetTempPath(), "majorsilence-reporting-" + Guid.NewGuid().ToString("N"));

        /// <summary>Whether a file is a copy this class made, and so not a place to save the user's work.</summary>
        internal static bool IsCopy(Uri file) =>
            file != null && file.IsFile && file.LocalPath.StartsWith(s_root + Path.DirectorySeparatorChar, StringComparison.Ordinal);

        /// <summary>A path of its own for a copy, which keeps the file's name.</summary>
        internal static string NewCopyPath(string name)
        {
            string folder = Path.Combine(s_root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, Path.GetFileName(name));
        }

        /// <summary>The paths of the files chosen in a dialog: their own, or those of the copies made here.</summary>
        internal static async Task<IReadOnlyList<string>> LocalPathsAsync(OpenFileDialog dialog)
        {
            var paths = new List<string>();
            foreach (PickedFile file in dialog.SelectedFiles)
            {
                if (Path.IsPathRooted(file.Path))
                {
                    paths.Add(file.Path);
                    continue;
                }
                string path = NewCopyPath(file.Name);
                await using Stream chosen = await file.OpenReadAsync();
                await using FileStream copy = File.Create(path);
                await chosen.CopyToAsync(copy);
                paths.Add(path);
            }
            return paths;
        }

        /// <summary>Saves to the file chosen in a dialog: by its path, or through the dialog when it has none.</summary>
        internal static async Task SaveAsync(SaveFileDialog dialog, Func<string, Task> toPath, Func<Stream, Task> toStream)
        {
            if (Path.IsPathRooted(dialog.FileName))
            {
                await toPath(dialog.FileName);
                return;
            }
            // Written to memory first, so that a report that cannot be saved does not leave an empty file.
            using var content = new MemoryStream();
            await toStream(content);
            content.Position = 0;
            await using Stream file = await dialog.OpenFileAsync();
            await content.CopyToAsync(file);
        }

        /// <summary>
        /// The name a save dialog starts with for a report that has none. A browser may save without asking, and so
        /// needs a real one.
        /// </summary>
        internal static string NameForNew(string extension) => (OperatingSystem.IsBrowser() ? "report." : "*.") + extension;
    }
}
