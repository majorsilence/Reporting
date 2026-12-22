// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

namespace Majorsilence.Reporting.RdlDesign.Commands
{
    /// <summary>
    /// The ids of the designer's commands. An id names the action, not the control that asks for
    /// it: Save in the File menu, the Save button beside the document tabs and the tab's Save menu all
    /// use "File.Save".
    /// </summary>
    internal static class DesignerCommandIds
    {
        public const string FileNew = "File.New";
        public const string FileOpen = "File.Open";
        public const string FileClose = "File.Close";
        public const string FileSave = "File.Save";
        public const string FileSaveAs = "File.SaveAs";
        public const string FilePrint = "File.Print";
        public const string FileExit = "File.Exit";

        /// <summary>Prefix of the export commands: one per format.</summary>
        public const string FileExportPrefix = "File.Export.";
        public const string FileExportPdf = "File.Export.Pdf";
        public const string FileExportPdfOldStyle = "File.Export.PdfOldStyle";
        public const string FileExportTif = "File.Export.Tif";
        public const string FileExportSvg = "File.Export.Svg";
        public const string FileExportCsv = "File.Export.Csv";
        public const string FileExportExcel = "File.Export.Excel";
        public const string FileExportExcel2007 = "File.Export.Excel2007";
        public const string FileExportWord = "File.Export.Word";
        public const string FileExportRtf = "File.Export.Rtf";
        public const string FileExportPptx = "File.Export.Pptx";
        public const string FileExportXml = "File.Export.Xml";
        public const string FileExportHtml = "File.Export.Html";
        public const string FileExportMhtml = "File.Export.Mhtml";

        public const string EditUndo = "Edit.Undo";
        public const string EditRedo = "Edit.Redo";
        public const string EditCut = "Edit.Cut";
        public const string EditCopy = "Edit.Copy";
        public const string EditPaste = "Edit.Paste";
        public const string EditDelete = "Edit.Delete";
        public const string EditSelectAll = "Edit.SelectAll";
        public const string EditFind = "Edit.Find";
        public const string EditFindNext = "Edit.FindNext";
        public const string EditReplace = "Edit.Replace";
        public const string EditGoTo = "Edit.GoTo";
        public const string EditFormatXml = "Edit.FormatXml";

        public const string ViewDesigner = "View.Designer";
        public const string ViewRdlText = "View.RdlText";
        public const string ViewPreview = "View.Preview";
        public const string ViewShowReportInBrowser = "View.ShowReportInBrowser";
        public const string ViewPropertiesWindow = "View.PropertiesWindow";
        public const string ViewSelectTool = "View.SelectTool";
        public const string ViewAlignmentGrid = "View.AlignmentGrid";
        public const string ViewShowExpressions = "View.ShowExpressions";
        public const string ViewToggleTheme = "View.ToggleTheme";

        public const string ViewUnitsInches = "View.Units.Inches";
        public const string ViewUnitsCentimeters = "View.Units.Centimeters";
        public const string ViewUnitsMillimeters = "View.Units.Millimeters";

        public const string InsertChart = "Insert.Chart";
        public const string InsertGrid = "Insert.Grid";
        public const string InsertImage = "Insert.Image";
        public const string InsertLine = "Insert.Line";
        public const string InsertList = "Insert.List";
        public const string InsertMatrix = "Insert.Matrix";
        public const string InsertRectangle = "Insert.Rectangle";
        public const string InsertSubreport = "Insert.Subreport";
        public const string InsertTable = "Insert.Table";
        public const string InsertTextbox = "Insert.Textbox";

        /// <summary>Prefix of the commands for the custom report items found in the engine's configuration.</summary>
        public const string InsertCustomPrefix = "Insert.Custom.";

        public const string DataDataSetsNew = "Data.DataSets.New";
        public const string DataDataSources = "Data.DataSources";
        public const string DataEmbeddedImages = "Data.EmbeddedImages";
        public const string DataReportCode = "Data.ReportCode";
        public const string DataModulesClasses = "Data.ModulesClasses";
        public const string DataCreateSharedDataSource = "Data.CreateSharedDataSource";

        public const string FormatBold = "Format.Bold";
        public const string FormatItalic = "Format.Italic";
        public const string FormatUnderline = "Format.Underline";
        public const string FormatTextAlignLeft = "Format.TextAlign.Left";
        public const string FormatTextAlignCenter = "Format.TextAlign.Center";
        public const string FormatTextAlignRight = "Format.TextAlign.Right";

        public const string FormatAlignLefts = "Format.Align.Lefts";
        public const string FormatAlignCenters = "Format.Align.Centers";
        public const string FormatAlignRights = "Format.Align.Rights";
        public const string FormatAlignTops = "Format.Align.Tops";
        public const string FormatAlignMiddles = "Format.Align.Middles";
        public const string FormatAlignBottoms = "Format.Align.Bottoms";

        public const string FormatSizeWidth = "Format.Size.Width";
        public const string FormatSizeHeight = "Format.Size.Height";
        public const string FormatSizeBoth = "Format.Size.Both";

        public const string FormatHorizontalSpacingMakeEqual = "Format.HorizontalSpacing.MakeEqual";
        public const string FormatHorizontalSpacingIncrease = "Format.HorizontalSpacing.Increase";
        public const string FormatHorizontalSpacingDecrease = "Format.HorizontalSpacing.Decrease";
        public const string FormatHorizontalSpacingZero = "Format.HorizontalSpacing.Zero";

        public const string FormatVerticalSpacingMakeEqual = "Format.VerticalSpacing.MakeEqual";
        public const string FormatVerticalSpacingIncrease = "Format.VerticalSpacing.Increase";
        public const string FormatVerticalSpacingDecrease = "Format.VerticalSpacing.Decrease";
        public const string FormatVerticalSpacingZero = "Format.VerticalSpacing.Zero";

        public const string FormatPaddingLeftIncrease = "Format.Padding.Left.Increase";
        public const string FormatPaddingLeftDecrease = "Format.Padding.Left.Decrease";
        public const string FormatPaddingLeftZero = "Format.Padding.Left.Zero";
        public const string FormatPaddingRightIncrease = "Format.Padding.Right.Increase";
        public const string FormatPaddingRightDecrease = "Format.Padding.Right.Decrease";
        public const string FormatPaddingRightZero = "Format.Padding.Right.Zero";
        public const string FormatPaddingTopIncrease = "Format.Padding.Top.Increase";
        public const string FormatPaddingTopDecrease = "Format.Padding.Top.Decrease";
        public const string FormatPaddingTopZero = "Format.Padding.Top.Zero";
        public const string FormatPaddingBottomIncrease = "Format.Padding.Bottom.Increase";
        public const string FormatPaddingBottomDecrease = "Format.Padding.Bottom.Decrease";
        public const string FormatPaddingBottomZero = "Format.Padding.Bottom.Zero";

        public const string FormatCenterHorizontally = "Format.Center.Horizontally";
        public const string FormatCenterVertically = "Format.Center.Vertically";
        public const string FormatCenterBoth = "Format.Center.Both";

        public const string ToolsValidateRdl = "Tools.ValidateRdl";
        public const string ToolsDesktopServer = "Tools.DesktopServer";
        public const string ToolsOptions = "Tools.Options";

        public const string WindowCloseAll = "Window.CloseAll";
        public const string WindowCloseAllButCurrent = "Window.CloseAllButCurrent";

        public const string HelpHelp = "Help.Help";
        public const string HelpSupport = "Help.Support";
        public const string HelpAbout = "Help.About";
    }
}
