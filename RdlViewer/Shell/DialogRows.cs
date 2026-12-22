// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using Majorsilence.Forms;
using Size = System.Drawing.Size;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>One control of a row of <see cref="DialogRows"/>, with its width where that is fixed.</summary>
    internal readonly struct DialogCell
    {
        internal DialogCell(Control control, int width = 0)
        {
            Control = control;
            Width = width;
        }

        internal Control Control { get; }

        /// <summary>Its width; 0 for what its text needs, or for a field a share of what the row has left.</summary>
        internal int Width { get; }

        public static implicit operator DialogCell(Control control) => new DialogCell(control);
    }

    /// <summary>
    /// The content of a dialog: controls in rows, each with an optional name before it, in the space
    /// there is. The widths of names, buttons and check boxes come from their text, so that a
    /// translation needs no layout of its own.
    /// </summary>
    internal sealed class DialogRows : Panel
    {
        internal const int FieldHeight = 26;
        private const int CheckHeight = 22;
        private const int RowGap = 8;
        private const int CellGap = 8;
        private const int NameGap = 12;
        private const int FieldMinimum = 60;

        private sealed class Row
        {
            internal Control Name;
            internal DialogCell[] Cells = Array.Empty<DialogCell>();
            internal bool Indented;
            internal bool Note;
            internal int FillMinimum;   // more than 0: takes a share of the height left over
            internal int Gap;           // only a space
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly HashSet<Control> _hidden = new HashSet<Control>();
        private int _tabIndex;

        internal DialogRows() => TabStop = false;

        /// <summary>A row of a name and what it names.</summary>
        internal DialogRows Field(Control name, params DialogCell[] cells) => Add(new Row { Name = name, Cells = cells });

        /// <summary>A row without a name, from the left edge.</summary>
        internal DialogRows Line(params DialogCell[] cells) => Add(new Row { Cells = cells });

        /// <summary>A row without a name that starts where the fields do.</summary>
        internal DialogRows Under(params DialogCell[] cells) => Add(new Row { Cells = cells, Indented = true });

        /// <summary>A text over the whole width, on as many lines as it takes.</summary>
        internal DialogRows Note(Control text) => Add(new Row { Cells = new DialogCell[] { text }, Note = true });

        /// <summary>A row that takes the height the others leave, and at least <paramref name="minimum"/>.</summary>
        internal DialogRows Fill(int minimum, params DialogCell[] cells) => Add(new Row { Cells = cells, FillMinimum = minimum });

        /// <summary>As <see cref="Fill"/>, with a name before it.</summary>
        internal DialogRows FillField(int minimum, Control name, params DialogCell[] cells) => Add(new Row { Name = name, Cells = cells, FillMinimum = minimum });

        /// <summary>Space between two groups of rows.</summary>
        internal DialogRows Space(int height = 8) => Add(new Row { Gap = height });

        /// <summary>
        /// Shows or hides a control; a row with none left takes no space. (Reading Visible instead would
        /// answer for the page the rows are on as well.)
        /// </summary>
        internal void Show(Control control, bool show)
        {
            control.Visible = show;
            if (show ? _hidden.Remove(control) : _hidden.Add(control))
                PerformLayout();
        }

        private DialogRows Add(Row row)
        {
            _rows.Add(row);
            SuspendLayout();
            if (row.Name != null)
                Adopt(row.Name);
            foreach (DialogCell cell in row.Cells)
                Adopt(cell.Control);
            ResumeLayout(false);
            return this;
        }

        private void Adopt(Control control)
        {
            control.Dock = DockStyle.None;
            control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            control.AutoSize = false;
            control.TabIndex = _tabIndex++;
            if (control is Label label)
                label.TextAlign = Majorsilence.Forms.ContentAlignment.MiddleLeft;
            // names change with what is picked ("Connection" or "Shared data source file")
            control.TextChanged += (sender, e) =>
            {
                if (sender is Label || sender is Button)
                    PerformLayout();
            };
            Controls.Add(control);
        }

        private bool Shown(Row row) => row.Gap > 0 || row.Cells.Any(c => !_hidden.Contains(c.Control));

        private int NameWidth() => _rows.Where(r => r.Name != null && Shown(r)).Select(r => TextWidth(r.Name) + 4).DefaultIfEmpty(0).Max();

        private static int TextWidth(Control control) => (int)Math.Ceiling(TextRenderer.MeasureText(control.Text ?? "", control.Font).Width * 1.02f) + 1;

        /// <summary>The width a control's text needs, or 0 for a field that takes what there is.</summary>
        private static int Natural(DialogCell cell)
        {
            if (cell.Width > 0)
                return cell.Control is DialogRows fixedRows ? Math.Max(cell.Width, fixedRows.LeastWidth()) : cell.Width;
            switch (cell.Control)
            {
                case Button button:
                    int text = TextWidth(button);
                    // a sign ("...", ">", "fx") rather than a word
                    return !(button.Text ?? "").Any(char.IsLetter) || button.Text == "fx" ? Math.Max(FieldHeight + 4, text + 12) : Math.Max(76, text + 26);
                case CheckBox _:
                case RadioButton _:
                    return TextWidth(cell.Control) + 28;
                case Label _:
                    return TextWidth(cell.Control) + 6;
                case NumericUpDown _:
                    return 72;
                default:
                    return 0;
            }
        }

        private static int HeightOf(DialogCell cell, int width)
        {
            switch (cell.Control)
            {
                case DialogRows rows:
                    return rows.HeightFor(width);
                case CheckBox _:
                case RadioButton _:
                case Label _:
                    return CheckHeight;
                default:
                    return FieldHeight;
            }
        }

        private static int NoteHeight(Control text, int width) =>
            TextRenderer.MeasureText(text.Text ?? "", text.Font, new Size(Math.Max(width, 1), int.MaxValue), TextFormatFlags.WordBreak).Height + 4;

        private int[] Widths(Row row, int width)
        {
            DialogCell[] cells = row.Cells.Where(c => !_hidden.Contains(c.Control)).ToArray();
            int[] widths = cells.Select(Natural).ToArray();
            int left = width - widths.Sum() - CellGap * Math.Max(0, cells.Length - 1);
            int fields = widths.Count(w => w == 0);
            for (int i = 0; i < widths.Length; i++)
            {
                if (widths[i] == 0)
                {
                    int share = Math.Max(FieldMinimum, left / fields);
                    widths[i] = share;
                    left -= share;
                    fields--;
                }
            }
            return widths;
        }

        private int RowHeight(Row row, int width, int names)
        {
            if (row.Gap > 0)
                return row.Gap;
            if (row.Note)
                return NoteHeight(row.Cells[0].Control, width);
            int offset = row.Name != null || row.Indented ? names : 0;
            int[] widths = Widths(row, width - offset);
            DialogCell[] cells = row.Cells.Where(c => !_hidden.Contains(c.Control)).ToArray();
            int height = row.FillMinimum;
            for (int i = 0; i < cells.Length; i++)
            {
                if (row.FillMinimum == 0 || cells[i].Control is DialogRows)
                    height = Math.Max(height, HeightOf(cells[i], widths[i]));
            }
            return height;
        }

        private int NameColumn()
        {
            int names = NameWidth();
            return names == 0 ? 0 : names + NameGap;
        }

        /// <summary>The least height its rows need at a width.</summary>
        internal int HeightFor(int width)
        {
            int names = NameColumn();
            Row[] rows = _rows.Where(Shown).ToArray();
            return rows.Sum(r => RowHeight(r, width, names)) + RowGap * Math.Max(0, rows.Length - 1) + Padding.Vertical;
        }

        /// <summary>The least width its rows need.</summary>
        internal int LeastWidth()
        {
            int names = NameColumn(), width = 0;
            // a note wraps, but its longest word does not
            foreach (Row row in _rows.Where(r => Shown(r) && r.Note))
                width = Math.Max(width, (row.Cells[0].Control.Text ?? "").Split(' ').Max(word => TextRenderer.MeasureText(word, row.Cells[0].Control.Font).Width) + 4);
            foreach (Row row in _rows.Where(r => Shown(r) && !r.Note && r.Gap == 0))
            {
                DialogCell[] cells = row.Cells.Where(c => !_hidden.Contains(c.Control)).ToArray();
                // the fields of a row share its width evenly, so each is given what the widest needs
                int[] natural = cells.Select(Natural).ToArray();
                int fields = natural.Count(w => w == 0);
                int field = cells.Where((c, i) => natural[i] == 0).Select(c => c.Control is DialogRows rows ? rows.LeastWidth() : FieldMinimum).DefaultIfEmpty(0).Max();
                int needed = (row.Name != null || row.Indented ? names : 0) + CellGap * (cells.Length - 1) + natural.Sum() + fields * field;
                width = Math.Max(width, needed);
            }
            return width + Padding.Horizontal;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Width <= 0 || _rows.Count == 0)
                return;

            int width = Width - Padding.Horizontal, names = NameColumn();
            Row[] rows = _rows.Where(Shown).ToArray();
            int spare = Height - HeightFor(width);
            int fills = rows.Count(r => r.FillMinimum > 0);
            int y = Padding.Top;
            foreach (Row row in rows)
            {
                int height = RowHeight(row, width, names);
                if (row.FillMinimum > 0 && spare > 0)
                {
                    int share = spare / fills--;
                    height += share;
                    spare -= share;
                }
                Place(row, y, height, width, names);
                y += height + RowGap;
            }
        }

        private void Place(Row row, int y, int height, int width, int names)
        {
            if (row.Gap > 0)
                return;
            if (row.Note)
            {
                row.Cells[0].Control.SetBounds(Padding.Left, y, width, height);
                return;
            }

            int offset = row.Name != null || row.Indented ? names : 0;
            int x = Padding.Left + offset;
            row.Name?.SetBounds(Padding.Left, y + (Math.Min(height, FieldHeight) - CheckHeight) / 2, names - NameGap, CheckHeight);
            if (row.Name != null)
                row.Name.Visible = true;

            int[] widths = Widths(row, width - offset);
            DialogCell[] cells = row.Cells.Where(c => !_hidden.Contains(c.Control)).ToArray();
            for (int i = 0; i < cells.Length; i++)
            {
                Control control = cells[i].Control;
                bool fills = row.FillMinimum > 0 && !(control is Button || control is CheckBox || control is RadioButton || control is Label)
                    || control is DialogRows;
                int h = fills ? height : HeightOf(cells[i], widths[i]);
                int line = row.FillMinimum > 0 ? h : height;
                control.SetBounds(x, y + (line - h) / 2, widths[i], h);
                // a text box keeps the height of its font: centre what it made of it
                if (!fills && control.Height < h)
                    control.Top = y + (line - control.Height) / 2;
                x += widths[i] + CellGap;
            }
        }
    }
}
