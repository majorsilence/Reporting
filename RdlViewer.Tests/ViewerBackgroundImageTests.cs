// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using SkiaSharp;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Graphics = Majorsilence.Forms.Drawing.Graphics;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // The viewer draws an item's background image over its background color.
    [TestFixture]
    public class ViewerBackgroundImageTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string BluePicture()
        {
            using var bitmap = new SKBitmap(12, 8);
            bitmap.Erase(SKColors.Blue);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return Convert.ToBase64String(data.ToArray());
        }

        private const string Style = @"<Style><BackgroundColor>Yellow</BackgroundColor>
          <BackgroundImage><Source>Embedded</Source><Value>Picture</Value><BackgroundRepeat>NoRepeat</BackgroundRepeat></BackgroundImage></Style>";

        // Every item is 60pt by 30pt, in the corner of the page.
        [TestCase(@"<Textbox Name=""I""><Height>30pt</Height><Width>60pt</Width><Value>x</Value>" + Style + "</Textbox>")]
        [TestCase(@"<Rectangle Name=""I""><Height>30pt</Height><Width>60pt</Width>" + Style + "</Rectangle>")]
        public async Task BackgroundImage_IsDrawnOverTheBackgroundColor(string item)
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>100pt</Width><PageHeight>100pt</PageHeight><PageWidth>100pt</PageWidth>
  <TopMargin>0pt</TopMargin><LeftMargin>0pt</LeftMargin><BottomMargin>0pt</BottomMargin><RightMargin>0pt</RightMargin>
  <EmbeddedImages><EmbeddedImage Name=""Picture""><MIMEType>image/png</MIMEType><ImageData>{BluePicture()}</ImageData></EmbeddedImage></EmbeddedImages>
  <Body><Height>40pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";
            using Report report = await new RDLParser(rdl).Parse();
            await report.RunGetData(null);
            using Pages pages = await report.BuildPages();

            using var bitmap = new Bitmap(140, 140);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (var drawing = new PageDrawing(pages))
                await drawing.Draw(g, 0, new Rectangle(0, 0, 140, 140), true, PointF.Empty);

            // The picture is in the corner of the item, and the color fills the rest of it.
            // Scaled to the page, the picture's blue may be a step off.
            Color picture = bitmap.GetPixel(10, 6);
            Assert.That((picture.R, picture.G), Is.EqualTo((0, 0)));
            Assert.That(picture.B, Is.GreaterThan(250));
            Assert.That(bitmap.GetPixel(70, 30).ToArgb(), Is.EqualTo(Color.Yellow.ToArgb()));
            Assert.That(bitmap.GetPixel(100, 60).ToArgb(), Is.EqualTo(Color.White.ToArgb()));
        }
    }
}
