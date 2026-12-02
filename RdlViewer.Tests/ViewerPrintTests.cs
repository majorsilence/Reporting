// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Majorsilence.Forms.Printing;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // Printing draws each report page through PageDrawing onto Majorsilence.Forms' PrintDocument. These
    // print to a PDF file (PrinterSettings.PrintToFile) so no printer is needed, then read the PDF's page
    // tree back: how many pages, what size, and whether anything was drawn on them.
    [TestFixture]
    public class ViewerPrintTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string pageWidth, string pageHeight, int pages) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>4in</Width>
  <PageWidth>{pageWidth}</PageWidth>
  <PageHeight>{pageHeight}</PageHeight>
  <TopMargin>0.5in</TopMargin><LeftMargin>0.5in</LeftMargin><BottomMargin>0.5in</BottomMargin><RightMargin>0.5in</RightMargin>
  <Body>
    <Height>1in</Height>
    <ReportItems>
      {string.Concat(Enumerable.Range(1, pages).Select(i => $@"<Rectangle Name=""Block{i}""><Top>{(i - 1) * 0.5}in</Top><Left>0in</Left><Width>3in</Width><Height>0.25in</Height>{(i < pages ? "<PageBreakAtEnd>true</PageBreakAtEnd>" : "")}<ReportItems><Textbox Name=""Page{i}""><Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>0.25in</Height><Value>Page {i} of the printed report</Value><Style><FontSize>14pt</FontSize></Style></Textbox></ReportItems></Rectangle>"))}
    </ReportItems>
  </Body>
</Report>";

        private static async Task<RdlViewer> LoadViewer(string rdl)
        {
            var viewer = new RdlViewer { ShowWaitDialog = false };
            await viewer.SetSourceRdl(rdl);
            await viewer.EnsureRendered();
            return viewer;
        }

        private static string TempPdf() => Path.Combine(Path.GetTempPath(), "print-" + Guid.NewGuid().ToString("N") + ".pdf");

        private static async Task<string> PrintToFile(RdlViewer viewer, Action<PrintDocument> configure = null)
        {
            string file = TempPdf();
            using PrintDocument pd = await viewer.CreatePrintDocument();
            pd.PrinterSettings.PrintToFile = true;
            pd.PrinterSettings.PrintFileName = file;
            configure?.Invoke(pd);
            await viewer.Print(pd);
            return file;
        }

        // The page objects of a PDF and their MediaBoxes (Skia writes the page dictionaries uncompressed).
        private static (int Count, double Width, double Height) PdfPages(string file)
        {
            string pdf = Encoding.Latin1.GetString(File.ReadAllBytes(file));
            int count = Regex.Matches(pdf, @"/Type\s*/Page\b(?!s)").Count;
            Match box = Regex.Match(pdf, @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
            return (count, double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(box.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        [Test]
        public async Task Print_AllPages_PrintsEveryPageAtTheReportsPaperSize()
        {
            using RdlViewer viewer = await LoadViewer(Report("8.5in", "11in", 3));
            Assert.That(viewer.PageCount, Is.EqualTo(3), "fixture renders three pages");

            string file = await PrintToFile(viewer);
            try
            {
                var (count, width, height) = PdfPages(file);
                Assert.That(count, Is.EqualTo(3));
                Assert.That(width, Is.EqualTo(612).Within(1), "8.5in wide");
                Assert.That(height, Is.EqualTo(792).Within(1), "11in high");
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public async Task Print_LandscapeReport_PrintsLandscapePages()
        {
            using RdlViewer viewer = await LoadViewer(Report("297mm", "210mm", 1));

            using (PrintDocument pd = await viewer.CreatePrintDocument())
            {
                Assert.That(pd.DefaultPageSettings.Landscape, Is.True);
                Assert.That(pd.DefaultPageSettings.PaperSize.Width, Is.EqualTo(827).Within(1), "A4 sheet, 8.27in");
                Assert.That(pd.DefaultPageSettings.PaperSize.Height, Is.EqualTo(1169).Within(1), "A4 sheet, 11.69in");
            }

            string file = await PrintToFile(viewer);
            try
            {
                var (_, width, height) = PdfPages(file);
                Assert.That(width, Is.GreaterThan(height), "the printed page is turned");
                Assert.That(width, Is.EqualTo(842).Within(1));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public async Task Print_SomePages_PrintsOnlyThatRange()
        {
            using RdlViewer viewer = await LoadViewer(Report("8.5in", "11in", 3));

            string file = await PrintToFile(viewer, pd =>
            {
                pd.PrinterSettings.PrintRange = PrintRange.SomePages;
                pd.PrinterSettings.FromPage = 2;
                pd.PrinterSettings.ToPage = 3;
            });
            try
            {
                Assert.That(PdfPages(file).Count, Is.EqualTo(2));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public async Task Print_CurrentPage_PrintsOnePage()
        {
            using RdlViewer viewer = await LoadViewer(Report("8.5in", "11in", 3));

            string file = await PrintToFile(viewer, pd => pd.PrinterSettings.PrintRange = PrintRange.CurrentPage);
            try
            {
                Assert.That(PdfPages(file).Count, Is.EqualTo(1));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public async Task Print_DrawsTheReport_NotBlankPages()
        {
            using RdlViewer viewer = await LoadViewer(Report("8.5in", "11in", 1));
            string printed = await PrintToFile(viewer);

            // The same page with nothing drawn on it, for comparison.
            string blank = TempPdf();
            using (var pd = new PrintDocument())
            {
                pd.PrinterSettings.PrintToFile = true;
                pd.PrinterSettings.PrintFileName = blank;
                pd.PrintPage += (s, e) => e.HasMorePages = false;
                pd.Print();
            }

            try
            {
                Assert.That(new FileInfo(printed).Length, Is.GreaterThan(new FileInfo(blank).Length + 1000),
                    "the printed page carries the report's text (a font and a content stream)");
            }
            finally
            {
                File.Delete(printed);
                File.Delete(blank);
            }
        }
    }
}
