using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using UglyToad.PdfPig;

namespace ReportTests
{
    /// <summary>
    /// What does not fit between the left and right margins prints on further pages across, as SSRS
    /// prints it: an item that fits a page moves whole and takes what is right of it along, a wider
    /// one is on every page it reaches, a table breaks between columns that no cell spans, and the
    /// page header and numbering count every page.
    /// </summary>
    [TestFixture]
    public class HorizontalPagingTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        // 400pt between margins of 50pt.
        private static string Rdl(string width, string items, string custom = "", string header = null) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  {custom}
  <PageWidth>500pt</PageWidth><PageHeight>400pt</PageHeight>
  <LeftMargin>50pt</LeftMargin><RightMargin>50pt</RightMargin><TopMargin>20pt</TopMargin><BottomMargin>20pt</BottomMargin>
  <Width>{width}</Width>
  <PageHeader><Height>20pt</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>
    {header ?? Box("Number", 0, 0, 100, @"=""P"" &amp; Globals!PageNumber &amp; ""of"" &amp; Globals!TotalPages")}
  </ReportItems></PageHeader>
  <Body><Height>100pt</Height><ReportItems>{items}</ReportItems></Body>
</Report>";

        private static string Box(string name, int left, int top, int width, string value = null) =>
            $@"<Textbox Name=""{name}""><Left>{left}pt</Left><Top>{top}pt</Top><Width>{width}pt</Width><Height>15pt</Height><Value>{value ?? name}</Value></Textbox>";

        private static string Table(int[] columns, bool title, int hiddenFrom = int.MaxValue)
        {
            string Cells(string row) => string.Concat(columns.Select((_, i) =>
                $@"<TableCell><ReportItems><Textbox Name=""{row}{i}""><Value>{row}{i}</Value></Textbox></ReportItems></TableCell>"));
            string titleRow = title
                ? $@"<TableRow><Height>15pt</Height><TableCells><TableCell><ColSpan>{columns.Length}</ColSpan><ReportItems><Textbox Name=""Title""><Value>Title</Value></Textbox></ReportItems></TableCell></TableCells></TableRow>"
                : "";
            return $@"<Grid Name=""T""><Left>0pt</Left><Top>0pt</Top>
  <TableColumns>{string.Concat(columns.Select((w, i) => $"<TableColumn><Width>{w}pt</Width>{(i >= hiddenFrom ? "<Visibility><Hidden>true</Hidden></Visibility>" : "")}</TableColumn>"))}</TableColumns>
  <Header><TableRows>{titleRow}<TableRow><Height>15pt</Height><TableCells>{Cells("H")}</TableCells></TableRow></TableRows></Header></Grid>";
        }

        // The words of each page with their left edges.
        private static async Task<List<Dictionary<string, double>>> Render(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            await report.RunGetData(null);
            var sg = new MemoryStreamGen(null, null, "pdf");
            await report.RunRender(sg, OutputPresentationType.PDF);
            using var pdf = PdfDocument.Open(((MemoryStream)sg.GetStream()).ToArray());
            return pdf.GetPages().Select(p => p.GetWords().ToDictionary(w => w.Text, w => w.BoundingBox.Left)).ToList();
        }

        [Test]
        public async Task AnItemThatCrossesTheEdge_MovesWhole_WithWhatIsRightOfItInItsRow()
        {
            var pages = await Render(Rdl("700pt", Box("Stays", 0, 0, 100) + Box("Crosses", 351, 0, 100) + Box("Follows", 460, 0, 50) + Box("Below", 460, 50, 50)));

            Assert.That(pages.Select(p => string.Join(" ", p.Keys.OrderBy(k => k))), Is.EqualTo(new[] { "P1of2 Stays", "Below Crosses Follows P2of2" }));
            Assert.That(pages[1]["Crosses"], Is.EqualTo(50).Within(2));
            Assert.That(pages[1]["Follows"], Is.EqualTo(160).Within(2), "pushed on by as much as the one before it");
            Assert.That(pages[1]["Below"], Is.EqualTo(110).Within(2), "not in its row: where the page's edge puts it");
        }

        [Test]
        public async Task AnItemWiderThanAPage_IsOnEveryPageItReaches()
        {
            var pages = await Render(Rdl("900pt", Box("Wide", 0, 0, 850)));

            Assert.That(pages, Has.Count.EqualTo(3));
            Assert.That(pages.Select(p => p["Wide"]), Is.EqualTo(new[] { 50.0, -350, -750 }).Within(2));
        }

        [Test]
        public async Task ATable_BreaksBetweenColumns()
        {
            var pages = await Render(Rdl("550pt", Table(new[] { 150, 150, 150, 100 }, title: false)));

            Assert.That(pages.Select(p => string.Join(" ", p.Keys.OrderBy(k => k))), Is.EqualTo(new[] { "H0 H1 P1of2", "H2 H3 P2of2" }));
            Assert.That(pages[1]["H2"], Is.EqualTo(50).Within(2));
        }

        [Test]
        public async Task ATable_WithACellOverAllItsColumns_IsCutAtTheEdge()
        {
            var pages = await Render(Rdl("550pt", Table(new[] { 150, 150, 150, 100 }, title: true)));

            Assert.That(pages.Select(p => string.Join(" ", p.Keys.OrderBy(k => k))), Is.EqualTo(new[] { "H0 H1 H2 P1of2 Title", "H2 H3 P2of2 Title" }));
            Assert.That(pages[1]["H2"], Is.EqualTo(-50).Within(2));
        }

        [TestCase("410pt", 1, TestName = "BlankSpaceRightOfTheItems_DoesNotMakeAPage")]
        [TestCase("400pt", 1, TestName = "ABodyThatFits_IsOnePage")]
        public async Task SpaceCounts(string width, int expected) =>
            Assert.That(await Render(Rdl(width, Box("Stays", 0, 0, 100))), Has.Count.EqualTo(expected));

        [Test]
        public async Task AReportWithNoWidth_IsAsWideAsItsItems() =>
            Assert.That(await Render(Rdl("1pt", Box("Stays", 0, 0, 100)).Replace("<Width>1pt</Width>", "")), Has.Count.EqualTo(1));

        [Test]
        public async Task HiddenColumns_NarrowTheBody() =>
            Assert.That(await Render(Rdl("550pt", Table(new[] { 150, 150, 150, 100 }, title: false, hiddenFrom: 2))), Has.Count.EqualTo(1));

        [Test]
        public async Task OneWideItem_AddsPagesOnlyToThePageItIsOn()
        {
            string rdl = Rdl("400pt",
                Box("First", 0, 0, 100) + Box("Wide", 0, 350, 460) +
                @"<Textbox Name=""Break""><Left>0pt</Left><Top>20pt</Top><Width>100pt</Width><Height>15pt</Height><Value>Break</Value><PageBreak><BreakLocation>End</BreakLocation></PageBreak></Textbox>");
            var pages = await Render(rdl);
            Assert.That(pages, Has.Count.EqualTo(3));
            Assert.That(pages[0].Keys, Does.Contain("First"));
            Assert.That(pages[1].Keys, Does.Contain("Wide"));
        }

        [Test]
        public async Task APageNumberInTheBody_FollowsTheItemToItsHorizontalPage()
        {
            string rdl = Rdl("500pt", @"<Textbox Name=""Body""><Left>400pt</Left><Top>0pt</Top><Width>100pt</Width><Height>15pt</Height><Value>=""Body"" &amp; Globals!PageNumber</Value></Textbox>");
            var pages = await Render(rdl);
            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[1].Keys, Does.Contain("Body2"));
        }

        [Test]
        public async Task APageHeaderReportItemValue_FollowsTheItemToItsHorizontalPage()
        {
            string header = Box("Head", 0, 0, 150, @"=""Head"" &amp; ReportItems!Crosses.Value");
            var pages = await Render(Rdl("700pt", Box("Stays", 0, 0, 100) + Box("Crosses", 351, 0, 100), header: header));

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0].Keys, Does.Not.Contain("HeadCrosses"));
            Assert.That(pages[1].Keys, Does.Contain("HeadCrosses"));
        }

        [Test]
        public async Task ATableRunningIntoTheRightMargin_StaysOnOnePage() =>
            Assert.That(await Render(Rdl("402pt", Table(new[] { 150, 150, 100, 2 }, title: false))), Has.Count.EqualTo(1));

        [Test]
        public async Task AStyledBodyWithNoWidth_DoesNotPageOnItsAssumedWidth() =>
            Assert.That(await Render(Rdl("1pt", Box("Stays", 0, 0, 100))
                .Replace("<Width>1pt</Width>", "")
                .Replace("<Body>", "<Body><Style><Border><Style><Default>Solid</Default></Style></Border></Style>")), Has.Count.EqualTo(1));

        [Test]
        public async Task ASplitPage_IsClippedInPptx()
        {
            var report = await new RDLParser(Rdl("500pt", Box("Wide", 0, 0, 500))) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            await report.RunGetData(null);
            var sg = new MemoryStreamGen(null, null, "pptx");
            await report.RunRender(sg, OutputPresentationType.PPTX);
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(((MemoryStream)sg.GetStream()).ToArray()));
            Assert.That(zip.Entries.Count(e => e.FullName.StartsWith("ppt/slides/slide", System.StringComparison.Ordinal)), Is.EqualTo(2));
            using var slide2 = new System.IO.StreamReader(zip.GetEntry("ppt/slides/slide2.xml").Open());
            string xml = slide2.ReadToEnd();
            Assert.That(xml, Does.Contain("<p:pic>"));
            Assert.That(xml, Does.Not.Contain("x=\"-"), "no shape is drawn at a negative x on the continuation slide");
        }

        [Test]
        public async Task AReportCutAtItsMargins_IsNotSplit() =>
            Assert.That(await Render(Rdl("900pt", Box("Wide", 0, 0, 850), "<Custom><ClipToMargins>true</ClipToMargins></Custom>")), Has.Count.EqualTo(1));

        [Test]
        public async Task AReportWithHorizontalPagingOff_IsNotSplit() =>
            Assert.That(await Render(Rdl("900pt", Box("Wide", 0, 0, 850), "<Custom><HorizontalPaging>false</HorizontalPaging></Custom>")), Has.Count.EqualTo(1));
    }
}
