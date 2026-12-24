#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;

namespace ReportTests
{
    /// <summary>
    /// The SortExpressions of a 2008 Tablix's details group sort its records, with no other group around
    /// it as well as inside one: that is where a 2005 table's Details/Sorting goes when it is saved as a
    /// Tablix. Both where the engine runs the Tablix itself (NativeTablix) and where it is rewritten into
    /// a 2005 Table, and for the designer, which opens a 2008 file as 2005.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class TablixDetailsSortingTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public TablixDetailsSortingTests(bool native) => _native = native;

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
      <Field Name=""V""><DataField>V</DataField></Field>
      <Field Name=""N""><DataField>N</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";

        private static readonly (string, int)[] Colours = { ("RED", 1), ("BLUE", 5), ("BLUE", 7), ("PINK", 2), ("GREEN", 3) };

        #region 2005

        private static string TableRow(string name, string value, string visibility = "") =>
            $@"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
                 <Textbox Name=""{name}""><Value>{value}</Value></Textbox>
               </ReportItems></TableCell></TableCells>{visibility}</TableRow>";

        // The first row of a record is its name, the others its number.
        private static string DetailRows(int count, string visibility = "") =>
            string.Concat(Enumerable.Range(0, count).Select(i => TableRow("Line" + i, i == 0 ? "=Fields!V.Value" : $"=\"{i}: \" &amp; Fields!N.Value", visibility)));

        // By name from the last to the first, and by number within one name.
        private const string Sorting = @"<Sorting>
            <SortBy><SortExpression>=Fields!V.Value</SortExpression><Direction>Descending</Direction></SortBy>
            <SortBy><SortExpression>=-Fields!N.Value</SortExpression></SortBy></Sorting>";

        // A title and a total around the details; bare, the details alone.
        private static string Table(string detailRows, bool bare, string details = Sorting) => Report(Ns2005, $@"<Table Name=""T"">
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>60pt</Height>
              <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
              {(bare ? "" : $"<Header><TableRows>{TableRow("Title", "TITLE")}</TableRows></Header>")}
              <Details><TableRows>{detailRows}</TableRows>{details}</Details>
              {(bare ? "" : $"<Footer><TableRows>{TableRow("Total", "TOTAL")}</TableRows></Footer>")}
            </Table>");

        private static XmlDocument SavedAs2008(string rdl)
        {
            var doc = new XmlDocument();
            doc.LoadXml(rdl.Replace(Ns2005, Ns2008));
            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.EqualTo(1));
            return doc;
        }

        #endregion

        private async Task<Report> Load(string rdl, IEnumerable<(string Name, int Number)> records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var table = new DataTable();
            table.Columns.Add("V", typeof(string));
            table.Columns.Add("N", typeof(int));
            foreach (var r in records)
                table.Rows.Add(r.Name, r.Number);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        private static ReportItem Region(Report report) => report.ReportDefinition.Body.ReportItems.Items.Single();

        private static async Task<string[]> Printed(Report report, bool where = false)
        {
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().OfType<PageText>()
                .Select(t => t.Text + (where ? $" on page {i + 1} at {t.X:0.##},{t.Y:0.##}" : ""))).ToArray();
        }

        // The rows of these records, in this order, and what is around them.
        private static IEnumerable<string> Lines(int rows, bool bare, params (string Name, int Number)[] records)
        {
            var lines = records.SelectMany(r => Enumerable.Range(0, rows).Select(i => i == 0 ? r.Name : $"{i}: {r.Number}"));
            return bare ? lines : lines.Prepend("TITLE").Append("TOTAL");
        }

        // The records printed in the order they were read.
        [Test]
        public async Task ASavedTable_KeepsTheOrderOfItsRecords([Values(1, 2, 3)] int rows, [Values] bool bare)
        {
            using var report = await Load(SavedAs2008(Table(DetailRows(rows), bare)).OuterXml, Colours);

            // Of one cell, the Tablix is read back as a List.
            Assert.That(Region(report), Is.TypeOf(rows == 1 && bare ? typeof(List) : _native ? typeof(Tablix) : typeof(Table)));
            Assert.That(await Printed(report), Is.EqualTo(Lines(rows, bare, ("RED", 1), ("PINK", 2), ("GREEN", 3), ("BLUE", 7), ("BLUE", 5))));
        }

        // Nor does a row's place change, wherever the page breaks. (A List's items are as tall as the
        // table was, so a table of one cell is left to the test above.)
        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(2, true)]
        [TestCase(3, false)]
        [TestCase(3, true)]
        public async Task ASavedTable_PrintsWhereItDid(int rows, bool bare)
        {
            string rdl = Table(DetailRows(rows), bare), saved = SavedAs2008(rdl).OuterXml;
            for (int count = 0; count <= 12; count++)
            {
                var records = Enumerable.Range(0, count).Select(i => ("name " + i * 5 % 7, i)).ToArray();
                using var before = await Load(rdl, records);
                using var after = await Load(saved, records);

                Assert.That(await Printed(after, where: true), Is.EqualTo(await Printed(before, where: true)), $"{count} records");
            }
        }

        // A row that hides by itself is a member inside the details group, which has the sorting; so
        // the table is no List, of one cell or not.
        [Test]
        public async Task ASavedTable_SortsRowsThatHideByThemselves([Values(1, 2)] int rows, [Values] bool bare)
        {
            const string hidden = "<Visibility><Hidden>=Fields!N.Value = 2</Hidden></Visibility>";
            using var report = await Load(SavedAs2008(Table(DetailRows(rows, hidden), bare)).OuterXml, Colours);

            Assert.That(Region(report), Is.TypeOf(_native ? typeof(Tablix) : typeof(Table)));
            Assert.That(await Printed(report), Is.EqualTo(Lines(rows, bare, ("RED", 1), ("GREEN", 3), ("BLUE", 7), ("BLUE", 5))));
        }

        // The designer opens a 2008 file as 2005 and saves it as 2008 again: that dropped the sorting for good.
        [Test]
        public async Task OpenedInTheDesignerAndSavedAgain_TheSortingIsKept([Values(1, 2, 3)] int rows, [Values] bool bare)
        {
            var doc = SavedAs2008(Table(DetailRows(rows), bare));
            string saved = doc.OuterXml;

            Assert.That(Rdl2008Exporter.NormalizeForEditing(doc), Is.True);
            var region = (XmlElement)doc.GetElementsByTagName(rows == 1 && bare ? "List" : "Table").Cast<XmlNode>().Single();
            XmlElement sorting = (region.LocalName == "List" ? region : region["Details"])["Sorting"];
            Assert.That(sorting?.ChildNodes.Cast<XmlElement>().Select(s => (s["SortExpression"].InnerText, s["Direction"]?.InnerText)),
                Is.EqualTo(new[] { ("=Fields!V.Value", "Descending"), ("=-Fields!N.Value", (string)null) }));

            Assert.That(Rdl2008Exporter.ConvertToTablix(doc), Is.EqualTo(1));
            Assert.That(doc.GetElementsByTagName("SortExpression").Count, Is.EqualTo(2));
            using var before = await Load(saved, Colours);
            using var after = await Load(doc.OuterXml, Colours);
            Assert.That(await Printed(after), Is.EqualTo(await Printed(before)));
        }

        // A Tablix can have a sort of its own too, which sorts the records where the details group has
        // none. Where both do, the group's is used, as it is inside a table group.
        [TestCase(false, false, "RED BLUE GREEN")]
        [TestCase(true, false, "BLUE GREEN RED")]
        [TestCase(false, true, "RED GREEN BLUE")]
        [TestCase(true, true, "RED GREEN BLUE")]
        public async Task TheDetailsGroupsSort_ComesBeforeTheTablixs(bool tablixSorts, bool detailsSort, string expected)
        {
            static string Sort(string field, string direction) =>
                $"<SortExpressions><SortExpression><Value>=Fields!{field}.Value</Value><Direction>{direction}</Direction></SortExpression></SortExpressions>";
            static string Row(string name, string value) =>
                $@"<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""{name}""><Value>{value}</Value></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";
            string rdl = Report(Ns2008, $@"<Tablix Name=""T"">
                <TablixBody>
                  <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
                  <TablixRows>{Row("Title", "TITLE")}{Row("Line", "=Fields!V.Value")}</TablixRows>
                </TablixBody>
                <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers>
                  <TablixMember />
                  <TablixMember><Group Name=""Details"" />{(detailsSort ? Sort("V", "Descending") : "")}</TablixMember>
                </TablixMembers></TablixRowHierarchy>
                <DataSetName>Data</DataSetName>{(tablixSorts ? Sort("N", "Ascending") : "")}
                <Top>0pt</Top><Left>0pt</Left><Height>40pt</Height><Width>200pt</Width>
              </Tablix>");
            using var report = await Load(rdl, new[] { ("RED", 3), ("BLUE", 1), ("GREEN", 2) });

            Assert.That(await Printed(report), Is.EqualTo(expected.Split(' ').Prepend("TITLE")));
        }
    }
}
#endif
