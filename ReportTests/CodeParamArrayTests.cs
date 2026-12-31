#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RoslynCode;
using NUnit.Framework;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A Code function with a ParamArray is found and called with the variable arguments
    /// packed into its final array parameter.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class CodeParamArrayTests
    {
        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            RoslynCodeCompiler.Register();
        }

        [TearDown]
        public void TearDown() => RdlEngineConfig.RegisterCodeCompiler(null);

        private const string Code = @"
Public Function [In](ByVal v As Object, ByVal ParamArray list() As Object) As Boolean
 For Each o As Object In list
  If v = o Then Return True
 Next
 Return False
End Function";

        private static string Rdl(string value) => @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>5in</Width>
  <Body><Height>1in</Height>
    <ReportItems>
      <Textbox Name=""T""><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>.5in</Height>
        <Value>" + value + @"</Value></Textbox>
    </ReportItems>
  </Body>
  <Code>" + Code + @"</Code>
</Report>";

        private static async Task<string> RenderAsync(string value)
        {
            using var report = await new RDLParser(Rdl(value)).Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.RunGetData();
            using var ms = new MemoryStreamGen();
            await report.RunRender(ms, OutputPresentationType.HTML);
            return ms.GetText();
        }

        [Test]
        public async Task ACodeMethodWithAParamArray_IsCalledWithItsVariableArguments()
        {
            string html = await RenderAsync(@"=IIf(Code.In(""a"", ""a"", ""b""), ""IN"", ""OUT"") &amp; ""/"" &amp; IIf(Code.In(""a"", ""b"", ""c"", ""d""), ""IN"", ""OUT"")");

            Assert.That(html, Does.Contain("IN/OUT"));
        }
    }
}
#endif
