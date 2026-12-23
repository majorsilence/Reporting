// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using SolidBrush = Majorsilence.Forms.Drawing.SolidBrush;

namespace Majorsilence.Reporting.RdlViewer
{
    // What is around the pages, top to bottom: the parameters, the find bar, then the document map and
    // the page thumbnails beside the pages themselves. And what takes the pages' place when there are
    // none (ViewerStatePanel).
    public partial class RdlViewer
    {
        private const int FieldHeight = 24;
        private const int FieldGap = 12;
        private const int CaptionHeight = 16;
        private const int CardWidth = 320;
        private const int CardPadding = 16;
        private const int SideHeaderHeight = 28;
        private const int FindBarHeight = 40;
        private const int CollapsedBarHeight = 28;

        // One parameter the user can give a value: its prompt, the box, and what is wrong with the value.
        private sealed class ParameterField
        {
            public UserReportParameter Parameter;
            public Label Caption;
            public Control Editor;
            public Label Error;
            public int Width;       // in the bar; the card gives every field its whole width
            public string Prompt => string.IsNullOrEmpty(Parameter.Prompt) ? Parameter.Name : Parameter.Prompt;
        }

        private readonly List<ParameterField> _parameterFields = new List<ParameterField>();
        private ChromeButton _RunButton;            // Run Report, after the parameters
        private ChromeButton _WarningButton;        // the report's warnings, at the end of the bar
        private ChromeButton _ParametersToggle;     // hides the parameters, and brings them back
        private Label _CardTitle;                   // over the parameters when the report waits for them
        private Panel _BarGround;                   // the bar's own ground, right of a parameter panel that scrolls
        private ViewerStatePanel _StatePanel;
        private ThumbnailPanel _Thumbnails;
        private Label _MapHeader;
        private Label _ThumbnailsHeader;
        private ToolTip _toolTip;
        private bool _parametersCollapsed;
        private bool _ShowThumbnails;
        private int _ThumbnailsWidth = 160;
        private bool _arranging;
        private Func<Task> _openReport;
        private bool _warningsShownElsewhere;
        private static readonly Majorsilence.Forms.ComponentResourceManager s_text = new Majorsilence.Forms.ComponentResourceManager(typeof(RdlViewer));

        private void BuildChrome()
        {
            _toolTip = new ToolTip();

            _RunButton = new ChromeButton(ChromeButtonKind.Primary)
            {
                Name = "_RunButton",
                IconKey = ViewerIcons.Run,
                Text = s_text.GetString("_RunButton.Text", CultureInfo.CurrentUICulture) ?? "Run Report",
            };
            _RunButton.Click += ParametersViewClick;

            _WarningButton = new ChromeButton { Name = "_WarningButton", IconKey = ViewerIcons.Warnings, Ink = () => ChromeColors.Warning, Visible = false };
            _WarningButton.Click += WarningClick;

            _ParametersToggle = new ChromeButton { Name = "_ParametersToggle" };
            _ParametersToggle.Click += (sender, e) =>
            {
                _parametersCollapsed = !_parametersCollapsed;
                RdlViewer_Layout(this, null);
            };

            _BarGround = new Panel { Name = "_BarGround", Visible = false };
            _BarGround.Paint += PaintBarGround;
            _ParameterPanel.Paint += PaintBarGround;
            _CardTitle = new Label { Name = "_CardTitle", AutoSize = false, Visible = false, Text = Strings.Viewer_Parameters_Title };

            _StatePanel = new ViewerStatePanel { Name = "_StatePanel", Visible = false };
            _StatePanel.OpenClicked += async (sender, e) =>
            {
                if (_openReport != null)
                    await _openReport();
            };
            _StatePanel.CancelClicked += (sender, e) => CancelRun();
            _StatePanel.AgainClicked += async (sender, e) => await TryAgain();
            _StatePanel.CopyClicked += (sender, e) => Clipboard.SetText(string.Join(Environment.NewLine, Messages));

            _MapHeader = new Label { Name = "_MapHeader", AutoSize = false, Visible = false, Text = Strings.Viewer_DocumentMap, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
            _ThumbnailsHeader = new Label { Name = "_ThumbnailsHeader", AutoSize = false, Visible = false, Text = Strings.Viewer_Pages, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0) };
            _Thumbnails = new ThumbnailPanel { Name = "_Thumbnails", Visible = false };
            _Thumbnails.PageChosen += page =>
            {
                if (_pgs != null && page <= _pgs.PageCount)
                    PageCurrent = page;
            };

            foreach (Control control in new Control[] { _BarGround, _MapHeader, _ThumbnailsHeader, _Thumbnails, _RunButton, _WarningButton, _ParametersToggle, _StatePanel })
                Controls.Add(control);
        }

        // ── What a toolbar or window around the viewer sets ──────────────────────

        /// <summary>
        /// Opens a report into this viewer, asking the user which; set by what has an Open command (the
        /// toolbar, the reader). With none the viewer does not offer to.
        /// </summary>
        internal Func<Task> OpenReport
        {
            get => _openReport;
            set
            {
                _openReport = value;
                ShowState();
            }
        }

        /// <summary>True when the warnings are shown by what is around the viewer, so that it need not itself.</summary>
        internal bool WarningsShownElsewhere
        {
            get => _warningsShownElsewhere;
            set
            {
                _warningsShownElsewhere = value;
                RdlViewer_Layout(this, null);
            }
        }

        // ── Panels ───────────────────────────────────────────────────────────────

        /// <summary>
        /// True to show small pictures of the pages beside them; clicking one goes to that page. They are
        /// shown only while there are pages. Default false.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowThumbnails
        {
            get { return _ShowThumbnails; }
            set
            {
                if (_ShowThumbnails == value)
                    return;
                _ShowThumbnails = value;
                _Thumbnails.Pages = value ? _pgs : null;
                RdlViewer_Layout(this, null);
                _Thumbnails.Current = PageCurrent;
                OnViewStateChanged();
            }
        }

        /// <summary>The width, in pixels, of the page thumbnails' panel. Default 160.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int ThumbnailsWidth
        {
            get { return _ThumbnailsWidth; }
            set
            {
                _ThumbnailsWidth = Math.Max(0, value);
                RdlViewer_Layout(this, null);
            }
        }

        /// <summary>The page thumbnails.</summary>
        internal ThumbnailPanel Thumbnails => _Thumbnails;

        /// <summary>What is shown in place of the pages.</summary>
        internal ViewerStatePanel StatePanel => _StatePanel;

        // ── Theme ────────────────────────────────────────────────────────────────

        /// <summary>
        /// Gives this viewer a theme of its own, whatever the application's is: "Modern Light" or "Modern
        /// Dark", which come with the viewer; one of Majorsilence.Forms' built-in themes ("Default",
        /// "Light", "Dark", "Classic", "Aero"); or "Custom" with the path of a CSS theme file.
        /// The report's pages are not themed. Never throws for a bad theme: it falls back to Default and
        /// says why in the result.
        /// </summary>
        /// <param name="theme">The theme's name.</param>
        /// <param name="cssPath">The CSS file, for "Custom".</param>
        /// <remarks>A toolbar beside the viewer has a scope of its own: <c>toolbar.ThemeScope = viewer.ThemeScope</c> has it follow.</remarks>
        public ViewerThemeResult UseTheme(string theme, string cssPath = null)
        {
            ThemeScope ??= new ThemeScope();
            var (messages, fellBack) = ThemeApplier.Apply(ThemeScope, theme, cssPath);
            ThemeApplied();
            return new ViewerThemeResult(messages, fellBack);
        }

        /// <summary>As <see cref="UseTheme"/>, with the text of a CSS theme.</summary>
        public ViewerThemeResult UseThemeCss(string css)
        {
            ThemeScope ??= new ThemeScope();
            var (messages, fellBack) = ThemeApplier.ApplyCss(ThemeScope, css);
            ThemeApplied();
            return new ViewerThemeResult(messages, fellBack);
        }

        protected override void OnThemeChanged(EventArgs e)
        {
            base.OnThemeChanged(e);
            ThemeApplied();
        }

        private void ThemeApplied()
        {
            _bufferKey = null;                  // the cached frame was painted with the old theme's chrome
            ApplyThemeColors();
            Invalidate(true);
            _DrawPanel.Invalidate();
        }

        // The controls that take their colours when they are given them, not as they paint.
        private void ApplyThemeColors()
        {
            if (_StatePanel == null)
                return;         // still being built
            using (ChromePalette.Enter(this))
            {
                Color ground = BarColor();
                _ParameterPanel.BackColor = _BarGround.BackColor = ground;
                _CardTitle.ForeColor = ChromePalette.Text;
                _CardTitle.BackColor = ground;
                _MapHeader.BackColor = _ThumbnailsHeader.BackColor = ChromePalette.Surface;
                _MapHeader.ForeColor = _ThumbnailsHeader.ForeColor = ChromePalette.SecondaryText;
                ApplyFieldColors(_DocumentMapTree);     // white in every theme otherwise, once the host has set a default font
                foreach (ParameterField field in _parameterFields)
                {
                    field.Caption.BackColor = field.Error.BackColor = ground;
                    field.Caption.ForeColor = ChromePalette.SecondaryText;
                    field.Error.ForeColor = ChromeColors.Error;
                    if (field.Editor is TextBox box)
                        ApplyFieldColors(box);
                }
            }
        }

        // In an application that chose its font, the toolkit draws a text box white whatever the theme,
        // which under a dark one leaves the theme's light text on it.
        internal static void ApplyFieldColors(Control box)
        {
            if (ChromeColors.IsDarkTheme)
            {
                box.BackColor = ChromePalette.Field;
                box.ForeColor = ChromePalette.Text;
            }
            else
            {
                box.ResetBackColor();
                box.ResetForeColor();       // not Color.Empty, which writes in a transparent ink
            }
        }

        // The bar is a shade off the panels; the card stands on the ground as a panel does.
        private Color BarColor() => _state == ViewerState.ParametersRequired && !_progressShown ? ChromePalette.Surface
            : ChromePalette.Blend(ChromePalette.Surface, ChromePalette.Text, 0.025f);

        private void PaintBarGround(object sender, PaintEventArgs e)
        {
            var control = (Control)sender;
            using var line = new Majorsilence.Forms.Drawing.Pen(ChromePalette.Border);
            if (State == ViewerState.ParametersRequired)
                e.Graphics.DrawRectangle(line, 0, 0, control.Width - 1, control.Height - 1);
            else
                e.Graphics.DrawLine(line, 0, control.Height - 1, control.Width, control.Height - 1);
        }

        // ── State ────────────────────────────────────────────────────────────────

        // Shows the state the viewer is in, over the pages when it is not the report.
        private void ShowState()
        {
            if (_StatePanel == null || IsDisposed)
                return;
            ViewerState state = State;
            _StatePanel.Show(state, state == ViewerState.Error ? ErrorText() : null, _openReport != null);
            ApplyThemeColors();
            RdlViewer_Layout(this, null);
            _Thumbnails.Current = PageCurrent;
            OnViewStateChanged();
        }

        // The message under "could not be rendered": the errors, without their stack traces, and without the
        // warnings that came first (Copy details has both). Warnings alone are shown when there is nothing else.
        private string ErrorText()
        {
            string[] messages = Messages.Select(WithoutStackTrace).Where(m => m.Length > 0).Distinct().ToArray();
            string[] errors = messages.Where(m => !IsWarning(m)).ToArray();
            return string.Join(Environment.NewLine, (errors.Length > 0 ? errors : messages).Take(5));
        }

        private static string WithoutStackTrace(string message) => string.Join(Environment.NewLine, message.Split('\n')
            .Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith("at ", StringComparison.Ordinal)));

        // The engine logs "Severity: 4 - ...", the word in the user's language; up to 4 a report still runs.
        private static bool IsWarning(string message)
        {
            Match severity = Regex.Match(message, @"^[^:\r\n]+: (\d+) - ");
            return severity.Success && int.Parse(severity.Groups[1].Value, CultureInfo.InvariantCulture) <= 4;
        }

        private async Task TryAgain()
        {
            try
            {
                await LoadAgain();
            }
            catch (Exception)
            {
                // shown again, with what is wrong now
            }
        }

        // ── Parameters ───────────────────────────────────────────────────────────

        /// <summary>
        /// Runs the report with the values in the boxes, as Run Report does. False when one of them is
        /// missing or cannot be used, which is then said under it.
        /// </summary>
        internal async Task<bool> RunWithParameters()
        {
            if (_Report == null || _loadFailed)
                return false;
            if (!await TakeParameterValues())
            {
                _parametersCollapsed = false;
                RdlViewer_Layout(this, null);
                return false;
            }

            await RunAgain();
            _vScroll.Value = 0;
            CalcZoom();
            _DrawPanel.Invalidate();
            ShowState();
            return true;
        }

        private async void ParametersViewClick(object sender, System.EventArgs e)
        {
            await RunWithParameters();
        }

        // Gives the report every value typed in; false when one is missing or not usable.
        private async Task<bool> TakeParameterValues()
        {
            bool good = true;
            foreach (ParameterField field in _parameterFields.ToArray())
                good &= await TakeParameterValue(field, required: true);
            return good;
        }

        private async Task<bool> TakeParameterValue(ParameterField field, bool required)
        {
            string text = field.Editor.Text;
            string wrong = null;
            try
            {
                await field.Parameter.SetValueAsync(text);
                SetParameterValue(field.Parameter.Name, text);
                if (required && !field.Parameter.Nullable && await field.Parameter.GetValueAsync() == null)
                    wrong = string.Format(Strings.Viewer_Parameters_Enter, field.Prompt);
            }
            catch (ArgumentException)
            {
                wrong = string.IsNullOrWhiteSpace(text) ? string.Format(Strings.Viewer_Parameters_Enter, field.Prompt)
                    : string.Format(Strings.Viewer_Parameters_NotValid, text);
            }

            if (field.Error.Text != (wrong ?? ""))
            {
                field.Error.Text = wrong ?? "";
                RdlViewer_Layout(this, null);
            }
            return wrong == null;
        }

        // async void because events are
        private async void ParameterLeft(object sender, EventArgs e)
        {
            ParameterField field = _parameterFields.FirstOrDefault(f => ReferenceEquals(f.Editor, sender));
            if (field != null && !_running)
                await TakeParameterValue(field, required: false);
        }

        // Enter in a box runs the report, as the button does.
        private async void ParameterKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.Handled = true;
            await RunWithParameters();
        }

        // Whether a parameter the user is prompted for has no value, from the report or from Parameters.
        private async Task<bool> NeedsParameters(Report report)
        {
            foreach (UserReportParameter parameter in report.UserReportParameters)
            {
                if (string.IsNullOrEmpty(parameter.Prompt) || parameter.Nullable)
                    continue;
                if (_Parameters != null && _Parameters.ContainsKey(parameter.Name))
                    continue;
                if (await parameter.GetValueAsync() == null)
                    return true;
            }
            return false;
        }

        private void ClearParameterFields()
        {
            _parameterFields.Clear();
            _ParameterPanel.Controls.Clear();
        }

        private void AddParameterField(UserReportParameter parameter, Control editor, int width)
        {
            var caption = new Label { AutoSize = false, Text = parameter.Prompt, TextAlign = ContentAlignment.MiddleLeft };
            caption.Font = new Font(caption.Font.FontFamily, 11, FontStyle.Regular, Majorsilence.Forms.Drawing.GraphicsUnit.Pixel);
            var error = new Label { AutoSize = false, Visible = false, Font = caption.Font, TextAlign = ContentAlignment.MiddleLeft };
            editor.KeyDown += ParameterKeyDown;
            editor.AccessibleName = parameter.Prompt;
            _parameterFields.Add(new ParameterField { Parameter = parameter, Caption = caption, Editor = editor, Error = error, Width = width });
            _ParameterPanel.Controls.Add(caption);
            _ParameterPanel.Controls.Add(editor);
            _ParameterPanel.Controls.Add(error);
        }

        // Places the fields in rows of the width given, then the Run button after the last; the height of it all.
        private int PlaceParametersInBar(int width, out Point run)
        {
            int x = FieldGap, y = 8;
            bool errors = _parameterFields.Any(f => f.Error.Text.Length > 0);
            int row = CaptionHeight + FieldHeight + (errors ? CaptionHeight : 0) + 8;
            foreach (ParameterField field in _parameterFields)
            {
                int w = Math.Max(field.Width, TextRenderer.MeasureText(field.Caption.Text, field.Caption.Font).Width + 4);
                if (field.Error.Text.Length > 0)
                    w = Math.Max(w, TextRenderer.MeasureText(field.Error.Text, field.Error.Font).Width + 6);
                w = Math.Min(w, Math.Max(width - 2 * FieldGap, 60));
                if (x > FieldGap && x + w > width - FieldGap)
                {
                    x = FieldGap;
                    y += row;
                }
                PlaceField(field, x, y, w, Math.Min(field.Width, w));
                x += w + FieldGap;
            }
            if (_parameterFields.Count == 0)
            {
                run = new Point(FieldGap, 7);
                return 7 + ChromeButton.ButtonHeight + 8;
            }
            if (x > FieldGap && x + _RunButton.Width > width - FieldGap)
            {
                x = FieldGap;
                y += row;
            }
            run = new Point(x, y + CaptionHeight - 1);
            return y + row;
        }

        private int PlaceParametersInCard(out Point run)
        {
            int width = CardWidth - 2 * CardPadding;
            _CardTitle.SetBounds(CardPadding, CardPadding - 4, width, 22);
            int y = CardPadding + 26;
            foreach (ParameterField field in _parameterFields)
            {
                PlaceField(field, CardPadding, y, width, width);
                y += CaptionHeight + FieldHeight + (field.Error.Text.Length > 0 ? CaptionHeight : 0) + 8;
            }
            run = new Point(CardWidth - CardPadding - _RunButton.Width, y + 4);
            return y + 4 + ChromeButton.ButtonHeight + CardPadding;
        }

        private static void PlaceField(ParameterField field, int x, int y, int width, int editorWidth)
        {
            field.Caption.SetBounds(x, y, width, CaptionHeight - 1);
            field.Editor.SetBounds(x, y + CaptionHeight, editorWidth, FieldHeight);
            field.Error.SetBounds(x, y + CaptionHeight + FieldHeight, width, CaptionHeight - 1);
            field.Error.Visible = field.Error.Text.Length > 0;
        }

        // Lays out the parameters, as a bar across the top or as a card over the page area; the height
        // the bar takes from the pages.
        private int LayoutParameters(ViewerState state)
        {
            bool card = state == ViewerState.ParametersRequired;
            // no report has no parameters, and one that could not be read has none that are known
            bool bar = _ShowParameters && !card && state != ViewerState.Empty && !(state == ViewerState.Error && _loadFailed);
            bool any = _parameterFields.Count > 0;
            bool collapsed = bar && any && _parametersCollapsed;
            bool open = card || (bar && !collapsed);

            _RunButton.FitWidth();
            _CardTitle.Visible = card;
            if (card && _CardTitle.Parent != _ParameterPanel)
                _ParameterPanel.Controls.Add(_CardTitle);
            _ParameterPanel.Visible = open;
            _RunButton.Visible = open;
            _BarGround.Visible = bar;
            _ParametersToggle.Visible = bar && any;
            _WarningButton.Visible = bar && WarningVisible();
            if (!card && !bar)
                return 0;

            if (card)
            {
                int needed = PlaceParametersInCard(out Point run);
                int height = Math.Min(needed, Math.Max(Height - 16, 40));
                bool scrolls = needed > height;
                int w = Math.Min(CardWidth, Width);
                _ParameterPanel.AutoScroll = scrolls;
                _ParameterPanel.SetBounds((Width - w) / 2, Math.Max((Height - height) / 2, 0), w, height);
                _RunButton.Location = new Point(_ParameterPanel.Left + run.X, _ParameterPanel.Top + Math.Min(run.Y, height - ChromeButton.ButtonHeight - 8));
                _ParameterPanel.BringToFront();
                _RunButton.BringToFront();
                return 0;
            }

            // the end of the bar: the warnings and the button that hides the parameters
            int end = 8;
            if (_WarningButton.Visible)
            {
                _WarningButton.Text = Messages.Count.ToString(CultureInfo.CurrentCulture);
                _toolTip.SetToolTip(_WarningButton, WarningsText());
                _WarningButton.FitWidth();
                end += _WarningButton.Width + 4;
            }
            if (_ParametersToggle.Visible)
            {
                _ParametersToggle.IconKey = collapsed ? ViewerIcons.ShowParameters : ViewerIcons.HideParameters;
                _ParametersToggle.Text = collapsed ? Strings.Viewer_Parameters : "";
                _toolTip.SetToolTip(_ParametersToggle, collapsed ? Strings.Viewer_ShowParameters : Strings.Viewer_HideParameters);
                _ParametersToggle.FitWidth();
                end += _ParametersToggle.Width + 4;
            }

            int barHeight = CollapsedBarHeight;
            if (!collapsed)
            {
                int room = Math.Max(Width - end, 80);
                int needed = PlaceParametersInBar(room, out Point run);
                int most = Math.Max(Height / 3, 60);
                bool scrolls = needed > most;
                if (scrolls)
                {
                    // too many to show at once: the fields scroll, and Run stays where it can be reached
                    room = Math.Max(room - _RunButton.Width - FieldGap, 80);
                    PlaceParametersInBar(room - _vScroll.Width, out _);
                    run = new Point(room + 4, 8 + CaptionHeight - 1);
                }
                barHeight = Math.Min(needed, most);
                _ParameterPanel.AutoScroll = scrolls;
                _ParameterPanel.SetBounds(0, 0, room, barHeight);
                _RunButton.Location = run;
            }
            _BarGround.SetBounds(0, 0, Width, barHeight);

            int buttonTop = Math.Min((barHeight - ChromeButton.ButtonHeight) / 2, collapsed ? 1 : _RunButton.Top);
            int x = Width - 8;
            if (_ParametersToggle.Visible)
            {
                x -= _ParametersToggle.Width;
                _ParametersToggle.Location = new Point(x, buttonTop);
                x -= 4;
            }
            if (_WarningButton.Visible)
                _WarningButton.Location = new Point(x - _WarningButton.Width, buttonTop);

            _BarGround.SendToBack();
            _ParameterPanel.BringToFront();
            _RunButton.BringToFront();
            _WarningButton.BringToFront();
            _ParametersToggle.BringToFront();
            return barHeight;
        }

        /// <summary>"3 warnings".</summary>
        internal string WarningsText()
        {
            int count = Messages.Count;
            return count == 1 ? Strings.Viewer_Warnings_One : string.Format(Strings.Viewer_Warnings_Many, count);
        }

        private bool WarningVisible() => _ShowParameters && !_warningsShownElsewhere && _errorMsgs != null && _errorMsgs.Count > 0;

        private async void WarningClick(object sender, System.EventArgs e) => await ShowWarnings();

        /// <summary>Shows the report's warnings in a dialog; nothing when it has none.</summary>
        internal async Task ShowWarnings()
        {
            if (_errorMsgs == null)
                return;                     // shouldn't even be visible if no warnings

            using var dm = new DialogMessages(_errorMsgs);
            await dm.ShowDialogAsync();
        }

        // ── Layout ───────────────────────────────────────────────────────────────

        private void RdlViewer_Layout(object sender, LayoutEventArgs e)
        {
            if (_StatePanel == null || _arranging)
                return;
            _arranging = true;      // placing the children lays the control out again
            try
            {
                Arrange();
            }
            finally
            {
                _arranging = false;
            }
        }

        private void Arrange()
        {
            ViewerState state = State;
            bool pages = state == ViewerState.Report;
            int top = LayoutParameters(state);

            if (_FindCtl.Visible)
            {
                _FindCtl.SetBounds(0, top, Width, FindBarHeight);
                _FindCtl.BringToFront();
                top += FindBarHeight;
            }

            // The document map, when there is one to show, and the thumbnails take the left of the room
            // below the bars; the pages and their scroll bars the rest.
            int height = Math.Max(0, Height - top);
            int left = 0;
            int most = Math.Max(0, Width - _vScroll.Width - 20);
            left += PlaceSide(_MapHeader, _DocumentMapTree, pages && DocumentMapVisible(), left, top, Math.Min(_DocumentMapWidth, most), height);
            left += PlaceSide(_ThumbnailsHeader, _Thumbnails, pages && _ShowThumbnails, left, top, Math.Min(_ThumbnailsWidth, Math.Max(0, most - left)), height);

            _DrawPanel.Location = new Point(left, top);
            _DrawPanel.Width = Math.Max(0, Width - _vScroll.Width - left);
            _DrawPanel.Height = Math.Max(0, height - _hScroll.Height);
            _hScroll.Location = new Point(left, Height - _hScroll.Height);
            _hScroll.Width = _DrawPanel.Width;
            _vScroll.Location = new Point(Width - _vScroll.Width, top);
            _vScroll.Height = _DrawPanel.Height;

            _StatePanel.SetBounds(0, top, Width, height);
            _StatePanel.Visible = !pages;
            if (!pages && state != ViewerState.ParametersRequired)
                _StatePanel.BringToFront();
        }

        // Places a panel beside the pages, under its heading; the width it takes.
        private static int PlaceSide(Control header, Control content, bool visible, int left, int top, int width, int height)
        {
            if (visible)
            {
                header.SetBounds(left, top, width, SideHeaderHeight);
                content.SetBounds(left, top + SideHeaderHeight, width, Math.Max(0, height - SideHeaderHeight));
            }
            header.Visible = visible;
            content.Visible = visible;
            return visible ? width + 1 : 0;
        }

        // ── Zoom ─────────────────────────────────────────────────────────────────

        /// <summary>The zoom levels offered, and stepped through by Zoom in and Zoom out.</summary>
        internal static readonly float[] ZoomLevels = { 0.25f, 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f, 3f, 4f };

        /// <summary>Zooms to the next level up (or down); as far as the levels go.</summary>
        internal void ZoomStep(bool closer)
        {
            const float near = 0.005f;      // a fitted zoom that is as good as a level counts as it
            float next = closer
                ? ZoomLevels.FirstOrDefault(level => level > Zoom + near)
                : ZoomLevels.LastOrDefault(level => level < Zoom - near);
            if (next > 0)
                Zoom = next;
        }

        /// <summary>What the zoom is called: "Fit width", "Fit page", or a percentage.</summary>
        internal string ZoomText() => _zoomMode switch
        {
            ZoomEnum.FitPage => Strings.Viewer_FitPage,
            ZoomEnum.FitWidth => Strings.Viewer_FitWidth,
            _ => _zoom.ToString("P0", CultureInfo.CurrentCulture),
        };
    }
}
