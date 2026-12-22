// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>The ids of the map designer's commands. Their names are in MapFile.resx, as "Command." and the id.</summary>
    internal static class MapCommandIds
    {
        internal const string FileNew = "File.New";
        internal const string FileOpen = "File.Open";
        internal const string FileSave = "File.Save";
        internal const string FileSaveAs = "File.SaveAs";
        internal const string FileImport = "File.Import";
        internal const string FileExit = "File.Exit";
        internal const string EditUndo = "Edit.Undo";
        internal const string EditCut = "Edit.Cut";
        internal const string EditCopy = "Edit.Copy";
        internal const string EditPaste = "Edit.Paste";
        internal const string EditDelete = "Edit.Delete";
        internal const string EditSelectAll = "Edit.SelectAll";
        internal const string ToolSelect = "Tool.Select";
        internal const string ToolPolygon = "Tool.Polygon";
        internal const string ToolLine = "Tool.Line";
        internal const string ToolText = "Tool.Text";
        internal const string ShapesFindByKey = "Shapes.FindByKey";
        internal const string ShapesReducePoints = "Shapes.ReducePoints";
        /// <summary>Followed by one of <see cref="SizeSteps"/>.</summary>
        internal const string ShapesShrinkPrefix = "Shapes.Shrink";
        /// <summary>Followed by one of <see cref="SizeSteps"/>.</summary>
        internal const string ShapesGrowPrefix = "Shapes.Grow";
        internal const string BackgroundSetImage = "Background.SetImage";
        internal const string ZoomFitMap = "Zoom.FitMap";
        internal const string ZoomOut = "Zoom.Out";
        internal const string ZoomIn = "Zoom.In";
        internal const string ZoomActualSize = "Zoom.ActualSize";
        internal const string ViewShapesPanel = "View.ShapesPanel";
        internal const string ViewPropertiesPanel = "View.PropertiesPanel";
        internal const string ViewToggleTheme = "View.ToggleTheme";
        internal const string HelpHelp = "Help.Help";
        internal const string HelpSupport = "Help.Support";
        internal const string HelpAbout = "Help.About";

        /// <summary>By how many percent the selected polygons can be shrunk or grown.</summary>
        internal static readonly int[] SizeSteps = { 10, 20, 30, 40, 50 };
    }
}
