// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Drawing;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>
    /// The canvas's own colours, from the theme each time they are read (see <see cref="ChromeColors"/>).
    /// The paper and the map's shapes are never themed.
    /// </summary>
    internal static class MapColors
    {
        /// <summary>Around the paper.</summary>
        internal static Color Ground => ChromeColors.Resolve("--rdl-area-background", Color.LightGray, () => ChromeColors.FromToken(Theme.ControlMidColor));

        /// <summary>The line around the paper.</summary>
        internal static Color PaperEdge => ChromeColors.Resolve("--rdl-page-edge", Color.Gray, () => ChromeColors.FromToken(Theme.BorderHighColor));

        /// <summary>The outline of a selected shape; red, as it always was, in a theme that does not say.</summary>
        internal static Color Selection => ChromeColors.Resolve("--rdl-selection-border", Color.Red);

        /// <summary>The outline of the squares at the points of a selected shape.</summary>
        internal static Color Handle => ChromeColors.Resolve("--rdl-handle", Color.Red);

        /// <summary>A message on the paper, which is white in a dark theme too.</summary>
        internal static Color PaperText => Color.FromArgb(0x56, 0x60, 0x70);
    }
}
