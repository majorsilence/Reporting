#if NET8_0_OR_GREATER
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ReportTests
{
    /// <summary>
    /// A 2008 Textbox keeps its paragraphs and text runs: each run keeps its own font, size and
    /// weight, paragraphs keep their alignment and indentation, and lists keep their marks.
    /// Plain consumers (exports, Me, ReportItems) still read the joined text.
    /// </summary>
    [TestFixture]
    public class TextRunTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string reportItems) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields>
    <Field Name=""Name""><DataField>Name</DataField></Field>
    <Field Name=""Qty""><DataField>Qty</DataField></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>
    {reportItems}
  </ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        private static string Textbox(string name, string paragraphs, string top = "0cm") => $@"
    <Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs>{paragraphs}</Paragraphs><Top>{top}</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width><Style /></Textbox>";

        private static string Run(string value, string style = "", string markup = "") =>
            $"<TextRun><Value>{System.Security.SecurityElement.Escape(value)}</Value>{markup}<Style>{style}</Style></TextRun>";

        private static async Task<Report> Parse(string rdl, string rowName = null, int qty = 0)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            if (rowName != null)
            {
                var data = new System.Data.DataTable();
                data.Columns.Add("Name", typeof(string));
                data.Columns.Add("Qty", typeof(int));
                data.Rows.Add(rowName, qty);
                await report.DataSets["Data"].SetData(data);
            }
            await report.RunGetData(null);
            return report;
        }

        private static async Task<UglyToad.PdfPig.Content.Page[]> Pdf(string rdl, string name, string rowName = null, int qty = 0)
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);
            string output = Path.Combine(outputFolder.LocalPath, name + "_" + Guid.NewGuid().ToString("N") + ".pdf");
            using (var report = await Parse(rdl, rowName, qty))
            {
                report.Folder = outputFolder.LocalPath;
                using var sg = new OneFileStreamGen(output, true);
                await report.RunRender(sg, OutputPresentationType.PDF);
            }
            using var pdf = PdfDocument.Open(output);
            var pages = pdf.GetPages().ToArray();
            File.Delete(output);
            return pages;
        }

        [Test]
        public async Task TextRuns_KeepTheirOwnTextAndStyle()
        {
            string runs = Textbox("A", "<Paragraph><TextRuns>" +
                Run("Alpha", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" (second", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Bold", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>") +
                Textbox("B", "<Paragraph><TextRuns>" +
                Run("Small", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Big", "<FontFamily>Arial</FontFamily><FontSize>20pt</FontSize>") +
                "</TextRuns></Paragraph>", "1cm");

            var page = (await Pdf(Report(runs), "TextRuns")).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();
            Letter[] letters = page.Letters.ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(words, Does.Contain("Alpha").And.Contain("(secondBold"));
                Assert.That(letters.First(l => l.Value == "B" && l.PointSize < 15).FontName, Does.Contain("Bold"));
                Assert.That(letters.First(l => l.Value == "S").PointSize, Is.EqualTo(10).Within(0.1));
                Assert.That(letters.Where(l => l.Value == "g").Select(l => l.PointSize), Has.Some.EqualTo(20).Within(0.1));
            });
        }

        [Test]
        public async Task ListParagraphs_HaveTheirNumbersAndBullets()
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("alpha") + "</TextRuns><ListStyle>Numbered</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("beta") + "</TextRuns><ListStyle>Numbered</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("gamma") + "</TextRuns><ListStyle>Bulleted</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>";

            var page = (await Pdf(Report(Textbox("A", paragraphs)), "ListParagraphs")).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();

            Assert.That(words, Is.EqualTo(new[] { "1.", "alpha", "2.", "beta", "\u2022", "gamma" }));
        }

        [Test]
        public async Task NestedList_KeepsOuterNumbersAcrossNumberedAndBulletedChildren()
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("alpha") + "</TextRuns><ListStyle>Numbered</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("beta") + "</TextRuns><ListStyle>Numbered</ListStyle><ListLevel>2</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("gamma") + "</TextRuns><ListStyle>Numbered</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("delta") + "</TextRuns><ListStyle>Bulleted</ListStyle><ListLevel>2</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("epsilon") + "</TextRuns><ListStyle>Numbered</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>";
            var page = (await Pdf(Report(Textbox("A", paragraphs)), "NestedLists")).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();
            Assert.That(words, Is.EqualTo(new[] { "1.", "alpha", "1.", "beta", "2.", "gamma", "\u2022", "delta", "3.", "epsilon" }));
        }

        [Test]
        public async Task HtmlOutput_KeepsRichMarkup()
        {
            string runs = Textbox("A", "<Paragraph><TextRuns>" +
                Run("Alpha", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Bold", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>");

            using var ms = new MemoryStreamGen();
            using (var report = await Parse(Report(runs)))
            {
                await report.RunRender(ms, OutputPresentationType.HTML);
            }
            string html = ms.GetText();

            Assert.That(html, Does.Contain("Alpha"));
            Assert.That(html, Does.Contain("font-weight:bold"));
            Assert.That(html, Does.Not.Contain("&lt;span"));
        }

        [Test]
        public async Task PlainExport_StillGetsTheJoinedText()
        {
            string runs = Textbox("A", "<Paragraph><TextRuns>" +
                Run("Alpha", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" (second", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Bold", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>");

            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);
            string output = Path.Combine(outputFolder.LocalPath, "TextRuns_" + Guid.NewGuid().ToString("N") + ".csv");
            using (var report = await Parse(Report(runs)))
            {
                report.Folder = outputFolder.LocalPath;
                using var sg = new OneFileStreamGen(output, true);
                await report.RunRender(sg, OutputPresentationType.CSV);
            }
            string csv = File.ReadAllText(output);
            File.Delete(output);

            Assert.That(csv, Does.Contain("Alpha (secondBold"));
            Assert.That(csv, Does.Not.Contain("<span"));
        }

        [Test]
        public async Task AnEmptyParagraph_KeepsItsLine()
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("One", "<FontSize>10pt</FontSize><FontWeight>Normal</FontWeight>") + "</TextRuns><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("", "<FontSize>10pt</FontSize>") + "</TextRuns><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("Two", "<FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") + "</TextRuns><Style /></Paragraph>";

            var page = (await Pdf(Report(Textbox("A", paragraphs)), "EmptyParagraph")).Single();
            Letter one = page.Letters.First(l => l.Value == "O");
            Letter two = page.Letters.First(l => l.Value == "T");

            Assert.That(one.StartBaseLine.Y - two.StartBaseLine.Y, Is.GreaterThan(20f));
        }

        [Test]
        public async Task ParagraphAlignmentIndentAndSpacing_AreKept()
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("Centered", "<FontSize>10pt</FontSize><FontWeight>Normal</FontWeight>") + "</TextRuns><Style><TextAlign>Center</TextAlign></Style></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("Indented", "<FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") + "</TextRuns><LeftIndent>20pt</LeftIndent><SpaceBefore>8pt</SpaceBefore><Style><TextAlign>Left</TextAlign></Style></Paragraph>";

            string rdl = Report(Textbox("A", paragraphs));
            using var report = await Parse(rdl);
            var pages = await report.BuildPages();
            var box = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await box.Build(pages.G);
            var runs = box.Cast<PageItem>().OfType<PageText>().Where(t => t.Text.Trim().Length > 0).ToArray();
            PageText centered = runs.First(t => t.Text.Contains("Centered"));
            PageText indented = runs.First(t => t.Text.Contains("Indented"));

            Assert.Multiple(() =>
            {
                Assert.That(centered.X, Is.GreaterThan(box.X + 100f), "the first paragraph is centred");
                Assert.That(indented.X - box.X, Is.EqualTo(20f).Within(0.5f), "the left indent");
                Assert.That(indented.Y - centered.Y, Is.GreaterThan(18f), "the space before the second paragraph");
            });
        }

        [Test]
        public async Task ExpressionRuns_AreEscapedAndFormatted()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("Value: ") +
                Run("=Fields!Name.Value", "<FontWeight>Bold</FontWeight>") +
                Run(" Qty ") +
                Run("=Fields!Qty.Value", "<Format>0.0</Format>") +
                "</TextRuns><Style /></Paragraph>";

            var page = (await Pdf(Report(Textbox("A", paragraphs)), "ExpressionRuns", "<b>A&B</b>", 12)).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();

            Assert.That(words, Does.Contain("<b>A&B</b>").And.Contain("12.0"));
        }

        [Test]
        public async Task MixedHtmlAndPlainRuns_KeepMarkupAndEscapeThePlainPart()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("<b>Bold</b>", markup: "<MarkupType>HTML</MarkupType>") +
                Run(" <i>plain</i>") +
                "</TextRuns><Style /></Paragraph>";

            using var report = await Parse(Report(Textbox("A", paragraphs)));
            var pages = await report.BuildPages();
            var box = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await box.Build(pages.G);
            var runs = box.Cast<PageItem>().OfType<PageText>().Where(t => t.Text.Trim().Length > 0).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(runs.Any(r => r.Text.Contains("Bold") && r.SI.FontWeight >= FontWeightEnum.Bold), "the HTML run is bold");
                Assert.That(runs.Any(r => r.Text.Contains("<i>plain</i>")), "the plain run is escaped, not markup");
            });
        }

        [Test]
        public async Task PlainRunsInHtml_KeepLeadingSpaces()
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("  Alpha", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Beta", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            using var report = await Parse(Report(Textbox("A", paragraphs)));
            var pages = await report.BuildPages();
            var box = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await box.Build(pages.G);
            var runs = box.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
            Assert.That(runs.Any(r => r.Text.StartsWith("  Alpha")), Is.True, string.Join("|", runs.Select(r => r.Text)));
        }

        [Test]
        public async Task ExpressionPlainRunInHtml_KeepsLeadingSpaces()
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("=Fields!Name.Value", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Beta", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            using var report = await Parse(Report(Textbox("A", paragraphs)), "  Gamma");
            var pages = await report.BuildPages();
            var box = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await box.Build(pages.G);
            var runs = box.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
            Assert.That(runs.Any(r => r.Text.StartsWith("  Gamma")), Is.True, string.Join("|", runs.Select(r => r.Text)));
        }

        [TestCase("")]
        [TestCase("Zed\n")]
        public async Task ExpressionValuedRunBeforeLeadingSpaces_KeepsThem(string previous)
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("=Fields!Name.Value", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("  Alpha", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            using var report = await Parse(Report(Textbox("A", paragraphs)), previous);
            var pages = await report.BuildPages();
            var box = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await box.Build(pages.G);
            var runs = box.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
            Assert.That(runs.Any(r => r.Text.StartsWith("  Alpha")), Is.True, string.Join("|", runs.Select(r => r.Text)));
        }

        [Test]
        public async Task ListStyleNone_IsPlainTextWithoutABullet()
        {
            string paragraphs = "<Paragraph><TextRuns>" + Run("Plain") + "</TextRuns><ListStyle>None</ListStyle><Style /></Paragraph>";
            var page = (await Pdf(Report(Textbox("A", paragraphs)), "ListNone")).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();
            Assert.That(words, Is.EqualTo(new[] { "Plain" }));
        }

        [Test]
        public async Task RichNumericGeneralAlignment_StaysRightAligned()
        {
            string paragraphs = "<Paragraph><LeftIndent>10pt</LeftIndent><TextRuns>" +
                Run("=Fields!Qty.Value", "<FontSize>10pt</FontSize>") +
                "</TextRuns></Paragraph>";
            string box = Textbox("A", paragraphs).Replace("<Style />", "<Style><TextAlign>General</TextAlign></Style>");
            var page = (await Pdf(Report(box), "GeneralAlign", "R", 12)).Single();
            Assert.That(page.Letters.First(l => l.Value == "1").StartBaseLine.X, Is.GreaterThan(300));
        }

        [Test]
        public async Task RichRuns_KeepConditionalColorAndEffectiveLanguage()
        {
            string paragraphs = "<Paragraph><LeftIndent>10pt</LeftIndent><TextRuns>" +
                Run("=Fields!Qty.Value", "<Format>N2</Format><Color>=\"Red\"</Color>") +
                "</TextRuns></Paragraph>";
            string box = Textbox("A", paragraphs).Replace("<Style />", "<Style><Language>de-DE</Language></Style>");
            using var ms = new MemoryStreamGen();
            using (var report = await Parse(Report(box), "R", 1234))
            {
                await report.RunRender(ms, OutputPresentationType.HTML);
            }
            string html = ms.GetText();
            Assert.That(html, Does.Contain("1.234,00"));
            Assert.That(html, Does.Contain("color:#ff0000").IgnoreCase);
        }

        [Test]
        public async Task NestedDivision_KeepsOuterParagraphSpaceAfter()
        {
            string paragraphs = "<Paragraph><SpaceAfter>20pt</SpaceAfter><TextRuns>" +
                Run("=Fields!Name.Value", "", "<MarkupType>HTML</MarkupType>") +
                "</TextRuns></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("After") + "</TextRuns></Paragraph>";
            var page = (await Pdf(Report(Textbox("A", paragraphs)), "NestedDivSpaceAfter", "<div>Inner</div>")).Single();
            var inner = page.Letters.First(l => l.Value == "I");
            var after = page.Letters.First(l => l.Value == "A");
            Assert.That(inner.StartBaseLine.Y - after.StartBaseLine.Y, Is.GreaterThan(20f));
        }

        [Test]
        public async Task RichRuns_EvaluateStatefulCodeOncePerRow()
        {
            const string code = "Function NextValue() As Integer\r\n    Return 1\r\nEnd Function";
            int counter = 0;
            RdlEngineConfig.RegisterPrecompiledCode(RdlCodeHash.Compute(code),
                _ => new RdlCodeFunctions().Add("NextValue", args => ++counter));
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("=Code.NextValue()", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                Run("=Code.NextValue()", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                "</TextRuns></Paragraph>";
            string rdl = Report(Textbox("A", paragraphs)).Replace("<Language>en-US</Language>",
                "<Code>" + System.Security.SecurityElement.Escape(code) + "</Code><Language>en-US</Language>");
            var page = (await Pdf(rdl, "RunOnceShared")).Single();
            Assert.That(string.Join("", page.GetWords().Select(w => w.Text)), Does.Contain("12"));
            Assert.That(counter, Is.EqualTo(2));
        }

        [Test]
        public async Task RunsWithoutStyle_UseDefaultsNotFirstRunStyle()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("First", "<FontFamily>Courier New</FontFamily><FontSize>20pt</FontSize><TextDecoration>Underline</TextDecoration><Color>Red</Color>") +
                Run("Second", "<FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            var page = (await Pdf(Report(Textbox("A", paragraphs)), "MixedRunDefaults")).Single();
            var second = page.Letters.First(l => l.Value == "S");
            Assert.That(second.FontName, Does.Not.Contain("Courier"));
            Assert.That(second.PointSize, Is.EqualTo(10).Within(0.1));
        }

        [Test]
        public async Task RunFontSizeExpression_LeavesTextVisible()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("Visible", "<FontSize>=10+2</FontSize>") +
                "</TextRuns></Paragraph>";
            var page = (await Pdf(Report(Textbox("A", paragraphs)), "FontSizeExpression")).Single();
            Assert.That(page.GetWords().Select(w => w.Text), Does.Contain("Visible"));
        }

        [Test]
        public async Task ListParagraphLayout_AppliesIndentAndSpaceBefore()
        {
            string paragraphs = "<Paragraph><TextRuns>" + Run("Item") + "</TextRuns><ListStyle>Numbered</ListStyle><ListLevel>1</ListLevel>" +
                "<LeftIndent>60pt</LeftIndent><SpaceBefore>24pt</SpaceBefore><Style /></Paragraph>";
            using var report = await Parse(Report(Textbox("A", paragraphs)));
            var pages = await report.BuildPages();
            var box = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await box.Build(pages.G);
            var runs = box.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
            var marker = runs.Single(r => r.Text.Trim() == "1.");
            var text = runs.Single(r => r.Text.Trim() == "Item");
            Assert.That(marker.X - box.X, Is.GreaterThanOrEqualTo(71f), "the list starts at its left indent");
            Assert.That(text.X - box.X, Is.GreaterThanOrEqualTo(89f), "the item text follows the marker");
            Assert.That(marker.Y - box.Y, Is.GreaterThanOrEqualTo(23f), "space before the item");
        }

        [Test]
        public async Task ExpressionWeightAndFormat_AreEvaluatedInRichText()
        {
            string paragraphs = "<Paragraph><LeftIndent>10pt</LeftIndent><TextRuns>" +
                Run("=Fields!Qty.Value", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><Format>=\"0.00\"</Format><FontWeight>Normal</FontWeight>") +
                Run("=Fields!Name.Value", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>=\"Bold\"</FontWeight>") +
                "</TextRuns></Paragraph>";
            var page = (await Pdf(Report(Textbox("A", paragraphs)), "ExpressionStyle", "Zed", 12)).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();
            Assert.That(words, Does.Contain("12.00Zed"));
            Assert.That(page.Letters.Where(l => l.Value == "1").All(l => !l.FontName.Contains("Bold")), Is.True);
            Assert.That(page.Letters.Where(l => l.Value == "Z").All(l => l.FontName.Contains("Bold")), Is.True);
        }

        [Test]
        public async Task SemiBoldExpressionWeight_IsApplied()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("First", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("=Fields!Name.Value", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>=\"SemiBold\"</FontWeight>") +
                "</TextRuns></Paragraph>";
            var page = (await Pdf(Report(Textbox("A", paragraphs)), "SemiBold", "Semi", 1)).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();
            Assert.That(string.Join(" ", words), Does.Contain("Semi"));
            Assert.That(page.Letters.Where(l => l.Value == "S").All(l => l.FontName.Contains("Bold")), Is.True);
        }

        [Test]
        public async Task FractionalRunFontSize_IsReadInvariant()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("Normal", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Small", "<FontFamily>Arial</FontFamily><FontSize>8.25pt</FontSize>") +
                "</TextRuns></Paragraph>";
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var page = (await Pdf(Report(Textbox("A", paragraphs)), "FractionalSize")).Single();
                Assert.That(string.Join(" ", page.GetWords().Select(w => w.Text)), Does.Contain("Small"));
                Assert.That(page.Letters.Where(l => l.Value == "S").Select(l => l.PointSize), Has.All.EqualTo(8.25).Within(0.1));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Test]
        public async Task ExpressionHtmlRun_IsSanitizedInHtmlOutput()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("Safe", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("=Fields!Name.Value", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>", "<MarkupType>HTML</MarkupType>") +
                "</TextRuns></Paragraph>";
            string box = $"<Textbox Name=\"A\"><CanGrow>true</CanGrow><Paragraphs>{paragraphs}</Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width><Style /></Textbox>";
            using var ms = new MemoryStreamGen();
            using (var report = await Parse(Report(box), "<b>Bold</b><img src=x onerror=alert(1)>"))
                await report.RunRender(ms, OutputPresentationType.HTML);
            string html = ms.GetText();
            Assert.That(html, Does.Contain("Bold"));
            Assert.That(html, Does.Not.Contain("onerror"));
            Assert.That(html, Does.Not.Contain("<img"));
        }

        [Test]
        public async Task ExpressionFontWeight_IsMappedAndNotInjected()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("First", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Weighted", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>=Fields!Name.Value</FontWeight>") +
                "</TextRuns></Paragraph>";
            using var ms = new MemoryStreamGen();
            using (var report = await Parse(Report(Textbox("A", paragraphs)), "\"><img src=x onerror=alert(1)>"))
                await report.RunRender(ms, OutputPresentationType.HTML);
            string html = ms.GetText();
            Assert.That(html, Does.Not.Contain("onerror"));
            Assert.That(html, Does.Not.Contain("<img"));
        }

        [Test]
        public async Task SingleHtmlMarkupRun_IsSanitizedInHtmlOutput()
        {
            string box = "<Textbox Name=\"A\"><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>&lt;b&gt;Bold&lt;/b&gt;&lt;img src=x onerror=alert(1)&gt;</Value><MarkupType>HTML</MarkupType><Style /></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width><Style /></Textbox>";
            using var ms = new MemoryStreamGen();
            using (var report = await Parse(Report(box)))
                await report.RunRender(ms, OutputPresentationType.HTML);
            string html = ms.GetText();
            Assert.That(html, Does.Contain("Bold"));
            Assert.That(html, Does.Not.Contain("onerror"));
            Assert.That(html, Does.Not.Contain("<img"));
        }

        [Test]
        public async Task ListLevel_IndentsNestedListAndNoneParagraphs()
        {
            string paragraphs =
                "<Paragraph><TextRuns>" + Run("One") + "</TextRuns><ListStyle>Bulleted</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("Two") + "</TextRuns><ListStyle>Bulleted</ListStyle><ListLevel>2</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("PlainOne") + "</TextRuns><ListStyle>None</ListStyle><ListLevel>1</ListLevel><Style /></Paragraph>" +
                "<Paragraph><TextRuns>" + Run("PlainTwo") + "</TextRuns><ListStyle>None</ListStyle><ListLevel>2</ListLevel><Style /></Paragraph>";
            using var report = await Parse(Report(Textbox("A", paragraphs)));
            var pages = await report.BuildPages();
            var html = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).ToArray();
            float X(string text) => runs.First(r => r.Text.Contains(text)).X;
            Assert.That(X("Two"), Is.GreaterThan(X("One")));
            Assert.That(X("PlainTwo"), Is.GreaterThan(X("PlainOne")));
        }

        [Test]
        public async Task ListWithLineHeight_FirstItemStartsAtTheTop()
        {
            string paragraphs = "<Paragraph><TextRuns>" + Run("Item") + "</TextRuns><ListStyle>Bulleted</ListStyle><ListLevel>1</ListLevel><Style><LineHeight>12pt</LineHeight></Style></Paragraph>";
            string box = $"<Textbox Name=\"A\"><CanGrow>true</CanGrow><Paragraphs>{paragraphs}</Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width><Style /></Textbox>";
            using var report = await Parse(Report(box));
            var pages = await report.BuildPages();
            var html = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var marker = html.Cast<PageItem>().OfType<PageText>().Skip(1).First();
            Assert.That(marker.Y, Is.EqualTo(html.Y).Within(0.1f));
        }

        [Test]
        public async Task HtmlHeight_IsMeasuredWithoutABoxStyle()
        {
            string paragraphs = "<Paragraph><SpaceBefore>36pt</SpaceBefore><TextRuns>" +
                Run("Alpha") +
                Run("Beta", "<FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            string box = $"<Textbox Name=\"A\"><CanGrow>true</CanGrow><Paragraphs>{paragraphs}</Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width></Textbox>";
            using var report = await Parse(Report(box));
            var pages = await report.BuildPages();
            var html = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            Assert.That(html.H, Is.GreaterThan(35f));
        }

        [Test]
        public async Task AdjacentPlainRuns_AllowAWordBreakBetweenThem()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("Hello", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" world", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            string box = $"<Textbox Name=\"A\"><CanGrow>true</CanGrow><Paragraphs>{paragraphs}</Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>1.6cm</Width><Style /></Textbox>";
            using var report = await Parse(Report(box));
            var pages = await report.BuildPages();
            var html = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).ToArray();
            var hello = runs.First(r => r.Text.Contains("Hello"));
            var world = runs.First(r => r.Text.Contains("world"));
            Assert.That(world.Y, Is.GreaterThan(hello.Y), "the space between the runs can break");
        }

        [Test]
        public async Task EmptyExpressionBetweenText_KeepsWordBreak()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("Hello", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("=Fields!Name.Value", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" world", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            string box = $"<Textbox Name=\"A\"><CanGrow>true</CanGrow><Paragraphs>{paragraphs}</Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>1.6cm</Width><Style /></Textbox>";
            using var report = await Parse(Report(box), "");
            var pages = await report.BuildPages();
            var html = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).ToArray();
            var hello = runs.First(r => r.Text.Contains("Hello"));
            var world = runs.First(r => r.Text.Contains("world"));
            Assert.That(world.Y, Is.GreaterThan(hello.Y), "the space after the empty expression can break");
        }

        [Test]
        public async Task AllowOverflowKeepsHtmlLinesBeyondTheBoxHeight()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("one two three four five six", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" seven eight nine ten", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            string box = $"<Textbox Name=\"A\"><Custom><OmittedCanGrowOverflow>true</OmittedCanGrowOverflow></Custom><Paragraphs>{paragraphs}</Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>10pt</Height><Width>3cm</Width><Style /></Textbox>";
            using var report = await Parse(Report(box));
            var pages = await report.BuildPages();
            var html = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var text = string.Concat(html.Cast<PageItem>().OfType<PageText>().Skip(1).Select(t => t.Text));
            Assert.That(text, Does.Contain("ten"));
        }

        [Test]
        public async Task HtmlLinesBeyondTheBoxHeightAreClippedWithoutOptIn()
        {
            string paragraphs = "<Paragraph><TextRuns>" +
                Run("one two three four five six", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" seven eight nine ten", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>";
            string box = $"<Textbox Name=\"A\"><Paragraphs>{paragraphs}</Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>10pt</Height><Width>3cm</Width><Style /></Textbox>";
            using var report = await Parse(Report(box));
            var pages = await report.BuildPages();
            var html = pages.Cast<Majorsilence.Reporting.Rdl.Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var text = string.Concat(html.Cast<PageItem>().OfType<PageText>().Skip(1).Select(t => t.Text));
            Assert.That(text, Does.Not.Contain("ten"));
        }

        [Test]
        public async Task ReportItemsReference_ReadsThePlainText()
        {
            string runs = Textbox("A", "<Paragraph><TextRuns>" +
                Run("Alpha", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" (second", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run("Bold", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><FontWeight>Bold</FontWeight>") +
                "</TextRuns></Paragraph>") +
                Textbox("B", "<Paragraph><TextRuns><TextRun><Value>=ReportItems!A.Value</Value><Style /></TextRun></TextRuns></Paragraph>", "2cm");

            var page = (await Pdf(Report(runs), "TextRunsReference")).Single();
            var words = page.GetWords().Select(w => w.Text).ToArray();

            Assert.That(words.Count(w => w == "Alpha"), Is.EqualTo(2));
            Assert.That(words.Count(w => w == "(secondBold"), Is.EqualTo(2));
            Assert.That(words, Has.None.Contains("<"));
        }
    }
}
#endif
