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
    /// A null in a field that holds numbers. Joined to a text it is an empty text, not the word NaN, and an average,
    /// a deviation or a variance leaves it out, whether or not the report declares the field's type.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class EmptyNumberTests
    {
        private readonly bool _native;

        public EmptyNumberTests(bool native) => _native = native;

        private const string Untyped = "";
        private static readonly string[] NumberTypes = { "System.Int32", "System.Double", "System.Decimal" };
        private static readonly string[] AllTypes = { "System.Int32", "System.Double", "System.Decimal", "System.String", Untyped };

        private static string Textbox(string name, string expression, string more = "") => $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{System.Security.SecurityElement.Escape(expression)}</Value></TextRun></TextRuns></Paragraph></Paragraphs>{more}
<Height>0.25in</Height><Width>4in</Width></Textbox>";

        // A row of the table per record
        private static string Table(string textbox) => $@"<Tablix Name=""Table""><TablixBody><TablixColumns><TablixColumn><Width>4in</Width></TablixColumn></TablixColumns>
<TablixRows><TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents>{textbox}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
<TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Records"" /></TablixMember></TablixMembers></TablixRowHierarchy>
<DataSetName>D</DataSetName><Height>0.25in</Height><Width>4in</Width></Tablix>";

        private async Task<Report> Open(string body, string type, params int?[] amounts)
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Row""><DataField>Row</DataField><TypeName>System.Int32</TypeName></Field>
      <Field Name=""Amount""><DataField>Amount</DataField>{(type == Untyped ? "" : $"<TypeName>{type}</TypeName>")}</Field>
      <Field Name=""Same""><Value>=Fields!Amount.Value</Value></Field></Fields></DataSet></DataSets>
  <ReportSections><ReportSection>
    <Body><Height>2in</Height><ReportItems>{body}</ReportItems></Body><Width>6in</Width>
    <Page><PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>
</Report>";
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            var rows = new DataTable();
            rows.Columns.Add("Row", typeof(int));
            rows.Columns.Add("Amount", typeof(object));
            for (int i = 0; i < amounts.Length; i++)
                rows.Rows.Add(i + 1, amounts[i] is int n ? type switch
                {
                    "System.Int32" => n,
                    "System.Decimal" => (decimal)n,
                    "System.String" => n.ToString(CultureInfo.InvariantCulture),
                    _ => (object)(double)n
                } : DBNull.Value);
            await report.DataSets["D"].SetData(rows);
            await report.RunGetData(null);
            return report;
        }

        private static string Errors(Report report) => string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>());

        private static async Task<string[]> TextsOf(Report report)
        {
            using (report)
            {
                Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors(report));
                var pages = await report.BuildPages();
                string[] texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Select(t => t.Text).ToArray();
                Assert.That(Errors(report), Does.Not.Contain("xception"));
                return texts;
            }
        }

        // What an expression gives in the only row of a table, whose amount is null
        private async Task<string> OfANull(string expression, string type) =>
            (await TextsOf(await Open(Table(Textbox("T", expression)), type, new int?[] { null }))).Single();

        // ── As text ──────────────────────────────────────────────────────────────

        [Test]
        public async Task JoinedToAText_ItIsAnEmptyText(
            [Values("=\"a\" & Fields!Amount.Value & \"b\"", "=\"a\" + Fields!Amount.Value + \"b\"", "=\"a\" & Fields(\"Amount\").Value & \"b\"",
                "=\"a\" & Fields!Same.Value & \"b\"", "=\"a\" & CStr(Fields!Amount.Value) & \"b\"", "=\"a\" & Fields!Amount.Value.ToString() & \"b\"",
                "=\"a\" & First(Fields!Amount.Value) & \"b\"", "=\"a\" & Last(Fields!Amount.Value) & \"b\"", "=\"a\" & RunningValue(Fields!Amount.Value, Max, Nothing) & \"b\"",
                "=\"a\" & IIf(True, Fields!Amount.Value, 0) & \"b\"", "=\"a\" & IIf(False, \"x\", Fields!Amount.Value) & \"b\"",
                "=\"a\" & String.Format(\"{0:0.00}\", Fields!Amount.Value) & \"b\"", "=\"a\" & Convert.ToString(Fields!Amount.Value) & \"b\"",
                "=\"a\" & Trim(Fields!Amount.Value) & UCase(Fields!Amount.Value) & LCase(Fields!Amount.Value) & \"b\"",
                "=\"a\" & Left(Fields!Amount.Value, 2) & Mid(Fields!Amount.Value, 1, 2) & Right(Fields!Amount.Value, 2) & \"b\"",
                "=\"a\" & Replace(Fields!Amount.Value, \"N\", \"n\") & \"b\"")] string expression,
            [ValueSource(nameof(AllTypes))] string type)
            => Assert.That(await OfANull(expression, type), Is.EqualTo("ab"));

        // Arithmetic on an empty number has no value, and prints nothing by itself
        [Test]
        public async Task WhatIsWorkedOutFromIt_IsAnEmptyTextToo(
            [Values("Fields!Amount.Value * 2.5", "-Fields!Amount.Value", "Round(Fields!Amount.Value, 1)", "Abs(Fields!Amount.Value)", "CDbl(Fields!Amount.Value)",
                "Format(Fields!Amount.Value, \"0.00\")", "Format(-Fields!Amount.Value, \"0.00\")", "FormatCurrency(Fields!Amount.Value)")] string expression,
            [ValueSource(nameof(NumberTypes))] string type)
        {
            Assert.That(await OfANull($"=\"a\" & {expression} & \"b\"", type), Is.EqualTo("ab"));
            Assert.That(await OfANull($"={expression}", type), Is.Empty);
        }

        [TestCase("=Len(Fields!Amount.Value)", "0")]
        [TestCase("=InStr(Fields!Amount.Value, \"N\")", "0")]
        [TestCase("=Fields!Amount.Value & \"\" = \"\"", "True")]
        [TestCase("=Fields!Amount.Value Like \"*N*\"", "False")]
        [TestCase("=Fields!Amount.Value = Nothing", "True")]
        [TestCase("=IsNothing(Fields!Amount.Value)", "True")]
        [TestCase("=IsNothing(IIf(False, 1, Fields!Amount.Value))", "True")]
        [TestCase("=IIf(IsNothing(Fields!Amount.Value), \"none\", \"some\")", "none")]
        public async Task ATestOfIt_FindsNoText(string expression, string expected)
        {
            foreach (string type in NumberTypes)
                Assert.That(await OfANull(expression, type), Is.EqualTo(expected), type);
        }

        [Test]
        public async Task ATextThatReadsNaN_IsKept()
        {
            Assert.That(await OfANull("=\"a\" & \"NaN\" & CStr(\"NaN\") & Trim(\"NaN\")", "System.Double"), Is.EqualTo("aNaNNaNNaN"));
        }

        [Test]
        public async Task ATooltipMadeOfIt_IsEmpty()
        {
            using var report = await Open(Table(Textbox("T", "text", "<ToolTip>=Fields!Amount.Value</ToolTip>")), "System.Double", new int?[] { null });
            var pages = await report.BuildPages();
            Assert.That(pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Single().Tooltip, Is.Empty);
        }

        // ── In an average, a deviation, a variance ───────────────────────────────

        [Test]
        public async Task AnAggregate_LeavesItOut(
            [Values("Avg:15", "StDev:7.07", "StDevP:5.00", "Var:50", "VarP:25", "Sum:30", "Count:2", "Min:10", "Max:20")] string aggregate,
            [ValueSource(nameof(AllTypes))] string type)
        {
            string function = aggregate.Split(':')[0];
            double expected = double.Parse(aggregate.Split(':')[1], CultureInfo.InvariantCulture);

            string total = (await TextsOf(await Open(Textbox("T", $"={function}(Fields!Amount.Value)"), type, 10, 20, null))).Single();
            Assert.That(double.Parse(total), Is.EqualTo(expected).Within(0.01), "of the dataset");

            string[] running = await TextsOf(await Open(Table(Textbox("T", $"=RunningValue(Fields!Amount.Value, {function}, Nothing)")), type, 10, null, 20, null));
            Assert.That(running, Has.Length.EqualTo(4));
            Assert.That(running[1], Is.EqualTo(running[0]), "the null adds nothing");
            Assert.That(double.Parse(running[2]), Is.EqualTo(expected).Within(0.01), "of the rows so far");
            Assert.That(running[3], Is.EqualTo(running[2]), "the null adds nothing");
        }

        // The average of some of the records: the others are Nothing
        [TestCase("IIf(Fields!Row.Value < 3, Fields!Amount.Value, Nothing)")]
        [TestCase("IIf(Fields!Row.Value >= 3, Nothing, Fields!Amount.Value)")]
        [TestCase("IIf(Fields!Row.Value < 3, Fields!Row.Value * 10, Nothing)")]
        public async Task AnAverageOfSomeOfTheRecords_LeavesOutTheRest(string expression)
        {
            foreach (string type in AllTypes)
            {
                string[] texts = await TextsOf(await Open(Textbox("T", $"=Avg({expression}, \"D\") & \" of \" & Count({expression}, \"D\")"), type, 10, 20, 60, null));
                Assert.That(texts.Single(), Is.EqualTo("15 of 2"), type);
            }
        }

        [Test]
        public async Task AZero_Counts([ValueSource(nameof(AllTypes))] string type)
        {
            string[] texts = await TextsOf(await Open(Textbox("T", "=Avg(Fields!Amount.Value)"), type, 0, 20, null));
            Assert.That(double.Parse(texts.Single()), Is.EqualTo(10));
        }

        [Test]
        public async Task AnAverageOfNullsOnly_IsNothing([ValueSource(nameof(AllTypes))] string type)
        {
            string[] texts = await TextsOf(await Open(Textbox("T", "=IsNothing(Avg(Fields!Amount.Value)) & \"a\" & Avg(Fields!Amount.Value)"), type, null, null));
            Assert.That(texts.Single(), Is.EqualTo("Truea"));
        }
    }
}
#endif
