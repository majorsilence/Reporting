#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A page header or footer whose text needs more room than it was drawn with. In HTML it grows, and what is below
    /// it moves down; it used to be cut at its design height. In a PDF it keeps its height, as Reporting Services
    /// documents for the two kinds of output.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class HtmlGrowingHeaderTests
    {
        private readonly bool _native;

        public HtmlGrowingHeaderTests(bool native) => _native = native;

        private const string Six = "one&#10;two&#10;three&#10;four&#10;five&#10;six";

        private static string Textbox(string name, string text, double top, double left, bool grows) => $@"<Textbox Name=""{name}"">{(grows ? "<CanGrow>true</CanGrow>" : "")}<Paragraphs><Paragraph><TextRuns><TextRun><Value>{text}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
<Style><PaddingTop>2pt</PaddingTop><PaddingBottom>2pt</PaddingBottom></Style><Top>{top}pt</Top><Left>{left}pt</Left><Height>18pt</Height><Width>144pt</Width></Textbox>";

        private static string Rule(double top) => $@"<Line Name=""Rule{top}""><Top>{top}pt</Top><Left>10pt</Left><Height>0pt</Height><Width>300pt</Width></Line>";

        private static string Box(string items) => $@"<Rectangle Name=""Box""><ReportItems>{items}</ReportItems><Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>200pt</Width></Rectangle>";

        private const string Link = "<ActionInfo><Actions><Action><Hyperlink>http://localhost/</Hyperlink></Action></Actions></ActionInfo>";

        private static string Picture(string sizing, string more = "") => $@"<Image Name=""Logo""><Source>Embedded</Source><Value>Dot</Value><Sizing>{sizing}</Sizing><Top>5pt</Top><Left>100pt</Left><Height>30pt</Height><Width>60pt</Width>{more}</Image>";

        private static string Band(string name, string items) => $@"<{name}><Height>40pt</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>{items}</ReportItems></{name}>";

        private async Task<Report> Open(string bands, string body)
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <ReportSections><ReportSection><Body><Height>144pt</Height><ReportItems>{body}</ReportItems></Body><Width>432pt</Width>
    <Page>{bands}<PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth><LeftMargin>0in</LeftMargin><TopMargin>0in</TopMargin></Page></ReportSection></ReportSections>
  <EmbeddedImages><EmbeddedImage Name=""Dot""><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==</ImageData></EmbeddedImage></EmbeddedImages>
</Report>";
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(rdl) { NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.RunGetData(null);
            return report;
        }

        private async Task<string> Html(string bands, string body)
        {
            using var report = await Open(bands, body);
            using var html = new MemoryStreamGen();
            await report.RunRender(html, OutputPresentationType.HTML);
            return html.GetText();
        }

        // The style of the element that holds the text, from its class
        private static string StyleOf(string html, string text)
        {
            string name = Regex.Match(html, $@"<div class='(\w+)'>{Regex.Escape(text)}").Groups[1].Value;
            Match rule = Regex.Match(html, $@"\.{name}\s*\{{([^}}]*)\}}");
            Assert.That(rule.Success, Is.True, $"no css rule for the text {text}");
            return rule.Groups[1].Value;
        }

        // The layout of the band or body that holds the text: the last element before it that isn't a text box
        private static string LayoutAround(string html, string text)
        {
            string before = html.Substring(0, html.IndexOf(">" + text));
            return Regex.Matches(before, @"<div (?:id='\w+' )?style=""([^""]*)""").Last().Groups[1].Value;
        }

        // The rows of a grid, and how much each has at least; every one but the space at the end can grow
        private static double[] Rows(string layout)
        {
            string rows = Regex.Match(layout, "grid-template-rows:([^;]*);").Groups[1].Value;
            return Regex.Matches(rows, @"(?:minmax\()?([\d.]+)pt(?:, auto\))?").Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
        }

        private static (int Start, int End) Row(string style)
        {
            Match row = Regex.Match(style, @"grid-row: (\d+) / (\d+)");
            Assert.That(row.Success, Is.True, $"not on a grid: {style}");
            return (int.Parse(row.Groups[1].Value), int.Parse(row.Groups[2].Value));
        }

        [TestCase("PageHeader")]
        [TestCase("PageFooter")]
        public async Task ItGrowsWithItsText(string band)
        {
            string html = await Html(Band(band, Textbox("Title", Six, 4, 0, true) + Textbox("Date", "date", 0, 200, false) + Textbox("Below", "below", 22, 0, false)), Textbox("Body", "body", 0, 0, false));
            string layout = LayoutAround(html, "one"), title = StyleOf(html, "one"), below = StyleOf(html, "below"), date = StyleOf(html, "date");

            Assert.That(layout, Does.Contain("display: grid").And.Not.Match(@"(?i)(^|[ ;])height:"), "nothing holds the band to its height");
            Assert.That(title, Does.Contain("min-height: 18pt").And.Not.Match(@"[ ;]height: "), "the title has its height at least");
            Assert.That(date, Does.Match(@"[ ;]height: 18pt"), "a text box that may not grow keeps its height");
            Assert.That(Row(below).Start, Is.GreaterThanOrEqualTo(Row(title).End), "what is below the title moves down with it");
            Assert.That(Row(date).Start, Is.EqualTo(1), "what is beside it stays");
        }

        // Rows that hold just what was drawn: the band is as high as in the design, and what fits stays where it was
        [TestCase("PageHeader")]
        [TestCase("PageFooter")]
        public async Task WithTextThatFits_ItHasItsDesignHeight(string band)
        {
            string html = await Html(Band(band, Textbox("Title", "title", 4, 0, true) + Rule(28)), Textbox("Body", "body", 0, 0, false));
            double[] rows = Rows(LayoutAround(html, "title"));
            string title = StyleOf(html, "title");

            Assert.That(rows.Sum(), Is.EqualTo(40).Within(0.01), "the space below the last item is kept");
            Assert.That(rows.Take(Row(title).Start - 1).Sum(), Is.EqualTo(4).Within(0.01), "the title's top");
            Assert.That(title, Does.Contain("box-sizing: border-box"), "its padding is part of its height, and does not make the row higher");
        }

        [Test]
        public async Task ALineBelowTheText_MovesDownWithIt()
        {
            string html = await Html(Band("PageHeader", Textbox("Title", Six, 4, 0, true) + Rule(28)), Textbox("Body", "body", 0, 0, false));
            string line = Regex.Match(html, @"<TABLE style=""([^""]*)""").Groups[1].Value;
            Assert.That(Row(line).Start, Is.GreaterThanOrEqualTo(Row(StyleOf(html, "one")).End));
            Assert.That(line, Does.Contain("LEFT: 0pt; TOP: 0pt;"), "its place in the grid is its design position");
        }

        // The same boxes in a rectangle of the header, and in the body
        [TestCase(true)]
        [TestCase(false)]
        public async Task InARectangleOrTheBody_TheTextMakesRoomToo(bool header)
        {
            string items = Textbox("Title", Six, 0, 0, true) + Textbox("Below", "below", 18, 0, false);
            string html = header ? await Html(Band("PageHeader", Box(items)), Textbox("Body", "body", 0, 0, false)) : await Html("", items);
            Assert.That(StyleOf(html, "one"), Does.Contain("min-height: 18pt"));
            Assert.That(Row(StyleOf(html, "below")).Start, Is.GreaterThanOrEqualTo(Row(StyleOf(html, "one")).End));
        }

        // A picture larger than its item made the header as high as itself, once the header could grow
        [TestCase("FitProportional", "contain")]
        [TestCase("Clip", "none")]
        public async Task APicture_KeepsTheSizeOfItsItem(string sizing, string fit)
        {
            string html = await Html(Band("PageHeader", Picture(sizing)), Textbox("Body", "body", 0, 0, false));
            string image = Regex.Match(html, "<img [^>]*>").Value;
            Assert.That(image, Does.Contain($"width: 60pt; height: 30pt; object-fit: {fit}; object-position: left top;"));
        }

        [Test]
        public async Task APictureThatSizesItself_IsNotGivenOne()
        {
            string html = await Html(Band("PageHeader", Picture("AutoSize")), Textbox("Body", "body", 0, 0, false));
            Assert.That(Regex.Match(html, "<img [^>]*>").Value, Is.Not.Empty.And.Not.Match("width|height"));
        }

        // The element that stands on the grid is the outermost one: the link, or what holds the bookmark
        [Test]
        public async Task ALinkOrABookmarkOnAPicture_LeavesItInItsPlace([Values] bool header, [Values] bool link, [Values] bool bookmark)
        {
            string items = Textbox("Title", "title", 0, 0, true) + Picture("FitProportional", (link ? Link : "") + (bookmark ? "<Bookmark>mark</Bookmark>" : ""));
            string html = header ? await Html(Band("PageHeader", items), Textbox("Body", "body", 0, 0, false)) : await Html("", items);
            string outer = Regex.Match(html, @"title</div>\s*<(\w+)[^>]*>").Value;
            string style = link || bookmark ? outer : Regex.Match(html, $@"\.{Regex.Match(outer, @"class='(\w+)'").Groups[1].Value}\s*\{{([^}}]*)\}}").Value;

            Assert.That(outer, Does.Contain(link ? "<a " : bookmark ? "<div id=\"mark\"" : "<img "));
            Assert.That(Rows(LayoutAround(html, "title")).Take(Row(style).Start - 1).Sum(), Is.EqualTo(5).Within(0.01));
            Assert.That(style, Does.Match(@"grid-column: 2 / 4"), "from 100pt, inside the title's 144, to 160");
        }

        [Test]
        public async Task ABookmarkOnARectangle_LeavesItInItsPlace()
        {
            string html = await Html(Band("PageHeader", Textbox("Title", "title", 0, 0, false) + Box(Textbox("Inside", "inside", 0, 0, false)).Replace("<Top>0pt</Top><Left>0pt</Left><Height>30pt", "<Bookmark>mark</Bookmark><Top>20pt</Top><Left>0pt</Left><Height>15pt")), Textbox("Body", "body", 0, 0, false));
            string outer = Regex.Match(html, @"<div id=""mark""[^>]*>").Value;
            Assert.That(Rows(LayoutAround(html, "title")).Take(Row(outer).Start - 1).Sum(), Is.EqualTo(20).Within(0.01));
        }

        [Test]
        public async Task InAPdf_TheHeaderKeepsItsHeight()
        {
            using var report = await Open(Band("PageHeader", Textbox("Title", Six, 0, 0, true)), Textbox("Body", "body", 0, 0, false));
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().ToArray();
            Assert.That(texts.Single(t => t.Text == "body").Y, Is.EqualTo(40).Within(0.01));
        }
    }
}
#endif
