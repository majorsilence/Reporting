// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using Font = Majorsilence.Forms.Drawing.Font;
using FontFamily = Majorsilence.Forms.Drawing.FontFamily;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Drawing.Size;
using Units = Majorsilence.Reporting.RdlDesign.MeasureUnits;

namespace Majorsilence.Reporting.RdlDesign
{
    // The building of the chrome: what is where. Everything here that runs something is bound to a
    // command; the font, size, colour and zoom boxes set a value rather than run an action and have
    // handlers of their own (DesignerChrome.Editing.cs).
    internal sealed partial class DesignerChrome
    {
        private const int ExpressionRowHeight = 28;

        private Button quickSaveButton;
        private Button quickUndoButton;
        private Button quickRedoButton;

        private ToolStripMenuItem exportMenu;
        private ToolStripMenuItem recentFilesMenu;
        private ToolStripMenuItem aboutMenuItem;
        private ToolStripDropDownButton insertMoreDropDown;
        private RibbonItemGroup insertTabGroup;
        private ToolStripDropDownButton dataSetsDropDown;
        private ToolStripMenuItem dataSetsNewEntry;
        private ToolStripButton desktopServerButton;
        private ToolStripComboBox fontToolStripComboBox1;
        private ToolStripComboBox fontSizeToolStripComboBox1;
        private ToolStripComboBox zoomToolStripComboBox1;
        private ColorPicker foreColorPicker1;
        private ColorPicker backColorPicker1;

        private Panel expressionRow;
        private Label fxLabel;
        private TextBox ctlEditTextbox;

        private StatusStrip statusStrip1;
        private ToolStripStatusLabel statusSelected;
        private ToolStripStatusLabel toolStripStatusLabel2;
        private ToolStripStatusLabel statusPosition;
        private ToolStripStatusLabel statusProblems;
        private ToolStripStatusLabel statusSpring;
        private ToolStripDropDownButton statusUnits;
        private ToolStripUserZoomControl zoomControl;

        // What the last Validate RDL run on the active report found; null when it has not been run.
        private int? _validationProblems;

        /// <summary>The row below the ribbon where the selected textbox's expression is edited.</summary>
        internal Panel ExpressionRow => expressionRow;

        /// <summary>The status bar.</summary>
        internal StatusStrip StatusBar => statusStrip1;

        /// <summary>The Save button of the document row; null when Save is not a command of this designer.</summary>
        internal Button QuickSaveButton => quickSaveButton;

        /// <summary>File, About in the File menu; null when the designer has no such command.</summary>
        internal ToolStripMenuItem AboutMenuItem => aboutMenuItem;

        /// <summary>The File menu's list of recently opened reports; null when the designer keeps none.</summary>
        internal ToolStripMenuItem RecentFilesMenu => recentFilesMenu;

        // ── Building ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds the document row, the ribbon, the expression row and the status bar. The owner adds
        /// the first three to its controls, top to bottom, and the status bar at the bottom.
        /// </summary>
        /// <param name="statusBar">
        /// A status bar holding labels named statusSelected, toolStripStatusLabel2 and statusPosition,
        /// which the chrome adds its own items to; null to have one made.
        /// </param>
        internal void Build(StatusStrip statusBar)
        {
            BuildDocumentRow();
            BuildRibbon();
            BuildExpressionRow();
            BuildStatusBar(statusBar);

            ApplyFieldColors();
            FillValueLists();
            SyncRibbonState();
            ConnectPropertiesPanel();
        }

        // ── Document row ─────────────────────────────────────────────────────────

        private void BuildDocumentRow()
        {
            documentRow = new Panel { Name = "documentRow", Dock = DockStyle.Top, Height = _options.DocumentRowHeight, TabIndex = 28 };
            mainTC = _options.DocumentTabs;

            quickSaveButton = QuickButton(Ids.FileSave);
            quickUndoButton = QuickButton(Ids.EditUndo);
            quickRedoButton = QuickButton(Ids.EditRedo);
            // the tip names what would be undone, which changes with every edit: looked up as the pointer arrives
            if (quickUndoButton != null)
                quickUndoButton.MouseEnter += (sender, e) => UpdateUndoToolTip();

            // "+" stands after the tabs of the open reports; with one report there are neither
            if (mainTC != null)
                newReportButton = QuickButton(Ids.FileNew, DesignerIcons.NewReportTab);
            themeButton = QuickButton(Ids.ViewToggleTheme);

            foreach (Button button in new[] { newReportButton, quickSaveButton, quickUndoButton, quickRedoButton, themeButton })
            {
                if (button != null)
                    documentRow.Controls.Add(button);
            }

            if (mainTC != null)
            {
                UseDocumentTabs(mainTC);
                documentRow.Controls.Add(mainTC);
            }

            // The row places its own children: "+" follows the last tab, wherever that is.
            documentRow.SizeChanged += (sender, e) => LayoutDocumentRow();
            LayoutDocumentRow();
        }

        // Save, Undo and Redo, before the tabs.
        private protected override IEnumerable<Button> LeadingButtons => new[] { quickSaveButton, quickUndoButton, quickRedoButton };

        // The Undo button names what it would undo, as the Edit menu's Undo entry did when it opened.
        private void UpdateUndoToolTip()
        {
            if (quickUndoButton == null)
                return;

            RdlEditPreview editor = EditableEditor;
            string tip = editor == null || editor.DesignTab == DesignTabs.Edit
                ? Strings.RdlDesigner_menuEdit_Popup_Undo
                : Strings.RdlDesigner_menuEdit_Popup_Undo + " " + editor.UndoDescription;
            string keys = ShortcutText(_commands[Ids.EditUndo]);
            _shellToolTip.SetToolTip(quickUndoButton, tip.Trim() + " (" + keys + ")");
        }

        // ── Ribbon ───────────────────────────────────────────────────────────────

        private void BuildRibbon()
        {
            ribbon = new Ribbon { Name = "ribbon", Dock = DockStyle.Top, Height = RibbonHeight, TabIndex = 29 };

            BuildFileMenu();
            BuildTab("Ribbon.Tab.Home", BuildHomeTab);
            BuildTab("Ribbon.Tab.Insert", BuildInsertTab);
            BuildTab("Ribbon.Tab.Layout", BuildLayoutTab);
            BuildTab("Ribbon.Tab.Data", BuildDataTab);
            BuildTab("Ribbon.Tab.View", BuildViewTab);

            // a tab that comes into view shows the commands as they stand now
            ribbon.SelectedTabPageIndexChanged += (sender, e) => SyncViewCommands();
        }

        // The File menu, as far as the designer has its commands: a designer that cannot close a
        // report or keep a list of recent ones has no entry for either, and no separator is left
        // doubled, first or last.
        private void BuildFileMenu()
        {
            ToolStripDropDownButton file = ribbon.ApplicationButton;
            file.Text = ShellText("Ribbon.File");

            var groups = new List<ToolStripItem[]>
            {
                Entries(file, Ids.FileNew, Ids.FileOpen, Ids.FileClose, Ids.WindowCloseAll),
                Entries(file, Ids.FileSave, Ids.FileSaveAs),
                Entries(file, Ids.FilePrint),
            };

            string[] exports =
            {
                Ids.FileExportPdf, Ids.FileExportPdfOldStyle, Ids.FileExportTif, Ids.FileExportSvg,
                Ids.FileExportCsv, Ids.FileExportExcel, Ids.FileExportExcel2007, Ids.FileExportWord,
                Ids.FileExportRtf, Ids.FileExportPptx, Ids.FileExportXml, Ids.FileExportHtml,
                Ids.FileExportMhtml,
            };
            string firstExport = exports.FirstOrDefault(Has);
            if (firstExport != null)
            {
                exportMenu = SubMenu("Ribbon.Menu.Export", file, exports);
                groups[groups.Count - 1] = groups[groups.Count - 1].Append(exportMenu).ToArray();
            }

            if (_options.HasRecentFiles != null)
            {
                recentFilesMenu = new ToolStripMenuItem(ShellText("Ribbon.Menu.RecentFiles")) { Name = "Ribbon.Menu.RecentFiles" };
                UseIcon(recentFilesMenu, recentFilesMenu.Name);
                groups.Add(new ToolStripItem[] { recentFilesMenu });
            }

            groups.Add(Entries(file, Ids.ToolsOptions));
            ToolStripItem[] help = Entries(file, Ids.HelpHelp, Ids.HelpSupport, Ids.HelpAbout);
            aboutMenuItem = help.OfType<ToolStripMenuItem>().FirstOrDefault(e => e.Name == Ids.HelpAbout);
            groups.Add(help);
            groups.Add(Entries(file, Ids.FileExit));

            foreach (ToolStripItem[] group in groups.Where(g => g.Length > 0))
            {
                if (file.DropDownItems.Count > 0)
                    file.DropDownItems.Add(new ToolStripSeparator());
                foreach (ToolStripItem item in group)
                    file.DropDownItems.Add(item);
            }
            file.Visible = file.DropDownItems.Count > 0;

            file.DropDownOpening += (sender, e) =>
            {
                // Export is enabled with its formats, Recent Files when there are some
                if (exportMenu != null)
                    exportMenu.Enabled = _commands[firstExport].CanExecute;
                if (recentFilesMenu != null)
                    recentFilesMenu.Enabled = _options.HasRecentFiles();
            };
        }

        private void BuildHomeTab(RibbonTabPage page)
        {
            RibbonItemGroup group = page.Groups.Add(ShellText("Ribbon.Group.Clipboard"));
            AddLarge(group, LargeButton(Ids.EditPaste));
            RibbonItemStack stack = Stack(group);
            AddRow(stack, SmallButton(Ids.EditCut), SmallButton(Ids.EditCopy));
            AddRow(stack, SmallButton(Ids.EditDelete), SmallButton(Ids.EditSelectAll));

            group = page.Groups.Add(ShellText("Ribbon.Group.Font"));
            fontToolStripComboBox1 = HostedCombo("fontToolStripComboBox1", 150, "Shell.Font.ToolTip", FontChanged);
            fontSizeToolStripComboBox1 = HostedCombo("fontSizeToolStripComboBox1", 58, "Shell.FontSize.ToolTip", FontSizeChanged);
            foreColorPicker1 = new ColorPicker { Name = "foreColorPicker1" };
            foreColorPicker1.SelectedValueChanged += ForeColorChanged;
            foreColorPicker1.Validated += ForeColorChanged;
            backColorPicker1 = new ColorPicker { Name = "backColorPicker1" };
            backColorPicker1.SelectedValueChanged += BackColorChanged;
            backColorPicker1.Validated += BackColorChanged;
            stack = Stack(group);
            AddRow(stack, fontToolStripComboBox1, fontSizeToolStripComboBox1);
            AddRow(stack,
                SmallButton(Ids.FormatBold, pictureOnly: true),
                SmallButton(Ids.FormatItalic, pictureOnly: true),
                SmallButton(Ids.FormatUnderline, pictureOnly: true),
                Hosted(foreColorPicker1, 68, "Shell.ForeColor.ToolTip"),
                Hosted(backColorPicker1, 68, "Shell.BackColor.ToolTip"));

            group = page.Groups.Add(ShellText("Ribbon.Group.Alignment"));
            stack = Stack(group);
            AddRow(stack,
                SmallButton(Ids.FormatTextAlignLeft, pictureOnly: true),
                SmallButton(Ids.FormatTextAlignCenter, pictureOnly: true),
                SmallButton(Ids.FormatTextAlignRight, pictureOnly: true));
            AddRow(stack, PaddingDropDown());

            group = page.Groups.Add(ShellText("Ribbon.Tab.Insert"));
            AddLarge(group, LargeButton(Ids.InsertTextbox), LargeButton(Ids.InsertTable), LargeButton(Ids.InsertChart), LargeButton(Ids.InsertImage));
            string[] more = { Ids.InsertMatrix, Ids.InsertList, Ids.InsertLine, Ids.InsertRectangle, Ids.InsertSubreport, Ids.InsertGrid };
            if (more.Any(Has))
            {
                insertMoreDropDown = DropDown("Ribbon.Menu.More", more.First(Has), LargeIconSize);
                AddEntries(insertMoreDropDown, insertMoreDropDown, more);
                group.Items.Add(insertMoreDropDown);
            }

            group = page.Groups.Add(ShellText("Ribbon.Group.Arrange"));
            ToolStripDropDownButton align = DropDownOf("Ribbon.Group.Align",
                Ids.FormatAlignLefts, Ids.FormatAlignCenters, Ids.FormatAlignRights, Ids.FormatAlignTops, Ids.FormatAlignMiddles, Ids.FormatAlignBottoms);
            ToolStripDropDownButton sameSize = DropDownOf("Ribbon.Menu.SameSize", Ids.FormatSizeWidth, Ids.FormatSizeHeight, Ids.FormatSizeBoth);
            ToolStripDropDownButton spacing = null;
            if (Has(Ids.FormatHorizontalSpacingMakeEqual))
            {
                spacing = DropDown("Ribbon.Menu.Spacing", Ids.FormatHorizontalSpacingMakeEqual);
                spacing.DropDownItems.Add(SubMenu("Ribbon.Group.HorizontalSpacing", spacing,
                    Ids.FormatHorizontalSpacingMakeEqual, Ids.FormatHorizontalSpacingIncrease, Ids.FormatHorizontalSpacingDecrease, Ids.FormatHorizontalSpacingZero));
                spacing.DropDownItems.Add(SubMenu("Ribbon.Group.VerticalSpacing", spacing,
                    Ids.FormatVerticalSpacingMakeEqual, Ids.FormatVerticalSpacingIncrease, Ids.FormatVerticalSpacingDecrease, Ids.FormatVerticalSpacingZero));
            }
            ToolStripDropDownButton center = DropDownOf("Ribbon.Group.Center", Ids.FormatCenterHorizontally, Ids.FormatCenterVertically, Ids.FormatCenterBoth);
            stack = Stack(group);
            AddRow(stack, align, sameSize);
            AddRow(stack, spacing, center);

            group = page.Groups.Add(ShellText("Ribbon.Group.Editing"));
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.EditFind), SmallButton(Ids.EditFindNext), SmallButton(Ids.EditGoTo));
            AddRow(stack, SmallButton(Ids.EditReplace), SmallButton(Ids.EditFormatXml));

            group = page.Groups.Add(ShellText("Ribbon.Tab.View"));
            AddLarge(group, LargeButton(Ids.ViewDesigner), LargeButton(Ids.ViewRdlText), LargeButton(Ids.ViewPreview));
        }

        // The twelve padding commands, a submenu per side.
        private ToolStripDropDownButton PaddingDropDown()
        {
            if (!Has(Ids.FormatPaddingLeftIncrease))
                return null;
            ToolStripDropDownButton padding = DropDown("Ribbon.Group.Padding", Ids.FormatPaddingLeftIncrease);
            padding.DropDownItems.Add(SubMenu("Ribbon.Menu.PaddingLeft", padding,
                Ids.FormatPaddingLeftIncrease, Ids.FormatPaddingLeftDecrease, Ids.FormatPaddingLeftZero));
            padding.DropDownItems.Add(SubMenu("Ribbon.Menu.PaddingRight", padding,
                Ids.FormatPaddingRightIncrease, Ids.FormatPaddingRightDecrease, Ids.FormatPaddingRightZero));
            padding.DropDownItems.Add(SubMenu("Ribbon.Menu.PaddingTop", padding,
                Ids.FormatPaddingTopIncrease, Ids.FormatPaddingTopDecrease, Ids.FormatPaddingTopZero));
            padding.DropDownItems.Add(SubMenu("Ribbon.Menu.PaddingBottom", padding,
                Ids.FormatPaddingBottomIncrease, Ids.FormatPaddingBottomDecrease, Ids.FormatPaddingBottomZero));
            return padding;
        }

        private void BuildInsertTab(RibbonTabPage page)
        {
            insertTabGroup = page.Groups.Add(ShellText("Ribbon.Tab.Insert"));
            foreach (string id in new[]
            {
                Ids.InsertTextbox, Ids.InsertTable, Ids.InsertMatrix, Ids.InsertList, Ids.InsertChart,
                Ids.InsertImage, Ids.InsertSubreport, Ids.InsertRectangle, Ids.InsertLine, Ids.InsertGrid,
            })
                AddLarge(insertTabGroup, LargeButton(id));
        }

        private void BuildLayoutTab(RibbonTabPage page)
        {
            RibbonItemGroup group = page.Groups.Add(ShellText("Ribbon.Group.Align"));
            RibbonItemStack stack = Stack(group);
            AddRow(stack, SmallButton(Ids.FormatAlignLefts), SmallButton(Ids.FormatAlignCenters), SmallButton(Ids.FormatAlignRights));
            AddRow(stack, SmallButton(Ids.FormatAlignTops), SmallButton(Ids.FormatAlignMiddles), SmallButton(Ids.FormatAlignBottoms));

            group = page.Groups.Add(ShellText("Ribbon.Group.Size"));
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.FormatSizeWidth), SmallButton(Ids.FormatSizeHeight));
            AddRow(stack, SmallButton(Ids.FormatSizeBoth));

            group = page.Groups.Add(ShellText("Ribbon.Group.HorizontalSpacing"));
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.FormatHorizontalSpacingMakeEqual), SmallButton(Ids.FormatHorizontalSpacingZero));
            AddRow(stack, SmallButton(Ids.FormatHorizontalSpacingIncrease), SmallButton(Ids.FormatHorizontalSpacingDecrease));

            group = page.Groups.Add(ShellText("Ribbon.Group.VerticalSpacing"));
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.FormatVerticalSpacingMakeEqual), SmallButton(Ids.FormatVerticalSpacingZero));
            AddRow(stack, SmallButton(Ids.FormatVerticalSpacingIncrease), SmallButton(Ids.FormatVerticalSpacingDecrease));

            group = page.Groups.Add(ShellText("Ribbon.Group.Padding"));
            stack = Stack(group);
            AddRow(stack,
                DropDownOf("Ribbon.Menu.PaddingLeft", Ids.FormatPaddingLeftIncrease, Ids.FormatPaddingLeftDecrease, Ids.FormatPaddingLeftZero),
                DropDownOf("Ribbon.Menu.PaddingRight", Ids.FormatPaddingRightIncrease, Ids.FormatPaddingRightDecrease, Ids.FormatPaddingRightZero));
            AddRow(stack,
                DropDownOf("Ribbon.Menu.PaddingTop", Ids.FormatPaddingTopIncrease, Ids.FormatPaddingTopDecrease, Ids.FormatPaddingTopZero),
                DropDownOf("Ribbon.Menu.PaddingBottom", Ids.FormatPaddingBottomIncrease, Ids.FormatPaddingBottomDecrease, Ids.FormatPaddingBottomZero));

            group = page.Groups.Add(ShellText("Ribbon.Group.Center"));
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.FormatCenterHorizontally), SmallButton(Ids.FormatCenterVertically));
            AddRow(stack, SmallButton(Ids.FormatCenterBoth));

            group = page.Groups.Add(ShellText("Ribbon.Group.Grid"));
            AddLarge(group, LargeButton(Ids.ViewAlignmentGrid));
        }

        private void BuildDataTab(RibbonTabPage page)
        {
            RibbonItemGroup group = page.Groups.Add(ShellText("Ribbon.Tab.Data"));
            if (Has(Ids.DataDataSetsNew))
            {
                dataSetsDropDown = DropDown("Ribbon.Menu.DataSets", Ids.DataDataSetsNew);
                dataSetsNewEntry = MenuEntry(Ids.DataDataSetsNew, dataSetsDropDown);
                // the command is "new data set"; in the list it reads as the list's first entry, "New"
                dataSetsNewEntry.Text = WithoutEllipsis(Strings.RdlDesigner_menuData_Popup_New);
                dataSetsDropDown.DropDownItems.Add(dataSetsNewEntry);
                dataSetsDropDown.DropDownOpening += (sender, e) => RebuildDataSetsMenu();
            }
            RibbonItemStack stack = Stack(group);
            AddRow(stack, SmallButton(Ids.DataDataSources), dataSetsDropDown);
            if (!OperatingSystem.IsBrowser())       // it writes an encrypted file, which a browser cannot
                AddRow(stack, SmallButton(Ids.DataCreateSharedDataSource));

            group = page.Groups.Add(ShellText("Ribbon.Group.Report"));
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.DataEmbeddedImages), SmallButton(Ids.DataReportCode));
            AddRow(stack, SmallButton(Ids.DataModulesClasses));
        }

        private void BuildViewTab(RibbonTabPage page)
        {
            RibbonItemGroup group = page.Groups.Add(ShellText("Ribbon.Tab.View"));
            AddLarge(group, LargeButton(Ids.ViewDesigner), LargeButton(Ids.ViewRdlText), LargeButton(Ids.ViewPreview));
            RibbonItemStack stack = Stack(group);
            AddRow(stack, SmallButton(Ids.ViewShowReportInBrowser));

            group = page.Groups.Add(ShellText("Ribbon.Group.Show"));
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.ViewPropertiesWindow), SmallButton(Ids.ViewShowExpressions));
            AddRow(stack, SmallButton(Ids.ViewSelectTool));

            group = page.Groups.Add(ShellText("Ribbon.Group.Zoom"));
            zoomToolStripComboBox1 = HostedCombo("zoomToolStripComboBox1", 96, "Shell.Zoom.ToolTip", ZoomChanged);
            stack = Stack(group);
            AddRow(stack, zoomToolStripComboBox1);

            group = page.Groups.Add(ShellText("Ribbon.Group.Tools"));
            desktopServerButton = SmallButton(Ids.ToolsDesktopServer);
            stack = Stack(group);
            AddRow(stack, SmallButton(Ids.ToolsValidateRdl));
            AddRow(stack, desktopServerButton);
        }

        private static string WithoutEllipsis(string text)
        {
            return text.EndsWith("...", StringComparison.Ordinal) ? text.Substring(0, text.Length - 3).TrimEnd() : text;
        }

        // The fonts, font sizes and zoom levels the boxes of the ribbon offer.
        private void FillValueLists()
        {
            foreach (FontFamily family in FontFamily.Families)
                fontToolStripComboBox1.Items.Add(family.Name);

            fontSizeToolStripComboBox1.Items.AddRange(StaticLists.FontSizeList);
            zoomToolStripComboBox1.Items.AddRange(StaticLists.ZoomList);
        }

        // ── What changes while the designer runs ─────────────────────────────────

        /// <summary>
        /// Brings up to date what the ribbon, the document row and the status bar show beyond the
        /// commands' own enabled and checked state. Runs whenever those are refreshed.
        /// </summary>
        internal void SyncRibbonState()
        {
            if (ribbon == null || statusUnits == null)
                return;     // still being built

            SyncDropDowns();

            SyncDesktopServerText();
            UpdateUndoToolTip();
            SyncUnits();
            SyncProblems();
            ribbon.Invalidate();
        }

        // The button reads Start Desktop or Stop Desktop, as the Tools menu's entry did when it opened.
        private void SyncDesktopServerText()
        {
            if (desktopServerButton == null || _options.DesktopServerText == null)
                return;

            string text = _options.DesktopServerText();
            if (desktopServerButton.Text == text)
                return;
            desktopServerButton.Text = text;
            desktopServerButton.ToolTipText = text;
        }

        /// <summary>
        /// Fills the Data Sets drop-down with the data sets of the active report, under its "New"
        /// entry, as it opens. Choosing one opens that data set's dialog.
        /// </summary>
        private void RebuildDataSetsMenu()
        {
            while (dataSetsDropDown.DropDownItems.Count > 1)
                dataSetsDropDown.DropDownItems.RemoveAt(1);

            RdlEditPreview editor = _host.ActiveEditor;
            if (editor == null || editor.DesignTab != DesignTabs.Design)
                return;

            DesignXmlDraw draw = editor.DrawCtl;
            XmlNode rNode = draw.GetReportNode();
            XmlNode dsNode = draw.GetNamedChildNode(rNode, "DataSets");
            if (dsNode == null)
                return;

            foreach (XmlNode dNode in dsNode)
            {
                if (dNode.Name != "DataSet")
                    continue;
                XmlAttribute nAttr = dNode.Attributes["Name"];
                if (nAttr == null)  // shouldn't really happen
                    continue;

                string name = nAttr.Value;
                var entry = new ToolStripMenuItem(name) { Tag = name };
                entry.Click += async (sender, e) => await _host.ShowDataSetDialogAsync(name);
                dataSetsDropDown.DropDownItems.Add(entry);
            }
        }

        /// <summary>
        /// Puts the custom report items of the engine's configuration under Insert: in the Home
        /// tab's More drop-down and as buttons of the Insert tab. Safe to call again; the entries of
        /// an earlier call are replaced.
        /// </summary>
        internal void BuildCustomItemsInsertMenu()
        {
            if (insertMoreDropDown == null || insertTabGroup == null)
                return;

            try
            {
                string[] types = RdlEngineConfig.GetCustomReportTypes();
                if (types == null || types.Length == 0)
                    return;

                RemoveCustomItems(insertMoreDropDown.DropDownItems, _customItemsInMore);
                RemoveCustomItems(insertTabGroup.Items, _customItemsOnInsertTab);

                _customItemsInMore = insertMoreDropDown.DropDownItems.Add(new ToolStripSeparator());
                _customItemsOnInsertTab = insertTabGroup.Items.Add(new MenuSeparatorItem());

                foreach (string type in types)
                {
                    // one insert command per custom report item type, like the built-in ones
                    string id = Ids.InsertCustomPrefix + type;
                    if (!_commands.Contains(id))
                        AddInsert(id, type);

                    ToolStripMenuItem entry = MenuEntry(id, insertMoreDropDown);
                    entry.Tag = type;
                    insertMoreDropDown.DropDownItems.Add(entry);

                    ToolStripButton button = LargeButton(id);
                    button.Tag = type;
                    insertTabGroup.Items.Add(button);
                }

                SyncViewCommands();
            }
            catch (Exception ex)
            {
                _ = MessageBox.ShowAsync(_host.DialogOwner, string.Format(Strings.DesignCtl_ShowB_CustomReportItemError, ex.Message), Strings.DesignCtl_Show_Insert, MessageBoxButtons.OK);
            }
        }

        // The separators the custom report items start at, in the More drop-down and on the Insert tab.
        private MenuItem _customItemsInMore;
        private MenuItem _customItemsOnInsertTab;

        // Takes out the separator the custom report items start at, and everything after it.
        private void RemoveCustomItems(MenuItemCollection items, MenuItem separator)
        {
            int start = separator == null ? -1 : items.IndexOf(separator);
            if (start < 0)
                return;

            while (items.Count > start)
            {
                Unbind(items[start]);
                items.RemoveAt(start);
            }
        }

        // ── Expression row ───────────────────────────────────────────────────────

        private void BuildExpressionRow()
        {
            expressionRow = new Panel { Name = "expressionRow", Dock = DockStyle.Top, Height = ExpressionRowHeight, TabIndex = 30 };

            fxLabel = new Label
            {
                Name = "fxLabel",
                Text = "fx",
                Tag = "fx",
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(4, 3, 28, 22),
            };
            fxLabel.Font = new Font(fxLabel.Font, FontStyle.Bold);
            fxLabel.Click += ExpressionLabelClicked;
            fxLabel.MouseEnter += ExpressionLabelEntered;
            fxLabel.MouseLeave += ExpressionLabelLeft;
            _shellToolTip.SetToolTip(fxLabel, ShellText("Shell.Expression.ToolTip"));

            ctlEditTextbox = new TextBox { Name = "ctlEditTextbox", Bounds = new Rectangle(36, 3, 400, 22) };
            ctlEditTextbox.KeyDown += ExpressionBoxKeyDown;
            ctlEditTextbox.Validated += ExpressionBoxValidated;

            expressionRow.Controls.Add(fxLabel);
            expressionRow.Controls.Add(ctlEditTextbox);
            // the box takes the rest of the row
            expressionRow.SizeChanged += (sender, e) =>
                ctlEditTextbox.Width = Math.Max(expressionRow.Width - ctlEditTextbox.Left - 6, 40);
        }

        // ── Status bar ───────────────────────────────────────────────────────────

        private void BuildStatusBar(StatusStrip strip)
        {
            if (strip == null)
            {
                strip = new StatusStrip { Name = "statusStrip1", Dock = DockStyle.Bottom };
                strip.Items.Add(new ToolStripStatusLabel { Name = "statusSelected" });
                strip.Items.Add(new ToolStripStatusLabel { Name = "toolStripStatusLabel2" });
                strip.Items.Add(new ToolStripStatusLabel { Name = "statusPosition" });
            }
            statusStrip1 = strip;
            statusSelected = StatusLabel(strip, "statusSelected");
            toolStripStatusLabel2 = StatusLabel(strip, "toolStripStatusLabel2");
            statusPosition = StatusLabel(strip, "statusPosition");

            // room for the zoom control at its right-hand end
            strip.AutoSize = false;
            strip.Height = StatusBarHeight;

            // The widths are for a strip that gives every item a fixed width; one that measures its
            // labels (as the designer application's does) sizes them by their text.
            statusSelected.Size = new Size(170, 17);
            statusSelected.ToolTipText = ShellText("Status.Selected.ToolTip");
            toolStripStatusLabel2.Size = new Size(10, 17);
            statusPosition.Size = new Size(330, 17);
            statusPosition.ToolTipText = ShellText("Status.Position.ToolTip");

            // the count of what Validate RDL found, for a designer that can validate
            if (Has(Ids.ToolsValidateRdl))
            {
                statusProblems = new ToolStripStatusLabel { Name = "statusProblems", Size = new Size(110, 17), Visible = false };
                statusProblems.ToolTipText = ShellText("Status.Problems.ToolTip");
                Bind(statusProblems, Ids.ToolsValidateRdl, CommandRefresh.WhenViewChanges);
                strip.Items.Add(statusProblems);
            }

            statusSpring = new ToolStripStatusLabel { Name = "statusSpring", Spring = true };

            statusUnits = new ToolStripDropDownButton
            {
                Name = "statusUnits",
                AutoSize = false,
                Size = new Size(104, 22),
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                DropDownDirection = ToolStripDropDownDirection.AboveLeft,
                ToolTipText = ShellText("Status.Units.ToolTip"),
            };
            AddEntries(statusUnits, statusUnits, new[] { Ids.ViewUnitsInches, Ids.ViewUnitsCentimeters, Ids.ViewUnitsMillimeters });

            zoomControl = new ToolStripUserZoomControl { Name = "zoomControl", AutoSize = false };
            zoomControl.Size = zoomControl.ZoomControl.Size;
            zoomControl.ZoomChanged += DesignZoomChanged;
            _shellToolTip.SetToolTip(zoomControl.ZoomControl, ShellText("Status.Zoom.ToolTip"));

            strip.Items.Add(statusSpring);
            strip.Items.Add(statusUnits);
            strip.Items.Add(zoomControl);
        }

        private static ToolStripStatusLabel StatusLabel(StatusStrip strip, string name) =>
            strip.Items.OfType<ToolStripStatusLabel>().First(label => label.Name == name);

        /// <summary>
        /// Sets the measurement units of the rulers and the status bar; the designer window also saves
        /// the choice where Options keeps it, so that the dialog and the status bar agree.
        /// </summary>
        internal void SetMeasureUnits(string units)
        {
            RdlDesigner.MeasureUnits = Units.Normalize(units);
            if (_options.PersistUnits)
                DialogToolOptions.SaveUnits(RdlDesigner.MeasureUnits);

            foreach (RdlEditPreview editor in _host.OpenEditors)
            {
                if (editor == null || !editor.CanEdit)
                    continue;
                editor.DesignCtl._DrawPanel.Invalidate();
                editor.dcTopRuler.Invalidate();
                editor.dcLeftRuler.Invalidate();
            }

            SetStatusNameAndPosition();
            SyncUnits();
        }

        // The drop-down names the units in full; the abbreviation beside each number of the position is UnitLabel's.
        private void SyncUnits()
        {
            if (statusUnits == null || !Has(Ids.ViewUnitsInches))
                return;

            string units = Units.Normalize(RdlDesigner.MeasureUnits);
            statusUnits.Text = Caption(units == Units.Millimeters ? Ids.ViewUnitsMillimeters
                : units == Units.Centimeters ? Ids.ViewUnitsCentimeters
                : Ids.ViewUnitsInches);
        }

        /// <summary>
        /// Notes what a Validate RDL run found on the active report; the status bar shows the count
        /// until another report becomes the active one.
        /// </summary>
        internal void NoteValidationResult(int problems)
        {
            _validationProblems = problems;
            SyncProblems();
        }

        /// <summary>Forgets what the last Validate RDL run found: it was about another report.</summary>
        internal void ClearValidationResult()
        {
            _validationProblems = null;
            SyncProblems();
        }

        private void SyncProblems()
        {
            if (statusProblems == null)
                return;

            statusProblems.Visible = _validationProblems.HasValue;
            if (!_validationProblems.HasValue)
                return;

            int count = _validationProblems.Value;
            statusProblems.Text = count == 0 ? ShellText("Status.Problems.None")
                : count == 1 ? ShellText("Status.Problems.One")
                : string.Format(ShellText("Status.Problems.Many"), count);
        }
    }
}
