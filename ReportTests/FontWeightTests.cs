#if NET8_0_OR_GREATER
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using UglyToad.PdfPig;

namespace ReportTests
{
    /// <summary>
    /// RDL writes a font weight either as one of the nine numbers (100 to 900) or as a weight
    /// name such as SemiBold or ExtraBold. Both reach Runtime/StyleInfo.GetFontWeight, which
    /// must map them to the W100..W900 members the renderers already understand; a number
    /// previously parsed to an undefined enum value and a name was dropped to Normal (ENG-38).
    /// </summary>
    [TestFixture]
    public class FontWeightTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition";

        private static string Textbox(string name, string text, string weight, string topCm) => $@"
      <Textbox Name=""{name}""><CanGrow>true</CanGrow>
        <Paragraphs><Paragraph><TextRuns><TextRun><Value>{text}</Value>
          <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>{weight}</FontWeight></Style>
        </TextRun></TextRuns></Paragraph></Paragraphs>
        <Top>{topCm}cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style/></Textbox>";

        private static string Report(string items) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"" xmlns:rd=""http://schemas.microsoft.com/SQLServer/reporting/reportdesigner"">
  <ReportSections><ReportSection>
    <Body><ReportItems>{items}</ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
    <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
      <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
      <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page>
  </ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        [Test]
        public async Task ANumericOrSemiBoldFontWeight_IsBold()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = Report(
                Textbox("Seven", "Seven", "700", "0") +
                Textbox("Semi", "Semi", "SemiBold", "1") +
                Textbox("Bold", "Bold", "Bold", "2") +
                Textbox("Four", "Four", "400", "3") +
                Textbox("Normal", "Normal", "Normal", "4"));
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            await report.RunGetData(null);
            using var memory = new MemoryStreamGen();
            await report.RunRender(memory, OutputPresentationType.PDF);
            using var pdf = PdfDocument.Open(((MemoryStream)memory.GetStream()).ToArray());
            var words = pdf.GetPage(1).GetWords();
            var bold = words.Where(w => w.Letters[0].FontName.Contains("Bold")).Select(w => w.Text);
            Assert.That(bold, Is.EquivalentTo(new[] { "Seven", "Semi", "Bold" }));
        }

        [TestCase("100", FontWeightEnum.W100)]
        [TestCase("200", FontWeightEnum.W200)]
        [TestCase("300", FontWeightEnum.W300)]
        [TestCase("400", FontWeightEnum.W400)]
        [TestCase("500", FontWeightEnum.W500)]
        [TestCase("600", FontWeightEnum.W600)]
        [TestCase("700", FontWeightEnum.W700)]
        [TestCase("800", FontWeightEnum.W800)]
        [TestCase("900", FontWeightEnum.W900)]
        [TestCase("Thin", FontWeightEnum.W100)]
        [TestCase("ExtraLight", FontWeightEnum.W200)]
        [TestCase("Light", FontWeightEnum.W300)]
        [TestCase("Medium", FontWeightEnum.W500)]
        [TestCase("SemiBold", FontWeightEnum.W600)]
        [TestCase("ExtraBold", FontWeightEnum.W800)]
        [TestCase("Heavy", FontWeightEnum.W900)]
        [TestCase("Normal", FontWeightEnum.Normal)]
        [TestCase("Bold", FontWeightEnum.Bold)]
        public void AFontWeightNumberOrName_MapsToItsWeight(string value, FontWeightEnum expected)
        {
            Assert.That(StyleInfo.GetFontWeight(value, FontWeightEnum.Normal), Is.EqualTo(expected));
        }
    }
}
#endif
