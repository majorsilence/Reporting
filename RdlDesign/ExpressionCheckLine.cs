// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
using Rectangle = System.Drawing.Rectangle;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>The line under the expression editor that says whether the engine can read the expression.</summary>
    internal sealed class ExpressionCheckLine : Control
    {
        private ExpressionCheck.Result _result;

        internal ExpressionCheckLine()
        {
            TabStop = false;
            DoubleBuffered = true;
        }

        /// <summary>The last answer; its line is empty when there is none.</summary>
        internal ExpressionCheck.Result Result => _result;

        /// <summary>Shows an answer, with the engine's words for what is wrong.</summary>
        internal void Show(ExpressionCheck.Result result, string message)
        {
            _result = result;
            Text = result switch
            {
                ExpressionCheck.Result.Valid => PanelStrings.Get("Dialog.Expression.Valid"),
                ExpressionCheck.Result.Invalid => (message ?? PanelStrings.Get("Dialog.Expression.Invalid")).ReplaceLineEndings(" "),
                _ => "",
            };
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_result == ExpressionCheck.Result.Unknown)
                return;
            bool valid = _result == ExpressionCheck.Result.Valid;
            Color ink = valid ? ChromePalette.AccentText : ChromeColors.Error;
            ChromeDrawing.Icon(e.Graphics, PanelPalette.Icon(this, valid ? DesignerIcons.DialogValid : DesignerIcons.DialogInvalid, ink),
                new Rectangle(0, 0, PanelPalette.IconSize, Height));
            using Font font = ChromePalette.FontOf(this, 12);
            ChromeDrawing.Text(e.Graphics, Text, font, valid ? ChromePalette.SecondaryText : ink,
                new Rectangle(PanelPalette.IconSize + 6, 0, Width - PanelPalette.IconSize - 6, Height));
        }
    }
}
