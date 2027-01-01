#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A Boolean field compared with "1" is true, as Visual Basic's CBool converts the string,
    /// not a failed Convert.ToBoolean that leaves the value blank (ENG-02d).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class BooleanCompareStringTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public BooleanCompareStringTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(params string[] expressions)
        {
            string columns = string.Concat(Enumerable.Repeat("<TablixColumn><Width>50pt</Width></TablixColumn>", expressions.Length));
            string cells = string.Concat(expressions.Select((e, i) =>
                $@"<TablixCell><CellContents><Textbox Name=""T{i}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{e}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Flag""><DataField>Flag</DataField><TypeName>Boolean</TypeName></Field><Field Name=""Num""><DataField>Num</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns>{columns}</TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells>{cells}</TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers>{string.Concat(Enumerable.Repeat("<TablixMember />", expressions.Length))}</TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>{50 * expressions.Length}pt</Width><Height>20pt</Height>
    </Tablix>
  </ReportItems></Body>
</Report>";
        }

        private async Task<string[]> Texts(string rdl, DataTable data)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y)
                .ThenBy(t => t.X)
                .Select(t => t.Text)
                .ToArray();
        }

        private static DataTable Data()
        {
            var table = new DataTable();
            table.Columns.Add("Flag", typeof(bool));
            table.Columns.Add("Num", typeof(int));
            table.Rows.Add(true, 2);
            table.Rows.Add(false, 3);
            return table;
        }

        [Test]
        public async Task ABooleanComparedWithOne_ConvertsTheStringAsCBoolDoes()
        {
            string[] texts = await Texts(Report(
                @"=IIf(Fields!Flag.Value = ""1"", ""ONE"", ""NOTONE"")",
                @"=IIf(Fields!Flag.Value = ""0"", ""ZERO"", ""NOTZERO"")",
                @"=IIf(Fields!Flag.Value &lt;&gt; ""1"", ""NE"", ""EQ"")",
                @"=IIf(Fields!Flag.Value = ""True"", ""YES"", ""NO"")",
                @"=IIf(Fields!Flag.Value = ""False"", ""YES"", ""NO"")",
                @"=IIf(""1"" = Fields!Flag.Value, ""ONE"", ""NOTONE"")"), Data());

            Assert.That(texts, Is.EqualTo(new[]
            {
                "ONE", "NOTZERO", "EQ", "YES", "NO", "ONE",
                "NOTONE", "ZERO", "NE", "NO", "YES", "NOTONE"
            }));
        }

        [Test]
        public async Task AnIntegerInAnUndeclaredField_DoesNotEqualTrue()
        {
            string[] texts = await Texts(Report(
                @"=IIf(Fields!Num.Value = True, ""T"", ""F"")",
                @"=IIf(Fields!Num.Value = 1, ""ONE"", ""NOTONE"")"), Data());

            Assert.That(texts, Is.EqualTo(new[] { "F", "NOTONE", "F", "NOTONE" }));
        }
    }
}
#endif
