#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// An item's background image is drawn over its background color, and its text and borders over both.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class BackgroundImageOverColorTests
    {
        private readonly bool _nativeTablix;

        public BackgroundImageOverColorTests(bool nativeTablix) => _nativeTablix = nativeTablix;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        private const string Yellow = "<BackgroundColor>Yellow</BackgroundColor>";
        private const string YellowToLime = Yellow + "<BackgroundGradientType>LeftRight</BackgroundGradientType><BackgroundGradientEndColor>Lime</BackgroundGradientEndColor>";
        private const string Image = "<BackgroundImage><Source>Embedded</Source><Value>Picture</Value><BackgroundRepeat>NoRepeat</BackgroundRepeat></BackgroundImage>";
        private const string Border = "<BorderStyle><Default>Solid</Default></BorderStyle><BorderColor><Default>Red</Default></BorderColor>";
        private const string OpenBorder = "<BorderStyle><Default>Solid</Default><Left>None</Left></BorderStyle><BorderColor><Default>Red</Default></BorderColor>";
        private const string Rounded = "<CornerRadius>6pt</CornerRadius>";

        // Blue, with its right half transparent where asked.
        private static string Picture(SKEncodedImageFormat format = SKEncodedImageFormat.Png, bool transparent = false)
        {
            using var bitmap = new SKBitmap(new SKImageInfo(12, 8, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            for (int x = 0; x < bitmap.Width; x++)
                for (int y = 0; y < bitmap.Height; y++)
                    bitmap.SetPixel(x, y, transparent && x >= 6 ? SKColors.Transparent : SKColors.Blue);
            using var data = bitmap.Encode(format, 100);
            return Convert.ToBase64String(data.ToArray());
        }

        private static string InAList(string item) => $@"<List Name=""L""><DataSetName>Data</DataSetName>
            <Height>40pt</Height><Width>100pt</Width><ReportItems>{item}</ReportItems></List>";

        // Every item is 60pt by 30pt, and prints for each record.
        private static readonly Dictionary<string, Func<string, string>> Items = new()
        {
            ["textbox"] = style => InAList($@"<Textbox Name=""I""><Height>30pt</Height><Width>60pt</Width><Value>=Fields!K.Value</Value><Style>{style}</Style></Textbox>"),
            ["html"] = style => InAList($@"<Textbox Name=""I""><Height>30pt</Height><Width>60pt</Width><Value>=""&lt;b&gt;"" &amp; Fields!K.Value &amp; ""&lt;/b&gt;""</Value><Style><Format>html</Format>{style}</Style></Textbox>"),
            ["rectangle"] = style => InAList($@"<Rectangle Name=""I""><Height>30pt</Height><Width>60pt</Width><Style>{style}</Style>
                <ReportItems><Textbox Name=""Inner""><Height>12pt</Height><Width>50pt</Width><Value>=Fields!K.Value</Value></Textbox></ReportItems></Rectangle>"),
            ["cell"] = style => $@"<Table Name=""T""><DataSetName>Data</DataSetName><TableColumns><TableColumn><Width>60pt</Width></TableColumn></TableColumns>
              <Details><TableRows><TableRow><Height>30pt</Height><TableCells><TableCell><ReportItems>
                <Textbox Name=""I""><Value>=Fields!K.Value</Value><Style>{style}</Style></Textbox>
              </ReportItems></TableCell></TableCells></TableRow></TableRows></Details></Table>",
            ["tablix"] = style => $@"<Tablix Name=""T""><DataSetName>Data</DataSetName>
              <TablixBody><TablixColumns><TablixColumn><Width>60pt</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>30pt</Height><TablixCells><TablixCell><CellContents>
                  <Textbox Name=""I""><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!K.Value</Value></TextRun></TextRuns></Paragraph></Paragraphs><Style>{style}</Style></Textbox>
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy></Tablix>",
        };

        private const string PageSize = "<PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth><TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>";

        private static string Rdl(string item, string style) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/{(item == "tablix" ? "2008" : "2005")}/01/reportdefinition"">
  <Width>200pt</Width>{(item == "tablix" ? $"<Page>{PageSize}</Page>" : PageSize)}
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""K""><DataField>K</DataField></Field></Fields>
  </DataSet></DataSets>
  <EmbeddedImages><EmbeddedImage Name=""Picture""><MIMEType>image/png</MIMEType><ImageData>{Picture()}</ImageData></EmbeddedImage></EmbeddedImages>
  <Body><Height>40pt</Height><ReportItems>{Items[item](style)}</ReportItems></Body>
</Report>";

        private async Task<byte[]> Render(string rdl, OutputPresentationType type)
        {
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _nativeTablix }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var table = new DataTable();
            table.Columns.Add("K", typeof(string));
            table.Rows.Add("one");
            table.Rows.Add("two");
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            return ((MemoryStream)sg.GetStream()).ToArray();
        }

        #endregion

        #region What is drawn, in order

        // The page as the drawing instructions of the format, in the order they are carried out.
        private static string Instructions(byte[] output, OutputPresentationType type)
        {
            if (type == OutputPresentationType.PPTX)
            {
                using var zip = new ZipArchive(new MemoryStream(output));
                using var reader = new StreamReader(zip.GetEntry("ppt/slides/slide1.xml").Open());
                return reader.ReadToEnd();
            }
            if (type == OutputPresentationType.SVG)
                return Encoding.UTF8.GetString(output);

            string pdf = Encoding.Latin1.GetString(output);
            var content = new StringBuilder();
            foreach (Match m in Regex.Matches(pdf, @"stream\r?\n(.*?)\r?\nendstream", RegexOptions.Singleline))
            {
                string text = m.Groups[1].Value;
                if (text.Length > 0 && text[0] == 'x')
                {
                    using var inflate = new ZLibStream(new MemoryStream(Encoding.Latin1.GetBytes(text)), CompressionMode.Decompress);
                    using var inflated = new MemoryStream();
                    inflate.CopyTo(inflated);
                    text = Encoding.Latin1.GetString(inflated.ToArray());
                }
                if (text.Contains(" Tj") || text.Contains(" TJ"))
                    content.Append(text);
            }
            return content.ToString();
        }

        // What draws the color, the image, the text and a border in each format.
        private static readonly Dictionary<OutputPresentationType, string> Marks = new()
        {
            [OutputPresentationType.PDF] = @"(?<color>\b1 1 0 rg)|(?<image>/Im\d+ Do)|(?<text>T[jJ]\b)|(?<border>\b1 0 0 RG)",
            [OutputPresentationType.SVG] = @"(?<color><(?:rect|path)[^>]*fill=""(?:yellow|url\(#gr)[^>]*>)|(?<image><use )|(?<text><text )|(?<border><rect fill=""red"")",
            [OutputPresentationType.PPTX] = @"(?<color><p:spPr>(?:(?!</p:spPr>|<a:ln).)*FFFF00)|(?<image><p:pic>)|(?<text><a:t>)|(?<border><a:ln\b(?:(?!</a:ln>).)*FF0000)",
        };

        // One border, and one text, is several instructions in some formats: they count once.
        private async Task<string> Drawn(string item, string style, OutputPresentationType type)
        {
            string instructions = Instructions(await Render(Rdl(item, style), type), type);
            var marks = new List<string>();
            foreach (Match m in Regex.Matches(instructions, Marks[type], RegexOptions.Singleline))
            {
                string mark = m.Groups.Cast<Group>().Skip(1).Single(g => g.Success).Name;
                if (mark is "color" or "image" || marks.LastOrDefault() != mark)
                    marks.Add(mark);
            }
            return string.Join(" ", marks);
        }

        #endregion

        [Test]
        public async Task TheImage_IsDrawnOverTheColor([Values("textbox", "html", "rectangle", "cell", "tablix")] string item,
            [Values(OutputPresentationType.PDF, OutputPresentationType.SVG, OutputPresentationType.PPTX)] OutputPresentationType type)
        {
            Assert.That(await Drawn(item, Yellow + Image, type), Is.EqualTo("color image text color image text"));
        }

        [Test]
        public async Task AnImageOrAColorAlone_IsDrawnOnce([Values("textbox", "html", "rectangle", "cell", "tablix")] string item,
            [Values(OutputPresentationType.PDF, OutputPresentationType.SVG, OutputPresentationType.PPTX)] OutputPresentationType type)
        {
            Assert.That(await Drawn(item, Image, type), Is.EqualTo("image text image text"));
            Assert.That(await Drawn(item, Yellow, type), Is.EqualTo("color text color text"));
        }

        [Test]
        public async Task TheImage_IsDrawnOverAGradient([Values("textbox", "rectangle", "cell")] string item,
            [Values(OutputPresentationType.SVG, OutputPresentationType.PPTX)] OutputPresentationType type)
        {
            Assert.That(await Drawn(item, YellowToLime + Image, type), Is.EqualTo("color image text color image text"));
        }

        // The border of a text goes around it before or after the text itself, as it does without an image.
        [Test]
        public async Task TheBorder_IsDrawnOverTheImage([Values("textbox", "html", "rectangle", "cell")] string item,
            [Values(OutputPresentationType.PDF, OutputPresentationType.SVG, OutputPresentationType.PPTX)] OutputPresentationType type)
        {
            string without = await Drawn(item, Yellow + Border, type);
            Assert.That(without, Does.Contain("border"));

            Assert.That(await Drawn(item, Yellow + Border + Image, type), Is.EqualTo(without.Replace("color", "color image")));
        }

        // The picture is 12 by 8 pixels: 9pt by 6pt. Inside its padding the box is 57pt by 26pt.
        [Test]
        public async Task TheImage_IsDrawnAtItsOwnSize([Values("textbox", "rectangle", "cell")] string item,
            [Values(null, "Repeat", "RepeatX", "RepeatY", "NoRepeat")] string repeat,
            [Values(OutputPresentationType.PDF, OutputPresentationType.SVG, OutputPresentationType.PPTX)] OutputPresentationType type)
        {
            string image = Image.Replace("<BackgroundRepeat>NoRepeat</BackgroundRepeat>", repeat == null ? "" : $"<BackgroundRepeat>{repeat}</BackgroundRepeat>");
            string instructions = Instructions(await Render(Rdl(item, Yellow + "<PaddingLeft>3pt</PaddingLeft><PaddingTop>2pt</PaddingTop><PaddingBottom>2pt</PaddingBottom>" + image), type), type);

            int across = repeat is null or "Repeat" or "RepeatX" ? 6 : 1, down = repeat is null or "Repeat" or "RepeatY" ? 4 : 1;
            var expected = from x in Enumerable.Range(0, across) from y in Enumerable.Range(0, down) select (3 + 9 * x, 2 + 6 * y, 9, 6);
            Assert.That(Images(instructions, type).Take(across * down), Is.EqualTo(expected));
            Assert.That(Images(instructions, type).Count(), Is.EqualTo(2 * across * down), "as many for the second record");
        }

        // The left, top, width and height of every image, to the nearest point.
        private static IEnumerable<(int, int, int, int)> Images(string instructions, OutputPresentationType type)
        {
            double[] Numbers(string text) => Regex.Matches(text, @"-?[\d.]+").Select(n => double.Parse(n.Value, CultureInfo.InvariantCulture)).ToArray();
            (int, int, int, int) Points(double x, double y, double w, double h) => ((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h));
            string pattern = type switch
            {
                OutputPresentationType.PDF => @"([-\d. ]+) cm\s+/Im\d+ Do",
                OutputPresentationType.SVG => @"<use transform=""(\w+)\(([^)]*)\)",
                _ => @"<p:pic>.*?<a:xfrm><a:off ([^>]*)/><a:ext ([^>]*)/>",
            };
            foreach (Match m in Regex.Matches(instructions, pattern, RegexOptions.Singleline))
            {
                double[] n = Numbers(m.Groups[1].Value + " " + m.Groups[2].Value);
                if (type == OutputPresentationType.SVG && m.Groups[1].Value != "matrix")    // written short where it can be
                    n = m.Groups[1].Value == "scale" ? new[] { n[0], 0, 0, n[1], 0, 0 } : new[] { 1, 0, 0, 1, n[0], n[1] };

                if (type == OutputPresentationType.PDF)
                    yield return Points(n[4], 200 - n[5] - n[3], n[0], n[3]);
                else if (type == OutputPresentationType.PPTX)
                    yield return Points(n[0] / 12700, n[1] / 12700, n[2] / 12700, n[3] / 12700);
                else    // 96 to the inch, and scaled from the picture's own pixels
                    yield return Points(n[4] * 0.75, n[5] * 0.75, 12 * n[0] * 0.75, 8 * n[3] * 0.75);
            }
        }

        // The color shows through what is transparent in the image.
        [Test]
        public async Task ATransparentPartOfTheImage_StaysTransparent([Values("textbox", "rectangle", "tablix")] string item)
        {
            string rdl = Rdl(item, Yellow + Image).Replace(Picture(), Picture(transparent: true));

            string pdf = Encoding.Latin1.GetString(await Render(rdl, OutputPresentationType.PDF));
            Assert.That(pdf, Does.Match(@"/SMask\b"));

            string svg = Encoding.UTF8.GetString(await Render(rdl, OutputPresentationType.SVG));
            Assert.That(Alphas(Convert.FromBase64String(Regex.Match(svg, "base64,([^\"]+)").Groups[1].Value)), Is.EqualTo((255, 0)));

            using var pptx = new ZipArchive(new MemoryStream(await Render(rdl, OutputPresentationType.PPTX)));
            using var picture = new MemoryStream();
            pptx.Entries.Single(e => e.FullName.StartsWith("ppt/media/")).Open().CopyTo(picture);
            Assert.That(Alphas(picture.ToArray()), Is.EqualTo((255, 0)));

            static (int, int) Alphas(byte[] image)
            {
                using var bitmap = SKBitmap.Decode(image);
                return (bitmap.GetPixel(2, 4).Alpha, bitmap.GetPixel(9, 4).Alpha);
            }
        }

        [Test]
        public async Task AJpeg_StaysAJpeg()
        {
            string rdl = Rdl("textbox", Yellow + Image).Replace(Picture(), Picture(SKEncodedImageFormat.Jpeg)).Replace("image/png", "image/jpeg");

            using var pptx = new ZipArchive(new MemoryStream(await Render(rdl, OutputPresentationType.PPTX)));

            Assert.That(pptx.Entries.Single(e => e.FullName.StartsWith("ppt/media/")).Name, Does.EndWith(".jpeg"));
        }

        // The color has the shape of the rectangle: round corners, unless an edge is left open.
        [Test]
        public async Task TheColor_KeepsTheCornersOfItsRectangle([Values(Rounded, Rounded + Border, Rounded + OpenBorder)] string style)
        {
            string without = Instructions(await Render(Rdl("rectangle", Yellow + style), OutputPresentationType.PDF), OutputPresentationType.PDF);
            string with = Instructions(await Render(Rdl("rectangle", Yellow + style + Image), OutputPresentationType.PDF), OutputPresentationType.PDF);

            string Shape(string content) => Regex.Match(content, @"1 1 0 rg\s(.*?)\s(?=[fBb]\*?\s)", RegexOptions.Singleline).Groups[1].Value;
            Assert.That(Regex.Replace(Shape(without), @"\S+ (w|RG|[Jj]|d)\s|1 0 0 RG\s", ""), Is.Not.Empty);
            Assert.That(Regex.Matches(Shape(with), @"\bc\b").Count, Is.EqualTo(Regex.Matches(Shape(without), @"\bc\b").Count));
            Assert.That(Regex.Matches(with, @"1 1 0 rg").Count, Is.EqualTo(2), "once for each record");
        }
    }
}
#endif
