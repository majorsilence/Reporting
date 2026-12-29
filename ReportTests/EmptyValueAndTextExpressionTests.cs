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
    /// The titles reports build from their parameters: text joined to a value that is empty, vbCrLf and its like
    /// written alone, and Contains called on a text. Such a title was blank, printed the word vbCrLf, or did not parse.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class EmptyValueAndTextExpressionTests
    {
        private readonly bool _native;

        public EmptyValueAndTextExpressionTests(bool native) => _native = native;

        private const string Null = @"<DefaultValue><Values><Value xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xsi:nil=""true"" /></Values></DefaultValue>";

        private static string Default(params string[] values) => $"<DefaultValue><Values>{string.Concat(values.Select(v => $"<Value>{v}</Value>"))}</Values></DefaultValue>";

        private static string Parameter(string name, string type, string more = "") =>
            $@"<ReportParameter Name=""{name}""><DataType>{type}</DataType><Nullable>{(more.Contains("MultiValue") ? "false" : "true")}</Nullable>{more}<Prompt>{name}</Prompt></ReportParameter>";

        private static string Run(string value) => $"<TextRun><Value>{System.Security.SecurityElement.Escape(value)}</Value></TextRun>";

        private static string Textbox(params string[] runs) => $@"<Textbox Name=""T""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns>{string.Concat(runs.Select(Run))}</TextRuns></Paragraph></Paragraphs>
<Top>0in</Top><Left>0in</Left><Height>0.25in</Height><Width>4in</Width></Textbox>";

        private const string Rule = @"<Line Name=""L""><Top>0in</Top><Left>0in</Left><Height>0in</Height><Width>1in</Width></Line>";

        private async Task<Report> Open(string header, string body, string filter = "")
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""N""><DataField>N</DataField><TypeName>System.Int32</TypeName></Field></Fields>{filter}</DataSet></DataSets>
  <ReportSections><ReportSection>
    <Body><Height>2in</Height><ReportItems>{body}</ReportItems></Body><Width>6in</Width>
    <Page>{(header == null ? "" : $"<PageHeader><Height>0.5in</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>{header}</ReportItems></PageHeader>")}<PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>
  <ReportParameters>
    {Parameter("Start", "DateTime", Default("2024-01-14"))}{Parameter("End", "DateTime")}{Parameter("NullDate", "DateTime", Null)}
    {Parameter("NoText", "String")}{Parameter("NullText", "String", Null)}{Parameter("NullNumber", "Integer", Null)}{Parameter("Text", "String", Default("abc"))}
    {Parameter("Several", "String", "<MultiValue>true</MultiValue>" + Default("View", "Table"))}
  </ReportParameters>
  <Variables><Variable Name=""FormatDate""><Value>yyyy-MM-dd</Value></Variable></Variables>
</Report>";
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            var rows = new DataTable();
            rows.Columns.Add("Name", typeof(string));
            rows.Columns.Add("N", typeof(int));
            rows.Rows.Add("abc", 1);
            rows.Rows.Add("xyz", 2);
            await report.DataSets["D"].SetData(rows);
            await report.RunGetData(null);
            return report;
        }

        private static string Errors(Report report) => string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>());

        private static async Task<string> TextOf(Report report)
        {
            using (report)
            {
                Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors(report));
                var pages = await report.BuildPages();
                string text = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Single().Text;
                Assert.That(Errors(report), Does.Not.Contain("xception"));
                return text;
            }
        }

        private async Task<string> Text(params string[] runs) => await TextOf(await Open(null, Textbox(runs)));

        // ── Text joined to an empty value ────────────────────────────────────────

        [TestCase("=\"From: \" + Format(Parameters!End.Value, \"yyyy\")", "From: ")]
        [TestCase("=\"From: \" & Format(Parameters!End.Value, \"yyyy\")", "From: ")]
        [TestCase("=Format(Parameters!End.Value, \"yyyy\") & \" on\"", " on")]
        [TestCase("=\"a\" & Parameters!End.Value & \"b\"", "ab")]
        [TestCase("=\"a\" & Parameters!NullNumber.Value & \"b\"", "ab")]
        [TestCase("=\"a\" + Parameters!NoText.Value + \"b\"", "ab")]
        [TestCase("=\"%\" & Parameters!NullText.Value & \"%\"", "%%")]
        [TestCase("=\"a\" & Globals!ReportName & \"b\"", "ab")]
        [TestCase("=IsNothing(Parameters!NoText.Value & Parameters!NullText.Value)", "False")]
        public async Task TextAndAnEmptyValue_IsTheText(string expression, string expected)
            => Assert.That(await Text(expression), Is.EqualTo(expected));

        // The run the Reporting Services examples put after the report's name in their page headers.
        private static string Period(string start, string end) =>
            $@"=IIF(IsNothing(Parameters!{start}.Value) And IsNothing(Parameters!{end}.Value), """", vbcrlf)
                + IIF(IsNothing(Parameters!{start}.Value), """", ""From: "") + Format(Parameters!{start}.Value, Variables!FormatDate.Value)
                + IIF(IsNothing(Parameters!{end}.Value), """", "" To: "") + Format(Parameters!{end}.Value, Variables!FormatDate.Value)";

        [TestCase("Start", "End", "Title\nFrom: 2024-01-14")]
        [TestCase("Start", "NullDate", "Title\nFrom: 2024-01-14")]
        [TestCase("NullDate", "Start", "Title\n To: 2024-01-14")]
        [TestCase("NullDate", "End", "Title")]
        public async Task ATitleWithAPeriod_LeavesOutTheDateThatIsNotGiven(string start, string end, string expected)
            => Assert.That(await TextOf(await Open(Textbox("Title", Period(start, end)), Rule)), Is.EqualTo(expected));

        [Test]
        public async Task ATitleThatStartsWithAnEmptyReportName_IsPrinted()
            => Assert.That(await TextOf(await Open(Textbox("=Globals!ReportName", Period("Start", "End")), Rule)), Is.EqualTo("\nFrom: 2024-01-14"));

        // ── A default that is null ───────────────────────────────────────────────

        [TestCase("NullDate")]
        [TestCase("NullText")]
        [TestCase("NullNumber")]
        [TestCase("End")]
        public async Task ANullDefault_IsNoValue(string parameter)
        {
            Assert.That(await Text($"=IsNothing(Parameters!{parameter}.Value)"), Is.EqualTo("True"));
            using var report = await Open(null, Rule);
            var user = report.UserReportParameters.Cast<UserReportParameter>().Single(p => p.Name == parameter);
            Assert.That(await user.GetValueAsync(), Is.Null);
            Assert.That(await user.GetDefaultValueAsync(), Is.Null);
        }

        // ── vbCrLf and its like, alone ───────────────────────────────────────────

        [TestCase("vbCrLf", "a\nb")]
        [TestCase("vbcrlf", "a\nb")]
        [TestCase("vbNewLine", "a\nb")]
        [TestCase("vbCr", "a\nb")]
        [TestCase("vbLf", "a\nb")]
        [TestCase("Constants.vbCrLf", "a\nb")]
        public async Task ALineEnd_BreaksTheLine(string constant, string expected)
        {
            Assert.That(await Text($"=\"a\" & {constant} & \"b\""), Is.EqualTo(expected));
            Assert.That(await Text($"=Replace(\"a;b\", \";\", {constant})"), Is.EqualTo(expected));
        }

        [TestCase("vbCrLf", "13 2")]
        [TestCase("vbNewLine", "13 2")]
        [TestCase("vbCr", "13 1")]
        [TestCase("vbLf", "10 1")]
        [TestCase("VBTAB", "9 1")]
        public async Task TheConstants_AreTheCharactersVbGivesThem(string constant, string expected)
            => Assert.That(await Text($"=Asc({constant}) & \" \" & Len({constant})"), Is.EqualTo(expected));

        // ── Contains, StartsWith and EndsWith on a text ──────────────────────────

        [TestCase("\"abc\".Contains(\"b\")", "True")]
        [TestCase("\"abc\".Contains(\"B\")", "False")]
        [TestCase("\"abc\".contains(\"\")", "True")]
        [TestCase("Not \"abc\".Contains(\"z\")", "True")]
        [TestCase("\"abc\" . StartsWith(\"ab\")", "True")]
        [TestCase("\"abc\".EndsWith(\"ab\")", "False")]
        [TestCase("\"a1c\".Contains(1)", "True")]
        [TestCase("(\"ab\" & \"cd\").Contains(\"bc\")", "True")]
        [TestCase("\"a\" = \"b\" Or \"abc\".Contains(\"b\")", "True")]
        [TestCase("\"a\" = \"a\" And \"abc\".Contains(\"z\")", "False")]
        [TestCase("Parameters!Text.Value.Contains(\"b\")", "True")]
        [TestCase("Parameters!Text.Value = \"q\" Or Parameters!Text.Value.StartsWith(\"b\")", "False")]
        [TestCase("Parameters!Text.Value.ToString().Contains(\"b\")", "True")]
        [TestCase("First(Fields!Name.Value, \"D\").Contains(\"b\")", "True")]
        [TestCase("Join(Parameters!Several.Value, \", \").Contains(\"w, T\")", "True")]
        [TestCase("IIf(Join(Parameters!Several.Value, \", \").Contains(\"Table\"), \"in\", \"out\")", "in")]
        [TestCase("Parameters!Several.Value.Contains(\"View\")", "True")]        // one of the values, as before
        [TestCase("Parameters!Several.Value.Contains(\"Vie\")", "False")]
        public async Task ATextIsSearched(string expression, string expected)
            => Assert.That(await Text("=" + expression), Is.EqualTo(expected));

        [Test]
        public async Task TheTitleOfTheDatabaseDictionaryReport()
        {
            // As in ReportTests/Reports/RealWorld/ReportingServicesExamples/ServerReports/Database Dictionary.rdl, which joins the labels.
            string Title(string all) => $@"=IIF(Parameters!Several.Count = Count(Fields!Name.Value, ""D"") - 1 Or Join(Parameters!Several.Value, "", "").Contains(""{all}""),
                Nothing, Environment.NewLine + ""Object Type: "" + Join(Parameters!Several.Value, "", ""))";
            Assert.That(await Text("Title", Title("<ALL>")), Is.EqualTo("Title\nObject Type: View, Table"));
            Assert.That(await Text("Title", Title("View")), Is.EqualTo("Title"));
        }

        [TestCase("=Fields!Name.Value.Contains(\"b\")", 1)]
        [TestCase("=Fields!Name.Value.Contains(\"q\")", 0)]
        [TestCase("=Fields!Name.Value.StartsWith(\"x\") Or Fields!N.Value = 1", 2)]
        public async Task AFieldIsSearched(string filter, int kept)
        {
            string filters = $"<Filters><Filter><FilterExpression>{System.Security.SecurityElement.Escape(filter)}</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>=True</FilterValue></FilterValues></Filter></Filters>";
            Assert.That(await TextOf(await Open(null, Textbox("=\"kept \" & CountRows(\"D\")"), filters)), Is.EqualTo("kept " + kept));
        }

        [TestCase("=\"abc\".Contains")]
        [TestCase("=\"abc\".Contents(\"b\")")]
        [TestCase("=(1 + 2).Contains(\"3\")")]      // a number has no Contains
        public async Task WhatIsNoCallOnAText_IsStillAnError(string expression)
        {
            using var report = await Open(null, Textbox(expression));
            Assert.That(report.ErrorMaxSeverity, Is.EqualTo(8), Errors(report));
        }

        [Test]
        public async Task SearchingAnEmptyText_IsAnError()
        {
            using var report = await Open(null, Textbox("=Parameters!NoText.Value.Contains(\"b\")"));
            await report.BuildPages();
            Assert.That(Errors(report), Does.Contain("Exception evaluating"));
        }
    }
}
#endif
