// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign.Icons
{
    /// <summary>
    /// Which picture the designer window shows for what: the one table to change to give a ribbon
    /// item, menu entry or button another icon.
    /// </summary>
    /// <remarks>
    /// An item is known by its icon key: the id of the command it runs (see
    /// <see cref="Commands.DesignerCommandIds"/>), or for a drop-down, a submenu or a button that is
    /// not a command, the key of its text in RdlDesigner.resx or one of the constants here. The same
    /// key is the first name a host's <see cref="IDesignerIconProvider"/> is asked for.
    /// </remarks>
    internal static class DesignerIcons
    {
        /// <summary>The "+" after the report tabs (a new report; File, New has its own picture).</summary>
        internal const string NewReportTab = "Shell.NewReportTab";

        /// <summary>The light/dark switch while a dark theme is showing: it changes to the light one.</summary>
        internal const string ThemeSwitchInDarkTheme = "View.ToggleTheme.InDarkTheme";

        /// <summary>The Lucide icon of a custom report item from the engine's configuration (Insert).</summary>
        internal const string CustomReportItem = "puzzle";

        /// <summary>The properties panel's "more actions" button.</summary>
        internal const string PanelMore = "Panel.More";

        /// <summary>The properties panel's entry for the item's full Properties dialog.</summary>
        internal const string PanelPropertiesDialog = "Panel.PropertiesDialog";

        /// <summary>The vertical alignments of a text box in the properties panel.</summary>
        internal const string PanelVerticalAlignTop = "Panel.VerticalAlign.Top";
        internal const string PanelVerticalAlignMiddle = "Panel.VerticalAlign.Middle";
        internal const string PanelVerticalAlignBottom = "Panel.VerticalAlign.Bottom";

        /// <summary>
        /// The start of the icon key of what the properties panel shows the type of: followed by the
        /// RDL element name of a report item ("Textbox", "fyi:Grid"), <see cref="PanelReport"/> or
        /// <see cref="PanelSelection"/>.
        /// </summary>
        internal const string PanelItemPrefix = "Panel.Item.";

        /// <summary>The report itself, shown when nothing is selected.</summary>
        internal const string PanelReport = PanelItemPrefix + "Report";

        /// <summary>Several report items of different types selected together.</summary>
        internal const string PanelSelection = PanelItemPrefix + "Selection";

        // The pages of the dialogs that no command stands for.
        internal const string DialogAppearance = "Dialog.Appearance";
        internal const string DialogBorder = "Dialog.Border";
        internal const string DialogExpression = "Dialog.Expression";
        internal const string DialogFilters = "Dialog.Filters";
        internal const string DialogGrouping = "Dialog.Grouping";
        internal const string DialogInteractivity = "Dialog.Interactivity";
        internal const string DialogList = "Dialog.List";
        internal const string DialogInvalid = "Dialog.Invalid";
        internal const string DialogMaps = "Dialog.Maps";
        internal const string DialogPosition = "Dialog.Position";
        internal const string DialogRows = "Dialog.Rows";
        internal const string DialogSorting = "Dialog.Sorting";
        internal const string DialogValid = "Dialog.Valid";

        /// <summary>
        /// The Lucide icon of each icon key. <see cref="Commands.DesignerCommandIds.ViewToggleTheme"/>
        /// is the switch while a light theme shows (it changes to the dark one).
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> Lucide = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // File menu
            [Ids.FileNew] = "file-plus",
            [Ids.FileOpen] = "folder-open",
            [Ids.FileClose] = "file-x",
            [Ids.WindowCloseAll] = "copy-x",
            [Ids.WindowCloseAllButCurrent] = "copy-minus",
            [Ids.FileSave] = "save",
            [Ids.FileSaveAs] = "save-pen",
            [Ids.FilePrint] = "printer",
            ["Ribbon.Menu.Export"] = "file-output",
            [Ids.FileExportPdf] = "file-text",
            [Ids.FileExportPdfOldStyle] = "file-text",
            [Ids.FileExportTif] = "file-image",
            [Ids.FileExportSvg] = "file-braces",
            [Ids.FileExportCsv] = "file-spreadsheet",
            [Ids.FileExportExcel] = "sheet",
            [Ids.FileExportExcel2007] = "sheet",
            [Ids.FileExportWord] = "file-type",
            [Ids.FileExportRtf] = "file-type",
            [Ids.FileExportPptx] = "presentation",
            [Ids.FileExportXml] = "file-code",
            [Ids.FileExportHtml] = "globe",
            [Ids.FileExportMhtml] = "file-archive",
            ["Ribbon.Menu.RecentFiles"] = "rotate-ccw-clock",
            [Ids.ToolsOptions] = "settings",
            [Ids.HelpHelp] = "circle-question-mark",
            [Ids.HelpSupport] = "life-buoy",
            [Ids.HelpAbout] = "info",
            [Ids.FileExit] = "log-out",

            // Document row
            [Ids.EditUndo] = "undo-2",
            [Ids.EditRedo] = "redo-2",
            [NewReportTab] = "plus",
            [Ids.ViewToggleTheme] = "moon",
            [ThemeSwitchInDarkTheme] = "sun",

            // Home: Clipboard, Font, Alignment
            [Ids.EditPaste] = "clipboard-paste",
            [Ids.EditCut] = "scissors",
            [Ids.EditCopy] = "copy",
            [Ids.EditDelete] = "trash",
            [Ids.EditSelectAll] = "square-dashed-mouse-pointer",
            [Ids.FormatBold] = "letter-b",
            [Ids.FormatItalic] = "italic",
            [Ids.FormatUnderline] = "underline",
            [Ids.FormatTextAlignLeft] = "text-align-start",
            [Ids.FormatTextAlignCenter] = "text-align-center",
            [Ids.FormatTextAlignRight] = "text-align-end",
            ["Ribbon.Group.Padding"] = "square-dashed",
            ["Ribbon.Menu.PaddingLeft"] = "panel-left-dashed",
            ["Ribbon.Menu.PaddingRight"] = "panel-right-dashed",
            ["Ribbon.Menu.PaddingTop"] = "panel-top-dashed",
            ["Ribbon.Menu.PaddingBottom"] = "panel-bottom-dashed",
            [Ids.FormatPaddingLeftIncrease] = "plus",
            [Ids.FormatPaddingLeftDecrease] = "minus",
            [Ids.FormatPaddingLeftZero] = "x",
            [Ids.FormatPaddingRightIncrease] = "plus",
            [Ids.FormatPaddingRightDecrease] = "minus",
            [Ids.FormatPaddingRightZero] = "x",
            [Ids.FormatPaddingTopIncrease] = "plus",
            [Ids.FormatPaddingTopDecrease] = "minus",
            [Ids.FormatPaddingTopZero] = "x",
            [Ids.FormatPaddingBottomIncrease] = "plus",
            [Ids.FormatPaddingBottomDecrease] = "minus",
            [Ids.FormatPaddingBottomZero] = "x",

            // Insert (on Home and on its own tab)
            [Ids.InsertTextbox] = "type",
            [Ids.InsertTable] = "table",
            [Ids.InsertMatrix] = "table-2",
            [Ids.InsertList] = "list",
            [Ids.InsertChart] = "chart-column",
            [Ids.InsertImage] = "image",
            [Ids.InsertSubreport] = "square-square",
            [Ids.InsertRectangle] = "square",
            [Ids.InsertLine] = "slash",
            [Ids.InsertGrid] = "layout-grid",
            ["Ribbon.Menu.More"] = "ellipsis",

            // Home: Arrange; the Layout tab
            ["Ribbon.Group.Align"] = "align-start-vertical",
            [Ids.FormatAlignLefts] = "align-start-vertical",
            [Ids.FormatAlignCenters] = "align-center-vertical",
            [Ids.FormatAlignRights] = "align-end-vertical",
            [Ids.FormatAlignTops] = "align-start-horizontal",
            [Ids.FormatAlignMiddles] = "align-center-horizontal",
            [Ids.FormatAlignBottoms] = "align-end-horizontal",
            ["Ribbon.Menu.SameSize"] = "scaling",
            [Ids.FormatSizeWidth] = "stretch-horizontal",
            [Ids.FormatSizeHeight] = "stretch-vertical",
            [Ids.FormatSizeBoth] = "scaling",
            ["Ribbon.Menu.Spacing"] = "align-horizontal-space-around",
            ["Ribbon.Group.HorizontalSpacing"] = "align-horizontal-space-around",
            [Ids.FormatHorizontalSpacingMakeEqual] = "align-horizontal-space-around",
            [Ids.FormatHorizontalSpacingIncrease] = "arrows-from-axis-dashed-vertical",
            [Ids.FormatHorizontalSpacingDecrease] = "arrows-to-axis-dashed-vertical",
            [Ids.FormatHorizontalSpacingZero] = "align-horizontal-justify-center",
            ["Ribbon.Group.VerticalSpacing"] = "align-vertical-space-around",
            [Ids.FormatVerticalSpacingMakeEqual] = "align-vertical-space-around",
            [Ids.FormatVerticalSpacingIncrease] = "arrows-from-axis-dashed-horizontal",
            [Ids.FormatVerticalSpacingDecrease] = "arrows-to-axis-dashed-horizontal",
            [Ids.FormatVerticalSpacingZero] = "align-vertical-justify-center",
            ["Ribbon.Group.Center"] = "square-dot",
            [Ids.FormatCenterHorizontally] = "square-axis-dashed-vertical",
            [Ids.FormatCenterVertically] = "square-axis-dashed-horizontal",
            [Ids.FormatCenterBoth] = "square-dot",
            [Ids.ViewAlignmentGrid] = "grid-3x3",

            // Home: Editing
            [Ids.EditFind] = "search",
            [Ids.EditFindNext] = "text-search",
            [Ids.EditGoTo] = "corner-down-right",
            [Ids.EditReplace] = "replace",
            [Ids.EditFormatXml] = "list-indent-increase",

            // Views (Home and View)
            [Ids.ViewDesigner] = "pencil-ruler",
            [Ids.ViewRdlText] = "code-xml",
            [Ids.ViewPreview] = "eye",
            [Ids.ViewShowReportInBrowser] = "globe",
            [Ids.ViewPropertiesWindow] = "panel-right",
            [Ids.ViewSelectTool] = "square-dashed-text",
            [Ids.ViewShowExpressions] = "square-function",

            // Data
            ["Ribbon.Menu.DataSets"] = "database",
            [Ids.DataDataSetsNew] = "plus",
            [Ids.DataDataSources] = "plug",
            [Ids.DataCreateSharedDataSource] = "share-2",
            [Ids.DataEmbeddedImages] = "images",
            [Ids.DataReportCode] = "code",
            [Ids.DataModulesClasses] = "package",

            // View: Tools
            [Ids.ToolsValidateRdl] = "file-check",
            [Ids.ToolsDesktopServer] = "server",

            // The properties panel: its own buttons, then the type of what it shows (the same
            // pictures as the Insert commands of those types)
            [PanelMore] = "ellipsis",
            [PanelPropertiesDialog] = "sliders-horizontal",
            [PanelVerticalAlignTop] = "align-vertical-justify-start",
            [PanelVerticalAlignMiddle] = "align-vertical-justify-center",
            [PanelVerticalAlignBottom] = "align-vertical-justify-end",
            [PanelReport] = "file-text",
            [PanelSelection] = "layers",
            [PanelItemPrefix + "Textbox"] = "type",
            [PanelItemPrefix + "Table"] = "table",
            [PanelItemPrefix + "fyi:Grid"] = "layout-grid",
            [PanelItemPrefix + "Matrix"] = "table-2",
            [PanelItemPrefix + "List"] = "list",
            [PanelItemPrefix + "Chart"] = "chart-column",
            [PanelItemPrefix + "Image"] = "image",
            [PanelItemPrefix + "Subreport"] = "square-square",
            [PanelItemPrefix + "Rectangle"] = "square",
            [PanelItemPrefix + "Line"] = "slash",
            [PanelItemPrefix + "CustomReportItem"] = CustomReportItem,

            // the dialogs
            [CustomReportItem] = CustomReportItem,
            [DialogAppearance] = "palette",
            [DialogBorder] = "frame",
            [DialogExpression] = "square-function",
            [DialogFilters] = "funnel",
            [DialogGrouping] = "group",
            [DialogInteractivity] = "mouse-pointer-click",
            [DialogInvalid] = "circle-x",
            [DialogList] = "list",
            [DialogMaps] = "map",
            [DialogPosition] = "move",
            [DialogRows] = "rows-3",
            [DialogSorting] = "arrow-up-down",
            [DialogValid] = "circle-check",
        };

        /// <summary>
        /// The names a host's <see cref="IDesignerIconProvider"/> knew the designer window's icons by
        /// before they were Lucide's: the property names in Properties/Resources.resx, by icon key.
        /// Still asked for, after the key itself, so a host's provider keeps working.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> LegacyNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Ids.FileNew] = "document_new",
            [Ids.FileOpen] = "document_open",
            [Ids.FileSave] = "document_save",
            [Ids.FilePrint] = "document_print",
            [Ids.FileExportCsv] = "csv",
            [Ids.EditCut] = "edit_cut",
            [Ids.EditCopy] = "edit_copy",
            [Ids.EditPaste] = "edit_paste",
            [Ids.EditUndo] = "edit_undo",
            [Ids.FormatBold] = "format_text_bold",
            [Ids.FormatItalic] = "format_text_italic",
            [Ids.FormatUnderline] = "format_text_underline",
            [Ids.FormatTextAlignLeft] = "format_justify_left",
            [Ids.FormatTextAlignCenter] = "format_justify_center",
            [Ids.FormatTextAlignRight] = "format_justify_right",
            [Ids.InsertChart] = "chart",
            [Ids.InsertImage] = "Image",
        };

        /// <summary>The Lucide icon of an icon key; null when it has none.</summary>
        internal static string LucideName(string iconKey)
        {
            if (iconKey == null)
                return null;
            if (Lucide.TryGetValue(iconKey, out string name))
                return name;
            // one insert command per custom report item type, all with the same picture
            if (iconKey.StartsWith(Ids.InsertCustomPrefix, StringComparison.Ordinal))
                return CustomReportItem;
            return null;
        }

        /// <summary>
        /// The names a host's provider is asked for an icon key's picture by, in order: the key
        /// itself, then its <see cref="LegacyNames">older name</see> if it has one.
        /// </summary>
        internal static IEnumerable<string> ProviderNames(string iconKey)
        {
            yield return iconKey;
            if (LegacyNames.TryGetValue(iconKey, out string legacy))
                yield return legacy;
        }

        /// <summary>Every Lucide icon the window can show: what must be embedded, and nothing more.</summary>
        internal static IEnumerable<string> AllLucideNames()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in Lucide.Values)
            {
                if (seen.Add(name))
                    yield return name;
            }
            if (seen.Add(CustomReportItem))
                yield return CustomReportItem;
        }
    }
}
