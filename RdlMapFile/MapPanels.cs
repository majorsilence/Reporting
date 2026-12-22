// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Rectangle = System.Drawing.Rectangle;
using SolidBrush = Majorsilence.Forms.Drawing.SolidBrush;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>The top of a panel beside the canvas: a picture, what the panel shows, and its name.</summary>
    internal sealed class PanelHeader : Control
    {
        internal const int HeaderHeight = 40;
        private const int Inset = 12;
        private string _iconKey;
        private string _detail = "";

        internal PanelHeader(string title)
        {
            Dock = DockStyle.Top;
            Height = HeaderHeight;
            TabStop = false;
            DoubleBuffered = true;
            Text = title;
        }

        /// <summary>The name of what the panel shows.</summary>
        internal string Detail => _detail;

        /// <summary>Changes what it says.</summary>
        internal void Set(string iconKey, string title, string detail)
        {
            if (_iconKey == iconKey && Text == title && _detail == detail)
                return;
            _iconKey = iconKey;
            _detail = detail;
            Text = title;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var ground = new SolidBrush(ChromePalette.Field))
                g.FillRectangle(ground, 0, 0, Width, Height);
            using (var line = new SolidBrush(ChromePalette.Border))
                g.FillRectangle(line, 0, Height - 1, Width, 1);

            int left = Inset;
            if (_iconKey != null)
            {
                ChromeDrawing.Icon(g, MapIcons.Render(this, _iconKey, 16, ChromePalette.Text), new Rectangle(left, 0, 16, Height));
                left += 24;
            }
            using Font bold = ChromePalette.FontOf(this, 13, FontStyle.Bold), plain = ChromePalette.FontOf(this, 12);
            int title = Math.Min(TextRenderer.MeasureText(Text, bold).Width + 6, Width - left - Inset);
            ChromeDrawing.Text(g, Text, bold, ChromePalette.Text, new Rectangle(left, 0, title, Height));
            ChromeDrawing.Text(g, _detail, plain, ChromePalette.SecondaryText, new Rectangle(left + title + 2, 0, Width - left - title - 2 - Inset, Height));
        }
    }

    /// <summary>A panel beside the canvas: a header over its content.</summary>
    internal sealed class SidePanel : Panel
    {
        internal SidePanel(string name, string title, Control content, DockStyle side, int width)
        {
            Name = name;
            Dock = side;
            Width = width;
            Header = new PanelHeader(title);
            content.Dock = DockStyle.Fill;
            // docked from the last added: the content fills what the header leaves
            Controls.Add(content);
            Controls.Add(Header);
        }

        internal PanelHeader Header { get; }
    }

    /// <summary>The ground around the paper the map is drawn on.</summary>
    internal sealed class CanvasHost : Panel
    {
        private const int Around = 12;

        internal CanvasHost(Control canvas)
        {
            Dock = DockStyle.Fill;
            Name = "canvasHost";
            Padding = new Padding(Around);
            canvas.Dock = DockStyle.Fill;
            Controls.Add(canvas);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var ground = new SolidBrush(MapColors.Ground))
                e.Graphics.FillRectangle(ground, 0, 0, Width, Height);
            using (var edge = new SolidBrush(MapColors.PaperEdge))
                e.Graphics.FillRectangle(edge, Around - 1, Around - 1, Width - 2 * Around + 2, Height - 2 * Around + 2);
        }
    }
}
