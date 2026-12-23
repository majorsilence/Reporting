// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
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
using Size = System.Drawing.Size;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>The two views of the properties panel.</summary>
    internal enum PropertiesView
    {
        /// <summary>The selection's most used properties, in sections (<see cref="CommonPropertiesView"/>).</summary>
        Common,
        /// <summary>Every property, in the property grid.</summary>
        All,
    }

    /// <summary>
    /// The properties panel, shared by the designer window and the embeddable designer control: a
    /// header with the selected item's type, name and actions; the item's place in the report and the
    /// Common | All switch; then the selection's properties, as a short sectioned form (Common) or in
    /// the property grid (All). Both views edit the same wrapper of the selection
    /// (<see cref="PropertyTextbox"/>, <see cref="PropertyTable"/>, …), so an edit in either is
    /// checked and recorded for undo the same way.
    /// </summary>
    internal class PropertyCtl : Majorsilence.Forms.UserControl
    {
        // The height of the row under the header (the breadcrumb and the Common | All switch).
        private const int SubHeaderHeight = 40;

        private DesignXmlDraw _Draw;
        private DesignCtl _DesignCtl;

        private readonly HeaderBar _header;
        private readonly SubHeaderBar _subHeader;
        private readonly GlyphButton _moreButton;
        private readonly SegmentedSwitch _viewSwitch;
        private readonly Panel _content;
        private readonly PropertyGrid pgSelected;
        private readonly CommonPropertiesView _common;
        private readonly ToolTip _toolTip = new ToolTip();

        private PropertiesView _view = PropertiesView.Common;
        private bool _commonAvailable;
        private bool _commonStale = true;
        private object _wrapper;
        private IReadOnlyList<object> _singles;
        private int _selectedCount;

        /// <summary>Builds the panel, showing nothing until <see cref="ResetSelection"/>.</summary>
        public PropertyCtl()
        {
            DoubleBuffered = true;
            Name = "PropertyCtl";
            Size = new Size(300, 464);

            _content = new Panel { Name = "content", Dock = DockStyle.Fill, TabIndex = 2 };

            pgSelected = new PropertyGrid { Name = "pgSelected", Dock = DockStyle.Fill, Visible = false };
            _common = new CommonPropertiesView { Name = "commonView", Dock = DockStyle.Fill };
            _common.ValueCommitted += (sender, e) =>
            {
                RefreshHeader();
                PropertyEdited?.Invoke(this, EventArgs.Empty);
            };
            _common.ActionRequested += (sender, action) => RunAction(action);
            _content.Controls.Add(_common);
            _content.Controls.Add(pgSelected);

            _header = new HeaderBar(this) { Name = "header", Dock = DockStyle.Top, Height = PanelPalette.HeaderHeight, TabIndex = 0 };
            _moreButton = new GlyphButton { Name = "more", IconKey = DesignerIcons.PanelMore, TabIndex = 1 };
            _moreButton.AccessibleName = PanelStrings.Get("Panel.More.ToolTip");
            _toolTip.SetToolTip(_moreButton, _moreButton.AccessibleName);
            _moreButton.Click += (sender, e) => ShowMoreMenu();
            _header.Controls.Add(_moreButton);

            _subHeader = new SubHeaderBar(this) { Name = "subHeader", Dock = DockStyle.Top, Height = SubHeaderHeight, TabIndex = 1 };
            _viewSwitch = new SegmentedSwitch
            {
                Name = "viewSwitch",
                Segments = new[] { PanelStrings.Get("Panel.View.Common"), PanelStrings.Get("Panel.View.All") },
                TabIndex = 0,
            };
            _viewSwitch.AccessibleName = PanelStrings.Get("Panel.View.ToolTip");
            _toolTip.SetToolTip(_viewSwitch, _viewSwitch.AccessibleName);
            _viewSwitch.SelectedIndexChanged += (sender, e) => View = _viewSwitch.SelectedIndex == 0 ? PropertiesView.Common : PropertiesView.All;
            _subHeader.Controls.Add(_viewSwitch);

            // docked from the last added: the content fills what the two bars above it leave
            Controls.Add(_content);
            Controls.Add(_subHeader);
            Controls.Add(_header);

            ShowView();
        }

        // ── What the hosts and the shell use ─────────────────────────────────────

        /// <summary>
        /// The commands the "more" menu offers (Copy, Delete): the shell's, so the entries do what
        /// the ribbon's do. Without them the menu has only the panel's own entries.
        /// </summary>
        internal ShellCommandRegistry Commands { get; set; }

        /// <summary>Raised after the Common view changed the report, so the shell can show the change (the ribbon's Bold, the status bar's size).</summary>
        internal event EventHandler PropertyEdited;

        /// <summary>Raised when the view changes between Common and All.</summary>
        internal event EventHandler ViewChanged;

        /// <summary>Raised when the panel's "Hide" entry is chosen and no designer window hides the panel itself.</summary>
        public event EventHandler HidePropertiesClicked = null;

        /// <summary>
        /// The view the user chose. It is kept from one selection to the next; a selection the Common
        /// view has no layout for is shown in All without changing the choice.
        /// </summary>
        internal PropertiesView View
        {
            get => _view;
            set
            {
                if (_view == value)
                    return;
                _view = value;
                _viewSwitch.SelectedIndex = value == PropertiesView.Common ? 0 : 1;
                ShowView();
                ViewChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Whether the Common view is what shows: chosen, and with a layout for the selection.</summary>
        internal bool ShowsCommon => _view == PropertiesView.Common && _commonAvailable;

        /// <summary>The Common view.</summary>
        internal CommonPropertiesView CommonView => _common;

        /// <summary>The All view's property grid.</summary>
        internal PropertyGrid Grid => pgSelected;

        /// <summary>The wrapper of the selection both views edit; null with no report.</summary>
        internal object SelectedObject => _wrapper;

        /// <summary>Clears the panel: no report.</summary>
        internal void Reset()
        {
            _Draw = null;
            _DesignCtl = null;
            Show(null, null, 0);
        }

        /// <summary>Shows the selection of a report's design surface; null for no report.</summary>
        internal void ResetSelection(DesignXmlDraw d, DesignCtl dc)
        {
            _Draw = d;
            _DesignCtl = dc;
            if (_Draw == null)
            {
                Show(null, null, 0);
                return;
            }

            object wrapper = WrapperFor(_Draw, dc);
            IReadOnlyList<object> singles = null;
            int count = _Draw.SelectedCount;
            if (count > 1 && wrapper is PropertyReportItem)
            {
                // each item alone, so the Common view can tell which values they disagree on
                singles = _Draw.SelectedList
                    .Select(n => Activator.CreateInstance(wrapper.GetType(), _Draw, dc, new List<XmlNode> { n }))
                    .ToList();
            }
            Show(wrapper, singles, count);
        }

        // The wrapper the property grid has always been given for a selection.
        private static object WrapperFor(DesignXmlDraw draw, DesignCtl dc)
        {
            if (draw.SelectedCount == 0)
                return new PropertyReport(draw, dc);
            if (!SingleReportItemType(draw))
                return new PropertyReportItem(draw, dc, draw.SelectedList);

            switch (draw.SelectedList[0].Name)
            {
                case "Textbox":
                    return new PropertyTextbox(draw, dc, draw.SelectedList);
                case "Rectangle":
                    return new PropertyRectangle(draw, dc, draw.SelectedList);
                case "Chart":
                    return new PropertyChart(draw, dc, draw.SelectedList);
                case "Image":
                    return new PropertyImage(draw, dc, draw.SelectedList);
                case "List":
                    return new PropertyList(draw, dc, draw.SelectedList);
                case "Table":
                    return new PropertyTable(draw, dc, draw.SelectedList);
                case "Subreport":
                    return new PropertySubreport(draw, dc, draw.SelectedList);
                default:
                    return new PropertyReportItem(draw, dc, draw.SelectedList);
            }
        }

        // Whether all the selected report items are of one type.
        private static bool SingleReportItemType(DesignXmlDraw draw)
        {
            if (draw.SelectedCount == 1)
                return true;
            string t = draw.SelectedList[0].Name;
            if (t == "CustomReportItem")        // when multiple CustomReportItem don't do group change.
                return false;
            for (int i = 1; i < draw.SelectedList.Count; i++)
            {
                if (t != draw.SelectedList[i].Name)
                    return false;
            }
            return true;
        }

        private void Show(object wrapper, IReadOnlyList<object> singles, int count)
        {
            _wrapper = wrapper;
            _singles = singles;
            _selectedCount = count;
            pgSelected.SelectedObject = wrapper;

            _commonAvailable = wrapper != null && CommonLayout.For(wrapper, count) != null;
            _commonStale = true;
            if (_view == PropertiesView.Common)
                BindCommon();
            RefreshHeader();
            ShowView();
        }

        private void BindCommon()
        {
            if (!_commonStale)
                return;
            _common.Bind(_wrapper, _singles, _selectedCount);
            _commonStale = false;
        }

        // One view shows: Common when chosen and it has a layout for the selection, else the grid.
        private void ShowView()
        {
            if (ShowsCommon)
                BindCommon();
            bool common = ShowsCommon;
            _common.Visible = common;
            pgSelected.Visible = !common;
            // the switch says what was chosen; it is dimmed when the selection can only be shown in All
            _viewSwitch.SelectedIndex = _view == PropertiesView.Common ? 0 : 1;
            _viewSwitch.Enabled = _wrapper != null && _commonAvailable;
        }

        // ── The header ───────────────────────────────────────────────────────────

        /// <summary>The icon key of the selection's type (see <see cref="DesignerIcons"/>); null with no report.</summary>
        internal string HeaderIconKey { get; private set; }

        /// <summary>The selection's type as the header names it ("Text box", "Report"); empty with no report.</summary>
        internal string HeaderType { get; private set; } = "";

        /// <summary>The selection's name as the header shows it (the item's name, or how many are selected).</summary>
        internal string HeaderName { get; private set; } = "";

        /// <summary>Where the selected item is in the report, outermost first ("SalesTable", "Detail"); empty when there is nothing to show.</summary>
        internal IReadOnlyList<string> Breadcrumb => _crumbs.Select(c => c.Text).ToList();

        // A step of the breadcrumb: its text, and the report item it selects when clicked (null for a
        // part of a table that cannot be selected, such as its detail rows).
        private readonly List<(string Text, XmlNode Node)> _crumbs = new List<(string, XmlNode)>();

        private void RefreshHeader()
        {
            _crumbs.Clear();
            if (_Draw == null || _wrapper == null)
            {
                HeaderIconKey = null;
                HeaderType = "";
                HeaderName = "";
            }
            else if (_Draw.SelectedCount == 0)
            {
                HeaderIconKey = DesignerIcons.PanelReport;
                HeaderType = PanelStrings.Get("Panel.Type.Report");
                HeaderName = "";
            }
            else
            {
                List<XmlNode> nodes = _Draw.SelectedList;
                bool oneType = nodes.All(n => n.Name == nodes[0].Name);
                string type = nodes[0].Name;
                HeaderIconKey = oneType ? DesignerIcons.PanelItemPrefix + type : DesignerIcons.PanelSelection;
                if (DesignerIcons.LucideName(HeaderIconKey) == null)
                    HeaderIconKey = DesignerIcons.PanelSelection;
                HeaderType = oneType ? TypeName(type) : PanelStrings.Get("Panel.Type.Selection");
                if (nodes.Count > 1)
                    HeaderName = string.Format(PanelStrings.Get("Panel.Selected.Count"), nodes.Count);
                else
                {
                    XmlAttribute name = nodes[0].Attributes?["Name"];
                    HeaderName = name == null ? PanelStrings.Get("Panel.Unnamed") : name.Value;
                    BuildBreadcrumb(nodes[0]);
                }
            }
            _header.AccessibleName = (HeaderType + " " + HeaderName).Trim();
            _header.Invalidate();
            _subHeader.Invalidate();
        }

        // The name of a report item's type, as the panel's strings have it; the element's name otherwise.
        private static string TypeName(string element)
        {
            string key = "Panel.Type." + element.Replace("fyi:", "");
            string text = PanelStrings.Get(key);
            return text == key ? element.Replace("fyi:", "") : text;
        }

        // The report items and table parts an item is inside, outermost first, under the band (Body,
        // page header or footer), which is shown alone when the item is straight in it.
        private void BuildBreadcrumb(XmlNode node)
        {
            var steps = new List<(string, XmlNode)>();
            string band = null;
            for (XmlNode p = node.ParentNode; p != null && p.NodeType == XmlNodeType.Element; p = p.ParentNode)
            {
                switch (p.Name)
                {
                    case "Body":
                        band = PanelStrings.Get("Panel.Part.Body");
                        break;
                    case "PageHeader":
                        band = PanelStrings.Get("Panel.Part.PageHeader");
                        break;
                    case "PageFooter":
                        band = PanelStrings.Get("Panel.Part.PageFooter");
                        break;
                    case "Table":
                    case "fyi:Grid":
                    case "List":
                    case "Rectangle":
                    case "Matrix":
                    case "Chart":
                        steps.Insert(0, (p.Attributes?["Name"]?.Value ?? TypeName(p.Name), p));
                        break;
                    case "Header":
                    case "Footer":
                    case "Details":
                        if (p.ParentNode != null && (p.ParentNode.Name == "Table" || p.ParentNode.Name == "fyi:Grid" || p.ParentNode.Name == "TableGroup"))
                            steps.Insert(0, (PanelStrings.Get("Panel.Part." + p.Name) + RowNumber(node, p), null));
                        break;
                    case "TableGroup":
                        string group = _Draw.GetNamedChildNode(p, "Grouping")?.Attributes?["Name"]?.Value;
                        steps.Insert(0, (string.Format(PanelStrings.Get("Panel.Part.Group"), group ?? ""), null));
                        break;
                }
                if (band != null)
                    break;
            }
            if (steps.Count == 0 && band != null)
                steps.Add((band, null));
            _crumbs.AddRange(steps);
        }

        // " (2)" for an item in the second row of a table part with several rows; nothing for the first.
        private static string RowNumber(XmlNode item, XmlNode part)
        {
            XmlNode row = item;
            while (row != null && row.Name != "TableRow")
                row = row.ParentNode;
            if (row?.ParentNode == null || row.ParentNode.ParentNode != part)
                return "";
            int n = 1;
            foreach (XmlNode sibling in row.ParentNode.ChildNodes)
            {
                if (sibling == row)
                    break;
                if (sibling.NodeType == XmlNodeType.Element)
                    n++;
            }
            return n > 1 ? " (" + n + ")" : "";
        }

        /// <summary>Selects a report item, as choosing its name in the panel's list does.</summary>
        internal void SelectItem(XmlNode node)
        {
            if (_DesignCtl == null || _Draw == null)
                return;
            if (node == null)
            {
                if (_Draw.SelectedCount != 0)
                    _DesignCtl.SetSelection(null);
                return;
            }
            if (_Draw.SelectedCount == 1 && _Draw.SelectedList[0] == node)
                return;
            _DesignCtl.SetSelection(node);
        }

        // The list under the item's name: the report, then every named report item (what the item
        // selector above the grid offered).
        private void ShowItemList(Control under, Point at)
        {
            if (_Draw == null)
                return;
            var menu = new ContextMenuStrip();
            var report = new ToolStripMenuItem(PanelStrings.Get("Panel.Type.Report")) { Checked = _Draw.SelectedCount == 0 };
            report.Click += (sender, e) => SelectItem(null);
            menu.Items.Add(report);
            ICollection names = _Draw.ReportNames?.ReportItemNames;
            if (names != null && names.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                foreach (object o in names)
                {
                    string name = o as string;
                    if (name == null)
                        continue;
                    var entry = new ToolStripMenuItem(name) { Checked = _Draw.SelectedCount == 1 && HeaderName == name };
                    entry.Click += (sender, e) => SelectItem(_Draw.ReportNames.GetRINodeFromName(name));
                    menu.Items.Add(entry);
                }
            }
            menu.Show(under, at);
        }

        // ── The "more" menu ──────────────────────────────────────────────────────

        /// <summary>
        /// The entries of the "more" menu, built as it opens: the item's full Properties dialog, the
        /// shell's Copy and Delete, and hiding the panel.
        /// </summary>
        internal ContextMenuStrip BuildMoreMenu()
        {
            var menu = new ContextMenuStrip();
            using (ChromePalette.Enter(this))
            {
                Color ink = ChromePalette.Text;
                var properties = new ToolStripMenuItem(PanelStrings.Get("Panel.More.Properties"))
                {
                    Name = CommonLayout.ActionPropertiesDialog,
                    Image = PanelPalette.Icon(this, DesignerIcons.PanelPropertiesDialog, ink),
                    Enabled = _DesignCtl != null,
                };
                properties.Click += (sender, e) => RunAction(CommonLayout.ActionPropertiesDialog);
                menu.Items.Add(properties);

                if (Commands != null)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    foreach (string id in new[] { DesignerCommandIds.EditCopy, DesignerCommandIds.EditDelete })
                    {
                        if (!Commands.TryGet(id, out ShellCommand command))
                            continue;
                        var entry = new ToolStripMenuItem(PanelStrings.Get("Command." + id))
                        {
                            Name = id,
                            Image = PanelPalette.Icon(this, id, ink),
                            Enabled = _Draw != null && _Draw.SelectedCount > 0 && command.CanExecute,
                        };
                        entry.Click += (sender, e) => command.Execute();
                        menu.Items.Add(entry);
                    }
                }

                menu.Items.Add(new ToolStripSeparator());
                var hide = new ToolStripMenuItem(PanelStrings.Get("Panel.More.Hide"))
                {
                    Name = "Hide",
                    Image = PanelPalette.Icon(this, DesignerCommandIds.ViewPropertiesWindow, ink),
                };
                hide.Click += (sender, e) => HidePanel();
                menu.Items.Add(hide);
            }
            return menu;
        }

        private void ShowMoreMenu()
        {
            ContextMenuStrip menu = BuildMoreMenu();
            menu.Show(_moreButton, new Point(_moreButton.Width - 200 < 0 ? 0 : _moreButton.Width - 200, _moreButton.Height));
        }

        // The panel asks to be hidden: the designer window hides its own; anywhere else (the
        // embeddable control) there is no host and the owner listens for HidePropertiesClicked.
        private void HidePanel()
        {
            IDesignerHost rd = DesignerHostFinder.HostOf(this);
            if (rd == null)
            {
                HidePropertiesClicked?.Invoke(this, EventArgs.Empty);
                return;
            }
            rd.ShowProperties(false);
        }

        // An action of the Common view or of the "more" menu.
        private async void RunAction(string action)
        {
            if (action == CommonLayout.ActionPropertiesDialog && _DesignCtl != null)
            {
                // the dialog the design surface's context menu and a double click open
                await _DesignCtl.ShowPropertiesAsync();
                ResetSelection(_Draw, _DesignCtl);
            }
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

        // The containers take the theme's background (the grid and the Common view do it themselves).
        private void ApplyColors()
        {
            using (ChromePalette.Enter(this))
            {
                BackColor = ChromePalette.Surface;
                _content.BackColor = ChromePalette.Surface;
            }
            _common.ApplyColors();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _toolTip.Dispose();
            base.Dispose(disposing);
        }

        // ── The two bars at the top ──────────────────────────────────────────────

        // The header: the type's picture, the type, the name (which opens the list of items), and the
        // "more" button at the right.
        private sealed class HeaderBar : Control
        {
            private readonly PropertyCtl _owner;
            private Rectangle _nameBounds;

            public HeaderBar(PropertyCtl owner)
            {
                _owner = owner;
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
                DoubleBuffered = true;
            }

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                // (the button is made after the bar, which is sized as it is made)
                _owner._moreButton?.SetBounds(Width - 6 - 28, (Height - 28) / 2, 28, 28);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                using (var line = new Pen(ChromePalette.Border))
                    g.DrawLine(line, 0, Height - 1, Width, Height - 1);
                if (_owner.HeaderIconKey == null)
                {
                    _nameBounds = Rectangle.Empty;
                    return;
                }

                int x = PanelPalette.Inset;
                ChromeDrawing.Icon(g, PanelPalette.Icon(this, _owner.HeaderIconKey, ChromePalette.Text), new Rectangle(x, 0, PanelPalette.IconSize, Height));
                x += PanelPalette.IconSize + 8;

                int limit = (_owner._moreButton?.Left ?? Width) - 6;
                using Font typeFont = ChromePalette.FontOf(this, 13, FontStyle.Bold);
                int typeWidth = (int)Math.Ceiling(g.MeasureString(_owner.HeaderType, typeFont).Width);
                ChromeDrawing.Text(g, _owner.HeaderType, typeFont, ChromePalette.Text, new Rectangle(x, 0, Math.Min(typeWidth + 2, Math.Max(0, limit - x)), Height));
                x += typeWidth + 8;

                using Font nameFont = ChromePalette.MonospaceFont(12);
                int nameWidth = Math.Max(0, Math.Min((int)Math.Ceiling(g.MeasureString(_owner.HeaderName, nameFont).Width) + 2, limit - x - 18));
                ChromeDrawing.Text(g, _owner.HeaderName, nameFont, ChromePalette.SecondaryText, new Rectangle(x, 0, nameWidth, Height));
                // the arrow says the name opens the list of the report's items
                var arrow = new Rectangle(x + nameWidth, 0, 14, Height);
                if (arrow.Right <= limit)
                    ChromeDrawing.Chevron(g, arrow, true, ChromePalette.SecondaryText, 7);
                _nameBounds = new Rectangle(x, 0, Math.Max(0, Math.Min(arrow.Right, limit) - x), Height);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button == MouseButtons.Left && _nameBounds.Contains(e.X, e.Y))
                    _owner.ShowItemList(this, new Point(_nameBounds.Left, Height));
            }
        }

        // Under the header: where the item is (each report item in it selects that item) and the
        // Common | All switch.
        private sealed class SubHeaderBar : Control
        {
            private readonly PropertyCtl _owner;
            private readonly List<(Rectangle Bounds, XmlNode Node)> _hits = new List<(Rectangle, XmlNode)>();

            public SubHeaderBar(PropertyCtl owner)
            {
                _owner = owner;
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
                DoubleBuffered = true;
            }

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                if (_owner._viewSwitch == null)
                    return;     // the switch is made after the bar, which is sized as it is made
                int width = Math.Max(110, _owner._viewSwitch.PreferredWidth());
                _owner._viewSwitch.Bounds = new Rectangle(Width - PanelPalette.Inset - width, 8, width, 26);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                _hits.Clear();
                if (_owner._crumbs.Count == 0)
                    return;

                using Font font = ChromePalette.FontOf(this, 11);
                int x = PanelPalette.Inset;
                int limit = _owner._viewSwitch.Left - 8;
                var band = new Rectangle(0, 8, 0, 26);
                for (int i = 0; i < _owner._crumbs.Count && x < limit; i++)
                {
                    if (i > 0)
                    {
                        ChromeDrawing.Text(g, "›", font, ChromePalette.SecondaryText, new Rectangle(x, band.Y, 10, band.Height));
                        x += 12;
                    }
                    (string text, XmlNode node) = _owner._crumbs[i];
                    int width = Math.Min((int)Math.Ceiling(g.MeasureString(text, font).Width) + 2, limit - x);
                    var bounds = new Rectangle(x, band.Y, Math.Max(0, width), band.Height);
                    ChromeDrawing.Text(g, text, font, ChromePalette.SecondaryText, bounds);
                    if (node != null)
                        _hits.Add((bounds, node));
                    x += width + 2;
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                foreach ((Rectangle bounds, XmlNode node) in _hits)
                {
                    if (e.Button == MouseButtons.Left && bounds.Contains(e.X, e.Y))
                    {
                        _owner.SelectItem(node);
                        return;
                    }
                }
            }
        }
    }
}
