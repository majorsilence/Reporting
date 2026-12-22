#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A table with Custom KeepLastGroupWithFooter true counts its Footer, at the height it grows
    /// to, in the room the last group kept together needs: the last group starts the next page
    /// when it fits what is left of the page but the footer does not fit under it.
    /// </summary>
    [TestFixture]
    public class TableLastGroupWithFooterTests
    {
        // Both leave the last detail row where it fits, so that only the group is in question,
        // and print each footer row where it fits.
        private const string Apart = "<KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow>"
            + "<KeepFooterRowsTogether>false</KeepFooterRowsTogether>";
        private const string WithFooter = "<Custom>" + Apart + "<KeepLastGroupWithFooter>true</KeepLastGroupWithFooter></Custom>";
        private const string Without = "<Custom>" + Apart + "</Custom>";

        private static string Row(string name, string value, string extra = "") =>
            $@"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
                 <Textbox Name=""{name}""><Value>{value}</Value>{extra}<Style><FontSize>10pt</FontSize></Style></Textbox>
               </ReportItems></TableCell></TableCells></TableRow>";

        // A 200pt page with no margins: groups "a" and "b", each a header and two details of
        // 20pt, kept together, take 120pt. The table's footer is one 20pt row whose text grows.
        private static string Rdl(string tableCustom, string footerText, bool keepTogether = true, string footerRows = null) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""K""><DataField>K</DataField></Field>
      <Field Name=""V""><DataField>V</DataField></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>200pt</Height><ReportItems>
    <Table Name=""T"">
      {tableCustom}
      <DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <TableGroups><TableGroup>
        <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Grouping>
        {(keepTogether ? "<KeepTogether>true</KeepTogether>" : "")}
        <Header><TableRows>{Row("Head", "=\"HEAD \" &amp; Fields!K.Value")}</TableRows></Header>
      </TableGroup></TableGroups>
      <Details><TableRows>{Row("Line", "=Fields!V.Value")}</TableRows></Details>
      <Footer><TableRows>{footerRows ?? Row("Total", footerText, "<CanGrow>true</CanGrow>")}</TableRows></Footer>
    </Table>
  </ReportItems></Body>
  <PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
</Report>";

        // About ten lines at 10pt in 200pt: far more than the 80pt left under the groups.
        private static readonly string Tall = "TOTAL " + string.Concat(Enumerable.Repeat("words to grow the footer ", 18));

        private static async Task<(int Page, PageText Text)[]> Printed(string rdl, string folder = null)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, Folder = folder }.Parse();
            if (folder != null)
                report.Folder = folder;
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var table = new DataTable();
            table.Columns.Add("K", typeof(string));
            table.Columns.Add("V", typeof(string));
            foreach (string k in new[] { "a", "b" })
                for (int i = 1; i <= 2; i++)
                    table.Rows.Add(k, k + i);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany((p, i) => p.Cast<PageItem>().OfType<PageText>().Select(t => (i, t)))
                .ToArray();
        }

        private static (int Page, float Y) Where((int Page, PageText Text)[] printed, string start) =>
            printed.Where(x => x.Text.Text.StartsWith(start)).Select(x => (x.Page, x.Text.Y)).First();

        [Test]
        public async Task TheLastGroup_StartsTheNextPage_WhenTheGrownFooterDoesNotFitUnderIt()
        {
            var printed = await Printed(Rdl(WithFooter, $"=\"{Tall}\""));

            Assert.That(Where(printed, "HEAD a"), Is.EqualTo((0, 0f)));
            Assert.That(Where(printed, "HEAD b").Page, Is.EqualTo(1));
            Assert.That(Where(printed, "HEAD b").Y, Is.EqualTo(0f).Within(0.5f));
            Assert.That(Where(printed, "TOTAL").Page, Is.EqualTo(1));
            Assert.That(Where(printed, "TOTAL").Y, Is.EqualTo(60f).Within(0.5f));
        }

        // About thirty lines: more than the 200pt page holds under the group on a page of its own,
        // so moving the group would gain nothing.
        [Test]
        public async Task TheLastGroup_Stays_WhenTheFooterWouldNotFitUnderItOnTheNextPageEither()
        {
            string taller = "TOTAL " + string.Concat(Enumerable.Repeat("words to grow the footer ", 54));
            var printed = await Printed(Rdl(WithFooter, $"=\"{taller}\""));

            Assert.That(Where(printed, "HEAD b"), Is.EqualTo((0, 60f)));
        }

        [Test]
        public async Task TheLastGroup_Stays_WhenTheFooterFitsUnderIt()
        {
            var printed = await Printed(Rdl(WithFooter, "=\"TOTAL\""));

            Assert.That(Where(printed, "HEAD b"), Is.EqualTo((0, 60f)));
            Assert.That(Where(printed, "TOTAL"), Is.EqualTo((0, 120f)));
        }

        [Test]
        public async Task WithoutTheOption_TheLastGroupStays_AndOnlyTheFooterMoves()
        {
            var printed = await Printed(Rdl(Without, $"=\"{Tall}\""));

            Assert.That(Where(printed, "HEAD b"), Is.EqualTo((0, 60f)));
            Assert.That(Where(printed, "TOTAL").Page, Is.EqualTo(1));
        }

        // A footer row that starts a new page on purpose prints there whatever the group does:
        // it does not count, nor do the rows after it.
        [Test]
        public async Task AFooterThatStartsANewPage_DoesNotCount()
        {
            string band = $@"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
                 <Rectangle Name=""Band""><PageBreakAtStart>true</PageBreakAtStart><ReportItems>
                   <Textbox Name=""Total""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height>
                     <Value>{Tall}</Value><CanGrow>true</CanGrow><Style><FontSize>10pt</FontSize></Style></Textbox>
                 </ReportItems></Rectangle>
               </ReportItems></TableCell></TableCells></TableRow>";
            var printed = await Printed(Rdl(WithFooter, "", footerRows: band));

            Assert.That(Where(printed, "HEAD b"), Is.EqualTo((0, 60f)));
            Assert.That(Where(printed, "TOTAL").Page, Is.EqualTo(1));
        }

        // The footer's rows count up to the first that holds a subreport: the tall row after a
        // small subreport prints where it fits, and the last group stays.
        [Test]
        public async Task RowsAfterASubreport_DoNotCount()
        {
            string folder = Path.Combine(Path.GetTempPath(), $"rdl-last-group-footer-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);
            try
            {
                // Two subreports, one a line and the other about ten: what a subreport grows to is
                // known only once it has run.
                foreach (var (name, text, height) in new[] { ("Summary", "SUMMARY", 10), ("Notes", Tall, 120) })
                    File.WriteAllText(Path.Combine(folder, name + ".rdl"), $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <Body><Height>{height}pt</Height><ReportItems>
    <Textbox Name=""S""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>{height}pt</Height><Value>{text}</Value>
      <Style><FontSize>10pt</FontSize></Style></Textbox>
  </ReportItems></Body>
</Report>");
                string SubRow(string name) => $@"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
                     <Rectangle Name=""Frame{name}""><ReportItems>
                       <Subreport Name=""Sub{name}""><ReportName>{name}</ReportName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>10pt</Height></Subreport>
                     </ReportItems></Rectangle>
                   </ReportItems></TableCell></TableCells></TableRow>";
                string rows = SubRow("Summary") + SubRow("Notes");
                var printed = await Printed(Rdl(WithFooter, "", footerRows: rows), folder);

                Assert.That(Where(printed, "HEAD b"), Is.EqualTo((0, 60f)));
                Assert.That(Where(printed, "SUMMARY").Page, Is.EqualTo(0),
                    string.Join(" | ", printed.Select(x => $"{x.Page}:{x.Text.Y:F0}:{x.Text.Text.Substring(0, Math.Min(8, x.Text.Text.Length))}")));
            }
            finally
            {
                try { Directory.Delete(folder, recursive: true); }
                catch (IOException) { }
            }
        }

        [Test]
        public async Task AGroupNotKeptTogether_Stays()
        {
            var printed = await Printed(Rdl(WithFooter, $"=\"{Tall}\"", keepTogether: false));

            Assert.That(Where(printed, "HEAD b"), Is.EqualTo((0, 60f)));
        }
    }
}
#endif
