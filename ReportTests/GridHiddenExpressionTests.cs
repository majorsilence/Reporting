#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A Grid has no data of its own: its cells print the one-column dummy row, but its own
    /// Hidden expression reads the enclosing row, as it does on main.
    /// </summary>
    [TestFixture]
    public class GridHiddenExpressionTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Rdl() => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>300pt</Width><PageHeight>400pt</PageHeight><PageWidth>400pt</PageWidth>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>300pt</Height><ReportItems>
    <List Name=""L""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>300pt</Width><Height>40pt</Height>
      <ReportItems>
        <Textbox Name=""N""><Top>0pt</Top><Left>0pt</Left><Width>80pt</Width><Height>14pt</Height><Value>=Fields!Name.Value</Value></Textbox>
        <Grid Name=""G""><Top>16pt</Top><Left>0pt</Left><Width>80pt</Width>
          <Visibility><Hidden>=ReportItems!N.Value = &quot;b&quot;</Hidden></Visibility>
          <TableColumns><TableColumn><Width>80pt</Width></TableColumn></TableColumns>
          <Header><TableRows><TableRow><Height>14pt</Height><TableCells><TableCell><ReportItems>
            <Textbox Name=""GText""><Value>G</Value></Textbox>
          </ReportItems></TableCell></TableCells></TableRow></TableRows></Header>
        </Grid>
      </ReportItems>
    </List>
  </ReportItems></Body>
</Report>";

        private static async Task<Report> Load()
        {
            var report = await new RDLParser(Rdl()) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var data = new DataTable("Data");
            data.Columns.Add("Name", typeof(string));
            data.Rows.Add("a");
            data.Rows.Add("b");
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            return report;
        }

        [Test]
        public async Task AGridHiddenExpression_ReadsTheEnclosingRowInPages()
        {
            using var report = await Load();
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();

            Assert.That(texts, Is.EqualTo(new[] { "a", "G", "b" }));
        }

        [Test]
        public async Task AGridHiddenExpression_ReadsTheEnclosingRowInHtml()
        {
            using var report = await Load();
            using var memory = new MemoryStreamGen();
            await report.RunRender(memory, OutputPresentationType.HTML);
            string text = Regex.Replace(memory.GetText(), "<style.*?</style>|<script.*?</script>|<[^>]+>", "", RegexOptions.Singleline);
            var words = Regex.Split(text, @"\s+").Where(w => w.Length > 0).ToArray();

            Assert.That(words, Is.EquivalentTo(new[] { "a", "G", "b" }));
        }
    }
}
#endif
