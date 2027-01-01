#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The + of VB adds two numbers and joins two texts. A field without a TypeName may hold either, so there the
    /// values decide when the report runs; fields that are declared, and texts of digits, are as they were.
    /// </summary>
    [TestFixture(false), SetCulture("en-US")]
    [TestFixture(true)]
    public class UntypedPlusTests
    {
        private readonly bool _native;

        public UntypedPlusTests(bool native) => _native = native;

        private static string Textbox(string name, string expression, string format = "") => $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{SecurityElement.Escape(expression)}</Value>{(format == "" ? "" : $"<Style><Format>{format}</Format></Style>")}</TextRun></TextRuns></Paragraph></Paragraphs>
<Height>0.25in</Height><Width>4in</Width></Textbox>";

        private static string Row(string cell) =>
            $@"<TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents>{cell}</CellContents></TablixCell></TablixCells></TablixRow>";

        // A row for each record, sorted if asked, and one below them
        private static string Table(string details, string footer = "", string sort = "", string format = "") => $@"<Tablix Name=""Table""><TablixBody><TablixColumns><TablixColumn><Width>4in</Width></TablixColumn></TablixColumns>
<TablixRows>{Row(Textbox("R", details, format))}{Row(Textbox("F", footer, format))}</TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Records"" />{(sort == "" ? "" : $"<SortExpressions><SortExpression><Value>{SecurityElement.Escape(sort)}</Value></SortExpression></SortExpressions>")}</TablixMember><TablixMember /></TablixMembers></TablixRowHierarchy><DataSetName>D</DataSetName><Height>0.5in</Height><Width>4in</Width></Tablix>";

        /// <summary>The texts of a report on a dataset with the fields N and M, and Total, calculated from them.</summary>
        private async Task<string[]> Texts(string body, string typeName, object[][] rows, string variables = "")
        {
            string type = typeName == "" ? "" : $"<TypeName>{typeName}</TypeName>";
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""N""><DataField>N</DataField>{type}</Field><Field Name=""M""><DataField>M</DataField>{type}</Field>
      <Field Name=""Total""><Value>=Fields!N.Value + Fields!M.Value</Value></Field><Field Name=""Same""><Value>=Fields!N.Value</Value></Field>
      <Field Name=""Again""><Value>=Fields!Same.Value</Value></Field><Field Name=""Once""><Value>=Fields!Again.Value</Value></Field></Fields></DataSet></DataSets>
  <ReportSections><ReportSection>
    <Body><Height>2in</Height><ReportItems>{body}</ReportItems></Body><Width>6in</Width>
    <Page><PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>{variables}
</Report>";
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            string Errors() => string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>());
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors());

            var table = new DataTable();
            for (int i = 0; i < 2; i++)
                table.Columns.Add(i == 0 ? "N" : "M", rows.Select(r => r[i]).FirstOrDefault(v => v != null)?.GetType() ?? typeof(string));
            foreach (object[] row in rows)
                table.Rows.Add(row.Select(v => v ?? DBNull.Value).ToArray());
            await report.DataSets["D"].SetData(table);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            string[] texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Select(t => t.Text).Where(t => t != "").ToArray();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors());
            return texts;
        }

        private async Task<string> OfOneRow(string expression, object n, object m, string typeName = "", string format = "") =>
            string.Concat(await Texts(Table(expression, format: format), typeName, new[] { new[] { n, m } }));

        [TestCase("=Fields!N.Value + Fields!N.Value", "20")]
        [TestCase("=Fields!N.Value + Fields!M.Value", "12.5")]
        [TestCase("=CDbl(Fields!N.Value) + Fields!N.Value", "20")]
        [TestCase("=Fields!N.Value + CDbl(Fields!N.Value)", "20")]
        [TestCase("=1.0 + Fields!N.Value", "11")]
        [TestCase("=1 + Fields!N.Value", "11")]
        [TestCase("=Fields!N.Value + 1", "11")]
        [TestCase("=Fields!N.Value + Fields!N.Value + Fields!M.Value", "22.5")]
        [TestCase("=Fields!N.Value + (Fields!N.Value + 1)", "21")]
        [TestCase("=(Fields!N.Value + Fields!M.Value) * 2", "25")]
        [TestCase("=Fields!N.Value + -Fields!M.Value", "7.5")]
        [TestCase("=Abs(Fields!N.Value + Fields!M.Value)", "12.5")]
        [TestCase("=Round(CDbl(Fields!N.Value + Fields!M.Value + 0.26), 1)", "12.8")]
        [TestCase("=Format(Fields!N.Value + Fields!M.Value, \"0.00\")", "12.50")]
        [TestCase("=CDbl(Fields!N.Value + Fields!M.Value) + 1", "13.5")]
        [TestCase("=IIf(Fields!N.Value + Fields!M.Value > 12, \"over\", \"under\")", "over")]
        [TestCase("=Fields!Total.Value", "12.5")]
        [TestCase("=Fields!Total.Value + Fields!Same.Value", "22.5")]
        [TestCase("=Fields!Again.Value + Fields!Again.Value", "20")]
        [TestCase("=Fields!Once.Value + Fields!Total.Value", "22.5")]
        [TestCase("=IIf(True, Fields!N.Value, 0) + 1", "11")]
        [TestCase("=IIf(Fields!N.Value > 99, Fields!N.Value, 5) + 1", "6")]
        [TestCase("=IIf(Fields!N.Value > 99, Nothing, Fields!N.Value) + 1", "11")]
        [TestCase("=Switch(Fields!N.Value > 99, Fields!N.Value, True, 5) + 1", "6")]
        [TestCase("=Switch(Fields!N.Value > 5, Fields!N.Value, True, 5) + 1", "11")]
        [TestCase("=Choose(2, Fields!N.Value, Fields!M.Value) + 1", "3.5")]
        [TestCase("=First(Fields!N.Value) + Max(Fields!M.Value)", "12.5")]
        [TestCase("=Last(Fields!N.Value) + Min(Fields!M.Value)", "12.5")]
        [TestCase("=Sum(Fields!N.Value) + Fields!M.Value", "12.5")]
        [TestCase("=RunningValue(Fields!N.Value, Max, Nothing) + 1", "11")]
        [TestCase("=Lookup(1, 1, Fields!N.Value, \"D\") + 1", "11")]
        public async Task TwoNumbers_AreAdded(string expression, string expected)
        {
            Assert.That(await OfOneRow(expression, 10d, 2.5), Is.EqualTo(expected));
            Assert.That(await OfOneRow(expression, 10d, 2.5, "System.Double"), Is.EqualTo(expected), "declared as a Double");
        }

        [Test]
        public async Task ANumberAfterAnEmptyText_IsAdded()
            => Assert.That(await OfOneRow("=IIf(Fields!N.Value > 99, \"\", Fields!N.Value) + 1", 10d, 2.5), Is.EqualTo("11"));

        // A later result keeps its type too, beside a text and an expression that says Object or a number
        [TestCase("=IIf(Fields!N.Value > 99, \"\", Choose(1, 2, Fields!N.Value)) + 1", "3")]
        [TestCase("=IIf(Fields!N.Value > 99, \"\", Choose(2, 2, Fields!N.Value)) + 1", "11")]
        [TestCase("=Switch(Fields!N.Value > 99, \"\", True, Choose(1, 2, Fields!N.Value)) + 1", "3")]
        [TestCase("=Switch(Fields!N.Value > 99, \"\", True, Fields!N.Value) + 1", "11")]
        [TestCase("=IIf(Fields!N.Value > 5, \"a\", Choose(1, 2, Fields!N.Value)) + 1", "a1")]
        public async Task ANumberAfterAText_IsAdded(string expression, string expected)
            => Assert.That(await OfOneRow(expression, 10d, 2.5), Is.EqualTo(expected));

        // Neither result is converted to the type of the other
        [TestCase("=IIf(Fields!M.Value > 99, 5, Fields!N.Value) + 1")]
        [TestCase("=Switch(Fields!M.Value > 99, 5, True, Fields!N.Value) + 1")]
        public async Task ATextAfterANumber_IsJoined(string expression)
            => Assert.That(await OfOneRow(expression, "10", 2.5), Is.EqualTo("101"));

        [Test]
        public async Task ARunningList_IsJoined()
            => Assert.That(await OfOneRow("=RunningValue(Fields!N.Value, CountDistinct, Nothing) + Fields!M.Value", 10d, 2.5), Is.EqualTo("3.5"));

        // By value with a text that is a number, else as texts. It is the same from both sides, and never fails.
        [TestCase("Fields!N.Value + Fields!M.Value", "\"\"", "<> > >=")]
        [TestCase("Fields!N.Value + Fields!M.Value", "\"abc\"", "<> < <=")]
        [TestCase("Fields!N.Value + Fields!M.Value", "\"12.5\"", "= <= >=")]
        [TestCase("Fields!N.Value + Fields!M.Value", "\"9\"", "<> > >=")]
        [TestCase("Fields!N.Value", "\"\"", "<> > >=")]
        [TestCase("CDbl(Fields!N.Value)", "\"\"", "<> > >=")]
        [TestCase("CInt(Fields!N.Value)", "\"\"", "<> > >=")]
        [TestCase("CInt(Fields!N.Value)", "\"10.5\"", "<> < <=")]
        [TestCase("\"\"", "Fields!N.Value + Fields!M.Value", "<> < <=")]
        [TestCase("\"abc\"", "Fields!N.Value + Fields!M.Value", "<> > >=")]
        public async Task ANumberAndAText_AreCompared(string left, string right, string holding)
        {
            string line = "=" + string.Join(" & ", new[] { "=", "<>", "<", "<=", ">", ">=" }.Select(o => $"IIf({left} {o} {right}, \"{o} \", \"\")"));
            Assert.That((await OfOneRow(line, 10d, 2.5)).Trim(), Is.EqualTo(holding));
        }

        // Of each type a column may have; the last two are more than an Int32 and an Int64 hold
        private static IEnumerable<TestCaseData> Numbers()
        {
            yield return new TestCaseData(10, 5, "15");
            yield return new TestCaseData((short)10, (byte)5, "15");
            yield return new TestCaseData(10L, 5, "15");
            yield return new TestCaseData(10, 0.5m, "10.5");
            yield return new TestCaseData(0.1m, 0.2m, "0.3");
            yield return new TestCaseData(0.5m, 0.25, "0.75");
            yield return new TestCaseData(1.5f, 1, "2.5");
            yield return new TestCaseData(-10, 10, "0");
            yield return new TestCaseData(int.MaxValue, 1, "2147483648");
            yield return new TestCaseData(long.MaxValue, 1, "9223372036854775808");
        }

        [TestCaseSource(nameof(Numbers))]
        public async Task NumbersOfAnyType_AreAdded(object n, object m, string expected)
            => Assert.That(await OfOneRow("=Fields!N.Value + Fields!M.Value", n, m), Is.EqualTo(expected));

        [TestCase("=Fields!N.Value + Fields!M.Value", "1010")]
        [TestCase("=Fields!N.Value + Fields!M.Value + Fields!N.Value", "101010")]
        [TestCase("=Fields!Total.Value", "1010")]
        [TestCase("=First(Fields!N.Value) + Fields!M.Value", "1010")]
        [TestCase("=Fields!N.Value + \"5\"", "105")]
        [TestCase("=IIf(True, Fields!N.Value, \"\") + Fields!M.Value", "1010")]
        public async Task TextsOfDigits_AreJoined(string expression, string expected)
        {
            Assert.That(await OfOneRow(expression, "10", "10"), Is.EqualTo(expected));
            Assert.That(await OfOneRow(expression, "10", "10", "System.String"), Is.EqualTo(expected), "declared as a String");
        }

        // As with declared types. VB would convert the text to a number, and fail where it is none.
        [TestCase("=Fields!N.Value + Fields!M.Value", "a", 5d, "a5")]
        [TestCase("=Fields!N.Value + Fields!M.Value", "10", 5d, "105")]
        [TestCase("=\"No. \" + Fields!M.Value", "a", 5d, "No. 5")]
        [TestCase("=Fields!M.Value + \" kg\"", "a", 5d, "5 kg")]
        [TestCase("=\"10\" + Fields!M.Value", "a", 5d, "105")]
        [TestCase("=CStr(Fields!M.Value) + Fields!M.Value", "a", 5d, "55")]
        [TestCase("=Fields!N.Value + 1", "a", 5d, "a1")]
        [TestCase("=Fields!M.Value & Fields!M.Value", "a", 5d, "55")]
        [TestCase("=Fields!M.Value + Fields!M.Value + \" kg\"", "a", 5d, "10 kg")]
        public async Task ANumberAndAText_AreJoined(string expression, object n, object m, string expected)
            => Assert.That(await OfOneRow(expression, n, m), Is.EqualTo(expected));

        [TestCase("=Fields!N.Value + Fields!N.Value")]
        [TestCase("=1 + Fields!N.Value")]
        [TestCase("=CDbl(Fields!M.Value) + Fields!N.Value")]
        public async Task ADeclaredString_IsJoined_WhateverItHolds(string expression)
        {
            string expected = expression.StartsWith("=1") ? "110" : expression.Contains("CDbl") ? "510" : "1010";
            Assert.That(await OfOneRow(expression, 10d, 5d, "System.String"), Is.EqualTo(expected));
        }

        // Nothing is 0 to a number and "" to a text, as in VB; two of them have no value
        [TestCase(10d, null, "10|True")]
        [TestCase(null, 10d, "10|True")]
        [TestCase(7, null, "7|True")]
        [TestCase("a", null, "a|False")]
        [TestCase(null, "a", "a|False")]
        [TestCase(null, null, "|False")]
        public async Task Nothing_AddsNothing(object n, object m, string expected)
            => Assert.That(await OfOneRow("=(Fields!N.Value + Fields!M.Value) & \"|\" & IsNumeric(Fields!N.Value + Fields!M.Value)", n, m), Is.EqualTo(expected));

        [Test]
        public async Task ADate_IsJoined()
        {
            var day = new DateTime(2026, 1, 2);
            Assert.That(await OfOneRow("=Fields!N.Value + Fields!M.Value", day, "!"), Is.EqualTo(day.ToString("d") + "!"));
            Assert.That(await OfOneRow("=Fields!N.Value + Fields!M.Value", day.AddHours(15), "!"), Is.EqualTo(day.AddHours(15).ToString("G") + "!"));
            Assert.That(await OfOneRow("=Fields!N.Value + Fields!M.Value", day, day), Is.EqualTo(day.ToString("d") + day.ToString("d")));
        }

        private static readonly object[][] Records = { new object[] { 9d, 1d }, new object[] { 1d, 2d }, new object[] { 20d, 5.5 }, new object[] { null, 4d }, new object[] { null, null } };

        [TestCase("Sum(CDbl(Fields!N.Value) + Fields!M.Value)", "42.5")]
        [TestCase("Sum(Fields!N.Value + Fields!M.Value)", "42.5")]
        [TestCase("Sum(Fields!Total.Value)", "42.5")]
        [TestCase("Sum(Fields!N.Value + Fields!M.Value) + 1", "43.5")]
        [TestCase("Avg(Fields!N.Value + Fields!M.Value)", "10.625")]
        [TestCase("Max(Fields!N.Value + Fields!M.Value)", "25.5")]
        [TestCase("Min(Fields!N.Value + Fields!M.Value)", "3")]
        [TestCase("Max(Fields!N.Value) + Min(Fields!M.Value)", "21")]
        [TestCase("Count(Fields!N.Value + Fields!M.Value)", "4")]
        [TestCase("Sum(Fields!N.Value + Fields!M.Value, \"D\")", "42.5")]
        public async Task ATotal_IsOfTheSums(string aggregate, string expected)
        {
            Assert.That(await Texts(Table("", "=" + aggregate), "", Records), Is.EqualTo(new[] { expected }), "in the footer");
            if (!aggregate.Contains("CDbl"))    // outside a table, an aggregate around a function is another matter
                Assert.That(await Texts(Textbox("T", "=" + aggregate), "", Records), Is.EqualTo(new[] { expected }), "in the body");
        }

        [Test]
        public async Task ARunningTotal_IsOfTheSums()
            => Assert.That(await Texts(Table("=RunningValue(Fields!N.Value + Fields!M.Value, Sum, Nothing)"), "", Records), Is.EqualTo(new[] { "10", "13", "38.5", "42.5", "42.5" }));

        [Test]
        public async Task AFieldInTheBody_IsTheFirstRows()
            => Assert.That(await Texts(Textbox("T", "=Fields!N.Value + Fields!M.Value"), "", Records), Is.EqualTo(new[] { "10" }));

        [TestCase("=Fields!N.Value + Fields!M.Value")]
        [TestCase("=Fields!Total.Value")]
        public async Task Sorting_IsByTheNumber(string sort)
            => Assert.That(await Texts(Table("=\"\" & Fields!M.Value", sort: sort), "", Records), Is.EqualTo(new[] { "2", "4", "1", "5.5" }));

        // An Int32 beside a Double: 10 + 0.4 and 10 + Nothing. As whole numbers they would be equal.
        [Test]
        public async Task Sorting_TellsAWholeNumberFromAFraction()
        {
            var rows = new[] { new object[] { 10, 0.4 }, new object[] { 10, null }, new object[] { 9, 0.9 } };
            Assert.That(await Texts(Table("=Fields!N.Value + Fields!M.Value", sort: "=Fields!N.Value + Fields!M.Value"), "", rows), Is.EqualTo(new[] { "9.9", "10", "10.4" }));
            Assert.That(await Texts(Table("", "=Max(Fields!N.Value + Fields!M.Value)"), "", rows), Is.EqualTo(new[] { "10.4" }));
        }

        [Test]
        public async Task Sorting_OfTexts_IsByTheText()
            => Assert.That(await Texts(Table("=Fields!N.Value + Fields!M.Value", sort: "=Fields!N.Value + Fields!M.Value"), "",
                new[] { new object[] { "9", "1" }, new object[] { "10", "2" } }), Is.EqualTo(new[] { "102", "91" }));

        [Test]
        public async Task AFormat_IsApplied()
        {
            Assert.That(await OfOneRow("=Fields!N.Value + Fields!M.Value", 1000d, 2.5, format: "#,##0.00"), Is.EqualTo("1,002.50"));
            Assert.That(await OfOneRow("=Fields!N.Value + Fields!M.Value", 10, 5, format: "D5"), Is.EqualTo("00015"));
        }

        [Test]
        public async Task AVariable_HandsTheTypeOn()
            => Assert.That(await Texts(Textbox("T", "=Variables!V.Value + 1"), "", Records,
                "<Variables><Variable Name=\"V\"><Value>=First(Fields!N.Value, \"D\")</Value></Variable></Variables>"), Is.EqualTo(new[] { "10" }));

        [Test]
        public async Task IsMissing_IsNoText()
            => Assert.That(await OfOneRow("=Fields!N.IsMissing + \"\" + Fields!M.Value", 1d, 2d), Is.EqualTo("False2"));
    }
}
#endif
