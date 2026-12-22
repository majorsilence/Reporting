// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Rectangle = System.Drawing.Rectangle;
using StringAlignment = Majorsilence.Forms.Drawing.StringAlignment;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>
    /// The map's shapes by kind: polygons, text and lines. It has no selection of its own: what is
    /// selected on the canvas is what it shows, and choosing a row selects the shape there. Only the rows
    /// in view are drawn, and the rows are made again only when a shape comes, goes or is renamed (moving
    /// one is neither), so that a map of thousands of shapes is no slower to work on.
    /// </summary>
    internal sealed class ShapeList : Control
    {
        internal const int RowHeight = 26;
        private const int Inset = 6;
        private const int FontPixels = 13;
        private const int DetailPixels = 11;

        // A kind of shape, and whether its rows show.
        private sealed class Group
        {
            public string Element;      // of the map file
            public string Title;
            public bool Open = true;
            public int Count;
        }

        // The caption of a group, or a shape in it.
        private readonly struct Row
        {
            public Row(Group group, XmlNode shape = null, int number = 0) => (Group, Shape, Number) = (group, shape, number);
            public readonly Group Group;
            public readonly XmlNode Shape;      // null for the caption
            public readonly int Number;         // among its kind, from 1
        }

        private readonly DesignXmlDraw _map;
        private readonly VScrollBar _scroll = new VScrollBar { Visible = false, TabStop = false };
        private readonly Group[] _groups =
        {
            new Group { Element = "Polygon", Title = "Shapes.Polygons" },
            new Group { Element = "Text", Title = "Shapes.Text" },
            new Group { Element = "Lines", Title = "Shapes.Lines" },
        };
        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<XmlNode, int> _numbers = new Dictionary<XmlNode, int>();      // of every shape, shown or not
        private HashSet<XmlNode> _selected = new HashSet<XmlNode>();
        private XmlDocument _document;
        private bool _stale = true;
        private bool _choosing;         // the selection that changes is this list's doing
        private int _current;           // the row the keys move from
        private int _anchor;            // where a range of rows starts
        private int _hover = -1;

        internal ShapeList(DesignXmlDraw map)
        {
            _map = map;
            DoubleBuffered = true;
            TabStop = true;
            AccessibleName = MapStrings.Get("Shapes.Title");
            _scroll.SmallChange = RowHeight;
            _scroll.ValueChanged += (sender, e) => Invalidate();
            Controls.Add(_scroll);

            map.MapChange += _ => Follow(map.MapDoc);
            map.SelectionChange += _ => ShowSelection();
            Follow(map.MapDoc);
        }

        /// <summary>The Delete key was pressed.</summary>
        internal event EventHandler DeleteRequested;

        /// <summary>How often the rows were made; for tests.</summary>
        internal int Builds { get; private set; }

        // ── What it lists ────────────────────────────────────────────────────────

        // Listens to the document itself: an undo and the property grid change it as the canvas does.
        private void Follow(XmlDocument document)
        {
            if (_document != null)
            {
                _document.NodeInserted -= NodeChanged;
                _document.NodeRemoved -= NodeChanged;
                _document.NodeChanged -= NodeChanged;
            }
            _document = document;
            if (document != null)
            {
                document.NodeInserted += NodeChanged;
                document.NodeRemoved += NodeChanged;
                document.NodeChanged += NodeChanged;
            }
            _current = _anchor = 0;
            Stale();
            _scroll.Value = 0;
        }

        private void NodeChanged(object sender, XmlNodeChangedEventArgs e)
        {
            if (_stale)
                return;
            XmlNode parent = e.NewParent ?? e.OldParent ?? e.Node.ParentNode;
            if (parent == _map.GetRoot() || Names(e.Node) || Names(parent))
                Stale();
        }

        // Whether a node holds what a shape is called.
        private static bool Names(XmlNode node) => node is XmlElement && (node.Name == "Keys" || node.Name == "Value");

        private void Stale()
        {
            _stale = true;
            Invalidate();
        }

        // Makes the rows again when they are no longer those of the map.
        private void Refill()
        {
            if (!_stale)
                return;
            _stale = false;
            Builds++;

            _rows.Clear();
            _numbers.Clear();
            var shapes = _groups.ToDictionary(g => g.Element, _ => new List<XmlNode>());
            XmlNode root = _map.GetRoot();
            if (root != null)
            {
                foreach (XmlNode node in root.ChildNodes)
                {
                    if (node is XmlElement && shapes.TryGetValue(node.Name, out List<XmlNode> kind))
                    {
                        kind.Add(node);
                        _numbers[node] = kind.Count;
                    }
                }
            }
            foreach (Group group in _groups)
            {
                group.Count = shapes[group.Element].Count;
                _rows.Add(new Row(group));
                if (group.Open)
                    _rows.AddRange(shapes[group.Element].Select((shape, i) => new Row(group, shape, i + 1)));
            }
            _current = Math.Clamp(_current, 0, _rows.Count - 1);
            _anchor = Math.Clamp(_anchor, 0, _rows.Count - 1);
            Arrange();
        }

        /// <summary>How many shapes of a kind ("Polygon", "Text" or "Lines") the map has.</summary>
        internal int CountOf(string element)
        {
            Refill();
            return _groups.First(g => g.Element == element).Count;
        }

        /// <summary>A shape's place among those of its kind, from 1; 0 for one that is not in the map.</summary>
        internal int NumberOf(XmlNode shape)
        {
            Refill();
            return shape != null && _numbers.TryGetValue(shape, out int number) ? number : 0;
        }

        /// <summary>The names of the shapes whose rows show, in their order.</summary>
        internal IEnumerable<string> Names()
        {
            Refill();
            return _rows.Where(r => r.Shape != null).Select(r => ShapeNames.Of(_map, r.Shape, r.Number).Name);
        }

        /// <summary>The names of the selected shapes whose rows show.</summary>
        internal IEnumerable<string> SelectedNames()
        {
            Refill();
            return _rows.Where(r => r.Shape != null && _selected.Contains(r.Shape)).Select(r => ShapeNames.Of(_map, r.Shape, r.Number).Name);
        }

        /// <summary>Where the row of a shape, or of a kind's caption, is now; empty when its group is closed.</summary>
        internal Rectangle BoundsOf(XmlNode shape)
        {
            Refill();
            int row = _rows.FindIndex(r => r.Shape == shape);
            return row < 0 ? Rectangle.Empty : RowBounds(row);
        }

        /// <summary>As <see cref="BoundsOf"/>, of the caption of a kind of shape.</summary>
        internal Rectangle CaptionBounds(string element)
        {
            Refill();
            return RowBounds(_rows.FindIndex(r => r.Shape == null && r.Group.Element == element));
        }

        // ── The selection, both ways ─────────────────────────────────────────────

        // The canvas selected something else.
        private void ShowSelection()
        {
            _selected = new HashSet<XmlNode>(_map.SelectedList);
            if (!_choosing && _map.SelectedItem is XmlNode first && Lists(first))
            {
                Group group = _groups.First(g => g.Element == first.Name);
                if (!group.Open)
                {
                    group.Open = true;
                    Stale();
                    Refill();
                }
                int row = _rows.FindIndex(r => r.Shape == first);
                _current = _anchor = row;
                BringIntoView(row);
            }
            Invalidate();
        }

        private bool Lists(XmlNode shape)
        {
            Refill();
            return _numbers.ContainsKey(shape);
        }

        // Selects shapes on the canvas, and shows the one that was chosen there.
        private void Choose(IEnumerable<XmlNode> shapes, XmlNode shown)
        {
            _choosing = true;
            try
            {
                _map.Select(shapes);
            }
            finally
            {
                _choosing = false;
            }
            if (shown != null)
                _map.Reveal(shown);
        }

        // A row was clicked, or the keys came to it: alone, added to what is selected, or up to it.
        private void ChooseRow(int row, bool toggle, bool range)
        {
            _current = row;
            BringIntoView(row);
            XmlNode shape = _rows[row].Shape;
            if (range)
            {
                int from = Math.Min(_anchor, row), to = Math.Max(_anchor, row);
                Choose(_rows.GetRange(from, to - from + 1).Where(r => r.Shape != null).Select(r => r.Shape), shape);
            }
            else
            {
                _anchor = row;
                if (shape == null)
                    Invalidate();       // a caption has nothing to select
                else if (!toggle)
                    Choose(new[] { shape }, shape);
                else if (_selected.Contains(shape))
                    Choose(_map.SelectedList.Where(s => s != shape), null);
                else
                    Choose(_map.SelectedList.Append(shape), shape);
            }
        }

        private void Open(int row, bool open)
        {
            Group group = _rows[row].Group;
            if (group.Open == open)
                return;
            group.Open = open;
            _current = _anchor = _rows.FindIndex(r => r.Shape == null && r.Group == group);
            Stale();
            Refill();
            BringIntoView(_current);
        }

        // ── Pointer and keys ─────────────────────────────────────────────────────

        private int RowAt(int y)
        {
            Refill();
            int row = (y - Inset + _scroll.Value) / RowHeight;
            return y < 0 || y - Inset + _scroll.Value < 0 || row >= _rows.Count ? -1 : row;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int row = RowAt(e.Y);
            if (e.Button != MouseButtons.Left || row < 0)
                return;
            if (_rows[row].Shape == null)
                Open(row, !_rows[row].Group.Open);
            else
                ChooseRow(row, (ModifierKeys & Keys.Control) != 0, (ModifierKeys & Keys.Shift) != 0);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hover(RowAt(e.Y));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Hover(-1);
        }

        private void Hover(int row)
        {
            if (_hover == row)
                return;
            _hover = row;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(_scroll.Value - Math.Sign(e.Delta) * 3 * RowHeight);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Left:
                case Keys.Right:
                case Keys.Home:
                case Keys.End:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Space:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Refill();
            int page = Math.Max((Height - Inset) / RowHeight - 1, 1), to;
            switch (e.KeyCode)
            {
                case Keys.Up: to = _current - 1; break;
                case Keys.Down: to = _current + 1; break;
                case Keys.PageUp: to = _current - page; break;
                case Keys.PageDown: to = _current + page; break;
                case Keys.Home: to = 0; break;
                case Keys.End: to = _rows.Count - 1; break;
                case Keys.Left:
                    Open(_current, false);
                    e.Handled = true;
                    return;
                case Keys.Right:
                    Open(_current, true);
                    e.Handled = true;
                    return;
                case Keys.Space:
                case Keys.Enter:
                    if (_rows[_current].Shape == null)
                        Open(_current, !_rows[_current].Group.Open);
                    else
                        ChooseRow(_current, e.Control, false);
                    e.Handled = true;
                    return;
                case Keys.Delete:
                    DeleteRequested?.Invoke(this, EventArgs.Empty);
                    e.Handled = true;
                    return;
                default:
                    return;
            }
            ChooseRow(Math.Clamp(to, 0, _rows.Count - 1), false, e.Shift);
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        // ── Scrolling ────────────────────────────────────────────────────────────

        private int ContentHeight => _rows.Count * RowHeight + 2 * Inset;

        private void Arrange()
        {
            bool needed = Height > 0 && ContentHeight > Height;
            _scroll.Visible = needed;
            if (!needed)
            {
                _scroll.Value = 0;
                return;
            }
            _scroll.SetBounds(Width - _scroll.Width, 0, _scroll.Width, Height);
            // the last place it can be scrolled to is Maximum - LargeChange + 1
            _scroll.Maximum = ContentHeight - 1;
            _scroll.LargeChange = Height;
            ScrollTo(_scroll.Value);
        }

        private void ScrollTo(int value)
        {
            if (_scroll.Visible)
                _scroll.Value = Math.Clamp(value, 0, Math.Max(ContentHeight - Height, 0));
        }

        private void BringIntoView(int row)
        {
            int top = Inset + row * RowHeight;
            if (top - Inset < _scroll.Value)
                ScrollTo(top - Inset);
            else if (top + RowHeight + Inset > _scroll.Value + Height)
                ScrollTo(top + RowHeight + Inset - Height);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (!_stale)
                Arrange();
            Invalidate();
        }

        private Rectangle RowBounds(int row) =>
            new Rectangle(Inset, Inset + row * RowHeight - _scroll.Value, Width - 2 * Inset - (_scroll.Visible ? _scroll.Width : 0), RowHeight);

        // ── Drawing ──────────────────────────────────────────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var ground = new Majorsilence.Forms.Drawing.SolidBrush(ChromePalette.Field);
            e.Graphics.FillRectangle(ground, 0, 0, Width, Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Refill();
            OnPaintBackground(e);
            Graphics g = e.Graphics;
            using Font font = ChromePalette.FontOf(this, FontPixels), caption = ChromePalette.FontOf(this, DetailPixels, FontStyle.Bold),
                detail = ChromePalette.MonospaceFont(DetailPixels);
            Color text = ChromePalette.Text, quiet = ChromePalette.SecondaryText;

            int first = Math.Max((_scroll.Value - Inset) / RowHeight, 0);
            for (int i = first; i < _rows.Count; i++)
            {
                Rectangle bounds = RowBounds(i);
                if (bounds.Top >= Height)
                    break;
                DrawRow(g, i, bounds, font, caption, detail, text, quiet);
            }
            base.OnPaint(e);
        }

        private void DrawRow(Graphics g, int index, Rectangle bounds, Font font, Font caption, Font detail, Color text, Color quiet)
        {
            Row row = _rows[index];
            bool selected = row.Shape != null && _selected.Contains(row.Shape);
            var fill = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height - 1);
            if (selected)
                ChromeDrawing.Pill(g, fill, ChromePalette.Selected);
            else if (index == _hover)
                ChromeDrawing.Pill(g, fill, ChromePalette.Hover);
            if (Focused && index == _current)
                ChromeDrawing.FocusRing(g, fill);

            if (row.Shape == null)
            {
                ChromeDrawing.Chevron(g, new Rectangle(bounds.X + 4, bounds.Y, 14, bounds.Height), row.Group.Open, quiet);
                ChromeDrawing.Text(g, MapStrings.Get(row.Group.Title), caption, quiet, new Rectangle(bounds.X + 22, bounds.Y, bounds.Width - 72, bounds.Height));
                ChromeDrawing.Text(g, row.Group.Count.ToString(), caption, quiet, new Rectangle(bounds.Right - 54, bounds.Y, 46, bounds.Height), StringAlignment.Far);
                return;
            }

            (string name, string beside) = ShapeNames.Of(_map, row.Shape, row.Number);
            ChromeDrawing.Icon(g, MapIcons.Render(this, MapIcons.OfShape(row.Shape.Name), 16, text), new Rectangle(bounds.X + 22, bounds.Y, 16, bounds.Height));
            int left = bounds.X + 45, room = bounds.Right - 8 - left;
            int side = beside.Length == 0 ? 0 : Math.Min(TextRenderer.MeasureText(beside, detail).Width + 4, room / 2);
            ChromeDrawing.Text(g, name, font, text, new Rectangle(left, bounds.Y, room - side, bounds.Height));
            // on the fill of a selected row the quiet colour would be too close to it
            ChromeDrawing.Text(g, beside, detail, selected ? text : quiet, new Rectangle(bounds.Right - 8 - side, bounds.Y, side, bounds.Height), StringAlignment.Far);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Follow(null);
            base.Dispose(disposing);
        }
    }
}
