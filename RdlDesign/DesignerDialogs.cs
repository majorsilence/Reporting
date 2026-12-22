// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>What the designer's dialogs add to <see cref="DialogStyle"/>: its strings and its pictures.</summary>
    internal static class DesignerDialogs
    {
        /// <summary>
        /// The header of a dialog: its own title over a line about it, <paramref name="about"/> being a
        /// "Dialog." string of the shell's resources or the text itself.
        /// </summary>
        internal static DialogHeader Header(Form form, string iconKey, string about) =>
            new DialogHeader(form.Text, PanelStrings.Get(about), (header, size) => PanelPalette.Icon(header, iconKey, ChromePalette.AccentText, size));

        /// <summary>The picture of a page in a dialog's list.</summary>
        internal static Func<Control, Color, int, Bitmap> Picture(string iconKey) =>
            (control, color, size) => PanelPalette.Icon(control, iconKey, color, size);

        /// <summary>A label with one of the shell's strings, for what a dialog's own resources have no name for.</summary>
        internal static Label Label(string key) => new Label { Text = PanelStrings.Get(key) };

        /// <summary>The two halves of an SQL editor: the tables and columns to put in at the left, the statement at the right.</summary>
        internal static void SqlSplit(SplitContainer split, TreeView tables, Button insert, TextBox statement)
        {
            insert.Text = PanelStrings.Get("Dialog.Insert");
            var list = new DialogRows().Fill(120, tables).Line(insert);
            list.Dock = DockStyle.Fill;
            split.Dock = DockStyle.Fill;
            split.Panel1.Controls.Clear();
            split.Panel1.Controls.Add(list);
            split.Panel2.Controls.Clear();
            statement.Dock = DockStyle.Fill;
            split.Panel2.Controls.Add(statement);
        }

        /// <summary>
        /// Makes an editor whose controls stand at fixed places as large as the font needs, and returns its
        /// size. The places are for a font of 5 by 13 on average, which macOS has; that of Linux
        /// is wider. The ratio is the one Windows Forms scales a form of that kind by.
        /// </summary>
        internal static System.Drawing.Size FitToFont(Control editor)
        {
            const string sample = "The quick brown fox jumped over the lazy dog.";
            const double divisor = 44.55;
            Font font = editor.Font ?? Control.DefaultFont;
            double pixels = font.SizeInPoints * 96 / 72;
            double width = (TextRenderer.MeasureText(sample, font, System.Drawing.Size.Empty, TextFormatFlags.NoPadding).Width + pixels / 3) / divisor;
            var factor = new System.Drawing.SizeF(Ratio(width, 5), Ratio(font.Height, 13));
            if (factor.Width > 1 || factor.Height > 1)
            {
                editor.Dock = DockStyle.None;       // a docked one keeps the size of what it is in
                editor.Scale(factor);
            }
            return editor.Size;

            static float Ratio(double now, int drawn)
            {
                double ratio = Math.Round(now) / drawn;
                return ratio > 1.01 ? (float)ratio + 0.08f : 1;
            }
        }

        /// <summary>
        /// A page that scrolls when it is smaller than the editor on it, whose controls stand where they
        /// were drawn.
        /// </summary>
        internal static void Scrolls(ScrollableControl page, Control editor, System.Drawing.Size natural)
        {
            page.AutoScroll = true;
            page.AutoScrollMinSize = natural;
            editor.Dock = DockStyle.Fill;
        }
    }
}
