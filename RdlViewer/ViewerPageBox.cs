// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Globalization;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Resources;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// Has a text box show the page a viewer is at, and go to the page typed into it: on Enter, or as
    /// the box is left. Shared by the viewer's toolbar and the report reader's ribbon.
    /// </summary>
    internal sealed class ViewerPageBox
    {
        private readonly TextBox _box;
        private readonly Func<RdlViewer> _viewer;

        internal ViewerPageBox(TextBox box, Func<RdlViewer> viewer)
        {
            _box = box;
            _viewer = viewer;
            box.TextAlign = HorizontalAlignment.Center;
            box.AccessibleName = Strings.Viewer_Page;
            box.KeyDown += KeyDown;
            box.LostFocus += (sender, e) => GoToTypedPage();
        }

        // The viewer, when it shows pages to go to.
        private RdlViewer Pages => _viewer() is { State: ViewerState.Report, PageCount: > 0 } viewer ? viewer : null;

        /// <summary>"of 12"; empty when no pages are shown.</summary>
        internal string OfPages => Pages is { } viewer ? string.Format(Strings.Viewer_OfPages, viewer.PageCount) : "";

        /// <summary>Shows the current page; nothing when there are none.</summary>
        internal void ShowPage()
        {
            string page = Pages?.PageCurrent.ToString(CultureInfo.CurrentCulture) ?? "";
            if (_box.Text != page)
                _box.Text = page;
        }

        private void KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                GoToTypedPage();
                _box.SelectAll();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                ShowPage();
            }
        }

        // A number past either end goes to that end; what is not a number is put back.
        private void GoToTypedPage()
        {
            if (Pages is not { } viewer)
                return;
            if (int.TryParse(_box.Text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out int page))
            {
                page = Math.Clamp(page, 1, viewer.PageCount);
                if (page != viewer.PageCurrent)
                    viewer.PageCurrent = page;
            }
            ShowPage();
        }
    }
}
