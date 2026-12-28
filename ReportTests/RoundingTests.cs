#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Formatting a double rounds halves away from zero, as Reporting Services and .NET
    /// Framework do, rather than to even as modern .NET's double formatting does (ENG-05b).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class RoundingTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public RoundingTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(params (string expression, string format)[] items)
        {
            string boxes = string.Concat(items.Select((item, i) =>
                $@"<Textbox Name=""T{i}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{item.expression}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>{(item.format == null ? "" : $"<Format>{item.format}</Format>")}</Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>{i * 20}pt</Top><Left>0pt</Left><Height>16pt</Height><Width>300pt</Width></Textbox>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>400pt</Width><PageHeight>500pt</PageHeight><PageWidth>500pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>400pt</Height><ReportItems>{boxes}</ReportItems></Body>
  <Language>en-US</Language>
</Report>";
        }

        private async Task<string[]> Texts(string rdl, DataTable data)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y)
                .ThenBy(t => t.X)
                .Select(t => t.Text.Replace('\u202F', ' '))
                .ToArray();
        }

        [Test]
        public async Task FormattingADouble_RoundsHalvesAwayFromZero()
        {
            var data = new DataTable();
            data.Columns.Add("Qty", typeof(int));
            data.Rows.Add(2);
            data.Rows.Add(3);

            string rdl = Report(
                (@"=Avg(Fields!Qty.Value, ""Data"")", "N0"),
                ("=0.125", "N2"),
                ("=-2.5", "N0"),
                ("=2.5", "F0"),
                ("=2.5", "0"),
                ("=0.125", "0.00"),
                (@"=Format(0.125, ""N2"")", null),
                ("=FormatNumber(2.5, 0)", null),
                ("=FormatPercent(0.125, 0)", null),
                ("=FormatCurrency(2.5, 0)", null),
                ("=1E+30", "N0"));

            string[] texts = await Texts(rdl, data);

            Assert.That(texts.Take(10).ToArray(), Is.EqualTo(new[]
            {
                "3", "0.13", "-3", "3", "3", "0.13", "0.13", "3", "13%", "$3"
            }));
            Assert.That(texts[10], Is.EqualTo((1e30).ToString("N0", CultureInfo.GetCultureInfo("en-US"))),
                "a double outside decimal range keeps the double formatting path");
        }
    }
}
#endif
