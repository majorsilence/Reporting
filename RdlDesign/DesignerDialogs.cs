// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;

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
