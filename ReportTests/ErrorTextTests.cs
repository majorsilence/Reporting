#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A textbox whose Value expression fails prints #Error, while a failing style expression
    /// falls back to its default and the present Hidden behaviour is unchanged (ENG-26).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ErrorTextTests
    {
        private readonly bool _native;

        public ErrorTextTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string value, string style = "", string extra = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
      <Value>{value}</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
    </TextRun></TextRuns></Paragraph></Paragraphs>
    <Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>200pt</Width>
    <Style>{style}</Style></Textbox>
    <Textbox Name=""B""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
      <Value>AFTER</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
    </TextRun></TextRuns></Paragraph></Paragraphs>
    <Top>30pt</Top><Left>0pt</Left><Height>20pt</Height><Width>200pt</Width></Textbox>
  </ReportItems></Body>
  {extra}
</Report>";

        private async Task<(string[] Texts, PageText A)> Render(string rdl)
        {
            var data = new DataTable();
            data.Columns.Add("Qty", typeof(int));
            data.Rows.Add(1);
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var items = pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .ToList();
            return (items.Select(t => t.Text).ToArray(),
                items.FirstOrDefault(t => t.SI != null && t.Y < 20));
        }

        [Test]
        public async Task AFailingValueExpression_PrintsError()
        {
            var rendered = await Render(Report(@"=CInt(""not a number"")"));

            Assert.That(rendered.Texts.Where(t => t.Length > 0), Is.EqualTo(new[] { "#Error", "AFTER" }));
        }

        private async Task<string[]> RenderCalc(string value)
        {
            string rdl = Report(value).Replace(
                "<Fields><Field Name=\"Qty\"><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>",
                "<Fields><Field Name=\"Qty\"><DataField>Qty</DataField><TypeName>Int32</TypeName></Field><Field Name=\"Raw\"><DataField>Raw</DataField></Field><Field Name=\"Calc\"><Value>=CInt(Fields!Raw.Value)</Value></Field></Fields>");
            var data = new DataTable();
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Raw", typeof(string));
            data.Rows.Add(1, "bad");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X).Select(t => t.Text).Where(t => t.Length > 0).ToArray();
        }

        [Test]
        public async Task AFailingCalculatedFieldInsideOperators_PrintsError()
        {
            var lenTexts = await RenderCalc("=Len(Fields!Calc.Value)");
            var comparisonTexts = await RenderCalc("=Fields!Calc.Value > 0");
            var formatTexts = await RenderCalc("=Format(Fields!Calc.Value, \"0\")");
            Assert.Multiple(() =>
            {
                Assert.That(lenTexts, Is.EqualTo(new[] { "#Error", "AFTER" }));
                Assert.That(comparisonTexts, Is.EqualTo(new[] { "#Error", "AFTER" }));
                Assert.That(formatTexts, Is.EqualTo(new[] { "#Error", "AFTER" }));
            });
        }

        [Test]
        public async Task AFailingNestedCalculatedField_PrintsError()
        {
            string rdl = Report("=Fields!Calc.Value").Replace(
                "<Fields><Field Name=\"Qty\"><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>",
                "<Fields><Field Name=\"Qty\"><DataField>Qty</DataField><TypeName>Int32</TypeName></Field><Field Name=\"Raw\"><DataField>Raw</DataField></Field><Field Name=\"Calc\"><Value>=CInt(Fields!Raw.Value)</Value></Field></Fields>");
            var data = new DataTable();
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Raw", typeof(string));
            data.Rows.Add(1, "bad");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X).Select(t => t.Text).Where(t => t.Length > 0).ToArray();
            Assert.That(texts, Is.EqualTo(new[] { "#Error", "AFTER" }));
        }

        [Test]
        public async Task AFailingTypedNestedCalculatedField_PrintsError()
        {
            string rdl = Report("=IIf(Fields!Calc.Value, \"yes\", \"no\")").Replace(
                "<Fields><Field Name=\"Qty\"><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>",
                "<Fields><Field Name=\"Qty\"><DataField>Qty</DataField><TypeName>Int32</TypeName></Field><Field Name=\"Raw\"><DataField>Raw</DataField></Field><Field Name=\"Calc\"><Value>=CBool(Fields!Raw.Value)</Value></Field></Fields>");
            var data = new DataTable();
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Raw", typeof(string));
            data.Rows.Add(1, "bad");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X).Select(t => t.Text).Where(t => t.Length > 0).ToArray();
            Assert.That(texts, Is.EqualTo(new[] { "#Error", "AFTER" }));
        }

        [Test]
        public async Task AFailingStyleExpression_FallsBackToItsDefault()
        {
            var rendered = await Render(Report("ok", "<BackgroundColor>=CInt(\"bad\")</BackgroundColor>"));

            Assert.That(rendered.Texts.Where(t => t.Length > 0), Is.EqualTo(new[] { "ok", "AFTER" }));
            Assert.That(rendered.A.SI.BackgroundColor, Is.EqualTo(Color.Empty));
        }

        [Test]
        public async Task TheErrorTextSettingOff_LeavesTheFailingValueBlank()
        {
            var rendered = await Render(Report(@"=CInt(""not a number"")",
                extra: "<Custom><ExpressionErrorText>false</ExpressionErrorText></Custom>"));

            Assert.That(rendered.Texts.Where(t => t.Length > 0), Is.EqualTo(new[] { "AFTER" }));
        }
    }
}
#endif
