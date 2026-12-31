#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A multi-value parameter is an ArrayList and its Value supports the array lookup
    /// methods BinarySearch and LastIndexOf besides Count, Contains and IndexOf.
    /// </summary>
    [TestFixture]
    public class MultiValueParameterMethodsTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(params string[] expressions)
        {
            string boxes = string.Concat(expressions.Select((e, i) =>
                $@"<Textbox Name=""T{i}""><Top>{i * 20}pt</Top><Left>0pt</Left><Height>14pt</Height><Width>200pt</Width><Value>{e}</Value></Textbox>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width><PageHeight>500pt</PageHeight><PageWidth>500pt</PageWidth>
  <ReportParameters>
    <ReportParameter Name=""M"">
      <DataType>String</DataType>
      <MultiValue>true</MultiValue>
      <DefaultValue><Values><Value>a</Value><Value>b</Value><Value>c</Value></Values></DefaultValue>
      <Prompt>M</Prompt>
    </ReportParameter>
  </ReportParameters>
  <Body><Height>300pt</Height><ReportItems>{boxes}</ReportItems></Body>
</Report>";
        }

        private static async Task<string[]> Texts(params string[] expressions)
        {
            using var report = await new RDLParser(Report(expressions)) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text))
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text)
                .ToArray();
        }

        [Test]
        public async Task MultiValueParameterValue_HasTheArrayLookupMethods()
        {
            string[] texts = await Texts(
                @"=Parameters!M.Value.Contains(""b"")",
                @"=Parameters!M.Value.IndexOf(""b"")",
                @"=Parameters!M.Value.BinarySearch(""b"")",
                @"=Parameters!M.Value.LastIndexOf(""a"")",
                @"=Parameters!M.Value.LastIndexOf(""c"")",
                @"=Parameters!M.Value.Count");

            Assert.That(texts, Is.EqualTo(new[] { "True", "1", "1", "0", "2", "3" }));
        }
    }
}
#endif
