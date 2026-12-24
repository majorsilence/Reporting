// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using Color = System.Drawing.Color;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;
using Units = Majorsilence.Reporting.RdlDesign.MeasureUnits;

namespace Majorsilence.Reporting.RdlDesign
{
    // The commands that act on the report being worked on, and what the chrome shows of it: the
    // selection's text style in the Font group, the selected textbox's expression, the status bar.
    // The same for both designers: each tells the chrome when its report's view or selection changes.
    internal sealed partial class DesignerChrome
    {
        // The text style of the selected report item as SelectionChanged last read it, kept so the
        // bold/italic/underline/alignment commands can say whether they are checked without asking
        // the report (reading the style is asynchronous).
        private bool _selectionBold;
        private bool _selectionItalic;
        private bool _selectionUnderline;
        private TextAlignEnum _selectionTextAlign = TextAlignEnum.General;

        private bool _showAlignmentGrid;
        private bool _showExpressions;

        // set while the font, size and colour boxes are being filled in from the selection, so that
        // filling them in is not taken for the user choosing a value
        private bool _suppressChange;

        private Color _saveExprBackColor = Color.LightGray;

        // ── The report being worked on ───────────────────────────────────────────

        private RdlEditPreview Editor => _host.ActiveEditor;

        // The active report's editor when it can be edited: not while its Preview shows.
        private RdlEditPreview EditableEditor
        {
            get
            {
                RdlEditPreview editor = _host.ActiveEditor;
                return editor != null && editor.CanEdit ? editor : null;
            }
        }

        private bool HasReport() => Editor != null;

        private bool IsShowing(DesignTabs tab)
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab == tab;
        }

        private bool InDesign() => IsShowing(DesignTabs.Design);

        private bool InRdlText() => IsShowing(DesignTabs.Edit);

        /// <summary>Whether the report being worked on shows its Preview.</summary>
        internal bool InPreview() => IsShowing(DesignTabs.Preview);

        private bool CanUndo()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab != DesignTabs.Preview && editor.CanUndo;
        }

        private bool CanRedo()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab != DesignTabs.Preview && editor.CanRedo;
        }

        private bool CanCutOrDelete()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab != DesignTabs.Preview && editor.SelectionLength > 0;
        }

        private bool CanCopy()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.SelectionLength > 0;
        }

        private bool CanPaste()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab != DesignTabs.Preview &&
                Clipboard.GetDataObject()?.GetDataPresent(DataFormats.Text) == true;
        }

        private bool CanSelectAll()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab != DesignTabs.Preview;
        }

        // Find works on the rendered report in Preview and on the RDL text; the design surface has no find.
        private bool CanFind()
        {
            RdlEditPreview editor = Editor;
            if (editor == null)
                return false;
            return editor.DesignTab == DesignTabs.Preview || CanSearchRdlText();
        }

        private bool CanSearchRdlText()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab == DesignTabs.Edit && editor.Text.Length > 0;
        }

        // The cut, paste, undo and redo buttons do not look at the selection, the clipboard or the undo
        // history, which change without the shell being told: like the toolbar buttons they replace,
        // they are enabled wherever editing is possible (and with no report open), and their commands
        // do nothing when there is nothing to act on.
        private bool EditingToolbarAvailable()
        {
            RdlEditPreview editor = Editor;
            return editor == null || editor.DesignTab != DesignTabs.Preview;
        }

        private bool CanFormatGroup()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab == DesignTabs.Design && editor.DrawCtl.AllowGroupOperationOnSelected;
        }

        private bool CanPadSelection()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DesignTab == DesignTabs.Design && editor.DrawCtl.SelectedCount > 0;
        }

        private bool CanCenterInContainer()
        {
            RdlEditPreview editor = Editor;
            return editor != null && editor.DrawCtl.SelectedCount == 1;
        }

        private bool IsInserting(string type)
        {
            RdlEditPreview editor = Editor;
            return type != null && editor != null && editor.CurrentInsert == type;
        }

        // ── Registration ─────────────────────────────────────────────────────────

        /// <summary>Registers a command the chrome can show.</summary>
        internal ShellCommand Add(string id, Action execute, Func<bool> canExecute = null,
            Func<bool> isChecked = null, Func<bool> isAvailable = null)
        {
            return _commands.Add(new ShellCommand(id, execute, canExecute, isChecked, isAvailable));
        }

        /// <summary>Registers a command whose work is asynchronous.</summary>
        internal ShellCommand AddAsync(string id, Func<Task> execute, Func<bool> canExecute = null)
        {
            return _commands.Add(new ShellCommand(id, execute, canExecute));
        }

        private void AddInsert(string id, string type)
        {
            Add(id, () => ToggleInsert(type), InDesign, () => IsInserting(type));
        }

        private void AddFormat(string id, Action<DesignCtl> format, Func<bool> canExecute)
        {
            Add(id, () => FormatSelection(format), canExecute);
        }

        private void AddPadding(string id, string name, int change)
        {
            AddFormat(id, design => design.SetPadding(name, change), CanPadSelection);
        }

        private void AddUnits(string id, string units)
        {
            Add(id, () => SetMeasureUnits(units), isChecked: () => Units.Normalize(RdlDesigner.MeasureUnits) == units);
        }

        /// <summary>
        /// Registers the commands both designers have, all of which act on the report being worked
        /// on: Edit, the views, the properties panel, the select tool, the alignment grid, the units,
        /// Insert, Format and Data.
        /// </summary>
        internal void RegisterEditingCommands()
        {
            // Edit
            Add(Ids.EditUndo, UndoEdit, CanUndo, isAvailable: EditingToolbarAvailable);
            Add(Ids.EditRedo, RedoEdit, CanRedo, isAvailable: EditingToolbarAvailable);
            Add(Ids.EditCut, CutSelection, CanCutOrDelete, isAvailable: EditingToolbarAvailable);
            Add(Ids.EditCopy, CopySelection, CanCopy, isAvailable: () => true);
            Add(Ids.EditPaste, PasteClipboard, CanPaste, isAvailable: EditingToolbarAvailable);
            Add(Ids.EditDelete, DeleteSelection, CanCutOrDelete);
            Add(Ids.EditSelectAll, SelectAllInEditor, CanSelectAll);
            AddAsync(Ids.EditFind, FindAsync, CanFind);
            Add(Ids.EditFindNext, FindNext, CanSearchRdlText);
            Add(Ids.EditReplace, ShowReplace, CanSearchRdlText);
            Add(Ids.EditGoTo, ShowGoTo, CanSearchRdlText);
            Add(Ids.EditFormatXml, FormatXml, InRdlText);

            // View
            // the three views of a report: the one that is showing is the checked one
            Add(Ids.ViewDesigner, () => ShowDesignTab(DesignTabs.Design), HasReport, InDesign);
            Add(Ids.ViewRdlText, () => ShowDesignTab(DesignTabs.Edit), HasReport, InRdlText);
            Add(Ids.ViewPreview, () => ShowDesignTab(DesignTabs.Preview), HasReport, InPreview);
            Add(Ids.ViewPropertiesWindow, () => _host.ShowProperties(!_host.PropertiesShown), InDesign, () => _host.PropertiesShown);
            Add(Ids.ViewSelectTool, ToggleSelectTool, InPreview, () => Editor?.SelectionTool == true);
            Add(Ids.ViewAlignmentGrid, ToggleAlignmentGrid, isChecked: () => _showAlignmentGrid);
            Add(Ids.ViewShowExpressions, () => ShowExpressions = !ShowExpressions, InDesign, () => _showExpressions);
            AddUnits(Ids.ViewUnitsInches, Units.Inches);
            AddUnits(Ids.ViewUnitsCentimeters, Units.Centimeters);
            AddUnits(Ids.ViewUnitsMillimeters, Units.Millimeters);

            // Insert
            AddInsert(Ids.InsertChart, "Chart");
            AddInsert(Ids.InsertGrid, null);    // Grid names no report item type: it only disarms the insert tool
            AddInsert(Ids.InsertImage, "Image");
            AddInsert(Ids.InsertLine, "Line");
            AddInsert(Ids.InsertList, "List");
            AddInsert(Ids.InsertMatrix, "Matrix");
            AddInsert(Ids.InsertRectangle, "Rectangle");
            AddInsert(Ids.InsertSubreport, "Subreport");
            AddInsert(Ids.InsertTable, "Table");
            AddInsert(Ids.InsertTextbox, "Textbox");

            // Data
            AddAsync(Ids.DataDataSetsNew, () => _host.ShowDataSetDialogAsync(null), InDesign);
            AddAsync(Ids.DataDataSources, _host.ShowDataSourcesDialogAsync, InDesign);
            AddAsync(Ids.DataEmbeddedImages, ShowEmbeddedImagesDialogAsync, InDesign);
            AddAsync(Ids.DataReportCode, () => ShowReportCtlDialogAsync(SingleCtlTypeEnum.ReportCodeCtl));
            AddAsync(Ids.DataModulesClasses, () => ShowReportCtlDialogAsync(SingleCtlTypeEnum.ReportModulesClassesCtl));
            AddAsync(Ids.DataCreateSharedDataSource, CreateSharedDataSourceAsync);

            // Format: text style of the selection
            Add(Ids.FormatBold, ToggleBold, InDesign, () => _selectionBold);
            Add(Ids.FormatItalic, ToggleItalic, InDesign, () => _selectionItalic);
            Add(Ids.FormatUnderline, ToggleUnderline, InDesign, () => _selectionUnderline);
            Add(Ids.FormatTextAlignLeft, () => ApplyTextAlign(TextAlignEnum.Left), InDesign, () => _selectionTextAlign == TextAlignEnum.Left);
            Add(Ids.FormatTextAlignCenter, () => ApplyTextAlign(TextAlignEnum.Center), InDesign, () => _selectionTextAlign == TextAlignEnum.Center);
            Add(Ids.FormatTextAlignRight, () => ApplyTextAlign(TextAlignEnum.Right), InDesign, () => _selectionTextAlign == TextAlignEnum.Right);

            // Format: position and size of the selected report items
            AddFormat(Ids.FormatAlignLefts, design => design.AlignLefts(), CanFormatGroup);
            AddFormat(Ids.FormatAlignCenters, design => design.AlignCenters(), CanFormatGroup);
            AddFormat(Ids.FormatAlignRights, design => design.AlignRights(), CanFormatGroup);
            AddFormat(Ids.FormatAlignTops, design => design.AlignTops(), CanFormatGroup);
            AddFormat(Ids.FormatAlignMiddles, design => design.AlignMiddles(), CanFormatGroup);
            AddFormat(Ids.FormatAlignBottoms, design => design.AlignBottoms(), CanFormatGroup);
            AddFormat(Ids.FormatSizeWidth, design => design.SizeWidths(), CanFormatGroup);
            AddFormat(Ids.FormatSizeHeight, design => design.SizeHeights(), CanFormatGroup);
            AddFormat(Ids.FormatSizeBoth, design => design.SizeBoth(), CanFormatGroup);
            AddFormat(Ids.FormatHorizontalSpacingMakeEqual, design => design.HorzSpacingMakeEqual(), CanFormatGroup);
            AddFormat(Ids.FormatHorizontalSpacingIncrease, design => design.HorzSpacingIncrease(), CanFormatGroup);
            AddFormat(Ids.FormatHorizontalSpacingDecrease, design => design.HorzSpacingDecrease(), CanFormatGroup);
            AddFormat(Ids.FormatHorizontalSpacingZero, design => design.HorzSpacingMakeZero(), CanFormatGroup);
            AddFormat(Ids.FormatVerticalSpacingMakeEqual, design => design.VertSpacingMakeEqual(), CanFormatGroup);
            AddFormat(Ids.FormatVerticalSpacingIncrease, design => design.VertSpacingIncrease(), CanFormatGroup);
            AddFormat(Ids.FormatVerticalSpacingDecrease, design => design.VertSpacingDecrease(), CanFormatGroup);
            AddFormat(Ids.FormatVerticalSpacingZero, design => design.VertSpacingMakeZero(), CanFormatGroup);

            AddPadding(Ids.FormatPaddingLeftIncrease, "PaddingLeft", 4);
            AddPadding(Ids.FormatPaddingLeftDecrease, "PaddingLeft", -4);
            AddPadding(Ids.FormatPaddingLeftZero, "PaddingLeft", 0);
            AddPadding(Ids.FormatPaddingRightIncrease, "PaddingRight", 4);
            AddPadding(Ids.FormatPaddingRightDecrease, "PaddingRight", -4);
            AddPadding(Ids.FormatPaddingRightZero, "PaddingRight", 0);
            AddPadding(Ids.FormatPaddingTopIncrease, "PaddingTop", 4);
            AddPadding(Ids.FormatPaddingTopDecrease, "PaddingTop", -4);
            AddPadding(Ids.FormatPaddingTopZero, "PaddingTop", 0);
            AddPadding(Ids.FormatPaddingBottomIncrease, "PaddingBottom", 4);
            AddPadding(Ids.FormatPaddingBottomDecrease, "PaddingBottom", -4);
            AddPadding(Ids.FormatPaddingBottomZero, "PaddingBottom", 0);

            AddFormat(Ids.FormatCenterHorizontally, design => design.HorizontalCenterInsideContainer(), CanCenterInContainer);
            AddFormat(Ids.FormatCenterVertically, design => design.VerticalCenterInsideContainer(), CanCenterInContainer);
            AddFormat(Ids.FormatCenterBoth, design =>
            {
                design.HorizontalCenterInsideContainer();
                design.VerticalCenterInsideContainer();
            }, CanCenterInContainer);
        }

        // ── What the commands do ─────────────────────────────────────────────────

        // Whether the expression box has the keyboard: undo is its then.
        private bool ExpressionBoxFocused => ctlEditTextbox != null && ctlEditTextbox.Focused;

        // The text field that has the keyboard, which the clipboard commands and Select All are for: the expression box,
        // one of the properties panel or of the ribbon. Null when there is none; the RDL text is not one, but the report.
        private TextBoxBase FocusedTextField => FocusedIn(_host.DialogOwner as Control);

        private static TextBoxBase FocusedIn(Control parent)
        {
            if (parent == null || !parent.ContainsFocus || parent is RdlEditPreview)
                return null;
            if (parent is TextBoxBase box && box.Focused)
                return box;
            foreach (Control child in parent.Controls)
            {
                if (FocusedIn(child) is TextBoxBase found)
                    return found;
            }
            return null;
        }

        private void UndoEdit()
        {
            if (ExpressionBoxFocused)
            {
                ctlEditTextbox.Undo();
                return;
            }

            RdlEditPreview e = EditableEditor;
            if (e == null || !e.CanUndo)
                return;

            e.Undo();
            if (e.DesignTab == DesignTabs.Design)
                e.DesignCtl.SetScrollControls();
            SelectionChanged();
        }

        private void RedoEdit()
        {
            RdlEditPreview e = EditableEditor;
            if (e == null || !e.CanRedo)
                return;

            e.Redo();
            // as after an undo: the design surface's extent and the selection may have changed
            if (e.DesignTab == DesignTabs.Design)
                e.DesignCtl.SetScrollControls();
            SelectionChanged();
        }

        private void CutSelection()
        {
            if (FocusedTextField is TextBoxBase field)
            {
                field.Cut();
                return;
            }

            RdlEditPreview e = EditableEditor;
            if (e != null && e.SelectionLength > 0)
                e.Cut();
        }

        private void CopySelection()
        {
            if (FocusedTextField is TextBoxBase field)
            {
                field.Copy();
                return;
            }

            // a copy can be made in Preview too
            RdlEditPreview e = Editor;
            if (e != null && e.SelectionLength > 0)
                e.Copy();
        }

        private void PasteClipboard()
        {
            if (FocusedTextField is TextBoxBase field)
            {
                field.Paste();
                return;
            }

            RdlEditPreview e = EditableEditor;
            if (e == null)
                return;

            IDataObject data = Clipboard.GetDataObject();
            if (data != null && (data.GetDataPresent(DataFormats.Text) || data.GetDataPresent(DataFormats.Bitmap)))
                e.Paste();
        }

        private void DeleteSelection()
        {
            RdlEditPreview e = EditableEditor;
            if (e != null && e.SelectionLength > 0)
                e.SelectedText = "";
        }

        private void SelectAllInEditor()
        {
            if (FocusedTextField is TextBoxBase field)
            {
                field.SelectAll();
                return;
            }
            EditableEditor?.SelectAll();
        }

        private async Task FindAsync()
        {
            RdlEditPreview e = Editor;
            if (e == null)
                return;
            if (e.DesignTab == DesignTabs.Preview)
            {
                if (!e.PreviewCtl.ShowFindPanel)
                    e.PreviewCtl.ShowFindPanel = true;
                await e.PreviewCtl.FindNext();
            }
            else
            {
                FindTab tab = e.FindTab ?? new FindTab(e);
                tab.tcFRG.SelectedTab = tab.tabFind;
                tab.Show();
            }
        }

        private void FindNext()
        {
            RdlEditPreview e = EditableEditor;
            if (e == null)
                return;

            FindTab tab = e.FindTab ?? new FindTab(e);
            tab.tcFRG.SelectedTab = tab.tabFind;
            tab.Show();
            tab.FindNextClick();
        }

        private void FormatXml()
        {
            RdlEditPreview e = EditableEditor;
            if (e == null || e.Text.Length == 0)
                return;

            try
            {
                e.Text = DesignerUtility.FormatXml(e.Text);
            }
            catch (Exception ex)
            {
                _ = MessageBox.ShowAsync(_host.DialogOwner, ex.Message, Strings.RdlDesigner_Showl_FormatXML);
            }
        }

        private void ShowReplace() => ShowFindTab(tab => tab.tabReplace);

        private void ShowGoTo() => ShowFindTab(tab => tab.tabGoTo);

        private void ShowFindTab(Func<FindTab, TabPage> page)
        {
            RdlEditPreview e = EditableEditor;
            if (e == null)
                return;

            FindTab tab = e.FindTab ?? new FindTab(e);
            tab.tcFRG.SelectedTab = page(tab);
            tab.Show();
            tab.Focus();
        }

        // Switches the report to its Design, RDL text or Preview view.
        private void ShowDesignTab(DesignTabs tab)
        {
            RdlEditPreview e = Editor;
            if (e != null)
                e.DesignTab = tab;
        }

        private void ToggleSelectTool()
        {
            RdlEditPreview e = Editor;
            if (e == null)
                return;

            e.SelectionTool = !e.SelectionTool;
            SyncCommandChecks();
            SetDocumentFocus(e);
        }

        /// <summary>Shows or hides the alignment grid on the design surface of the open reports.</summary>
        private void ToggleAlignmentGrid()
        {
            _showAlignmentGrid = !_showAlignmentGrid;
            foreach (RdlEditPreview editor in _host.OpenEditors)
            {
                if (editor == null || !editor.CanEdit)
                    continue;
                editor.DesignCtl._DrawPanel.EnableDrawGriglia = _showAlignmentGrid;
                editor.DesignCtl._DrawPanel.Invalidate();
                editor.dcTopRuler.Invalidate();
                editor.dcLeftRuler.Invalidate();
            }
            SyncCommandChecks();
        }

        /// <summary>
        /// Whether the design surfaces draw expressions in full rather than as placeholders (see
        /// <see cref="ExpressionPlaceholder"/>). False until it is chosen; the designer window keeps the
        /// choice in its state file, the embeddable control only as long as it lives.
        /// </summary>
        internal bool ShowExpressions
        {
            get => _showExpressions;
            set
            {
                _showExpressions = value;
                foreach (RdlEditPreview editor in _host.OpenEditors)
                    ApplyShowExpressions(editor);
                SyncCommandChecks();
            }
        }

        /// <summary>Has the design surface of a report just opened draw expressions as those of the others do.</summary>
        internal void ApplyShowExpressions(RdlEditPreview editor)
        {
            if (editor != null)
                editor.DrawCtl.ShowExpressions = _showExpressions;
        }

        // Arms the insert tool: the next click on the design surface places a report item of this type.
        // Choosing the type that is already armed puts the tool away again.
        private void ToggleInsert(string type)
        {
            RdlEditPreview e = Editor;
            if (e == null)
                return;
            e.SetFocus();

            e.CurrentInsert = type != null && e.CurrentInsert != type ? type : null;
            SyncCommandChecks();
        }

        private void ToggleBold()
        {
            if (Editor == null)
                return;
            _selectionBold = !_selectionBold;
            ApplyTextStyle("FontWeight", _selectionBold ? "Bold" : "Normal");
        }

        private void ToggleItalic()
        {
            if (Editor == null)
                return;
            _selectionItalic = !_selectionItalic;
            ApplyTextStyle("FontStyle", _selectionItalic ? "Italic" : "Normal");
        }

        private void ToggleUnderline()
        {
            if (Editor == null)
                return;
            _selectionUnderline = !_selectionUnderline;
            ApplyTextStyle("TextDecoration", _selectionUnderline ? "Underline" : "None");
        }

        private void ApplyTextAlign(TextAlignEnum ta)
        {
            if (Editor == null)
                return;
            _selectionTextAlign = ta;
            ApplyTextStyle("TextAlign", ta.ToString());
        }

        // A style of the selected report items set from the Font or Alignment group; the item that
        // set it shows the new state, and the keyboard goes back to the report.
        private void ApplyTextStyle(string name, string value)
        {
            RdlEditPreview e = Editor;
            if (e == null)
                return;

            e.ApplyStyleToSelected(name, value);
            SetProperties();
            SyncCommandChecks();
            SetDocumentFocus(e);
        }

        // Runs a Format operation on the design surface.
        private void FormatSelection(Action<DesignCtl> format)
        {
            RdlEditPreview e = EditableEditor;
            if (e == null)
                return;

            format(e.DesignCtl);
            SetProperties();
        }

        private async Task ShowEmbeddedImagesDialogAsync()
        {
            RdlEditPreview e = EditableEditor;
            if (e == null)
                return;

            e.StartUndoGroup(Strings.RdlDesigner_Undo_EmbeddedImagesDialog);
            using (DialogEmbeddedImages dlgEI = new DialogEmbeddedImages(e.DrawCtl))
            {
                dlgEI.StartPosition = FormStartPosition.CenterParent;
                DialogResult dr = await dlgEI.ShowDialogAsync(_host.DialogOwner);
                e.EndUndoGroup(dr == DialogResult.OK);
                if (dr == DialogResult.OK)
                    _host.MarkModified();
            }
        }

        private async Task ShowReportCtlDialogAsync(SingleCtlTypeEnum type)
        {
            RdlEditPreview e = EditableEditor;
            if (e == null || e.DrawCtl == null)
                return;

            using (SingleCtlDialog scd = new SingleCtlDialog(e.DesignCtl, e.DrawCtl, null, type, null))
            {
                scd.StartPosition = FormStartPosition.CenterParent;
                if (await scd.ShowDialogAsync(_host.DialogOwner) == DialogResult.OK)
                    _host.MarkModified();
            }
        }

        private async Task CreateSharedDataSourceAsync()
        {
            using (DialogDataSourceRef dlgDS = new DialogDataSourceRef())
            {
                dlgDS.StartPosition = FormStartPosition.CenterParent;
                await dlgDS.ShowDialogAsync(_host.DialogOwner);
            }
        }

        // Gives the keyboard back to the report without the boxes taking the change of focus for an edit.
        private void SetDocumentFocus(RdlEditPreview editor)
        {
            bool suppress = _suppressChange;
            _suppressChange = true;
            editor.SetFocus();
            _suppressChange = suppress;
        }

        /// <summary>
        /// Gives the properties panel the commands its "more" menu offers (Copy, Delete), and has an
        /// edit in its Common view show on the rest of the chrome: the Font group's state, the
        /// expression row, the status bar's position and size.
        /// </summary>
        private void ConnectPropertiesPanel()
        {
            PropertyCtl properties = _host.PropertiesPanel;
            if (properties == null)
                return;
            properties.Commands = _commands;
            properties.PropertyEdited += (sender, e) => SelectionChanged();
        }

        /// <summary>Shows the selection on the design surface in the properties panel, or nothing outside Design.</summary>
        internal void SetProperties()
        {
            PropertyCtl properties = _host.PropertiesPanel;
            RdlEditPreview e = Editor;
            if (e == null || !_host.PropertiesShown || e.DesignTab != DesignTabs.Design)
                properties.ResetSelection(null, null);
            else
                properties.ResetSelection(e.DrawCtl, e.DesignCtl);
        }

        // ── Following the report ─────────────────────────────────────────────────

        /// <summary>
        /// Has the chrome follow a change of the report's view (Design, RDL text, Preview) or of the
        /// report being worked on: the commands' state, the boxes of the Font group, the expression
        /// row, the zoom and the status bar.
        /// </summary>
        internal void DesignTabChanged()
        {
            RdlEditPreview e = Editor;
            DesignTabs tab = e == null ? DesignTabs.Edit : e.DesignTab;
            bool design = tab == DesignTabs.Design;
            bool preview = tab == DesignTabs.Preview;

            // the ribbon, the document row and the status bar take their state from their commands
            SyncViewCommands();

            // the font and colour boxes work on the design surface
            fontToolStripComboBox1.Enabled = fontSizeToolStripComboBox1.Enabled = design;
            foreColorPicker1.Enabled = backColorPicker1.Enabled = design;

            EnableEditTextBox();

            zoomToolStripComboBox1.Enabled = preview;
            if (e != null)
            {
                string zText = "Actual Size";
                switch (e.ZoomMode)
                {
                    case ZoomEnum.FitWidth:
                        zText = "Fit Width";
                        break;
                    case ZoomEnum.FitPage:
                        zText = "Fit Page";
                        break;
                    case ZoomEnum.UseZoom:
                        zText = e.Zoom == 1 ? "Actual Size" : string.Format("{0:0}", e.Zoom * 100f);
                        break;
                }
                zoomToolStripComboBox1.Text = zText;
            }

            SetStatusNameAndPosition();
        }

        /// <summary>
        /// Has the chrome follow a change of the selection: what can be aligned, sized or padded, the
        /// Font group (from the selection's text style), the expression row and the status bar.
        /// </summary>
        internal async void SelectionChanged()
        {
            RdlEditPreview e = Editor;
            if (e == null)
                return;
            // the RDL text has a caret, not a selection of report items
            if (e.DesignTab == DesignTabs.Edit)
            {
                SetStatusNameAndPosition();
                return;
            }

            _suppressChange = true;         // filling the boxes in is not an edit
            try
            {
                SetStatusNameAndPosition();
                EnableEditTextBox();
                SyncViewCommands();         // what can be aligned, sized or padded depends on what is selected

                StyleInfo si = await e.GetSelectedStyleAsync();
                if (si == null)
                    return;

                // the bold, italic, underline and alignment commands are checked from the selection's style
                _selectionTextAlign = si.TextAlign;
                _selectionBold = si.IsFontBold();
                _selectionItalic = si.FontStyle == FontStyleEnum.Italic;
                _selectionUnderline = si.TextDecoration == TextDecorationEnum.Underline;
                SyncCommandChecks();

                fontToolStripComboBox1.Text = si.FontFamily;
                fontSizeToolStripComboBox1.Text = string.Format(NumberFormatInfo.InvariantInfo, "{0:0.#}", si.FontSize);
                foreColorPicker1.Text = si.Color.IsEmpty ? si.ColorText : ColorTranslator.ToHtml(si.Color);
                backColorPicker1.Text = si.BackgroundColor.IsEmpty ? si.BackgroundColorText : ColorTranslator.ToHtml(si.BackgroundColor);
            }
            finally
            {
                _suppressChange = false;
            }
        }

        /// <summary>The insert tool is put away once an item is inserted, or the insert is cancelled.</summary>
        internal void ReportItemInserted()
        {
            RdlEditPreview e = Editor;
            if (e == null)
                return;

            e.CurrentInsert = null;
            SyncCommandChecks();
        }

        /// <summary>The selection was moved or resized: the status bar shows where it is now.</summary>
        internal void SelectionMoved()
        {
            if (Editor != null)
                SetStatusNameAndPosition();
        }

        /// <summary>A band of the report is being resized: the status bar shows its height.</summary>
        internal void HeightChanged(object sender, HeightEventArgs e)
        {
            if (e.Height == null)
            {
                SetProperties();
                statusPosition.Text = "";
                return;
            }

            var h = Units.FromInches(DesignXmlDraw.GetSize(e.Height) / DesignXmlDraw.POINTSIZED, RdlDesigner.MeasureUnits);
            statusPosition.Text = string.Format("   {1}={0:0.00}{2}        ", h, Strings.RdlDesigner_Status_Height, UnitLabel());
        }

        // ── The expression row ───────────────────────────────────────────────────

        // The textbox selected on the design surface, alone, whose value the expression box edits.
        private XmlNode SelectedTextbox()
        {
            RdlEditPreview e = Editor;
            if (e == null || e.DesignTab != DesignTabs.Design || e.DrawCtl.SelectedCount != 1)
                return null;

            XmlNode tn = e.DrawCtl.SelectedList[0] as XmlNode;
            return tn != null && tn.Name == "Textbox" ? tn : null;
        }

        // The expression box edits the value of a textbox selected alone; it is empty and disabled otherwise.
        private void EnableEditTextBox()
        {
            XmlNode tn = SelectedTextbox();
            ctlEditTextbox.Text = tn == null ? "" : Editor.DrawCtl.GetElementValue(tn, "Value", "");
            ctlEditTextbox.Enabled = tn != null;
            fxLabel.Enabled = tn != null;
        }

        // Leaving the expression box gives its text to the selected textbox.
        private void ExpressionBoxValidated(object sender, EventArgs e)
        {
            if (SelectedTextbox() == null)
                return;

            EditableEditor?.SetSelectedText(ctlEditTextbox.Text);
            SetProperties();
        }

        private void ExpressionBoxKeyDown(object sender, KeyEventArgs e)
        {
            RdlEditPreview editor = Editor;
            if (editor == null)
                return;

            switch (e.KeyCode)
            {
                case Keys.Enter:        // done typing: back to the design surface, which applies the text
                    editor.SetFocus();
                    e.Handled = true;
                    break;
                case Keys.Escape:       // put back the selected textbox's value
                    XmlNode tn = SelectedTextbox();
                    if (tn != null)
                    {
                        ctlEditTextbox.Text = editor.DrawCtl.GetElementValue(tn, "Value", "");
                        e.Handled = true;
                    }
                    break;
            }
        }

        // "fx" opens the expression editor on the selected textbox's value.
        private async void ExpressionLabelClicked(object sender, EventArgs e)
        {
            XmlNode tn = SelectedTextbox();
            RdlEditPreview editor = EditableEditor;
            if (tn == null || editor == null)
                return;

            using (DialogExprEditor de = new DialogExprEditor(editor.DrawCtl, ctlEditTextbox.Text, tn))
            {
                if (await de.ShowDialogAsync(_host.OwnerForm) == DialogResult.OK)
                {
                    ctlEditTextbox.Text = de.Expression;
                    editor.SetSelectedText(de.Expression);
                    SetProperties();
                }
            }
        }

        private void ExpressionLabelEntered(object sender, EventArgs e)
        {
            _saveExprBackColor = fxLabel.BackColor;
            fxLabel.BackColor = DesignerColors.ExpressionHover;
        }

        private void ExpressionLabelLeft(object sender, EventArgs e)
        {
            fxLabel.BackColor = _saveExprBackColor;
        }

        // ── The boxes that set a value ───────────────────────────────────────────

        private void FontChanged(object sender, EventArgs e)
        {
            string font = fontToolStripComboBox1.Text;
            ApplyBoxValue("FontFamily", string.IsNullOrWhiteSpace(font) ? null : font);
        }

        private void FontSizeChanged(object sender, EventArgs e)
        {
            string size = fontSizeToolStripComboBox1.Text;
            ApplyBoxValue("FontSize", IsValidFontSizeText(size) ? size + "pt" : null);
        }

        private void ForeColorChanged(object sender, EventArgs e) => ApplyBoxValue("Color", foreColorPicker1.Text);

        private void BackColorChanged(object sender, EventArgs e) => ApplyBoxValue("BackgroundColor", backColorPicker1.Text);

        // A value chosen in a box of the Font group goes to the selection, unless it is being filled in
        // from the selection or is not a value at all (null: a font size that is not a number).
        private void ApplyBoxValue(string name, string value)
        {
            RdlEditPreview e = Editor;
            if (e == null)
                return;

            if (!_suppressChange && value != null)
            {
                e.ApplyStyleToSelected(name, value);
                SetProperties();
            }
            SetDocumentFocus(e);
        }

        private static bool IsValidFontSizeText(string text)
        {
            return !string.IsNullOrWhiteSpace(text) &&
                float.TryParse(text, NumberStyles.Float, NumberFormatInfo.InvariantInfo, out float size) &&
                size > 0;
        }

        private void ZoomChanged(object sender, EventArgs e)
        {
            RdlEditPreview editor = Editor;
            if (editor == null)
                return;
            editor.SetFocus();

            string text = zoomToolStripComboBox1.Text;
            switch (text)
            {
                case "Actual Size":
                    editor.Zoom = 1;
                    break;
                case "Fit Page":
                    editor.ZoomMode = ZoomEnum.FitPage;
                    break;
                case "Fit Width":
                    editor.ZoomMode = ZoomEnum.FitWidth;
                    break;
                default:
                    try
                    {
                        editor.Zoom = Convert.ToSingle(text.TrimEnd('%'), CultureInfo.CurrentCulture) / 100f;
                    }
                    catch (Exception ex) when (ex is FormatException || ex is OverflowException)
                    {
                        _ = MessageBox.ShowAsync(_host.DialogOwner, ex.Message, Strings.RdlDesigner_Show_ZoomValueInvalid);
                    }
                    break;
            }
        }

        // The zoom control of the status bar scales the design surface (the zoom box, Preview).
        private void DesignZoomChanged(object sender, UserZoomControl.CambiaValori e)
        {
            RdlEditPreview editor = EditableEditor;
            if (editor == null)
                return;

            DesignCtl design = editor.DesignCtl;
            design.SCALEX = e.ValoreZoom;
            design.SCALEY = e.ValoreZoom;

            design._DrawPanel.SCALAX = e.ValoreZoom;
            design._DrawPanel.SCALAY = e.ValoreZoom;

            // the size of the drawing is scaled as well
            design._DrawPanel.ReportVisualSize = design._DrawPanel.ReportVisualSizeBase * design._DrawPanel.SCALAX;
            design._DrawPanel.Invalidate();

            design.HorizontalScroll.Visible = true;
            design.VerticalScroll.Visible = true;
            design.VerticalScroll.Enabled = true;

            editor.dcTopRuler.Invalidate();
            editor.dcLeftRuler.Invalidate();
            design._hScroll.Maximum = (int)design._DrawPanel.ReportVisualSize;
            design._vScroll.Maximum = (int)(design._DrawPanel.VerticalMax * design._DrawPanel.SCALAY);
        }

        // ── The status bar ───────────────────────────────────────────────────────

        // The abbreviation of the units beside each number of the position.
        private static string UnitLabel()
        {
            if (Units.IsMillimeters(RdlDesigner.MeasureUnits))
                return Strings.RdlDesigner_Status_mm;
            return Units.IsMetric(RdlDesigner.MeasureUnits) ? Strings.RdlDesigner_Status_cm : Strings.RdlDesigner_Status_in;
        }

        /// <summary>
        /// Shows what is selected and where in the status bar: the report item's name, position and
        /// size on the design surface, the caret's line and column in the RDL text, nothing in Preview.
        /// </summary>
        internal void SetStatusNameAndPosition()
        {
            SetProperties();

            RdlEditPreview e = Editor;
            if (e == null || e.DesignTab == DesignTabs.Preview)
                statusPosition.Text = statusSelected.Text = "";
            else if (e.DesignTab == DesignTabs.Design)
                SetStatusNameAndPositionDesign(e);
            else
            {
                statusSelected.Text = string.Format("{2} {0}  {3} {1}", e.CurrentLine, e.CurrentCh, Strings.RdlDesigner_Status_Ln, Strings.RdlDesigner_Status_Ch);
                statusPosition.Text = "";
            }
        }

        private void SetStatusNameAndPositionDesign(RdlEditPreview e)
        {
            if (e.DrawCtl.SelectedCount <= 0)
            {
                statusPosition.Text = statusSelected.Text = "";
                return;
            }

            var pos = e.SelectionPosition;
            var sz = e.SelectionSize;
            string spos;

            if (pos.X == float.MinValue) // no item selected is probable cause
            {
                spos = "";
            }
            else
            {
                double m72 = DesignXmlDraw.POINTSIZED;
                string units = RdlDesigner.MeasureUnits;
                var x = Units.FromInches(pos.X / m72, units);
                var y = Units.FromInches(pos.Y / m72, units);
                string unit = UnitLabel();

                if (sz.Width == float.MinValue) // item is in a table/matrix is probably cause
                {
                    spos = string.Format("   x={0:0.00}{2}, y={1:0.00}{2}        ", x, y, unit);
                }
                else
                {
                    var w = Units.FromInches(sz.Width / m72, units);
                    var h = Units.FromInches(sz.Height / m72, units);
                    spos = string.Format("   x={0:0.00}{4}, y={1:0.00}{4}, w={2:0.00}{4}, h={3:0.00}{4}        ", x, y, w, h, unit);
                }
            }

            statusPosition.Text = spos;
            statusSelected.Text = e.SelectionName;
        }
    }
}
