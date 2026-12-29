#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A background image that does not change from one record to the next is made once and used again.
    /// Every item it is drawn behind has it as the first one does, also when something else in the item's
    /// Style is an expression, so that the Style itself is worked out for each record.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class RepeatedBackgroundImageTests
    {
        private readonly bool _nativeTablix;

        public RepeatedBackgroundImageTests(bool nativeTablix) => _nativeTablix = nativeTablix;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        private const string Fixed = "<Color>Black</Color>";
        private const string WorkedOut = "<Color>=IIf(Fields!K.Value = \"none\", \"Red\", \"Black\")</Color>";     // black too, for each record

        // 12 by 8 pixels, half red and half blue.
        private static byte[] Picture()
        {
            using var bitmap = new SKBitmap(12, 8);
            for (int x = 0; x < bitmap.Width; x++)
                for (int y = 0; y < bitmap.Height; y++)
                    bitmap.SetPixel(x, y, x < 6 ? SKColors.Red : SKColors.Blue);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        private static string Style(string color, string repeat, string source) => $@"<Style>{color}<BackgroundImage>
            <Source>{source}</Source><Value>{(source == "Embedded" ? "Picture" : "http://img.example/picture.png")}</Value>
            {(repeat == null ? "" : $"<BackgroundRepeat>{repeat}</BackgroundRepeat>")}
          </BackgroundImage></Style>";

        private static string InAList(string item) => $@"<List Name=""L""><DataSetName>Data</DataSetName>
            <Height>40pt</Height><Width>100pt</Width><ReportItems>{item}</ReportItems></List>";

        private static readonly Dictionary<string, Func<string, string>> Items = new()
        {
            ["textbox"] = style => InAList($@"<Textbox Name=""I""><Height>30pt</Height><Width>60pt</Width><Value>=Fields!K.Value</Value>{style}</Textbox>"),
            ["rectangle"] = style => InAList($@"<Rectangle Name=""I""><Height>30pt</Height><Width>60pt</Width>{style}</Rectangle>"),
            ["cell"] = style => $@"<Table Name=""T""><DataSetName>Data</DataSetName><TableColumns><TableColumn><Width>60pt</Width></TableColumn></TableColumns>
              <Details><TableRows><TableRow><Height>30pt</Height><TableCells><TableCell><ReportItems>
                <Textbox Name=""I""><Value>=Fields!K.Value</Value>{style}</Textbox>
              </ReportItems></TableCell></TableCells></TableRow></TableRows></Details></Table>",
            ["tablix"] = style => $@"<Tablix Name=""T""><DataSetName>Data</DataSetName>
              <TablixBody><TablixColumns><TablixColumn><Width>60pt</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>30pt</Height><TablixCells><TablixCell><CellContents>
                  <Textbox Name=""I""><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!K.Value</Value></TextRun></TextRuns></Paragraph></Paragraphs>{style}</Textbox>
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy></Tablix>",
        };

        private const string PageSize = "<PageHeight>100pt</PageHeight><PageWidth>300pt</PageWidth><TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>";

        private static string Rdl(string item, string color, string repeat, string source) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/{(item == "tablix" ? "2008" : "2005")}/01/reportdefinition"">
  <Width>200pt</Width>{(item == "tablix" ? $"<Page>{PageSize}</Page>" : PageSize)}
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""K""><DataField>K</DataField></Field></Fields>
  </DataSet></DataSets>
  <EmbeddedImages><EmbeddedImage Name=""Picture""><MIMEType>image/png</MIMEType><ImageData>{Convert.ToBase64String(Picture())}</ImageData></EmbeddedImage></EmbeddedImages>
  <Body><Height>40pt</Height><ReportItems>{Items[item](Style(color, repeat, source))}</ReportItems></Body>
</Report>";

        private sealed class PictureResolver : IExternalImageResolver
        {
            public Task<ExternalImageResult> Resolve(string value, int? widthPx, int? heightPx, CancellationToken cancellationToken) =>
                Task.FromResult(new ExternalImageResult { Content = Picture(), MimeType = "image/png" });
        }

        private async Task<Report> Load(string rdl, int records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _nativeTablix }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            report.ExternalImageResolver = new PictureResolver();
            var table = new DataTable();
            table.Columns.Add("K", typeof(string));
            for (int i = 0; i < records; i++)
                table.Rows.Add("record " + i);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        #endregion

        private async Task<string> Output(string rdl, OutputPresentationType type, int records)
        {
            using var report = await Load(rdl, records);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            byte[] bytes = ((MemoryStream)sg.GetStream()).ToArray();
            if (type != OutputPresentationType.PPTX)
                // A PDF says when it was made, and the clip paths of an SVG are numbered from one file to the next.
                return Regex.Replace(Encoding.Latin1.GetString(bytes), @"/(CreationDate|ModDate)\s*\([^)]*\)|/ID\s*\[[^\]]*\]|\bcl_[0-9a-f]+", "");

            using var zip = new ZipArchive(new MemoryStream(bytes));
            return string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("ppt/slides/slide")).OrderBy(e => e.FullName).Select(e =>
            {
                using var reader = new StreamReader(e.Open());
                return reader.ReadToEnd();
            }));
        }

        // Five records, on two or three pages.
        [Test]
        public async Task AStyleWorkedOutForEachRecord_IsDrawnAsAFixedOne([Values("textbox", "rectangle", "cell", "tablix")] string item,
            [Values(null, "Repeat", "RepeatX", "RepeatY", "NoRepeat", "Clip")] string repeat,
            [Values(OutputPresentationType.PDF, OutputPresentationType.RenderPdf_iTextSharp,
                OutputPresentationType.TIF, OutputPresentationType.SVG, OutputPresentationType.PPTX)] OutputPresentationType type)
        {
            string expected = await Output(Rdl(item, Fixed, repeat, "Embedded"), type, 5);

            Assert.That(await Output(Rdl(item, WorkedOut, repeat, "Embedded"), type, 5), Is.EqualTo(expected));
        }

        [Test]
        public async Task EveryItem_HasTheWholeImage([Values("textbox", "rectangle", "cell", "tablix")] string item,
            [Values("Embedded", "External")] string source, [Values(Fixed, WorkedOut)] string color)
        {
            using var report = await Load(Rdl(item, color, "RepeatX", source), 5);
            using var pages = await report.BuildPages();

            var images = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).Select(i => i.SI.BackgroundImage).Where(i => i != null).ToList();
            Assert.That(images, Has.Count.EqualTo(5));
            Assert.That(images.Select(i => (i.SamplesW, i.SamplesH, i.Repeat, i.SI?.BStyleTop)),
                Is.All.EqualTo((12, 8, ImageRepeat.RepeatX, (BorderStyleEnum?)BorderStyleEnum.None)));
            Assert.That(images.Select(i => i.Name).Distinct().Count(), Is.EqualTo(1), "one image, shared by all");
        }
    }
}
#endif
