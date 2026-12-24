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
            Regex.Matches(html, @"<tr(?<attributes>[^>]*)>(?<cells>.*?)</tr>", RegexOptions.Singleline).Select(m =>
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
