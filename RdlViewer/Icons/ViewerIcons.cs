// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;

namespace Majorsilence.Reporting.RdlViewer.Icons
{
    /// <summary>
    /// Which picture the viewer and its toolbar show for what: the one table to change to give a
    /// button another icon. The report reader shows the same pictures for the same things.
    /// </summary>
    internal static class ViewerIcons
    {
        // The icon keys, which are also the names of the toolbar's items.
        internal const string Open = "Viewer.Open";
        internal const string Export = "Viewer.Export";
        internal const string ExportPrefix = "Viewer.Export.";     // followed by the file extension
        internal const string Print = "Viewer.Print";
        internal const string FirstPage = "Viewer.FirstPage";
        internal const string PreviousPage = "Viewer.PreviousPage";
        internal const string NextPage = "Viewer.NextPage";
        internal const string LastPage = "Viewer.LastPage";
        internal const string ZoomOut = "Viewer.ZoomOut";
        internal const string ZoomIn = "Viewer.ZoomIn";
        internal const string FitPage = "Viewer.FitPage";
        internal const string FitWidth = "Viewer.FitWidth";
        internal const string ActualSize = "Viewer.ActualSize";
        internal const string Find = "Viewer.Find";
        internal const string FindPrevious = "Viewer.FindPrevious";
        internal const string FindNext = "Viewer.FindNext";
        internal const string SelectTool = "Viewer.SelectTool";
        internal const string DocumentMap = "Viewer.DocumentMap";
        internal const string Thumbnails = "Viewer.Thumbnails";
        internal const string Parameters = "Viewer.Parameters";
        internal const string HideParameters = "Viewer.HideParameters";
        internal const string ShowParameters = "Viewer.ShowParameters";
        internal const string Warnings = "Viewer.Warnings";
        internal const string Run = "Viewer.Run";
        internal const string TryAgain = "Viewer.TryAgain";
        internal const string Copy = "Viewer.Copy";
        internal const string Close = "Viewer.Close";
        internal const string NoReport = "Viewer.NoReport";

        /// <summary>The Lucide icon of each icon key.</summary>
        internal static readonly IReadOnlyDictionary<string, string> Lucide = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Open] = "folder-open",
            [Export] = "file-output",
            [ExportPrefix + "pdf"] = "file-text",
            [ExportPrefix + "xml"] = "file-code",
            [ExportPrefix + "html"] = "globe",
            [ExportPrefix + "mht"] = "file-archive",
            [ExportPrefix + "csv"] = "file-spreadsheet",
            [ExportPrefix + "rtf"] = "file-type",
            [ExportPrefix + "docx"] = "file-type",
            [ExportPrefix + "xlsx"] = "sheet",
            [ExportPrefix + "tif"] = "file-image",
            [ExportPrefix + "svg"] = "file-braces",
            [ExportPrefix + "pptx"] = "presentation",
            [Print] = "printer",
            [FirstPage] = "chevron-first",
            [PreviousPage] = "chevron-left",
            [NextPage] = "chevron-right",
            [LastPage] = "chevron-last",
            [ZoomOut] = "zoom-out",
            [ZoomIn] = "zoom-in",
            [FitPage] = "fullscreen",
            [FitWidth] = "move-horizontal",
            [ActualSize] = "ratio",
            [Find] = "search",
            [FindPrevious] = "chevron-up",
            [FindNext] = "chevron-down",
            [SelectTool] = "square-dashed-text",
            [DocumentMap] = "list-tree",
            [Thumbnails] = "gallery-vertical-end",
            [Parameters] = "sliders-horizontal",
            [HideParameters] = "chevron-up",
            [ShowParameters] = "chevron-down",
            [Warnings] = "triangle-exclamation-point",
            [Run] = "play",
            [TryAgain] = "rotate-cw",
            [Copy] = "copy",
            [Close] = "x",
            [NoReport] = "file",
        };

        /// <summary>
        /// The icons the viewer itself does not show but the designer and the reader both do: kept
        /// here, where both find them, so that neither ships its own copy.
        /// </summary>
        internal static readonly IReadOnlyList<string> SharedByDesignerAndReader = new[]
        {
            "copy-x", "file-x", "info", "log-out", "moon", "plus", "rotate-ccw-clock", "sun",
        };

        /// <summary>The icons embedded in this assembly.</summary>
        internal static LucideIconSet Set { get; } = new LucideIconSet(
            typeof(ViewerIcons).Assembly, "Majorsilence.Reporting.RdlViewer.Icons.Lucide.");

        /// <summary>The picture of an icon key; null when it has none.</summary>
        internal static Bitmap Render(string iconKey, int logicalSize, float scale, Color color) =>
            iconKey != null && Lucide.TryGetValue(iconKey, out string name) ? Set.Render(name, logicalSize, scale, color) : null;
    }
}
