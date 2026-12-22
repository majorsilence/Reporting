// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// The sizes and pictures of the properties panel. Its colours and fonts are the ones every part of
    /// the designer and viewer that paints itself uses, <see cref="ChromePalette"/>.
    /// </summary>
    internal static class PanelPalette
    {
        /// <summary>The panel's width as the designer window and the designer control first show it.</summary>
        internal const int PanelWidth = 300;

        /// <summary>The height of the header (the selected item's type and name).</summary>
        internal const int HeaderHeight = 40;

        /// <summary>The height of a section's caption row.</summary>
        internal const int SectionHeight = 30;

        /// <summary>The height of a row of the Common view.</summary>
        internal const int RowHeight = 28;

        /// <summary>The height of a field within a row.</summary>
        internal const int FieldHeight = 24;

        /// <summary>The width of the labels' column.</summary>
        internal const int LabelWidth = 84;

        /// <summary>The space at either side of the panel's content.</summary>
        internal const int Inset = 12;

        /// <summary>The logical size the panel's pictures are drawn at.</summary>
        internal const int IconSize = 16;

        /// <summary>
        /// The picture of an icon key (see <see cref="DesignerIcons"/>) at the panel's icon size, sharp
        /// at the control's display scale, in a colour; null for a key with no picture.
        /// </summary>
        internal static Bitmap Icon(Control control, string iconKey, Color color, int size = IconSize)
        {
            string name = DesignerIcons.LucideName(iconKey);
            return name == null ? null : LucideIcons.Render(name, size, ChromePalette.Scale(control), color);
        }
    }

    /// <summary>
    /// The properties panel's text: the "Panel." strings of the shell's resources (RdlDesigner.resx),
    /// in the current language, or in English where there is no translation.
    /// </summary>
    internal static class PanelStrings
    {
        private static readonly System.Resources.ResourceManager s_strings = new System.Resources.ResourceManager(typeof(RdlDesigner));

        /// <summary>The string of a key; the key itself when there is none, so a missing string shows rather than vanishing.</summary>
        internal static string Get(string key)
        {
            if (key == null)
                return "";
            try
            {
                return s_strings.GetString(key, System.Globalization.CultureInfo.CurrentUICulture) ?? key;
            }
            catch (Exception ex) when (ex is System.Resources.MissingManifestResourceException || ex is InvalidOperationException)
            {
                return key;
            }
        }
    }
}
