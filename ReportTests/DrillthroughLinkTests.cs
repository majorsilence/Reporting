using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A Drillthrough action links to another report with the values of its parameters. In HTML the
    /// values printed as the name of a type, "System.Threading.Tasks.Task`1[System.String]", and the
    /// pages a viewer shows had no link at all.
    /// </summary>
    [TestFixture]
    public class DrillthroughLinkTests
    {
        private static string Rdl(string drillthrough) => $@"<?xml version=""1.0""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>x</CommandText></Query>
    <Fields><Field Name=""Id""><DataField>Id</DataField></Field><Field Name=""Region""><DataField>Region</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>1in</Height><ReportItems>
    <Table Name=""T""><DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width>
      <TableColumns><TableColumn><Width>4in</Width></TableColumn></TableColumns>
      <Details><TableRows><TableRow><Height>0.25in</Height><TableCells><TableCell><ReportItems>
        <Textbox Name=""Cell""><Value>=Fields!Region.Value</Value><Action><Drillthrough>{drillthrough}</Drillthrough></Action></Textbox>
      </ReportItems></TableCell></TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body><Width>5in</Width></Report>";

        private const string TwoParameters = @"<ReportName>Orders</ReportName><Parameters>
            <Parameter Name=""Id""><Value>=Fields!Id.Value</Value></Parameter>
            <Parameter Name=""Region""><Value>=Fields!Region.Value</Value><Omit>=Fields!Id.Value = 2</Omit></Parameter></Parameters>";

        private static async Task<Report> Load(string rdl)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            var t = new DataTable();
            t.Columns.Add("Id", typeof(int));
            t.Columns.Add("Region", typeof(string));
            t.Rows.Add(1, "R&D \"East\"");
            t.Rows.Add(2, "West");
            await report.DataSets["D"].SetData(t);
            await report.RunGetData(null);
            return report;
        }

        private static async Task<string[]> HtmlLinks(string rdl, OutputPresentationType type)
        {
            using var report = await Load(rdl);
            using var memory = new MemoryStreamGen();
            await report.RunRender(memory, type);
            return Regex.Matches(memory.GetText(), "<a [^>]*href=\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToArray();
        }

        [Test]
        public async Task Html_LinksWithTheParametersValues()
        {
            Assert.That(await HtmlLinks(Rdl(TwoParameters), OutputPresentationType.HTML), Is.EqualTo(new[]
            {
                "Orders.rdl?Id=1&amp;Region=R%26D%20%22East%22",
                "Orders.rdl?Id=2",
            }));
        }

        [Test]
        public async Task AspHtml_GoesThroughThePage()
        {
            Assert.That(await HtmlLinks(Rdl(TwoParameters), OutputPresentationType.ASPHTML), Is.EqualTo(new[]
            {
                "Default.aspx?rs:url=Orders.rdl&amp;Id=1&amp;Region=R%26D%20%22East%22",
                "Default.aspx?rs:url=Orders.rdl&amp;Id=2",
            }));
        }

        [Test]
        public async Task PageItems_CarryTheLink_ApartFromHyperlinks()
        {
            using var report = await Load(Rdl(TwoParameters));
            using Pages pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().ToArray();

            Assert.That(texts.Select(t => t.DrillthroughLink), Is.EqualTo(new[] { "Orders.rdl?Id=1&Region=R%26D%20%22East%22", "Orders.rdl?Id=2" }));
            Assert.That(texts.Select(t => t.HyperLink), Is.All.Null, "a PDF cannot open the report, so it gets no link");
        }

        [TestCase("<ReportName>Orders.rdl</ReportName>")]
        [TestCase("<ReportName>Orders</ReportName>")]
        public async Task WithoutParameters_TheLinkIsTheReport(string drillthrough)
        {
            Assert.That(await HtmlLinks(Rdl(drillthrough), OutputPresentationType.HTML), Is.EqualTo(new[] { "Orders.rdl", "Orders.rdl" }));
        }
    }
}
