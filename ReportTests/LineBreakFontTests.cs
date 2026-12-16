using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;

namespace ReportTests
{
    /// <summary>
    /// A textbox's LineBreaks breaks its lines by the character widths of the report's
    /// LineBreakFont, whole units apart from the font they are drawn in, as Crystal Reports breaks
    /// a line by GDI's pixels: two values the drawn font sets alike can break differently.
    /// </summary>
    [TestFixture]
    public class LineBreakFontTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        // Every letter two units wide and a space one, "To" closing up by one.
        private const string Font = @"<Custom><LineBreakFont Name=""F"">
            <Width Units=""1"" Characters="" ""/>
            <Width Units=""2"" Characters=""abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ""/>
            <Kern Units=""-1"" Pairs=""ToXY""/>
          </LineBreakFont></Custom>";

        private static string Breaks(int width, string drop = "") =>
            $@"<Custom><LineBreaks Font=""F"" Width=""{width}""{(drop.Length == 0 ? "" : $@" Drop=""{drop}""")}/></Custom>";

        // The lines a growing box 12pt tall and 3in wide prints value in, and BELOW, 2pt under it:
        // each one's text and baseline, from the top.
        private static async Task<(string Text, double Y)[]> Lines(string name, string value, string custom,
            string align = "Left") => (await Pages(name, value, custom, align)).Single();

        private static async Task<(string Text, double Y)[][]> Pages(string name, string value, string custom,
            string align = "Left")
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);
            const string style = @"<PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight>
        <PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom>";

            string rdlPath = Path.Combine(outputFolder.LocalPath, name + ".rdl");
            File.WriteAllText(rdlPath, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <LeftMargin>0.5in</LeftMargin><RightMargin>0.5in</RightMargin>
  <TopMargin>0.5in</TopMargin><BottomMargin>0.5in</BottomMargin>
  <Width>7.5in</Width>{Font}
  <Body><Height>2in</Height><ReportItems>
    <Textbox Name=""T"">
      <Top>0pt</Top><Left>0in</Left><Width>3in</Width><Height>12pt</Height>
      <CanGrow>true</CanGrow>{custom}
      <Value>=""{value}""</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><LineHeight>12pt</LineHeight><TextAlign>{align}</TextAlign>{style}</Style>
    </Textbox>
    <Textbox Name=""Below"">
      <Top>14pt</Top><Left>0in</Left><Width>3in</Width><Height>12pt</Height>
      <Value>BELOW</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>{style}</Style>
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
            return pdf.GetPages().Select(page => page.Letters
                .Where(l => l.Value.Trim().Length > 0)
                .GroupBy(l => System.Math.Round(l.StartBaseLine.Y, 1))
                .OrderByDescending(g => g.Key)
                .Select(g => (string.Concat(g.OrderBy(l => l.StartBaseLine.X).Select(l => l.Value)), g.Key))
                .ToArray()).ToArray();
        }

        private static string[] Texts((string Text, double Y)[] lines) => lines.Select(l => l.Text).ToArray();

        // "abcd efgh" is 17 units.
        [TestCase(17, "abcd efgh", new[] { "abcdefgh", "BELOW" })]
        [TestCase(16, "abcd efgh", new[] { "abcd", "efgh", "BELOW" })]
        [TestCase(17, "abcd efgh ijkl mnop qrst", new[] { "abcdefgh", "ijklmnop", "qrst", "BELOW" })]
        // "Tocd efgh" is 16 units with the pair closed up, and no other of its neighbours is.
        [TestCase(16, "Tocd efgh", new[] { "Tocdefgh", "BELOW" })]
        // A word wider than the line is broken after the last letter that fits.
        [TestCase(6, "abcdefgh ij", new[] { "abc", "def", "gh", "ij", "BELOW" })]
        [TestCase(7, "ab efghijk", new[] { "ab", "efg", "hij", "k", "BELOW" })]
        // The spaces a line breaks at go with it, and the value's own breaks stay.
        [TestCase(8, "abcd    efgh", new[] { "abcd", "efgh", "BELOW" })]
        [TestCase(8, "ab\" &amp; Chr(13) &amp; Chr(10) &amp; \"abcd ef", new[] { "ab", "abcd", "ef", "BELOW" })]
        public async Task Lines_BreakByTheReportsWidths(int width, string value, string[] lines)
        {
            Assert.That(Texts(await Lines("LineBreakFont_breaks", value, Breaks(width))), Is.EqualTo(lines));
        }

        // Far wider in the drawn font than the box, and no wider than a line in the report's units:
        // the drawn font has no say, and the text runs out of the box's side.
        [TestCase("Left")]
        [TestCase("Right")]
        [TestCase("Center")]
        public async Task ALineThatFitsTheReportsWidths_IsNotBrokenByTheDrawnFont(string align)
        {
            string value = string.Join(" ", Enumerable.Repeat("wwwwwwwwww", 5));
            Assert.That(Texts(await Lines("LineBreakFont_wide", value, "")), Has.Length.GreaterThan(2), "it wraps without them");
            Assert.That(Texts(await Lines("LineBreakFont_wide2", value, Breaks(104), align)),
                Is.EqualTo(new[] { value.Replace(" ", ""), "BELOW" }));
        }

        // The box grows by the lines the widths break it into.
        [Test]
        public async Task AGrowingBox_GrowsByItsLines()
        {
            var one = await Lines("LineBreakFont_grow1", "abcd efgh", Breaks(17));
            var two = await Lines("LineBreakFont_grow2", "abcd efgh", Breaks(16));
            Assert.That(one[^1].Y - two[^1].Y, Is.EqualTo(12).Within(0.15), "one 12pt line");
        }

        // Drop lowers the lines of a value that prints more than one, wrapped or not, and
        // neither one that prints one nor what is below the box.
        [Test]
        public async Task Drop_LowersOnlyAValueOfMoreThanOneLine()
        {
            var one = await Lines("LineBreakFont_drop1", "abcd efgh", Breaks(17, "3pt"));
            var oneWithout = await Lines("LineBreakFont_drop1w", "abcd efgh", Breaks(17));
            var two = await Lines("LineBreakFont_drop2", "abcd efgh", Breaks(16, "3pt"));
            var twoWithout = await Lines("LineBreakFont_drop2w", "abcd efgh", Breaks(16));
            var typed = await Lines("LineBreakFont_drop3", "abcd\" &amp; Chr(10) &amp; \"efgh", Breaks(100, "3pt"));
            Assert.Multiple(() =>
            {
                Assert.That(one.Select(l => l.Y), Is.EqualTo(oneWithout.Select(l => l.Y)));
                Assert.That(twoWithout[0].Y - two[0].Y, Is.EqualTo(3).Within(0.15));
                Assert.That(twoWithout[1].Y - two[1].Y, Is.EqualTo(3).Within(0.15));
                Assert.That(two[2].Y, Is.EqualTo(twoWithout[2].Y).Within(0.05), "BELOW");
                Assert.That(typed.Select(l => l.Y), Is.EqualTo(two.Select(l => l.Y)));
            });
        }

        // A box taller than its page runs on to the next with the lines the widths broke it into.
        [Test]
        public async Task ABoxThatRunsOverThePage_KeepsItsLines()
        {
            const int count = 80;
            string value = string.Join(" ", Enumerable.Repeat("abcd efgh", count));
            var pages = await Pages("LineBreakFont_pages", value, Breaks(17));
            Assert.Multiple(() =>
            {
                Assert.That(pages, Has.Length.EqualTo(2));
                Assert.That(pages.SelectMany(p => p).Count(l => l.Text == "abcdefgh"), Is.EqualTo(count));
                Assert.That(pages.SelectMany(p => p).Select(l => l.Text).Distinct(), Is.EquivalentTo(new[] { "abcdefgh", "BELOW" }));
            });
        }

        // A character the report gives no width for, a font it does not have, or a width that is
        // none leave the lines to the drawn font.
        [TestCase("abcd efgh 1", "F", 4)]
        [TestCase("abcd efgh", "G", 4)]
        [TestCase("abcd efgh", "F", 0)]
        public async Task WithoutTheWidths_TheDrawnFontBreaksTheLines(string value, string font, int width)
        {
            string custom = $@"<Custom><LineBreaks Font=""{font}"" Width=""{width}""/></Custom>";
            Assert.That(Texts(await Lines("LineBreakFont_none", value, custom)),
                Is.EqualTo(new[] { value.Replace(" ", ""), "BELOW" }));
        }
    }
}
