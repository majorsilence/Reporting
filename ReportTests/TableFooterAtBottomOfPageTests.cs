using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A table's Custom FooterRowsAtBottomOfPage of n makes the last n rows of its Footer a footer
    /// for every page the table is on: they print at the foot of each page, and the table's other
    /// rows stop above them. The Footer's rows above those still print once, after the last row.
    /// Without it the Footer prints once, straight under the last row, as before.
    /// </summary>
    [TestFixture]
    public class TableFooterAtBottomOfPageTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        // A 400pt page with no margins: a 20pt header, 20pt details, and a Footer of a 20pt row
        // and a 40pt row.
        private static string Rdl(string custom, string details = DataRow, string footer = OnceRow,
            string pageFoot = "PAGEFOOT") => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>400pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString/></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS</DataSourceName><CommandText>SELECT 1</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Table Name=""T"">
      <DataSetName>Data</DataSetName>{custom}
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Header><TableRows><TableRow><Height>20pt</Height><TableCells>
        <TableCell><ReportItems><Textbox Name=""H""><Value>HEADER</Value></Textbox></ReportItems></TableCell>
      </TableCells></TableRow></TableRows></Header>
      <Details><TableRows>{details}</TableRows></Details>
      <Footer><TableRows>{footer}
        <TableRow><Height>40pt</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""PageFoot""><Value>{pageFoot}</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow>
      </TableRows></Footer>
    </Table>
  </ReportItems></Body>
</Report>";

        private const string DataRow = @"<TableRow><Height>20pt</Height><TableCells>
        <TableCell><ReportItems><Textbox Name=""D""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
      </TableCells></TableRow>";

        private const string OnceRow = @"
        <TableRow><Height>20pt</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""Once""><Value>ONCE</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow>";

        // A row of no height whose Rectangle breaks the page at its start or end, where hidden is
        // false.
        private static string BreakRow(string name, string at, string hidden = "false") => $@"
        <TableRow><Height>0pt</Height><TableCells>
          <TableCell><ReportItems><Rectangle Name=""{name}""><Visibility><Hidden>{hidden}</Hidden></Visibility>
            <PageBreakAt{at}>true</PageBreakAt{at}>
            <ReportItems><Textbox Name=""{name}T""><Value></Value></Textbox></ReportItems></Rectangle></ReportItems></TableCell>
        </TableCells></TableRow>";

        private const string OneRowAtBottom = "\n      <Custom><FooterRowsAtBottomOfPage>1</FooterRowsAtBottomOfPage></Custom>";

        private static async Task<List<List<PageText>>> Printed(string rdl, int rows)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var dt = new DataTable();
            dt.Columns.Add("Name", typeof(string));
            for (int i = 0; i < rows; i++) dt.Rows.Add("ROW-" + i);
            await report.DataSets["Data"].SetData(dt);
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().Select(p => p.Cast<PageItem>().OfType<PageText>().ToList()).ToList();
        }

        [Test]
        public async Task BottomRows_PrintAtTheFootOfThePage()
        {
            var pages = await Printed(Rdl(OneRowAtBottom), 3);

            Assert.That(pages, Has.Count.EqualTo(1));
            Assert.That(pages[0].Single(t => t.Text == "PAGEFOOT").Y, Is.EqualTo(360f).Within(0.5f));
            // The row above it still prints straight under the last row.
            Assert.That(pages[0].Single(t => t.Text == "ONCE").Y, Is.EqualTo(80f).Within(0.5f));
        }

        [Test]
        public async Task BottomRows_PrintOnEveryPage_AndTheRowsStopAboveThem()
        {
            var pages = await Printed(Rdl(OneRowAtBottom), 30);

            Assert.That(pages.Count, Is.GreaterThan(1));
            foreach (var page in pages)
            {
                var foot = page.Where(t => t.Text == "PAGEFOOT").ToList();
                Assert.That(foot, Has.Count.EqualTo(1));
                Assert.That(foot[0].Y, Is.EqualTo(360f).Within(0.5f));
                foreach (var row in page.Where(t => t.Text.StartsWith("ROW-") || t.Text == "ONCE"))
                    Assert.That(row.Y + row.H, Is.LessThanOrEqualTo(360f + 0.5f), row.Text);
            }
            Assert.That(pages.SelectMany(p => p).Count(t => t.Text == "ONCE"), Is.EqualTo(1));
            Assert.That(pages.Last().Any(t => t.Text == "ONCE"), Is.True);
            Assert.That(pages.SelectMany(p => p).Count(t => t.Text.StartsWith("ROW-")), Is.EqualTo(30));
        }

        [Test]
        public async Task BottomRows_PrintAtTheFootOfThePage_WithNoRows()
        {
            var pages = await Printed(Rdl(OneRowAtBottom), 0);

            Assert.That(pages, Has.Count.EqualTo(1));
            Assert.That(pages[0].Single(t => t.Text == "PAGEFOOT").Y, Is.EqualTo(360f).Within(0.5f));
            Assert.That(pages[0].Single(t => t.Text == "ONCE").Y, Is.EqualTo(20f).Within(0.5f));
        }

        [Test]
        public async Task WithoutIt_TheFooterPrintsOnceUnderTheLastRow()
        {
            var pages = await Printed(Rdl(""), 30);

            var all = pages.SelectMany(p => p).ToList();
            Assert.That(all.Count(t => t.Text == "PAGEFOOT"), Is.EqualTo(1));
            var last = pages.Last();
            Assert.That(last.Single(t => t.Text == "PAGEFOOT").Y,
                Is.EqualTo(last.Single(t => t.Text == "ONCE").Y + 20f).Within(0.5f));
        }


        // Each page ends with the bottom rows once, at its foot, and the rows on it above them.
        private static void AssertBottomRowsOnEveryPage(List<List<PageText>> pages)
        {
            foreach (var page in pages)
            {
                var foot = page.Where(t => t.Text == "PAGEFOOT").ToList();
                Assert.That(foot, Has.Count.EqualTo(1), "PAGEFOOT on page " + pages.IndexOf(page));
                Assert.That(foot[0].Y, Is.EqualTo(360f).Within(0.5f));
            }
        }

        [Test]
        public async Task BottomRows_PrintOnAPageARowBreaksAtItsEnd()
        {
            // A break row after the second record ends the first page there.
            string details = DataRow + BreakRow("Brk", "End", "=Fields!Name.Value &lt;&gt; \"ROW-1\"");
            var pages = await Printed(Rdl(OneRowAtBottom, details), 4);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0].Select(t => t.Text).Where(t => t.StartsWith("ROW-")), Is.EqualTo(new[] { "ROW-0", "ROW-1" }));
            AssertBottomRowsOnEveryPage(pages);
            Assert.That(pages[1].Count(t => t.Text == "ONCE"), Is.EqualTo(1));
        }

        [Test]
        public async Task BottomRows_PrintOnAPageARowBreaksAtItsStart()
        {
            // A break row before the third record ends the first page after the second.
            string details = BreakRow("Brk", "Start", "=Fields!Name.Value &lt;&gt; \"ROW-2\"") + DataRow;
            var pages = await Printed(Rdl(OneRowAtBottom, details), 4);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[1].Select(t => t.Text).Where(t => t.StartsWith("ROW-")), Is.EqualTo(new[] { "ROW-2", "ROW-3" }));
            AssertBottomRowsOnEveryPage(pages);
        }

        [Test]
        public async Task BottomRows_PrintOnAPageAFooterRowBreaks()
        {
            // The Footer's rows above the bottom rows break the page between them.
            string footer = OnceRow + BreakRow("Brk", "End") + @"
        <TableRow><Height>20pt</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""After""><Value>AFTER</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow>";
            var pages = await Printed(Rdl(OneRowAtBottom, footer: footer), 3);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0].Any(t => t.Text == "ONCE"), Is.True);
            Assert.That(pages[1].Any(t => t.Text == "AFTER"), Is.True);
            AssertBottomRowsOnEveryPage(pages);
        }

        // A break after the last record: the first page's bottom rows and the last page's are
        // both printed for that record.
        [TestCase("=\"PAGE \" &amp; Globals!PageNumber", "")]
        [TestCase("=\"PAGE \" &amp; Globals!PageNumber &amp; \" OF \" &amp; Globals!TotalPages", " OF 2")]
        public async Task BottomRows_ShowEachPagesOwnNumber_ForTheSameRow(string pageFoot, string ofTotal)
        {
            string details = DataRow + BreakRow("Brk", "End", "=Fields!Name.Value &lt;&gt; \"ROW-1\"");
            var pages = await Printed(Rdl(OneRowAtBottom, details, pageFoot: pageFoot), 2);

            Assert.That(pages, Has.Count.EqualTo(2));
            for (int i = 0; i < pages.Count; i++)
                Assert.That(pages[i].Where(t => t.Text.StartsWith("PAGE ")).Select(t => t.Text),
                    Is.EqualTo(new[] { "PAGE " + (i + 1) + ofTotal }));
        }
    }
}
