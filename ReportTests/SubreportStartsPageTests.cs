using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// &lt;Custom&gt;&lt;SubreportStartsPage&gt; on a table row's kept-together Rectangle: a subreport in it that
    /// does not fit in what is left of the page starts the next one on its own, and what is above
    /// the subreport in the row stays, where the whole row moves without it.
    /// </summary>
    [TestFixture]
    public class SubreportStartsPageTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-subreport-starts-page-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "names.json"), "[{\"Name\":\"A\"},{\"Name\":\"B\"},{\"Name\":\"C\"}]");
            foreach (int lines in new[] { 2, 4 })
            {
                File.WriteAllText(Path.Combine(_folder, $"lines{lines}.json"),
                    "[" + string.Join(",", Enumerable.Range(1, lines).Select(i => $"{{\"Line\":\"{lines}-{i}\"}}")) + "]");
                File.WriteAllText(Path.Combine(_folder, $"Sub{lines}.rdl"), $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>100pt</Width>
  {Data($"lines{lines}.json", "Line")}
  <Body><Height>20pt</Height><ReportItems>
    <Table Name=""T""><DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>100pt</Width></TableColumn></TableColumns>
      <Details><TableRows>{Row("L", "=Fields!Line.Value")}</TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>");
            }
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        private static string Row(string name, string value) =>
            $"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems><Textbox Name=\"{name}\"><Value>{value}</Value></Textbox></ReportItems></TableCell></TableCells></TableRow>";

        private string Data(string file, string column) => $@"
  <DataSources><DataSource Name=""Json""><ConnectionProperties><DataProvider>Json</DataProvider>
    <ConnectString>file={Path.Combine(_folder, file)}</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>Json</DataSourceName><CommandText>columns={column}</CommandText></Query>
    <Fields><Field Name=""{column}""><DataField>{column}</DataField></Field></Fields></DataSet></DataSets>";

        private static string Text(string value, int top) =>
            $"<Textbox Name=\"{value}\"><Top>{top}pt</Top><Left>0pt</Left><Width>50pt</Width><Height>10pt</Height><Value>{value}</Value></Textbox>";

        // In a Rectangle of its own, as what surrounds it gives it a frame.
        private static string Sub(int lines, int top, int left = 0) =>
            $@"<Rectangle Name=""Frame{lines}""><Top>{top}pt</Top><Left>{left}pt</Left><Width>100pt</Width><Height>10pt</Height><ReportItems>
                 <Subreport Name=""Sub{lines}""><ReportName>Sub{lines}</ReportName><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>10pt</Height></Subreport>
               </ReportItems></Rectangle>";

        // Pages of 160pt: a heading and three records of 20pt, and a footer row of 60pt holding
        // the items, which fits below them at its own height.
        private string Rdl(bool startsPage, string items) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>160pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  {Data("names.json", "Name")}
  <Body><Height>100pt</Height><ReportItems>
    <Table Name=""T""><DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Header><TableRows>{Row("Heading", "HEADING")}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>
      <Details><TableRows>{Row("D", "=Fields!Name.Value")}</TableRows></Details>
      <Footer><TableRows>
        <TableRow><Height>60pt</Height><TableCells><TableCell><ReportItems>
          <Rectangle Name=""Band"">{(startsPage ? "<Custom><SubreportStartsPage>true</SubreportStartsPage></Custom>" : "")}
            <KeepTogether>true</KeepTogether><ReportItems>{items}</ReportItems></Rectangle>
        </ReportItems></TableCell></TableCells></TableRow>
        {Row("After", "AFTER")}
      </TableRows></Footer>
    </Table>
  </ReportItems></Body>
</Report>";

        private async Task<List<List<string>>> Printed(string rdl)
        {
            var report = await new RDLParser(rdl) { Folder = _folder }.Parse();
            report.Folder = _folder;
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4),
                report.ErrorItems == null ? "" : string.Join("; ", report.ErrorItems.Cast<object>()));
            return pages.Cast<Page>().Select(p => p.Cast<PageItem>().OfType<PageText>().OrderBy(t => t.Y)
                .Select(t => $"{t.Y:F0} {t.Text}").ToList()).ToList();
        }

        private static readonly string[] Records = { "0 HEADING", "20 A", "40 B", "60 C" };

        [TestCase(true)]
        [TestCase(false)]
        public async Task ASubreportThatDoesNotFit_StartsTheNextPage_AndWhatIsAboveItStays(bool startsPage)
        {
            // The subreport's four lines from 20pt down the row end 100pt down it, 20pt too low.
            var pages = await Printed(Rdl(startsPage, Text("SUBTOTAL", 5) + Sub(4, 20)));

            Assert.That(pages, Has.Count.EqualTo(2));
            if (startsPage)
            {
                Assert.That(pages[0], Is.EqualTo(Records.Append("85 SUBTOTAL")));
                Assert.That(pages[1], Is.EqualTo(new[] { "0 HEADING", "20 4-1", "40 4-2", "60 4-3", "80 4-4", "100 AFTER" }));
            }
            else
            {
                Assert.That(pages[0], Is.EqualTo(Records));
                Assert.That(pages[1].Take(2), Is.EqualTo(new[] { "0 HEADING", "25 SUBTOTAL" }));
            }
        }

        [Test]
        public async Task ASubreportThatFits_StaysInItsRow()
        {
            var pages = await Printed(Rdl(true, Text("SUBTOTAL", 5) + Sub(2, 20)));

            Assert.That(pages[0], Is.EqualTo(Records.Concat(new[] { "85 SUBTOTAL", "100 2-1", "120 2-2", "140 AFTER" })));
        }

        // The first fits by itself, but it runs down past where the second starts.
        [Test]
        public async Task ASubreportThatRunsPastTheTopOfTheOneThatMoves_MovesToo()
        {
            var pages = await Printed(Rdl(true, Text("SUBTOTAL", 5) + Sub(2, 20) + Sub(4, 30, left: 100)));

            Assert.That(pages[0], Is.EqualTo(Records.Append("85 SUBTOTAL")));
            Assert.That(pages[1].Take(3), Is.EqualTo(new[] { "0 HEADING", "20 2-1", "30 4-1" }), "10pt apart, as they are placed");
        }

        [Test]
        public async Task WithNothingAboveTheSubreport_TheRowMovesWhole()
        {
            var pages = await Printed(Rdl(true, Sub(4, 10)));

            Assert.That(pages[0], Is.EqualTo(Records));
            Assert.That(pages[1].Take(2), Is.EqualTo(new[] { "0 HEADING", "30 4-1" }));
        }
    }
}
