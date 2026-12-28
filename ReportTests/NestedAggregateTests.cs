#if NET8_0_OR_GREATER
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// An aggregate whose argument is another aggregate: the inner aggregate is evaluated
    /// once for each instance of its scope, and the outer one runs over those values.
    /// PAR07 of the fidelity cases: =Sum(Max(Fields!Qty.Value, "G")) is 3 + 4 = 7.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class NestedAggregateTests
    {
        private readonly bool _native;
        public NestedAggregateTests(bool native) { _native = native; }

        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private const string TotalB = "=&quot;Total &quot; &amp; Sum(Max(Fields!Qty.Value, &quot;G&quot;))";

        private static string Rdl(string bValue) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields>
    <Field Name=""Qty""><DataField>Qty</DataField></Field>
    <Field Name=""Flag""><DataField>Flag</DataField></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>
    <Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
      <TablixRows>
        <TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
          <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Max(Fields!Qty.Value)</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Style/></Textbox>
        </CellContents></TablixCell></TablixCells></TablixRow>
        <TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
			<Textbox Name=""B""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{bValue}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Style/></Textbox>
        </CellContents></TablixCell></TablixCells></TablixRow>
      </TablixRows>
    </TablixBody>
    <TablixColumnHierarchy><TablixMembers><TablixMember/></TablixMembers></TablixColumnHierarchy>
    <TablixRowHierarchy><TablixMembers>
      <TablixMember><Group Name=""G""><GroupExpressions><GroupExpression>=Fields!Flag.Value</GroupExpression></GroupExpressions></Group></TablixMember>
      <TablixMember><KeepWithGroup>Before</KeepWithGroup></TablixMember>
    </TablixMembers></TablixRowHierarchy>
    <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>1.2cm</Height><Width>6cm</Width></Tablix>
  </ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        private static DataTable Data()
        {
            var t = new DataTable();
            t.Columns.Add("Qty", typeof(int));
            t.Columns.Add("Flag", typeof(bool));
            t.Rows.Add(1, true);
            t.Rows.Add(2, false);
            t.Rows.Add(3, true);
            t.Rows.Add(4, false);
            return t;
        }

        private async Task<string[]> Texts(string bValue = TotalB)
        {
            var report = await new RDLParser(Rdl(bValue)) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            await report.DataSets["Data"].SetData(Data());
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
        }

        [Test]
        public async Task AnAggregateOfAnAggregate()
        {
            Assert.That(await Texts(), Does.Contain("Total 7"));
        }

        [Test]
        public async Task AnAggregateOfCounts()
        {
            Assert.That(await Texts("=&quot;Count &quot; &amp; Sum(Count(Fields!Qty.Value, &quot;G&quot;))"), Does.Contain("Count 4"));
        }

        [Test]
        public async Task AnAggregateOfAnAggregateInsideIif()
        {
            Assert.That(await Texts("=IIF(IsNothing(Sum(Max(Fields!Qty.Value, &quot;G&quot;))), 0, Sum(Max(Fields!Qty.Value, &quot;G&quot;)))"), Does.Contain("7"));
        }
    }
}
#endif
