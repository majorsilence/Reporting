// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

namespace Majorsilence.Reporting.RdlReader
{
    /// <summary>The ids of the report reader's commands. Their names are in RdlReader.resx, as "Command." and the id.</summary>
    internal static class ReaderCommandIds
    {
        internal const string FileOpen = "File.Open";
        internal const string FileClose = "File.Close";
        internal const string FileSaveAs = "File.SaveAs";
        /// <summary>Followed by the id of a format of ViewerExport.</summary>
        internal const string FileExportPrefix = "File.Export.";
        internal const string FilePrint = "File.Print";
        internal const string FileExit = "File.Exit";
        internal const string EditCopy = "Edit.Copy";
        internal const string EditFind = "Edit.Find";
        internal const string EditSelectTool = "Edit.SelectTool";
        internal const string PageFirst = "Page.First";
        internal const string PagePrevious = "Page.Previous";
        internal const string PageNext = "Page.Next";
        internal const string PageLast = "Page.Last";
        internal const string ZoomFitPage = "Zoom.FitPage";
        internal const string ZoomFitWidth = "Zoom.FitWidth";
        internal const string ZoomActualSize = "Zoom.ActualSize";
        internal const string ZoomOut = "Zoom.Out";
        internal const string ZoomIn = "Zoom.In";
        internal const string ZoomTo = "Zoom.To";
        internal const string LayoutSinglePage = "Layout.SinglePage";
        internal const string LayoutContinuous = "Layout.Continuous";
        internal const string LayoutFacing = "Layout.Facing";
        internal const string LayoutContinuousFacing = "Layout.ContinuousFacing";
        internal const string ViewDocumentMap = "View.DocumentMap";
        internal const string ViewThumbnails = "View.Thumbnails";
        internal const string ViewParameters = "View.Parameters";
        internal const string ViewWarnings = "View.Warnings";
        internal const string ViewToggleTheme = "View.ToggleTheme";
        internal const string WindowCloseAll = "Window.CloseAll";
        internal const string HelpAbout = "Help.About";
    }
}
