using Majorsilence.Pdf;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using Letter = UglyToad.PdfPig.Content.Letter;

namespace ReportTests
{
    /// <summary>
    /// A report with &lt;Custom&gt;&lt;AdvanceUnitsPerInch&gt;1440&lt;/AdvanceUnitsPerInch&gt;&lt;/Custom&gt; places
    /// its text by a width that gives each glyph a whole number of twips, as a print layout kept in
    /// twips does, and draws it at the font's own advances. The reports here ask for a coarser unit
    /// than that, so that the two widths are well apart.
    /// </summary>
    [TestFixture]
    [NonParallelizable]     // PdfFonts registrations are process-wide
    public class AdvanceUnitsTests
    {
        private const float BoxLeft = 72f, BoxWidth = 200f;
        private const int Units = 180;      // 0.4pt each

        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            PdfFonts.Reset();
            _folder = Path.Combine(Path.GetTempPath(), "rdl-advance-units-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            Assume.That(DrawnArial(), Is.Not.Null, "Arial is drawn in a font that is found");
        }

        [TearDown]
        public void TearDown()
        {
            PdfFonts.Reset();
            try { Directory.Delete(_folder, true); } catch (IOException) { }
        }

        private static TrueTypeFont Bundled(string name)
        {
            string path = Path.Combine(Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory(), name);
            Assume.That(File.Exists(path), Is.True, name + " is not bundled");
            return new TrueTypeFont(path);
        }

        // At 8.95pt, 179 twips, an "o" is 1139/2048 of that, 99.55 twips, and counts as 100.
        [TestCase("oooooooooo", false, 1000)]
        // "l" is 455/2048, 39.77 twips: 40.
        [TestCase("llll", false, 160)]
        // "T" is 1251/2048, 109.34 twips: 109; "Ta" is kerned by 227/2048, 19.84 twips: 20.
        [TestCase("Ta", false, 209)]
        [TestCase("Ta", true, 189)]
        public void GetWidthPoint_InTwips_CountsWholeOnes(string text, bool kerning, int twips)
        {
            var font = Bundled("LiberationSans-Regular.ttf");
            Assert.That(font.GetWidthPoint(text, 8.95f, kerning, null, 1440) * 20, Is.EqualTo(twips).Within(0.001));
            Assert.That(font.GetWidthPoint(text, 8.95f, kerning, null, 0), Is.EqualTo(font.GetWidthPoint(text, 8.95f, kerning, null)));
        }

        // Half a unit goes up, though 8.95 as a float is a little under 179 twips: Times' "o" is
        // half its size, 89.5 twips.
        [Test]
        public void GetWidthPoint_InTwips_RoundsAHalfUp()
        {
            var font = Bundled("LiberationSerif-Regular.ttf");
            Assume.That(font.GetAdvanceWidth(font.GetGlyphId('o')) * 2, Is.EqualTo(font.UnitsPerEm));
            Assert.That(font.GetWidthPoint("oo", 8.95f, false, null, 1440) * 20, Is.EqualTo(180).Within(0.001));
        }

        // In a font of 1000 units an em, 340 of them at 8.75pt, 175 twips, are 59.5 twips, which a product of
        // doubles is a little under. Every half goes up.
        [Test]
        public void GetWidthPoint_InTwips_IsExact()
        {
            var font = new TrueTypeFont(Path.Combine(AppContext.BaseDirectory, "Fonts", "NotoSansDevanagari-Regular.ttf"));
            var glyphs = Enumerable.Range(0x20, 0x5F).Concat(Enumerable.Range(0x904, 0x6C)).Where(c => font.GetGlyphId(c) != 0).ToList();
            Assume.That(font.UnitsPerEm, Is.EqualTo(1000));
            var wrong = new List<string>();
            for (int twips = 120; twips <= 480; twips += 5)
                foreach (int c in glyphs)
                {
                    decimal exact = Math.Floor(font.GetAdvanceWidth(font.GetGlyphId(c)) * twips / 1000m + 0.5m);
                    if (Math.Abs(font.GetWidthPoint(((char)c).ToString(), twips / 20f, false, null, 1440) * 20 - (float)exact) > 0.01f)
                        wrong.Add($"U+{c:X4} at {twips / 20m}pt");
                }
            Assert.That(wrong, Is.Empty);
        }

        // A line that is placed by less than the box's width and drawn wider than it is cut at its sides still.
        [TestCase(44.6f, true)]
        [TestCase(45.6f, false)]
        public async Task ALineDrawnWiderThanItsBox_IsCut(float width, bool cut)
        {
            const string text = "ssssssssss";       // each 4.5pt, placed by 4.4pt
            Assume.That(Drawn(text), Is.EqualTo(45f).Within(0.05f));
            Assume.That(Placed(text), Is.EqualTo(44f).Within(0.05f));
            string rdl = Rdl(text, "", Units).Replace($"<Width>{BoxWidth}pt</Width><Height>40pt</Height>", $"<Width>{width}pt</Width><Height>11pt</Height>")
                .Replace("<CanGrow>true</CanGrow>", "<CanGrow>false</CanGrow>");
            using var report = await new RDLParser(rdl) { Folder = _folder }.Parse();
            await report.RunGetData(null);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, OutputPresentationType.PDF);
            using var pdf = PdfPigDocument.Open(((MemoryStream)sg.GetStream()).ToArray());
            var page = pdf.GetPage(1);
            Assert.That(string.Concat(page.Letters.Select(l => l.Value)), Is.EqualTo(text));
            Assert.That(page.Operations.OfType<UglyToad.PdfPig.Graphics.Operations.PathConstruction.AppendRectangle>()
                .Any(r => Math.Abs((double)r.LowerLeftX - BoxLeft) < 0.05 && Math.Abs((double)r.Width - width) < 0.05), Is.EqualTo(cut));
        }

        // Every space takes as many whole units as the others, and the last ones the odd units.
        [TestCase(930, 17, 4, 216)]
        [TestCase(930, 17, 5, 270)]
        [TestCase(930, 17, 6, 325)]
        [TestCase(930, 17, 17, 930)]
        [TestCase(5, 0, 0, 0)]
        public void SpreadUnits_GivesTheOddOnesToTheLastSpaces(int spare, int spaces, int passed, int expected) =>
            Assert.That(RenderPdf_Raw.SpreadUnits(spare, spaces, passed), Is.EqualTo(expected));

        // ── reports ───────────────────────────────────────────────────────────

        private static string Rdl(string value, string style, int units) => $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
              <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
              <LeftMargin>1in</LeftMargin><RightMargin>1in</RightMargin>
              <TopMargin>1in</TopMargin><BottomMargin>1in</BottomMargin>
              <Width>6.5in</Width>
              {(units > 0 ? $"<Custom><AdvanceUnitsPerInch>{units}</AdvanceUnitsPerInch></Custom>" : "")}
              <Body>
                <Height>2in</Height>
                <ReportItems>
                  <Textbox Name="T">
                    <Top>0in</Top><Left>0in</Left><Width>{BoxWidth}pt</Width><Height>40pt</Height>
                    <Value>{value}</Value><CanGrow>true</CanGrow>
                    <Style><FontFamily>Arial</FontFamily><FontSize>9pt</FontSize>{style}
                      <PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight>
                      <PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom></Style>
                  </Textbox>
                </ReportItems>
              </Body>
            </Report>
            """;

        private async Task<List<Letter>> Letters(string value, string style, int units)
        {
            using var report = await new RDLParser(Rdl(value, style, units)) { Folder = _folder }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            await report.RunGetData(null);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, OutputPresentationType.PDF);
            using var pdf = PdfPigDocument.Open(((MemoryStream)sg.GetStream()).ToArray());
            return pdf.GetPage(1).Letters.ToList();
        }

        private static TrueTypeFont DrawnArial() => RenderPdf_Raw.DrawnFont("Arial", false, false);

        private static float Drawn(string text) => DrawnArial().GetWidthPoint(text, 9f);
        private static float Placed(string text) => DrawnArial().GetWidthPoint(text, 9f, false, null, Units);

        private static double X(Letter letter) => letter.StartBaseLine.X - BoxLeft;

        [TestCase("Right", 1f, "")]
        [TestCase("Center", 0.5f, "")]
        [TestCase("Right", 1f, "<Format>html</Format>")]
        [TestCase("Center", 0.5f, "<Format>html</Format>")]
        public async Task AlignedText_StartsByThePlacedWidth(string align, float share, string format)
        {
            const string text = "loosely";
            Assume.That(Math.Abs(Placed(text) - Drawn(text)), Is.GreaterThan(0.3f));
            string style = $"<TextAlign>{align}</TextAlign>{format}";

            var placed = await Letters(text, style, Units);
            var plain = await Letters(text, style, 0);

            Assert.Multiple(() =>
            {
                Assert.That(X(placed[0]), Is.EqualTo((BoxWidth - Placed(text)) * share).Within(0.05));
                Assert.That(X(plain[0]), Is.EqualTo((BoxWidth - Drawn(text)) * share).Within(0.05), "without the option");
                Assert.That(X(placed[^1]) - X(placed[0]), Is.EqualTo(X(plain[^1]) - X(plain[0])).Within(0.02), "drawn as wide");
            });
        }

        // The run after a change of style starts where the placed width of the one before it ends.
        [Test]
        public async Task HtmlRun_StartsWhereThePlacedOneBeforeItEnds()
        {
            const string first = "loosely loosely ";
            Assume.That(Math.Abs(Placed(first) - Drawn(first)), Is.GreaterThan(0.3f));
            const string value = "loosely loosely &lt;b&gt;bold&lt;/b&gt; end", html = "<Format>html</Format>";
            var placed = await Letters(value, html, Units);
            var plain = await Letters(value, html, 0);

            Letter Bold(List<Letter> letters) => letters.First(l => l.Value == "b");
            Assert.Multiple(() =>
            {
                Assert.That(X(Bold(placed)), Is.EqualTo(Placed(first)).Within(0.05));
                Assert.That(X(Bold(plain)), Is.EqualTo(Drawn(first)).Within(0.05), "without the option");
            });
        }

        // A justified line shares out what its placed width leaves, in whole units, and draws its
        // words at the font's own advances, so its last word ends by the difference off the edge.
        [TestCase("")]
        [TestCase("<Format>html</Format>")]
        public async Task JustifiedLine_SharesWhatThePlacedWidthLeaves(string format)
        {
            const string line = "loosely spelled words follow loosely";
            string value = line + " " + string.Join(" ", Enumerable.Repeat("spelled", 6));
            var letters = await Letters(value, $"<TextAlign>Justified</TextAlign>{format}", Units);

            double top = letters.Max(l => l.StartBaseLine.Y);
            var first = letters.Where(l => Math.Abs(l.StartBaseLine.Y - top) < 1 && l.Value != " ").ToList();
            string onLine = string.Concat(first.Select(l => l.Value));
            string whole = "";      // the words the line holds, with their spaces
            foreach (string word in value.Split(' '))
                if (whole.Replace(" ", "").Length < onLine.Length) whole += (whole.Length > 0 ? " " : "") + word;
            Assert.That(whole.Replace(" ", ""), Is.EqualTo(onLine), "the line's words, whole and in order");

            int spaces = whole.Count(c => c == ' ');
            int spare = (int)Math.Round((BoxWidth - Placed(whole)) * Units / 72);
            Assume.That(spare, Is.GreaterThan(0));
            Assert.Multiple(() =>
            {
                int letter = 0, passed = 0;
                for (int i = 0; i < whole.Length; i++)
                {
                    if (whole[i] == ' ') { passed++; continue; }
                    if (i == 0 || whole[i - 1] == ' ')
                        Assert.That(X(first[letter]), Is.EqualTo(Drawn(whole[..i]) + RenderPdf_Raw.SpreadUnits(spare, spaces, passed) * 72f / Units).Within(0.05),
                            $"the word after space {passed}");
                    letter++;
                }
            });
        }

        // The option places lines; it does not break them elsewhere.
        [TestCase("")]
        [TestCase("<Format>html</Format>")]
        public async Task Lines_BreakAsTheyDoWithoutIt(string format)
        {
            string value = string.Join(" ", Enumerable.Repeat("loosely spelled words", 9));
            string[] Lines(List<Letter> letters) => letters.Where(l => l.Value != " ")
                .GroupBy(l => Math.Round(l.StartBaseLine.Y)).Select(g => string.Concat(g.Select(l => l.Value))).ToArray();

            Assert.That(Lines(await Letters(value, format, Units)), Is.EqualTo(Lines(await Letters(value, format, 0))));
        }
    }
}
