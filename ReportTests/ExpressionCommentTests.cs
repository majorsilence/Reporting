using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Visual Basic comments (' ...) inside an expression (ENG-33), while keeping the
    /// single-quoted strings some designer reports have always used.
    /// </summary>
    [TestFixture]
    public class ExpressionCommentTests
    {
        static string Rdl(string expression) => @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>5in</Width>
  <Body><Height>1in</Height>
    <ReportItems>
      <Textbox Name=""T""><Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>.5in</Height>
        <Value>" + expression + @"</Value></Textbox>
    </ReportItems>
  </Body>
</Report>";

		[Test]
		public async Task SmartQuotes_AreStillStrings()
		{
			var (report, html) = await RenderAsync("=“left” &amp; &quot;right&quot;");

			Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
			Assert.That(html, Does.Contain("leftright"));
		}

		static async Task<(Report Report, string Html)> RenderAsync(string expression)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            Report report = await new RDLParser(Rdl(expression)).Parse();
            await report.RunGetData();
            using var ms = new MemoryStreamGen();
            await report.RunRender(ms, OutputPresentationType.HTML);
            return (report, ms.GetText());
        }

        static string[] Tokens(string expression)
        {
            return new Lexer(expression).Lex().Cast<Token>()
                .Select(t => t.Type + ":" + t.Value).ToArray();
        }

        [Test]
        public async Task ACommentAfterAnExpression_IsIgnored()
        {
            var (report, html) = await RenderAsync(
                "=IIf(1 = 1, &quot;it's ok&quot;, &quot;bad&quot;) ' a comment = &quot;x&quot; ");

            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            Assert.That(html, Does.Contain("it's ok"));
            Assert.That(html, Does.Not.Contain("bad"));
        }

        [Test]
        public async Task ACommentAtTheStartOfALine_IsIgnored()
        {
            var (report, html) = await RenderAsync("=' a comment\n&quot;value&quot;");

            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            Assert.That(html, Does.Contain("value"));
        }

        [Test]
        public async Task ACommentContainingAnApostrophe_IsIgnored()
        {
            var (report, html) = await RenderAsync("=&quot;ok&quot; ' don't show this");

            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            Assert.That(html, Does.Contain("ok"));
            Assert.That(html, Does.Not.Contain("show"));
        }

        [Test]
        public async Task ALegacySingleQuotedString_IsStillAccepted()
        {
            var (report, html) = await RenderAsync("=Globals!PageNumber + ' of ' + Globals!TotalPages");

            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
			Assert.That(html, Does.Contain("1 of 1"));
        }

        [Test]
        public void ACommentProducesNoTokens()
        {
            string[] tokens = Tokens("=IIf(1 = 1, \"it's ok\", \"bad\") ' a comment = \"x\"");

            Assert.That(tokens, Has.None.StartsWith("OTHER:"));
			Assert.That(tokens.Count(t => t.StartsWith("QUOTE:")), Is.EqualTo(2),
				"The two double-quoted strings only; the comment contains a single quote.");
        }

        [Test]
        public void LegacySingleQuotedStrings_LexAsStrings()
        {
            string[] tokens = Tokens("=' of ' & 'x'");

            Assert.That(tokens.Count(t => t.StartsWith("QUOTE:")), Is.EqualTo(2));
            Assert.That(tokens, Has.Member("QUOTE: of "));
            Assert.That(tokens, Has.Member("QUOTE:x"));
        }
    }
}
