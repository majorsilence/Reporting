// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Ids = Majorsilence.Reporting.RdlMapFile.MapCommandIds;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>
    /// The pictures of the map designer's commands and shapes: Lucide icons, the viewer's where it has
    /// them and otherwise those embedded in this assembly.
    /// </summary>
    internal static class MapIcons
    {
        /// <summary>The button that starts a new map, after the tab of the open one.</summary>
        internal const string NewTab = "Tab.New";

        /// <summary>The light/dark switch in a dark theme: it shows the theme it changes to.</summary>
        internal const string ThemeSwitchInDarkTheme = Ids.ViewToggleTheme + ".Dark";

        internal const string ShrinkMenu = "Ribbon.Menu.Shrink";
        internal const string GrowMenu = "Ribbon.Menu.Grow";

        /// <summary>The Lucide icon of each command, drop-down and kind of shape that has one.</summary>
        internal static readonly IReadOnlyDictionary<string, string> Lucide = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Ids.FileNew] = "file-plus",
            [NewTab] = "plus",
            [Ids.FileOpen] = "folder-open",
            [Ids.FileSave] = "save",
            [Ids.FileSaveAs] = "save-pen",
            [Ids.FileImport] = "import",
            [Ids.FileExit] = "log-out",
            [Ids.EditUndo] = "undo-2",
            [Ids.EditCut] = "scissors",
            [Ids.EditCopy] = "copy",
            [Ids.EditPaste] = "clipboard-paste",
            [Ids.EditDelete] = "trash",
            [Ids.EditSelectAll] = "square-dashed-mouse-pointer",
            [Ids.ToolSelect] = "mouse-pointer-2",
            [Ids.ToolPolygon] = "pentagon",
            [Ids.ToolLine] = "slash",
            [Ids.ToolText] = "type",
            [Ids.ShapesFindByKey] = "key-round",
            [Ids.ShapesReducePoints] = "waypoints",
            [ShrinkMenu] = "shrink",
            [GrowMenu] = "expand",
            [Ids.BackgroundSetImage] = "image",
            [Ids.ZoomFitMap] = "fullscreen",
            [Ids.ZoomOut] = "zoom-out",
            [Ids.ZoomIn] = "zoom-in",
            [Ids.ZoomActualSize] = "ratio",
            [Ids.ViewShapesPanel] = "shapes",
            [Ids.ViewPropertiesPanel] = "panel-right",
            [Ids.ViewToggleTheme] = "moon",
            [ThemeSwitchInDarkTheme] = "sun",
            [Ids.HelpHelp] = "circle-question-mark",
            [Ids.HelpSupport] = "life-buoy",
            [Ids.HelpAbout] = "info",
        };

        /// <summary>The icons of this assembly, and the viewer's for what is not among them.</summary>
        internal static LucideIconSet Set { get; } = new LucideIconSet(
            typeof(MapIcons).Assembly, "Majorsilence.Reporting.RdlMapFile.Icons.Lucide.", ViewerIcons.Set);

        /// <summary>The picture of an icon key; null when it has none.</summary>
        internal static Bitmap Render(string iconKey, int logicalSize, float scale, Color color) =>
            iconKey != null && Lucide.TryGetValue(iconKey, out string name) ? Set.Render(name, logicalSize, scale, color) : null;

        /// <summary>The picture of an icon key, sharp where a control is shown.</summary>
        internal static Bitmap Render(Control control, string iconKey, int logicalSize, Color color) =>
            Render(iconKey, logicalSize, ChromePalette.Scale(control), color);

        /// <summary>The icon key of a kind of shape ("Polygon", "Lines" or "Text"): that of the tool that draws it.</summary>
        internal static string OfShape(string element) =>
            element == "Polygon" ? Ids.ToolPolygon : element == "Lines" ? Ids.ToolLine : element == "Text" ? Ids.ToolText : null;
    }
}
