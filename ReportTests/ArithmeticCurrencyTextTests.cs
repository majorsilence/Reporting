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
    /// Arithmetic on currency text parses the text as Visual Basic does, including the
    /// currency symbol, thousands separators, surrounding spaces and parentheses (ENG-06b).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    [SetCulture("en-US")]
    public class ArithmeticCurrencyTextTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public ArithmeticCurrencyTextTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [Test]
        public void CurrencyFormattingSeparators_AreDistinctFromNumberFormatting()
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ".";
            culture.NumberFormat.NumberGroupSeparator = ",";
            culture.NumberFormat.CurrencyDecimalSeparator = ",";
            culture.NumberFormat.CurrencyGroupSeparator = ".";
            culture.NumberFormat.CurrencySymbol = "$";

            Assert.That(NumericText.RemoveFormatting("$1.234,56", culture.NumberFormat), Is.EqualTo("1234.56"));
            Assert.That(NumericText.RemoveFormatting("1.25", culture.NumberFormat), Is.EqualTo("1.25"));
        }

        private static string Report(params string[] expressions)
        {
            string columns = string.Concat(Enumerable.Repeat("<TablixColumn><Width>70pt</Width></TablixColumn>", expressions.Length));
            string cells = string.Concat(expressions.Select((e, i) =>
                $@"<TablixCell><CellContents><Textbox Name=""T{i}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{e}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Custom><HorizontalPaging>false</HorizontalPaging></Custom>
  <Width>500pt</Width><PageHeight>200pt</PageHeight><PageWidth>600pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Money""><DataField>Money</DataField><TypeName>String</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns>{columns}</TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells>{cells}</TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers>{string.Concat(Enumerable.Repeat("<TablixMember />", expressions.Length))}</TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>{70 * expressions.Length}pt</Width><Height>20pt</Height>
    </Tablix>
  </ReportItems></Body>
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
                .Select(t => t.Text)
                .ToArray();
        }

        [Test]
        public async Task ArithmeticOnCurrencyText_ParsesSymbolsSeparatorsSpacesAndParentheses()
        {
            var data = new DataTable();
            data.Columns.Add("Money", typeof(string));
            data.Rows.Add("$5.00");

            string[] texts = await Texts(Report(
                @"=(FormatCurrency(5)) - 105",
                @"=""($5.00)"" - 1",
                @"=""-$5.00"" - 1",
                @"=""$1,234.50"" - 1",
                @"=""  2.50  "" * 2",
                @"=Fields!Money.Value - 1",
                @"=10 * Fields!Money.Value",
                @"=FormatCurrency(5) / 2",
                @"=1 - ""($5.00)"""), data);

            Assert.That(texts, Is.EqualTo(new[]
            {
                "-100", "-6", "-6", "1233.5", "5", "4", "50", "2.5", "6"
            }));
        }

        [Test]
        public void AccountingParentheses_MustWrapTheAmount()
        {
            var en = CultureInfo.GetCultureInfo("en-US");
            Assert.Throws<FormatException>(() => NumericText.ParseDouble("1(2)", en));
            Assert.That(NumericText.ParseDouble("($ 5.00)", en), Is.EqualTo(-5d));
        }

        [Test]
        public async Task FormatNumberArithmetic_UsesReportCulture()
        {
            var data = new DataTable();
            data.Columns.Add("Money", typeof(string));
            data.Rows.Add("5");
            string rdl = Report(@"=FormatNumber(1.5, 2) - 1")
                .Replace("</Report>", "<Language>en-US</Language></Report>");
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.That((await Texts(rdl, data))[0],
                    Is.EqualTo((1.5 - 1).ToString(new CultureInfo("de-DE"))));
                string stringRdl = Report(@"=FormatNumber(""1.5"", 2) - 1")
                    .Replace("</Report>", "<Language>en-US</Language></Report>");
                Assert.That((await Texts(stringRdl, data))[0],
                    Is.EqualTo((1.5 - 1).ToString(new CultureInfo("de-DE"))));
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Test]
        public async Task ConvertToString_UsesReportCultureBeforeArithmetic()
        {
            var data = new DataTable();
            data.Columns.Add("Money", typeof(string));
            data.Rows.Add("5");

            string rdl = Report(@"=Convert.ToString(1.5) - 1")
                .Replace("</Report>", "<Language>en-US</Language></Report>");
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.That((await Texts(rdl, data))[0],
                    Is.EqualTo((1.5 - 1).ToString(new CultureInfo("de-DE"))));
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Test]
        public async Task FieldText_IsParsedAsInvariantBeforeTheHostCulture()
        {
            var data = new DataTable();
            data.Columns.Add("Money", typeof(string));
            data.Rows.Add("1234.56");

            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                string[] texts = await Texts(Report(@"=Fields!Money.Value * 2"), data);
                Assert.That(texts[0], Is.EqualTo((2469.12).ToString(new CultureInfo("de-DE"))));
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Test]
        public async Task FieldText_FallsBackToTheReportCultureWhenInvariantCannotReadIt()
        {
            var data = new DataTable();
            data.Columns.Add("Money", typeof(string));
            data.Rows.Add("1.234,56");

            string rdl = Report(@"=Fields!Money.Value * 1")
                .Replace("</Report>", "<Language>de-DE</Language></Report>");
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.That(await Texts(rdl, data), Is.EqualTo(new[] { (1234.56).ToString(new CultureInfo("de-DE")) }));
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Test]
        public async Task ArithmeticOnNumericText_UsesTheReportCulture()
        {
            var data = new DataTable();
            data.Columns.Add("Money", typeof(string));
            data.Rows.Add("$5.00");

            string rdl = Report(@"=""1,50"" * 2")
                .Replace("</Report>", "<Language>fr-FR</Language></Report>");

            Assert.That(await Texts(rdl, data), Is.EqualTo(new[] { "3" }));
        }
    }
}
#endif
