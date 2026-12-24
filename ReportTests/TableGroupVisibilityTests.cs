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
using System.Xml;

namespace ReportTests
{
    /// <summary>
    /// The Visibility of a table group hides an instance with everything in it: its header, the groups
    /// and records within it, its footer and its page breaks. In a 2005 Table, and in a 2008 Tablix both
    /// where the engine runs it itself (NativeTablix) and where it is rewritten into a Table.
    /// </summary>
    [TestFixture(Form.Table)]
    [TestFixture(Form.NativeTablix)]
    [TestFixture(Form.RewrittenTablix)]
    public class TableGroupVisibilityTests
    {
        public enum Form { Table, NativeTablix, RewrittenTablix }

        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly Form _form;

        public TableGroupVisibilityTests(Form form) => _form = form;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        /// <summary>
        /// A table grouped on O and, within it, on G. Each group has a header and a footer row, a record
        /// is a row that grows with its text, and the table's own header names the first inner group.
        /// </summary>
        private sealed record Setup(string Name)
        {
            public string OuterHidden { get; init; } = "=Fields!OffO.Value = 1";
            public string InnerHidden { get; init; } = "=Fields!OffG.Value = 1";
            public string InnerToggle { get; init; }    // the textbox that toggles the inner group
            public string OuterBreak { get; init; }     // Start, End or Between
            public string InnerBreak { get; init; }
            public bool Repeat { get; init; }           // the table's header and the inner group's, on each page
            public bool Details { get; init; } = true;
            public string Total { get; init; } = "TOTAL";
            // Only a 2005 Table has these.
            public bool KeepTogether { get; init; }
            public string TableCustom { get; init; }
            public bool TableOnly => KeepTogether || TableCustom != null;
            public override string ToString() => Name;
        }

        private static string Box(string name, string value) =>
            $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Value>{value}</Value><Style><FontSize>10pt</FontSize></Style></Textbox>";

        private static string Visibility(string hidden, string toggle = null) => hidden == null ? ""
            : $"<Visibility><Hidden>{hidden}</Hidden>{(toggle == null ? "" : $"<ToggleItem>{toggle}</ToggleItem>")}</Visibility>";

        private const string Title = "=\"TITLE \" &amp; First(Fields!G.Value, \"Inner\")";

        private string Rdl(Setup s) => Report(_form == Form.Table ? Ns2005 : Ns2008, _form == Form.Table ? Table(s) : Tablix(s));

        // A 300pt page with no margins.
        private static string Report(string ns, string item) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width>
  <PageHeight>300pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""O""><DataField>O</DataField></Field>
      <Field Name=""G""><DataField>G</DataField></Field>
      <Field Name=""V""><DataField>V</DataField></Field>
      <Field Name=""N""><DataField>N</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""OffO""><DataField>OffO</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""OffG""><DataField>OffG</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>160pt</Height><ReportItems>{item}
    <Textbox Name=""Below""><Top>140pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height><Value>BELOW</Value></Textbox>
  </ReportItems></Body>
</Report>";

        private static string Table(Setup s)
        {
            static string Row(string name, string value) =>
                $@"<TableRows><TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>{Box(name, value)}</ReportItems></TableCell></TableCells></TableRow></TableRows>";
            string repeat = s.Repeat ? "<RepeatOnNewPage>true</RepeatOnNewPage>" : "";
            string Group(string name, string field, string pageBreak, string visibility, bool repeats) => $@"<TableGroup>
                <Grouping Name=""{name}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions>
                  {(pageBreak == null ? "" : pageBreak == "Between" ? "<PageBreak><BreakLocation>Between</BreakLocation></PageBreak>" : $"<PageBreakAt{pageBreak}>true</PageBreakAt{pageBreak}>")}</Grouping>
                {(s.KeepTogether ? "<KeepTogether>true</KeepTogether>" : "")}
                <Header>{Row(name + "Head", $"=\"HEAD \" &amp; Fields!{field}.Value")}{(repeats ? repeat : "")}</Header>
                <Footer>{Row(name + "Foot", $"=\"FOOT \" &amp; Fields!{field}.Value")}</Footer>
                {visibility}
              </TableGroup>";
            return $@"<Table Name=""T"">
              <DataSetName>Data</DataSetName>{(s.TableCustom == null ? "" : $"<Custom>{s.TableCustom}</Custom>")}
              <Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>140pt</Height>
              <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
              <Header>{Row("Title", Title)}{repeat}</Header>
              <TableGroups>{Group("Outer", "O", s.OuterBreak, Visibility(s.OuterHidden), false)}
                {Group("Inner", "G", s.InnerBreak, Visibility(s.InnerHidden, s.InnerToggle), true)}</TableGroups>
              {(s.Details ? $"<Details>{Row("Line", "=Fields!V.Value")}</Details>" : "")}
              <Footer>{Row("Total", s.Total)}</Footer>
            </Table>";
        }

        private static string TablixRow(string name, string value) =>
            $@"<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>{Box(name, value)}</CellContents></TablixCell></TablixCells></TablixRow>";

        private static string GroupMember(string name, string field, string pageBreak, string visibility, string members) => $@"<TablixMember>
            <Group Name=""{name}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions>
              {(pageBreak == null ? "" : $"<PageBreak><BreakLocation>{pageBreak}</BreakLocation></PageBreak>")}</Group>
            {visibility}{(members == null ? "" : $"<TablixMembers>{members}</TablixMembers>")}</TablixMember>";

        private static string TablixItem(string rows, string members) => $@"<Tablix Name=""T"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
                <TablixRows>{rows}</TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers>{members}</TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName>
              <Top>0pt</Top><Left>0pt</Left><Height>140pt</Height><Width>200pt</Width>
            </Tablix>";

        private static string Tablix(Setup s)
        {
            string repeat = s.Repeat ? "<RepeatOnNewPage>true</RepeatOnNewPage>" : "";
            string details = s.Details ? "<TablixMember><Group Name=\"Details\" /></TablixMember>" : "";
            // With no details between them, the group's rows say which is its header and which its footer.
            string Kept(string side) => s.Details ? "" : $"<KeepWithGroup>{side}</KeepWithGroup>";
            string inner = GroupMember("Inner", "G", s.InnerBreak, Visibility(s.InnerHidden, s.InnerToggle),
                $"<TablixMember>{Kept("After")}{repeat}</TablixMember>{details}<TablixMember>{Kept("Before")}</TablixMember>");
            string outer = GroupMember("Outer", "O", s.OuterBreak, Visibility(s.OuterHidden), $"<TablixMember />{inner}<TablixMember />");
            return TablixItem(TablixRow("Title", Title)
                + TablixRow("OuterHead", "=\"HEAD \" &amp; Fields!O.Value") + TablixRow("InnerHead", "=\"HEAD \" &amp; Fields!G.Value")
                + (s.Details ? TablixRow("Line", "=Fields!V.Value") : "")
                + TablixRow("InnerFoot", "=\"FOOT \" &amp; Fields!G.Value") + TablixRow("OuterFoot", "=\"FOOT \" &amp; Fields!O.Value")
                + TablixRow("Total", s.Total), $"<TablixMember>{repeat}</TablixMember>{outer}<TablixMember />");
        }

        private sealed record Record(string Outer, string Inner, string Name, bool OuterOff = false, bool InnerOff = false, int Lines = 1, int Number = 1)
        {
            public bool Hidden => OuterOff || InnerOff;
        }

        private Task<Report> Load(Setup setup, IEnumerable<Record> records) => Load(Rdl(setup), records);

        private async Task<Report> Load(string rdl, IEnumerable<Record> records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _form != Form.RewrittenTablix }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            bool runsItself = report.ReportDefinition.Body.ReportItems.Items.Any(i => i is Tablix);
            Assert.That(runsItself, Is.EqualTo(rdl.Contains("<Tablix ") && _form != Form.RewrittenTablix));

            var table = new DataTable();
            foreach (string c in new[] { "O", "G", "V" })
                table.Columns.Add(c, typeof(string));
            foreach (string c in new[] { "N", "OffO", "OffG" })
                table.Columns.Add(c, typeof(int));
            foreach (Record r in records)
                table.Rows.Add(r.Outer, r.Inner, string.Join("\n", Enumerable.Repeat(r.Name, r.Lines)), r.Number, r.OuterOff ? 1 : 0, r.InnerOff ? 1 : 0);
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

        private static async Task<string[]> Layout(Report report)
        {
            using var pages = await report.BuildPages();
            return Texts(pages).Select(t => $"page {t.Page} {t.Text.Text.Split('\n')[0]} at {t.Text.X:0.##},{t.Text.Y:0.##} h {t.Text.H:0.##}")
                .Append($"{pages.PageCount} pages").ToArray();
        }

        // Every text written, in any of the formats: the file's own text, or that of the parts it holds.
        private static async Task<string> Rendered(Report report, OutputPresentationType type)
        {
            if (type == OutputPresentationType.PDF)     // compressed: what it draws are the page items
                return string.Join("\n", await Printed(report));

            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            byte[] bytes = ((MemoryStream)sg.GetStream()).ToArray();
            if (bytes.Length > 2 && bytes[0] == 'P' && bytes[1] == 'K')
            {
                using var zip = new ZipArchive(new MemoryStream(bytes));
                return string.Concat(zip.Entries.Where(e => e.Name.EndsWith(".xml")).Select(e =>
                {
                    using var reader = new StreamReader(e.Open());
                    return reader.ReadToEnd();
                }));
            }
            if (type == OutputPresentationType.Excel97)
                return string.Join("\n", new HSSFWorkbook(new MemoryStream(bytes)).GetSheetAt(0).Cast<IRow>()
                    .SelectMany(r => r.Cells).Select(c => c.ToString()));
            return Encoding.Latin1.GetString(bytes);
        }

        // The group printed with its header, its records and its footer.
        [Test]
        public async Task AHiddenGroup_PrintsNothingInAnyFormat(
            [Values(OutputPresentationType.PDF, OutputPresentationType.HTML, OutputPresentationType.ASPHTML,
                OutputPresentationType.RTF, OutputPresentationType.Word, OutputPresentationType.Excel2007,
                OutputPresentationType.Excel2007DataOnly, OutputPresentationType.ExcelTableOnly,
                OutputPresentationType.Excel97, OutputPresentationType.CSV, OutputPresentationType.XML)]
            OutputPresentationType type,
            [Values] bool outer)
        {
            using var report = await Load(new Setup("plain"), new[]
            {
                new Record("a", "a1", "RED"), new Record("b", "b1", "BLUE", outer, !outer), new Record("b", "b1", "PINK", outer, !outer),
                new Record("b", "b2", "GREEN", outer), new Record("c", "c1", "GREY"),
            });

            string text = await Rendered(report, type);

            string[] hidden = outer ? new[] { "BLUE", "PINK", "GREEN" } : new[] { "BLUE", "PINK" };
            string[] names = { "RED", "BLUE", "PINK", "GREEN", "GREY" };
            Assert.That(names.Where(n => text.Contains(n)), Is.EqualTo(names.Except(hidden)));
            if (type != OutputPresentationType.XML)     // which holds the data, not the bands
            {
                string[] bands = new[] { "a", "a1", "b", "b1", "b2", "c", "c1" }.SelectMany(g => new[] { "HEAD " + g, "FOOT " + g }).ToArray();
                Assert.That(bands.Where(b => System.Text.RegularExpressions.Regex.IsMatch(text, b + @"\b")),
                    Is.EqualTo(bands.Where(b => !b.EndsWith("b1") && !(outer && b.Contains(" b")))));
                Assert.That(text, Does.Contain("TITLE").And.Contain("TOTAL"));
            }
        }

        private static readonly Setup[] Setups =
        {
            new("plain"),
            new("headers repeated") { Repeat = true },
            new("no detail rows") { Details = false },
            new("page break before the inner groups") { InnerBreak = "Start" },
            new("page break after the inner groups") { InnerBreak = "End" },
            new("page break between the inner groups") { InnerBreak = "Between" },
            new("page break before the outer groups") { OuterBreak = "Start" },
            new("page break after the outer groups") { OuterBreak = "End", Repeat = true },
            new("page break between the outer groups") { OuterBreak = "Between" },
            new("groups kept together") { KeepTogether = true },
            new("last group kept with the footer") { KeepTogether = true, TableCustom = "<KeepLastGroupWithFooter>true</KeepLastGroupWithFooter>" },
            new("records kept together as they grow") { TableCustom = "<KeepDetailRowsTogether>true</KeepDetailRowsTogether>" },
            new("group footers not kept with the last record") { TableCustom = "<KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow>" },
        };

        // The groups hidden: outer ones by a letter, inner ones by a letter and a number.
        private static readonly string[] Patterns = { "b1", "b1 b2", "b2 b3", "b4", "b3 b4", "b1 b3", "a", "b", "c", "a b", "b c", "b4 c", "a b1", "a b1 b2 b4 c" };

        // A report prints as it would with the hidden groups' records left out of its data: the same rows
        // at the same places on the same pages. The first group grows a record at a time, so the page
        // breaks at every place in those after it.
        [TestCaseSource(nameof(Setups))]
        public async Task HiddenGroups_AreLaidOutAsIfTheyWereNotThere(object setupCase)
        {
            var setup = (Setup)setupCase;
            if (setup.TableOnly && _form != Form.Table)
                Assert.Ignore("a Tablix has no such table");
            foreach (string pattern in Patterns)
                for (int before = 1; before <= 10; before++)
                {
                    string[] hidden = pattern.Split(' ');
                    Record Rec(string group, int i, int lines = 1) =>
                        new(group.Substring(0, 1), group, $"{group} record {i}", hidden.Contains(group.Substring(0, 1)), hidden.Contains(group), lines);
                    var records = Enumerable.Range(1, before).Select(i => Rec("a1", i)).ToList();
                    foreach (string group in new[] { "b1", "b2", "b3", "b4" })
                        records.AddRange(new[] { Rec(group, 1), Rec(group, 2, group == "b2" ? 5 : 1) });    // one grows
                    records.AddRange(new[] { Rec("c1", 1), Rec("c1", 2) });

                    using var report = await Load(setup, records);
                    using var expected = await Load(setup, records.Where(r => !r.Hidden));

                    Assert.That(await Layout(report), Is.EqualTo(await Layout(expected)), $"{setup}: {pattern} hidden, {before} records in the first group");
                }
        }

        // The group is hidden, not its data: the totals around it still count it. Its own can hide it.
        [Test]
        public async Task HiddenGroups_CountInTheTotals_AndCanBeHiddenByTheirOwn()
        {
            using var report = await Load(new Setup("by its total")
            {
                InnerHidden = "=Sum(Fields!N.Value) &lt; 5",
                OuterHidden = "=Sum(Fields!N.Value, \"Outer\") = 9",
                Total = "=\"TOTAL \" &amp; Sum(Fields!N.Value)",
            }, new[]
            {
                new Record("a", "a1", "RED", Number: 2), new Record("a", "a1", "PINK", Number: 2),      // 4
                new Record("a", "a2", "BLUE", Number: 3), new Record("a", "a2", "GREEN", Number: 4),    // 7
                new Record("b", "b1", "GREY", Number: 9),
            });

            Assert.That(await Printed(report), Is.EqualTo(new[] { "TITLE a2", "HEAD a", "HEAD a2", "BLUE", "GREEN", "FOOT a2", "FOOT a", "TOTAL 20", "BELOW" }));
        }

        // A group is hidden as a whole by its first record, whatever the others say.
        [TestCase(OutputPresentationType.PDF)]
        [TestCase(OutputPresentationType.HTML)]
        [TestCase(OutputPresentationType.ASPHTML)]
        [TestCase(OutputPresentationType.Word)]
        [TestCase(OutputPresentationType.CSV)]
        public async Task TheFirstRecordOfAGroupDecides(OutputPresentationType type)
        {
            using var report = await Load(new Setup("plain"), new[]
            {
                new Record("a", "a1", "RED"), new Record("a", "a1", "PINK", InnerOff: true),
                new Record("a", "a2", "BLUE", InnerOff: true), new Record("a", "a2", "GREEN"),
            });

            string text = await Rendered(report, type);

            foreach (string shown in new[] { "HEAD a1", "RED", "PINK", "FOOT a1" })
                Assert.That(text, Does.Contain(shown));
            foreach (string hidden in new[] { "HEAD a2", "BLUE", "GREEN", "FOOT a2", "display:none" })
                Assert.That(text, Does.Not.Contain(hidden));
        }

        [Test]
        public async Task WithEveryInnerGroupHidden_TheOuterGroupIsItsHeaderAndFooter([Values] bool details)
        {
            using var report = await Load(new Setup("plain") { Details = details }, new[]
            {
                new Record("a", "a1", "RED", InnerOff: true), new Record("a", "a2", "BLUE", InnerOff: true), new Record("b", "b1", "GREEN"),
            });

            Assert.That(await Printed(report), Is.EqualTo(new[] { "TITLE a1", "HEAD a", "FOOT a", "HEAD b", "HEAD b1" }
                .Concat(details ? new[] { "GREEN" } : new string[0]).Concat(new[] { "FOOT b1", "FOOT b", "TOTAL", "BELOW" })));
        }

        // The outer group's header moves to a new page, which repeats the headers of the groups within it.
        [Test]
        public async Task AHiddenGroupsHeader_IsNotRepeatedOnANewPage()
        {
            for (int before = 1; before <= 14; before++)     // the page breaks at every place in the second group
            {
                var records = Enumerable.Range(1, before).Select(i => new Record("a", "a1", "a1 record " + i))
                    .Append(new Record("b", "b1", "RED", InnerOff: true)).Append(new Record("b", "b2", "BLUE", InnerOff: true));
                using var report = await Load(new Setup("headers repeated") { Repeat = true }, records);

                string[] printed = await Printed(report);

                Assert.That(printed.Where(t => t.StartsWith("HEAD b") || t.StartsWith("FOOT b")), Is.EqualTo(new[] { "HEAD b", "FOOT b" }), $"{before} records before it");
            }
        }

        [TestCase(OutputPresentationType.PDF)]
        [TestCase(OutputPresentationType.HTML)]
        [TestCase(OutputPresentationType.CSV)]
        [TestCase(OutputPresentationType.Excel2007)]
        public async Task WithEveryGroupHidden_TheTableIsItsHeaderAndFooter(OutputPresentationType type)
        {
            using var report = await Load(new Setup("plain") { OuterHidden = "true" }, new[] { new Record("a", "a1", "RED"), new Record("b", "b1", "GREEN") });

            string text = await Rendered(report, type);

            Assert.That(text, Does.Contain("TITLE").And.Contain("TOTAL"));
            Assert.That(text, Does.Not.Contain("HEAD").And.Not.Contain("RED").And.Not.Contain("GREEN").And.Not.Contain("FOOT"));
        }

        // Pages show each group in the state it is in: as its Hidden says, until a click flips it. An
        // interactive viewer starts with the same pages.
        [Test]
        public async Task WithAToggleItem_AGroupStartsAsItsHiddenSays([Values] bool interactive)
        {
            using var report = await Load(new Setup("toggled") { InnerToggle = "OuterHead" }, new[]
            {
                new Record("a", "a1", "RED", InnerOff: true), new Record("a", "a2", "BLUE"), new Record("b", "b1", "GREEN", InnerOff: true),
            });
            report.InteractiveToggles = interactive;
            var pages = await report.BuildPages();
            Assert.That(Lines(pages), Is.EqualTo(new[] { "TITLE a2", "HEAD a", "HEAD a2", "BLUE", "FOOT a2", "FOOT a", "HEAD b", "FOOT b", "TOTAL", "BELOW" }));

            report.Toggle(Texts(pages).Single(t => t.Text.Text == "HEAD a").Text.ToggleKey);
            pages = await report.BuildPages();     // from the data already read
            Assert.That(Lines(pages), Is.EqualTo(new[] { "TITLE a1", "HEAD a", "HEAD a1", "RED", "FOOT a1", "FOOT a", "HEAD b", "FOOT b", "TOTAL", "BELOW" }));
        }

        // Word shows the state, as pages do. The formats that cannot show a collapsed group write it out.
        [TestCase(OutputPresentationType.Word, false)]
        [TestCase(OutputPresentationType.CSV, true)]
        [TestCase(OutputPresentationType.RTF, true)]
        [TestCase(OutputPresentationType.Excel2007, true)]
        [TestCase(OutputPresentationType.XML, true)]
        public async Task WithAToggleItem_TheOtherFormats(OutputPresentationType type, bool written)
        {
            using var report = await Load(new Setup("toggled") { InnerToggle = "OuterHead" }, new[]
            {
                new Record("a", "a1", "RED", InnerOff: true), new Record("a", "a1", "PINK", InnerOff: true), new Record("a", "a2", "BLUE"),
            });

            string text = await Rendered(report, type);

            Assert.That(text, Does.Contain("BLUE"));
            foreach (string name in new[] { "RED", "PINK" })
                Assert.That(text.Contains(name), Is.EqualTo(written), name);
        }

        // A Tablix group without members of its own is its one row, and hides as that row did already:
        // its page break did not.
        [Test]
        public async Task AGroupOfOneRow_IsHiddenWithItsPageBreak([Values("Start", "End", "Between")] string pageBreak)
        {
            if (_form == Form.Table)
                Assert.Ignore("a Table's group has its rows in a header");
            string rdl = Report(Ns2008, TablixItem(TablixRow("Title", "TITLE") + TablixRow("Head", "=\"HEAD \" &amp; Fields!O.Value") + TablixRow("Total", "TOTAL"),
                $"<TablixMember />{GroupMember("Outer", "O", pageBreak, Visibility("=Fields!OffO.Value = 1"), null)}<TablixMember />"));
            foreach (string hidden in new[] { "a", "b", "c", "d", "a b", "b c", "c d", "a d" })
            {
                var records = new[] { "a", "b", "c", "d" }.Select(o => new Record(o, o, o, hidden.Contains(o))).ToArray();
                using var report = await Load(rdl, records);
                using var expected = await Load(rdl, records.Where(r => !r.Hidden));

                Assert.That(await Layout(report), Is.EqualTo(await Layout(expected)), hidden + " hidden");
            }
        }

        // Saving a 2005 table in the 2008 format does not change what it prints, nor where.
        [Test]
        public async Task ATableSavedAsATablix_PrintsAsItDid()
        {
            string rdl = Report(Ns2005, Table(new Setup("plain") { InnerBreak = "Start" }));
            var doc = new XmlDocument();
            doc.LoadXml(rdl.Replace(Ns2005, Ns2008));
            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.EqualTo(1));

            var records = new[] { "a1", "a2", "b1", "b2", "c1", "c2" }.SelectMany(g => Enumerable.Range(1, 7)
                .Select(i => new Record(g.Substring(0, 1), g, $"{g} record {i}", g[0] == 'c', g is "a1" or "b2"))).ToArray();
            using var before = await Load(rdl, records);
            using var after = await Load(doc.OuterXml, records);

            string[] layout = await Layout(after);
            Assert.That(layout, Is.EqualTo(await Layout(before)));
            Assert.That(layout.Where(l => l.Contains("HEAD")).Select(l => l.Split(' ')[3]), Is.EqualTo(new[] { "a", "a2", "b", "b1" }));
        }
    }
}
#endif
