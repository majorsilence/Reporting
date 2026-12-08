using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A chart on a page is a picture of it drawn at three times its layout's 96 pixels to the inch,
    /// fitted to the chart's box: at 96 dpi a printed chart's hairlines were blurred grey bands.
    /// </summary>
    [TestFixture]
    public class ChartPrintResolutionTests
    {
        private static async Task<Report> Load()
        {
            Uri folder = GeneralUtils.ReportsFolder();
            Directory.SetCurrentDirectory(folder.LocalPath);
            RdlEngineConfig.RdlEngineConfigInit();
            var parser = new RDLParser(File.ReadAllText(new Uri(folder, "ChartTypes.rdl").LocalPath)) { Folder = folder.LocalPath };
            Report report = await parser.Parse();
            report.Folder = folder.LocalPath;
            await report.RunGetData();
            return report;
        }

        [Test]
        public async Task AChartOnAPage_IsDrawnAtThreeTimesItsLayout_AndFittedToItsBox()
        {
            Report report = await Load();
            Pages pages = await report.BuildPages();
            var charts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageImage>().ToList();

            Assert.That(charts, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (PageImage chart in charts)
                {
                    // The box in points, at 96 pixels to the inch, three times over; the layout is in whole pixels.
                    Assert.That(chart.SamplesW, Is.EqualTo(chart.W * 96f / 72f * 3).Within(3), "width");
                    Assert.That(chart.SamplesH, Is.EqualTo(chart.H * 96f / 72f * 3).Within(3), "height");
                    Assert.That(chart.Sizing, Is.EqualTo(ImageSizingEnum.Fit));
                }
            });
        }

        [Test]
        public async Task AChartInHtml_KeepsItsLayoutsSize()
        {
            Report report = await Load();
            using var ms = new MemoryStreamGen();
            await report.RunRender(ms, OutputPresentationType.HTML);
            string html = ms.GetText();
            var first = System.Text.RegularExpressions.Regex.Match(html, "src=\"data:image/png;base64,([^\"]+)\"");
            Assert.That(first.Success, Is.True);
            byte[] png = Convert.FromBase64String(first.Groups[1].Value);
            // A PNG's width is the big-endian Int32 at byte 16.
            int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            Assert.That(width, Is.LessThan(600), "a chart about three inches wide, at 96 pixels to the inch");
        }
    }
}
