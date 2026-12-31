#if NET8_0_OR_GREATER
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A child of a container that advances onto a page already holding another child's content
    /// must not mark that content empty.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ContainerSiblingPageTests
    {
        private readonly bool _native;
        public ContainerSiblingPageTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Rdl()
        {
            string lines = string.Join("&#10;", Enumerable.Range(1, 12).Select(i => "L" + i));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <Width>200pt</Width><PageHeight>100pt</PageHeight><PageWidth>200pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>80pt</Height><ReportItems>
    <List Name=""L""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height>
      <Grouping Name=""G""><GroupExpressions><GroupExpression>=1</GroupExpression></GroupExpressions></Grouping>
      <ReportItems>
        <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{lines}</Value>
          <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs>
          <Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width><Style /></Textbox>
        <Rectangle Name=""R""><Top>0pt</Top><Left>120pt</Left><Width>60pt</Width><Height>20pt</Height>
          <PageBreakAtEnd>true</PageBreakAtEnd><ReportItems>
            <Textbox Name=""RT""><Paragraphs><Paragraph><TextRuns><TextRun><Value>R</Value></TextRun></TextRuns></Paragraph></Paragraphs>
              <Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>60pt</Width><Style /></Textbox>
          </ReportItems></Rectangle>
      </ReportItems>
    </List>
  </ReportItems></Body>
</Report>";
        }

        [Test]
        public async Task AChildReusingAPageWithSiblingContent_KeepsThatContent()
        {
            using var report = await new RDLParser(Rdl()) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Rows.Add("a");
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();

            Assert.That(pages.Count, Is.GreaterThan(1), string.Join(" || ", pages.Cast<Page>().Select(p => p.PageNumber + ":" + string.Join(",", p.Cast<PageItem>().OfType<PageText>().Select(t => t.Text)))));
            var page2 = pages.Cast<Page>().ElementAt(1).Cast<PageItem>().OfType<PageText>()
                .Select(t => t.Text).ToList();
            Assert.That(page2.Any(t => t.Contains("L12")), Is.True, string.Join(" | ", page2));
        }
    }
}
#endif
