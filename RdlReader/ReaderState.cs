// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlReader
{
    /// <summary>
    /// What the reader keeps from one run to the next, in readerstate.xml: the reports that were open, the
    /// recent ones and the theme. Files written by earlier versions, which kept no theme, are read as they
    /// are, and those versions read this one's.
    /// </summary>
    internal sealed class ReaderState
    {
        private const int RecentFilesMax = 5;

        /// <summary>Where the state is kept.</summary>
        internal static string FileName => Path.Combine(Rdl.Utility.Paths.MajorsilenceRoamingFolder(), "readerstate.xml");

        /// <summary>The reports that were open, in the order of their tabs.</summary>
        internal List<string> CurrentFiles { get; } = new List<string>();

        /// <summary>The reports opened recently, the latest first.</summary>
        internal List<string> RecentFiles { get; } = new List<string>();

        /// <summary>
        /// The theme's name: the default light one until there is a state file; null when the file, an
        /// earlier version's, has none, which leaves the reader looking as that version did.
        /// </summary>
        internal string Theme { get; set; }

        /// <summary>Puts a report at the head of <see cref="RecentFiles"/>.</summary>
        internal void NoteRecent(string file)
        {
            RecentFiles.Remove(file);
            RecentFiles.Insert(0, file);
            if (RecentFiles.Count > RecentFilesMax)
                RecentFiles.RemoveRange(RecentFilesMax, RecentFiles.Count - RecentFilesMax);
        }

        /// <summary>Reads the state; what cannot be read, and files that are gone, are left out.</summary>
        internal static ReaderState Load()
        {
            var state = new ReaderState();
            try
            {
                var xDoc = new XmlDocument();
                xDoc.Load(FileName);
                foreach (XmlNode node in xDoc.SelectSingleNode("//readerstate").ChildNodes)
                {
                    switch (node.Name)
                    {
                        case "RecentFiles":
                            foreach (string file in Files(node))
                                state.NoteRecent(file);     // the file has the latest last
                            break;
                        case "CurrentFiles":
                            foreach (string file in Files(node))
                            {
                                if (!state.CurrentFiles.Contains(file))
                                    state.CurrentFiles.Add(file);
                            }
                            break;
                        case "Theme":
                            state.Theme = node.InnerText.Trim();
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // no state yet, or none that can be read: a new one
                state.Theme ??= ThemeApplier.ModernLight;
            }
            return state;
        }

        private static IEnumerable<string> Files(XmlNode list)
        {
            foreach (XmlNode node in list.ChildNodes)
            {
                string file = node.InnerText.Trim();
                if (File.Exists(file))          // only add it if it exists
                    yield return file;
            }
        }

        /// <summary>Writes the state; a failure is not reported.</summary>
        internal void Save()
        {
            try
            {
                var xDoc = new XmlDocument();
                xDoc.AppendChild(xDoc.CreateProcessingInstruction("xml", "version='1.0' encoding='UTF-8'"));
                XmlNode root = xDoc.AppendChild(xDoc.CreateElement("readerstate"));
                Add(root, "CurrentFiles", CurrentFiles);
                var oldestFirst = new List<string>(RecentFiles);
                oldestFirst.Reverse();
                Add(root, "RecentFiles", oldestFirst);
                if (!string.IsNullOrEmpty(Theme))
                    root.AppendChild(xDoc.CreateElement("Theme")).InnerText = Theme;

                Directory.CreateDirectory(Path.GetDirectoryName(FileName));
                xDoc.Save(FileName);
            }
            catch (Exception)
            {
                // still want to leave even on error
            }
        }

        private static void Add(XmlNode root, string name, IEnumerable<string> files)
        {
            XmlNode list = root.AppendChild(root.OwnerDocument.CreateElement(name));
            foreach (string file in files)
                list.AppendChild(root.OwnerDocument.CreateElement("file")).InnerText = file;
        }
    }
}
