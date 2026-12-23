using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;

namespace ReportTests
{
    /// <summary>
    /// What a subreport holds is in the RTF, Word and Excel output, where the subreport stands: in
    /// the body, or in each detail row of a table. They used to leave it out, as if it were empty.
    /// CSV holds the main report's own values only.
    /// </summary>
    [TestFixture]
    public class SubreportExportTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-subreport-export-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "teams.json"), """[{"Team":"RED"},{"Team":"BLUE"}]""");
            File.WriteAllText(Path.Combine(_folder, "people.json"), """
                [{"Team":"RED","Name":"ANN"},{"Team":"RED","Name":"BOB"},{"Team":"RED","Name":"CAT"},{"Team":"BLUE","Name":"DAN"}]
                """);
            File.WriteAllText(Path.Combine(_folder, "People.rdl"), PeopleRdl);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        private string DataSet(string name, string fields, string file) => $"""
            <DataSources><DataSource Name="Json"><ConnectionProperties><DataProvider>Json</DataProvider>
              <ConnectString>file={Path.Combine(_folder, file)}</ConnectString></ConnectionProperties></DataSource></DataSources>
            <DataSets><DataSet Name="{name}"><Query><DataSourceName>Json</DataSourceName><CommandText>columns={fields}</CommandText></Query>
              <Fields>{string.Concat(fields.Split(',').Select(f => $"<Field Name=\"{f}\"><DataField>{f}</DataField></Field>"))}</Fields>
            """;

        // A heading, two column titles beside each other, and a row for each person of the team
        // the parameter names. It has a page header of its own, which a subreport does not print.
        private string PeopleRdl => $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
              <Width>200pt</Width>
              <PageHeader><Height>20pt</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>
                <Textbox Name="PH"><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>12pt</Height><Value>SUB-PAGE-HEADER</Value></Textbox>
              </ReportItems></PageHeader>
              <ReportParameters><ReportParameter Name="Team"><DataType>String</DataType></ReportParameter></ReportParameters>
              {DataSet("People", "Team,Name", "people.json")}
                <Filters><Filter><FilterExpression>=Fields!Team.Value</FilterExpression><Operator>Equal</Operator>
                  <FilterValues><FilterValue>=Parameters!Team.Value</FilterValue></FilterValues></Filter></Filters>
              </DataSet></DataSets>
              <Body><Height>50pt</Height><ReportItems>
                <Textbox Name="H"><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>12pt</Height><Value>="PEOPLE OF " &amp; Parameters!Team.Value</Value></Textbox>
                <Textbox Name="T1"><Top>14pt</Top><Left>0pt</Left><Width>90pt</Width><Height>12pt</Height><Value>TITLE-1</Value></Textbox>
                <Textbox Name="T2"><Top>14pt</Top><Left>100pt</Left><Width>90pt</Width><Height>12pt</Height><Value>TITLE-2</Value></Textbox>
                <Table Name="T"><DataSetName>People</DataSetName><Top>30pt</Top><Left>0pt</Left>
                  <TableColumns><TableColumn><Width>100pt</Width></TableColumn><TableColumn><Width>100pt</Width></TableColumn></TableColumns>
                  <Details><TableRows><TableRow><Height>20pt</Height><TableCells>
                    <TableCell><ReportItems><Textbox Name="N"><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
                    <TableCell><ReportItems><Textbox Name="S"><Value>SHOWN</Value><Visibility><Hidden>=Fields!Name.Value = "BOB"</Hidden></Visibility></Textbox></ReportItems></TableCell>
                  </TableCells></TableRow></TableRows></Details>
                </Table>
              </ReportItems></Body>
            </Report>
            """;

        private static string Subreport(string team, string top = "20pt", string visibility = "") => $"""
            <Subreport Name="Sub"><Top>{top}</Top><Left>0pt</Left><Width>200pt</Width><Height>50pt</Height>{visibility}
              <ReportName>People</ReportName><Parameters><Parameter Name="Team"><Value>{team}</Value></Parameter></Parameters></Subreport>
            """;

        private const string Hidden = "<Visibility><Hidden>true</Hidden></Visibility>";

        private static string Text(string name, string value, string top) =>
            $"<Textbox Name=\"{name}\"><Top>{top}</Top><Left>0pt</Left><Width>150pt</Width><Height>12pt</Height><Value>{value}</Value></Textbox>";

        private string Main(string items) => $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
              <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight><Width>400pt</Width>
              {DataSet("Teams", "Team", "teams.json")}</DataSet></DataSets>
              <Body><Height>200pt</Height><ReportItems>{items}</ReportItems></Body>
            </Report>
            """;

        // A row for each team, laid out in a rectangle: its name, and the people in it below.
        private string TeamTable(string visibility = "", string rowVisibility = "") => Main($"""
            <Table Name="TeamList"><DataSetName>Teams</DataSetName><Top>20pt</Top><Left>0pt</Left>
              <TableColumns><TableColumn><Width>300pt</Width></TableColumn><TableColumn><Width>100pt</Width></TableColumn></TableColumns>
              <Details>{rowVisibility}<TableRows><TableRow><Height>80pt</Height><TableCells>
                <TableCell><ReportItems><Rectangle Name="R"><ReportItems>
                  <Textbox Name="Team"><Top>0pt</Top><Left>0pt</Left><Width>150pt</Width><Height>12pt</Height><Value>="TEAM " &amp; Fields!Team.Value</Value></Textbox>
                  {Subreport("=Fields!Team.Value", visibility: visibility)}
                </ReportItems></Rectangle></ReportItems></TableCell>
                <TableCell><ReportItems><Textbox Name="Beside"><Value>="BESIDE " &amp; Fields!Team.Value</Value></Textbox></ReportItems></TableCell>
              </TableCells></TableRow></TableRows></Details>
            </Table>
            """);

        private async Task<string> Render(string rdl, OutputPresentationType type)
        {
            var parser = new RDLParser(rdl) { Folder = _folder };
            using var report = await parser.Parse();
            report.Folder = _folder;
            await report.RunGetData(null);
            string path = Path.Combine(_folder, "out-" + Guid.NewGuid().ToString("N"));
            using (var sg = new OneFileStreamGen(path, true))
                await report.RunRender(sg, type);
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                report.ErrorItems == null ? "" : string.Join("; ", report.ErrorItems.Cast<object>()));
            return path;
        }

        private async Task<string> Rtf(string rdl) => File.ReadAllText(await Render(rdl, OutputPresentationType.RTF));

        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        // The body of the Word document, once it is one Word opens as it was written: a cell that
        // does not end with a paragraph is a damaged file to Word, and two tables with nothing
        // between them are joined into one.
        private async Task<XElement> Word(string rdl)
        {
            string path = await Render(rdl, OutputPresentationType.Word);
            using (var file = File.OpenRead(path))
                Assert.That(OpenXmlUtils.ValidateWordprocessingDocument(file), Is.True);

            using var zip = ZipFile.OpenRead(path);
            using var stream = zip.GetEntry("word/document.xml").Open();
            var body = XDocument.Load(stream).Root.Element(W + "body");
            Assert.Multiple(() =>
            {
                Assert.That(body.Descendants(W + "tc").Select(c => c.Elements().Last().Name), Is.All.EqualTo(W + "p"),
                    "a cell does not end with a paragraph");
                Assert.That(body.Descendants(W + "tbl").Select(t => t.ElementsAfterSelf().FirstOrDefault()?.Name), Has.None.EqualTo(W + "tbl"),
                    "two tables have nothing between them");
            });
            return body;
        }

        // The text of each paragraph that has any, in the order it stands
        private static string[] Texts(XElement part) =>
            part.Descendants(W + "p").Select(p => p.Value).Where(t => t.Length > 0).ToArray();

        private static (int Row, int Column) At(string reference)
        {
            var at = Regex.Match(reference, "^([A-Z]+)([0-9]+)$");
            return (int.Parse(at.Groups[2].Value), at.Groups[1].Value.Aggregate(0, (n, ch) => n * 26 + ch - 'A' + 1));
        }

        // The cells with something in them, by row, then column. Excel repairs a file that has a
        // cell twice or merged cells that overlap, and shows nothing of a cell merged into another.
        private async Task<List<(int Row, int Column, string Text)>> Sheet(string rdl, OutputPresentationType type)
        {
            using var zip = ZipFile.OpenRead(await Render(rdl, type));
            using var stream = zip.GetEntry("xl/worksheets/sheet1.xml").Open();
            var sheet = XDocument.Load(stream);
            var written = sheet.Descendants().Where(e => e.Name.LocalName == "c")
                .Select(e => (At: At(e.Attribute("r").Value), Text: e.Value)).ToList();
            Assert.That(written.Select(c => c.At), Is.Unique, "a cell is written twice");

            var cells = written.Where(c => c.Text.Length > 0).ToList();
            var covered = new HashSet<(int, int)>();
            foreach (var merge in sheet.Descendants().Where(e => e.Name.LocalName == "mergeCell"))
            {
                var ends = merge.Attribute("ref").Value.Split(':').Select(At).ToArray();
                for (int r = ends[0].Row; r <= ends[1].Row; r++)
                    for (int c = ends[0].Column; c <= ends[1].Column; c++)
                    {
                        Assert.That(covered.Add((r, c)), Is.True, "merged cells overlap");
                        Assert.That((r, c) == ends[0] || cells.All(x => x.At != (r, c)), Is.True, "a value is merged over");
                    }
            }
            return cells.OrderBy(c => c.At).Select(c => (c.At.Row, c.At.Column, c.Text)).ToList();
        }

        private static void AssertInOrder(string output, params string[] texts)
        {
            int at = 0;
            foreach (string text in texts)
            {
                int found = output.IndexOf(text, at, StringComparison.Ordinal);
                Assert.That(found, Is.GreaterThanOrEqualTo(0), $"{text} is missing, or before what it follows:\n{output}");
                at = found + text.Length;
            }
        }

        private static int Count(string output, string pattern) => Regex.Matches(output, pattern).Count;

        [Test]
        public async Task Rtf_ASubreportInTheBody_PrintsWhereItStands()
        {
            string rtf = await Rtf(Main(Text("Above", "ABOVE", "0pt") + Subreport("RED") + Text("Below", "BELOW", "80pt")));

            AssertInOrder(rtf, "ABOVE", "PEOPLE OF RED", "TITLE-1", "TITLE-2", "ANN", "BOB", "CAT", "BELOW");
            Assert.Multiple(() =>
            {
                Assert.That(rtf, Does.Not.Contain("DAN"), "its parameter was not applied");
                Assert.That(rtf, Does.Not.Contain("SUB-PAGE-HEADER"));
                Assert.That(Count(rtf, "SHOWN"), Is.EqualTo(2), "a hidden textbox printed");
                Assert.That(Count(rtf, @"\\cell(?![a-z])"), Is.EqualTo(6), "a hidden textbox's cell is still a cell");
            });
        }

        [Test]
        public async Task Rtf_ItemsThatStandFree_DoNotRunTogether()
        {
            string rtf = await Rtf(Main(Text("Above", "ABOVE", "0pt") + Subreport("RED")));

            Assert.That(rtf, Does.Match(@"ABOVE\}\\par \{[^}]*PEOPLE OF RED\}\\par \{[^}]*TITLE-1\}\\tab \{[^}]*TITLE-2\}"));
        }

        [Test]
        public async Task Rtf_ASubreportInATablesCell_IsANestedTable()
        {
            string rtf = await Rtf(TeamTable());

            AssertInOrder(rtf, "TEAM RED", "PEOPLE OF RED", "ANN", "BOB", "CAT", "BESIDE RED", "TEAM BLUE", "PEOPLE OF BLUE", "DAN", "BESIDE BLUE");
            Assert.Multiple(() =>
            {
                Assert.That(Count(rtf, @"\\nestrow"), Is.EqualTo(4), "a nested row for each person");
                Assert.That(Count(rtf, @"\\nestcell"), Is.EqualTo(8));
                Assert.That(Count(rtf, @"\\itap2"), Is.EqualTo(4));
                Assert.That(Count(rtf, @"\\row(?![a-z])"), Is.EqualTo(2), "a row for each team");
                Assert.That(Count(rtf, @"\\cell(?![a-z])"), Is.EqualTo(4), "the rectangle and the textbox beside it are a cell each");
                Assert.That(Count(rtf, @"(?<!\\)\{"), Is.EqualTo(Count(rtf, @"(?<!\\)\}")), "unbalanced groups");
            });
        }

        [Test]
        public async Task Rtf_ARowHoldingARectangle_HasACellForIt()
        {
            string rtf = await Rtf(TeamTable(Hidden));

            Assert.That(rtf, Does.Match(@"TEAM RED\}\\cell\{[^}]*BESIDE RED\}\\cell\\row"));
        }

        [Test]
        public async Task Word_ASubreportInTheBody_PrintsWhereItStands()
        {
            // its last item is a table, and so is the first thing after the second one
            var body = await Word(Main(Text("Above", "ABOVE", "0pt") + Subreport("RED") + Text("Below", "BELOW", "80pt")
                + Subreport("BLUE", "100pt").Replace("Name=\"Sub\"", "Name=\"Sub2\"")
                + """
                <Table Name="Last"><DataSetName>Teams</DataSetName><Top>160pt</Top><Left>0pt</Left>
                  <TableColumns><TableColumn><Width>100pt</Width></TableColumn></TableColumns>
                  <Details><TableRows><TableRow><Height>12pt</Height><TableCells>
                    <TableCell><ReportItems><Textbox Name="L"><Value>="LAST " &amp; Fields!Team.Value</Value></Textbox></ReportItems></TableCell>
                  </TableCells></TableRow></TableRows></Details>
                </Table>
                """));

            Assert.That(Texts(body), Is.EqualTo(new[]
            {
                "ABOVE", "PEOPLE OF RED", "TITLE-1", "TITLE-2", "ANN", "SHOWN", "BOB", "CAT", "SHOWN",
                "BELOW", "PEOPLE OF BLUE", "TITLE-1", "TITLE-2", "DAN", "SHOWN", "LAST RED", "LAST BLUE"
            }));
            Assert.That(body.Elements(W + "tbl").Select(t => t.Elements(W + "tr").Count()), Is.EqualTo(new[] { 3, 1, 2 }));
        }

        [Test]
        public async Task Word_ASubreportInATablesCell_IsANestedTable()
        {
            var body = await Word(TeamTable());

            var rows = body.Elements(W + "tbl").Single().Elements(W + "tr").Select(r => r.Elements(W + "tc").ToList()).ToList();
            Assert.That(rows.Select(cells => cells.Count), Is.EqualTo(new[] { 2, 2 }), "a row for each team, its two cells");
            Assert.Multiple(() =>
            {
                Assert.That(Texts(rows[0][0]), Is.EqualTo(new[] { "TEAM RED", "PEOPLE OF RED", "TITLE-1", "TITLE-2", "ANN", "SHOWN", "BOB", "CAT", "SHOWN" }));
                Assert.That(Texts(rows[0][1]), Is.EqualTo(new[] { "BESIDE RED" }));
                Assert.That(Texts(rows[1][0]), Is.EqualTo(new[] { "TEAM BLUE", "PEOPLE OF BLUE", "TITLE-1", "TITLE-2", "DAN", "SHOWN" }));
                Assert.That(Texts(rows[1][1]), Is.EqualTo(new[] { "BESIDE BLUE" }));
                Assert.That(rows.Select(cells => cells[0].Elements(W + "tbl").Single().Elements(W + "tr").Count()), Is.EqualTo(new[] { 3, 1 }),
                    "a nested row for each person");
            });
        }

        // The paragraph Word needs after the nested table is not a blank line in every row
        [Test]
        public async Task Word_ACellEndingWithASubreportsTable_HasNoBlankLineBelowIt()
        {
            var body = await Word(TeamTable());

            var nestedTables = body.Descendants(W + "tc").Elements(W + "tbl").ToList();
            Assert.That(nestedTables, Has.Count.EqualTo(2));
            foreach (var nested in nestedTables)
            {
                var spacing = nested.ElementsAfterSelf().Single().Element(W + "pPr")?.Element(W + "spacing");
                Assert.That(spacing?.Attribute(W + "lineRule")?.Value, Is.EqualTo("exact"));
                Assert.That((int)spacing.Attribute(W + "line"), Is.LessThanOrEqualTo(20), "twips");
            }
        }

        [Test]
        public async Task Word_ASubreportInAHiddenRow_IsLeftOutWithIt()
        {
            var body = await Word(TeamTable(rowVisibility: "<Visibility><Hidden>=Fields!Team.Value = \"BLUE\"</Hidden></Visibility>"));

            Assert.That(Texts(body), Is.EqualTo(new[]
                { "TEAM RED", "PEOPLE OF RED", "TITLE-1", "TITLE-2", "ANN", "SHOWN", "BOB", "CAT", "SHOWN", "BESIDE RED" }));
        }

        [TestCase(OutputPresentationType.Excel2007)]
        [TestCase(OutputPresentationType.Excel2007DataOnly)]
        public async Task Excel_ASubreportInTheBody_PrintsWhereItStands(OutputPresentationType type)
        {
            var cells = await Sheet(Main(Text("Above", "ABOVE", "0pt") + Subreport("RED") + Text("Below", "BELOW", "80pt")), type);

            // Three rows of people are longer than the subreport's box: what is below it moves down
            Assert.That(cells.Select(c => c.Text), Is.EqualTo(new[]
                { "ABOVE", "PEOPLE OF RED", "TITLE-1", "TITLE-2", "ANN", "SHOWN", "BOB", "CAT", "SHOWN", "BELOW" }));
            var row = cells.Where(c => c.Text != "SHOWN").ToDictionary(c => c.Text, c => c.Row);
            Assert.Multiple(() =>
            {
                Assert.That(row["TITLE-1"], Is.EqualTo(row["TITLE-2"]));
                Assert.That(new[] { row["ANN"], row["BOB"], row["CAT"], row["BELOW"] }, Is.Unique);
            });
        }

        [TestCase(OutputPresentationType.Excel2007)]
        [TestCase(OutputPresentationType.Excel2007DataOnly)]
        public async Task Excel_ASubreportInEachDetailRow_IsBelowItsOwnRow(OutputPresentationType type)
        {
            var cells = await Sheet(TeamTable(), type);

            Assert.That(cells.Select(c => c.Text), Is.EqualTo(new[]
            {
                "TEAM RED", "BESIDE RED", "PEOPLE OF RED", "TITLE-1", "TITLE-2", "ANN", "SHOWN", "BOB", "CAT", "SHOWN",
                "TEAM BLUE", "BESIDE BLUE", "PEOPLE OF BLUE", "TITLE-1", "TITLE-2", "DAN", "SHOWN"
            }));
            var row = cells.ToLookup(c => c.Text, c => c.Row);
            Assert.That(row["BESIDE BLUE"].Single(), Is.EqualTo(row["TEAM BLUE"].Single()));
        }

        // Every detail row laid out in a rectangle was put in the same place, and the last one kept.
        [Test]
        public async Task Excel_ARowLaidOutInARectangle_HasRowsOfItsOwn()
        {
            var cells = await Sheet(TeamTable(Hidden), OutputPresentationType.Excel2007);

            Assert.That(cells.Select(c => c.Text), Is.EqualTo(new[] { "TEAM RED", "BESIDE RED", "TEAM BLUE", "BESIDE BLUE" }));
        }

        private static string Box(string name, string value, int top, int left, int width, int height) =>
            $"<Textbox Name=\"{name}\"><Top>{top}pt</Top><Left>{left}pt</Left><Width>{width}pt</Width><Height>{height}pt</Height><Value>{value}</Value></Textbox>";

        // Of two boxes in one place, or one inside the other, only one was in the sheet, though a
        // page prints both; and an empty box over a value took the value's place.
        [TestCase(0, 50, 100, 12, "UNDER", "UNDER OVER", TestName = "Excel_TwoBoxesInOnePlace_AreBothInItsCell")]
        [TestCase(20, 70, 60, 12, "UNDER", "UNDER|OVER", TestName = "Excel_ABoxInsideAnother_IsInTheSheetToo")]
        [TestCase(20, 70, 60, 12, "", "OVER", TestName = "Excel_ABoxInsideAnEmptyOne_IsInTheSheet")]
        [TestCase(0, 51, 60, 12, "", "OVER", TestName = "Excel_ABoxAtTheCornerOfAnEmptyOne_IsInTheSheet")]
        [TestCase(20, 0, 100, 40, "UNDER", "UNDER|OVER", TestName = "Excel_BoxesThatOverlap_AreMergedApart")]
        public async Task Excel_BoxesOverEachOther(int top, int left, int width, int height, string under, string expected)
        {
            foreach (bool overFirst in new[] { false, true })
            {
                string a = Box("Under", under, 0, 50, 100, 60), b = Box("Over", "OVER", top, left, width, height);
                // boxes at the edges, for columns and rows to merge across
                string edges = Box("E1", "E1", 90, 30, 40, 12) + Box("E2", "E2", 104, 80, 40, 12) + Box("E3", "E3", 40, 260, 40, 12);
                var cells = await Sheet(Main((overFirst ? b + a : a + b) + edges), OutputPresentationType.Excel2007);

                var texts = cells.Select(c => c.Text).Where(t => !t.StartsWith('E')).SelectMany(t => t.Split(' '));
                Assert.That(texts, Is.EquivalentTo(expected.Split(' ', '|')), overFirst ? "over first" : "under first");
            }
        }

        [TestCase(OutputPresentationType.RTF)]
        [TestCase(OutputPresentationType.Word)]
        [TestCase(OutputPresentationType.Excel2007)]
        [TestCase(OutputPresentationType.Excel2007DataOnly)]
        public async Task AHiddenSubreport_IsLeftOut(OutputPresentationType type)
        {
            string rdl = Main(Text("Above", "ABOVE", "0pt") + Subreport("RED", visibility: Hidden)
                + $"<Rectangle Name=\"Box\"><Top>80pt</Top><Left>0pt</Left><Width>300pt</Width><Height>80pt</Height>{Hidden}<ReportItems>"
                + Subreport("BLUE").Replace("Name=\"Sub\"", "Name=\"Sub2\"") + "</ReportItems></Rectangle>");
            string output = type switch
            {
                OutputPresentationType.RTF => await Rtf(rdl),
                OutputPresentationType.Word => string.Join("|", Texts(await Word(rdl))),
                _ => string.Join("|", (await Sheet(rdl, type)).Select(c => c.Text))
            };

            Assert.That(output, Does.Contain("ABOVE"));
            Assert.That(output, Does.Not.Contain("PEOPLE OF"));
        }

        // As Crystal Reports has it: a CSV line is a record of the main report
        [Test]
        public async Task Csv_LeavesASubreportOut()
        {
            string csv = File.ReadAllText(await Render(TeamTable(), OutputPresentationType.CSV));

            Assert.That(csv, Is.EqualTo("\"TEAM RED\",\"BESIDE RED\"\n\"TEAM BLUE\",\"BESIDE BLUE\"\n"));
        }
    }
}
