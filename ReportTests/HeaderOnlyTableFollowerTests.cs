#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The items below a table that printed only its header rows, its details hidden, at the
    /// top of a page: what the table printed there is content, so a following table's header,
    /// or a text box, that does not fit under it moves to the next page, as it does below any
    /// other item.
    /// </summary>
    [TestFixture]
    public class HeaderOnlyTableFollowerTests
    {
        private static string HeaderTable(string name, string top, float height, string text, bool keepTogether = false) => $@"
    <Table Name=""{name}"">{top}
      <DataSetName>Data</DataSetName>
      <Width>200pt</Width>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Header>
        <TableRows><TableRow><Height>{height}pt</Height><TableCells><TableCell><ReportItems>
          <Rectangle Name=""R{name}"">{(keepTogether ? "<KeepTogether>true</KeepTogether>" : "")}<ReportItems>
            <Textbox Name=""Tb{name}""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>12pt</Height>
              <Value>{text}</Value><Style><FontSize>10pt</FontSize></Style></Textbox>
          </ReportItems></Rectangle>
        </ReportItems></TableCell></TableCells></TableRow></TableRows>
      </Header>
      <Details>
        <TableRows><TableRow><Height>0pt</Height><Visibility><Hidden>true</Hidden></Visibility><TableCells><TableCell><ReportItems>
          <Textbox Name=""Row{name}""><Value>=Fields!V.Value</Value></Textbox>
        </ReportItems></TableCell></TableCells></TableRow></TableRows>
      </Details>
    </Table>";

        private static string Rdl(string follower) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>300pt</Width>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""V""><DataField>V</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>300pt</Height><ReportItems>{HeaderTable("First", "", 200, "FIRST")}{follower}
  </ReportItems></Body>
  <PageHeight>300pt</PageHeight><PageWidth>400pt</PageWidth>
</Report>";

        // The page each text was printed on.
        private static async Task<int> PageOf(string rdl, string text)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            var table = new DataTable();
            table.Columns.Add("V", typeof(string));
            table.Rows.Add("row");
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return Enumerable.Range(0, pages.Count)
                .First(i => pages[i].Cast<PageItem>().OfType<PageText>().Any(t => t.Text == text)) + 1;
        }

        [Test]
        public async Task ATableHeaderThatDoesNotFitBelowIt_MovesToTheNextPage()
        {
            string rdl = Rdl(HeaderTable("Second", "<Top>200pt</Top>", 150, "SECOND"));

            int first = await PageOf(rdl, "FIRST"), second = await PageOf(rdl, "SECOND");

            Assert.Multiple(() =>
            {
                Assert.That(first, Is.EqualTo(1));
                Assert.That(second, Is.EqualTo(2));
            });
        }

        // A header row kept together, as a section printed whole is, moves on whole.
        [Test]
        public async Task ATableHeaderKeptTogetherThatDoesNotFitBelowIt_MovesToTheNextPage()
        {
            string rdl = Rdl(HeaderTable("Second", "<Top>200pt</Top>", 150, "SECOND", keepTogether: true));

            Assert.That(await PageOf(rdl, "SECOND"), Is.EqualTo(2));
        }

        [Test]
        public async Task ATextboxThatDoesNotFitBelowIt_MovesToTheNextPage()
        {
            string rdl = Rdl(@"
    <Textbox Name=""Below""><Top>200pt</Top><Left>0pt</Left><Width>200pt</Width><Height>150pt</Height>
      <Value>BELOW</Value><Style><FontSize>10pt</FontSize></Style></Textbox>");

            Assert.That(await PageOf(rdl, "BELOW"), Is.EqualTo(2));
        }

        // One that fits stays on the page.
        [Test]
        public async Task ATableHeaderThatFitsBelowIt_StaysOnThePage()
        {
            string rdl = Rdl(HeaderTable("Second", "<Top>200pt</Top>", 50, "SECOND"));

            Assert.That(await PageOf(rdl, "SECOND"), Is.EqualTo(1));
        }
    }
}
#endif
