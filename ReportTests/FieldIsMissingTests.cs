#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Fields!X.IsMissing tells whether the column X was supplied in the dataset's rows. It was
    /// true whenever the value was null or the numeric Nothing (NaN), so a column present with
    /// null values looked missing (ENG-02f).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class FieldIsMissingTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public FieldIsMissingTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(params string[] expressions)
        {
            string columns = string.Concat(Enumerable.Repeat("<TablixColumn><Width>60pt</Width></TablixColumn>", expressions.Length));
            string cells = string.Concat(expressions.Select((e, i) =>
                $@"<TablixCell><CellContents><Textbox Name=""T{i}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{e}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field>
      <Field Name=""Nul""><DataField>Nul</DataField><TypeName>String</TypeName></Field>
      <Field Name=""NulNum""><DataField>NulNum</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""Flag""><DataField>Flag</DataField><TypeName>Boolean</TypeName></Field>
      <Field Name=""Ghost""><DataField>Ghost</DataField><TypeName>String</TypeName></Field>
      <Field Name=""Calc""><Value>=1+1</Value><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns>{columns}</TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells>{cells}</TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers>{string.Concat(Enumerable.Repeat("<TablixMember />", expressions.Length))}</TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>{60 * expressions.Length}pt</Width><Height>20pt</Height>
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

        private static DataTable Data(bool includeNullColumns = true)
        {
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            if (includeNullColumns)
            {
                table.Columns.Add("Nul", typeof(string));
                table.Columns.Add("NulNum", typeof(int));
            }
            table.Columns.Add("Flag", typeof(bool));
            table.Rows.Add(includeNullColumns ? new object[] { "a", DBNull.Value, DBNull.Value, true }
                                               : new object[] { "a", true });
            table.Rows.Add(includeNullColumns ? new object[] { "b", DBNull.Value, DBNull.Value, false }
                                               : new object[] { "b", false });
            return table;
        }

        [Test]
        public async Task AColumnThatIsNull_IsNotMissing()
        {
            string[] texts = await Texts(Report(
                "=IIf(Fields!Nul.IsMissing, \"MISSING\", \"PRESENT\")",
                "=IIf(Fields!NulNum.IsMissing, \"MISSING\", \"PRESENT\")",
                "=IIf(Fields!Flag.IsMissing, \"MISSING\", \"PRESENT\")",
                "=IIf(Fields!Name.IsMissing, \"MISSING\", \"PRESENT\")",
                "=IIf(Fields!Calc.IsMissing, \"MISSING\", \"PRESENT\")"), Data());

            Assert.That(texts, Is.EqualTo(Enumerable.Repeat(new[] { "PRESENT", "PRESENT", "PRESENT", "PRESENT", "PRESENT" }, 2).SelectMany(x => x)));
        }

        [Test]
        public async Task AColumnNotInTheSuppliedRows_IsMissing()
        {
            string[] texts = await Texts(Report(
                "=IIf(Fields!Ghost.IsMissing, \"MISSING\", \"PRESENT\")",
                "=IIf(Fields!Name.IsMissing, \"MISSING\", \"PRESENT\")"), Data());

            Assert.That(texts, Is.EqualTo(new[] { "MISSING", "PRESENT", "MISSING", "PRESENT" }));
        }

        [Test]
        public async Task AColumnLeftOutOfTheDataTable_IsMissing()
        {
            string[] texts = await Texts(Report(
                "=IIf(Fields!Nul.IsMissing, \"MISSING\", \"PRESENT\")",
                "=IIf(Fields!Name.IsMissing, \"MISSING\", \"PRESENT\")"), Data(includeNullColumns: false));

            Assert.That(texts, Is.EqualTo(new[] { "MISSING", "PRESENT", "MISSING", "PRESENT" }));
        }
    }
}
#endif
