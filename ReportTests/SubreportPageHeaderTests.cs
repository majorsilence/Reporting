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
    /// A subreport in a table's row that runs on to another page prints there under the table's
    /// repeated header, as the table's own rows do. The subreport moves to the new page itself, and
    /// the page started with its rows, without the heading of the report around it. A row of the
    /// table's footer comes after the last group, so that group's repeated header is not one of
    /// the headers printed on a page the row starts.
    /// </summary>
    [TestFixture]
    public class SubreportPageHeaderTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-subreport-page-header-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "names.json"), "[{\"Name\":\"A\"},{\"Name\":\"B\"}]");
            File.WriteAllText(Path.Combine(_folder, "lines.json"),
                "[" + string.Join(",", Enumerable.Range(1, 9).Select(i => $"{{\"Line\":\"line {i}\"}}")) + "]");
            File.WriteAllText(Path.Combine(_folder, "Lines.rdl"), SubRdl());
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        private static string Cell(string name, string value) =>
            $"<TableCell><ReportItems><Textbox Name=\"{name}\"><Value>{value}</Value></Textbox></ReportItems></TableCell>";

        private static string Row(string name, string value) =>
            $"<TableRow><Height>20pt</Height><TableCells>{Cell(name, value)}</TableCells></TableRow>";

        private string Data(string file, string column) => $@"
  <DataSources><DataSource Name=""Json""><ConnectionProperties><DataProvider>Json</DataProvider>
    <ConnectString>file={Path.Combine(_folder, file)}</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>Json</DataSourceName><CommandText>columns={column}</CommandText></Query>
    <Fields><Field Name=""{column}""><DataField>{column}</DataField></Field></Fields></DataSet></DataSets>";

        // Nine lines of 20pt under a heading of its own, repeated: more than one page of 200pt.
        private string SubRdl() => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  {Data("lines.json", "Line")}
  <ReportParameters><ReportParameter Name=""Title""><DataType>String</DataType><AllowBlank>true</AllowBlank></ReportParameter></ReportParameters>
  <Body><Height>20pt</Height><ReportItems>
    <Table Name=""T""><DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Header><TableRows>{Row("H", "=\"sub \" &amp; Parameters!Title.Value")}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>
      <Details><TableRows>{Row("L", "=Fields!Line.Value")}</TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>";

        private static string SubRow(bool breakBefore, bool keep) => $@"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
          <Rectangle Name=""Band"">{(breakBefore ? "<PageBreakAtStart>true</PageBreakAtStart>" : "")}{(keep ? "<KeepTogether>true</KeepTogether>" : "")}<ReportItems>
            <Subreport Name=""Sub""><ReportName>Lines</ReportName>
              <Parameters><Parameter Name=""Title""><Value>=Fields!Name.Value</Value></Parameter></Parameters>
              <Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height></Subreport>
          </ReportItems></Rectangle></ReportItems></TableCell></TableCells></TableRow>";

        // Pages of 200pt: a heading, a group for each name whose header repeats, and the row with
        // the subreport as each group's footer or as the table's own.
        private string Rdl(bool inGroupFooter, bool breakBefore = false, bool bottomRow = false, bool keep = false) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  {Data("names.json", "Name")}
  <Body><Height>100pt</Height><ReportItems>
    <Table Name=""T""><DataSetName>Data</DataSetName>
      {(bottomRow ? "<Custom><FooterRowsAtBottomOfPage>1</FooterRowsAtBottomOfPage></Custom>" : "")}
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Header><TableRows>{Row("Heading", "HEADING")}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>
      <TableGroups><TableGroup>
        <Grouping Name=""ByName""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping>
        <Header><TableRows>{Row("Group", "=\"group \" &amp; Fields!Name.Value")}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>
        {(inGroupFooter ? $"<Footer><TableRows>{SubRow(breakBefore, keep)}</TableRows></Footer>" : "")}
      </TableGroup></TableGroups>
      <Details><TableRows>{Row("D", "=Fields!Name.Value")}</TableRows></Details>
      {(inGroupFooter && !bottomRow ? "" : $"<Footer><TableRows>{(inGroupFooter ? "" : SubRow(breakBefore, keep))}{(bottomRow ? Row("Foot", "FOOT") : "")}</TableRows></Footer>")}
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

        [Test]
        public async Task ASubreportInTheTablesFooter_RunsOnUnderTheTablesHeader()
        {
            var pages = await Printed(Rdl(inGroupFooter: false));

            // Page 1: the heading, two groups of a header and a record, the subreport's heading and
            // four lines. Page 2: the report's heading, the subreport's, and the five lines left.
            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0].Last(), Is.EqualTo("180 line 4"));
            Assert.That(pages[1], Is.EqualTo(new[] { "0 HEADING", "20 sub B", "40 line 5", "60 line 6", "80 line 7", "100 line 8", "120 line 9" }));
        }

        [Test]
        public async Task ASubreportInAGroupsFooter_RunsOnUnderTheGroupsHeaderToo()
        {
            var pages = await Printed(Rdl(inGroupFooter: true));

            Assert.That(pages[0].Take(4), Is.EqualTo(new[] { "0 HEADING", "20 group A", "40 A", "60 sub A" }));
            Assert.That(pages[0].Last(), Is.EqualTo("180 line 6"), "what is left of a page of 200pt");
            Assert.That(pages[1].Take(4), Is.EqualTo(new[] { "0 HEADING", "20 group A", "40 sub A", "60 line 7" }));
            Assert.That(pages[1].Skip(6).Select(t => t[(t.IndexOf(' ') + 1)..]).Take(3), Is.EqualTo(new[] { "group B", "B", "sub B" }), "the next group follows it");
        }

        // The table's bottom row, a page footer, prints on the page the subreport leaves too.
        [Test]
        public async Task ASubreportThatLeavesThePage_LeavesTheBottomRowOnIt()
        {
            var pages = await Printed(Rdl(inGroupFooter: false, bottomRow: true));

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.Multiple(() =>
            {
                Assert.That(pages[0].TakeLast(2), Is.EqualTo(new[] { "160 line 3", "180 FOOT" }));
                Assert.That(pages[1].Take(3), Is.EqualTo(new[] { "0 HEADING", "20 sub B", "40 line 4" }));
                Assert.That(pages[1].Last(), Is.EqualTo("180 FOOT"));
                Assert.That(pages.Sum(p => p.Count(t => t.EndsWith("FOOT"))), Is.EqualTo(2), "once a page");
            });
        }

        // Its nine lines and heading start 20pt above the bottom of the page.
        [Test]
        public async Task ASubreportTooTallForTheBottomRow_DoesNotPrintTheRowAgain()
        {
            string rdl = Rdl(inGroupFooter: false, bottomRow: true);
            string foot = Row("Foot", "FOOT");
            Assert.That(rdl, Does.Contain(foot));
            rdl = rdl.Replace(SubRow(false, false), "").Replace(foot, SubRow(false, false));

            var pages = await Printed(rdl);

            Assert.That(pages.Sum(p => p.Count(t => t.Contains(" sub "))), Is.EqualTo(2), "its heading, on the page it starts and the next");
            Assert.That(pages.Sum(p => p.Count(t => t.EndsWith("line 9"))), Is.EqualTo(1));
        }

        // The row ran on page 1 first, as far as its end, to find that it does not fit there.
        [Test]
        public async Task ARowKeptTogetherThatMovesToTheNextPage_LeavesTheBottomRowOnThePageBefore()
        {
            var pages = await Printed(Rdl(inGroupFooter: false, bottomRow: true, keep: true));

            Assert.That(pages[0], Is.EqualTo(new[] { "0 HEADING", "20 group A", "40 A", "60 group B", "80 B", "180 FOOT" }));
            Assert.That(pages[1].Take(3), Is.EqualTo(new[] { "0 HEADING", "20 sub B", "40 line 1" }));
            Assert.That(pages[1].Last(), Is.EqualTo("180 FOOT"));
        }

        [Test]
        public async Task ARowOfTheTablesFooter_StartsAPageWithoutTheLastGroupsHeader()
        {
            var pages = await Printed(Rdl(inGroupFooter: false, breakBefore: true));

            Assert.That(pages[1].Take(3), Is.EqualTo(new[] { "0 HEADING", "20 sub B", "40 line 1" }));
        }
    }
}
