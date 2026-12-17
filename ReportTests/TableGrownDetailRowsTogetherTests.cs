using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A table's Custom KeepDetailRowsTogether of true keeps the Details rows of one record on a page
    /// together as they print, counting what a Rectangle or Subreport in them grows to, which is not
    /// known before it has run. A record that ran past the bottom of the page starts the next one, and
    /// the header of the group it is the first of goes with it.
    /// </summary>
    [TestFixture]
    public class TableGrownDetailRowsTogetherTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        // A 190pt page with no margins. A record is a 20pt row and a 20pt Rectangle whose textbox
        // grows by a line of at least 10pt for each line of its text; a group is a 20pt header and
        // its records.
        private static string Rdl(string keep, bool repeatHeader = false) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>190pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString/></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS</DataSourceName><CommandText>SELECT 1</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Set""><DataField>Set</DataField></Field>
      <Field Name=""Note""><DataField>Note</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Table Name=""T"">
      <DataSetName>Data</DataSetName>{(keep == null ? "" : $"<Custom><KeepDetailRowsTogether>{keep}</KeepDetailRowsTogether></Custom>")}
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <TableGroups><TableGroup>
        <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!Set.Value</GroupExpression></GroupExpressions></Grouping>
        <Header><TableRows><TableRow><Height>20pt</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""H""><Value>=""H-"" &amp; Fields!Set.Value</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows>{(repeatHeader ? "<RepeatOnNewPage>true</RepeatOnNewPage>" : "")}</Header>
      </TableGroup></TableGroups>
      <Details><TableRows>
        <TableRow><Height>20pt</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""A""><Value>=""A-"" &amp; Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow>
        <TableRow><Height>20pt</Height><TableCells>
          <TableCell><ReportItems><Rectangle Name=""R""><ReportItems>
            <Textbox Name=""B""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height><CanGrow>true</CanGrow>
              <Value>=Fields!Note.Value</Value><Style><FontSize>10pt</FontSize></Style></Textbox>
          </ReportItems></Rectangle></ReportItems></TableCell>
        </TableCells></TableRow>
      </TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>";

        // What each page prints, a note by its first line.
        private static async Task<List<string>> Printed(string rdl, params (string Set, string Name, int Lines)[] records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var dt = new DataTable();
            foreach (string c in new[] { "Name", "Set", "Note" }) dt.Columns.Add(c, typeof(string));
            foreach (var (set, name, lines) in records)
                dt.Rows.Add(name, set, string.Join("\n", Enumerable.Range(0, lines).Select(i => i == 0 ? "B-" + name : "more")));
            await report.DataSets["Data"].SetData(dt);
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().Select(p => string.Join(" ", p.Cast<PageItem>().OfType<PageText>()
                .Select(t => t.Text.Split('\n')[0].Trim()).Where(t => t.Length > 1 && t[1] == '-'))).ToList();
        }

        // The header, record 1 and record 2 take 100pt, and record 3's rows as defined 40pt more;
        // its ten lines take it past 190pt.
        private static readonly (string, string, int)[] OneGroup = { ("x", "1", 1), ("x", "2", 1), ("x", "3", 10) };

        [Test]
        public async Task ARecordThatGrowsPastThePage_StartsTheNext()
        {
            var pages = await Printed(Rdl("true"), OneGroup);

            Assert.That(pages, Is.EqualTo(new[] { "H-x A-1 B-1 A-2 B-2", "A-3 B-3" }));
        }

        [TestCase(null)]
        [TestCase("false")]
        public async Task WithoutIt_TheRecordStartsWhereItsRowsAsDefinedFit(string keep)
        {
            var pages = await Printed(Rdl(keep), OneGroup);

            Assert.That(pages[0], Does.StartWith("H-x A-1 B-1 A-2 B-2 A-3"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task AGroupsFirstRecord_TakesTheHeaderWithIt(bool repeatHeader)
        {
            var pages = await Printed(Rdl("true", repeatHeader), ("x", "1", 1), ("x", "2", 1), ("y", "3", 10), ("y", "4", 10));

            string again = repeatHeader ? "H-y " : "";
            Assert.That(pages, Is.EqualTo(new[] { "H-x A-1 B-1 A-2 B-2", "H-y A-3 B-3", again + "A-4 B-4" }));
        }

        // A later record that moves leaves the header, and the records before it, where they are.
        [Test]
        public async Task ALaterRecord_MovesAlone()
        {
            var pages = await Printed(Rdl("true"), ("x", "1", 1), ("y", "2", 1), ("y", "3", 10));

            Assert.That(pages, Is.EqualTo(new[] { "H-x A-1 B-1 H-y A-2 B-2", "A-3 B-3" }));
        }

        // One that does not fit on a page of its own starts a page and runs on past it, once.
        [Test]
        public async Task ARecordTallerThanAPage_StartsAPageAndIsPrintedOnce()
        {
            var pages = await Printed(Rdl("true"), ("x", "1", 1), ("x", "2", 30));

            Assert.That(string.Join(" ", pages).Split(' ').Count(t => t == "A-2"), Is.EqualTo(1));
            Assert.That(pages[0], Is.EqualTo("H-x A-1 B-1"));
        }

        // The first of its group, it runs on from under the header.
        [Test]
        public async Task AGroupsFirstRecordTallerThanAPage_StaysUnderItsHeader()
        {
            var pages = await Printed(Rdl("true"), ("x", "1", 1), ("y", "2", 30), ("y", "3", 1));

            Assert.That(pages[0], Is.EqualTo("H-x A-1 B-1"));
            Assert.That(pages[1], Does.StartWith("H-y A-2 B-2"));
            Assert.That(string.Join(" ", pages).Split(' ').Count(t => t is "A-2" or "H-y"), Is.EqualTo(2));
        }
    }
}
