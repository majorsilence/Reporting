// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Font = Majorsilence.Forms.Drawing.Font;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Pen = Majorsilence.Forms.Drawing.Pen;
using PointF = System.Drawing.PointF;
using Rectangle = System.Drawing.Rectangle;
using SolidBrush = Majorsilence.Forms.Drawing.SolidBrush;
using StringAlignment = Majorsilence.Forms.Drawing.StringAlignment;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// The report's pages as a column of small pictures. Clicking one, or the arrow keys, asks for that
    /// page (<see cref="PageChosen"/>). The pictures are drawn by <see cref="PageDrawing"/>, as the pages
    /// themselves are, one at a time and only for the pages in view: a report of a thousand pages costs
    /// no more to open than one of three.
    /// </summary>
    internal sealed class ThumbnailPanel : Control
    {
        private const int Side = 14;            // beside a page
        private const int Gap = 10;             // above a page
        private const int NumberHeight = 18;    // under a page
        private const int MaxKept = 60;         // pictures kept once out of view

        private readonly VScrollBar _scroll = new VScrollBar { Visible = false, TabStop = false };
        // Its own drawer: a PageDrawing keeps state while it draws, and the viewer's may be drawing too.
        private readonly PageDrawing _drawer = new PageDrawing();
        private readonly Dictionary<int, Bitmap> _pictures = new Dictionary<int, Bitmap>();
        private readonly LinkedList<int> _recent = new LinkedList<int>();   // pages with a picture, most recently seen first
        private Pages _pages;
        private int _current = 1;
        private int _hover = -1;
        private readonly HashSet<int> _undrawable = new HashSet<int>();     // pages that could not be drawn: not tried again
        private bool _drawing;
        private int _version;       // of the pictures wanted: those of an earlier one are thrown away
        private int _pictureWidth;  // in device pixels, of the pictures kept

        internal ThumbnailPanel()
        {
            DoubleBuffered = true;
            TabStop = true;
            _scroll.ValueChanged += (sender, e) => Invalidate();
            Controls.Add(_scroll);
        }

        /// <summary>A page was chosen; its number, counting from 1.</summary>
        internal event Action<int> PageChosen;

        /// <summary>The pages shown; null for none.</summary>
        internal Pages Pages
        {
            get => _pages;
            set
            {
                if (ReferenceEquals(_pages, value))
                    return;
                _pages = value;
                _drawer.Pgs = value;
                _current = 1;
                Forget();
                Arrange();
                _scroll.Value = 0;
                Invalidate();
            }
        }

        /// <summary>How many pages there are to show.</summary>
        internal int Count => _pages?.PageCount ?? 0;

        /// <summary>The page the viewer is at, counting from 1: outlined, and brought into view when it changes.</summary>
        internal int Current
        {
            get => _current;
            set
            {
                if (_current == value)
                    return;
                _current = value;
                BringIntoView(value - 1);
                Invalidate();
            }
        }

        /// <summary>The pages (counting from 0) whose picture has been drawn and is still kept.</summary>
        internal IReadOnlyCollection<int> Drawn => _pictures.Keys;

        /// <summary>The pages (counting from 0) now in view.</summary>
        internal IEnumerable<int> InView()
        {
            int cell = CellHeight();
            if (Count == 0 || cell <= 0 || Height <= 0)
                yield break;
            int first = Math.Max(_scroll.Value / cell, 0);
            for (int page = first; page < Count && page * cell - _scroll.Value < Height; page++)
                yield return page;
        }

        /// <summary>Where a page's picture is in the panel now, the page counting from 0.</summary>
        internal Rectangle PictureBounds(int page) =>
            new Rectangle(Side, page * CellHeight() + Gap - _scroll.Value, PageWidth(), PageHeight());

        private int PageWidth() => Math.Max(Width - (_scroll.Visible ? _scroll.Width : 0) - 2 * Side, 1);

        private int PageHeight() => _pages == null || _pages.PageWidth <= 0 ? 0
            : Math.Max((int)Math.Round(PageWidth() * _pages.PageHeight / _pages.PageWidth), 1);

        private int CellHeight() => Gap + PageHeight() + NumberHeight;

        // Throws the pictures away: they are of other pages, or of another size.
        private void Forget()
        {
            _version++;
            foreach (Bitmap picture in _pictures.Values)
                picture.Dispose();
            _pictures.Clear();
            _recent.Clear();
            _undrawable.Clear();
        }

        private void Arrange()
        {
            // with the bar the pages are narrower and so shorter: decided without it, it cannot flicker
            _scroll.Visible = false;
            bool needed = Count * CellHeight() + Gap > Height && Height > 0;
            _scroll.Visible = needed;
            if (!needed)
            {
                _scroll.Value = 0;
                return;
            }
            _scroll.SetBounds(Width - _scroll.Width, 0, _scroll.Width, Height);
            int total = Count * CellHeight() + Gap;
            _scroll.Minimum = 0;
            _scroll.Maximum = Math.Max(total - 1, 0);
            _scroll.LargeChange = Math.Max(Math.Min(Height, total), 1);
            _scroll.SmallChange = Math.Max(CellHeight() / 3, 1);
            _scroll.Value = Math.Min(_scroll.Value, LastScroll());
        }

        private int LastScroll() => Math.Max(Count * CellHeight() + Gap - Height, 0);

        private void ScrollTo(int value)
        {
            if (_scroll.Visible)
                _scroll.Value = Math.Clamp(value, 0, LastScroll());
        }

        private void BringIntoView(int page)
        {
            int cell = CellHeight(), top = page * cell;
            if (top < _scroll.Value)
                ScrollTo(top);
            else if (top + cell > _scroll.Value + Height)
                ScrollTo(top + cell - Height);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            Arrange();
            Invalidate();
            base.OnSizeChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var ground = new SolidBrush(ChromePalette.Surface))
                g.FillRectangle(ground, 0, 0, Width, Height);

            int width = LogicalToDeviceUnits(PageWidth());
            if (width != _pictureWidth)
            {
                Forget();       // the panel or the display changed: other sizes are wanted
                _pictureWidth = width;
            }

            using Font font = ChromePalette.FontOf(this, 11);
            bool missing = false;
            foreach (int page in InView())
            {
                Rectangle bounds = PictureBounds(page);
                bool current = page == _current - 1;
                using (var paper = new SolidBrush(System.Drawing.Color.White))      // the page is white in every theme
                    g.FillRectangle(paper, bounds);
                if (_pictures.TryGetValue(page, out Bitmap picture))
                    g.DrawImage(picture, bounds);
                else
                    missing |= !_undrawable.Contains(page);

                var frame = new Rectangle(bounds.X - 1, bounds.Y - 1, bounds.Width + 1, bounds.Height + 1);
                if (current)
                {
                    using var line = new Pen(ChromePalette.Accent, 2);
                    g.DrawRectangle(line, new Rectangle(frame.X - 1, frame.Y - 1, frame.Width + 2, frame.Height + 2));
                }
                else
                {
                    using var line = new Pen(page == _hover ? ChromePalette.SecondaryText : ChromePalette.Border, 1);
                    g.DrawRectangle(line, frame);
                }

                ChromeDrawing.Text(g, (page + 1).ToString(), font, current ? ChromePalette.AccentText : ChromePalette.SecondaryText,
                    new Rectangle(bounds.X, bounds.Bottom + 1, bounds.Width, NumberHeight - 1), StringAlignment.Center);
            }

            if (missing)
                DrawMissing();
        }

        // Draws the pictures the pages in view still lack, a page at a time, so that the window stays
        // usable meanwhile and a page scrolled past is not drawn at all.
        private async void DrawMissing()
        {
            if (_drawing)
                return;
            _drawing = true;
            try
            {
                while (!IsDisposed)
                {
                    await Task.Yield();
                    int version = _version, width = _pictureWidth;
                    int page = Visible ? InView().Where(p => !_pictures.ContainsKey(p) && !_undrawable.Contains(p)).DefaultIfEmpty(-1).First() : -1;
                    if (page < 0 || width <= 0)
                        break;

                    Bitmap picture;
                    try
                    {
                        picture = await DrawPicture(page, width);
                    }
                    catch (Exception ex)
                    {
                        // it stays blank here; the viewer shows what is wrong with it
                        System.Diagnostics.Trace.TraceWarning("The thumbnail of page {0} could not be drawn: {1}", page + 1, ex.Message);
                        if (version == _version)
                            _undrawable.Add(page);      // else it was a page of the report shown before
                        continue;
                    }
                    if (version != _version || IsDisposed)
                    {
                        picture.Dispose();
                        continue;
                    }
                    Keep(page, picture);
                    Invalidate();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("The page thumbnails could not be drawn: {0}", ex.Message);
            }
            finally
            {
                _drawing = false;
            }
        }

        private async Task<Bitmap> DrawPicture(int page, int width)
        {
            var picture = new Bitmap(width, Math.Max((int)Math.Round(width * _pages.PageHeight / _pages.PageWidth), 1));
            try
            {
                using Graphics g = Graphics.FromImage(picture);
                float full = _pages.PageWidth * g.DpiX / 72.27f;    // how wide PageDrawing draws the page, in pixels
                float scale = width / full;
                g.ScaleTransform(scale, scale);
                await _drawer.Draw(g, page, new Rectangle(0, 0, int.MaxValue, int.MaxValue), true, PointF.Empty);
                return picture;
            }
            catch
            {
                picture.Dispose();
                throw;
            }
        }

        private void Keep(int page, Bitmap picture)
        {
            _pictures[page] = picture;
            _recent.Remove(page);
            _recent.AddFirst(page);
            var inView = new HashSet<int>(InView());
            for (LinkedListNode<int> oldest = _recent.Last; _pictures.Count > MaxKept && oldest != null;)
            {
                LinkedListNode<int> next = oldest.Previous;
                if (!inView.Contains(oldest.Value))
                {
                    _pictures[oldest.Value].Dispose();
                    _pictures.Remove(oldest.Value);
                    _recent.Remove(oldest);
                }
                oldest = next;
            }
        }

        private int PageAt(int y)
        {
            int cell = CellHeight();
            int page = cell <= 0 ? -1 : (y + _scroll.Value) / cell;
            return page >= 0 && page < Count ? page : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left)
                Choose(PageAt(e.Y) + 1);
        }

        private void Choose(int page)
        {
            if (page >= 1 && page <= Count)
                PageChosen?.Invoke(page);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hover(PageAt(e.Y));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Hover(-1);
        }

        private void Hover(int page)
        {
            if (_hover == page)
                return;
            _hover = page;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(_scroll.Value - Math.Sign(e.Delta) * _scroll.SmallChange);
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int page = e.KeyCode switch
            {
                Keys.Up or Keys.PageUp => _current - 1,
                Keys.Down or Keys.PageDown => _current + 1,
                Keys.Home => 1,
                Keys.End => Count,
                _ => -1,
            };
            if (page < 0)
                return;
            Choose(Math.Clamp(page, 1, Math.Max(Count, 1)));
            e.Handled = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Forget();
                _drawer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
