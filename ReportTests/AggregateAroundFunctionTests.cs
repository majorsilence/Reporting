#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// An aggregate of a function of a field, such as Sum(Abs(Fields!N.Value)), works the function out for each row
    /// wherever it stands. In a text box outside any table a field by itself is the first row's, but one within an
    /// aggregate is not by itself, however many functions are around it.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class AggregateAroundFunctionTests
    {
        private readonly bool _native;

        public AggregateAroundFunctionTests(bool native) => _native = native;

        // D: K 1, 2, 2 and N 10, -20, 30.5. E, where there is one: K 5, 6 and M 7, 8
        private const string OtherDataSet = @"<DataSet Name=""E""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""K""><DataField>K</DataField><TypeName>System.Int32</TypeName></Field><Field Name=""M""><DataField>M</DataField><TypeName>System.Int32</TypeName></Field></Fields></DataSet>";

        private static string Textbox(string name, string expression) => $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{SecurityElement.Escape(expression)}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
<Height>0.25in</Height><Width>4in</Width></Textbox>";

        private static string Row(string name, string expression) =>
            $@"<TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents>{Textbox(name, expression)}</CellContents></TablixCell></TablixCells></TablixRow>";

        private static string Tablix(string rows, string members, string dataSet = "D") => $@"<Tablix Name=""Table""><TablixBody><TablixColumns><TablixColumn><Width>4in</Width></TablixColumn></TablixColumns>
<TablixRows>{rows}</TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers>{members}</TablixMembers></TablixRowHierarchy><DataSetName>{dataSet}</DataSetName><Height>0.5in</Height><Width>4in</Width></Tablix>";

        private const string Details = @"<TablixMember><Group Name=""Records"" /></TablixMember>";

        // The records, and a row below them all
        private static string TableWithFooter(string expression) => Tablix(Row("R", "") + Row("T", expression), Details + "<TablixMember />");

        // The records of each K, and a row below each
        private static string TableWithGroups(string expression) => Tablix(Row("R", "") + Row("T", expression),
            $@"<TablixMember><Group Name=""ByK""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group><TablixMembers>{Details}<TablixMember /></TablixMembers></TablixMember>");

        private async Task<Report> Open(string body, string footer = "", string otherDataSet = "", string type = "System.Double")
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""K""><DataField>K</DataField><TypeName>System.Int32</TypeName></Field>
      <Field Name=""N""><DataField>N</DataField>{(type == "" ? "" : $"<TypeName>{type}</TypeName>")}</Field></Fields></DataSet>{otherDataSet}</DataSets>
  <ReportSections><ReportSection>
    <Body><Height>2in</Height><ReportItems>{body}</ReportItems></Body><Width>6in</Width>
    <Page>{(footer == "" ? "" : $"<PageFooter><Height>0.5in</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>{footer}</ReportItems></PageFooter>")}<PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>
</Report>";
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["D"].SetData(Rows(("K", typeof(int)), ("N", typeof(double)), new object[] { 1, 10d }, new object[] { 2, -20d }, new object[] { 2, 30.5 }));
            if (otherDataSet != "")
                await report.DataSets["E"].SetData(Rows(("K", typeof(int)), ("M", typeof(int)), new object[] { 5, 7 }, new object[] { 6, 8 }));
            await report.RunGetData(null);
            return report;
        }

        private static DataTable Rows((string Name, System.Type Type) a, (string Name, System.Type Type) b, params object[][] rows)
        {
            var table = new DataTable();
            table.Columns.Add(a.Name, a.Type);
            table.Columns.Add(b.Name, b.Type);
            foreach (object[] row in rows)
                table.Rows.Add(row);
            return table;
        }

        private static string Errors(Report report) => string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>());

        private static async Task<string[]> TextsOf(Report report)
        {
            using (report)
            {
                Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors(report));
                var pages = await report.BuildPages();
                return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Select(t => t.Text).Where(t => t != "").ToArray();
            }
        }

        private async Task<string> InTheBody(string expression, string otherDataSet = "", string type = "System.Double") =>
            (await TextsOf(await Open(Textbox("T", expression), otherDataSet: otherDataSet, type: type))).Single();

        // An aggregate around one function or more; what it gives over all the rows; and over those of K 1 and K 2
        private static IEnumerable<TestCaseData> Aggregates()
        {
            TestCaseData Case(string expression, string all, string first, string second) => new(expression, all, new[] { first, second });
            yield return Case("Sum(IIf(Fields!K.Value = 1, 0.0, Fields!N.Value))", "10.5", "0", "10.5");
            yield return Case("Sum(Abs(Fields!N.Value))", "60.5", "10", "50.5");
            yield return Case("Sum(CDbl(Fields!N.Value) * 2)", "41", "20", "21");
            yield return Case("Sum(Round(Fields!N.Value / 10, 0))", "2", "1", "1");
            yield return Case("Sum(Round(Abs(CDbl(Fields!N.Value)), 0))", "60", "10", "50");
            yield return Case("Sum(Fields!K.Value + Abs(Fields!N.Value) + Fields!K.Value)", "70.5", "12", "58.5");
            yield return Case("Avg(IIf(Fields!K.Value = 1, 1.0, Fields!N.Value))", "3.8333333333333335", "1", "5.25");
            yield return Case("Avg(Abs(Fields!N.Value) * 2)", "40.333333333333336", "20", "50.5");
            yield return Case("Count(IIf(Fields!K.Value = 1, Nothing, Fields!N.Value))", "2", "0", "2");
            yield return Case("Count(Abs(Fields!N.Value))", "3", "1", "2");
            yield return Case("Min(Abs(Fields!N.Value))", "10", "10", "20");
            yield return Case("Min(CDbl(Fields!N.Value))", "-20", "10", "-20");
            yield return Case("Max(IIf(Fields!K.Value = 1, 99.0, Fields!N.Value))", "99", "99", "30.5");
            yield return Case("Max(Abs(Fields!N.Value))", "30.5", "10", "30.5");
            yield return Case("CountDistinct(Abs(Fields!N.Value))", "3", "1", "2");
            yield return Case("CountDistinct(IIf(Fields!K.Value = 1, 5, 6))", "2", "1", "1");
            yield return Case("Last(Abs(Fields!N.Value))", "30.5", "10", "30.5");
            yield return Case("Sum(Math.Abs(Fields!N.Value))", "60.5", "10", "50.5");
            yield return Case("Sum(Convert.ToDouble(Fields!N.Value) + 1)", "23.5", "11", "12.5");
        }

        [TestCaseSource(nameof(Aggregates))]
        public async Task InTheBody_ItIsOverAllTheRows(string expression, string all, string[] byGroup)
            => Assert.That(await InTheBody($"=\"\" & {expression}"), Is.EqualTo(all));

        [TestCaseSource(nameof(Aggregates))]
        public async Task InATablesFooter_ItIsOverAllTheRows(string expression, string all, string[] byGroup)
            => Assert.That(await TextsOf(await Open(TableWithFooter($"=\"\" & {expression}"))), Is.EqualTo(new[] { all }));

        [TestCaseSource(nameof(Aggregates))]
        public async Task InAGroupsFooter_ItIsOverTheGroupsRows(string expression, string all, string[] byGroup)
            => Assert.That(await TextsOf(await Open(TableWithGroups($"=\"\" & {expression}"))), Is.EqualTo(byGroup));

        [TestCaseSource(nameof(Aggregates))]
        public async Task InAPageFooter_ItIsOverTheDataSetItNames(string expression, string all, string[] byGroup)
        {
            string scoped = expression[..^1] + ", \"D\")";
            Assert.That(await TextsOf(await Open(Textbox("B", ""), Textbox("T", $"=\"\" & {scoped}"))), Is.EqualTo(new[] { all }));
        }

        // ── What stands beside it ────────────────────────────────────────────────

        // A field by itself is still the first row's
        [TestCase("=Fields!N.Value & \" \" & Sum(Abs(Fields!N.Value)) & \" \" & Fields!N.Value", "10 60.5 10")]
        [TestCase("=Abs(Fields!N.Value) & \" \" & Sum(Abs(Fields!N.Value)) & \" \" & Abs(Fields!N.Value)", "10 60.5 10")]
        [TestCase("=IIf(Sum(Abs(Fields!N.Value)) > 60, Fields!K.Value, 0)", "1")]
        [TestCase("=IIf(CountRows() = 3, Sum(Abs(Fields!N.Value)), 0)", "60.5")]
        [TestCase("=Sum(Abs(Fields!N.Value)) / Count(Abs(Fields!N.Value)) > 20", "True")]
        public async Task InTheBody_AFieldByItself_IsTheFirstRows(string expression, string expected)
            => Assert.That(await InTheBody(expression), Is.EqualTo(expected));

        // The dataset an aggregate names is for its own arguments only
        [Test]
        public async Task TheDataSetItNames_IsNotLookedInAfterIt()
        {
            string row = Row("T", "=Fields!K.Value & \" \" & Sum(Abs(Fields!N.Value), \"D\") & \" \" & Fields!K.Value & \" \" & Fields!M.Value");
            Assert.That(await TextsOf(await Open(Tablix(row, Details, "E"), otherDataSet: OtherDataSet)), Is.EqualTo(new[] { "5 60.5 5 7", "6 60.5 6 8" }));
        }

        // An aggregate in a function in another: both read every row, and so does what follows the inner one
        [TestCase("=Sum(IIf(Max(Fields!N.Value) = Fields!N.Value, Fields!N.Value, 0.0))")]
        [TestCase("=Sum(IIf(Fields!N.Value = Max(Fields!N.Value), Fields!N.Value, 0.0))")]
        [TestCase("=Sum(IIf(Max(Fields!N.Value, \"D\") = Fields!N.Value, Fields!N.Value, 0.0), \"D\")")]
        public async Task AnAggregateWithinItsFunction_IsWorkedOutFirst(string expression)
        {
            Assert.That(await InTheBody(expression), Is.EqualTo("30.5"));
            Assert.That(await TextsOf(await Open(TableWithFooter(expression))), Is.EqualTo(new[] { "30.5" }));
        }

        [Test]
        public async Task WithLookup_TheFieldLookedUp_IsEachRows()
        {
            string lookup = "=Sum(Lookup(Fields!K.Value + 4, Fields!K.Value, Fields!M.Value, \"E\"), \"D\")";
            Assert.That(await InTheBody(lookup, OtherDataSet), Is.EqualTo("23"));      // 7 + 8 + 8
        }

        [TestCase("")]
        [TestCase("System.Double")]
        [TestCase("System.Decimal")]
        public async Task WhateverTheFieldsType_ItIsOverAllTheRows(string type)
        {
            Assert.That(await InTheBody("=\"\" & Sum(Abs(Fields!N.Value))", type: type), Is.EqualTo("60.5"));
            Assert.That(await InTheBody("=\"\" & Sum(IIf(Fields!K.Value = 2, Fields!N.Value, 0.0))", type: type), Is.EqualTo("10.5"));
        }
    }
}
#endif
