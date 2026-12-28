#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Visual Basic's relational comparisons treat Nothing as the other side's default value:
    /// Nothing equals "", 0 and False. A null used to compare as less than every non-null value,
    /// so rows meant to be hidden printed (ENG-02b). "Is" stays a strict nothing test.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class NullComparisonTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public NullComparisonTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string expression) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>18cm</Width>
  <DataSources><DataSource Name=""Src""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>Src</DataSourceName><CommandText /></Query>
    <Fields>
      <Field Name=""Name""><DataField>Name</DataField></Field>
      <Field Name=""Nul""><DataField>Nul</DataField></Field>
      <Field Name=""NulNum""><DataField>NulNum</DataField></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>10cm</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
          <Textbox Name=""A""><CanGrow>true</CanGrow>
            <Paragraphs><Paragraph><TextRuns><TextRun><Value>{expression}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
            <Style /></Textbox>
        </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>10cm</Width>
    </Tablix>
  </ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page>
  <Language>en-US</Language>
</Report>";

        private async Task<Report> Load(string expression)
        {
            var report = await new RDLParser(Report(expression)) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var data = new DataTable("Data");
            data.Columns.Add("Name", typeof(string));
            data.Columns.Add("Nul", typeof(string));
            data.Columns.Add("NulNum", typeof(int));
            foreach (string n in new[] { "a", "b", "c", "d" })
                data.Rows.Add(n, DBNull.Value, DBNull.Value);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            return report;
        }

        private async Task<string[]> Texts(string expression)
        {
            using var report = await Load(expression);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
        }

        private const string EmptyAndZero =
            "=IIf(Fields!Nul.Value = \"\", \"EQ\", \"NE\") &amp; \" \" &amp; IIf(Fields!Nul.Value &lt;&gt; \"\", \"DIFF\", \"SAME\") &amp; \" \" &amp; IIf(Fields!NulNum.Value = 0, \"ZERO\", \"NOTZERO\")";

        [Test]
        public async Task ANothing_EqualsAnEmptyStringAndZero()
        {
            Assert.That(await Texts(EmptyAndZero), Is.EqualTo(Enumerable.Repeat("EQ SAME ZERO", 4)));
        }

        [Test]
        public async Task ANothingNumber_IsLessThanOne()
        {
            Assert.That(await Texts("=IIf(Fields!NulNum.Value &lt; 1, \"LESS\", \"NOT\")"),
                Is.EqualTo(Enumerable.Repeat("LESS", 4)));
        }

        [Test]
        public async Task IsNothing_IsStillStrict()
        {
            Assert.That(await Texts("=IIf(Fields!Nul.Value Is Nothing, \"NOTHING\", \"VALUE\") &amp; \" \" &amp; IIf(\"\" Is Nothing, \"BAD\", \"GOOD\")"),
                Is.EqualTo(Enumerable.Repeat("NOTHING GOOD", 4)));
        }

        [Test]
        public async Task ANothing_EqualsAnEmptyStringAndZero_InHtmlAndCsv()
        {
            string html, csv;
            using (var report = await Load(EmptyAndZero))
            {
                using var memory = new MemoryStreamGen();
                await report.RunRender(memory, OutputPresentationType.HTML);
                html = Regex.Replace(memory.GetText(), "<style.*?</style>|<script.*?</script>|<[^>]+>", "", RegexOptions.Singleline);
            }
            using (var report = await Load(EmptyAndZero))
            {
                using var memory = new MemoryStreamGen();
                await report.RunRender(memory, OutputPresentationType.CSV);
                csv = memory.GetText();
            }

            Assert.That(html, Does.Contain("EQ SAME ZERO"));
            Assert.That(html, Does.Not.Contain("NOTZERO"));
            Assert.That(Regex.Matches(csv, "EQ SAME ZERO").Count, Is.EqualTo(4));
        }
    }
}
#endif
