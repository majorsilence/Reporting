#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The ".DateTime" suffix after a Fields!, Parameters! or ReportItems! reference is a
    /// no-op accessor, as it was on main alongside ".ToString()".
    /// </summary>
    [TestFixture]
    public class DateTimeSuffixTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static async Task<string[]> Texts(string rdl, Action<Report> supply = null)
        {
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            supply?.Invoke(report);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text))
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text)
                .ToArray();
        }

        private static string FieldsRdl(string expr) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>400pt</Width><PageHeight>500pt</PageHeight><PageWidth>500pt</PageWidth>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""When""><DataField>When</DataField><TypeName>DateTime</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>200pt</Height><ReportItems>
    <Textbox Name=""T""><Top>0pt</Top><Left>0pt</Left><Height>14pt</Height><Width>200pt</Width><Value>{expr}</Value></Textbox>
  </ReportItems></Body>
</Report>";

        private static void SupplyWhen(Report report)
        {
            var data = new DataTable("Data");
            data.Columns.Add("When", typeof(DateTime));
            data.Rows.Add(new DateTime(2026, 1, 2, 13, 45, 0));
            report.DataSets["Data"].SetData(data).GetAwaiter().GetResult();
        }

        [Test]
        public async Task FieldValue_HasTheDateTimeSuffix()
        {
            string plain = (await Texts(FieldsRdl("=Fields!When.Value"), SupplyWhen)).Single();
            string suffixed = (await Texts(FieldsRdl("=Fields!When.Value.DateTime"), SupplyWhen)).Single();

            Assert.That(suffixed, Is.EqualTo(plain));
        }

        [Test]
        public async Task ParameterValue_HasTheDateTimeSuffix()
        {
            string Rdl(string expr) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>400pt</Width><PageHeight>500pt</PageHeight><PageWidth>500pt</PageWidth>
  <ReportParameters>
    <ReportParameter Name=""P"">
      <DataType>DateTime</DataType>
      <DefaultValue><Values><Value>2026-01-02T13:45:00</Value></Values></DefaultValue>
      <Prompt>P</Prompt>
    </ReportParameter>
  </ReportParameters>
  <Body><Height>200pt</Height><ReportItems>
    <Textbox Name=""T""><Top>0pt</Top><Left>0pt</Left><Height>14pt</Height><Width>200pt</Width><Value>{expr}</Value></Textbox>
  </ReportItems></Body>
</Report>";
            string plain = (await Texts(Rdl("=Parameters!P.Value"))).Single();
            string suffixed = (await Texts(Rdl("=Parameters!P.Value.DateTime"))).Single();

            Assert.That(suffixed, Is.EqualTo(plain));
        }

        [Test]
        public async Task ReportItemValue_HasTheDateTimeSuffix()
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>400pt</Width><PageHeight>500pt</PageHeight><PageWidth>500pt</PageWidth>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""When""><DataField>When</DataField><TypeName>DateTime</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>200pt</Height><ReportItems>
    <List Name=""L""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>400pt</Width><Height>20pt</Height>
      <ReportItems>
        <Textbox Name=""N""><Top>0pt</Top><Left>0pt</Left><Width>180pt</Width><Height>14pt</Height><Value>=Fields!When.Value</Value></Textbox>
        <Textbox Name=""T""><Top>0pt</Top><Left>200pt</Left><Width>180pt</Width><Height>14pt</Height><Value>=ReportItems!N.Value.DateTime</Value></Textbox>
      </ReportItems>
    </List>
  </ReportItems></Body>
</Report>";
            string[] texts = await Texts(rdl, SupplyWhen);

            Assert.That(texts.Length, Is.EqualTo(2));
            Assert.That(texts[1], Is.EqualTo(texts[0]));
        }
    }
}
#endif
