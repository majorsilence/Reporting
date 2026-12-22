// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Data;
using System.Drawing;
using System.Reflection;
using System.Text;
using Majorsilence.Forms;
using NUnit.Framework;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;

namespace Majorsilence.Reporting.RdlMapFile.Tests
{
    // The files the designer writes, byte for byte. Those in Expected were saved by the designer as it
    // was before it got its ribbon, for the same edits: reports read these files, and so do earlier versions.
    [TestFixture]
    public class MapOutputTests : MapTests
    {
        private const string Sample = @"<?xml version=""1.0"" encoding=""utf-8""?>
<!-- regions -->
<MapData>
  <Polygon><Points>60,70,300,50,330,210,180,250,50,200,60,70</Points><Keys>N,North &amp; East</Keys><FillColor>#DCE6FB</FillColor></Polygon>
  <Polygon><Points>300,50,560,80,590,240,330,210,300,50</Points><Keys>E</Keys></Polygon>
  <Polygon><Points>50,260,90,260,130,260,170,260,210,262,220,410,70,430,50,260</Points><Keys>W,Outer</Keys><FillColor>Wheat</FillColor></Polygon>
  <!-- the coast -->
  <Lines><Points>20,300,40,440</Points></Lines>
  <Text><Value>Sales &lt;2026&gt;</Value><Location>240,300</Location><FontFamily>Arial</FontFamily><FontSize>14</FontSize></Text>
</MapData>";

        private MapSession Open() => new MapSession(Write(Sample));

        private void Check(MapSession session, string name)
        {
            string saved = Path.Combine(Folder, name + ".saved.xml");
            session.SaveAs(saved);
            CheckSame(saved, Path.Combine(TestContext.CurrentContext.TestDirectory, "Expected", name + ".xml"));
        }

        private static void CheckSame(string saved, string expected) =>
            Assert.That(Lines(File.ReadAllBytes(saved)), Is.EqualTo(Lines(File.ReadAllBytes(expected))));

        // The writer ends its lines as the system does; git may check the expected files out either way.
        private static byte[] Lines(byte[] text) => text.Where(b => b != '\r').ToArray();

        [TestCase("usa_map")]
        [TestCase("world_map")]
        public void AMapThatIsOpenedAndSaved(string name)
        {
            string file = Path.Combine(TestContext.CurrentContext.TestDirectory, "Maps", name + ".xml"), saved = Path.Combine(Folder, "saved.xml");
            using var session = new MapSession(file);
            session.SaveAs(saved);
            CheckSame(saved, file);
        }

        [Test]
        public void MovingShapes_WithThePointerAndTheKeys()
        {
            using MapSession session = Open();
            session.Click(180, 150);
            Assert.That(session.Canvas.SelectedList, Has.Count.EqualTo(1));
            session.Drag(180, 150, 201, 163);
            session.Press(Keys.Right);
            session.Press(Keys.Right);
            session.Press(Keys.Down);
            session.Press(Keys.Tab);
            session.Press(Keys.Up);
            session.Press(Keys.Left);
            session.Canvas.Zoom = 2;
            session.Drag(700, 200, 740, 260);
            session.Canvas.Zoom = 1;
            session.Click(250, 305);        // the text
            Assert.That(session.Canvas.SelectedItem.Name, Is.EqualTo("Text"));
            session.Drag(250, 305, 270, 315);
            session.Click(30, 370);         // the line
            Assert.That(session.Canvas.SelectedItem.Name, Is.EqualTo("Lines"));
            session.Drag(30, 370, 45, 372);
            Check(session, "moved");
        }

        [Test]
        public void DrawingShapes()
        {
            using var session = new MapSession();
            session.Do("Tool.Polygon");
            foreach (var (x, y) in new[] { (30, 30), (130, 35), (120, 140), (35, 120) })
                session.Click(x, y);
            session.Do("Tool.Line");
            session.Click(200, 40);
            session.Click(260, 90);
            session.Click(280, 95);         // moves its end
            session.Do("Tool.Text");
            session.Click(300, 200);
            session.Canvas.Zoom = 1.5f;
            session.Do("Tool.Polygon");
            foreach (var (x, y) in new[] { (300, 330), (430, 335), (420, 400) })
                session.Click(x, y);
            session.Do("Tool.Text");
            session.Click(121, 301);
            Check(session, "drawn");
        }

        [Test]
        public void ChangingProperties()
        {
            using MapSession session = Open();
            DesignXmlDraw map = session.Canvas;
            session.Click(180, 150);
            var polygon = new PropertyPolygon(map);
            polygon.Keys = new[] { "N", "Nord <&>" };
            polygon.FillColor = Color.FromArgb(255, 10, 20, 30);
            session.Click(450, 150);
            polygon.FillColor = Color.LightBlue;
            polygon.Points = new[] { new Point(300, 50), new Point(560, 80), new Point(330, 210), new Point(300, 50) };
            session.Click(30, 370);
            var line = new PropertyLine(map);
            line.P1 = new Point(22, 301);
            line.P2 = new Point(41, 444);
            session.Click(250, 305);
            var text = new PropertyText(map);
            text.Value = "R&D <all>";
            text.Location = new Point(245, 310);
            text.Color = Color.Maroon;
            text.Font = new Majorsilence.Forms.Drawing.Font("Arial", 10.5f, FontStyle.Bold | FontStyle.Underline);
            session.Do("Edit.SelectAll");
            polygon.FillColor = Color.Beige;
            Check(session, "properties");
        }

        [Test]
        public void DeletingAndUndoing()
        {
            using MapSession session = Open();
            session.Click(180, 150);
            session.Do("Edit.Delete");
            session.Click(450, 150);
            session.Press(Keys.Delete);
            session.Click(130, 350);
            session.Press(Keys.Right);
            session.Press(Keys.Right);
            session.Do("Edit.Undo");
            session.Do("Edit.Undo");
            session.Do("Edit.Undo");
            Check(session, "deleted");
        }

        [Test]
        public void CutCopyAndPaste()
        {
            using MapSession session = Open();
            session.Click(180, 150);
            session.Do("Edit.Copy");
            session.Do("Edit.Paste");
            session.Press(Keys.Down);
            session.Canvas.Paste(new Point(400, 300));
            session.Click(250, 305);
            session.Do("Edit.Cut");
            session.Do("Edit.Paste");
            Check(session, "pasted");
        }

        [Test]
        public void ReducingAndSizing()
        {
            using MapSession session = Open();
            session.Click(130, 350);
            Assert.That(session.Canvas.ReducePointCount(), Is.GreaterThan(0));
            session.Click(180, 150);
            foreach (string size in new[] { "Shrink10", "Grow20", "Shrink30", "Grow40", "Shrink50", "Grow50", "Shrink20", "Grow10", "Shrink40", "Grow30" })
                session.Do("Shapes." + size);
            session.Canvas.SelectByKey(new List<string> { "E", "W" });
            Assert.That(session.Canvas.SelectedList, Has.Count.EqualTo(2));
            session.Do("Shapes.Grow10");
            Check(session, "sized");
        }

        // The records of a shape file as the polygons they are pasted as.
        [Test]
        public void ImportingPolygons()
        {
            var table = new DataTable();
            foreach (string column in new[] { "Name", "Code", "Area" })
                table.Columns.Add(column);
            var record = new ShapeFileRecord { ShapeType = (int)ShapeType.Polygon, Attributes = table.Rows.Add("North", "", "12.5") };
            record.Parts.Add(0);
            record.Parts.Add(4);
            foreach (var (x, y) in new[] { (1f, 2f), (31.3f, 2.1f), (31.4f, 2.2f), (1f, 2f), (40f, 20f), (40.01f, 20.01f) })
                record.Points.Add(new PointF(x, y));

            using var session = new MapSession();
            var xml = new StringBuilder("<MapItems>");
            typeof(MapFile).GetMethod("HandlePolygon", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(session.Window, new object[] { xml, -1f, 50f, record });
            xml.Append("</MapItems>");
            Assert.That(session.Canvas.Paste(new Point(0, 0), xml.ToString()), Is.True);
            Check(session, "imported");
        }
    }
}
