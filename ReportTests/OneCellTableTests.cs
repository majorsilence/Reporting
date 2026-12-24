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
    /// A table of one column and one detail row, with no header or footer, is one cell once it is saved as
    /// a 2008 Tablix. So is a List, but a List's items are as tall as the List, not the row, and it cannot
    /// hide some of them. The table is read back as a table and a List as a List; and a one-cell Tablix
    /// made elsewhere is read as a List unless it can hide its records. Both where the engine runs the
    /// Tablix itself (NativeTablix) and where it is rewritten into 2005 items.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class OneCellTableTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public OneCellTableTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        // The region starts below a heading, which opens the drill-downs.
        private static string Report(string ns, string region) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width>
  <PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""V""><DataField>V</DataField></Field>
      <Field Name=""N""><DataField>N</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""Off""><DataField>Off</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Textbox Name=""Head""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>20pt</Height><Value>HEAD</Value></Textbox>
    {region}
  </ReportItems></Body>
</Report>";

        private static string Place(int height) => $"<Top>20pt</Top><Left>0pt</Left><Width>200pt</Width><Height>{height}pt</Height>";

        private static string Text(string name, string value, string place = "") => $@"<Textbox Name=""{name}"">{place}<Value>{value}</Value></Textbox>";

        private const string OneText = "<Textbox Name=\"Name\"><Value>=Fields!V.Value</Value></Textbox>";

        // The name, and the number below it.
        private static readonly string Card = $@"<Rectangle Name=""Card""><ReportItems>
            {Text("Name", "=Fields!V.Value", "<Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>10pt</Height>")}
            {Text("Number", "=Fields!N.Value", "<Top>10pt</Top><Left>5pt</Left><Width>100pt</Width><Height>10pt</Height>")}
          </ReportItems></Rectangle>";

        // The name, and below it a table of the group's numbers.
        private static readonly string CardWithTable = Card.Replace(
            Text("Number", "=Fields!N.Value", "<Top>10pt</Top><Left>5pt</Left><Width>100pt</Width><Height>10pt</Height>"),
            $@"<Table Name=""Numbers""><DataSetName>Data</DataSetName><Top>10pt</Top><Left>5pt</Left><Width>100pt</Width><Height>10pt</Height>
                 <TableColumns><TableColumn><Width>100pt</Width></TableColumn></TableColumns>
                 <Details><TableRows><TableRow><Height>10pt</Height><TableCells><TableCell><ReportItems>{Text("Number", "=Fields!N.Value")}</ReportItems></TableCell></TableCells></TableRow></TableRows></Details>
               </Table>");

        private const string Expression = "<GroupExpressions><GroupExpression>=Fields!V.Value</GroupExpression></GroupExpressions>";
        private const string ByName = @"<Grouping Name=""ByName"">" + Expression + "</Grouping>";
        private const string Descending = "<Sorting><SortBy><SortExpression>=Fields!V.Value</SortExpression><Direction>Descending</Direction></SortBy></Sorting>";
        private const string OffHides = "<Visibility><Hidden>=Fields!Off.Value = 1</Hidden></Visibility>";
        private const string TwoHides = "<Visibility><Hidden>=Fields!N.Value = 2</Hidden></Visibility>";
        private const string Hidden = "<Visibility><Hidden>true</Hidden></Visibility>";
        private const string NotHidden = "<Visibility><Hidden>false</Hidden></Visibility>";
        private const string ClosedDrillDown = "<Visibility><Hidden>true</Hidden><ToggleItem>Head</ToggleItem></Visibility>";
        private const string OpenDrillDown = "<Visibility><Hidden>false</Hidden><ToggleItem>Head</ToggleItem></Visibility>";

        // The table says it is taller than its one row, as a designer leaves it.
        private static string Table(string contents, string details, string rowVisibility = "", string columnVisibility = "") => Report(Ns2005, $@"<Table Name=""T"">
              <DataSetName>Data</DataSetName>{Place(60)}
              <TableColumns><TableColumn><Width>200pt</Width>{columnVisibility}</TableColumn></TableColumns>
              <Details><TableRows><TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>{contents}</ReportItems></TableCell></TableCells>{rowVisibility}</TableRow></TableRows>{details}</Details>
            </Table>");

        // As Microsoft's designers write a List, or a table left with its detail row only.
        private static string OneCellTablix(string contents, bool grouped, string visibility = "", string columnVisibility = "") => Report(Ns2008, $@"<Tablix Name=""T"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>{contents}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember>{columnVisibility}</TablixMember></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember>
                <Group Name=""{(grouped ? "ByName" : "Details")}"">{(grouped ? Expression : "")}</Group>{visibility}
              </TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName>{Place(20)}
            </Tablix>");

        private static XmlDocument SavedAs2008(string rdl)
        {
            var doc = new XmlDocument();
            doc.LoadXml(rdl.Replace(Ns2005, Ns2008));
            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.GreaterThan(0));
            return doc;
        }

        #endregion

        private async Task<Report> Load(string rdl, IEnumerable<(string Name, int Number, int Off)> records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));

            var table = new DataTable();
            table.Columns.Add("V", typeof(string));
            table.Columns.Add("N", typeof(int));
            table.Columns.Add("Off", typeof(int));
            foreach (var r in records)
                table.Rows.Add(r.Name, r.Number, r.Off);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        // Three records to a name; every third record is hidden, and every third name.
        private static (string Name, int Number, int Off)[] Records(int count, bool grouped) => Enumerable.Range(0, count)
            .Select(i => ("name " + (char)('a' + (grouped ? i / 3 : i)), i, (grouped ? i / 3 : i) % 3 == 1 ? 1 : 0)).ToArray();

        private static ReportItem Region(Report report) => report.ReportDefinition.Body.ReportItems.Items.Last();

        private NUnit.Framework.Constraints.IResolveConstraint IsATable => _native ? Is.TypeOf<Tablix>() : Is.TypeOf<Table>();

        private static string[] Layout(Pages pages) => pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().OfType<PageText>()
            .Select(t => $"page {i + 1} {t.Text} at {t.X:0.##},{t.Y:0.##}")).ToArray();

        private static async Task<string[]> Layout(Report report)
        {
            using var pages = await report.BuildPages();
            return Layout(pages);
        }

        private async Task<string> Output(string rdl, OutputPresentationType type, IEnumerable<(string, int, int)> records)
        {
            using var report = await Load(rdl, records);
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

        #region A table saved as 2008

        private static IEnumerable<TestCaseData> Tables()
        {
            foreach (var (cell, contents) in new[] { ("a textbox", OneText), ("a rectangle", Card) })
            foreach (var (what, details) in new[] { ("records", ""), ("grouped", ByName) })
            {
                TestCaseData Case(string rdl, string visibility) => new TestCaseData(rdl).SetArgDisplayNames(cell, what, visibility);
                yield return Case(Table(contents, details), "all shown");
                yield return Case(Table(contents, details + Descending), "sorted");
                yield return Case(Table(contents, details + OffHides), "some hidden");
                yield return Case(Table(contents, details, OffHides), "some rows hidden");
                yield return Case(Table(contents, details + OffHides, TwoHides), "some hidden, and some rows");
                yield return Case(Table(contents, details + ClosedDrillDown), "a drill-down");
                yield return Case(Table(contents, details + OpenDrillDown), "an open drill-down");
                yield return Case(Table(contents, details, "", Hidden), "a hidden column");
            }
        }

        private static bool IsGrouped(string rdl) => rdl.Contains("ByName");

        [TestCaseSource(nameof(Tables))]
        public async Task ATableSavedAsATablix_PrintsWhereItDid(string rdl)
        {
            string saved = SavedAs2008(rdl).OuterXml;

            foreach (int count in new[] { 0, 1, 2, 7, 8, 9, 10, 11, 12, 13, 25, 30 })     // the pages break at every place in the rows
            {
                using var before = await Load(rdl, Records(count, IsGrouped(rdl)));
                using var after = await Load(saved, Records(count, IsGrouped(rdl)));

                Assert.That(Region(after), IsATable);
                Assert.That(await Layout(after), Is.EqualTo(await Layout(before)), $"{count} records");
            }
        }

        [TestCaseSource(nameof(Tables))]
        public async Task TheOtherFormats_AreAsTheyWere(string rdl)
        {
            string saved = SavedAs2008(rdl).OuterXml;
            var records = Records(12, IsGrouped(rdl));

            foreach (var type in new[] { OutputPresentationType.HTML, OutputPresentationType.RTF, OutputPresentationType.CSV,
                OutputPresentationType.XML, OutputPresentationType.Excel2007, OutputPresentationType.Word })
                Assert.That(await Output(saved, type, records), Is.EqualTo(await Output(rdl, type, records)), type.ToString());
        }

        // The designer reads the file as the Table it was, and writes that back.
        [TestCaseSource(nameof(Tables))]
        public void ATableOpenedInTheDesignerAndSaved_IsAsItWas(string rdl)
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
                XmlElement table = d.GetElementsByTagName("Table").Cast<XmlElement>().Single(), details = table["Details"], row = details["TableRows"]["TableRow"];
                return new[]
                {
                    details["Grouping"]?.GetAttribute("Name"), details["Sorting"]?.InnerText, details["Visibility"]?.InnerText,
                    row["Visibility"]?.InnerText, row["Height"].InnerText, table["Height"].InnerText,
                    table["TableColumns"]["TableColumn"]["Visibility"]?.InnerText,
                };
            }
        }

        // Details have no place for a data region, so the rows of such a group are still laid out as a
        // List's items or a group's header are: below the end of the region before them.
        [Test]
        public async Task AGroupWithATableInItsCell_KeepsItsRowsApart([Values] bool someHidden)
        {
            using var report = await Load(SavedAs2008(Table(CardWithTable, ByName + (someHidden ? OffHides : ""))).OuterXml, Records(9, grouped: true));
            string[] layout = await Layout(report);

            Assert.That(layout.Select(t => Regex.Match(t, "(.*) at ").Groups[1].Value), Is.EqualTo(someHidden
                ? new[] { "page 1 HEAD", "page 1 name a", "page 1 0", "page 1 1", "page 1 2", "page 1 name c", "page 1 6", "page 1 7", "page 1 8" }
                : new[] { "page 1 HEAD", "page 1 name a", "page 1 0", "page 1 1", "page 1 2", "page 1 name b", "page 1 3", "page 1 4", "page 1 5",
                    "page 2 name c", "page 2 6", "page 2 7", "page 2 8" }));
            Assert.That(layout, Is.Unique);
        }

        #endregion

        #region A List

        private static IEnumerable<TestCaseData> Lists()
        {
            string sized = Text("Name", "=Fields!V.Value", "<Top>5pt</Top><Left>0pt</Left><Width>100pt</Width><Height>10pt</Height>");
            foreach (var (what, items) in new[] { ("a textbox", OneText), ("a placed textbox", sized), ("a rectangle", Card), ("two textboxes", sized + Text("Number", "=Fields!N.Value", "<Top>15pt</Top>")) })
                foreach (string repeats in new[] { "", Descending, ByName, ByName + Descending })
                    yield return new TestCaseData(Report(Ns2005, $@"<List Name=""L""><DataSetName>Data</DataSetName>{Place(30)}{repeats}<ReportItems>{items}</ReportItems></List>"))
                        .SetArgDisplayNames(what, repeats == "" ? "records" : (repeats.Contains("ByName") ? "grouped " : "") + (repeats.Contains("Sorting") ? "sorted" : ""));
        }

        [TestCaseSource(nameof(Lists))]
        public async Task AListSavedAsATablix_IsStillAList(string rdl)
        {
            var doc = SavedAs2008(rdl);
            string saved = doc.OuterXml;

            foreach (int count in new[] { 0, 1, 5, 6, 7, 12, 18 })
            {
                using var before = await Load(rdl, Records(count, IsGrouped(rdl)));
                using var after = await Load(saved, Records(count, IsGrouped(rdl)));

                Assert.That(Region(after), Is.TypeOf<List>());
                Assert.That(await Layout(after), Is.EqualTo(await Layout(before)), $"{count} records");
            }

            Assert.That(Rdl2008Exporter.NormalizeForEditing(doc), Is.True);
            Assert.That(doc.GetElementsByTagName("List").Count, Is.EqualTo(1));
            Rdl2008Exporter.ConvertToTablix(doc);
            Assert.That(doc.OuterXml, Is.EqualTo(saved));
        }

        #endregion

        #region A one-cell Tablix made elsewhere

        // Where each record is, 20pt from one to the next, nine to a page (eight below the heading on the first).
        private static IEnumerable<string> Rows(IEnumerable<(string Name, int Number, int Off)> records, bool card)
        {
            int row = 1;
            yield return "page 1 HEAD at 0,0";
            foreach (var r in records)
            {
                int page = row / 10 + 1, top = row++ % 10 * 20;
                yield return $"page {page} {r.Name} at 0,{top}";
                if (card)
                    yield return $"page {page} {r.Number} at 5,{top + 10}";
            }
        }

        private static IEnumerable<(string Name, int Number, int Off)> Printed(int count, bool grouped) =>
            Records(count, grouped).Where((r, i) => !grouped || i % 3 == 0);

        [Test]
        public async Task RecordsThatTheGroupHides_AreNotPrinted([Values] bool card, [Values] bool grouped)
        {
            string rdl = OneCellTablix(card ? Card : OneText, grouped, OffHides);

            foreach (int count in new[] { 1, 6, 12, 14, 24, 45 })
            {
                using var report = await Load(rdl, Records(count, grouped));

                Assert.That(Region(report), IsATable);
                Assert.That(await Layout(report), Is.EqualTo(Rows(Printed(count, grouped).Where(r => r.Off == 0), card)), $"{count} records");
            }
        }

        [Test]
        public async Task RecordsThatTheGroupHides_AreNotInTheOtherFormats([Values] bool card, [Values] bool grouped,
            [Values(OutputPresentationType.HTML, OutputPresentationType.RTF, OutputPresentationType.CSV, OutputPresentationType.XML,
                OutputPresentationType.Excel2007, OutputPresentationType.Word)] OutputPresentationType type)
        {
            string output = await Output(OneCellTablix(card ? Card : OneText, grouped, OffHides), type, Records(12, grouped));

            Assert.That(Regex.Matches(output, "name [a-z]").Select(m => m.Value).Distinct(),
                Is.EqualTo(Printed(12, grouped).Where(r => r.Off == 0).Select(r => r.Name)));
        }

        // A List may hold a table; the next record is below the end of it.
        [Test]
        public async Task ARecordWithATableInIt_IsHiddenWithIt()
        {
            string contents = SavedAs2008(Report(Ns2005, CardWithTable)).GetElementsByTagName("Rectangle")[0].OuterXml;
            using var report = await Load(OneCellTablix(contents, grouped: true, OffHides), Records(9, grouped: true));

            Assert.That(await Layout(report), Is.EqualTo(new[]
            {
                "page 1 HEAD at 0,0",
                "page 1 name a at 0,20", "page 1 0 at 5,30", "page 1 1 at 5,40", "page 1 2 at 5,50",
                "page 1 name c at 0,60", "page 1 6 at 5,70", "page 1 7 at 5,80", "page 1 8 at 5,90",
            }));
        }

        [Test]
        public async Task ADrillDown_IsOpenedByItsHeading([Values] bool card, [Values] bool grouped, [Values] bool closed)
        {
            using var report = await Load(OneCellTablix(card ? Card : OneText, grouped, closed ? ClosedDrillDown : OpenDrillDown), Records(12, grouped));
            var shown = Rows(Printed(12, grouped), card).ToArray();
            var pages = await report.BuildPages();
            Assert.That(Layout(pages), Is.EqualTo(closed ? shown.Take(1) : shown));

            report.Toggle(pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Single(t => t.Text == "HEAD").ToggleKey);
            Assert.That(await Layout(report), Is.EqualTo(closed ? shown : shown.Take(1)));
        }

        [Test]
        public async Task AHiddenColumn_IsNotPrinted([Values] bool card, [Values] bool grouped)
        {
            using var report = await Load(OneCellTablix(card ? Card : OneText, grouped, "", Hidden), Records(12, grouped));

            Assert.That(await Layout(report), Is.EqualTo(new[] { "page 1 HEAD at 0,0" }));
        }

        // One with nothing to hide is a List, as it was.
        [Test]
        public async Task OneThatHidesNothing_IsAList([Values] bool card, [Values] bool grouped, [Values("", NotHidden, "<Visibility />")] string visibility)
        {
            using var report = await Load(OneCellTablix(card ? Card : OneText, grouped, visibility, visibility), Records(12, grouped));

            Assert.That(Region(report), Is.TypeOf<List>());
            string[] layout = await Layout(report);
            if (card)
                Assert.That(layout, Is.EqualTo(Rows(Printed(12, grouped), card)));
            else
                Assert.That(layout.Length, Is.EqualTo(1 + Printed(12, grouped).Count()));
        }

        // The designer shows a Table where there are records to hide, so that saving the file does not lose what hides them.
        [Test]
        public async Task OpenedInTheDesignerAndSaved_ItHidesWhatItDid([Values] bool card, [Values] bool grouped)
        {
            var doc = new XmlDocument();
            doc.LoadXml(OneCellTablix(card ? Card : OneText, grouped, OffHides));
            Assert.That(Rdl2008Exporter.NormalizeForEditing(doc), Is.True);
            Assert.That(doc.GetElementsByTagName("Table").Count, Is.EqualTo(1));
            Rdl2008Exporter.ConvertToTablix(doc);
            using var report = await Load(doc.OuterXml, Records(24, grouped));

            Assert.That(await Layout(report), Is.EqualTo(Rows(Printed(24, grouped).Where(r => r.Off == 0), card)));
        }

        #endregion
    }
}
#endif
