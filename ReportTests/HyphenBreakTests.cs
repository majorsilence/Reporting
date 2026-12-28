#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace ReportTests
{
    /// <summary>
    /// A word with a hyphen breaks after the hyphen when the line ends there, as Windows does.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class HyphenBreakTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>18cm</Width>
  <Body><Height>10cm</Height><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>3.3cm</Width>
      <Value>www.ex.example/returns-policy</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>8pt</FontSize></Style>
    </Textbox>
  </ReportItems></Body>
  <PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
  <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin>
</Report>";

        [Test]
        public async Task AWordWithAHyphen_BreaksAfterIt()
        {
            using var report = await new RDLParser(Rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            string output = Path.Combine(GeneralUtils.OutputTestsFolder().LocalPath, "HyphenBreak.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            using (var sg = new OneFileStreamGen(output, true))
                await report.RunRender(sg, OutputPresentationType.PDF);

            using var pdf = PdfPigDocument.Open(output);
            string[] words = pdf.GetPages().Single().GetWords().Select(w => w.Text).ToArray();

            Assert.That(words, Is.EqualTo(new[] { "www.ex.example/returns-", "policy" }));
        }
    }
}
#endif
