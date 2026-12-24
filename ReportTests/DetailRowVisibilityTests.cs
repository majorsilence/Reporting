#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The Hidden expression of a table's Details/Visibility is evaluated for each record: a record it
    /// is true for prints nothing and takes no room, and the others print, in every output format.
    /// </summary>
    [TestFixture]
    public class DetailRowVisibilityTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private sealed record Setup(string Name)
        {
            public string TableCustom { get; init; } = "";
            public bool KeepGroupTogether { get; init; }
            public bool Repeat { get; init; }           // the table's header and footer, on each page
            public bool Across { get; init; }           // three body columns, filled across then down
            public bool Toggle { get; init; }           // the group header's textbox toggles the records
            public override string ToString() => Name;
        }

        private static string Row(string name, string value) =>
            $@"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
                 <Textbox Name=""{name}""><Value>{value}</Value><Style><FontSize>10pt</FontSize></Style></Textbox>
               </ReportItems></TableCell></TableCells></TableRow>";

        // A 300pt page with no margins. A record is a 20pt row, and a 20pt Rectangle whose textbox grows
        // past what is measured ahead when the note has many lines. A 20pt text box follows the table.
        private static string Rdl(Setup s) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  {(s.Across ? "<Custom><ColumnDirection>AcrossThenDown</ColumnDirection></Custom>" : "")}
  <Width>200pt</Width>
  <PageHeight>300pt</PageHeight><PageWidth>700pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""K""><DataField>K</DataField></Field>
      <Field Name=""V""><DataField>V</DataField></Field>
      <Field Name=""Note""><DataField>Note</DataField></Field>
      <Field Name=""Off""><DataField>Off</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>140pt</Height>{(s.Across ? "<Columns>3</Columns><ColumnSpacing>10pt</ColumnSpacing>" : "")}<ReportItems>
    <Table Name=""T"">
      <DataSetName>Data</DataSetName>{(s.TableCustom == "" ? "" : $"<Custom>{s.TableCustom}</Custom>")}
      <Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>120pt</Height>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Header><TableRows>{Row("TableHead", "TITLE")}</TableRows>{(s.Repeat ? "<RepeatOnNewPage>true</RepeatOnNewPage>" : "")}</Header>
      <TableGroups><TableGroup>
        <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Grouping>
        {(s.KeepGroupTogether ? "<KeepTogether>true</KeepTogether>" : "")}
        <Header><TableRows>{Row("Head", "=\"HEAD \" &amp; Fields!K.Value")}</TableRows></Header>
        <Footer><TableRows>{Row("Foot", "=\"FOOT \" &amp; Fields!K.Value")}</TableRows></Footer>
      </TableGroup></TableGroups>
      <Details>
        <TableRows>{Row("Line", "=Fields!V.Value")}
          <TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
            <Rectangle Name=""R""><ReportItems>
              <Textbox Name=""Grows""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height><CanGrow>true</CanGrow>
                <Value>=Fields!Note.Value</Value><Style><FontSize>10pt</FontSize></Style></Textbox>
            </ReportItems></Rectangle>
          </ReportItems></TableCell></TableCells></TableRow>
        </TableRows>
        <Visibility><Hidden>=Fields!Off.Value = 1</Hidden>{(s.Toggle ? "<ToggleItem>Head</ToggleItem>" : "")}</Visibility>
      </Details>
      <Footer><TableRows>{Row("TableFoot", "TOTAL")}</TableRows>{(s.Repeat ? "<RepeatOnNewPage>true</RepeatOnNewPage>" : "")}</Footer>
    </Table>
    <Textbox Name=""Below""><Top>120pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height><Value>BELOW</Value></Textbox>
  </ReportItems></Body>
</Report>";

        private sealed record Record(string Group, string Name, bool Hidden = false, int Lines = 1);

        private static async Task<Report> Load(Setup setup, IEnumerable<Record> records)
        {
            var report = await new RDLParser(Rdl(setup)) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var table = new DataTable();
            foreach (string c in new[] { "K", "V", "Note" })
                table.Columns.Add(c, typeof(string));
            table.Columns.Add("Off", typeof(int));
            foreach (Record r in records)
                table.Rows.Add(r.Group, r.Name, string.Join("\n", Enumerable.Repeat("note " + r.Name, r.Lines)), r.Hidden ? 1 : 0);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        private static IEnumerable<(int Page, PageText Text)> Texts(Pages pages) =>
            pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().OfType<PageText>().Select(t => (i + 1, t)));

        private static string[] Layout(Pages pages) =>
            Texts(pages).Select(t => $"page {t.Page} {t.Text.Text.Split('\n')[0]} at {t.Text.X:0.##},{t.Text.Y:0.##} h {t.Text.H:0.##}").ToArray();

        // Every text printed, in any of the formats: the file's own text, or that of the parts it holds.
        private static async Task<string> Rendered(Report report, OutputPresentationType type)
        {
            if (type == OutputPresentationType.PDF)     // compressed: what it draws are the page items
            {
                using var pages = await report.BuildPages();
                return string.Join("\n", Texts(pages).Select(t => t.Text.Text));
            }

            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            byte[] bytes = ((MemoryStream)sg.GetStream()).ToArray();
            if (bytes.Length > 2 && bytes[0] == 'P' && bytes[1] == 'K')
            {
                var sb = new StringBuilder();
                using var zip = new ZipArchive(new MemoryStream(bytes));
                foreach (ZipArchiveEntry entry in zip.Entries.Where(e => e.Name.EndsWith(".xml")))
                {
                    using var reader = new StreamReader(entry.Open());
                    sb.AppendLine(reader.ReadToEnd());
                }
                return sb.ToString();
            }
            if (type == OutputPresentationType.Excel97)
                return string.Join("\n", new HSSFWorkbook(new MemoryStream(bytes)).GetSheetAt(0).Cast<IRow>()
                    .SelectMany(r => r.Cells).Select(c => c.ToString()));
            return Encoding.Latin1.GetString(bytes);
        }

        // The first record used to decide for all: hidden, none printed; shown, all did.
        [Test]
        public async Task ARecordIsHiddenByItsOwnValues(
            [Values(OutputPresentationType.PDF, OutputPresentationType.HTML, OutputPresentationType.ASPHTML,
                OutputPresentationType.RTF, OutputPresentationType.Word, OutputPresentationType.Excel2007,
                OutputPresentationType.Excel2007DataOnly, OutputPresentationType.ExcelTableOnly,
                OutputPresentationType.Excel97, OutputPresentationType.CSV, OutputPresentationType.XML)]
            OutputPresentationType type,
            [Values("RED", "BLUE", "GREEN", "RED BLUE", "BLUE GREEN", "RED GREEN", "RED BLUE GREEN")] string hidden)
        {
            string[] names = { "RED", "BLUE", "GREEN" };
            string[] off = hidden.Split(' ');
            using var report = await Load(new Setup("plain"), names.Select(n => new Record("a", n, off.Contains(n))));

            string text = await Rendered(report, type);

            Assert.That(names.Where(n => text.Contains(n)), Is.EqualTo(names.Except(off)));
            // The headers and footers print whichever records do.
            if (type != OutputPresentationType.XML)     // which holds the data, not the bands
                foreach (string band in new[] { "TITLE", "HEAD a", "FOOT a", "TOTAL" })
                    Assert.That(text, Does.Contain(band));
        }

        private static readonly Setup[] Setups =
        {
            new("plain"),
            new("group kept together") { KeepGroupTogether = true },
            new("header and footer repeated") { Repeat = true },
            new("records kept together as they grow") { TableCustom = "<KeepDetailRowsTogether>true</KeepDetailRowsTogether>" },
            new("records not kept together") { TableCustom = "<KeepDetailRowsTogether>false</KeepDetailRowsTogether>" },
            new("group footers not kept with the last record") { TableCustom = "<KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow>" },
            new("columns across then down") { Across = true },
            new("toggled") { Toggle = true },
        };

        // Which records of a group are hidden, by their place in it.
        private static readonly (string Name, System.Func<int, int, bool> Hidden)[] Patterns =
        {
            ("the first", (i, n) => i == 0),
            ("the first two", (i, n) => i < 2),
            ("the last", (i, n) => i == n - 1),
            ("the last two", (i, n) => i >= n - 2),
            ("every other, from the first", (i, n) => i % 2 == 0),
            ("every other, from the second", (i, n) => i % 2 == 1),
        };

        // A report prints as it would with the hidden records left out of its data: the same rows at
        // the same places on the same pages, with the groups' headers and footers around them. The
        // first group grows a record at a time, so the page breaks at every place in the second.
        [TestCaseSource(nameof(Setups))]
        public async Task HiddenRecords_AreLaidOutAsIfTheyWereNotThere(object setupCase)
        {
            var setup = (Setup)setupCase;
            foreach (var (pattern, hidden) in Patterns)
                for (int before = 1; before <= 8; before++)
                {
                    var records = Enumerable.Range(1, before).Select(i => new Record("a", "a" + i)).ToList();
                    const int count = 6;
                    // The third and fourth records grow well past their defined height.
                    records.AddRange(Enumerable.Range(0, count)
                        .Select(i => new Record("b", "b" + (i + 1), hidden(i, count), i is 2 or 3 ? 6 : 1)));
                    records.Add(new Record("c", "c1"));

                    using var report = await Load(setup, records);
                    using var expectedReport = await Load(setup, records.Where(r => !r.Hidden));
                    using var pages = await report.BuildPages();
                    using var expectedPages = await expectedReport.BuildPages();

                    Assert.That(Layout(pages), Is.EqualTo(Layout(expectedPages)),
                        $"{setup}: {pattern} of the second group hidden, {before} records before it");
                }
        }

        // A last record that does not fit with the group's footer under it moves to the next page with
        // the footer. So does the last one shown, when those after it are hidden.
        [Test]
        public async Task TheLastRecordShown_IsKeptWithTheGroupFooter()
        {
            // The headers take 40pt and six records 240pt more, to 280pt of 300; the footer and the
            // table's, 40pt, do not fit under them.
            var records = Enumerable.Range(1, 6).Select(i => new Record("a", "a" + i)).ToList();
            records.Add(new Record("a", "a7", Hidden: true));
            using var report = await Load(new Setup("plain"), records);
            using var pages = await report.BuildPages();
            var page = Texts(pages).ToLookup(t => t.Text.Text, t => t.Page);

            Assert.That(page["a5"], Is.EqualTo(new[] { 1 }));
            Assert.That(page["a6"], Is.EqualTo(new[] { 2 }));
            Assert.That(page["FOOT a"], Is.EqualTo(new[] { 2 }));
            Assert.That(page["a7"], Is.Empty);
        }

        // With no record shown, a group is its header and footer, one right under the other.
        [Test]
        public async Task AGroupWithEveryRecordHidden_PrintsItsHeaderAndFooter()
        {
            using var report = await Load(new Setup("plain"), new[]
            {
                new Record("a", "a1", Hidden: true), new Record("a", "a2", Hidden: true), new Record("b", "b1"),
            });
            using var pages = await report.BuildPages();
            var texts = Texts(pages).ToDictionary(t => t.Text.Text, t => t.Text.Y);

            Assert.That(texts.Keys, Is.EquivalentTo(new[] { "TITLE", "HEAD a", "FOOT a", "HEAD b", "b1", "note b1", "FOOT b", "TOTAL", "BELOW" }));
            Assert.That(texts["FOOT a"] - texts["HEAD a"], Is.EqualTo(20).Within(0.01));
            Assert.That(texts["HEAD b"] - texts["FOOT a"], Is.EqualTo(20).Within(0.01));
        }

        // A click on the toggle flips the state each record starts in.
        [Test]
        public async Task Toggled_EachRecordShowsTheOppositeOfItsOwnState()
        {
            using var report = await Load(new Setup("toggled") { Toggle = true }, new[]
            {
                new Record("a", "a1", Hidden: true), new Record("a", "a2"), new Record("b", "b1"), new Record("b", "b2", Hidden: true),
            });
            var pages = await report.BuildPages();
            Assert.That(Shown(pages), Is.EqualTo(new[] { "a2", "b1" }));

            report.Toggle(Texts(pages).Single(t => t.Text.Text == "HEAD a").Text.ToggleKey);
            pages = await report.BuildPages();     // from the data already read
            Assert.That(Shown(pages), Is.EqualTo(new[] { "a1", "b1" }));

            static IEnumerable<string> Shown(Pages pages) =>
                Texts(pages).Select(t => t.Text.Text).Where(t => t.Length == 2);
        }

        // The formats written from the report items cannot expand a toggled record, so they write
        // them all, whatever each starts as.
        [TestCase(OutputPresentationType.CSV)]
        [TestCase(OutputPresentationType.RTF)]
        public async Task WithAToggleItem_TheFlowingFormatsWriteEveryRecord(OutputPresentationType type)
        {
            using var report = await Load(new Setup("toggled") { Toggle = true },
                new[] { new Record("a", "RED", Hidden: true), new Record("a", "BLUE"), new Record("a", "GREEN", Hidden: true) });

            string text = await Rendered(report, type);

            foreach (string name in new[] { "RED", "BLUE", "GREEN" })
                Assert.That(text, Does.Contain(name));
        }
    }
}
#endif
