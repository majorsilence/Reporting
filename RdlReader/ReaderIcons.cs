// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Icons;
using Ids = Majorsilence.Reporting.RdlReader.ReaderCommandIds;

namespace Majorsilence.Reporting.RdlReader
{
    /// <summary>
    /// The pictures of the reader's commands: Lucide icons, all of them embedded in the viewer's
    /// assembly, where most are shown too.
    /// </summary>
    internal static class ReaderIcons
    {
        /// <summary>The button that opens a report, after the last tab.</summary>
        internal const string OpenTab = "Tab.Open";

        /// <summary>The light/dark switch in a dark theme: it shows the theme it changes to.</summary>
        internal const string ThemeSwitchInDarkTheme = Ids.ViewToggleTheme + ".Dark";

        internal const string ExportMenu = "Ribbon.Menu.Export";
        internal const string RecentFilesMenu = "Ribbon.Menu.RecentFiles";

        /// <summary>The Lucide icon of each command and drop-down that has one.</summary>
        internal static readonly IReadOnlyDictionary<string, string> Lucide = Build();

        private static Dictionary<string, string> Build()
        {
            IReadOnlyDictionary<string, string> viewer = ViewerIcons.Lucide;
            var icons = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Ids.FileOpen] = viewer[ViewerIcons.Open],
                [Ids.FileClose] = "file-x",
                [Ids.FileSaveAs] = viewer[ViewerIcons.Export],
                [ExportMenu] = viewer[ViewerIcons.Export],
                [Ids.FilePrint] = viewer[ViewerIcons.Print],
                [Ids.FileExit] = "log-out",
                [RecentFilesMenu] = "rotate-ccw-clock",
                [Ids.EditCopy] = viewer[ViewerIcons.Copy],
                [Ids.EditFind] = viewer[ViewerIcons.Find],
                [Ids.EditSelectTool] = viewer[ViewerIcons.SelectTool],
                [Ids.PageFirst] = viewer[ViewerIcons.FirstPage],
                [Ids.PagePrevious] = viewer[ViewerIcons.PreviousPage],
                [Ids.PageNext] = viewer[ViewerIcons.NextPage],
                [Ids.PageLast] = viewer[ViewerIcons.LastPage],
                [Ids.ZoomFitPage] = viewer[ViewerIcons.FitPage],
                [Ids.ZoomFitWidth] = viewer[ViewerIcons.FitWidth],
                [Ids.ZoomActualSize] = viewer[ViewerIcons.ActualSize],
                [Ids.ZoomOut] = viewer[ViewerIcons.ZoomOut],
                [Ids.ZoomIn] = viewer[ViewerIcons.ZoomIn],
                [Ids.ViewDocumentMap] = viewer[ViewerIcons.DocumentMap],
                [Ids.ViewThumbnails] = viewer[ViewerIcons.Thumbnails],
                [Ids.ViewParameters] = viewer[ViewerIcons.Parameters],
                [Ids.ViewWarnings] = viewer[ViewerIcons.Warnings],
                [Ids.ViewToggleTheme] = "moon",
                [ThemeSwitchInDarkTheme] = "sun",
                [OpenTab] = "plus",
                [Ids.WindowCloseAll] = "copy-x",
                [Ids.HelpAbout] = "info",
            };
            foreach (ViewerExport.Format format in ViewerExport.Formats())
                icons[Ids.FileExportPrefix + format.Id] = viewer[format.IconKey];
            return icons;
        }
    }
}
