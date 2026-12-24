#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace ReportTests
{
    /// <summary>
    /// A table whose groups have headers and footers and no Details prints those once for each instance,
    /// at one group level or two, and goes on doing so once it is saved as a 2008 Tablix. Both where the
    /// engine runs the Tablix itself (NativeTablix) and where it is rewritten into a 2005 Table.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class TableWithoutDetailsTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public TableWithoutDetailsTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        private static string Report(string ns, string item) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width>
  <PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""O""><DataField>O</DataField></Field>
      <Field Name=""G""><DataField>G</DataField></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";

        private static string Text(string name, string value) => $@"<Textbox Name=""{name}""><Value>{value}</Value></Textbox>";

        private static string Rows(string section, string name, string value, bool repeat = false) =>
            $@"<{section}><TableRows><TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>{Text(name, value)}</ReportItems></TableCell></TableCells></TableRow></TableRows>{(repeat ? "<RepeatOnNewPage>true</RepeatOnNewPage>" : "")}</{section}>";

        /// <summary>A group on a field, with what follows its expressions and what follows its Grouping.</summary>
        private static string Group(string field, string rows, string grouping = "", string more = "", bool repeat = false) => $@"<TableGroup>
              <Grouping Name=""By{field}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions>{grouping}</Grouping>{(more.StartsWith("<Sorting>") ? more : "")}
              {(rows.Contains('H') ? Rows("Header", "Head" + field, $"=\"HEAD \" &amp; Fields!{field}.Value &amp; \" \" &amp; Count(Fields!G.Value)", repeat) : "")}
              {(rows.Contains('F') ? Rows("Footer", "Foot" + field, $"=\"FOOT \" &amp; Fields!{field}.Value &amp; \" \" &amp; Count(Fields!G.Value)") : "")}
              {(more.StartsWith("<Visibility>") ? more : "")}
            </TableGroup>";

        private static string Table(string groups) => Report(Ns2005, $@"<Table Name=""T"">
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>120pt</Height>
              <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
              {Rows("Header", "Title", "TITLE")}<TableGroups>{groups}</TableGroups>{Rows("Footer", "Total", "TOTAL")}
            </Table>");

        private static string SavedAs2008(string rdl)
        {
            var doc = new XmlDocument();
            doc.LoadXml(rdl.Replace(Ns2005, Ns2008));
            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.EqualTo(1));
            return doc.OuterXml;
        }

        private async Task<Report> Load(string rdl, params (string O, string G)[] records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), string.Join("; ", report.ErrorItems?.Cast<object>() ?? new object[0]));
            if (rdl.Contains("<Tablix "))
                Assert.That(report.ReportDefinition.Body.ReportItems.Items.Single(), _native ? Is.TypeOf<Tablix>() : Is.TypeOf<Table>());

            var table = new DataTable();
            table.Columns.Add("O", typeof(string));
            table.Columns.Add("G", typeof(string));
            foreach (var r in records)
                table.Rows.Add(r.O, r.G);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        private async Task<string[]> Layout(string rdl, bool positions, params (string O, string G)[] records)
        {
            using var report = await Load(rdl, records);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().OfType<PageText>()
                .Select(t => positions ? $"page {i + 1} {t.Text} at {t.X:0.##},{t.Y:0.##}" : t.Text)).ToArray();
        }

        #endregion

        private static readonly (string, string)[] Records =
            { ("x", "a"), ("x", "a"), ("x", "b"), ("y", "c"), ("y", "c"), ("y", "c") };

        [TestCase("H", "", "TITLE|HEAD a 2|HEAD b 1|HEAD c 3|TOTAL")]
        [TestCase("F", "", "TITLE|FOOT a 2|FOOT b 1|FOOT c 3|TOTAL")]
        [TestCase("HF", "", "TITLE|HEAD a 2|FOOT a 2|HEAD b 1|FOOT b 1|HEAD c 3|FOOT c 3|TOTAL")]
        [TestCase("H", "H", "TITLE|HEAD x 3|HEAD a 2|HEAD b 1|HEAD y 3|HEAD c 3|TOTAL")]
        [TestCase("H", "HF", "TITLE|HEAD x 3|HEAD a 2|HEAD b 1|FOOT x 3|HEAD y 3|HEAD c 3|FOOT y 3|TOTAL")]
        [TestCase("HF", "H", "TITLE|HEAD x 3|HEAD a 2|FOOT a 2|HEAD b 1|FOOT b 1|HEAD y 3|HEAD c 3|FOOT c 3|TOTAL")]
        [TestCase("HF", "HF", "TITLE|HEAD x 3|HEAD a 2|FOOT a 2|HEAD b 1|FOOT b 1|FOOT x 3|HEAD y 3|HEAD c 3|FOOT c 3|FOOT y 3|TOTAL")]
        [TestCase("F", "F", "TITLE|FOOT a 2|FOOT b 1|FOOT x 3|FOOT c 3|FOOT y 3|TOTAL")]
        public async Task HeadersAndFooters_PrintOncePerInstance(string inner, string outer, string expected)
        {
            string rdl = Table((outer == "" ? "" : Group("O", outer)) + Group("G", inner));

            Assert.That(string.Join("|", await Layout(rdl, false, Records)), Is.EqualTo(expected), "the 2005 table");
            Assert.That(string.Join("|", await Layout(SavedAs2008(rdl), false, Records)), Is.EqualTo(expected), "saved as 2008");
        }

        private static IEnumerable<TestCaseData> Tables()
        {
            const string hide = "<Visibility><Hidden>=Fields!{0}.Value = \"{1}\"</Hidden></Visibility>";
            const string hideCount = "<Visibility><Hidden>=Count(Fields!G.Value) = 1</Hidden></Visibility>";
            const string toggled = "<Visibility><Hidden>=Fields!G.Value = \"g1\"</Hidden><ToggleItem>Title</ToggleItem></Visibility>";
            const string sort = "<Sorting><SortBy><SortExpression>=Fields!{0}.Value</SortExpression><Direction>Descending</Direction></SortBy></Sorting>";
            foreach (string rows in new[] { "H", "F", "HF" })
            {
                foreach (string outer in new[] { "", Group("O", "HF") })
                {
                    string levels = outer == "" ? "one level" : "two levels";
                    TestCaseData Case(string groups, string what) => new TestCaseData(groups).SetArgDisplayNames(what, levels, rows);

                    yield return Case(outer + Group("G", rows), "plain");
                    yield return Case(outer + Group("G", rows, more: string.Format(sort, "G")), "sorted");
                    yield return Case(outer + Group("G", rows, more: string.Format(hide, "G", "g2")), "hidden");
                    yield return Case(outer + Group("G", rows, more: hideCount), "hidden by its count");
                    yield return Case(outer + Group("G", rows, more: toggled), "toggled");
                    yield return Case(outer + Group("G", rows, "<PageBreakAtEnd>true</PageBreakAtEnd>", string.Format(hide, "G", "g2")), "hidden with its break");
                    yield return Case(outer + Group("G", rows, "<PageBreakAtStart>true</PageBreakAtStart>"), "break at start");
                    yield return Case(outer + Group("G", rows, "<PageBreakAtEnd>true</PageBreakAtEnd>"), "break at end");
                    if (rows.Contains('H'))
                        yield return Case(outer + Group("G", rows, repeat: true), "repeated header");
                    if (outer == "")
                        continue;
                    yield return Case(Group("O", "HF", more: string.Format(hide, "O", "o1")) + Group("G", rows), "outer hidden");
                    yield return Case(Group("O", "HF", more: string.Format(sort, "O")) + Group("G", rows), "outer sorted");
                    yield return Case(Group("O", "HF", "<PageBreakAtEnd>true</PageBreakAtEnd>") + Group("G", rows), "outer break");
                    yield return Case(Group("O", "HF", repeat: true) + Group("G", rows), "outer repeated header");
                }
            }
        }

        [TestCaseSource(nameof(Tables))]
        public async Task SavedAsATablix_IsLaidOutAsItWas(string groups)
        {
            string rdl = Table(groups), saved = SavedAs2008(rdl);

            foreach (int count in new[] { 1, 2, 7, 8, 9, 10, 11, 12, 13, 24 })     // the pages break at every place in the rows
            {
                var records = Enumerable.Range(0, count).Select(i => ("o" + i / 9, "g" + i / 2)).ToArray();
                Assert.That(await Layout(saved, true, records), Is.EqualTo(await Layout(rdl, true, records)), $"{count} records");
            }
        }

        [Test]
        public async Task TheOtherFormats_AreAsTheyWere([Values] bool hidden, [Values(OutputPresentationType.HTML,
            OutputPresentationType.RTF, OutputPresentationType.CSV, OutputPresentationType.XML)] OutputPresentationType type)
        {
            string rdl = Table(Group("O", "HF") + Group("G", "HF", more: hidden ? "<Visibility><Hidden>=Fields!G.Value = \"b\"</Hidden></Visibility>" : ""));
            string before = await Output(rdl), after = await Output(SavedAs2008(rdl));

            Assert.That(after, Is.EqualTo(before));
            Assert.That(after, Does.Contain("FOOT c 3"));
            Assert.That(after.Contains("HEAD b 1"), Is.EqualTo(!hidden));

            async Task<string> Output(string source)
            {
                using var report = await Load(source, Records);
                using var sg = new MemoryStreamGen();
                await report.RunRender(sg, type);
                return Encoding.UTF8.GetString(((MemoryStream)sg.GetStream()).ToArray());
            }
        }

        // Rows that do not say which side of the group's contents they are kept with, as another tool writes them.
        [Test]
        public async Task RowsWithoutKeepWithGroup_PrintOncePerInstance([Values] bool nested)
        {
            string rdl = SavedAs2008(Table((nested ? Group("O", "HF") : "") + Group("G", "HF")));
            var doc = new XmlDocument();
            doc.LoadXml(rdl);
            foreach (var kept in doc.GetElementsByTagName("KeepWithGroup").Cast<XmlNode>().ToList())
                kept.ParentNode.RemoveChild(kept);

            Assert.That(string.Join("|", await Layout(doc.OuterXml, false, Records)), Is.EqualTo(nested
                ? "TITLE|HEAD x 3|HEAD a 2|FOOT a 2|HEAD b 1|FOOT b 1|FOOT x 3|HEAD y 3|HEAD c 3|FOOT c 3|FOOT y 3|TOTAL"
                : "TITLE|HEAD a 2|FOOT a 2|HEAD b 1|FOOT b 1|HEAD c 3|FOOT c 3|TOTAL"));
        }
    }
}
#endif
