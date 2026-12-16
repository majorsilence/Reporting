using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;

namespace ReportTests
{
    /// <summary>
    /// A Double border in the PDF is two lines, each a third of BorderWidth, a third apart and
    /// centred on the edge, as CSS draws it; and an edge's line runs half its width past the
    /// corners it ends at, so two edges meet in a square corner.
    /// </summary>
    [TestFixture]
    public class DoubleBorderTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        // The text box on the page, in points from the top left: a half-inch margin and the box
        // an inch in and half an inch down.
        private const double Left = 108, Top = 72, Right = 208, Bottom = 92;

        // Page one's lines: their ends from the top left of the page, and their width.
        private static async Task<List<(double X, double Y, double X2, double Y2, double Width)>> Lines(string style)
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <LeftMargin>0.5in</LeftMargin><RightMargin>0.5in</RightMargin>
  <TopMargin>0.5in</TopMargin><BottomMargin>0.5in</BottomMargin>
  <Width>7.5in</Width>
  <Body><Height>1in</Height><ReportItems>
    <Textbox Name=""T""><Top>36pt</Top><Left>1in</Left><Width>100pt</Width><Height>20pt</Height>
      <Value>Total</Value><Style>{style}</Style></Textbox>
  </ReportItems></Body>
</Report>";
            Report report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            string output = Path.Combine(Path.GetTempPath(), "double-border-" + Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                using (var sg = new OneFileStreamGen(output, true))
                    await report.RunRender(sg, OutputPresentationType.PDF);
                using var pdf = PdfDocument.Open(output);
                var page = pdf.GetPage(1);
                return page.ExperimentalAccess.Paths.Where(p => p.IsStroked)
                    .SelectMany(p => p.SelectMany(s => s.Commands).OfType<PdfSubpath.Line>()
                        .Select(l => (l.From.X, page.Height - l.From.Y, l.To.X, page.Height - l.To.Y, (double)p.LineWidth)))
                    .ToList();
            }
            finally
            {
                File.Delete(output);
            }
        }

        private static string Border(string style, string width) =>
            $"<BorderStyle>{style}</BorderStyle><BorderWidth><Default>{width}</Default></BorderWidth>";

        [Test]
        public async Task ADoubleEdge_IsTwoLinesAThirdOfItsWidth()
        {
            var lines = (await Lines(Border("<Bottom>Double</Bottom>", "3pt"))).OrderBy(l => l.Y).ToList();

            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.Multiple(() =>
            {
                Assert.That(lines.Select(l => l.Width), Is.All.EqualTo(1).Within(0.01));
                Assert.That(lines[0].Y, Is.EqualTo(Bottom - 1).Within(0.05));
                Assert.That(lines[1].Y, Is.EqualTo(Bottom + 1).Within(0.05));
                Assert.That(lines.Select(l => Math.Min(l.X, l.X2)), Is.All.EqualTo(Left - 0.5).Within(0.05));
                Assert.That(lines.Select(l => Math.Max(l.X, l.X2)), Is.All.EqualTo(Right + 0.5).Within(0.05));
            });
        }

        [Test]
        public async Task ADoubleSide_IsTwoLinesBesideEachOther()
        {
            var lines = (await Lines(Border("<Left>Double</Left>", "3pt"))).OrderBy(l => l.X).ToList();

            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.That(lines[0].X, Is.EqualTo(Left - 1).Within(0.05));
            Assert.That(lines[1].X, Is.EqualTo(Left + 1).Within(0.05));
        }

        // Its two lines would each be a third of a point.
        [Test]
        public async Task ADoubleEdgeAPointWide_IsOneLine()
        {
            var lines = await Lines(Border("<Bottom>Double</Bottom>", "1pt"));

            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Width, Is.EqualTo(1).Within(0.01));
        }

        [Test]
        public async Task ASolidBox_HasSquareCorners()
        {
            var lines = await Lines(Border("<Default>Solid</Default>", "2pt"));

            Assert.That(lines, Has.Count.EqualTo(4));
            var across = lines.Where(l => Math.Abs(l.Y - l.Y2) < 0.01).ToList();
            var down = lines.Except(across).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(across.Select(l => Math.Min(l.X, l.X2)), Is.All.EqualTo(Left - 1).Within(0.05));
                Assert.That(across.Select(l => Math.Max(l.X, l.X2)), Is.All.EqualTo(Right + 1).Within(0.05));
                Assert.That(down.Select(l => Math.Min(l.Y, l.Y2)), Is.All.EqualTo(Top - 1).Within(0.05));
                Assert.That(down.Select(l => Math.Max(l.Y, l.Y2)), Is.All.EqualTo(Bottom + 1).Within(0.05));
            });
        }
    }
}
