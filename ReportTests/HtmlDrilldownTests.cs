#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The drill-down of table groups in HTML (Visibility/ToggleItem): a row in a group that starts
    /// collapsed is hidden when the page opens, whatever section of the group it is in, and names each
    /// toggle around it, so that a click shows it only once all of them are open.
    /// </summary>
    [TestFixture(OutputPresentationType.HTML)]
    [TestFixture(OutputPresentationType.ASPHTML)]
    public class HtmlDrilldownTests
    {
        private readonly OutputPresentationType _type;

        public HtmlDrilldownTests(OutputPresentationType type) => _type = type;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Hides(string hidden, string toggle) =>
            $"<Visibility><Hidden>{hidden}</Hidden>{(toggle == null ? "" : $"<ToggleItem>{toggle}</ToggleItem>")}</Visibility>";

        private static string Report(string ns, string item) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/{ns}/01/reportdefinition"">
  <Width>400pt</Width>
  <PageHeight>800pt</PageHeight><PageWidth>500pt</PageWidth>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""O""><DataField>O</DataField></Field>
      <Field Name=""G""><DataField>G</DataField></Field>
      <Field Name=""V""><DataField>V</DataField></Field>
      <Field Name=""Off""><DataField>Off</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""P""><DataField>P</DataField></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>300pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";

        private static string Box(string name, string value) => $@"<Textbox Name=""{name}""><Value>{value}</Value></Textbox>";

        // A table grouped on O and, within it, on G, each with a header and a footer row. The headers'
        // textboxes, OuterTog and InnerTog, are the toggles, as is TableTog in the table's own header.
        // Or (recursive) grouped on V alone, each value within the one that P names.
        private static string Table(string inner = "", string details = "", string outer = "", bool recursive = false)
        {
            static string Rows(string name, string value) =>
                $@"<TableRows><TableRow><Height>14pt</Height><TableCells><TableCell><ReportItems>{Box(name, value)}</ReportItems></TableCell></TableCells></TableRow></TableRows>";
            static string Group(string name, string field, string visibility, string parent = "", string sorting = "") => $@"<TableGroup>
                <Grouping Name=""{name}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions>{parent}</Grouping>{sorting}
                <Header>{Rows(name + "Tog", $"=\"HEAD \" &amp; Fields!{field}.Value")}</Header>
                <Footer>{Rows(name + "Foot", $"=\"FOOT \" &amp; Fields!{field}.Value")}</Footer>
                {visibility}
              </TableGroup>";
            string groups = recursive
                ? Group("Outer", "V", outer, "<Parent>=Fields!P.Value</Parent>", "<Sorting><SortBy><SortExpression>=Fields!P.Value</SortExpression></SortBy></Sorting>")
                : Group("Outer", "O", outer) + Group("Inner", "G", inner);
            return Report("2005", $@"<Table Name=""T"">
              <DataSetName>Data</DataSetName>
              <Top>20pt</Top>
              <TableColumns><TableColumn><Width>300pt</Width></TableColumn></TableColumns>
              <Header>{Rows("TableTog", "TITLE")}</Header>
              <TableGroups>{groups}</TableGroups>
              <Details>{Rows("Line", "=Fields!V.Value")}{details}</Details>
              <Footer>{Rows("Total", "TOTAL")}</Footer>
            </Table>");
        }

        // The same groups in a 2008 Tablix.
        private static string Tablix(string inner)
        {
            static string Row(string name, string value) =>
                $@"<TablixRow><Height>14pt</Height><TablixCells><TablixCell><CellContents>{Box(name, value)}</CellContents></TablixCell></TablixCells></TablixRow>";
            static string Member(string name, string field, string visibility, string members) => $@"<TablixMember>
                <Group Name=""{name}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions></Group>
                {visibility}<TablixMembers>{members}</TablixMembers></TablixMember>";
            string details = "<TablixMember><Group Name=\"Details\" /></TablixMember>";
            string groups = Member("Outer", "O", "", $"<TablixMember />{Member("Inner", "G", inner, $"<TablixMember />{details}<TablixMember />")}<TablixMember />");
            return Report("2008", $@"<Tablix Name=""T"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>300pt</Width></TablixColumn></TablixColumns>
                <TablixRows>{Row("TableTog", "TITLE")}{Row("OuterTog", "=\"HEAD \" &amp; Fields!O.Value")}{Row("InnerTog", "=\"HEAD \" &amp; Fields!G.Value")}
                  {Row("Line", "=Fields!V.Value")}
                  {Row("InnerFoot", "=\"FOOT \" &amp; Fields!G.Value")}{Row("OuterFoot", "=\"FOOT \" &amp; Fields!O.Value")}{Row("Total", "TOTAL")}</TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember />{groups}<TablixMember /></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName>
              <Height>98pt</Height><Width>300pt</Width>
            </Tablix>");
        }

        // A row of the page: its text, whether it is hidden as the page opens, the toggles around it
        // (outermost first, - for one that is closed and + for one that is open), and for a toggle, the
        // name of the instance that a click on it opens or closes, and its picture.
        private sealed record HtmlRow(string Text, bool Hidden, string Toggles, string Click, string Picture);

        private async Task<HtmlRow[]> Rows(string rdl, bool nativeTablix = true) => Parse((await Render(rdl, nativeTablix)).Html);

        private static HtmlRow[] Parse(string html) =>
            Regex.Matches(html, @"<tr(?<attributes>[^>]*)>(?<cells>((?!<tr).)*?)</tr>", RegexOptions.Singleline).Select(m =>
            {
                string attributes = m.Groups["attributes"].Value, cells = m.Groups["cells"].Value;
                static string Find(string text, string pattern) => Regex.Match(text, pattern) is { Success: true } f ? f.Groups[1].Value : null;
                return new HtmlRow(Regex.Replace(cells, "<[^>]*>", "").Trim(), attributes.Contains("display:none"),
                    Find(attributes, "data-toggles='([^']*)'"), Find(cells, @"hideShow\(this, '([^']*)'\)"), Find(cells, "src=\"([a-z]+).gif\""));
            }).ToArray();

        private async Task<(string Html, string Script)> Render(string rdl, bool nativeTablix = true)
        {
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = nativeTablix }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var table = new DataTable();
            foreach (string c in new[] { "O", "G", "V", "P" })
                table.Columns.Add(c, typeof(string));
            table.Columns.Add("Off", typeof(int));
            foreach (var (o, g, v, off, p) in new[] { ("a", "a1", "RED", 1, null), ("a", "a1", "PINK", 0, "RED"), ("a", "a2", "BLUE", 0, "RED"), ("b", "b1", "GREEN", 1, "RED") })
                table.Rows.Add(o, g, v, p, off);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);

            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, _type);
            string html = sg.GetText();
            // HTML holds its script; ASPHTML leaves it to the page the report is put in.
            return (html, _type == OutputPresentationType.HTML ? html : report.JavaScript);
        }

        // Everything on the page that a click opens or closes something with, in a table or not: its text,
        // the instance it is, and its picture.
        private static string[] Clickable(string html) =>
            Regex.Matches(html, @"hideShow\(this, '(?<id>[^']*)'\)[^>]*><img class='toggle' src=""(?<picture>[a-z]+)\.gif""[^>]*/>(?<text>[^<]*)")
                .Select(m => $"{m.Groups["text"].Value} {m.Groups["id"].Value} {m.Groups["picture"].Value}").ToArray();

        private static string[] Shown(IEnumerable<HtmlRow> rows) => rows.Where(r => !r.Hidden).Select(r => r.Text).ToArray();

        private static string Toggles(IEnumerable<HtmlRow> rows, string text) => rows.Single(r => r.Text == text).Toggles;

        private static readonly string[] Outer = { "TITLE", "HEAD a", "FOOT a", "HEAD b", "FOOT b", "TOTAL" };

        // The records have no Visibility of their own, nor do they need one.
        [Test]
        public async Task InAGroupThatStartsCollapsed_EveryRowIsHidden_AndOpensWithItsToggle()
        {
            HtmlRow[] rows = await Rows(Table(inner: Hides("true", "OuterTog")));

            Assert.That(Shown(rows), Is.EqualTo(Outer));
            foreach (string text in new[] { "HEAD a1", "RED", "PINK", "FOOT a1", "HEAD a2", "BLUE", "FOOT a2" })
                Assert.That(Toggles(rows, text), Is.EqualTo("-OuterTog_1"), text);
            foreach (string text in new[] { "HEAD b1", "GREEN", "FOOT b1" })
                Assert.That(Toggles(rows, text), Is.EqualTo("-OuterTog_2"), text);
            foreach (string text in Outer)
                Assert.That(Toggles(rows, text), Is.Null, text);
            Assert.That(rows.Where(r => r.Click != null).Select(r => $"{r.Text} {r.Click} {r.Picture}"),
                Is.EqualTo(new[] { "HEAD a OuterTog_1 plus", "HEAD b OuterTog_2 plus" }));
        }

        [Test]
        public async Task InTwoLevels_ARowNamesTheTogglesOfBoth()
        {
            HtmlRow[] rows = await Rows(Table(inner: Hides("true", "OuterTog"), details: Hides("true", "InnerTog")));

            Assert.That(Shown(rows), Is.EqualTo(Outer));
            Assert.That(Toggles(rows, "HEAD a1"), Is.EqualTo("-OuterTog_1"));
            Assert.That(Toggles(rows, "RED"), Is.EqualTo("-OuterTog_1|-InnerTog_1"));
            Assert.That(Toggles(rows, "PINK"), Is.EqualTo("-OuterTog_1|-InnerTog_1"));
            Assert.That(Toggles(rows, "FOOT a1"), Is.EqualTo("-OuterTog_1"));
            Assert.That(Toggles(rows, "BLUE"), Is.EqualTo("-OuterTog_1|-InnerTog_2"));
            Assert.That(Toggles(rows, "GREEN"), Is.EqualTo("-OuterTog_2|-InnerTog_3"));
            Assert.That(rows.Where(r => r.Click != null).Select(r => $"{r.Text} {r.Click} {r.Picture}"), Is.EqualTo(new[]
            {
                "HEAD a OuterTog_1 plus", "HEAD a1 InnerTog_1 plus", "HEAD a2 InnerTog_2 plus", "HEAD b OuterTog_2 plus", "HEAD b1 InnerTog_3 plus",
            }));
        }

        // Closed around open: the records are hidden by the outer level alone, and show when it opens.
        [Test]
        public async Task InAnOpenGroupInsideAClosedOne_ARowIsHidden()
        {
            HtmlRow[] rows = await Rows(Table(inner: Hides("true", "OuterTog"), details: Hides("false", "InnerTog")));

            Assert.That(Shown(rows), Is.EqualTo(Outer));
            Assert.That(Toggles(rows, "RED"), Is.EqualTo("-OuterTog_1|+InnerTog_1"));
            Assert.That(rows.Single(r => r.Text == "HEAD a1").Picture, Is.EqualTo("minus"));
        }

        // What starts open shows, with the picture that says so, and has its toggle to close it.
        [Test]
        public async Task AGroupThatStartsOpen_ShowsAndCanBeClosed()
        {
            HtmlRow[] rows = await Rows(Table(inner: Hides("false", "OuterTog")));

            Assert.That(rows.Where(r => r.Hidden), Is.Empty);
            Assert.That(Toggles(rows, "RED"), Is.EqualTo("+OuterTog_1"));
            Assert.That(rows.Single(r => r.Text == "HEAD a").Picture, Is.EqualTo("minus"));
        }

        // Each instance starts as its own first record says, with its records and its footer.
        [Test]
        public async Task EachInstanceStartsAsItsHiddenSays()
        {
            HtmlRow[] rows = await Rows(Table(inner: Hides("=Fields!Off.Value = 1", "OuterTog")));

            Assert.That(rows.Where(r => r.Hidden).Select(r => r.Text),
                Is.EqualTo(new[] { "HEAD a1", "RED", "PINK", "FOOT a1", "HEAD b1", "GREEN", "FOOT b1" }));
            Assert.That(Toggles(rows, "PINK"), Is.EqualTo("-OuterTog_1"));
            Assert.That(Toggles(rows, "BLUE"), Is.EqualTo("+OuterTog_1"));
        }

        // A textbox of the table's header can toggle a group, and be clicked to.
        [Test]
        public async Task AToggleInTheTablesHeader_OpensEveryInstance()
        {
            HtmlRow[] rows = await Rows(Table(outer: Hides("true", "TableTog")));

            Assert.That(Shown(rows), Is.EqualTo(new[] { "TITLE", "TOTAL" }));
            Assert.That(rows.Where(r => r.Hidden).Select(r => r.Toggles), Is.All.EqualTo("-TableTog_1"));
            Assert.That(rows[0].Click, Is.EqualTo("TableTog_1"));
        }

        // With a ToggleItem that is not in the report there is nothing to open the group with.
        [Test]
        public async Task WithoutTheToggle_AHiddenGroupStaysHidden([Values] bool toggledRecords)
        {
            HtmlRow[] rows = await Rows(Table(inner: Hides("true", "Missing"), details: toggledRecords ? Hides("true", "InnerTog") : ""));

            Assert.That(Shown(rows), Is.EqualTo(Outer));
            Assert.That(rows.Select(r => r.Toggles), Is.All.Null);
        }

        // A recursive group is not hidden with what is in it, in pages either.
        [Test]
        public async Task InARecursiveGroup_TheRecordsAreWrittenAsBefore()
        {
            HtmlRow[] rows = await Rows(Table(outer: Hides("true", "TableTog"), recursive: true));

            Assert.That(Shown(rows), Is.SupersetOf(new[] { "RED", "PINK", "BLUE", "GREEN" }));
        }

        // Where the engine runs the Tablix itself and where it is rewritten into a table.
        [Test]
        public async Task InATablix_TheRowsOfACollapsedGroupAreHidden([Values] bool nativeTablix)
        {
            HtmlRow[] rows = await Rows(Tablix(Hides("true", "OuterTog")), nativeTablix);

            Assert.That(Shown(rows), Is.EqualTo(Outer));
            Assert.That(Toggles(rows, "RED"), Is.EqualTo("-OuterTog_1"));
            Assert.That(Toggles(rows, "FOOT b1"), Is.EqualTo("-OuterTog_2"));
        }

        private static string Toggle(string name, string top = "0pt") =>
            $@"<Textbox Name=""{name}""><Top>{top}</Top><Height>14pt</Height><Width>100pt</Width><Value>SHOW</Value></Textbox>";

        private static string InRectangle(string item, string name = "R") =>
            $@"<Rectangle Name=""{name}""><Height>16pt</Height><Width>200pt</Width><ReportItems>{item}</ReportItems></Rectangle>";

        // The report with items above the table (or below, by their Top).
        private static string With(string item, string table) => table.Replace("<Table Name", item + "<Table Name");

        private static readonly string[] Records = { "RED", "PINK", "BLUE", "GREEN" };

        // A textbox of the body, by itself or in a rectangle: written before the table, or after it.
        [Test]
        public async Task AToggleOutsideTheTable_OpensAndCloses(
            [Values("above", "below", "in a rectangle above", "in a rectangle below")] string place, [Values] bool collapsed)
        {
            string top = place.EndsWith("above") ? "0pt" : "200pt";
            string item = place.Contains("rectangle") ? InRectangle(Toggle("BodyTog")).Replace("<Height>16pt", $"<Top>{top}</Top><Height>16pt") : Toggle("BodyTog", top);

            var (html, script) = await Render(With(item, Table(outer: Hides(collapsed ? "true" : "false", "BodyTog"))));

            HtmlRow[] rows = Parse(html);
            Assert.That(Clickable(html), Is.EqualTo(new[] { "SHOW BodyTog_1 " + (collapsed ? "plus" : "minus") }));
            Assert.That(rows.Where(r => r.Hidden).Select(r => r.Text), Is.EqualTo(collapsed ? rows.Select(r => r.Text).Except(new[] { "TITLE", "TOTAL" }) : new string[0]));
            Assert.That(rows.Where(r => r.Toggles != null).Select(r => r.Text), Is.EqualTo(rows.Select(r => r.Text).Except(new[] { "TITLE", "TOTAL" })));
            Assert.That(rows.Select(r => r.Toggles).Where(t => t != null), Is.All.EqualTo((collapsed ? "-" : "+") + "BodyTog_1"));
            Assert.That(script, Does.Contain("function hideShow(node, id)"));
        }

        // Where the table is a Tablix, run as one or rewritten into a table.
        [Test]
        public async Task AToggleOutsideATablix_OpensAndCloses([Values] bool nativeTablix, [Values] bool collapsed)
        {
            string rdl = Tablix(inner: Hides(collapsed ? "true" : "false", "BodyTog")).Replace("<Tablix Name=", Toggle("BodyTog") + "<Tablix Name=");
            string html = (await Render(rdl.Replace("<Height>98pt", "<Top>20pt</Top><Height>98pt"), nativeTablix)).Html;

            HtmlRow[] rows = Parse(html);
            string picture = collapsed ? "plus" : "minus", sign = collapsed ? "-" : "+";
            Assert.That(Clickable(html), Is.EqualTo(new[] { "SHOW BodyTog_1 " + picture }));
            Assert.That(rows.Where(r => Records.Contains(r.Text)).Select(r => $"{r.Hidden} {r.Toggles}"), Is.All.EqualTo($"{collapsed} {sign}BodyTog_1"));
        }

        // In a cell of the group around it, but within a rectangle: each instance has its own.
        [Test]
        public async Task AToggleInARectangleInACell_OpensItsOwnInstance([Values] bool collapsed)
        {
            string table = Table(inner: Hides(collapsed ? "true" : "false", "OuterTog"));
            string html = (await Render(Regex.Replace(table, @"<Textbox Name=""OuterTog"">.*?</Textbox>", m => InRectangle(m.Value), RegexOptions.Singleline))).Html;

            HtmlRow[] rows = Parse(html);
            string picture = collapsed ? "plus" : "minus", sign = collapsed ? "-" : "+";
            Assert.That(Clickable(html), Is.EqualTo(new[] { "HEAD a OuterTog_1 " + picture, "HEAD b OuterTog_2 " + picture }));
            Assert.That(rows.Single(r => r.Text == "RED").Hidden, Is.EqualTo(collapsed));
            Assert.That(Toggles(rows, "RED"), Is.EqualTo(sign + "OuterTog_1"));
            Assert.That(Toggles(rows, "GREEN"), Is.EqualTo(sign + "OuterTog_2"));
        }

        // A list has the toggle and the table in each entry, the toggle first or last.
        [Test]
        public async Task AToggleInAListAroundTheTable_OpensTheTableOfItsEntry([Values("0pt", "200pt")] string top, [Values] bool collapsed)
        {
            string rdl = With(Toggle("ListTog", top), Table(outer: Hides(collapsed ? "true" : "false", "ListTog")));
            rdl = Regex.Replace(rdl, @"(?<=<Body>.*<ReportItems>)<Textbox Name=""ListTog"".*</Table>", m => $@"<List Name=""L"">
                <DataSetName>Data</DataSetName><Height>230pt</Height><Width>300pt</Width>
                <Grouping Name=""Entry""><GroupExpressions><GroupExpression>=Fields!O.Value</GroupExpression></GroupExpressions></Grouping>
                <ReportItems>{m.Value}</ReportItems></List>", RegexOptions.Singleline);

            string html = (await Render(rdl)).Html;

            HtmlRow[] rows = Parse(html);
            string picture = collapsed ? "plus" : "minus", sign = collapsed ? "-" : "+";
            Assert.That(Clickable(html), Is.EqualTo(new[] { "SHOW ListTog_1 " + picture, "SHOW ListTog_2 " + picture }));
            Assert.That(rows.Where(r => Records.Contains(r.Text)).Select(r => $"{r.Text} {r.Hidden} {r.Toggles}"), Is.EqualTo(new[]
            {
                $"RED {collapsed} {sign}ListTog_1", $"PINK {collapsed} {sign}ListTog_1", $"BLUE {collapsed} {sign}ListTog_1", $"GREEN {collapsed} {sign}ListTog_2",
            }));
        }

        // The footers come after what they toggle.
        [Test]
        public async Task AToggleInAFooter_OpensWhatIsAboveIt([Values] bool collapsed)
        {
            string html = (await Render(Table(inner: Hides(collapsed ? "true" : "false", "OuterFoot"), outer: Hides(collapsed ? "true" : "false", "Total")))).Html;

            HtmlRow[] rows = Parse(html);
            string picture = collapsed ? "plus" : "minus", sign = collapsed ? "-" : "+";
            Assert.That(Clickable(html), Is.EqualTo(new[] { "FOOT a OuterFoot_1 " + picture, "FOOT b OuterFoot_2 " + picture, "TOTAL Total_1 " + picture }));
            Assert.That(Shown(rows), Is.EqualTo(collapsed ? new[] { "TITLE", "TOTAL" } : rows.Select(r => r.Text)));
            Assert.That(Toggles(rows, "BLUE"), Is.EqualTo($"{sign}Total_1|{sign}OuterFoot_1"));
            Assert.That(Toggles(rows, "GREEN"), Is.EqualTo($"{sign}Total_1|{sign}OuterFoot_2"));
        }

        // A table in each cell of a matrix, toggled by the heading of its row, or by the corner.
        [Test]
        public async Task AToggleInAMatrixHeading_OpensTheTablesInItsRows([Values("RowTog", "CornerTog")] string toggle, [Values] bool collapsed)
        {
            string html = (await Render(InMatrix(Table(outer: Hides(collapsed ? "true" : "false", toggle))))).Html;

            HtmlRow[] rows = Parse(html);
            string picture = collapsed ? "plus" : "minus", sign = collapsed ? "-" : "+";
            string first = toggle + "_1", second = toggle == "RowTog" ? "RowTog_2" : first;
            Assert.That(Clickable(html), Is.EqualTo(new[] { first, second }.Distinct().Select(id => $"SHOW {id} {picture}")));
            Assert.That(rows.Where(r => Records.Contains(r.Text)).Select(r => $"{r.Text} {r.Hidden} {r.Toggles}"), Is.EqualTo(new[]
            {
                $"RED {collapsed} {sign}{first}", $"PINK {collapsed} {sign}{first}", $"BLUE {collapsed} {sign}{first}", $"GREEN {collapsed} {sign}{second}",
            }));
        }

        private static string InMatrix(string table)
        {
            static string Heading(string name) => $"<ReportItems>{Box(name, "SHOW")}</ReportItems>";
            static string Grouped(string name, string value) => $@"<Grouping Name=""{name}""><GroupExpressions><GroupExpression>{value}</GroupExpression></GroupExpressions></Grouping>";
            return Regex.Replace(table, "<Table Name.*</Table>", m => $@"<Matrix Name=""M"">
                <DataSetName>Data</DataSetName>
                <Corner>{Heading("CornerTog")}</Corner>
                <ColumnGroupings><ColumnGrouping><Height>14pt</Height><DynamicColumns>{Grouped("MC", "=1")}{Heading("ColumnTog")}</DynamicColumns></ColumnGrouping></ColumnGroupings>
                <RowGroupings><RowGrouping><Width>60pt</Width><DynamicRows>{Grouped("MR", "=Fields!O.Value")}{Heading("RowTog")}</DynamicRows></RowGrouping></RowGroupings>
                <MatrixColumns><MatrixColumn><Width>300pt</Width></MatrixColumn></MatrixColumns>
                <MatrixRows><MatrixRow><Height>98pt</Height><MatrixCells><MatrixCell><ReportItems>{m.Value}</ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows>
              </Matrix>", RegexOptions.Singleline);
        }

        // Where a click could not be told which instance it is for, or there is nothing to click, a collapsed
        // group (or the records, when they have the toggle) is shown: there would be no way to it.
        [Test]
        public async Task WhereTheToggleCannotOpenThem_TheRecordsAreShown(
            [Values("another list", "another table", "the page header", "the page footer", "a matrix column heading",
                "a matrix subtotal", "a matrix static row", "the records themselves", "a list that leaves out duplicates")] string place, [Values] bool toggledRecords)
        {
            string Toggled(string name) => toggledRecords ? Table(details: Hides("true", name)) : Table(outer: Hides("true", name));
            string table = Toggled("Tog");
            string grouped = "<Grouping Name=\"LG\"><GroupExpressions><GroupExpression>=Fields!O.Value</GroupExpression></GroupExpressions></Grouping>";
            string rdl = place switch
            {
                "another list" => With($@"<List Name=""L""><DataSetName>Data</DataSetName><Height>16pt</Height><Width>300pt</Width>{grouped}<ReportItems>{Toggle("Tog")}</ReportItems></List>", table),
                "another table" => With(@"<Table Name=""T2""><DataSetName>Data</DataSetName><TableColumns><TableColumn><Width>300pt</Width></TableColumn></TableColumns><Header><TableRows><TableRow><Height>14pt</Height>"
                    + $"<TableCells><TableCell><ReportItems>{Box("Tog", "SHOW")}</ReportItems></TableCell></TableCells></TableRow></TableRows></Header></Table>", table),
                "the page header" => table.Replace("<Body>", $"<PageHeader><Height>20pt</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>{Toggle("Tog")}</ReportItems></PageHeader><Body>"),
                "the page footer" => table.Replace("</Body>", $"</Body><PageFooter><Height>20pt</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>{Toggle("Tog")}</ReportItems></PageFooter>"),
                "a matrix column heading" => InMatrix(Toggled("ColumnTog")),
                "a matrix subtotal" => InMatrix(table).Replace("</DynamicRows>", $"<Subtotal><ReportItems>{Box("Tog", "SHOW")}</ReportItems></Subtotal></DynamicRows>"),
                "a matrix static row" => InMatrix(table).Replace("</RowGroupings>", $"<RowGrouping><Width>60pt</Width><StaticRows><StaticRow><ReportItems>{Box("Tog", "SHOW")}</ReportItems></StaticRow></StaticRows></RowGrouping></RowGroupings>"),
                "the records themselves" => Toggled("Line"),
                _ => Regex.Replace(With(Toggle("Tog").Replace("<Value>", "<HideDuplicates>Data</HideDuplicates><Value>"), table), @"(?<=<Body>.*<ReportItems>)<Textbox Name=""Tog"".*</Table>",
                    m => $@"<List Name=""L""><DataSetName>Data</DataSetName><Height>230pt</Height><Width>300pt</Width>{grouped}<ReportItems>{m.Value}</ReportItems></List>", RegexOptions.Singleline),
            };

            HtmlRow[] rows = await Rows(rdl);

            Assert.That(Shown(rows).Intersect(Records), Is.EqualTo(Records));
            Assert.That(rows.Where(r => r.Hidden || r.Toggles != null), Is.Empty);
        }

        [Test]
        public async Task TheScriptIsWritten_OnlyWithAToggle()
        {
            Assert.That((await Render(Table(inner: Hides("true", "OuterTog")))).Script, Does.Contain("function hideShow(node, id)"));

            var (html, script) = await Render(Table());
            Assert.That(script ?? "", Does.Not.Contain("hideShow"));
            Assert.That(html, Does.Not.Contain("data-toggles").And.Not.Contain("display:none"));
        }
    }
}
#endif
