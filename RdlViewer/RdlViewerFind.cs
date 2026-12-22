
using System;
using System.Collections;
using System.Collections.Specialized;
using System.Collections.Generic;
using System.IO;
using Majorsilence.Forms;
using Majorsilence.Forms.Printing;
using System.Text;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;
using Majorsilence.Reporting.Rdl;
using System.ComponentModel;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.RdlViewer
{
	/// <summary>
	/// RdlViewerFind finds text inside of the RdlViewer control
	/// </summary>
	public class RdlViewerFind : Majorsilence.Forms.UserControl
    {
        private const int BarHeight = 40;
        private ChromeButton bClose;
        private ChromeButton bFindNext;
        private ChromeButton bFindPrevious;
        private ChromeButton ckHighlightAll;
        private ChromeButton ckMatchCase;
        private Label lStatus;
        private TextBox tbFind;
        private PageItem position = null;

        private RdlViewer _Viewer;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public RdlViewer Viewer
        {
            get { return _Viewer; }
            set { _Viewer = value; }
        }

        public RdlViewerFind()
        {
            InitializeComponent();
            ApplyThemeColors();
        }

        private void InitializeComponent()
        {
            var text = new Majorsilence.Forms.ComponentResourceManager(typeof(RdlViewerFind));
            string Text(string key) => text.GetString(key, System.Globalization.CultureInfo.CurrentUICulture) ?? "";

            this.DoubleBuffered = true;
            this.SuspendLayout();
            this.Name = "RdlViewerFind";
            this.Height = BarHeight;

            tbFind = new TextBox { Name = "tbFind", AccessibleName = Strings.Viewer_Find };
            tbFind.TextChanged += tbFind_TextChanged;
            tbFind.KeyDown += tbFind_KeyDown;
            lStatus = new Label { Name = "lStatus", AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };

            var tips = new ToolTip();
            Disposed += (sender, e) => tips.Dispose();
            bFindPrevious = new ChromeButton { Name = "bFindPrevious", IconKey = ViewerIcons.FindPrevious, AccessibleName = Text("bFindPrevious.Text") };
            bFindPrevious.Click += bFindPrevious_Click;
            tips.SetToolTip(bFindPrevious, Text("bFindPrevious.Text") + " (Shift+Enter)");
            bFindNext = new ChromeButton { Name = "bFindNext", IconKey = ViewerIcons.FindNext, AccessibleName = Text("bFindNext.Text") };
            bFindNext.Click += bFindNext_Click;
            tips.SetToolTip(bFindNext, Text("bFindNext.Text") + " (Enter)");

            ckMatchCase = new ChromeButton { Name = "ckMatchCase", Text = Text("ckMatchCase.Text") };
            ckMatchCase.Click += ckMatchCase_Click;
            ckHighlightAll = new ChromeButton { Name = "ckHighlightAll", Text = Text("ckHighlightAll.Text") };
            ckHighlightAll.Click += ckHighlightAll_Click;

            bClose = new ChromeButton { Name = "bClose", IconKey = ViewerIcons.Close, AccessibleName = Strings.Viewer_Find_Close };
            bClose.Click += bClose_Click;
            tips.SetToolTip(bClose, Strings.Viewer_Find_Close + " (Esc)");

            ckHighlightAll.Enabled = bFindNext.Enabled = bFindPrevious.Enabled = false;     // nothing typed yet
            foreach (Control control in new Control[] { tbFind, lStatus, bFindPrevious, bFindNext, ckMatchCase, ckHighlightAll, bClose })
                this.Controls.Add(control);
            this.VisibleChanged += RdlViewerFind_VisibleChanged;
            this.ResumeLayout(false);
            Arrange();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            Arrange();
            base.OnSizeChanged(e);
        }

        // Left to right: the box, which match it is at, the arrows, the options; the close button at the end.
        private void Arrange()
        {
            if (bClose == null)
                return;
            int top = (Height - ChromeButton.ButtonHeight) / 2;
            ckMatchCase.FitWidth();
            ckHighlightAll.FitWidth();

            int close = Width - ChromeButton.ButtonHeight - 8;
            int options = 2 * (ChromeButton.ButtonHeight + 2) + 8 + ckMatchCase.Width + 4 + ckHighlightAll.Width;
            int x = 36;                                     // after the magnifying glass
            int box = Math.Clamp(close - x - options - 100, 60, 220);
            tbFind.SetBounds(x, top + 1, box, ChromeButton.ButtonHeight - 2);
            x += box + 8;
            int status = Math.Clamp(close - x - options - 8, 0, 90);
            if (lStatus.Text.Length > 0)
                status = Math.Clamp(TextRenderer.MeasureText(lStatus.Text, lStatus.Font).Width + 8, status, Math.Max(close - x - options - 8, status));
            lStatus.SetBounds(x, top, status, ChromeButton.ButtonHeight);
            x += status + 4;
            foreach (ChromeButton button in new[] { bFindPrevious, bFindNext })
            {
                button.SetBounds(x, top, ChromeButton.ButtonHeight, ChromeButton.ButtonHeight);
                x += button.Width + 2;
            }
            x += 8;
            ckMatchCase.Location = new System.Drawing.Point(x, top);
            ckHighlightAll.Location = new System.Drawing.Point(x + ckMatchCase.Width + 4, top);
            bClose.SetBounds(close, top, ChromeButton.ButtonHeight, ChromeButton.ButtonHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var line = new Majorsilence.Forms.Drawing.Pen(ChromePalette.Border);
            e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
            ChromeDrawing.Icon(e.Graphics, ViewerIcons.Render(ViewerIcons.Find, 16, ChromePalette.Scale(this), ChromePalette.SecondaryText),
                new System.Drawing.Rectangle(10, 0, 20, Height));
        }

        // The colours the controls take when they are given them.
        private void ApplyThemeColors()
        {
            using (ChromePalette.Enter(this))
            {
                BackColor = ChromePalette.Surface;
                lStatus.BackColor = ChromePalette.Surface;
                lStatus.ForeColor = _notFound ? ChromeColors.FindStatusText : ChromePalette.SecondaryText;
                RdlViewer.ApplyFieldColors(tbFind);
            }
            Invalidate(true);
        }

        private bool _notFound;

        private void ShowStatus(string text, bool notFound = false)
        {
            _notFound = notFound;
            lStatus.Text = text;
            ApplyThemeColors();
            Arrange();
        }

        // Which match this is, and how many there are.
        private void ShowPlace()
        {
            var (index, count) = _Viewer.CountMatches(tbFind.Text, position, ckMatchCase.Checked);
            ShowStatus(index == 0 ? "" : string.Format(Strings.Viewer_Find_Count, index, count));
        }

        // The viewer finds text in the pages it shows; it is not made to run a report in order to be searched.
        private bool CanFind => _Viewer.State == ViewerState.Report;

        protected override void OnThemeChanged(EventArgs e)
        {
            ApplyThemeColors();
            base.OnThemeChanged(e);
        }

        private void bClose_Click(object sender, EventArgs e)
        {
            CloseBar();
        }

        private void CloseBar()
        {
            if (_Viewer == null)
                this.Visible = false;
            else
            {
                _Viewer.ShowFindPanel = false;
                _Viewer.Focus();
            }
        }

        // Enter finds the next, Shift+Enter the one before, Esc closes the bar.
        private async void tbFind_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                CloseBar();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                if (e.Shift)
                    await FindPrevious();
                else
                    await FindNext();
            }
        }

        private async void bFindNext_Click(object sender, EventArgs e)
        {
            await FindNext();
        }

        public async Task FindNext()
        {
            if (_Viewer == null)
                throw new ApplicationException(Strings.RdlViewerFind_ErrorA_PropertyMustSetPriorFindNext);

            if (tbFind.Text.Length == 0 || !CanFind)    // must have something to find
                return;

            RdlViewerFinds findOptions =
                ckMatchCase.Checked ?
                RdlViewerFinds.MatchCase :
                RdlViewerFinds.None;

            bool begin = position == null;
            position = await _Viewer.Find(tbFind.Text, position, findOptions);
            if (position == null)
            {   
                if (!begin)     // if we didn't start from beginning already; try from beginning
                    position = await _Viewer.Find(tbFind.Text, position, findOptions);

                ShowStatus(position == null ? Strings.RdlViewerFind_FindNext_Phrase_not_found : Strings.RdlViewerFind_FindNext_Reached_end_of_report, position == null);

                _Viewer.HighlightPageItem = position;
                if (position != null)
                    await _Viewer.ScrollToPageItem(position);
            }
            else
            {
                ShowPlace();
                _Viewer.HighlightPageItem = position;
                await _Viewer.ScrollToPageItem(position);
            }
        }

        private async void bFindPrevious_Click(object sender, EventArgs e)
        {
            await FindPrevious();
        }

        public async Task FindPrevious()
        {
            if (_Viewer == null)
                throw new ApplicationException(Strings.RdlViewerFind_ErrorA_PropertyMustSetPriorFindPrevious);

            if (tbFind.Text.Length == 0 || !CanFind)    // must have something to find
                return;

            RdlViewerFinds findOptions = RdlViewerFinds.Backward |
                (ckMatchCase.Checked ? RdlViewerFinds.MatchCase : RdlViewerFinds.None);

            bool begin = position == null;
            position = await _Viewer.Find(tbFind.Text, position, findOptions);
            if (position == null)
            {
                if (!begin)     // if we didn't start from beginning already; try from bottom
                    position = await _Viewer.Find(tbFind.Text, position, findOptions);

                ShowStatus(position == null ? Strings.RdlViewerFind_FindNext_Phrase_not_found : Strings.RdlViewerFind_FindPrevious_Reached_top_of_report, position == null);

                _Viewer.HighlightPageItem = position;
                if (position != null)
                    await _Viewer.ScrollToPageItem(position);
            }
            else
            {
                ShowPlace();
                _Viewer.HighlightPageItem = position;
                await _Viewer.ScrollToPageItem(position);
            }
        }

        private async void RdlViewerFind_VisibleChanged(object sender, EventArgs e)
        {
            if (_Viewer == null || _Viewer.IsDisposed)
                return;
            ShowStatus("");
            if (this.Visible)
            {
                _Viewer.HighlightText = tbFind.Text;
                tbFind.Focus();
                tbFind.SelectAll();
                await FindNext();         // and go find the contents of the textbox
            }
            else
            {   // turn off any highlighting when find control not visible
                _Viewer.HighlightPageItem = position = null;
                _Viewer.HighlightText = null;
                _Viewer.HighlightAll = false;
                ckHighlightAll.Checked = false;
            }
        }

        private async void tbFind_TextChanged(object sender, EventArgs e)
        {
            ShowStatus("");
            position = null;        // reset position when edit changes?? todo not really
            _Viewer.HighlightText = tbFind.Text;
            ckHighlightAll.Enabled = bFindNext.Enabled = bFindPrevious.Enabled =
                    tbFind.Text.Length > 0;
            if (tbFind.Text.Length > 0)
                await FindNext();
            else
                _Viewer.HighlightPageItem = null;
        }

        private void ckHighlightAll_Click(object sender, EventArgs e)
        {
            ckHighlightAll.Checked = !ckHighlightAll.Checked;
            _Viewer.HighlightAll = ckHighlightAll.Checked;
        }

        // Searches again from the top: what matched may not any more.
        private async void ckMatchCase_Click(object sender, EventArgs e)
        {
            ckMatchCase.Checked = !ckMatchCase.Checked;
            _Viewer.HighlightCaseSensitive = ckMatchCase.Checked;
            position = null;
            await FindNext();
        }

        /// <summary>
        /// The pages are other ones: a match found on the old ones is not on them, so the search starts
        /// from the top again when next asked for.
        /// </summary>
        internal void PagesChanged()
        {
            position = null;
            if (this.Visible)
                ShowStatus("");
        }
    }
}
