#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Me.Value inside a report item's expression is that item's own value, e.g. a textbox's
    /// BackgroundColor reading Me.Value (ENG-13).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class MeValueTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public MeValueTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [Test]
        public async Task MeValue_IsTheReportItemsOwnValue()
        {
            const string rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""" + Ns2008 + @""">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Shade""><DataField>Shade</DataField><TypeName>Boolean</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
      <Value>Yellow</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
    </TextRun></TextRuns></Paragraph></Paragraphs>
    <Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>200pt</Width>
    <Style><BackgroundColor>=IIf(Fields!Shade.Value, Me.Value, ""White"")</BackgroundColor></Style></Textbox>
  </ReportItems></Body>
</Report>";

            var data = new DataTable();
            data.Columns.Add("Shade", typeof(bool));
            data.Rows.Add(true);

            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            PageText text = pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .Single(t => t.Text == "Yellow");

            Assert.That(text.SI.BackgroundColor, Is.EqualTo(Color.FromName("Yellow")));
        }

        [Test]
        public async Task MeValue_InAPageHeader_IsTheHeaderTextboxOwnValue()
        {
            const string rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <Body><Height>50pt</Height><ReportItems>
    <Textbox Name=""B""><Paragraphs><Paragraph><TextRuns><TextRun><Value>Body</Value></TextRun></TextRuns></Paragraph></Paragraphs>
      <Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>200pt</Width><Style /></Textbox>
  </ReportItems></Body>
  <Page><PageHeader><Height>30pt</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>
    <Textbox Name=""H""><Paragraphs><Paragraph><TextRuns><TextRun><Value>Yellow</Value></TextRun></TextRuns></Paragraph></Paragraphs>
      <Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>200pt</Width><Style><BackgroundColor>=Me.Value</BackgroundColor></Style></Textbox>
  </ReportItems></PageHeader></Page>
</Report>";
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            PageText header = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Single(t => t.Text == "Yellow");

            Assert.That(header.SI.BackgroundColor, Is.EqualTo(Color.FromName("Yellow")));
        }
    }
}
#endif
