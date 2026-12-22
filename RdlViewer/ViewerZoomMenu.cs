// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Resources;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// The entries of a zoom drop-down: the two ways to fit the page, its actual size, and the levels.
    /// Shared by the viewer's toolbar and the report reader's ribbon.
    /// </summary>
    internal static class ViewerZoomMenu
    {
        /// <param name="menu">The drop-down to fill.</param>
        /// <param name="viewer">The viewer to zoom; may give null.</param>
        /// <param name="useIcon">Has an item show the picture of a <see cref="ViewerIcons"/> key.</param>
        internal static void Fill(ToolStripDropDownItem menu, Func<RdlViewer> viewer, Action<ToolStripItem, string> useIcon)
        {
            void Add(string name, string text, Action<RdlViewer> click)
            {
                var entry = new ToolStripMenuItem(text) { Name = name };
                if (ViewerIcons.Lucide.ContainsKey(name))
                    useIcon(entry, name);
                entry.Click += (sender, e) =>
                {
                    if (viewer() is { } shown)
                        click(shown);
                };
                menu.DropDownItems.Add(entry);
            }

            Add(ViewerIcons.FitPage, Strings.Viewer_FitPage, v => v.ZoomMode = ZoomEnum.FitPage);
            Add(ViewerIcons.FitWidth, Strings.Viewer_FitWidth, v => v.ZoomMode = ZoomEnum.FitWidth);
            Add(ViewerIcons.ActualSize, Strings.Viewer_ActualSize, v => v.Zoom = 1);
            menu.DropDownItems.Add(new ToolStripSeparator());
            foreach (float level in RdlViewer.ZoomLevels)
                Add("Viewer.Zoom." + (level * 100).ToString("0", CultureInfo.InvariantCulture), level.ToString("P0", CultureInfo.CurrentCulture), v => v.Zoom = level);

            menu.DropDownOpening += (sender, e) =>
            {
                string now = viewer()?.ZoomText();
                foreach (ToolStripMenuItem entry in menu.DropDownItems.OfType<ToolStripMenuItem>())
                    entry.Checked = entry.Text == now;
            };
        }
    }
}
