#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Rich (html) text is laid out the way plain text is: each line aligned by the box's
    /// TextAlign, the lines set LineHeight apart where the style gives one, and the text
    /// inside the box's padding. Every line used to start at the left edge of the box itself,
    /// at the font's measured height apart.
    /// </summary>
    [TestFixture]
    public class HtmlTextLayoutTests
    {
        private static string Rdl(string align, string extraStyle) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>
  <Body><Height>300pt</Height><ReportItems>
    <Textbox Name=""Rich"">
      <Top>0pt</Top><Left>0pt</Left><Width>400pt</Width><Height>12pt</Height>
      <Value>&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second</Value>
      <CanGrow>true</CanGrow>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><Format>html</Format>
        <TextAlign>{align}</TextAlign>{extraStyle}
      </Style>
    </Textbox>
  </ReportItems></Body>
  <PageHeight>400pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        private const string NoPadding =
            "<PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight><PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom>";

        // The runs printed, in order, after the box's own background item.
        private static async Task<PageText[]> Runs(string align, string extraStyle = NoPadding)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(Rdl(align, extraStyle)) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            return html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
        }

        private static float Right(PageText t) => t.X + t.W;

        [Test]
        public async Task LeftAligned_EachLineStartsAtTheLeft()
        {
            var runs = await Runs("Left");

            Assert.That(runs.Select(r => r.Text.Trim()), Is.EqualTo(new[] { "Bold", "plain", "Second" }));
            Assert.That(runs[0].X, Is.EqualTo(0f).Within(0.01f));
            Assert.That(runs[2].X, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public async Task ListItemBottomMargin_WaitsForItsOwner()
        {
            using var report = await new RDLParser(Rdl("Left", NoPadding)
                .Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                    System.Security.SecurityElement.Escape("<ul><li style='margin-bottom:20pt'>Outer<ul><li>Inner</li></ul></li><li>Next</li></ul>")))
                { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Where(t => t.Text.Trim().Length > 0).ToArray();
            var outer = runs.First(t => t.Text.Contains("Outer"));
            var inner = runs.First(t => t.Text.Contains("Inner"));
            var next = runs.First(t => t.Text.Contains("Next"));
            Assert.That(inner.Y - outer.Y, Is.LessThan(15f), "outer margin is not applied before the inner item");
            Assert.That(next.Y - inner.Y, Is.GreaterThan(18f), "outer margin is applied after the inner item closes");
        }

        [Test]
        public async Task NestedRawOrderedList_RestoresOuterListAfterInnerCloses()
        {
            using var report = await new RDLParser(Rdl("Left", NoPadding)
                .Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                    System.Security.SecurityElement.Escape("<ol><li>One<ol><li>Sub</li></ol></li><li>Two</li></ol>")))
                { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Where(t => t.Text.Trim().Length > 0).ToArray();
            var markers = runs.Where(t => t.Text.Trim().Length > 0 && char.IsDigit(t.Text.Trim()[0]) && t.Text.Trim().EndsWith("."))
                .Select(t => t.Text.Trim()).ToArray();
            Assert.That(markers, Is.EqualTo(new[] { "1.", "1.", "2." }));
            var one = runs.First(t => t.Text == "One");
            var sub = runs.First(t => t.Text == "Sub");
            Assert.That(sub.X, Is.GreaterThan(one.X));
        }

        [Test]
        public async Task RightAligned_EachLineEndsAtTheRight()
        {
            var runs = await Runs("Right");

            Assert.That(Right(runs[1]), Is.EqualTo(400f).Within(0.5f), "the first line, bold and plain together");
            Assert.That(Right(runs[2]), Is.EqualTo(400f).Within(0.5f), "the second line");
            Assert.That(runs[1].X, Is.EqualTo(Right(runs[0])).Within(0.5f), "the runs of a line stay together");
        }

        [Test]
        public async Task Centred_EachLineIsCentred()
        {
            var runs = await Runs("Center");

            Assert.That(runs[0].X + Right(runs[1]), Is.EqualTo(400f).Within(0.5f), "the first line's margins are equal");
            Assert.That(runs[2].X + Right(runs[2]), Is.EqualTo(400f).Within(0.5f), "the second line's margins are equal");
        }

        [Test]
        public async Task ALineHeight_SetsTheLinesApart()
        {
            var measured = await Runs("Left");
            var pitched = await Runs("Left", NoPadding + "<LineHeight>30pt</LineHeight>");

            Assert.That(measured[2].Y - measured[0].Y, Is.LessThan(20f), "10pt text's own height");
            Assert.That(pitched[2].Y - pitched[0].Y, Is.EqualTo(30f).Within(0.01f));
        }

        // A span can underline a run, and set one upright in an italic box.
        [Test]
        public async Task ASpan_UnderlinesAndStraightens()
        {
            const string value = "&lt;span style='text-decoration:underline'&gt;Under&lt;/span&gt; &lt;span style='font-style:normal'&gt;Upright&lt;/span&gt;";
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding + "<FontStyle>Italic</FontStyle>")
                .Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second", value);
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(runs[0].SI.TextDecoration, Is.EqualTo(TextDecorationEnum.Underline));
                Assert.That(runs[1].SI.FontStyle, Is.EqualTo(FontStyleEnum.Normal));
            });
        }

        // The space between two runs stays with the first: in "Not &lt;u&gt;paid&lt;/u&gt;"
        // the underline starts at the word.
        [Test]
        public async Task ASpaceBeforeAStyleChange_StaysWithTheTextBeforeIt()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding).Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                "Not &lt;span style='text-decoration:underline'&gt;paid&lt;/span&gt;");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Length > 0).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(runs.Select(r => r.Text), Is.EqualTo(new[] { "Not ", "paid" }));
                Assert.That(runs[1].X, Is.GreaterThan(Right(runs[0]) - 0.5f), "the words do not run together");
            });
        }

        // A tab goes to the next half-inch stop, as it does in plain text.
        [Test]
        public async Task ATab_GoesToTheNextStop()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding).Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                "&lt;b&gt;Date:&lt;/b&gt;&lt;tab/&gt;Today&lt;tab/&gt;&lt;tab/&gt;End");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Length > 0).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(runs.Select(r => r.Text), Is.EqualTo(new[] { "Date:", "Today", "End" }));
                Assert.That(runs[1].X, Is.EqualTo(36f).Within(0.01f));
                Assert.That(runs[2].X, Is.EqualTo(108f).Within(0.01f), "two stops on");
            });
        }

        // A box that sets its own tab stops has its html tabs go to them, as its plain text's do.
        [Test]
        public async Task ATab_GoesToTheBoxsOwnStops()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding).Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                "&lt;b&gt;Date:&lt;/b&gt;&lt;tab/&gt;Today&lt;tab/&gt;&lt;tab/&gt;End")
                .Replace("<CanGrow>true</CanGrow>", "<CanGrow>true</CanGrow><Custom><TabStopInterval>18pt</TabStopInterval></Custom>");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Length > 0).ToArray();
            float todayEnds = Right(runs[1]);

            Assert.Multiple(() =>
            {
                Assert.That(runs.Select(r => r.Text), Is.EqualTo(new[] { "Date:", "Today", "End" }));
                Assert.That(runs[1].X, Is.EqualTo(36f).Within(0.01f), "the second 18pt stop: \"Date:\" is past the first");
                Assert.That(runs[2].X, Is.EqualTo(((int) (todayEnds / 18) + 2) * 18f).Within(0.01f), "two stops on");
            });
        }

        // A growing box is as tall as its lines, in whole pixels rounded up as plain text's is:
        // nine lines 12pt apart came out 107.25pt high.
        [Test]
        public async Task AGrowingBox_IsAsTallAsItsLines()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding + "<LineHeight>12pt</LineHeight>").Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                string.Join("&lt;br&gt;", Enumerable.Range(1, 9).Select(i => "Line " + i)));
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();

            Assert.That(html.H, Is.EqualTo(108f).Within(0.01f));
        }

        // A line break at the end leaves an empty line, as a line feed at the end of plain text
        // does, and the box grows by it: such a box grew a line shorter as html than as text.
        [Test]
        public async Task AGrowingBoxEndingInALineBreak_GrowsByTheEmptyLine()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding + "<LineHeight>12pt</LineHeight>").Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                "&lt;div&gt;&lt;b&gt;Name&lt;/b&gt;&lt;br&gt;Street&lt;br&gt;&lt;/div&gt;");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();

            Assert.That(html.H, Is.EqualTo(36f).Within(0.01f));
        }

        // A box that may not grow shows the lines that fit in it, as plain text does; its runs
        // are drawn unclipped, and the rest printed over whatever was below it.
        [Test]
        public async Task ABoxThatMayNotGrow_ShowsTheLinesThatFit()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding + "<LineHeight>12pt</LineHeight>")
                .Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                    string.Join("&lt;br&gt;", Enumerable.Range(1, 5).Select(i => "Line " + i)))
                .Replace("<CanGrow>true</CanGrow>", "<CanGrow>false</CanGrow>")
                .Replace("<Height>12pt</Height>", "<Height>30pt</Height>");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();

            Assert.That(runs.Select(r => r.Text.Trim()), Is.EqualTo(new[] { "Line 1", "Line 2" }));
        }

        // A line shows when its letters fit, the ascent and descent of the font it is drawn in,
        // as plain text's last line does (RenderPdf_Raw.MaxLines): the space a line keeps below
        // them belongs to the line after it. The second line starts 30pt down; a box with half
        // a point to spare below its letters shows it, one half a point short does not.
        [TestCase(0.5f, 2)]
        [TestCase(-0.5f, 1)]
        public async Task ABoxThatMayNotGrow_ShowsALineItsLettersFit(float spare, int lines)
        {
            var drawn = RenderPdf_Raw.DrawnFont("Arial", false, false);
            float letters = drawn != null ? 24f * (drawn.Ascender - drawn.Descender) / drawn.UnitsPerEm : 24f * (0.905f + 0.212f);
            string height = (30f + letters + spare).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding + "<LineHeight>30pt</LineHeight>")
                .Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second", "One&lt;br&gt;Two")
                .Replace("<FontSize>10pt</FontSize>", "<FontSize>24pt</FontSize>")
                .Replace("<CanGrow>true</CanGrow>", "<CanGrow>false</CanGrow>")
                .Replace("<Height>12pt</Height>", $"<Height>{height}pt</Height>");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();

            Assert.That(runs.Select(r => r.Text.Trim()), Is.EqualTo(new[] { "One", "Two" }.Take(lines)));
        }

        [Test]
        public async Task VerticalAlignment_AppliesToRichRuns()
        {
            foreach (var (align, fraction) in new[] { ("Middle", 0.5f), ("Bottom", 1f) })
            {
                string rdl = Rdl("Left", NoPadding + "<VerticalAlign>" + align + "</VerticalAlign>")
                    .Replace("<CanGrow>true</CanGrow>", "<CanGrow>false</CanGrow>")
                    .Replace("<Height>12pt</Height>", "<Height>100pt</Height>");
                using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
                await report.RunGetData(null);
                var pages = await report.BuildPages();
                var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
                await html.Build(pages.G);
                var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
                float expected = fraction * (100f - html.TotalHeight);
                Assert.That(runs[0].Y, Is.EqualTo(expected).Within(0.5f), align);
                Assert.That(runs[2].Y, Is.GreaterThan(runs[0].Y), align + " keeps the lines apart");
            }
        }

        [Test]
        public async Task RightAlignedList_EndsAtTheBoxWidth()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Right", NoPadding)
                .Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second", "&lt;ul&gt;&lt;li&gt;Item&lt;/li&gt;&lt;/ul&gt;")
                .Replace("<Width>400pt</Width>", "<Width>200pt</Width>");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();

            Assert.That(runs.Max(Right), Is.EqualTo(200f).Within(0.5f));
        }

        [Test]
        public async Task OmittedListItemClosings_DoNotLeakStyles()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding).Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                "&lt;ul&gt;&lt;li style='color:red'&gt;One&lt;li&gt;Two&lt;/ul&gt;After");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
            var one = runs.First(r => r.Text.Contains("One"));
            var two = runs.First(r => r.Text.Contains("Two"));
            var after = runs.First(r => r.Text.Contains("After"));

            Assert.That(one.SI.Color.ToArgb(), Is.Not.EqualTo(two.SI.Color.ToArgb()));
            Assert.That(two.SI.Color.ToArgb(), Is.EqualTo(after.SI.Color.ToArgb()));
        }

        [Test]
        public async Task NestedListItems_RestoreTheirOuterStyleOnClose()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Rdl("Left", NoPadding).Replace("&lt;b&gt;Bold&lt;/b&gt; plain&lt;br/&gt;Second",
                "&lt;ul&gt;&lt;li style='font-size:20pt'&gt;Outer&lt;ul&gt;&lt;li style='font-size:10pt'&gt;Inner&lt;/li&gt;&lt;/ul&gt;&lt;/li&gt;&lt;/ul&gt;After");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
            var outer = runs.First(r => r.Text.Contains("Outer"));
            var inner = runs.First(r => r.Text.Contains("Inner"));
            var after = runs.First(r => r.Text.Contains("After"));

            Assert.That(outer.SI.FontSize, Is.EqualTo(20f).Within(0.1f));
            Assert.That(inner.SI.FontSize, Is.EqualTo(10f).Within(0.1f));
            Assert.That(after.SI.FontSize, Is.EqualTo(10f).Within(0.1f));
        }

        [Test]
        public async Task TheTextSitsInsideThePadding()
        {
            var runs = await Runs("Left",
                "<PaddingLeft>6pt</PaddingLeft><PaddingRight>0pt</PaddingRight><PaddingTop>4pt</PaddingTop><PaddingBottom>0pt</PaddingBottom>");

            Assert.That(runs[0].X, Is.EqualTo(6f).Within(0.01f));
            Assert.That(runs[0].Y, Is.EqualTo(4f).Within(0.01f));
        }
    }
}
#endif
