#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;

namespace ReportTests
{
    /// <summary>
    /// A 2008 Tablix group with expressions that holds nothing but rows prints them once for each of its
    /// instances. A 2005 Table says that with a Grouping on its Details, or with a TableGroup and no
    /// Details, and keeps it when it is saved as a Tablix and read again. Both where the engine runs the
    /// Tablix itself (NativeTablix) and where it is rewritten into a 2005 Table.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class TablixGroupOfRowsTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public TablixGroupOfRowsTests(bool native) => _native = native;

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
      <Field Name=""N""><DataField>N</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";

        private static readonly (string, string, int)[] Colours =
            { ("a", "RED", 1), ("a", "BLUE", 5), ("a", "PINK", 6), ("a", "BLUE", 7), ("b", "GREEN", 3) };

        #region 2005

        private static string Text(string name, string value) => $@"<Textbox Name=""{name}""><Value>{value}</Value></Textbox>";

        private static string Row(string item, string visibility = "") =>
            $"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>{item}</ReportItems></TableCell></TableCells>{visibility}</TableRow>";

        private static string Section(string name, params string[] rows) => $"<{name}><TableRows>{string.Concat(rows)}</TableRows></{name}>";

        private static string GroupedBy(string name, string field, string more = "") =>
            $@"<Grouping Name=""{name}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions>{more}</Grouping>";

        private static string TableGroup(params string[] sections) =>
            $"<TableGroups><TableGroup>{GroupedBy("G", "K")}{string.Concat(sections)}</TableGroup></TableGroups>";

        private static string Table(string sections) => Report(Ns2005, $@"<Table Name=""T"">
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>120pt</Height>
              <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
              {Section("Header", Row(Text("Title", "TITLE")))}{sections}{Section("Footer", Row(Text("Total", "TOTAL")))}
            </Table>");

        private static readonly string Head = Section("Header", Row(Text("Head", "=\"HEAD \" &amp; Fields!K.Value")));
        private static readonly string Foot = Section("Footer", Row(Text("Foot", "=\"FOOT \" &amp; Fields!K.Value &amp; \" \" &amp; Fields!V.Value")));
        private static readonly string Name = Row(Text("Name", "=Fields!V.Value"));
        private const string Note = "=Count(Fields!V.Value) &amp; \" of \" &amp; Count(Fields!V.Value, \"T\") &amp; \", \" &amp; Sum(Fields!N.Value)";
        private const string BlueHides = "<Visibility><Hidden>=Fields!V.Value = \"BLUE\"</Hidden></Visibility>";
        private const string Descending = "<Sorting><SortBy><SortExpression>=Fields!V.Value</SortExpression><Direction>Descending</Direction></SortBy></Sorting>";

        // Two rows for each value of V.
        private static string Details(string grouping = "", string more = "", string rowVisibility = "") =>
            $"<Details>{GroupedBy("ByName", "V", grouping)}{more}<TableRows>{Name}{Row(Text("Note", Note), rowVisibility)}</TableRows></Details>";

        private static XmlDocument SavedAs2008(string rdl)
        {
            var doc = new XmlDocument();
            doc.LoadXml(rdl.Replace(Ns2005, Ns2008));
            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.EqualTo(1));
            return doc;
        }

        #endregion

        #region 2008

        private static string TablixRow(string item) =>
            $"<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>{item}</CellContents></TablixCell></TablixCells></TablixRow>";

        private static string Member(string group, string field, string members, string more = "") =>
            $@"<TablixMember><Group Name=""{group}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions></Group>
               {more}<TablixMembers>{members}</TablixMembers></TablixMember>";

        private static string Tablix(string members, string more, params string[] rows) => Report(Ns2008, $@"<Tablix Name=""T"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
                <TablixRows>{string.Concat(rows.Select(TablixRow))}</TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers>{members}</TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName>{more}
              <Top>0pt</Top><Left>0pt</Left><Height>40pt</Height><Width>200pt</Width>
            </Tablix>");

        private static string Label(string name, string value) =>
            $"<TablixHeader><Size>50pt</Size><CellContents>{Text(name, value)}</CellContents></TablixHeader>";

        #endregion

        private async Task<Report> Load(string rdl, params (string Group, string Name, int Number)[] records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));

            var table = new DataTable();
            table.Columns.Add("K", typeof(string));
            table.Columns.Add("V", typeof(string));
            table.Columns.Add("N", typeof(int));
            foreach (var r in records)
                table.Rows.Add(r.Group, r.Name, r.Number);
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

        private async Task<string[]> Printed(string rdl, params (string, string, int)[] records)
        {
            using var report = await Load(rdl, records);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>()).Select(t => t.Text).ToArray();
        }

        private static IEnumerable<TestCaseData> Tables()
        {
            string repeats = Head.Replace("</TableRows>", "</TableRows><RepeatOnNewPage>true</RepeatOnNewPage>");
            foreach (bool grouped in new[] { false, true })
            {
                string group = grouped ? TableGroup(Head, Foot) : "", where = grouped ? "in a table group" : "alone";
                yield return new TestCaseData(group + Details()).SetArgDisplayNames("grouped details", where);
                yield return new TestCaseData(group + Details(more: Descending)).SetArgDisplayNames("sorted", where);
                yield return new TestCaseData(group + Details(more: BlueHides)).SetArgDisplayNames("details visibility", where);
                yield return new TestCaseData(group + Details(rowVisibility: BlueHides)).SetArgDisplayNames("row visibility", where);
                yield return new TestCaseData(group + Details("<PageBreakAtEnd>true</PageBreakAtEnd>")).SetArgDisplayNames("page break", where);
            }
            yield return new TestCaseData(TableGroup() + Details()).SetArgDisplayNames("grouped details", "in a table group without rows");
            yield return new TestCaseData(TableGroup(repeats, Foot) + Details()).SetArgDisplayNames("grouped details", "under a repeated heading");
            yield return new TestCaseData(TableGroup(Head, Foot)).SetArgDisplayNames("no details", "header and footer");
            yield return new TestCaseData(TableGroup(repeats)).SetArgDisplayNames("no details", "header");
            yield return new TestCaseData(TableGroup(Foot)).SetArgDisplayNames("no details", "footer");
        }

        [TestCaseSource(nameof(Tables))]
        public async Task ATableSavedAsATablix_PrintsAsItDid(string sections)
        {
            string rdl = Table(sections);
            string saved = SavedAs2008(rdl).OuterXml;

            foreach (int count in new[] { 1, 2, 5, 14, 15, 16, 17, 18, 19 })     // the pages break at every place in the rows
            {
                var records = Enumerable.Range(0, count).Select(i => (i < 9 ? "a" : "b", i % 4 == 1 ? "BLUE" : "name " + (i * 7 % 10), i)).ToArray();
                using var before = await Load(rdl, records);
                using var after = await Load(saved, records);

                Assert.That(Region(after), _native ? Is.TypeOf<Tablix>() : Is.TypeOf<Table>());
                Assert.That(await Layout(after), Is.EqualTo(await Layout(before)), $"{count} records");
            }
        }

        // The designer reads a 2008 file as a Table, and writes that back.
        [TestCaseSource(nameof(Tables))]
        public async Task ATablixOpenedInTheDesignerAndSaved_IsAsItWas(string sections)
        {
            var doc = SavedAs2008(Table(sections));
            string saved = doc.OuterXml;

            Assert.That(Rdl2008Exporter.NormalizeForEditing(doc), Is.True);
            var table = (XmlElement)doc.GetElementsByTagName("Table")[0];
            Assert.That(table["Details"]?["Grouping"]?.GetAttribute("Name"), Is.EqualTo(sections.Contains("<Details>") ? "ByName" : null));
            Assert.That(table["Details"]?["Grouping"]?["GroupExpressions"].InnerText, Is.EqualTo(sections.Contains("<Details>") ? "=Fields!V.Value" : null));
            Assert.That(table["Details"]?["Sorting"] != null, Is.EqualTo(sections.Contains(Descending)));
            Assert.That(table["Details"]?["Visibility"] != null, Is.EqualTo(sections.Contains("</Grouping>" + BlueHides)));
            Assert.That(table["TableGroups"]?["TableGroup"]["Header"] != null, Is.EqualTo(sections.Contains("<Header>")));
            Assert.That(table["TableGroups"]?["TableGroup"]["Footer"] != null, Is.EqualTo(sections.Contains("<Footer>")));

            Rdl2008Exporter.ConvertToTablix(doc);
            Assert.That(doc.OuterXml, Is.EqualTo(saved));
            Assert.That(await Printed(doc.OuterXml, Colours), Is.EqualTo(await Printed(Table(sections), Colours)));
        }

        [Test]
        public async Task GroupedDetails_PrintOnceForEachValue([Values] bool grouped)
        {
            string saved = SavedAs2008(Table((grouped ? TableGroup(Head, Foot) : "") + Details())).OuterXml;

            Assert.That(await Printed(saved, Colours), Is.EqualTo(grouped
                ? new[] { "TITLE", "HEAD a", "BLUE", "2 of 5, 12", "PINK", "1 of 5, 6", "RED", "1 of 5, 1", "FOOT a RED",
                    "HEAD b", "GREEN", "1 of 5, 3", "FOOT b GREEN", "TOTAL" }
                : new[] { "TITLE", "BLUE", "2 of 5, 12", "GREEN", "1 of 5, 3", "PINK", "1 of 5, 6", "RED", "1 of 5, 1", "TOTAL" }));
        }

        [Test]
        public async Task GroupedDetailsOfOneRow_KeepTheirGroupingHoweverOftenSaved([Values] bool grouped)
        {
            string rdl = Table((grouped ? TableGroup(Head, Foot) : "") + $"<Details>{GroupedBy("ByName", "V")}<TableRows>{Name}</TableRows></Details>");
            var doc = SavedAs2008(rdl);
            for (int i = 0; i < 3; i++)
            {
                Assert.That(await Printed(doc.OuterXml, Colours), Is.EqualTo(await Printed(rdl, Colours)), $"opened {i} times");
                Rdl2008Exporter.NormalizeForEditing(doc);
                Rdl2008Exporter.ConvertToTablix(doc);
            }
        }

        [TestCase(OutputPresentationType.HTML)]
        [TestCase(OutputPresentationType.RTF)]
        [TestCase(OutputPresentationType.CSV)]
        [TestCase(OutputPresentationType.XML)]
        public async Task TheOtherFormats_AreAsTheyWere(OutputPresentationType type)
        {
            string rdl = Table(TableGroup(Head, Foot) + Details());

            Assert.That(await Output(SavedAs2008(rdl).OuterXml), Is.EqualTo(await Output(rdl)));

            async Task<string> Output(string source)
            {
                using var report = await Load(source, Colours);
                using var sg = new MemoryStreamGen();
                await report.RunRender(sg, type);
                return Regex.Replace(Encoding.UTF8.GetString(((MemoryStream)sg.GetStream()).ToArray()), @"\\creattime[^}]*", "");     // RTF says when it was written
            }
        }

        // The Tablix's own sort orders the records. Were it the sort of the group's instances, an instance
        // whose records do not follow each other in it would print more than once.
        [Test]
        public async Task TheTablixsOwnSort_DoesNotSplitTheInstances()
        {
            string rdl = Tablix(Member("ByName", "V", "<TablixMember /><TablixMember />"),
                "<SortExpressions><SortExpression><Value>=Fields!N.Value</Value></SortExpression></SortExpressions>",
                Text("Name", "=Fields!V.Value"), Text("Count", "=Count(Fields!V.Value)"));

            Assert.That(await Printed(rdl, Colours), Is.EqualTo(new[] { "BLUE", "2", "GREEN", "1", "PINK", "1", "RED", "1" }));
        }

        // Rows that hold a data region are the group's, whose records the region is given: a record's
        // details cannot hold one.
        [Test]
        public async Task ADataRegionInTheRows_HasTheRecordsOfTheInstance()
        {
            string inner = @"<Table Name=""Inner""><Width>200pt</Width><Height>20pt</Height>
                <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>" + Section("Details", Row(Text("Number", "=Fields!N.Value"))) + "</Table>";
            string rdl = Tablix(Member("ByName", "V", "<TablixMember /><TablixMember />"), "", Text("Name", "=Fields!V.Value"), inner);

            Assert.That(await Printed(rdl, Colours), Is.EqualTo(new[] { "BLUE", "5", "7", "GREEN", "3", "PINK", "6", "RED", "1" }));
            using var report = await Load(rdl, Colours);
            Assert.That(Region(report), _native ? Is.TypeOf<TablixPivot>() : Is.TypeOf<Table>());
        }

        // A label that spans the instances inside its group still runs as a pivot: a Table does not lay it
        // out as the Tablix asks. A group that is hidden with all of them does not need to.
        [Test]
        public async Task AnOuterGroupsLabel_KeepsThePivot_AndItsVisibilityDoesNot([Values] bool label)
        {
            string rows = Member("ByName", "V", "<TablixMember /><TablixMember />");
            string rdl = Tablix(Member("G", "K", rows, label ? Label("Group", "=\"group \" &amp; Fields!K.Value")
                : "<Visibility><Hidden>=Fields!K.Value = \"b\"</Hidden></Visibility>"), "",
                Text("Name", "=Fields!V.Value"), Text("Count", "=Count(Fields!V.Value)"));
            var printed = await Printed(rdl, Colours);

            Assert.That(printed.Count(t => t == "BLUE"), Is.EqualTo(1));
            if (_native || !label)
                Assert.That(printed, Is.EqualTo(label
                    ? new[] { "group a", "BLUE", "2", "PINK", "1", "RED", "1", "group b", "GREEN", "1" }
                    : new[] { "BLUE", "2", "PINK", "1", "RED", "1" }));
            using var report = await Load(rdl, Colours);
            Assert.That(Region(report), !_native ? Is.TypeOf<Table>() : label ? Is.TypeOf<TablixPivot>() : Is.TypeOf<Tablix>());
        }
    }
}
#endif
