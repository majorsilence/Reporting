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
    /// Member methods and indexes on a value expression: string, DateTime and array members
    /// the reports use, bound at run time to the value's own type (ENG-09).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class MemberCallTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public MemberCallTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(params string[] expressions)
        {
            string boxes = string.Concat(expressions.Select((e, i) =>
                $@"<Textbox Name=""T{i}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{e}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>{i * 20}pt</Top><Left>0pt</Left><Height>16pt</Height><Width>400pt</Width></Textbox>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>500pt</Width><PageHeight>500pt</PageHeight><PageWidth>600pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Header""><DataField>Header</DataField><TypeName>String</TypeName></Field>
      <Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""When""><DataField>When</DataField><TypeName>DateTime</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>400pt</Height><ReportItems>{boxes}</ReportItems></Body>
  <Language>en-US</Language>
</Report>";
        }

        private async Task<string[]> Texts(string rdl, DataTable data)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text.Replace('\u202F', ' '))
                .ToArray();
        }

        private static DataTable Data()
        {
            var table = new DataTable();
            table.Columns.Add("Header", typeof(string));
            table.Columns.Add("Qty", typeof(int));
            table.Columns.Add("When", typeof(DateTime));
            table.Rows.Add("To Main Depot", 5, new DateTime(2026, 1, 2));
            return table;
        }

        [Test]
        public async Task MemberCallsOnValues_AreBoundToTheValuesType()
        {
            string[] texts = await Texts(Report(
                @"=IIf(Replace(""Acme Express"", "" "", """").ToLower() = ""acmeexpress"", ""MATCH"", ""NO"")",
                @"=""a,b,c"".Split("","")(1)",
                @"=""Page "" &amp; Len(""abc"").ToString()",
                @"=IIf(Fields!Header.Value.ToLowerInvariant().Contains(""to main""), ""YES"", ""NO"")",
                @"=""a,b,c"".Split("","").Length",
                @"=""a,b,c"".Split("","")(0)",
                @"=IIf(Fields!Qty.Value.Equals(5), ""FIVE"", ""OTHER"")",
                @"=Fields!Header.Value.Substring(0, 2)",
                @"=Fields!Header.Value.Trim().StartsWith(""To"")",
                @"=Fields!When.Value.Year",
                @"=Fields!When.Value.AddDays(1).Day",
                @"=Fields!Header.Value.ToUpperInvariant()",
                @"=Fields!Header.Value.Split("" "")(0)"), Data());

            Assert.That(texts, Is.EqualTo(new[]
            {
                "MATCH", "b", "Page 3", "YES", "3", "a", "FIVE", "To", "True", "2026", "3", "TO MAIN DEPOT", "To"
            }));
        }
    }
}
#endif
