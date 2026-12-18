#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Linq;
using System.Security;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Html text breaks its lines by the character widths of the report's LineBreakFonts, each run
    /// in its own, when its box's LineBreaks says how many of their units an inch has. Crystal
    /// Reports breaks a letter in several fonts so, whatever the values in it print.
    /// </summary>
    [TestFixture]
    public class HtmlLineBreakFontTests
    {
        // In F every letter is two units wide and a space one, "To" closing up by one; G's are twice
        // that. At 72 units an inch a unit is a point, for the margins and tab stops.
        private const string Fonts = @"<Custom>
          <LineBreakFont Name=""F"">
            <Width Units=""1"" Characters="" ""/>
            <Width Units=""2"" Characters=""abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ.""/>
            <Kern Units=""-1"" Pairs=""To""/>
          </LineBreakFont>
          <LineBreakFont Name=""G"">
            <Width Units=""2"" Characters="" ""/>
            <Width Units=""4"" Characters=""abcdefghijklmnopqrstuvwxyz""/>
          </LineBreakFont></Custom>";

        private static string Rdl(string value, string lineBreaks, string align) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>{Fonts}
  <Body><Height>300pt</Height><ReportItems>
    <Textbox Name=""Rich"">
      <Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>12pt</Height>
      <Value>{SecurityElement.Escape(value)}</Value>
      <CanGrow>true</CanGrow><Custom><TabStopInterval>20pt</TabStopInterval>{lineBreaks}</Custom>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><Format>html</Format>
        <TextAlign>{align}</TextAlign><LineHeight>12pt</LineHeight>
        <PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight><PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom>
      </Style>
    </Textbox>
  </ReportItems></Body>
  <PageHeight>400pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        private static string Breaks(int width) => $@"<LineBreaks Font=""F"" Width=""{width}"" UnitsPerInch=""72""/>";

        // The runs printed, line by line, after the box's own background item, and the box's height.
        private static async Task<(PageText[][] Lines, float Height)> Layout(string value, string lineBreaks, string align = "Left")
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(Rdl(value, lineBreaks, align)) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            return (html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0)
                .GroupBy(t => (int) Math.Round(t.Y)).OrderBy(g => g.Key)
                .Select(g => g.OrderBy(t => t.X).ToArray()).ToArray(), html.H);
        }

        private static async Task<string[]> Lines(string value, string lineBreaks, string align = "Left") =>
            (await Layout(value, lineBreaks, align)).Lines.Select(l => string.Concat(l.Select(t => t.Text))).ToArray();

        // "abcd efgh" is 17 units.
        [TestCase(17, "abcd efgh", new[] { "abcd efgh" })]
        [TestCase(16, "abcd efgh", new[] { "abcd", "efgh" })]
        [TestCase(17, "abcd efgh<br>ijkl mnop qrst", new[] { "abcd efgh", "ijkl mnop", "qrst" })]
        // "Tocd" is 7 units with the pair closed up.
        [TestCase(16, "Tocd efgh", new[] { "Tocd efgh" })]
        // A word is kept whole over a change of style, with the full stop after it.
        [TestCase(18, "abcd <b>efgh</b>. ij", new[] { "abcd", "efgh. ij" })]
        [TestCase(19, "abcd <b>efgh</b>. ij", new[] { "abcd efgh.", "ij" })]
        // The space before a run or at its start is where the line breaks, and neither line has it.
        [TestCase(8, "abcd<b> efgh</b>", new[] { "abcd", "efgh" })]
        // Spaces kept apart as &nbsp; go with the one the line breaks at; alone they hold it together.
        [TestCase(10, "abcd&nbsp; efgh", new[] { "abcd", "efgh" })]
        [TestCase(10, "abcd &nbsp;efgh", new[] { "abcd", "efgh" })]
        [TestCase(11, "ab cd&nbsp;ef", new[] { "ab", "cd ef" })]
        // A word wider than the line starts one and is broken after the last letter that fits.
        [TestCase(6, "ab cd<b>efgh</b> ij", new[] { "ab", "cde", "fgh", "ij" })]
        public async Task Lines_BreakByTheReportsWidths(int width, string value, string[] lines) =>
            Assert.That(await Lines(value, Breaks(width)), Is.EqualTo(lines));

        // A run in G is measured in G: "efgh" is 16 units, so 25 with "abcd " before it.
        [TestCase(25, new[] { "abcd efgh" })]
        [TestCase(24, new[] { "abcd", "efgh" })]
        public async Task ARun_IsMeasuredInTheFontItNames(int width, string[] lines) =>
            Assert.That(await Lines("abcd <span style=\"line-break-font:G\"><b>efgh</b></span>", Breaks(width)), Is.EqualTo(lines));

        // Margins, the first line's indent and tab stops take their part of the width.
        [TestCase("<div style=\"margin-left:4pt;margin-right:3pt\">abcd efgh</div>", 24, 1)]
        [TestCase("<div style=\"margin-left:4pt;margin-right:3pt\">abcd efgh</div>", 23, 2)]
        [TestCase("<div style=\"text-indent:6pt\">abcd efgh</div>", 23, 1)]
        [TestCase("<div style=\"text-indent:6pt\">abcd efgh</div>", 22, 2)]
        [TestCase("ab<tab>abcd efgh", 37, 1)]
        [TestCase("ab<tab>abcd efgh", 36, 2)]
        [TestCase("<div style=\"margin-left:9pt;text-indent:-9pt\">ab<tab>abcd efgh</div>", 26, 1)]
        [TestCase("<div style=\"margin-left:9pt;text-indent:-9pt\">ab<tab>abcd efgh</div>", 25, 2)]
        // A bullet in a font the report has no widths for ends before the margin.
        [TestCase("<div style=\"margin-left:9pt;text-indent:-9pt\"><span style=\"line-break-font:none\">#<tab></span>abcd efgh</div>", 26, 1)]
        [TestCase("<div style=\"margin-left:9pt;text-indent:-9pt\"><span style=\"line-break-font:none\">#<tab></span>abcd efgh</div>", 25, 2)]
        public async Task MarginsIndentsAndTabs_TakeTheirPartOfTheWidth(string value, int width, int lines) =>
            Assert.That(await Lines(value, Breaks(width)), Has.Length.EqualTo(lines));

        // The drawn font has no say: this is far wider than the box in it.
        [Test]
        public async Task ALineThatFitsTheReportsWidths_IsNotBrokenByTheDrawnFont()
        {
            string value = string.Join(" ", Enumerable.Repeat("wwwwwwwwww", 5));
            Assert.That(await Lines(value, ""), Has.Length.GreaterThan(2), "it wraps without them");
            Assert.That(await Lines(value, Breaks(104)), Is.EqualTo(new[] { value }));
        }

        [Test]
        public async Task AGrowingBox_GrowsByItsLines()
        {
            var one = await Layout("abcd <b>efgh</b>", Breaks(17));
            var two = await Layout("abcd <b>efgh</b>", Breaks(16));
            Assert.That(two.Height - one.Height, Is.EqualTo(12).Within(0.8), "one 12pt line, in whole pixels");
        }

        // A justified line broken by the widths is spread to the right edge, as any other, and a
        // paragraph's last is not.
        [Test]
        public async Task AJustifiedLine_IsSpread()
        {
            var lines = (await Layout("abcd efgh <b>ijkl</b> mnop<br>qrst uvwx", Breaks(26), "Justified")).Lines;
            float Right(int line) => lines[line].Max(t => t.X + t.W);

            Assert.That(lines, Has.Length.EqualTo(3));
            Assert.Multiple(() =>
            {
                Assert.That(Right(0), Is.EqualTo(200).Within(0.5));
                Assert.That(Right(1), Is.LessThan(100));
                Assert.That(Right(2), Is.LessThan(100));
            });
        }

        // Without a width for each character, the units of an inch, or the numbers of a list, the
        // lines are the drawn font's to break, and it fits these on one.
        [TestCase("abcd efgh 1", "<LineBreaks Font=\"F\" Width=\"8\" UnitsPerInch=\"72\"/>")]
        [TestCase("abcd efgh", "<LineBreaks Font=\"F\" Width=\"8\"/>")]
        [TestCase("abcd efgh", "<LineBreaks Font=\"none\" Width=\"8\" UnitsPerInch=\"72\"/>")]
        [TestCase("abcd <span style=\"line-break-font:none\">efgh</span>", "<LineBreaks Font=\"F\" Width=\"8\" UnitsPerInch=\"72\"/>")]
        [TestCase("<ol><li>abcd efgh</li></ol>", "<LineBreaks Font=\"F\" Width=\"8\" UnitsPerInch=\"72\"/>")]
        public async Task WithoutTheWidths_TheDrawnFontBreaksTheLines(string value, string lineBreaks) =>
            Assert.That(await Lines(value, lineBreaks), Has.Length.EqualTo(1));
    }
}
#endif
