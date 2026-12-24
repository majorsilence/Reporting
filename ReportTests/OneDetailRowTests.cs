#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;

namespace ReportTests
{
    /// <summary>
    /// A 2008 Tablix writes Details of a single row as the details group's member itself, with no rows
    /// inside it. They are the Details of a Table all the same, with the group's Visibility and Grouping:
    /// the last one shown is kept on the page with the footer after it, and a drill-down opens. Both
    /// where the engine runs the Tablix itself (NativeTablix) and where it is rewritten into a 2005 Table.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class OneDetailRowTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public OneDetailRowTests(bool native) => _native = native;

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
      <Field Name=""K""><DataField>K</DataField></Field>
      <Field Name=""V""><DataField>V</DataField></Field>
      <Field Name=""Off""><DataField>Off</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";

        private static string Text(string name, string value) => $@"<Textbox Name=""{name}""><Value>{value}</Value></Textbox>";

        private static string Section(string name, string text, string value, string more = "") =>
            $"<{name}><TableRows><TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>{Text(text, value)}</ReportItems></TableCell></TableCells></TableRow></TableRows>{more}</{name}>";

        private const string OffHides = "<Visibility><Hidden>=Fields!Off.Value = 1</Hidden></Visibility>";
        private const string Descending = "<Sorting><SortBy><SortExpression>=Fields!V.Value</SortExpression><Direction>Descending</Direction></SortBy></Sorting>";

        private static string ByName(string more = "") =>
            $@"<Grouping Name=""ByName""><GroupExpressions><GroupExpression>=Fields!V.Value</GroupExpression></GroupExpressions>{more}</Grouping>";

        private static string DrillDown(bool hidden, bool inGroup) =>
            $"<Visibility><Hidden>{(hidden ? "true" : "false")}</Hidden><ToggleItem>{(inGroup ? "Head" : "Title")}</ToggleItem></Visibility>";

        // A title and a total around one row of details, and a group of the table's between them or not.
        private static string Table(bool inGroup, string details, string groupVisibility = "")
        {
            string group = $@"<TableGroups><TableGroup>
                <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Grouping>
                {Section("Header", "Head", "=\"HEAD \" &amp; Fields!K.Value")}{Section("Footer", "Foot", "=\"FOOT \" &amp; Fields!K.Value")}{groupVisibility}
              </TableGroup></TableGroups>";
            return Report(Ns2005, $@"<Table Name=""T"">
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>120pt</Height>
              <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
              {Section("Header", "Title", "TITLE")}{(inGroup ? group : "")}
              {Section("Details", "Name", "=Fields!V.Value", details)}
              {Section("Footer", "Total", "TOTAL")}
            </Table>");
        }

        private static XmlDocument SavedAs2008(string rdl)
        {
            var doc = new XmlDocument();
            doc.LoadXml(rdl.Replace(Ns2005, Ns2008));
            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.EqualTo(1));
            return doc;
        }

        #endregion

        private async Task<Report> Load(string rdl, IEnumerable<(string Group, string Name, int Off)> records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));

            var table = new DataTable();
            table.Columns.Add("K", typeof(string));
            table.Columns.Add("V", typeof(string));
            table.Columns.Add("Off", typeof(int));
            foreach (var r in records)
                table.Rows.Add(r.Group, r.Name, r.Off);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        private static ReportItem Region(Report report) => report.ReportDefinition.Body.ReportItems.Items.Single();

        private static async Task<string[]> Layout(Report report)
        {
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().OfType<PageText>()
                .Select(t => $"page {i + 1} {t.Text} at {t.X:0.##},{t.Y:0.##}")).ToArray();
        }

        // Names in order, two of them to a group instance now and then, the last of each group hidden.
        private static (string, string, int)[] Records(int count) => Enumerable.Range(0, count)
            .Select(i => (i < 9 ? "a" : "b", "name " + (char)('a' + i), i % 4 == 1 || i == 8 || i == count - 1 ? 1 : 0)).ToArray();

        private static IEnumerable<TestCaseData> Tables()
        {
            foreach (bool inGroup in new[] { false, true })
            {
                string where = inGroup ? "in a table group" : "alone";
                foreach (var (what, details) in new[]
                {
                    ("records", ""),
                    ("records, some hidden", OffHides),
                    ("records, a drill-down", DrillDown(true, inGroup)),
                    ("records, an open drill-down", DrillDown(false, inGroup)),
                    ("grouped", ByName()),
                    ("grouped, some hidden", ByName() + OffHides),
                    ("grouped, sorted", ByName() + Descending),
                    ("grouped, page break, some hidden", ByName("<PageBreakAtStart>true</PageBreakAtStart>") + OffHides),
                    ("grouped, a drill-down", ByName() + DrillDown(true, inGroup)),
                    ("grouped, an open drill-down", ByName() + DrillDown(false, inGroup)),
                })
                    yield return new TestCaseData(Table(inGroup, details)).SetArgDisplayNames(what, where);
            }
            yield return new TestCaseData(Table(true, ByName(), "<Visibility><Hidden>=Fields!K.Value = \"a\"</Hidden></Visibility>"))
                .SetArgDisplayNames("grouped", "in a hidden table group");
        }

        [TestCaseSource(nameof(Tables))]
        public async Task ATableSavedAsATablix_PrintsAsItDid(string rdl)
        {
            string saved = SavedAs2008(rdl).OuterXml;

            foreach (int count in new[] { 1, 2, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 24 })     // the pages break at every place in the rows
            {
                using var before = await Load(rdl, Records(count));
                using var after = await Load(saved, Records(count));

                Assert.That(Region(after), _native ? Is.TypeOf<Tablix>() : Is.TypeOf<Table>());
                Assert.That(await Layout(after), Is.EqualTo(await Layout(before)), $"{count} records");
            }
        }

        // The designer reads a 2008 file as a Table, and writes that back.
        [TestCaseSource(nameof(Tables))]
        public void ATablixOpenedInTheDesignerAndSaved_IsAsItWas(string rdl)
        {
            var doc = SavedAs2008(rdl);
            string saved = doc.OuterXml;

            Assert.That(Rdl2008Exporter.NormalizeForEditing(doc), Is.True);
            var original = new XmlDocument();
            original.LoadXml(rdl);
            Assert.That(Parts(doc), Is.EqualTo(Parts(original)));

            Rdl2008Exporter.ConvertToTablix(doc);
            Assert.That(doc.OuterXml, Is.EqualTo(saved));

            static string[] Parts(XmlDocument d)
            {
                var table = (XmlElement)d.GetElementsByTagName("Table")[0];
                XmlElement details = table["Details"];
                return new[]
                {
                    details["Grouping"]?.GetAttribute("Name"), details["Sorting"]?.InnerText, details["Visibility"]?.InnerText,
                    details["TableRows"]["TableRow"]["Visibility"]?.InnerText,
                    string.Join(",", table.GetElementsByTagName("TableGroup").Cast<XmlElement>().Select(g => g["Grouping"].GetAttribute("Name"))),
                };
            }
        }

        [TestCaseSource(nameof(Tables))]
        public async Task TheOtherFormats_AreAsTheyWere(string rdl)
        {
            string saved = SavedAs2008(rdl).OuterXml;

            foreach (var type in new[] { OutputPresentationType.HTML, OutputPresentationType.RTF, OutputPresentationType.CSV,
                OutputPresentationType.XML, OutputPresentationType.Excel2007, OutputPresentationType.Word })
                Assert.That(await Output(saved, type), Is.EqualTo(await Output(rdl, type)), type.ToString());
        }

        private async Task<string> Output(string rdl, OutputPresentationType type)
        {
            using var report = await Load(rdl, Records(12));
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            byte[] bytes = ((MemoryStream)sg.GetStream()).ToArray();
            if (type != OutputPresentationType.Excel2007 && type != OutputPresentationType.Word)
                return Regex.Replace(Encoding.UTF8.GetString(bytes), @"\\creattime[^}]*", "");     // RTF says when it was written

            using var zip = new ZipArchive(new MemoryStream(bytes));
            return string.Concat(zip.Entries.Where(e => e.Name.StartsWith("sheet") || e.Name == "sharedStrings.xml" || e.Name == "document.xml").Select(e =>
            {
                using var reader = new StreamReader(e.Open());
                return reader.ReadToEnd();
            }));
        }

        // Eight records fill the page under the title. The last one shown does not leave the total to start
        // the next page by itself, also where hidden ones come after it.
        [Test]
        public async Task TheLastRowShown_StaysWithTheFooter([Values] bool grouped, [Values(0, 1, 3)] int hiddenAfter)
        {
            var records = Enumerable.Range(0, 9 + hiddenAfter).Select(i => ("a", "name " + (char)('a' + i), i < 9 ? 0 : 1));
            using var report = await Load(SavedAs2008(Table(true, (grouped ? ByName() : "") + OffHides)).OuterXml, records.Skip(1));

            Assert.That((await Layout(report)).Skip(8), Is.EqualTo(new[]
                { "page 1 name h at 0,160", "page 2 name i at 0,0", "page 2 FOOT a at 0,20", "page 2 TOTAL at 0,40" }));
        }

        // The records of a closed drill-down were not in the HTML at all, so there was nothing to open.
        [Test]
        public async Task ADrillDown_HasItsRecordsInHtml([Values] bool inGroup, [Values] bool grouped)
        {
            string html = await Output(SavedAs2008(Table(inGroup, (grouped ? ByName() : "") + DrillDown(true, inGroup))).OuterXml, OutputPresentationType.HTML);

            Assert.That(Enumerable.Range(0, 12).Where(i => !html.Contains("name " + (char)('a' + i))), Is.Empty);
        }

        // An instance of grouped Details that is hidden is laid out as if it were not there, as one of a
        // table group is: its page break is not made, and the one shown before it is the last.
        [Test]
        public async Task AHiddenInstance_IsLaidOutAsIfItWereNotThere([Values] bool saved, [Values] bool inGroup,
            [Values("", "<PageBreakAtStart>true</PageBreakAtStart>", "<PageBreakAtEnd>true</PageBreakAtEnd>")] string pageBreak)
        {
            string rdl = Table(inGroup, ByName(pageBreak) + OffHides);
            if (saved)
                rdl = SavedAs2008(rdl).OuterXml;

            foreach (int count in new[] { 3, 7, 8, 9, 12, 13, 14, 20 })     // each table group has a record that shows
            {
                using var report = await Load(rdl, Records(count));
                using var expected = await Load(rdl, Records(count).Where(r => r.Item3 == 0));

                Assert.That(await Layout(report), Is.EqualTo(await Layout(expected)), $"{count} records");
            }
        }

        // A label beside the one row does not make it a pivot.
        [Test]
        public async Task AOneRowGroupWithALabel_IsStillATable()
        {
            string row = $"<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>{Text("Count", "=Count(Fields!V.Value)")}</CellContents></TablixCell></TablixCells></TablixRow>";
            using var report = await Load(Report(Ns2008, $@"<Tablix Name=""T"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns><TablixRows>{row}</TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember>
                <Group Name=""ByGroup""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>
                <TablixHeader><Size>50pt</Size><CellContents>{Text("Label", "=Fields!K.Value")}</CellContents></TablixHeader>
              </TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>150pt</Width>
            </Tablix>"), Records(12));

            Assert.That(Region(report), _native ? Is.TypeOf<Tablix>() : Is.TypeOf<Table>());
            Assert.That(await Layout(report), Is.EqualTo(new[] { "page 1 a at 0,0", "page 1 9 at 50,0", "page 1 b at 0,20", "page 1 3 at 50,20" }));
        }
    }
}
#endif
