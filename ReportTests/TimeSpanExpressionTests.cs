#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// DateTime.Subtract, TimeSpan.FromDays ... FromMilliseconds and the properties of the TimeSpan they give, as
    /// reports use them to print how long something took. None of them parsed, and a report with a parse error is
    /// refused by most hosts.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class TimeSpanExpressionTests
    {
        private readonly bool _native;

        public TimeSpanExpressionTests(bool native) => _native = native;

        private static string Textbox(string name, string value, string top = "0in") => $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow>
<Paragraphs><Paragraph><TextRuns><TextRun><Value>{System.Security.SecurityElement.Escape(value)}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
<Top>{top}</Top><Left>0in</Left><Height>0.25in</Height><Width>4in</Width></Textbox>";

        private static string Rdl(string items, string extras = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""N""><DataField>N</DataField></Field><Field Name=""Span""><DataField>Span</DataField></Field><Field Name=""Empty""><DataField>Empty</DataField></Field></Fields></DataSet></DataSets>
  <ReportSections><ReportSection>
    <Body><Height>4in</Height><ReportItems>{items}</ReportItems></Body><Width>6in</Width>
    <Page><PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>
  {extras}
</Report>";

        private async Task<Report> Parse(string rdl)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            var rows = new DataTable();
            rows.Columns.Add("Name", typeof(string));
            rows.Columns.Add("N", typeof(double));
            rows.Columns.Add("Span", typeof(TimeSpan));
            rows.Columns.Add("Empty", typeof(double));
            rows.Rows.Add("a", 1000.0, TimeSpan.FromHours(1), DBNull.Value);
            rows.Rows.Add("b", 124000.0, TimeSpan.FromHours(2), DBNull.Value);
            await report.DataSets["D"].SetData(rows);
            await report.RunGetData(null);
            return report;
        }

        private static string Errors(Report report) => string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>());

        private async Task<string> Text(string expression, string extras = "")
        {
            using var report = await Parse(Rdl(Textbox("T", expression), extras));
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors(report));
            var pages = await report.BuildPages();
            string text = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Single().Text;
            Assert.That(report.ErrorMaxSeverity, Is.Zero, Errors(report));
            return text;
        }

        private static string Number(double n) => n.ToString(CultureInfo.CurrentCulture);

        // ── DateTime.Subtract ────────────────────────────────────────────────────

        [TestCase("Days", "1")]
        [TestCase("Hours", "2")]
        [TestCase("Minutes", "30")]
        [TestCase("Seconds", "0")]
        [TestCase("hours", "2")]
        [TestCase("Hours.ToString", "2")]
        [TestCase("Hours.ToString()", "2")]
        [TestCase("Hours.ToString(\"00\")", "02")]
        [TestCase("ToString", "1.02:30:00")]
        [TestCase("ToString(\"d\\.hh\\:mm\")", "1.02:30")]
        public async Task TheTimeBetweenTwoDates(string member, string expected)
        {
            Assert.That(await Text($"=Today.Subtract(Today.AddHours(-26.5)).{member}"), Is.EqualTo(expected));
            Assert.That(await Text($"=(System.DateTime.Today.Subtract(Today.AddHours(-26.5))).{member}"), Is.EqualTo(expected));
        }

        [Test]
        public async Task TheTimeBetweenTwoDates_InTotal()
        {
            Assert.That(await Text("=Today.Subtract(Today.AddHours(-36)).TotalDays"), Is.EqualTo(Number(1.5)));
            Assert.That(await Text("=Today.Subtract(Today.AddHours(-36)).TotalHours + 1"), Is.EqualTo("37"));
            Assert.That(await Text("=Today.Subtract(Today.AddMinutes(-90)).TotalMinutes"), Is.EqualTo("90"));
            Assert.That(await Text("=Today.Subtract(Today.AddMinutes(-90)).TotalSeconds"), Is.EqualTo("5400"));
            Assert.That(await Text("=IIf(Today.Subtract(Today.AddMinutes(-90)).TotalMinutes > 60, \"long\", \"short\")"), Is.EqualTo("long"));
        }

        [Test]
        public async Task TheTimeTheReportTook_AsTheReportingServicesExamplesPrintIt()
        {
            // The variable ReportExecutionTime of the reports in ReportTests/Reports/RealWorld/ReportingServicesExamples.
            string Part(string member) => $"Right(\"00\" + (System.DateTime.Now.Subtract(Globals!ExecutionTime).{member}).ToString, 2)";
            string text = await Text("=\"Took \" + Variables!Took.Value",
                $"<Variables><Variable Name=\"Took\"><Value>={Part("Hours")} + \":\" + {Part("Minutes")} + \":\" + {Part("Seconds")}</Value></Variable></Variables>");
            Assert.That(text, Does.Match("^Took 00:0[0-9]:[0-5][0-9]$"));
        }

        [Test]
        public async Task ADateLessATimeSpan_IsADate()
        {
            string expected = DateTime.Today.AddDays(-2).ToString("yyyy-MM-dd");
            Assert.That(await Text("=Format(Today.Subtract(TimeSpan.FromDays(2)), \"yyyy-MM-dd\")"), Is.EqualTo(expected));
            Assert.That(await Text("=Today.Subtract(TimeSpan.FromDays(2)).ToString(\"yyyy-MM-dd\")"), Is.EqualTo(expected));
            Assert.That(await Text("=Format(Today.Subtract(Last(Fields!Span.Value, \"D\")), \"HH:mm\")"), Is.EqualTo("22:00"));
        }

        // ── TimeSpan ─────────────────────────────────────────────────────────────

        [TestCase("FromDays(1.5)", "1.12:00:00")]
        [TestCase("FromHours(1.5)", "01:30:00")]
        [TestCase("FromMinutes(1.5)", "00:01:30")]
        [TestCase("FromSeconds(90)", "00:01:30")]
        [TestCase("FromMilliseconds(1500)", "00:00:01.5000000")]
        [TestCase("fromseconds(-90)", "-00:01:30")]
        [TestCase("FromSeconds(\"90\")", "00:01:30")]
        [TestCase("FromMilliseconds(1999.6)", "00:00:02")]     // "accurate to the nearest millisecond"
        [TestCase("FromSeconds(1.0005)", "00:00:01.0010000")]
        public async Task ATimeSpanOfANumber(string call, string expected)
        {
            Assert.That(await Text($"=TimeSpan.{call}"), Is.EqualTo(expected));
            Assert.That(await Text($"=System.TimeSpan.{call}.ToString"), Is.EqualTo(expected));
        }

        [Test]
        public async Task ATimeSpan_InAFormat()
        {
            Assert.That(await Text(@"=TimeSpan.FromSeconds(3725).ToString(""hh\:mm\:ss"")"), Is.EqualTo("01:02:05"));
            Assert.That(await Text(@"=""Took "" & TimeSpan.FromSeconds(3725).ToString(""hh\:mm"") & "" hours"""), Is.EqualTo("Took 01:02 hours"));
            Assert.That(await Text(@"=Format(TimeSpan.FromSeconds(3725), ""hh\:mm\:ss"")"), Is.EqualTo("01:02:05"));
        }

        [Test]
        public async Task ATimeSpanOfAnAverage_AsTheExecutionLogReportPrintsIt()
        {
            Assert.That(await Text("=Mid(TimeSpan.FromMilliseconds(AVG(Fields!N.Value, \"D\")).ToString, 1, 8)"), Is.EqualTo("00:01:02"));
        }

        [Test]
        public async Task ATimeSpanOfAnEmptyValue_IsZero()
        {
            Assert.That(await Text("=TimeSpan.FromSeconds(Nothing)"), Is.EqualTo("00:00:00"));
            Assert.That(await Text("=TimeSpan.FromSeconds(Avg(Fields!Empty.Value, \"D\"))"), Is.EqualTo("00:00:00"));
            Assert.That(await Text("=TimeSpan.FromSeconds(Last(Fields!Empty.Value, \"D\")).ToString"), Is.EqualTo("00:00:00"));
        }

        [TestCase("=TimeSpan.FromFortnights(2)")]
        [TestCase("=TimeSpan.FromDays(2).Fortnights")]
        [TestCase("=Today.Subtract(TimeSpan.FromDays(2)).Hours")]      // a date has an Hour
        [TestCase("=(1 + 2).Hours")]
        public async Task AMemberThatDoesNotExist_IsStillAnError(string expression)
        {
            using var report = await Parse(Rdl(Textbox("T", expression)));
            Assert.That(report.ErrorMaxSeverity, Is.EqualTo(8), Errors(report));
        }

        // ── A chart in a report with a parse error ───────────────────────────────

        [TestCase(OutputPresentationType.HTML)]
        [TestCase(OutputPresentationType.PDF)]
        public async Task AChartInAReportWithAParseError_IsLeftOut(OutputPresentationType type)
        {
            const string chart = @"<Chart Name=""C""><DataSetName>D</DataSetName><Top>1in</Top><Left>0in</Left><Width>4in</Width><Height>2in</Height>
<Type>Column</Type><Subtype>Plain</Subtype>
<CategoryGroupings><CategoryGrouping><DynamicCategories><Grouping Name=""ByName""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping><Label>=Fields!Name.Value</Label></DynamicCategories></CategoryGrouping></CategoryGroupings>
<ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!N.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData></Chart>";
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""N""><DataField>N</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>4in</Height><ReportItems>
    <Textbox Name=""Bad""><Value>=NoSuchFunction(1)</Value><Top>0in</Top><Left>0in</Left><Height>0.25in</Height><Width>4in</Width></Textbox>
    <Textbox Name=""Good""><Value>still here</Value><Top>0.5in</Top><Left>0in</Left><Height>0.25in</Height><Width>4in</Width></Textbox>
    {chart}</ReportItems></Body><Width>6in</Width>
</Report>";
            using var report = await Parse(rdl);
            Assert.That(report.ErrorMaxSeverity, Is.EqualTo(8), Errors(report));
            using var output = new MemoryStreamGen();
            await report.RunRender(output, type);
            if (type == OutputPresentationType.HTML)
                Assert.That(output.GetText(), Does.Contain("still here"));
            else
                Assert.That(((System.IO.MemoryStream)output.GetStream()).Length, Is.GreaterThan(0));
        }
    }
}
#endif
