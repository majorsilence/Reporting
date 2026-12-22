// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>
    /// What the map designer keeps from one run to the next, in mapdesignerstate.xml: its theme. Earlier
    /// versions kept nothing. What another version wrote there is left as it is.
    /// </summary>
    internal sealed class MapState
    {
        private XElement _root = new XElement("mapdesignerstate");

        /// <summary>Where the state is kept.</summary>
        internal static string FileName => Path.Combine(Rdl.Utility.Paths.MajorsilenceRoamingFolder(), "mapdesignerstate.xml");

        /// <summary>The theme's name; the default light one until another is chosen.</summary>
        internal string Theme { get; set; } = ThemeApplier.ModernLight;

        /// <summary>Reads the state; a file that is missing or cannot be read gives a new one.</summary>
        internal static MapState Load()
        {
            var state = new MapState();
            try
            {
                if (!File.Exists(FileName))
                    return state;
                XElement root = XDocument.Load(FileName).Root;
                if (root.Name != state._root.Name)
                    return state;
                state._root = root;
                string theme = root.Element("Theme")?.Value.Trim();
                // a theme only a later version knows would leave the window without one
                if (ThemeApplier.Names.Contains(theme, StringComparer.OrdinalIgnoreCase))
                    state.Theme = theme;
            }
            catch (Exception)
            {
                // damaged: the designer opens all the same
            }
            return state;
        }

        /// <summary>Writes the state; a failure is not reported.</summary>
        internal void Save()
        {
            try
            {
                _root.SetElementValue("Theme", Theme);
                new XDocument(_root).Save(FileName);
            }
            catch (Exception)
            {
                // the choice holds for this run
            }
        }
    }
}
