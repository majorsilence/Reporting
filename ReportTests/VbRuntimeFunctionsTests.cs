#if NET8_0_OR_GREATER
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// Visual Basic runtime functions and constants that Reporting Services reports call
    /// without the conversion pass: FormatNumber, FormatPercent, RSet, LSet, Str, Sign, Space,
    /// DateString, vbProperCase, vbUpperCase, vbLowerCase, vbCrLf, and Microsoft.VisualBasic calls.
    /// </summary>
    [TestFixture]
    public class VbRuntimeFunctionsTests
    {
        private CultureInfo _culture, _uiCulture;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _culture = CultureInfo.CurrentCulture;
            _uiCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("en-US");
        }

        [TearDown]
        public void TearDown()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }

        private static string Textbox(int i, string value) => $@"<Textbox Name=""T{i}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>{i}cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>10cm</Width><Style /></Textbox>";

        private static async Task<string[]> Texts(params string[] values)
        {
            string items = string.Join("", values.Select((v, i) => Textbox(i, v)));
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields>
    <Field Name=""Name""><DataField>Name</DataField></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>{items}</ReportItems><Height>20cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text)).Select(t => t.Text)).ToArray();
        }

        [Test]
        public async Task VbRuntimeFunctions()
        {
            string[] texts = await Texts(
                "=FormatNumber(1234.5, 1)",
                "=FormatNumber(1234.5, 0, 0, 0, 0)",
                "=FormatPercent(0.125, 1)",
                "=\"[\" &amp; RSet(\"ab\", 4) &amp; \"]\"",
                "=\"[\" &amp; LSet(\"ab\", 4) &amp; \"]\"",
                "=Str(5)",
                "=Sign(-3)",
                "=\"[\" &amp; Space(2) &amp; \"]\"",
                "=Microsoft.VisualBasic.Strings.Left(\"abc\", 2)",
                "=StrConv(\"abc\", vbProperCase)",
                "=\"a\" &amp; vbCrLf &amp; \"b\"");

            Assert.That(texts, Is.EqualTo(new[] { "1,234.5", "1235", "12.5%", "[  ab]", "[ab  ]", " 5", "-1", "[  ]", "ab", "Abc", "a\nb" }));
        }
    }
}
#endif
