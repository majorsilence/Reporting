// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlViewer.Shell;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Pen = Majorsilence.Forms.Drawing.Pen;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Size = System.Drawing.Size;
using SmoothingMode = Majorsilence.Forms.Drawing.Drawing2D.SmoothingMode;
using SolidBrush = Majorsilence.Forms.Drawing.SolidBrush;
using StringAlignment = Majorsilence.Forms.Drawing.StringAlignment;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// The Common view of the properties panel: the selection's most used properties as a short
    /// form in collapsible sections (see <see cref="CommonLayout"/>). Every field reads and writes the
    /// property the All view's grid edits, through the same descriptor and converter
    /// (<see cref="PropertyPath"/>), so a value is checked, parsed and recorded for undo exactly as an
    /// edit in the grid is.
    /// </summary>
    internal sealed class CommonPropertiesView : Panel
    {
        // Which sections are closed, by caption key, for as long as the application runs: shared by
        // every panel, so a section closed in one report stays closed in the next.
        private static readonly Dictionary<string, bool> s_collapsed = new Dictionary<string, bool>(StringComparer.Ordinal);

        private readonly Dictionary<string, PropertyPath> _paths = new Dictionary<string, PropertyPath>(StringComparer.Ordinal);
        private readonly List<SectionHeader> _headers = new List<SectionHeader>();
        private readonly Dictionary<SectionHeader, List<FieldRow>> _rows = new Dictionary<SectionHeader, List<FieldRow>>();
        private readonly ToolTip _toolTip = new ToolTip();

        private object _wrapper;
        private IReadOnlyList<object> _singles;
        private string _signature;

        /// <summary>Builds an empty view; <see cref="Bind"/> gives it a selection.</summary>
        public CommonPropertiesView()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            TabStop = false;
            ShowDialogAsync = dialog => dialog.ShowDialogAsync((IWin32Window)FindForm() ?? this);
        }

        /// <summary>
        /// Shows a dialog a field opens (the expression editor, the border dialog) and returns how it
        /// was closed. Modal by default; a test puts a stand-in here.
        /// </summary>
        internal Func<Form, Task<DialogResult>> ShowDialogAsync { get; set; }

        /// <summary>Raised after a field changed the report.</summary>
        internal event EventHandler ValueCommitted;

        /// <summary>Raised when an action row is pressed, with its action (see <see cref="CommonLayout.ActionPropertiesDialog"/>).</summary>
        internal event EventHandler<string> ActionRequested;

        /// <summary>The wrapper the fields edit; null before <see cref="Bind"/>.</summary>
        internal object Wrapper => _wrapper;

        /// <summary>Whether a section is closed in this session.</summary>
        internal static bool IsCollapsed(string sectionKey) => s_collapsed.TryGetValue(sectionKey, out bool closed) && closed;

        /// <summary>Opens or closes a section, in every panel, for the rest of the session.</summary>
        internal void SetCollapsed(string sectionKey, bool collapsed)
        {
            s_collapsed[sectionKey] = collapsed;
            foreach (SectionHeader header in _headers.Where(h => h.Key == sectionKey))
                header.Expanded = !collapsed;
            LayoutRows();
        }

        /// <summary>The keys of the sections shown, in order.</summary>
        internal IReadOnlyList<string> SectionKeys => _headers.Select(h => h.Key).ToList();

        // ── Binding ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Shows a selection. The rows are built again only when the selection needs other rows than
        /// those shown; otherwise they are given the new wrapper and read their values again, so a
        /// change of selection, an undo or an edit elsewhere leaves the keyboard where it was.
        /// </summary>
        /// <param name="wrapper">What the grid is given for the selection.</param>
        /// <param name="singles">For several selected items, a wrapper of each alone (to find which values they disagree on); null for one.</param>
        /// <param name="selectedCount">How many report items are selected (0 for the report).</param>
        /// <returns>Whether the view has a layout for the selection; when it has not, it shows nothing.</returns>
        internal bool Bind(object wrapper, IReadOnlyList<object> singles, int selectedCount)
        {
            IReadOnlyList<CommonSection> sections = wrapper == null ? null : CommonLayout.For(wrapper, selectedCount);
            _wrapper = sections == null ? null : wrapper;
            _singles = sections == null ? null : singles;

            List<(CommonSection Section, List<CommonField> Fields)> shown = sections == null
                ? new List<(CommonSection, List<CommonField>)>()
                : sections.Select(s => (s, s.Fields.Where(IsAvailable).ToList())).Where(s => s.Item2.Count > 0).ToList();

            string signature = (wrapper?.GetType().FullName ?? "") + "|" +
                string.Join(";", shown.Select(s => s.Section.Key + ":" + string.Join(",", s.Fields.Select(f => f.Key))));
            if (signature != _signature)
            {
                _signature = signature;
                Rebuild(shown);
            }
            RefreshValues();
            return sections != null;
        }

        // A row is shown when the wrapper, and each selected item's own, has every property it edits.
        private bool IsAvailable(CommonField field)
        {
            if (field.Kind == CommonFieldKind.Action)
                return true;
            foreach (string path in field.Paths)
            {
                PropertyPath p = PathOf(path);
                if (!p.Exists(_wrapper))
                    return false;
                if (_singles != null && _singles.Any(single => !p.Exists(single)))
                    return false;
            }
            return true;
        }

        private void Rebuild(List<(CommonSection Section, List<CommonField> Fields)> shown)
        {
            SuspendLayout();
            foreach (Control child in Controls.Cast<Control>().ToList())
            {
                Controls.Remove(child);
                child.Dispose();
            }
            _headers.Clear();
            _rows.Clear();

            int tab = 0;
            foreach ((CommonSection section, List<CommonField> fields) in shown)
            {
                var header = new SectionHeader
                {
                    Key = section.Key,
                    Name = section.Key,
                    Text = PanelStrings.Get(section.Key),
                    Expanded = !IsCollapsed(section.Key),
                    TabIndex = tab++,
                    Height = PanelPalette.SectionHeight,
                };
                header.AccessibleName = header.Text;
                header.Click += (sender, e) => SetCollapsed(header.Key, header.Expanded);
                Controls.Add(header);
                _headers.Add(header);

                var rows = new List<FieldRow>();
                foreach (CommonField field in fields)
                {
                    FieldRow row = FieldRow.Create(this, field);
                    row.TabIndex = tab++;
                    Controls.Add(row);
                    rows.Add(row);
                }
                _rows[header] = rows;
            }

            ApplyColors();
            ResumeLayout(false);
            LayoutRows();
        }

        /// <summary>
        /// Reads every field's value again from the wrapper. A field being typed in keeps what was
        /// typed, so a change made elsewhere does not wipe it, unless <paramref name="force"/> asks
        /// for the property's value: after the field's own edit was taken or refused.
        /// </summary>
        internal void RefreshValues(bool force = false)
        {
            Reloading = force;
            try
            {
                foreach (FieldRow row in _rows.Values.SelectMany(r => r))
                    row.Load();
            }
            finally
            {
                Reloading = false;
            }
        }

        /// <summary>Whether the fields are being made to show the property's value whatever was typed.</summary>
        internal bool Reloading { get; private set; }

        // ── Layout ───────────────────────────────────────────────────────────────

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            LayoutRows();
        }

        /// <summary>Places the sections and rows top to bottom; the rows of a closed section are hidden.</summary>
        internal void LayoutRows()
        {
            int width = Math.Max(120, ClientSize.Width);
            int y = 0;
            int scroll = AutoScrollPosition.Y;
            foreach (SectionHeader header in _headers)
            {
                header.Bounds = new Rectangle(0, y + scroll, width, PanelPalette.SectionHeight);
                y += PanelPalette.SectionHeight;
                foreach (FieldRow row in _rows[header])
                {
                    row.Visible = header.Expanded;
                    if (!header.Expanded)
                        continue;
                    row.Bounds = new Rectangle(0, y + scroll, width, PanelPalette.RowHeight);
                    row.LayoutParts();
                    y += PanelPalette.RowHeight;
                }
                if (header.Expanded)
                    y += 6;     // breathing room above the next section's line
            }
            AutoScrollMinSize = new Size(0, y + 8);
            Invalidate();
        }

        // ── Theme ────────────────────────────────────────────────────────────────

        protected override void OnThemeChanged(EventArgs e)
        {
            base.OnThemeChanged(e);
            ApplyColors();
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            ApplyColors();
        }

        /// <summary>
        /// Gives the text boxes the theme's field colours. A text box in this designer keeps a white
        /// field whatever the theme unless it is given colours, so they are given here, from the theme
        /// the panel is painted in, and again on every change of theme.
        /// </summary>
        internal void ApplyColors()
        {
            using (ChromePalette.Enter(this))
            {
                BackColor = ChromePalette.Surface;
                foreach (FieldRow row in _rows.Values.SelectMany(r => r))
                    row.ApplyColors();
            }
        }

        // ── What the rows ask of the view ────────────────────────────────────────

        internal PropertyPath PathOf(string path)
        {
            if (!_paths.TryGetValue(path, out PropertyPath p))
                _paths[path] = p = new PropertyPath(path);
            return p;
        }

        /// <summary>The text of a property; empty, with <paramref name="mixed"/> set, when the selected items disagree.</summary>
        internal string ReadText(string path, out bool mixed)
        {
            mixed = false;
            PropertyPath p = PathOf(path);
            string text = p.ReadText(_wrapper) ?? "";
            if (_singles == null)
                return text;
            foreach (object single in _singles)
            {
                if (!string.Equals(p.ReadText(single) ?? "", text, StringComparison.Ordinal))
                {
                    mixed = true;
                    return "";
                }
            }
            return text;
        }

        /// <summary>The display name the grid labels a property with.</summary>
        internal string DisplayName(string path) => PathOf(path).Descriptor(_wrapper)?.DisplayName ?? PathOf(path).LeafName;

        /// <summary>
        /// Writes text into a property as a committed edit in the grid does. A value the converter or
        /// the setter refuses changes nothing and is not reported, as the grid reports none: the field
        /// goes back to what the property holds.
        /// </summary>
        /// <returns>Whether the property took the value.</returns>
        internal bool TryWrite(string path, string text)
        {
            if (_wrapper == null)
                return false;
            try
            {
                PathOf(path).WriteText(_wrapper, text);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                LastRefusal = ex;
                RefreshValues(force: true);
                return false;
            }
            LastRefusal = null;
            Committed();
            return true;
        }

        /// <summary>Why the last value was refused (null when it was taken): for a test, as nothing shows it.</summary>
        internal Exception LastRefusal { get; private set; }

        /// <summary>Opens a property's dialog (its <see cref="DialogPropertyEditor"/>), and shows what it changed.</summary>
        internal async Task OpenEditorAsync(string path)
        {
            if (_wrapper == null)
                return;
            bool changed;
            try
            {
                changed = await PathOf(path).EditAsync(_wrapper, ShowDialogAsync);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                LastRefusal = ex;
                changed = false;
            }
            if (changed)
                Committed();
            else
                RefreshValues(force: true);
        }

        internal void RequestAction(string action) => ActionRequested?.Invoke(this, action);

        private void Committed()
        {
            RefreshValues(force: true);
            ValueCommitted?.Invoke(this, EventArgs.Empty);
        }

        internal void SetToolTip(Control control, string text) => _toolTip.SetToolTip(control, text);

        // ── For tests ────────────────────────────────────────────────────────────

        /// <summary>The row that edits a property (by its first path), or that runs an action; null when not shown.</summary>
        internal FieldRow RowFor(string key) => _rows.Values.SelectMany(r => r).FirstOrDefault(r => r.Spec.Key == key || (r.Spec.Paths?.Contains(key) ?? false));

        /// <summary>The text field of a property; null when not shown.</summary>
        internal TextField TextFieldFor(string path) => RowFor(path)?.TextFields.FirstOrDefault(t => t.Path == path);

        /// <summary>The section header with a key; null when not shown.</summary>
        internal SectionHeader HeaderFor(string sectionKey) => _headers.FirstOrDefault(h => h.Key == sectionKey);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _toolTip.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// One row of the Common view: its label in the left-hand column, and the controls that edit its
    /// properties in the rest. Not itself a stop of the keyboard; its controls are, left to right.
    /// </summary>
    internal abstract class FieldRow : Control
    {
        protected FieldRow(CommonPropertiesView view, CommonField spec)
        {
            View = view;
            Spec = spec;
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            DoubleBuffered = true;
            Name = spec.Key;
        }

        internal CommonPropertiesView View { get; }

        internal CommonField Spec { get; }

        /// <summary>The label; empty for a row across the panel.</summary>
        internal string Label { get; set; } = "";

        /// <summary>The row's text fields, for a test.</summary>
        internal virtual IEnumerable<TextField> TextFields => Enumerable.Empty<TextField>();

        /// <summary>Whether the row's controls take the whole width, without a label.</summary>
        protected virtual bool FullWidth => false;

        /// <summary>The part of the row the controls are in.</summary>
        protected Rectangle EditorArea
        {
            get
            {
                int left = FullWidth ? PanelPalette.Inset : PanelPalette.Inset + PanelPalette.LabelWidth + 8;
                int top = (Height - PanelPalette.FieldHeight) / 2;
                return new Rectangle(left, top, Math.Max(20, Width - left - PanelPalette.Inset), PanelPalette.FieldHeight);
            }
        }

        /// <summary>Reads the row's values from the view's wrapper.</summary>
        internal abstract void Load();

        /// <summary>Places the row's controls in <see cref="EditorArea"/>.</summary>
        internal abstract void LayoutParts();

        /// <summary>Gives the row's text boxes the theme's colours.</summary>
        internal virtual void ApplyColors() { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (FullWidth || string.IsNullOrEmpty(Label))
                return;
            using Font font = ChromePalette.FontOf(this, 12);
            ChromeDrawing.Text(e.Graphics, Label, font, ChromePalette.SecondaryText,
                new Rectangle(PanelPalette.Inset, 0, PanelPalette.LabelWidth, Height));
        }

        /// <summary>The row that edits a field as its kind says.</summary>
        internal static FieldRow Create(CommonPropertiesView view, CommonField spec)
        {
            FieldRow row;
            switch (spec.Kind)
            {
                case CommonFieldKind.Pair:
                    row = new PairRow(view, spec);
                    break;
                case CommonFieldKind.SizeAndStyle:
                    row = new SizeAndStyleRow(view, spec);
                    break;
                case CommonFieldKind.Choice:
                    row = new ChoiceRow(view, spec);
                    break;
                case CommonFieldKind.Action:
                    row = new ActionRow(view, spec);
                    break;
                case CommonFieldKind.Auto when view.PathOf(spec.Paths[0]).Descriptor(view.Wrapper)?.PropertyType == typeof(bool):
                    row = new SwitchRow(view, spec);
                    break;
                default:
                    row = new TextRow(view, spec);
                    break;
            }

            // a pair without a label continues the row above it (the margins' top and bottom)
            row.Label = spec.LabelKey != null ? PanelStrings.Get(spec.LabelKey)
                : spec.Kind == CommonFieldKind.Pair || spec.Paths == null ? "" : view.DisplayName(spec.Paths[0]);
            row.AccessibleName = row.Label;
            return row;
        }
    }

    /// <summary>
    /// A field holding text: a borderless text box in a rounded outline, with, as the property calls
    /// for, a caption at its left (X, W), a colour swatch, and buttons at its right ("fx" for the
    /// expression editor, an arrow for the list of values, "…" for a dialog). A property whose
    /// converter allows only its own values, and a dialog's summary, have no text box: the field is
    /// then itself the button that opens the list or the dialog.
    /// </summary>
    internal sealed class TextField : ChromeButtonBase
    {
        private readonly CommonPropertiesView _view;
        private readonly CommonFieldKind _kind;
        private readonly GlyphButton _fx;
        private readonly GlyphButton _drop;
        private bool _mixed;
        private IReadOnlyList<string> _choices;
        private bool _exclusive;
        private Color? _swatch;

        internal TextField(CommonPropertiesView view, string path, CommonFieldKind kind, string caption = null)
        {
            _view = view;
            _kind = kind;
            Path = path;
            Caption = caption;
            Name = path;
            // a field with a text box is not a stop of its own: its box is
            TabStop = false;

            Box = new TextBox
            {
                Name = path,
                BorderStyle = BorderStyle.None,
                TabIndex = 0,
            };
            if (kind == CommonFieldKind.Value)
                Box.Font = ChromePalette.MonospaceFont(12);
            Box.KeyDown += BoxKeyDown;
            Box.Leave += (sender, e) => Commit();
            Box.GotFocus += (sender, e) => Invalidate();
            Box.LostFocus += (sender, e) => Invalidate();
            Box.AccessibleName = caption;
            Controls.Add(Box);

            _fx = new GlyphButton { Name = "fx", Glyph = "fx", AccentGlyph = true, TabIndex = 1, Visible = false };
            _fx.Click += (sender, e) => OpenEditor();
            _fx.AccessibleName = PanelStrings.Get("Panel.Expression.ToolTip");
            view.SetToolTip(_fx, _fx.AccessibleName);
            Controls.Add(_fx);

            _drop = new GlyphButton { Name = "drop", TabIndex = 2, Visible = false };
            _drop.Click += (sender, e) => OpenList();
            Controls.Add(_drop);
        }

        /// <summary>The property the field edits.</summary>
        internal string Path { get; }

        /// <summary>The caption at the field's left ("X"); null for none.</summary>
        internal string Caption { get; }

        /// <summary>The text box; hidden for a list or a dialog's summary.</summary>
        internal TextBox Box { get; }

        /// <summary>The "fx" button, shown for an expression.</summary>
        internal GlyphButton ExpressionButton => _fx;

        /// <summary>What the property held when the field last read it.</summary>
        internal string Loaded { get; private set; } = "";

        /// <summary>Whether the selected items disagree on the value (the field is then blank).</summary>
        internal bool Mixed => _mixed;

        /// <summary>The values the list offers; null for none.</summary>
        internal IReadOnlyList<string> Choices => _choices;

        /// <summary>Whether the field is a list or a dialog's summary rather than a text box.</summary>
        internal bool IsButton => _kind == CommonFieldKind.Dialog || (_choices != null && _exclusive);

        /// <summary>The text shown: the box's, or the list's choice or dialog's summary.</summary>
        internal string DisplayText => IsButton ? DisplayOf(Loaded) : Box.Text;

        /// <summary>Reads the value from the view's wrapper, unless the box holds an edit not yet committed.</summary>
        internal void Load()
        {
            string text = _view.ReadText(Path, out _mixed);
            PropertyPath path = _view.PathOf(Path);

            if (_kind == CommonFieldKind.Dialog)
            {
                _choices = null;
                _drop.Glyph = "…";
                _drop.ChevronGlyph = false;
                _drop.Visible = path.HasEditor(_view.Wrapper);
            }
            else
            {
                _choices = path.LeafName == "FontFamily"
                    ? Majorsilence.Forms.Drawing.FontFamily.Families.Select(f => f.Name).Distinct().OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList()
                    : path.StandardValues(_view.Wrapper, out _exclusive);
                if (path.LeafName == "FontFamily")
                    _exclusive = false;
                bool hasEditor = path.Descriptor(_view.Wrapper)?.PropertyType != typeof(string) && path.HasEditor(_view.Wrapper);
                // the item's value always offers the expression editor; another expression-capable
                // property offers it while its value is an expression
                _fx.Visible = hasEditor && (_kind == CommonFieldKind.Value || IsExpression(text));
                // a string property with a dialog of its own (a subreport's report) opens it from "…"
                bool stringEditor = path.Descriptor(_view.Wrapper)?.PropertyType == typeof(string) && path.HasEditor(_view.Wrapper);
                _drop.Visible = _choices != null || stringEditor;
                _drop.ChevronGlyph = _choices != null;
                _drop.Glyph = _choices != null ? null : "…";
            }

            if (_kind == CommonFieldKind.Color)
                _swatch = SwatchOf(text);

            Box.Visible = !IsButton;
            TabStop = IsButton;
            bool editing = !_view.Reloading && Box.Focused && Box.Text != Loaded;
            Loaded = text;
            if (!editing)
                Box.Text = text;
            LayoutParts();
            Invalidate();
        }

        private static bool IsExpression(string text) => text != null && text.TrimStart().StartsWith("=", StringComparison.Ordinal);

        // A colour the swatch can show: a name or a code; none for an expression or nothing.
        private static Color? SwatchOf(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || IsExpression(text))
                return null;
            try
            {
                Color c = Majorsilence.Forms.ColorTranslator.FromHtml(text.Trim());
                return c.IsEmpty ? (Color?)null : c;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is IndexOutOfRangeException)
            {
                return null;
            }
        }

        // What the field shows for a value it does not edit as text.
        private string DisplayOf(string value)
        {
            if (_mixed)
                return "";
            if (_kind == CommonFieldKind.Dialog && Path == "Visibility")
            {
                // the summary the grid shows is "Hidden: <value>", and the row is labelled Hidden
                const string prefix = "Hidden: ";
                if (string.IsNullOrEmpty(value))
                    return PanelStrings.Get("Panel.Visibility.Visible");
                return value.StartsWith(prefix, StringComparison.Ordinal) ? value.Substring(prefix.Length) : value;
            }
            return string.IsNullOrEmpty(value) && _choices != null ? PanelStrings.Get("Panel.None") : value;
        }

        // ── Keys ─────────────────────────────────────────────────────────────────

        private void BoxKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Enter:            // done typing: the value goes to the report
                    Commit();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Escape:           // put back what the property holds
                    Revert();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Down when e.Alt && _choices != null:
                    OpenList();
                    e.Handled = true;
                    break;
            }
        }

        /// <summary>Gives the box's text to the property, if it was changed; a refused value is put back.</summary>
        internal void Commit()
        {
            if (IsButton || Box.Text == Loaded)
                return;
            _view.TryWrite(Path, Box.Text);
        }

        /// <summary>Puts back what the property holds, dropping an edit not yet committed.</summary>
        internal void Revert()
        {
            Box.Text = Loaded;
            Box.SelectAll();
        }

        /// <summary>Sets the property to one of the list's values, as a choice in the list does.</summary>
        internal void Choose(string value)
        {
            Box.Text = value;
            _view.TryWrite(Path, value);
        }

        private async void OpenEditor() => await _view.OpenEditorAsync(Path);

        // The list of values under the field, or the dialog for a summary or a string with one.
        private void OpenList()
        {
            if (_kind == CommonFieldKind.Dialog || _choices == null)
            {
                OpenEditor();
                return;
            }

            var menu = new ContextMenuStrip();
            foreach (string choice in _choices)
            {
                string value = choice;
                var entry = new ToolStripMenuItem(string.IsNullOrEmpty(value) ? PanelStrings.Get("Panel.None") : value)
                {
                    Checked = !_mixed && string.Equals(value, Loaded, StringComparison.OrdinalIgnoreCase),
                };
                entry.Click += (sender, e) => Choose(value);
                menu.Items.Add(entry);
            }
            menu.Show(this, new Point(0, Height));
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (IsButton)
                OpenList();
            else
                Box.Focus();
        }

        // ── Layout and painting ──────────────────────────────────────────────────

        private int TextLeft
        {
            get
            {
                int left = 8;
                if (Caption != null)
                    left += CaptionWidth + 4;
                if (_kind == CommonFieldKind.Color)
                    left += 20;
                return left;
            }
        }

        private int CaptionWidth
        {
            get
            {
                if (Caption == null)
                    return 0;
                using Font font = ChromePalette.FontOf(this, 11);
                using Graphics g = CreateGraphics();
                return (int)Math.Ceiling(g.MeasureString(Caption, font).Width);
            }
        }

        internal void LayoutParts()
        {
            int right = Width - 2;
            const int button = 20;
            foreach (GlyphButton glyph in new[] { _drop, _fx })
            {
                if (!glyph.Visible)
                    continue;
                glyph.Bounds = new Rectangle(right - button, (Height - button) / 2, button, button);
                right -= button + 1;
            }

            int left = TextLeft;
            int boxHeight = Math.Min(Height - 4, Box.PreferredHeight);
            Box.Bounds = new Rectangle(left, (Height - boxHeight) / 2, Math.Max(10, right - left - 2), boxHeight);
            Box.TextAlign = Caption != null ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            LayoutParts();
        }

        internal void ApplyColors()
        {
            Box.BackColor = ChromePalette.Field;
            Box.ForeColor = ChromePalette.Text;
            BackColor = ChromePalette.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var bounds = new Rectangle(0, 0, Width, Height);
            ChromeDrawing.Field(g, bounds, Box.Focused || (IsButton && Focused));

            int left = 8;
            if (Caption != null)
            {
                using Font font = ChromePalette.FontOf(this, 11);
                ChromeDrawing.Text(g, Caption, font, ChromePalette.SecondaryText, new Rectangle(left, 0, CaptionWidth + 2, Height));
                left += CaptionWidth + 4;
            }

            if (_kind == CommonFieldKind.Color)
            {
                var swatch = new RectangleF(left, (Height - 14) / 2f, 14, 14);
                SmoothingMode mode = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (_swatch is Color c && !_mixed)
                {
                    using (var fill = new SolidBrush(c))
                        g.FillRoundedRectangle(fill, swatch, 3);
                    using (var line = new Pen(ChromePalette.Border))
                        g.DrawRoundedRectangle(line, swatch, 3);
                }
                else
                {
                    using var line = new Pen(ChromePalette.SecondaryText) { DashStyle = Majorsilence.Forms.Drawing.Drawing2D.DashStyle.Dash };
                    g.DrawRoundedRectangle(line, swatch, 3);
                }
                g.SmoothingMode = mode;
            }

            if (IsButton)
            {
                int right = _drop.Visible ? _drop.Left - 2 : Width - 8;
                using Font font = ChromePalette.FontOf(this, 12);
                ChromeDrawing.Text(g, DisplayText, font, ChromePalette.Text, new Rectangle(TextLeft, 0, Math.Max(0, right - TextLeft), Height));
            }
        }
    }

    // A row of one text field (most rows), or of a dialog's summary, a colour, the item's value.
    internal sealed class TextRow : FieldRow
    {
        private readonly TextField _field;

        public TextRow(CommonPropertiesView view, CommonField spec) : base(view, spec)
        {
            _field = new TextField(view, spec.Paths[0], spec.Kind) { TabIndex = 0 };
            Controls.Add(_field);
        }

        internal override IEnumerable<TextField> TextFields => new[] { _field };

        // the item's value runs across the panel, under its section's caption
        protected override bool FullWidth => Spec.Kind == CommonFieldKind.Value && Spec.LabelKey == null;

        internal override void Load() => _field.Load();

        internal override void LayoutParts() => _field.Bounds = EditorArea;

        internal override void ApplyColors() => _field.ApplyColors();
    }

    // Two fields side by side, each with its caption: X and Y, W and H.
    internal sealed class PairRow : FieldRow
    {
        private readonly TextField _first;
        private readonly TextField _second;

        public PairRow(CommonPropertiesView view, CommonField spec) : base(view, spec)
        {
            _first = new TextField(view, spec.Paths[0], CommonFieldKind.Pair, PanelStrings.Get(spec.Captions[0])) { TabIndex = 0 };
            _second = new TextField(view, spec.Paths[1], CommonFieldKind.Pair, PanelStrings.Get(spec.Captions[1])) { TabIndex = 1 };
            Controls.Add(_first);
            Controls.Add(_second);
        }

        internal override IEnumerable<TextField> TextFields => new[] { _first, _second };

        internal override void Load()
        {
            // named for a screen reader as "Size W", since the caption alone says little
            _first.Box.AccessibleName = (Label + " " + _first.Caption).Trim();
            _second.Box.AccessibleName = (Label + " " + _second.Caption).Trim();
            _first.Load();
            _second.Load();
        }

        internal override void LayoutParts()
        {
            Rectangle area = EditorArea;
            int gap = 6;
            int half = (area.Width - gap) / 2;
            _first.Bounds = new Rectangle(area.Left, area.Top, half, area.Height);
            _second.Bounds = new Rectangle(area.Left + half + gap, area.Top, area.Width - half - gap, area.Height);
        }

        internal override void ApplyColors()
        {
            _first.ApplyColors();
            _second.ApplyColors();
        }
    }

    // A true/false property as a switch.
    internal sealed class SwitchRow : FieldRow
    {
        private readonly ToggleSwitch _switch;

        public SwitchRow(CommonPropertiesView view, CommonField spec) : base(view, spec)
        {
            _switch = new ToggleSwitch { Name = spec.Paths[0], TabIndex = 0 };
            _switch.Click += (sender, e) => View.TryWrite(Spec.Paths[0], (!_switch.On).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Controls.Add(_switch);
        }

        /// <summary>The switch.</summary>
        internal ToggleSwitch Switch => _switch;

        internal override void Load()
        {
            string text = View.ReadText(Spec.Paths[0], out _);
            _switch.On = string.Equals(text, bool.TrueString, StringComparison.OrdinalIgnoreCase);
            _switch.AccessibleName = Label;
        }

        internal override void LayoutParts()
        {
            Rectangle area = EditorArea;
            _switch.Bounds = new Rectangle(area.Left, area.Top, 34, area.Height);
        }
    }

    // A row of buttons that each set the property to their value (the alignments); the button of the
    // value the property holds is on.
    internal sealed class ChoiceRow : FieldRow
    {
        private readonly GlyphButton[] _buttons;

        public ChoiceRow(CommonPropertiesView view, CommonField spec) : base(view, spec)
        {
            _buttons = new GlyphButton[spec.Values.Length];
            for (int i = 0; i < spec.Values.Length; i++)
            {
                string value = spec.Values[i];
                var button = new GlyphButton { Name = value, IconKey = spec.Icons[i], TabIndex = i };
                button.AccessibleName = PanelStrings.Get("Panel.Choice." + value);
                view.SetToolTip(button, button.AccessibleName);
                button.Click += (sender, e) => View.TryWrite(Spec.Paths[0], value);
                _buttons[i] = button;
                Controls.Add(button);
            }
        }

        /// <summary>The button that sets a value.</summary>
        internal GlyphButton ButtonFor(string value) => _buttons.FirstOrDefault(b => b.Name == value);

        internal override void Load()
        {
            string text = View.ReadText(Spec.Paths[0], out bool mixed);
            foreach (GlyphButton button in _buttons)
                button.Checked = !mixed && string.Equals(button.Name, text, StringComparison.OrdinalIgnoreCase);
        }

        internal override void LayoutParts()
        {
            Rectangle area = EditorArea;
            for (int i = 0; i < _buttons.Length; i++)
                _buttons[i].Bounds = new Rectangle(area.Left + i * (area.Height + 2), area.Top, area.Height, area.Height);
        }
    }

    // The text size, then Bold, Italic and Underline, which each turn a style on and off.
    internal sealed class SizeAndStyleRow : FieldRow
    {
        private readonly TextField _size;
        private readonly GlyphButton _bold;
        private readonly GlyphButton _italic;
        private readonly GlyphButton _underline;

        public SizeAndStyleRow(CommonPropertiesView view, CommonField spec) : base(view, spec)
        {
            _size = new TextField(view, spec.Paths[0], CommonFieldKind.Auto) { TabIndex = 0 };
            _size.Box.AccessibleName = Label;
            Controls.Add(_size);
            _bold = StyleButton(DesignerCommandIds.FormatBold, "Panel.Style.Bold", 1, spec.Paths[1], "Bold", "Normal");
            _italic = StyleButton(DesignerCommandIds.FormatItalic, "Panel.Style.Italic", 2, spec.Paths[2], "Italic", "Normal");
            _underline = StyleButton(DesignerCommandIds.FormatUnderline, "Panel.Style.Underline", 3, spec.Paths[3], "Underline", "None");
        }

        private GlyphButton StyleButton(string iconKey, string tipKey, int tab, string path, string on, string off)
        {
            var button = new GlyphButton { Name = path, IconKey = iconKey, TabIndex = tab };
            button.AccessibleName = PanelStrings.Get(tipKey);
            View.SetToolTip(button, button.AccessibleName);
            button.Click += (sender, e) => View.TryWrite(path, button.Checked ? off : on);
            Controls.Add(button);
            return button;
        }

        internal override IEnumerable<TextField> TextFields => new[] { _size };

        /// <summary>The Bold, Italic and Underline buttons.</summary>
        internal GlyphButton Bold => _bold;
        internal GlyphButton Italic => _italic;
        internal GlyphButton Underline => _underline;

        internal override void Load()
        {
            _size.Load();
            string weight = View.ReadText(Spec.Paths[1], out bool mixedWeight);
            string style = View.ReadText(Spec.Paths[2], out bool mixedStyle);
            string decoration = View.ReadText(Spec.Paths[3], out bool mixedDecoration);
            _bold.Checked = !mixedWeight && IsBold(weight);
            _italic.Checked = !mixedStyle && string.Equals(style, "Italic", StringComparison.OrdinalIgnoreCase);
            _underline.Checked = !mixedDecoration && string.Equals(decoration, "Underline", StringComparison.OrdinalIgnoreCase);
        }

        // as the report engine reads a weight: Bold and Bolder, or a number of 600 and over
        private static bool IsBold(string weight)
        {
            if (string.Equals(weight, "Bold", StringComparison.OrdinalIgnoreCase) || string.Equals(weight, "Bolder", StringComparison.OrdinalIgnoreCase))
                return true;
            return int.TryParse(weight, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n) && n >= 600;
        }

        internal override void LayoutParts()
        {
            Rectangle area = EditorArea;
            int square = area.Height;
            int buttons = 3 * (square + 2);
            _size.Bounds = new Rectangle(area.Left, area.Top, Math.Max(40, area.Width - buttons - 8), area.Height);
            int x = area.Right - buttons + 2;
            foreach (GlyphButton b in new[] { _bold, _italic, _underline })
            {
                b.Bounds = new Rectangle(x, area.Top, square, square);
                x += square + 2;
            }
        }

        internal override void ApplyColors() => _size.ApplyColors();
    }

    // A button across the row that asks the panel to do something (open the Properties dialog).
    internal sealed class ActionRow : FieldRow
    {
        private readonly ActionButton _button;

        public ActionRow(CommonPropertiesView view, CommonField spec) : base(view, spec)
        {
            _button = new ActionButton { Name = spec.Action, TabIndex = 0 };
            _button.Click += (sender, e) => View.RequestAction(Spec.Action);
            Controls.Add(_button);
        }

        internal ActionButton Button => _button;

        protected override bool FullWidth => true;

        internal override void Load()
        {
            _button.Text = Label;
            _button.AccessibleName = Label;
        }

        internal override void LayoutParts() => _button.Bounds = EditorArea;
    }

    /// <summary>A button with its caption centred in a field's outline.</summary>
    internal sealed class ActionButton : ChromeButtonBase
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var bounds = new Rectangle(0, 0, Width, Height);
            ChromeDrawing.Field(g, bounds, Focused, Hovered ? ChromePalette.Hover : ChromePalette.Surface);
            using Font font = ChromePalette.FontOf(this, 12);
            ChromeDrawing.Text(g, Text, font, ChromePalette.Text, bounds, StringAlignment.Center);
        }
    }
}
