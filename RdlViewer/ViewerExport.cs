// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Resources;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// Opening, printing and saving a viewer's report with the dialogs those need: what the viewer's
    /// toolbar and the report reader both offer.
    /// </summary>
    internal static class ViewerExport
    {
        /// <summary>A format a report can be saved in.</summary>
        internal sealed class Format
        {
            /// <summary>The file extension, without its dot.</summary>
            public string Extension { get; init; }

            public OutputPresentationType Type { get; init; }

            /// <summary>What it is called: "PDF files".</summary>
            public string Name { get; init; }

            /// <summary>Its part of a file dialog's filter.</summary>
            public string Filter { get; init; }

            /// <summary>Tells the two kinds of .xlsx apart; the extension otherwise.</summary>
            public string Id => Type == OutputPresentationType.ExcelTableOnly ? Extension + ".Table" : Extension;

            /// <summary>The icon key of its picture (see <see cref="ViewerIcons"/>).</summary>
            public string IconKey => ViewerIcons.ExportPrefix + Extension;
        }

        /// <summary>
        /// The formats, in the order of the save dialog's filter, which names them in the user's language
        /// (<c>RdlViewer_menuFileSaveAs_Click_FilesFilter</c>).
        /// </summary>
        internal static IReadOnlyList<Format> Formats()
        {
            string[] parts = Strings.RdlViewer_menuFileSaveAs_Click_FilesFilter.Split('|');
            var formats = new List<Format>();
            bool workbook = false;
            for (int i = 0; i + 1 < parts.Length; i += 2)
            {
                string extension = parts[i + 1].TrimStart('*', '.');
                if (TypeOf(extension) is not { } type)
                    continue;
                if (extension == "xlsx" && !workbook)
                {
                    // two entries have this extension: the first saves the report's tables only
                    type = OutputPresentationType.ExcelTableOnly;
                    workbook = true;
                }
                int name = parts[i].IndexOf(" (*.", StringComparison.Ordinal);
                formats.Add(new Format
                {
                    Extension = extension,
                    Type = type,
                    Name = name > 0 ? parts[i].Substring(0, name) : parts[i],
                    Filter = parts[i] + "|" + parts[i + 1],
                });
            }
            return formats;
        }

        /// <summary>What a file with this extension is saved as; null when a report cannot be.</summary>
        internal static OutputPresentationType? TypeOf(string extension) => extension?.TrimStart('.').ToLowerInvariant() switch
        {
            "pdf" => OutputPresentationType.PDF,
            "xml" => OutputPresentationType.XML,
            "html" or "htm" => OutputPresentationType.HTML,
            "csv" => OutputPresentationType.CSV,
            "rtf" => OutputPresentationType.RTF,
            "docx" => OutputPresentationType.Word,
            "mht" or "mhtml" => OutputPresentationType.MHTML,
            "xlsx" => OutputPresentationType.Excel2007,
            "tif" or "tiff" => OutputPresentationType.TIF,
            "svg" => OutputPresentationType.SVG,        // one file per page: name.svg, name2.svg, ...
            "pptx" => OutputPresentationType.PPTX,      // one slide per page
            _ => null,
        };

        /// <summary>
        /// Asks where to save a viewer's report, and saves it: in <paramref name="format"/>, or in the one
        /// the user chooses when that is null. Says so when it cannot be.
        /// </summary>
        /// <param name="viewer">The viewer.</param>
        /// <param name="owner">The window the dialogs belong to.</param>
        /// <param name="format">The format; null to let the user choose.</param>
        /// <param name="refine">Asked for the type to save as, given the one chosen (colour or black and white, say); null from it saves nothing.</param>
        /// <returns>True when it was saved.</returns>
        internal static async Task<bool> SaveAsync(RdlViewer viewer, Form owner, Format format = null,
            Func<OutputPresentationType, OutputPresentationType?> refine = null)
        {
            IReadOnlyList<Format> formats = Formats();
            using var dialog = new SaveFileDialog
            {
                Filter = format != null ? format.Filter : string.Join("|", formats.Select(f => f.Filter)),
                FilterIndex = 1,
                FileName = FileName(viewer) + "." + (format?.Extension ?? "pdf"),
            };
            if (viewer.SourceFile != null && !OperatingSystem.IsBrowser())
                dialog.InitialDirectory = Path.GetDirectoryName(viewer.SourceFile.LocalPath);
            if (await dialog.ShowDialogAsync(owner) != DialogResult.OK)
                return false;

            OutputPresentationType? type = TypeOf(Path.GetExtension(dialog.FileName));
            if (type == null)
            {
                await MessageBox.ShowAsync(owner, string.Format(Strings.Viewer_InvalidFileType_Message, dialog.FileName,
                        string.Join(", ", formats.Select(f => f.Extension.ToUpperInvariant()).Distinct())),
                    Strings.Viewer_InvalidFileType_Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (type == OutputPresentationType.Excel2007)
            {
                // the extension does not say which of the two workbooks is meant; the choice does
                int chosen = dialog.FilterIndex - 1;
                Format picked = format ?? (chosen >= 0 && chosen < formats.Count ? formats[chosen] : null);
                if (picked != null && picked.Type == OutputPresentationType.ExcelTableOnly)
                    type = picked.Type;
            }

            if (refine != null)
                type = refine(type.Value);
            if (type == null)
                return false;

            return await Try(owner, Strings.Viewer_Export, async () =>
            {
                if (Path.IsPathRooted(dialog.FileName))
                {
                    await viewer.SaveAs(dialog.FileName, type.Value);
                    return true;
                }
                // The browser and phones give the file a name but no path: it is written through the dialog.
                // Rendered first, so that a report that cannot be saved does not leave an empty file.
                using var report = new MemoryStream();
                await viewer.SaveAs(report, type.Value);
                report.Position = 0;
                await using Stream file = await dialog.OpenFileAsync();
                await report.CopyToAsync(file);
                return true;
            });
        }

        /// <summary>Prints a viewer's report by way of the print dialog; says so when it cannot be.</summary>
        /// <returns>True when it was printed.</returns>
        internal static Task<bool> PrintAsync(RdlViewer viewer, Form owner) =>
            Try(owner, Strings.Viewer_Print, () => viewer.PrintWithDialog(owner));

        private static async Task<bool> Try(Form owner, string what, Func<Task<bool>> work)
        {
            try
            {
                return await work();
            }
            catch (OperationCanceledException)
            {
                return false;       // the user cancelled the report's run: no news to them
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(owner, ex.Message, what, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        // The file the report came from, or the report's name; "report" when it has neither, since a browser
        // saves without asking and would otherwise name the file by its extension alone.
        private static string FileName(RdlViewer viewer)
        {
            string name = viewer.SourceFile != null ? Path.GetFileNameWithoutExtension(viewer.SourceFile.LocalPath) : viewer.ReportName;
            return string.IsNullOrWhiteSpace(name) ? "report" : string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
        }
    }
}
