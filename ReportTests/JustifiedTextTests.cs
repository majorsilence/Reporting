using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ReportTests
{
    /// <summary>
    /// Justified text in a PDF: every line of a paragraph but its last is spread to the full
    /// width of the box, as the screen renderer already draws it. It printed flush left.
    /// </summary>
    [TestFixture]
    public class JustifiedTextTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private const string Paragraph =
            "The quick brown fox jumps over the lazy dog and keeps on running far across the wide field until evening";

        // Each printed line's left and right edges, top line first.
        private static async Task<(double Left, double Right)[]> LineEdges(string name, string align) =>
            (await Lines(name, align, Paragraph))
                .Select(line => (line.Min(l => l.StartBaseLine.X), line.Max(l => l.EndBaseLine.X)))
                .ToArray();

        // Each printed line's letters, top line first.
        private static async Task<Letter[][]> Lines(string name, string align, string paragraph)
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);

            string rdlPath = Path.Combine(outputFolder.LocalPath, name + ".rdl");
            File.WriteAllText(rdlPath, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <LeftMargin>0.5in</LeftMargin><RightMargin>0.5in</RightMargin>
  <TopMargin>0.5in</TopMargin><BottomMargin>0.5in</BottomMargin>
  <Width>7.5in</Width>
  <Body><Height>2in</Height><ReportItems>
    <Textbox Name=""T"">
      <Top>0in</Top><Left>0in</Left><Width>2.5in</Width><Height>1.5in</Height>
      <CanGrow>true</CanGrow>
      <Value>{paragraph}</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><TextAlign>{align}</TextAlign>
        <PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight>
        <PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom></Style>
    </Textbox>
  </ReportItems></Body>
</Report>");

            Report report = await RdlUtils.GetReport(new System.Uri(rdlPath));
            report.Folder = outputFolder.LocalPath;
            await report.RunGetData(null);

            string output = Path.Combine(outputFolder.LocalPath, name + ".pdf");
            using (var sg = new OneFileStreamGen(output, true))
            {
                await report.RunRender(sg, OutputPresentationType.PDF);
            }

            using var pdf = PdfDocument.Open(output);
            return pdf.GetPages().Single().Letters
                .Where(l => l.Value.Trim().Length > 0)
                .GroupBy(l => System.Math.Round(l.StartBaseLine.Y, 0))
                .OrderByDescending(g => g.Key)
                .Select(g => g.OrderBy(l => l.StartBaseLine.X).ToArray())
                .ToArray();
        }

        // Every space of a spread line is the same width, so two after a full stop are twice
        // one. They took the width of one.
        [Test]
        public async Task TwoSpaces_AreTwiceAsWideAsOne()
        {
            var line = (await Lines("Justified_two_spaces", "Justified",
                "Aa bb.  Cc dd ee ff " + Paragraph))[0];
            double Gap(int letter) => line[letter].StartBaseLine.X - line[letter - 1].EndBaseLine.X;

            Assert.Multiple(() =>
            {
                Assert.That(string.Concat(line.Take(9).Select(l => l.Value)), Is.EqualTo("Aabb.Ccdd"));
                Assert.That(Gap(2), Is.GreaterThan(2), "between the first two words");
                Assert.That(Gap(5), Is.EqualTo(2 * Gap(2)).Within(0.2), "after the full stop");
                Assert.That(Gap(7), Is.EqualTo(Gap(2)).Within(0.1), "and one again");
            });
        }

        // A paragraph that opens with a tab starts its first line at the tab stop, half an inch
        // in by default, and spreads the rest of that line to the right edge. Its tab, made
        // spaces, was dropped with the line's other spaces, and the line started at the edge.
        [Test]
        public async Task ALeadingTab_IndentsTheFirstLine_AndTheRestIsStillSpread()
        {
            var lines = await Lines("Justified_leading_tab", "Justified", "&#9;" + Paragraph);
            double left = 36, right = 36 + 180;

            Assert.That(lines.Length, Is.GreaterThan(2), "the paragraph wraps");
            Assert.Multiple(() =>
            {
                Assert.That(lines[0][0].Value, Is.EqualTo("T"));
                Assert.That(lines[0][0].StartBaseLine.X, Is.EqualTo(left + 36).Within(1.0), "at the tab stop");
                Assert.That(lines[0].Max(l => l.EndBaseLine.X), Is.EqualTo(right).Within(1.0), "spread to the right edge");
                Assert.That(lines[1][0].StartBaseLine.X, Is.EqualTo(left).Within(0.5), "the next line at the edge");
            });
        }

        [Test]
        public async Task JustifiedLines_ReachTheRightEdge_ButTheLastDoesNot()
        {
            var lines = await LineEdges("Justified_paragraph", "Justified");
            double left = 36, right = 36 + 180;     // half-inch margin, a box 2.5in wide

            Assert.That(lines.Length, Is.GreaterThan(2), "the paragraph wraps");
            Assert.Multiple(() =>
            {
                foreach (var (l, r) in lines.Take(lines.Length - 1))
                {
                    Assert.That(l, Is.EqualTo(left).Within(0.5));
                    Assert.That(r, Is.EqualTo(right).Within(1.0), "spread to the right edge");
                }
                Assert.That(lines.Last().Right, Is.LessThan(right - 5), "the last line stays ragged");
            });
        }

        [Test]
        public async Task LeftAlignedLines_StayRagged()
        {
            var lines = await LineEdges("Left_paragraph", "Left");

            Assert.That(lines.Take(lines.Length - 1).Any(e => e.Right < 36 + 180 - 0.5), Is.True);
        }
    }
}
