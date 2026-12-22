// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Pen = Majorsilence.Forms.Drawing.Pen;
using Rectangle = System.Drawing.Rectangle;
using SmoothingMode = Majorsilence.Forms.Drawing.Drawing2D.SmoothingMode;
using SolidBrush = Majorsilence.Forms.Drawing.SolidBrush;
using StringAlignment = Majorsilence.Forms.Drawing.StringAlignment;
using StringFormat = Majorsilence.Forms.Drawing.StringFormat;
using StringTrimming = Majorsilence.Forms.Drawing.StringTrimming;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// What the viewer shows in place of the pages: that no report is open, that one is running (with a
    /// Cancel button), that one failed (with why), or that one was stopped. While parameters are asked
    /// for it is only the ground behind the parameters' card.
    /// </summary>
    internal sealed class ViewerStatePanel : Control
    {
        private const int BadgeSize = 48;
        private const int BarWidth = 240;
        private const int BarHeight = 6;
        private const int MaxMessageHeight = 160;

        private readonly ChromeButton _first = new ChromeButton(ChromeButtonKind.Primary) { Visible = false, Name = "stateFirst" };
        private readonly ChromeButton _second = new ChromeButton(ChromeButtonKind.Secondary) { Visible = false, Name = "stateSecond" };
        private readonly ChromeButton _third = new ChromeButton(ChromeButtonKind.Secondary) { Visible = false, Name = "stateThird" };
        private ViewerState _state = ViewerState.Report;
        private string _message = "";
        private bool _canOpen;
        // Kept apart from the buttons' own Visible, which is false for all of them while the panel is hidden.
        private ChromeButton[] _buttons = Array.Empty<ChromeButton>();
        private float _phase;       // where the running bar's moving part is, 0 to 1
        private Rectangle _badge, _titleBounds, _messageBounds, _bar;

        internal ViewerStatePanel()
        {
            DoubleBuffered = true;
            TabStop = false;
            _first.Click += (sender, e) => Raise(_state == ViewerState.Empty ? OpenClicked : AgainClicked);
            _second.Click += (sender, e) => Raise(_state == ViewerState.Running ? CancelClicked : AgainClicked);
            _third.Click += (sender, e) => Raise(CopyClicked);
            _third.IconKey = ViewerIcons.Copy;
            Controls.Add(_first);
            Controls.Add(_second);
            Controls.Add(_third);
        }

        /// <summary>Open report, in the empty state.</summary>
        internal event EventHandler OpenClicked;

        /// <summary>Cancel, while a report runs.</summary>
        internal event EventHandler CancelClicked;

        /// <summary>Try again after an error, or Run again after Cancel.</summary>
        internal event EventHandler AgainClicked;

        /// <summary>Copy details of an error.</summary>
        internal event EventHandler CopyClicked;

        private void Raise(EventHandler handler) => handler?.Invoke(this, EventArgs.Empty);

        internal ViewerState State => _state;

        /// <summary>The heading of the state.</summary>
        internal string Title { get; private set; } = "";

        /// <summary>The line or lines under the heading.</summary>
        internal string Message => _message;

        /// <summary>The buttons the state offers.</summary>
        internal IReadOnlyList<ChromeButton> Buttons => _buttons;

        /// <summary>Shows a state.</summary>
        /// <param name="state">The state.</param>
        /// <param name="message">Why (an error), or how far (running); null for the state's own text.</param>
        /// <param name="canOpen">Whether something here can open a report: without it, the empty state has no button.</param>
        internal void Show(ViewerState state, string message, bool canOpen)
        {
            bool sameState = _state == state;
            _state = state;
            _canOpen = canOpen;
            switch (state)
            {
                case ViewerState.Empty:
                    Title = Strings.Viewer_Empty_Title;
                    _message = canOpen ? Strings.Viewer_Empty_Message : Strings.Viewer_Empty_NothingToOpen;
                    break;
                case ViewerState.Running:
                    Title = Strings.Viewer_Running_Title;
                    _message = message ?? "";
                    break;
                case ViewerState.Error:
                    Title = Strings.Viewer_Error_Title;
                    _message = message ?? "";
                    break;
                case ViewerState.Stopped:
                    Title = Strings.Viewer_Stopped_Title;
                    _message = Strings.Viewer_Stopped_Message;
                    break;
                default:
                    Title = _message = "";
                    break;
            }

            if (!sameState || state == ViewerState.Empty)
                SetButtons();
            Arrange();
            Invalidate();
        }

        private void SetButtons()
        {
            _phase = 0;
            _buttons = _state switch
            {
                ViewerState.Empty when _canOpen => new[] { _first },
                ViewerState.Stopped => new[] { _first },
                ViewerState.Running => new[] { _second },
                ViewerState.Error => new[] { _second, _third },
                _ => Array.Empty<ChromeButton>(),
            };
            foreach (ChromeButton button in new[] { _first, _second, _third })
                button.Visible = Array.IndexOf(_buttons, button) >= 0;
            _first.IconKey = _state == ViewerState.Empty ? ViewerIcons.Open : ViewerIcons.Run;
            _first.Text = _state == ViewerState.Empty ? Strings.Viewer_OpenReport : Strings.Viewer_RunAgain;
            _second.IconKey = _state == ViewerState.Running ? null : ViewerIcons.TryAgain;
            _second.Text = _state == ViewerState.Running ? Strings.Viewer_Cancel : Strings.Viewer_TryAgain;
            _third.Text = Strings.Viewer_CopyDetails;
        }

        /// <summary>Moves the running bar on, and changes the line under the heading.</summary>
        internal void Advance(string message)
        {
            _message = message ?? "";
            _phase = (_phase + 0.04f) % 1f;
            Invalidate();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            Arrange();
            base.OnSizeChanged(e);
        }

        private Font TitleFont() => ChromePalette.FontOf(this, 15, FontStyle.Bold);

        private Font MessageFont() => _state == ViewerState.Error ? ChromePalette.MonospaceFont(12) : ChromePalette.FontOf(this, 13);

        // Stacks the state's parts in the middle of the control.
        private void Arrange()
        {
            if (_state == ViewerState.Report || _state == ViewerState.ParametersRequired || Width <= 0 || Height <= 0)
                return;

            int textWidth = Math.Max(Math.Min(Width - 32, _state == ViewerState.Error ? 520 : 340), 40);
            bool badge = _state != ViewerState.Running;

            // measured with a picture of nothing: a control that is not on screen has no graphics of its own
            int messageHeight;
            using (var scratch = new Majorsilence.Forms.Drawing.Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(scratch))
            using (Font font = MessageFont())
                messageHeight = _message.Length == 0 ? 0
                    : Math.Min((int)Math.Ceiling(g.MeasureString(_message, font, textWidth).Height) + 2, MaxMessageHeight);

            const int gap = 10, title = 22;
            int height = title + gap + messageHeight + gap + 4 + ChromeButton.ButtonHeight
                + (badge ? BadgeSize + gap : BarHeight + gap);
            int y = Math.Max((Height - height) / 2, 4);
            int left = (Width - textWidth) / 2;

            _badge = _bar = Rectangle.Empty;
            if (badge)
            {
                _badge = new Rectangle((Width - BadgeSize) / 2, y, BadgeSize, BadgeSize);
                y += BadgeSize + gap;
            }
            _titleBounds = new Rectangle(8, y, Width - 16, title);
            y += title + gap;
            if (!badge)
            {
                _bar = new Rectangle((Width - BarWidth) / 2, y, BarWidth, BarHeight);
                y += BarHeight + gap;
            }
            _messageBounds = new Rectangle(left, y, textWidth, messageHeight);
            y += messageHeight + gap + 4;

            ChromeButton[] buttons = _buttons;
            foreach (ChromeButton button in buttons)
                button.FitWidth();
            int x = (Width - buttons.Sum(b => b.Width) - 8 * Math.Max(buttons.Length - 1, 0)) / 2;
            foreach (ChromeButton button in buttons)
            {
                button.SetBounds(x, y, button.Width, ChromeButton.ButtonHeight);
                x += button.Width + 8;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var ground = new SolidBrush(ChromePalette.Ground))
                g.FillRectangle(ground, 0, 0, Width, Height);
            if (_state == ViewerState.Report || _state == ViewerState.ParametersRequired)
                return;

            if (!_badge.IsEmpty)
                PaintBadge(g);

            using (Font font = TitleFont())
                ChromeDrawing.Text(g, Title, font, ChromePalette.Text, _titleBounds, StringAlignment.Center);

            if (!_bar.IsEmpty)
                PaintBar(g);

            if (_message.Length > 0)
            {
                using Font font = MessageFont();
                using var brush = new SolidBrush(ChromePalette.SecondaryText);
                using var format = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
                g.DrawString(_message, font, brush, _messageBounds, format);
            }
        }

        private void PaintBadge(Graphics g)
        {
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(ChromePalette.Surface))
                g.FillEllipse(fill, _badge);
            using (var line = new Pen(ChromePalette.Border))
                g.DrawEllipse(line, _badge);
            g.SmoothingMode = mode;

            bool error = _state == ViewerState.Error;
            Color ink = error ? ChromeColors.Error : ChromePalette.SecondaryText;
            ChromeDrawing.Icon(g, ViewerIcons.Render(error ? ViewerIcons.Warnings : ViewerIcons.NoReport, 22, ChromePalette.Scale(this), ink), _badge, 22);
        }

        // How much is left is not known, so the bar only says that work goes on.
        private void PaintBar(Graphics g)
        {
            ChromeDrawing.Pill(g, _bar, ChromePalette.Border, BarHeight / 2f);
            int part = _bar.Width / 3;
            int x = _bar.Left - part + (int)((_bar.Width + part) * _phase);
            int left = Math.Max(x, _bar.Left), right = Math.Min(x + part, _bar.Right);
            if (right - left > 2)
                ChromeDrawing.Pill(g, new Rectangle(left, _bar.Top, right - left, _bar.Height), ChromePalette.Accent, BarHeight / 2f);
        }
    }
}
