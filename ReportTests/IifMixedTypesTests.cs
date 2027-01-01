#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// IIf returns the value it chose unchanged. Converting the second result to the type of the
    /// first turned a number into text (losing its Format) and a text result into 0's Int32, which
    /// threw and left the cell empty (ENG-05a).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    [SetCulture("en-US")]
    public class IifMixedTypesTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public IifMixedTypesTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Textbox(string name, string value, string style = "<Style />") => $@"
          <Textbox Name=""{name}""><CanGrow>true</CanGrow>
            <Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
            {style}</Textbox>";

        private static string Report(string columns, string rows) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>18cm</Width>
  <DataSources><DataSource Name=""Src""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>Src</DataSourceName><CommandText /></Query>
    <Fields>
      <Field Name=""Qty""><DataField>Qty</DataField></Field>
      <Field Name=""Amount""><DataField>Amount</DataField></Field>
      <Field Name=""Extra""><DataField>Extra</DataField><TypeName>System.Object</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns>{columns}</TablixColumns>
        <TablixRows>{rows}</TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>10cm</Width>
    </Tablix>
  </ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page>
  <Language>en-US</Language>
</Report>";

        private static string Rows(string cellA, string cellB) => $@"
          <TablixRow><Height>0.6cm</Height><TablixCells>
            <TablixCell><CellContents>{cellA}</CellContents></TablixCell>
            <TablixCell><CellContents>{cellB}</CellContents></TablixCell>
          </TablixCells></TablixRow>";

        private static string OneCellRow(string cell) => $@"
          <TablixRow><Height>0.6cm</Height><TablixCells>
            <TablixCell><CellContents>{cell}</CellContents></TablixCell>
          </TablixCells></TablixRow>";

        private static string TwoColumnReport() => Report(
            "<TablixColumn><Width>5cm</Width></TablixColumn><TablixColumn><Width>5cm</Width></TablixColumn>",
            Rows(
                Textbox("A", "=IIf(Fields!Qty.Value = 0, \"\", Fields!Amount.Value)", "<Style><Format>N2</Format></Style>"),
                Textbox("B", "=IIf(Fields!Qty.Value = 0, 0, \"text\")")));

        private static string JoinReport() => Report(
            "<TablixColumn><Width>10cm</Width></TablixColumn>",
            $@"<TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
              {Textbox("A", "=IIf(Fields!Qty.Value = 9, 0, \"text\") &amp; \"!\"")}
            </CellContents></TablixCell></TablixCells></TablixRow>");

        private async Task<Report> Load(string rdl, DataTable data = null)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            if (data == null)
            {
                data = new DataTable("Data");
                data.Columns.Add("Qty", typeof(int));
                data.Columns.Add("Amount", typeof(decimal));
                data.Columns.Add("Extra", typeof(object));
                data.Rows.Add(1, 10.5m, 2);
                data.Rows.Add(2, 21m, 2);
                data.Rows.Add(3, 31.5m, 2);
                data.Rows.Add(4, 42m, 2);
            }
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            return report;
        }

        private async Task<string[]> Texts(string rdl, DataTable data = null)
        {
            using var report = await Load(rdl, data);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
        }

        [Test]
        public async Task AnObjectFieldAndMixedIif_UseTheRuntimeValues()
        {
            var lines = await Texts(Report(
                "<TablixColumn><Width>5cm</Width></TablixColumn><TablixColumn><Width>5cm</Width></TablixColumn>",
                Rows(
                    Textbox("A", "=Fields!Extra.Value + \"1\""),
                    Textbox("B", "=Math.Abs(IIf(Fields!Qty.Value = 1, -2, 2.5))"))));
            Assert.That(lines, Is.EqualTo(new[] { "3", "2", "3", "2.5", "3", "2.5", "3", "2.5" }));
        }

        [Test]
        public async Task SumOfAnIif_KeepsTheWiderNumericType()
        {
            var data = new DataTable("Data");
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Amount", typeof(decimal));
            data.Columns.Add("Extra", typeof(object));
            data.Rows.Add(0, 0m, 2);
            data.Rows.Add(1, 1.5m, 2);
            var lines = await Texts(Report(
                "<TablixColumn><Width>10cm</Width></TablixColumn>",
                OneCellRow(Textbox("A", "=Sum(IIf(Fields!Qty.Value = 0, 0, Fields!Amount.Value), \"Data\")"))), data);
            Assert.That(lines, Is.EqualTo(new[] { "1.5", "1.5" }));
        }

        [Test]
        public async Task SumOfNumericStrings_KeepsFraction()
        {
            var data = new DataTable("Data");
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Amount", typeof(decimal));
            data.Columns.Add("Extra", typeof(object));
            data.Rows.Add(1, 0m, "1.5");
            data.Rows.Add(2, 0m, "2.5");
            var lines = await Texts(Report(
                "<TablixColumn><Width>10cm</Width></TablixColumn>",
                OneCellRow(Textbox("A", "=Sum(Fields!Extra.Value, \"Data\")"))), data);
            Assert.That(lines, Is.EqualTo(new[] { "4", "4" }));
        }

        [Test]
        public async Task MaxOfMixedDecimalAndInt_KeepsTheDecimal()
        {
            var data = new DataTable("Data");
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Amount", typeof(decimal));
            data.Columns.Add("Extra", typeof(object));
            data.Rows.Add(0, 0m, 2);
            data.Rows.Add(1, 0.25m, 2);
            var lines = await Texts(Report(
                "<TablixColumn><Width>10cm</Width></TablixColumn>",
                OneCellRow(Textbox("A", "=Max(IIf(Fields!Qty.Value > 0, Fields!Amount.Value, 0), \"Data\")"))), data);
            Assert.That(lines, Is.EqualTo(new[] { "0.25", "0.25" }));
        }

        [Test]
        public async Task SumOfLargeDoubleAndDecimal_DoesNotOverflowDecimal()
        {
            var data = new DataTable("Data");
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Amount", typeof(decimal));
            data.Columns.Add("Extra", typeof(object));
            data.Rows.Add(0, 0m, 2);
            data.Rows.Add(1, 1m, 2);
            var lines = await Texts(Report(
                "<TablixColumn><Width>10cm</Width></TablixColumn>",
                OneCellRow(Textbox("A", "=Sum(IIf(Fields!Qty.Value = 0, 1E30, CDec(1)), \"Data\")"))), data);
            Assert.That(lines[0], Does.StartWith("1E+30"));
        }

        [Test]
        public async Task SumOfSmallDoubleAndDecimal_KeepsTheSmallValue()
        {
            var data = new DataTable("Data");
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Amount", typeof(decimal));
            data.Columns.Add("Extra", typeof(object));
            data.Rows.Add(0, 0m, 2);
            data.Rows.Add(1, 1m, 2);
            var lines = await Texts(Report(
                "<TablixColumn><Width>10cm</Width></TablixColumn>",
                OneCellRow(Textbox("A", "=Sum(IIf(Fields!Qty.Value = 0, 1E-30, CDec(0)), \"Data\")"))), data);
            Assert.That(lines, Is.EqualTo(new[]
            {
                (1E-30).ToString(System.Globalization.CultureInfo.InvariantCulture),
                (1E-30).ToString(System.Globalization.CultureInfo.InvariantCulture)
            }));
        }

        [Test]
        public async Task SumOfTwoIntegers_DoesNotOverflowInt32()
        {
            var data = new DataTable("Data");
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Amount", typeof(decimal));
            data.Columns.Add("Extra", typeof(object));
            data.Rows.Add(1, 0m, int.MaxValue);
            data.Rows.Add(2, 0m, int.MaxValue);
            var lines = await Texts(Report(
                "<TablixColumn><Width>10cm</Width></TablixColumn>",
                OneCellRow(Textbox("A", "=Sum(Fields!Extra.Value, \"Data\")"))), data);
            Assert.That(lines[0], Is.EqualTo("4294967294"));
        }

        [Test]
        public async Task AnIifOfTwoTypes_KeepsTheValueItChose()
        {
            Assert.That(await Texts(TwoColumnReport()),
                Is.EqualTo(new[] { "10.50", "text", "21.00", "text", "31.50", "text", "42.00", "text" }));
        }

        [Test]
        public async Task AnIifNumberAndText_InAJoin_IsAllText()
        {
            Assert.That(await Texts(JoinReport()),
                Is.EqualTo(Enumerable.Repeat("text!", 4)));
        }

        [Test]
        public async Task AnIifOfTwoTypes_KeepsItsFormatAndTextInHtmlAndCsv()
        {
            string html, csv;
            using (var report = await Load(TwoColumnReport()))
            {
                using var memory = new MemoryStreamGen();
                await report.RunRender(memory, OutputPresentationType.HTML);
                html = Regex.Replace(memory.GetText(), "<style.*?</style>|<script.*?</script>|<[^>]+>", "", RegexOptions.Singleline);
            }
            using (var report = await Load(TwoColumnReport()))
            {
                using var memory = new MemoryStreamGen();
                await report.RunRender(memory, OutputPresentationType.CSV);
                csv = memory.GetText();
            }

            Assert.That(html, Does.Contain("10.5"));
            Assert.That(html, Does.Contain("text"));
            Assert.That(csv, Does.Contain("10.5"));
            Assert.That(csv, Does.Contain("text"));
        }
    }
}
#endif
