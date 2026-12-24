#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace ReportTests
{
    /// <summary>
    /// The Visibility of a 2008 Tablix's details group hides a record as a whole, however many rows
    /// the group holds, and those rows keep a Visibility of their own beside it. Both where the engine
    /// runs the Tablix itself (NativeTablix) and where it is rewritten into a 2005 Table, and for a
    /// 2005 table saved as a Tablix.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class TablixDetailsGroupVisibilityTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private const string OffHides = "<Visibility><Hidden>=Fields!Off.Value = 1</Hidden></Visibility>";
        private const string RowHides = "<Visibility><Hidden>=Fields!Off.Value = 2</Hidden></Visibility>";

        private readonly bool _native;

        public TablixDetailsGroupVisibilityTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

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

        private static string TablixRow(string name, string value) =>
            $@"<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>
                 <Textbox Name=""{name}""><Value>{value}</Value></Textbox>
               </CellContents></TablixCell></TablixCells></TablixRow>";

        // A title row, a group with a heading and a total row, and the details: a record's name and, under
        // it, its note. Ungrouped, the title and the total are the table's.
        private static string Tablix(bool grouped, string details, bool note = true)
        {
            string members = $"<TablixMember />{details}<TablixMember />";
            if (grouped)
                members = $@"<TablixMember />
                    <TablixMember><Group Name=""G""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>
                      <TablixMembers>{members}</TablixMembers></TablixMember>";
            return Report(Ns2008, $@"<Tablix Name=""T"">
                <TablixBody>
                  <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
                  <TablixRows>{TablixRow("Title", "TITLE")}{(grouped ? TablixRow("Head", "=\"HEAD \" &amp; Fields!K.Value") : "")}
                    {TablixRow("Name", "=Fields!V.Value")}{(note ? TablixRow("Note", "=\"note \" &amp; Fields!V.Value") : "")}
                    {TablixRow("Total", "TOTAL")}</TablixRows>
                </TablixBody>
                <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers>{members}</TablixMembers></TablixRowHierarchy>
                <DataSetName>Data</DataSetName>
                <Top>0pt</Top><Left>0pt</Left><Height>100pt</Height><Width>200pt</Width>
              </Tablix>");
        }

        private static string Details(string visibility, string rows = "<TablixMember /><TablixMember />", string sort = "") =>
            $@"<TablixMember><Group Name=""Details"" />{sort}{visibility}<TablixMembers>{rows}</TablixMembers></TablixMember>";

        private async Task<Report> Load(string rdl, params (string Group, string Name, int Off)[] records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            bool runsItself = report.ReportDefinition.Body.ReportItems.Items.Any(i => i is Tablix);
            Assert.That(runsItself, Is.EqualTo(_native && rdl.Contains("<Tablix ")));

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

        private static IEnumerable<(int Page, PageText Text)> Texts(Pages pages) =>
            pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().OfType<PageText>().Select(t => (i + 1, t)));

        private static string[] Lines(Pages pages) => Texts(pages).Select(t => t.Text.Text).ToArray();

        private static async Task<string[]> Printed(Report report)
        {
            using var pages = await report.BuildPages();
            return Lines(pages);
        }

        private static string[] Around(bool grouped, params string[] records) =>
            (grouped ? new[] { "TITLE", "HEAD a" } : new[] { "TITLE" }).Concat(records).Append("TOTAL").ToArray();

        // Every row of a hidden record printed: only the rows' own members were read.
        [Test]
        public async Task ARecordOfSeveralRows_IsHiddenAsAWhole([Values] bool grouped,
            [Values("RED", "BLUE", "GREEN", "RED GREEN", "RED BLUE GREEN")] string hidden)
        {
            string[] names = { "RED", "BLUE", "GREEN" };
            string[] off = hidden.Split(' ');
            using var report = await Load(Tablix(grouped, Details(OffHides)),
                names.Select(n => ("a", n, off.Contains(n) ? 1 : 0)).ToArray());

            Assert.That(await Printed(report), Is.EqualTo(Around(grouped,
                names.Except(off).SelectMany(n => new[] { n, "note " + n }).ToArray())));
        }

        [Test]
        public async Task ARowsOwnVisibility_IsKeptBesideTheGroups([Values] bool grouped)
        {
            string rows = $"<TablixMember /><TablixMember>{RowHides}</TablixMember>";
            using var report = await Load(Tablix(grouped, Details(OffHides, rows)), ("a", "RED", 1), ("a", "BLUE", 0), ("a", "GREEN", 2));

            Assert.That(await Printed(report), Is.EqualTo(Around(grouped, "BLUE", "note BLUE", "GREEN")));
        }

        // The group's one row can be a member inside it, or the group's member itself.
        [Test]
        public async Task ARecordOfOneRow_IsHiddenEitherWayItIsWritten([Values] bool grouped, [Values] bool nested)
        {
            string details = nested ? Details(OffHides, "<TablixMember />") : $@"<TablixMember><Group Name=""Details"" />{OffHides}</TablixMember>";
            using var report = await Load(Tablix(grouped, details, note: false), ("a", "RED", 1), ("a", "BLUE", 0), ("a", "GREEN", 1));

            Assert.That(await Printed(report), Is.EqualTo(Around(grouped, "BLUE")));
        }

        [Test]
        public async Task HiddenRecords_AreSortedWithTheRest()
        {
            string sort = "<SortExpressions><SortExpression><Value>=Fields!V.Value</Value></SortExpression></SortExpressions>";
            using var report = await Load(Tablix(true, Details(OffHides, sort: sort)), ("a", "RED", 0), ("a", "GREEN", 1), ("a", "BLUE", 0));

            Assert.That(await Printed(report), Is.EqualTo(Around(true, "BLUE", "note BLUE", "RED", "note RED")));
        }

        // Both rows of a record show or hide with the click, from the state the record starts in.
        [Test]
        public async Task AToggleItem_ShowsAndHidesTheWholeRecord([Values] bool grouped)
        {
            string toggle = grouped ? "Head" : "Title";
            using var report = await Load(Tablix(grouped, Details(OffHides.Replace("</Hidden>", $"</Hidden><ToggleItem>{toggle}</ToggleItem>"))),
                ("a", "RED", 1), ("a", "BLUE", 0));
            var pages = await report.BuildPages();
            Assert.That(Lines(pages), Is.EqualTo(Around(grouped, "BLUE", "note BLUE")));

            report.Toggle(Texts(pages).Single(t => t.Text.Text == (grouped ? "HEAD a" : "TITLE")).Text.ToggleKey);
            pages = await report.BuildPages();     // from the data already read
            Assert.That(Lines(pages), Is.EqualTo(Around(grouped, "RED", "note RED")));
        }

        [TestCase(OutputPresentationType.HTML)]
        [TestCase(OutputPresentationType.RTF)]
        [TestCase(OutputPresentationType.Word)]
        [TestCase(OutputPresentationType.Excel2007)]
        [TestCase(OutputPresentationType.CSV)]
        [TestCase(OutputPresentationType.XML)]
        public async Task HiddenRecords_AreLeftOutOfTheOtherFormats(OutputPresentationType type)
        {
            using var report = await Load(Tablix(true, Details(OffHides)), ("a", "RED", 1), ("a", "BLUE", 0), ("a", "GREEN", 1));
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            byte[] bytes = ((MemoryStream)sg.GetStream()).ToArray();
            string text = Encoding.Latin1.GetString(bytes);
            if (text.StartsWith("PK"))
            {
                using var zip = new ZipArchive(new MemoryStream(bytes));
                text = string.Concat(zip.Entries.Where(e => e.Name.EndsWith(".xml")).Select(e =>
                {
                    using var reader = new StreamReader(e.Open());
                    return reader.ReadToEnd();
                }));
            }

            Assert.That(new[] { "RED", "BLUE", "GREEN" }.Where(n => text.Contains(n)), Is.EqualTo(new[] { "BLUE" }));
        }

        private static string TableRow(string name, string value, string visibility = "") =>
            $@"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
                 <Textbox Name=""{name}""><Value>{value}</Value></Textbox>
               </ReportItems></TableCell></TableCells>{visibility}</TableRow>";

        // A 2005 table: a title and a total around the details, with a group between them or not.
        // Bare, it is the details alone.
        private static string Table(bool grouped, string detailRows, string details, bool bare = false)
        {
            string group = $@"<TableGroups><TableGroup>
                  <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Grouping>
                  <Header><TableRows>{TableRow("Head", "=\"HEAD \" &amp; Fields!K.Value")}</TableRows></Header>
                  <Footer><TableRows>{TableRow("Foot", "=\"FOOT \" &amp; Fields!K.Value")}</TableRows></Footer>
                </TableGroup></TableGroups>";
            return Report(Ns2005, $@"<Table Name=""T"">
                <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>120pt</Height>
                <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
                {(bare ? "" : $"<Header><TableRows>{TableRow("Title", "TITLE")}</TableRows></Header>")}{(grouped ? group : "")}
                <Details><TableRows>{detailRows}</TableRows>{details}</Details>
                {(bare ? "" : $"<Footer><TableRows>{TableRow("Total", "TOTAL")}</TableRows></Footer>")}
              </Table>");
        }

        private static string SavedAs2008(string rdl)
        {
            var doc = new XmlDocument();
            doc.LoadXml(rdl.Replace(Ns2005, Ns2008));
            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.EqualTo(1));
            return doc.OuterXml;
        }

        // Saving a 2005 table in the 2008 format does not change what it prints, nor where.
        private async Task AssertPrintsTheSameOnceSaved(string rdl, bool where = true)
        {
            string saved = SavedAs2008(rdl);
            for (int count = 1; count <= 14; count++)     // the pages break at every place in the records
            {
                var records = Enumerable.Range(0, count).Select(i => (i < 6 ? "a" : "b", "row " + i, i % 4 == 0 || i == count - 1 ? 1 : i % 4 == 3 ? 2 : 0)).ToArray();
                using var before = await Load(rdl, records);
                using var after = await Load(saved, records);

                Assert.That(await Layout(after), Is.EqualTo(await Layout(before)), $"{count} records");
            }

            async Task<string[]> Layout(Report report)
            {
                using var pages = await report.BuildPages();
                return Texts(pages).Select(t => t.Text.Text + (where ? $" on page {t.Page} at {t.Text.X:0.##},{t.Text.Y:0.##}" : "")).ToArray();
            }
        }

        [Test]
        public Task ATableSavedAsATablix_PrintsAsItDid([Values] bool grouped) =>
            AssertPrintsTheSameOnceSaved(Table(grouped,
                TableRow("Name", "=Fields!V.Value") + TableRow("Note", "=\"note \" &amp; Fields!V.Value", RowHides), OffHides));

        // A single detail row had no member of its own to keep its Visibility on: hidden rows printed.
        // Bare, the table is one cell, which reads back as a List unless the row has that member.
        [Test]
        public Task ATableOfOneDetailRow_SavedAsATablix_PrintsAsItDid([Values] bool grouped, [Values] bool bare,
            [Values] bool detailsHideToo) =>
            AssertPrintsTheSameOnceSaved(Table(grouped, TableRow("Name", "=Fields!V.Value", RowHides), detailsHideToo ? OffHides : "", bare));

        // The details' own grouping prints one row for each of its values, not one for each record. (It is
        // read back as a group of the table, which can break the page a row later before a footer.)
        [Test]
        public Task ATableOfOneGroupedDetailRow_SavedAsATablix_PrintsAsItDid([Values] bool grouped) =>
            AssertPrintsTheSameOnceSaved(Table(grouped, TableRow("Name", "=Fields!V.Value", RowHides),
                @"<Grouping Name=""ByName""><GroupExpressions><GroupExpression>=Left(Fields!V.Value, 5)</GroupExpression></GroupExpressions></Grouping>"), where: false);

        [Test]
        public async Task ASavedRow_IsHiddenByItsOwnVisibilityAndByTheDetails([Values] bool detailsHideToo)
        {
            string rdl = SavedAs2008(Table(false, TableRow("Name", "=Fields!V.Value", RowHides), detailsHideToo ? OffHides : ""));
            using var report = await Load(rdl, ("a", "RED", 1), ("a", "BLUE", 0), ("a", "GREEN", 2));

            Assert.That(await Printed(report), Is.EqualTo(Around(false, detailsHideToo ? new[] { "BLUE" } : new[] { "RED", "BLUE" })));
        }

        // A drill-down: the rows are hidden until their heading is clicked.
        [Test]
        public async Task ASavedRow_KeepsItsToggleItem()
        {
            string toggled = "<Visibility><Hidden>true</Hidden><ToggleItem>Title</ToggleItem></Visibility>";
            using var report = await Load(SavedAs2008(Table(false, TableRow("Name", "=Fields!V.Value", toggled), "")), ("a", "RED", 0), ("a", "BLUE", 0));
            var pages = await report.BuildPages();
            Assert.That(Lines(pages), Is.EqualTo(Around(false)));

            report.Toggle(Texts(pages).Single(t => t.Text.Text == "TITLE").Text.ToggleKey);
            Assert.That(Lines(await report.BuildPages()), Is.EqualTo(Around(false, "RED", "BLUE")));
        }
    }
}
#endif
