#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A date converted to text for concatenation or CStr follows Visual Basic's rule:
    /// midnight gives the date alone, a time on the date adds the time, and a time alone
    /// gives the time alone, using the report culture (ENG-07).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class DateConcatTextTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public DateConcatTextTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(params string[] expressions)
        {
            string items = string.Concat(expressions.Select((e, i) =>
                $@"<Textbox Name=""T{i}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{e}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>{i * 20}pt</Top><Left>0pt</Left><Height>16pt</Height><Width>400pt</Width></Textbox>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>500pt</Width><PageHeight>400pt</PageHeight><PageWidth>600pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""When""><DataField>When</DataField><TypeName>DateTime</TypeName></Field>
      <Field Name=""WhenTime""><DataField>WhenTime</DataField><TypeName>DateTime</TypeName></Field>
      <Field Name=""TimeOnly""><DataField>TimeOnly</DataField><TypeName>DateTime</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>300pt</Height><ReportItems>{items}</ReportItems></Body>
  <ReportParameters>
    <ReportParameter Name=""D""><DataType>DateTime</DataType><Nullable>true</Nullable><Prompt>D</Prompt></ReportParameter>
    <ReportParameter Name=""E""><DataType>DateTime</DataType><Nullable>true</Nullable><Prompt>E</Prompt></ReportParameter>
  </ReportParameters>
  <Language>en-US</Language>
</Report>";
        }

        private async Task<string[]> Texts(string rdl, DataTable data, params (string, object)[] parameters)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(data);
            var values = new Dictionary<string, object>();
            foreach (var (name, value) in parameters)
                values[name] = value;
            await report.RunGetData(values);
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
        [SetCulture("")]
        public async Task ADateJoinedToText_DropsMidnightButKeepsATime()
        {
            var data = new DataTable();
            data.Columns.Add("When", typeof(DateTime));
            data.Columns.Add("WhenTime", typeof(DateTime));
            data.Columns.Add("TimeOnly", typeof(DateTime));
            data.Rows.Add(new DateTime(2026, 1, 1),
                new DateTime(2026, 1, 1, 9, 30, 0),
                new DateTime(1, 1, 1, 9, 30, 0));

            string[] texts = await Texts(Report(
                @"=""Date:   "" &amp; Parameters!D.Value",
                @"=""Date: "" &amp; Parameters!E.Value",
                @"=""Date: "" + First(Fields!When.Value, ""Data"")",
                @"=CStr(Parameters!D.Value)",
                @"=CStr(Parameters!E.Value)",
                @"=""Time: "" &amp; Fields!TimeOnly.Value",
                @"=""When: "" &amp; Fields!WhenTime.Value",
                @"=Fields!WhenTime.Value"), data,
                ("D", new DateTime(2026, 1, 1)),
                ("E", new DateTime(2026, 1, 1, 9, 30, 0)));

            Assert.That(texts.Take(7), Is.EqualTo(new[]
            {
                "Date:   1/1/2026",
                "Date: 1/1/2026 9:30:00 AM",
                "Date: 1/1/2026",
                "1/1/2026",
                "1/1/2026 9:30:00 AM",
                "Time: 9:30:00 AM",
                "When: 1/1/2026 9:30:00 AM"
            }));
            Assert.That(texts[7], Does.Contain("9:30:00"), "a whole-date textbox keeps its time");
        }

        [Test]
        public async Task ADateJoinedToText_UsesTheReportCulture()
        {
            var data = new DataTable();
            data.Columns.Add("When", typeof(DateTime));
            data.Columns.Add("WhenTime", typeof(DateTime));
            data.Columns.Add("TimeOnly", typeof(DateTime));
            data.Rows.Add(new DateTime(2026, 1, 1),
                new DateTime(2026, 1, 1, 9, 30, 0),
                new DateTime(1, 1, 1, 9, 30, 0));

            string rdl = Report(
                @"=""Date: "" &amp; Parameters!E.Value",
                @"=CStr(Parameters!D.Value)")
                .Replace("<Language>en-US</Language>", "<Language>fr-FR</Language>");

            Assert.That(await Texts(rdl, data,
                ("D", new DateTime(2026, 1, 1)),
                ("E", new DateTime(2026, 1, 1, 9, 30, 0))), Is.EqualTo(new[]
            {
                "Date: 01/01/2026 09:30:00",
                "01/01/2026"
            }));
        }
    }
}
#endif
