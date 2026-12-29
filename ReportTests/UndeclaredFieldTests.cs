#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Data;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A field reference the dataset does not declare renders as Nothing (with a warning), not a
    /// refused definition. A column of the supplied data with that name is still used (ENG-10).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class UndeclaredFieldTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public UndeclaredFieldTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Textbox(string name, string value) => $@"
          <Textbox Name=""{name}""><CanGrow>true</CanGrow>
            <Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
            <Style /></Textbox>";

        private static string Report(string cellValue, string hidden = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>18cm</Width>
  <DataSources><DataSource Name=""Src""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>Src</DataSourceName><CommandText /></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
          {Textbox("A", cellValue)}
        </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width>
      {hidden}
    </Tablix>
  </ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page>
  <Language>en-US</Language>
</Report>";

        private static string MatrixReport(string cellValue) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>18cm</Width>
  <DataSources><DataSource Name=""Src""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>Src</DataSourceName><CommandText /></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height><ReportItems>
    <Matrix Name=""M""><DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left>
      <Corner><ReportItems><Textbox Name=""Corner""><Value>Corner</Value></Textbox></ReportItems></Corner>
      <ColumnGroupings><ColumnGrouping><Height>14pt</Height><DynamicColumns>
        <Grouping Name=""Cols""><GroupExpressions><GroupExpression>=1</GroupExpression></GroupExpressions></Grouping>
        <ReportItems><Textbox Name=""ColHead""><Value>Col</Value></Textbox></ReportItems>
      </DynamicColumns></ColumnGrouping></ColumnGroupings>
      <RowGroupings><RowGrouping><Width>40pt</Width><DynamicRows>
        <Grouping Name=""Rows""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping>
        <ReportItems><Textbox Name=""RowHead""><Value>=Fields!Name.Value</Value></Textbox></ReportItems>
      </DynamicRows></RowGrouping></RowGroupings>
      <MatrixRows><MatrixRow><Height>14pt</Height><MatrixCells><MatrixCell><ReportItems>
        {Textbox("Cell", cellValue)}
      </ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows>
      <MatrixColumns><MatrixColumn><Width>40pt</Width></MatrixColumn></MatrixColumns>
    </Matrix>
  </ReportItems></Body>
</Report>";

        private async Task<Report> Load(string rdl, bool withExtraColumn = false)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var data = new DataTable("Data");
            data.Columns.Add("Name", typeof(string));
            if (withExtraColumn)
                data.Columns.Add("Extra", typeof(string));
            foreach (string n in new[] { "a", "b", "c", "d" })
                data.Rows.Add(withExtraColumn ? new object[] { n, "e" + n } : new object[] { n });
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            return report;
        }

        private async Task<string[]> Texts(string rdl, bool withExtraColumn = false)
        {
            using var report = await Load(rdl, withExtraColumn);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
        }

        [Test]
        public async Task AUndeclaredFieldInHidden_IsNothingAndTheReportRenders()
        {
            string rdl = Report("=Fields!Name.Value",
                "<Visibility><Hidden>=IIf(Fields!NotThere.Value = \"\", False, True)</Hidden></Visibility>");

            Assert.That(await Texts(rdl), Is.EqualTo(new[] { "a", "b", "c", "d" }));
        }

        [Test]
        public async Task AnUndeclaredField_IsMissing()
        {
            Assert.That(await Texts(Report("=Fields!NotThere.IsMissing")),
                Is.EqualTo(Enumerable.Repeat("True", 4)));
        }

        [Test]
        public async Task AnUndeclaredField_WithAColumnInSuppliedData_UsesIt()
        {
            Assert.That(await Texts(Report("=Fields!Extra.Value"), withExtraColumn: true),
                Is.EqualTo(new[] { "ea", "eb", "ec", "ed" }));
        }

        [Test]
        public async Task AMatrixUndeclaredField_UsesItsContextDataSet()
        {
            string rdl = MatrixReport("=Fields!Extra.Value");
            Assert.That(await Texts(rdl, withExtraColumn: true),
                Is.SupersetOf(new[] { "ea", "eb", "ec", "ed" }));
            Assert.That(await Texts(rdl), Is.Not.Contain("ea"));
        }

        [Test]
        public async Task AnAbsentUndeclaredField_WithReader_StillReadsRows()
        {
            string rdl = Report("=Fields!NotThere.IsMissing");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            var reader = new DictionaryDataReader(new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { ["Name"] = "a" }
            });
            await report.DataSets["Data"].SetData(reader);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
            Assert.That(texts, Is.EqualTo(new[] { "True" }));
        }

        [Test]
        public async Task AnUndeclaredField_IsNothingInHtmlAndCsv()
        {
            string rdl = Report("=Fields!Name.Value &amp; IIf(Fields!NotThere.Value Is Nothing, \"!\", \"?\")");
            string html, csv;
            using (var report = await Load(rdl))
            {
                using var memory = new MemoryStreamGen();
                await report.RunRender(memory, OutputPresentationType.HTML);
                html = Regex.Replace(memory.GetText(), "<style.*?</style>|<script.*?</script>|<[^>]+>", "", RegexOptions.Singleline);
            }
            using (var report = await Load(rdl))
            {
                using var memory = new MemoryStreamGen();
                await report.RunRender(memory, OutputPresentationType.CSV);
                csv = memory.GetText();
            }

            Assert.That(html, Does.Contain("a!"));
            Assert.That(csv, Does.Contain("a!"));
        }
    }
}
#endif
