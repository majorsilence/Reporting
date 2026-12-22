// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Collections.Generic;
using Majorsilence.Reporting.RdlViewer.Icons;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;

namespace Majorsilence.Reporting.RdlDesign.Icons
{
    /// <summary>
    /// The Lucide icons the designer window shows (see <see cref="LucideIconSet"/>, which draws them).
    /// The ones the viewer shows too are the viewer's; the rest are embedded here. Only the icons
    /// <see cref="DesignerIcons"/> names are.
    /// </summary>
    internal static class LucideIcons
    {
        /// <summary>Where the designer's own icons are, in this assembly's manifest resources: this, then the Lucide name, then ".svg".</summary>
        internal const string ResourcePrefix = "Majorsilence.Reporting.RdlDesign.Icons.Lucide.";

        private static readonly LucideIconSet s_set = new LucideIconSet(typeof(LucideIcons).Assembly, ResourcePrefix, ViewerIcons.Set);

        /// <summary>The Lucide names of the icons embedded in this assembly: without those that are the viewer's.</summary>
        internal static IEnumerable<string> EmbeddedNames() => s_set.EmbeddedNames();

        /// <summary>True when the named Lucide icon is embedded here or in the viewer.</summary>
        internal static bool Exists(string name) => s_set.Exists(name);

        /// <inheritdoc cref="LucideIconSet.Render"/>
        internal static Bitmap Render(string name, int logicalSize, float scale, Color color) => s_set.Render(name, logicalSize, scale, color);

        /// <inheritdoc cref="LucideIconSet.RenderSvg"/>
        internal static Bitmap RenderSvg(string svg, int pixels, Color color) => LucideIconSet.RenderSvg(svg, pixels, color);
    }
}
