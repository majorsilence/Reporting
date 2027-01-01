using Majorsilence.Pdf;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using Letter = UglyToad.PdfPig.Content.Letter;

namespace ReportTests
{
    /// <summary>
    /// A report with &lt;Custom&gt;&lt;KerningByStretch&gt;true&lt;/KerningByStretch&gt;&lt;/Custom&gt; beside Kerning
    /// and AdvanceUnitsPerInch kerns a stretch of letters, digits or punctuation at a time, not across
    /// the end of one, and not at all in a stretch with a ligature of its font's in it. The font here is
    /// Liberation Sans, which has pairs and no ligatures, and the same with ligatures added.
    /// </summary>
    [TestFixture]
    [NonParallelizable]     // PdfFonts registrations are process-wide
    public class KerningStretchTests
    {
        private const float BoxLeft = 72f, BoxWidth = 200f, Size = 8.95f;
        private const string Family = "Stretch Test Sans";
        private const int Units = 1440;

        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            PdfFonts.Reset();
            _folder = Path.Combine(Path.GetTempPath(), "rdl-kerning-stretch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            PdfFonts.Reset();
            try { Directory.Delete(_folder, true); } catch (IOException) { }
        }

        private static string SansPath()
        {
            string path = Path.Combine(Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory(), "LiberationSans-Regular.ttf");
            Assume.That(File.Exists(path), Is.True, "Liberation Sans is not bundled");
            return path;
        }

        private static TrueTypeFont Sans() => new TrueTypeFont(SansPath());

        // Liberation Sans with a GSUB table whose standard ligatures join each of these texts. The
        // coverage is a list of glyphs or, with ranges, one range each; extension puts the lookup's
        // subtable behind an extension subtable, as a font with large tables does.
        private string LigatureFont(bool ranges, bool extension, string feature, params string[] ligatures)
        {
            var sans = Sans();
            byte[] font = File.ReadAllBytes(SansPath());
            var sets = ligatures.Select(l => l.Select(c => sans.GetGlyphId(c)).ToArray()).GroupBy(l => l[0]).OrderBy(g => g.Key).ToArray();

            var sub = new List<byte>();
            void U16(List<byte> to, int value) { to.Add((byte)(value >> 8)); to.Add((byte)value); }
            void Tag(List<byte> to, string tag) => to.AddRange(Encoding.ASCII.GetBytes(tag));

            var setBytes = new List<byte[]>();
            foreach (var set in sets)
            {
                var one = new List<byte>();
                var all = set.ToArray();
                U16(one, all.Length);
                int at = 2 + all.Length * 2;
                foreach (var l in all) { U16(one, at); at += 4 + (l.Length - 1) * 2; }
                foreach (var l in all) { U16(one, 1); U16(one, l.Length); foreach (var g in l.Skip(1)) U16(one, g); }
                setBytes.Add(one.ToArray());
            }
            int header = 6 + sets.Length * 2, coverage = header + setBytes.Sum(s => s.Length);
            U16(sub, 1); U16(sub, coverage); U16(sub, sets.Length);
            for (int i = 0, at = header; i < sets.Length; at += setBytes[i++].Length) U16(sub, at);
            foreach (var s in setBytes) sub.AddRange(s);
            U16(sub, ranges ? 2 : 1); U16(sub, sets.Length);
            for (int i = 0; i < sets.Length; i++)
            {
                U16(sub, sets[i].Key);
                if (ranges) { U16(sub, sets[i].Key); U16(sub, i); }
            }

            var gsub = new List<byte>();
            U16(gsub, 1); U16(gsub, 0); U16(gsub, 10); U16(gsub, 30); U16(gsub, 44);
            U16(gsub, 1); Tag(gsub, "latn"); U16(gsub, 8);                                  // scripts at 10
            U16(gsub, 4); U16(gsub, 0); U16(gsub, 0); U16(gsub, 0xFFFF); U16(gsub, 1); U16(gsub, 0);
            Assert.That(gsub, Has.Count.EqualTo(30));
            U16(gsub, 1); Tag(gsub, feature); U16(gsub, 8); U16(gsub, 0); U16(gsub, 1); U16(gsub, 0);   // features at 30
            Assert.That(gsub, Has.Count.EqualTo(44));
            U16(gsub, 1); U16(gsub, 4);                                                     // lookups at 44
            U16(gsub, extension ? 7 : 4); U16(gsub, 0); U16(gsub, 1); U16(gsub, 8);
            if (extension) { U16(gsub, 1); U16(gsub, 4); U16(gsub, 0); U16(gsub, 8); }
            gsub.AddRange(sub);

            // The table goes at the end, its record after the others, which all move down by one.
            // Liberation Sans has a GSUB of its own, whose record is renamed out of the way.
            int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
            var made = new List<byte>(font.Length + 16 + gsub.Count);
            made.AddRange(font.Take(12 + tables * 16));
            made[4] = (byte)((tables + 1) >> 8); made[5] = (byte)(tables + 1);
            for (int i = 0; i < tables; i++)
            {
                int record = 12 + i * 16;
                if (Encoding.ASCII.GetString(font, record, 4) == "GSUB") made[record] = (byte)'X';
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8)) + 16;
                for (int b = 0; b < 4; b++) made[record + 8 + b] = (byte)(offset >> (24 - b * 8));
            }
            Tag(made, "GSUB");
            foreach (int value in new[] { 0, font.Length + 16, gsub.Count })
                for (int b = 0; b < 4; b++) made.Add((byte)(value >> (24 - b * 8)));
            made.AddRange(font.Skip(12 + tables * 16));
            made.AddRange(gsub);
            string path = Path.Combine(_folder, "ligatures-" + Guid.NewGuid().ToString("N") + ".ttf");
            File.WriteAllBytes(path, made.ToArray());
            return path;
        }

        // The parts, each kerned one in brackets.
        private static string Parts(TrueTypeFont font, string text) => string.Concat(font.KerningStretches(text)
            .Select(p => p.Kerned ? "[" + text.Substring(p.Start, p.Length) + "]" : text.Substring(p.Start, p.Length)));

        // ── the stretches ─────────────────────────────────────────────────────

        [TestCase("Tax To", "[Tax To]")]                    // a space goes with what is before it
        [TestCase("Tax, To", "[Tax], [To]")]
        [TestCase("on, Tax", "on, [Tax]")]
        [TestCase("box 12 Tax", "box 12 [Tax]")]
        [TestCase("P.", "P.")]                              // a pair of the font's, but across an end
        [TestCase("P.O. Tax", "P.O. [Tax]")]
        [TestCase("on box", "on box")]                      // no pair in it
        [TestCase("  Tax", "[  Tax]")]
        [TestCase("  ", "  ")]
        [TestCase("Taé To", "[Taé To]")]                    // a letter outside ASCII is one too
        [TestCase("", "")]
        public void KerningStretches_AreOfLettersDigitsOrPunctuation(string text, string parts) =>
            Assert.That(Parts(Sans(), text), Is.EqualTo(parts));

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void AStretchWithALigatureInIt_IsNotKerned(bool ranges, bool extension)
        {
            var font = new TrueTypeFont(LigatureFont(ranges, extension, "liga", "ti", "ffi", "ft"));
            Assert.Multiple(() =>
            {
                Assert.That(Parts(font, "Tax To"), Is.EqualTo("[Tax To]"));
                Assert.That(Parts(font, "Tax utility"), Is.EqualTo("Tax utility"), "the whole of the stretch");
                Assert.That(Parts(font, "Tax utility, Tax"), Is.EqualTo("Tax utility, [Tax]"), "and no more than that");
                Assert.That(Parts(font, "Tax it"), Is.EqualTo("[Tax it]"), "its letters the other way round");
                Assert.That(Parts(font, "Tax office"), Is.EqualTo("Tax office"), "one of three letters");
                Assert.That(Parts(font, "Tax off"), Is.EqualTo("[Tax off]"), "the start of one");
                Assert.That(Parts(font, "Tax t i"), Is.EqualTo("[Tax t i]"), "a space between them");
            });
        }

        [Test]
        public void ALigatureThatIsNotAStandardOne_LeavesTheStretchKerned() =>
            Assert.That(Parts(new TrueTypeFont(LigatureFont(false, false, "dlig", "ti")), "Tax utility"), Is.EqualTo("[Tax utility]"));

        [Test]
        public void ADamagedLigatureTable_IsNone()
        {
            string path = LigatureFont(false, false, "liga", "ti");
            byte[] font = File.ReadAllBytes(path);
            File.WriteAllBytes(path, font.Take(font.Length - 6).ToArray());
            Assert.That(() => Parts(new TrueTypeFont(path), "Tax utility"), Throws.Nothing);
        }

        // ── the widths ────────────────────────────────────────────────────────

        // At 8.95pt, 179 twips, "T" is 0.611 of that, 109.4, and "Ta" is kerned by 227/2048, 19.8:
        // 89.5 and so 90 together, 19 less than the 109 "T" takes alone, where 19.8 would be 20.
        [Test]
        public void APair_TakesWhatItChangesTheRoundedAdvanceBy()
        {
            var font = Sans();
            Assert.Multiple(() =>
            {
                Assert.That(font.StretchKerning("Ta", 8.95f, 1440), Is.EqualTo(new[] { 0, -19 }));
                Assert.That(font.StretchKerning("on", 8.95f, 1440), Is.Null);
                Assert.That(font.StretchKerning("P.", 8.95f, 1440), Is.Null, "across the end of a stretch");
                Assert.That(font.GetStretchWidthPoint("Ta", 8.95f, 1440, true) * 20,
                    Is.EqualTo(font.GetWidthPoint("Ta", 8.95f, false, null, 1440) * 20 - 19).Within(0.001));
                Assert.That(font.GetStretchWidthPoint("Ta", 8.95f, 1440, false) * 20,
                    Is.EqualTo(font.GetWidthPoint("Ta", 8.95f) * 20 - 19).Within(0.001), "at the font's own advances");
            });
        }

        // An advance is a whole number of thousandths of the em before it is one of units: "n",
        // 1139/2048, is 556 of them, 99.49 units of 178.94, though 1139/2048 of that is 99.52.
        [Test]
        public void AnAdvance_IsTakenInThousandthsOfTheEmFirst()
        {
            var font = Sans();
            Assume.That(font.GetAdvanceWidth(font.GetGlyphId('n')), Is.EqualTo(1139));
            Assert.That(font.GetWidthPoint("n", 8.947f, false, null, 1440) * 20, Is.EqualTo(99).Within(0.001));
        }

        // ── reports ───────────────────────────────────────────────────────────

        private static string Rdl(string value, string style, bool stretches, bool parts) => $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
              <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
              <LeftMargin>1in</LeftMargin><RightMargin>1in</RightMargin>
              <TopMargin>1in</TopMargin><BottomMargin>1in</BottomMargin>
              <Width>6.5in</Width>
              <Custom><Kerning>true</Kerning>{(stretches ? "<KerningByStretch>true</KerningByStretch>" : "")}<AdvanceUnitsPerInch>{Units}</AdvanceUnitsPerInch></Custom>
              <Body>
                <Height>2in</Height>
                <ReportItems>
                  <Textbox Name="T">
                    <Top>0in</Top><Left>0in</Left><Width>{BoxWidth}pt</Width><Height>40pt</Height>
                    <Value>{value}</Value><CanGrow>true</CanGrow>
                    {(parts ? "<Custom><PlacedByStretch>true</PlacedByStretch></Custom>" : "")}
                    <Style><FontFamily>{Family}</FontFamily><FontSize>{Size}pt</FontSize>{style}
                      <PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight>
                      <PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom></Style>
                  </Textbox>
                </ReportItems>
              </Body>
            </Report>
            """;

        // The font the report draws in, with "ti" a ligature.
        private TrueTypeFont Registered()
        {
            string path = LigatureFont(false, false, "liga", "ti");
            PdfFonts.RegisterFont(Family, regular: path);
            return new TrueTypeFont(path);
        }

        // The letters of the first line, without its spaces.
        private async Task<List<Letter>> FirstLine(string value, string style, bool stretches, bool parts = false)
        {
            using var report = await new RDLParser(Rdl(value, style, stretches, parts)) { Folder = _folder }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            await report.RunGetData(null);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, OutputPresentationType.PDF);
            using var pdf = PdfPigDocument.Open(((MemoryStream)sg.GetStream()).ToArray());
            var letters = pdf.GetPage(1).Letters.Where(l => l.Value != " ").ToList();
            double top = letters.Max(l => l.StartBaseLine.Y);
            return letters.Where(l => Math.Abs(l.StartBaseLine.Y - top) < 1).OrderBy(l => l.StartBaseLine.X).ToList();
        }

        // Where each letter of a line stands from the line's start: each part where the whole units
        // of the ones before it end, or, on a justified line, where they end as drawn.
        private static List<double> Expected(TrueTypeFont font, string line, bool justified, out double placed)
        {
            var at = new List<double>();
            double start = 0;
            foreach (var part in font.KerningStretches(line))
            {
                string text = line.Substring(part.Start, part.Length);
                for (int i = 0; i < text.Length; i++)
                    if (text[i] != ' ')
                        at.Add(start + Width(text[..(i + 1)], part.Kerned, false) - font.GetWidthPoint(text[i].ToString(), Size));
                start += Width(text, part.Kerned, !justified);
            }
            placed = font.KerningStretches(line).Sum(p => Width(line.Substring(p.Start, p.Length), p.Kerned, true));
            return at;

            float Width(string text, bool kerned, bool whole) => kerned ? font.GetStretchWidthPoint(text, Size, Units, whole)
                : font.GetWidthPoint(text, Size, false, null, whole ? Units : 0);
        }

        private const string Line = "Tax, Tax utility Tax. To 14 Tax";

        [TestCase("Left", 0f, "")]
        [TestCase("Left", 0f, "<Format>html</Format>")]
        [TestCase("Right", 1f, "")]
        [TestCase("Right", 1f, "<Format>html</Format>")]
        [TestCase("Center", 0.5f, "")]
        [TestCase("Center", 0.5f, "<Format>html</Format>")]
        public async Task ALineOfABoxThatAsksForIt_IsSetPartByPart(string align, float share, string format)
        {
            var font = Registered();
            Assume.That(Parts(font, Line), Is.EqualTo("[Tax], Tax utility Tax. [To] 14 [Tax]").Or.EqualTo("[Tax], Tax utility Tax. [To ]14 [Tax]"));
            var letters = await FirstLine(Line, $"<TextAlign>{align}</TextAlign>{format}", true, true);
            var expected = Expected(font, Line, false, out double placed);

            Assert.That(string.Concat(letters.Select(l => l.Value)), Is.EqualTo(Line.Replace(" ", "")));
            Assert.Multiple(() =>
            {
                for (int i = 0; i < letters.Count; i++)
                    Assert.That(letters[i].StartBaseLine.X - BoxLeft, Is.EqualTo((BoxWidth - placed) * share + expected[i]).Within(0.04), $"letter {i}, {letters[i].Value}");
            });
        }

        // Without that the line is kerned the same and drawn in one piece; where it starts is by the
        // same width.
        [TestCase("Left", 0f)]
        [TestCase("Right", 1f)]
        public async Task TheOnlyLineOfAnyOtherBox_IsSetAsOnePiece(string align, float share)
        {
            var font = Registered();
            var letters = await FirstLine(Line, $"<TextAlign>{align}</TextAlign>", true);
            var expected = Expected(font, Line, true, out double placed);
            Assume.That(expected[^1], Is.Not.EqualTo(Expected(font, Line, false, out _)[^1]).Within(0.1));

            Assert.That(string.Concat(letters.Select(l => l.Value)), Is.EqualTo(Line.Replace(" ", "")));
            Assert.Multiple(() =>
            {
                for (int i = 0; i < letters.Count; i++)
                    Assert.That(letters[i].StartBaseLine.X - BoxLeft, Is.EqualTo((BoxWidth - placed) * share + expected[i]).Within(0.04), $"letter {i}, {letters[i].Value}");
            });
        }

        // A value that runs to a second line has each of its lines set part by part, asked for or not,
        // whether the lines are its own or where it wraps.
        [TestCase("&#10;Tax")]
        [TestCase(" Taxes Taxes Taxes Taxes Taxes")]
        public async Task TheLinesOfAValueOfSeveral_AreSetPartByPart(string more)
        {
            var font = Registered();
            var letters = await FirstLine(Line + more, "", true);
            var expected = Expected(font, Line, false, out _);
            Assert.That(letters, Has.Count.GreaterThanOrEqualTo(expected.Count));
            Assert.Multiple(() =>
            {
                for (int i = 0; i < expected.Count; i++)
                    Assert.That(letters[i].StartBaseLine.X - BoxLeft, Is.EqualTo(expected[i]).Within(0.04), $"letter {i}, {letters[i].Value}");
            });
        }

        // A justified line is one piece whichever the box asks for: its parts follow one another as drawn, and its spaces share
        // what its placed width leaves.
        [TestCase("", false)]
        [TestCase("", true)]
        [TestCase("<Format>html</Format>", false)]
        [TestCase("<Format>html</Format>", true)]
        public async Task AJustifiedLine_IsSetAsOnePiece(string format, bool parts)
        {
            var font = Registered();
            string value = Line + " " + string.Join(" ", Enumerable.Repeat("Tax", 30));
            var letters = await FirstLine(value, $"<TextAlign>Justified</TextAlign>{format}", true, parts);
            string whole = "";      // the words the line holds, with their spaces
            foreach (string word in value.Split(' '))
                if (whole.Replace(" ", "").Length < letters.Count) whole += (whole.Length > 0 ? " " : "") + word;
            Assume.That(whole.Replace(" ", ""), Has.Length.EqualTo(letters.Count));
            var expected = Expected(font, whole, true, out double placed);
            int spaces = whole.Count(c => c == ' '), spare = (int)Math.Round((BoxWidth - placed) * Units / 72);

            Assert.Multiple(() =>
            {
                int letter = 0, passed = 0;
                foreach (char c in whole)
                {
                    if (c == ' ') { passed++; continue; }
                    Assert.That(letters[letter].StartBaseLine.X - BoxLeft,
                        Is.EqualTo(expected[letter] + RenderPdf_Raw.SpreadUnits(spare, spaces, passed) * 72f / Units).Within(0.04), $"letter {letter}, {c}");
                    letter++;
                }
            });
        }

        // Without the option every pair of the font's is kerned, ligatures or not.
        [TestCase("")]
        [TestCase("<Format>html</Format>")]
        public async Task WithoutTheOption_EveryPairIsKerned(string format)
        {
            var font = Registered();
            var letters = await FirstLine(Line, format, false);
            Assert.That(letters[^1].StartBaseLine.X - BoxLeft,
                Is.EqualTo(font.GetWidthPoint(Line, Size, true) - font.GetWidthPoint("x", Size)).Within(0.04));
        }
    }
}
