#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// RowNumber(Nothing) is allowed in a group expression, numbering the region's rows before
    /// the groups are formed, as Reporting Services does (ENG-11).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class RowNumberInGroupTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public RowNumberInGroupTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static DataTable Data(int rows)
        {
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Qty", typeof(int));
            for (int i = 1; i <= rows; i++)
                table.Rows.Add("r" + i, i);
            return table;
        }

        private static string Report(string groupExpression, string cellExpression, string sortField = null)
        {
            string sort = sortField == null ? "" :
                $@"<SortExpressions><SortExpression><Value>=Fields!{sortField}.Value</Value></SortExpression></SortExpressions>";
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field>
      <Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>
          <Textbox Name=""G""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
            <Value>{cellExpression}</Value>
            <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
          </TextRun></TextRuns></Paragraph></Paragraphs></Textbox>
        </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""G"">
        <GroupExpressions><GroupExpression>{groupExpression}</GroupExpression></GroupExpressions>
      </Group>{sort}</TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>20pt</Height>
    </Tablix>
  </ReportItems></Body>
</Report>";
        }

        private async Task<string[]> Texts(string rdl, DataTable data)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text.Replace('\u202F', ' '))
                .ToArray();
        }

        [Test]
        public async Task RowNumberNothingInAGroupExpressionNumbersTheRegionsRows()
        {
            string[] texts = await Texts(Report("=Ceiling(RowNumber(Nothing)/2)", @"=""g"" &amp; CountRows()"), Data(4));

            Assert.That(texts, Is.EqualTo(new[] { "g2", "g2" }));
        }

        [TestCase("\"Data\"")]
        [TestCase("\"T\"")]
        public async Task RowNumberInAGroupExpression_AllowsTheDatasetOrRegionName(string scope)
        {
            string group = $"=Ceiling(RowNumber({scope})/2)";
            string[] texts = await Texts(Report(group, @"=""g"" &amp; CountRows()"), Data(4));

            Assert.That(texts, Is.EqualTo(new[] { "g2", "g2" }));
        }

        [Test]
        public async Task RowNumberNothingInAGroupExpression_NumbersRowsInSortedOrder()
        {
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Columns.Add("Qty", typeof(int));
            data.Rows.Add("c", 3);
            data.Rows.Add("a", 1);
            data.Rows.Add("d", 4);
            data.Rows.Add("b", 2);

            string[] texts = await Texts(Report("=Ceiling(RowNumber(Nothing)/2)",
                @"=Fields!Name.Value", "Name"), data);

            Assert.That(texts, Is.EqualTo(new[] { "a", "c" }));
        }
    }
}
#endif
