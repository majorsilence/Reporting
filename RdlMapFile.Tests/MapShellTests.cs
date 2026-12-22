// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Globalization;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.RdlDesign.Tests;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;
using SkiaSharp;
using Color = System.Drawing.Color;
using Ids = Majorsilence.Reporting.RdlMapFile.MapCommandIds;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace Majorsilence.Reporting.RdlMapFile.Tests
{
    // The map designer's window: its ribbon, the list of shapes beside the canvas, the status bar, its
    // dialogs, and what it keeps from one run to the next.
    [TestFixture]
    public class MapShellTests : MapTests
    {
        private const string Regions = @"<MapData>
<Polygon><Points>60,70,300,50,330,210,180,250,50,200,60,70</Points><Keys>N,North</Keys><FillColor>#DCE6FB</FillColor></Polygon>
<Polygon><Points>300,50,560,80,590,240,330,210,300,50</Points><Keys>E, East</Keys></Polygon>
<Polygon><Points>50,260,210,260,220,410,70,430,50,260</Points></Polygon>
<Lines><Points>20,300,40,440</Points></Lines>
<Text><Value>Sales regions</Value><Location>240,300</Location><FontFamily>Arial</FontFamily><FontSize>14</FontSize></Text>
</MapData>";

        private MapSession Open(string map = Regions) => new MapSession(Write(map));

        private static IEnumerable<ToolStripItem> Below(ToolStripItem item) => new[] { item }.Concat(
            item is ToolStripDropDownItem menu ? menu.DropDownItems.OfType<ToolStripItem>().SelectMany(Below) : Enumerable.Empty<ToolStripItem>());

        private static IEnumerable<ToolStripItem> RibbonItems(MapSession session) =>
            session.Window.Chrome.Ribbon.TabPages.Cast<RibbonTabPage>().SelectMany(p => p.Groups.Cast<RibbonItemGroup>()).SelectMany(g => g.Items.Cast<MenuItem>())
                .SelectMany(i => i is RibbonItemStack stack ? stack.Rows.SelectMany(r => r.Items.Cast<MenuItem>()) : new[] { i })
                .OfType<ToolStripItem>().Concat(new[] { (ToolStripItem)session.Window.Chrome.Ribbon.ApplicationButton }).SelectMany(Below);

        private static T Part<T>(MapSession session, string field) =>
            (T)typeof(MapFile).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(session.Window);

        private static XmlNode Shape(MapSession session, int index) => session.Canvas.GetRoot().ChildNodes.OfType<XmlElement>().ElementAt(index);

        // Clicks a row of the list.
        private static void ClickRow(MapSession session, Rectangle row, Keys held = Keys.None)
        {
            Assert.That(row.IsEmpty, Is.False, "it has no row");
            Point p = session.Window.PointToClient(session.Window.Shapes.PointToScreen(new Point(row.X + 60, row.Y + row.Height / 2)));
            // what HeadlessRenderer's MouseDown calls, which takes no keys
            foreach (string method in new[] { "HandlePointerPressed", "HandlePointerReleased" })
                typeof(WindowBase).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(session.Window, new object[] { MouseButtons.Left, p.X, p.Y, held });
        }

        // Presses a button of the next message box; the count of boxes answered is in the array.
        private static int[] AnswerMessageBox(string button)
        {
            var given = new int[1];
            // not a single post: a file dialog before the box would use it up
            var timer = new Majorsilence.Forms.Timer { Interval = 10 };
            timer.Tick += (sender, e) =>
            {
                if (Application.OpenForms.Cast<Form>().LastOrDefault(f => f is MessageBoxForm) is not Form box)
                    return;
                timer.Dispose();
                given[0]++;
                Under(box.Controls.OfType<Control>()).OfType<Button>().First(b => b.Text == button).PerformClick();
            };
            timer.Start();
            return given;
        }

        private static IEnumerable<Control> Under(IEnumerable<Control> controls) =>
            controls.SelectMany(c => new[] { c }.Concat(Under(c.Controls.OfType<Control>())));

        private static void Replace(ShellCommand command, Action execute)
        {
            typeof(ShellCommand).GetField("_execute", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(command, execute);
            typeof(ShellCommand).GetField("_canExecute", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(command, new Func<bool>(() => true));
        }

        // ── Commands ─────────────────────────────────────────────────────────────

        // Everything the menus and the toolbar of the old window offered.
        private static readonly string[] s_oldCommands = new[]
        {
            Ids.FileNew, Ids.FileOpen, Ids.FileSave, Ids.FileSaveAs, Ids.FileImport, Ids.FileExit,
            Ids.EditUndo, Ids.EditCut, Ids.EditCopy, Ids.EditPaste, Ids.EditDelete, Ids.EditSelectAll,
            Ids.ToolSelect, Ids.ToolPolygon, Ids.ToolLine, Ids.ToolText,
            Ids.ShapesFindByKey, Ids.ShapesReducePoints, Ids.BackgroundSetImage,
            Ids.HelpHelp, Ids.HelpSupport, Ids.HelpAbout,
        }.Concat(new[] { 10, 20, 30, 40, 50 }.SelectMany(n => new[] { "Shapes.Shrink" + n, "Shapes.Grow" + n })).ToArray();

        [TestCaseSource(nameof(s_oldCommands))]
        public void EveryCommandTheOldWindowHad_IsReachable_AndItsItemRunsItOnce(string command)
        {
            using MapSession session = Open();
            session.Click(180, 150);
            int runs = 0;
            ShellCommand real = session.Window.Chrome.Commands[command];
            typeof(ShellCommand).GetField("_executeAsync", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(real, null);
            Replace(real, () => runs++);

            if (command == Ids.EditUndo)
            {
                // before the tab, not on the ribbon
                Button undo = session.Window.Chrome.DocumentRow.Controls.OfType<Button>().Single(b => b.Name == command);
                session.Window.Chrome.SyncViewCommands();
                undo.PerformClick();
                Assert.That(runs, Is.EqualTo(1));
                return;
            }
            Assert.That(session.Window.Chrome.Ribbon.ApplicationButton.Visible, Is.True, "the File menu");
            ToolStripItem[] items = RibbonItems(session).Where(i => session.Window.Chrome.CommandFor(i)?.Id == command).ToArray();
            Assert.That(items, Is.Not.Empty);
            foreach (ToolStripItem item in items)
            {
                runs = 0;
                item.PerformClick();
                Assert.That(runs, Is.EqualTo(1));
            }
        }

        [Test]
        public void EveryItem_HasANameInTheResources_AndEveryPictureIsThereAndUsed()
        {
            using MapSession session = Open();
            foreach (ToolStripItem item in RibbonItems(session))
            {
                Assert.That(item.Text ?? "", Does.Not.StartWith("Command."), "no caption");
                Assert.That(item.Text ?? "", Does.Not.StartWith("Ribbon."), "no caption");
            }
            foreach (var (key, name) in MapIcons.Lucide)
            {
                Assert.That(MapIcons.Set.Exists(name), Is.True, name);
                Assert.That(session.Window.Chrome.Commands.Contains(key) || key.StartsWith("Ribbon.") || key == MapIcons.NewTab || key == MapIcons.ThemeSwitchInDarkTheme,
                    Is.True, key + " is no command");
            }
            const string prefix = "Majorsilence.Reporting.RdlMapFile.Icons.Lucide.";
            string[] embedded = typeof(MapFile).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix) && n.EndsWith(".svg"))
                .Select(n => n.Substring(prefix.Length, n.Length - prefix.Length - 4)).ToArray();
            Assert.That(embedded, Is.Not.Empty);
            Assert.That(embedded.Except(MapIcons.Lucide.Values), Is.Empty, "embedded, but not shown");
            Assert.That(embedded.Where(ViewerIcons.Set.Exists), Is.Empty, "the viewer has it");
        }

        [TestCase(Keys.Control | Keys.O, Ids.FileOpen)]
        [TestCase(Keys.Control | Keys.S, Ids.FileSave)]
        [TestCase(Keys.Control | Keys.Z, Ids.EditUndo)]
        [TestCase(Keys.Control | Keys.X, Ids.EditCut)]
        [TestCase(Keys.Control | Keys.C, Ids.EditCopy)]
        [TestCase(Keys.Control | Keys.V, Ids.EditPaste)]
        public void AShortcut_RunsItsCommandOnce_AndInATextBoxTheEditingKeysAreTheBoxs(Keys keys, string command)
        {
            using MapSession session = Open();
            int runs = 0;
            ShellCommand real = session.Window.Chrome.CommandForKeys(keys);
            Assert.That(real?.Id, Is.EqualTo(command));
            typeof(ShellCommand).GetField("_executeAsync", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(real, null);
            Replace(real, () => runs++);

            session.Press(keys);
            Assert.That(runs, Is.EqualTo(1), "on the canvas");
            session.Window.Shapes.Focus();
            session.Press(keys);
            Assert.That(runs, Is.EqualTo(2), "on the list");

            bool editing = command.StartsWith("Edit.");
            session.Window.Chrome.ZoomBox.ComboBox.Focus();
            session.Press(keys);
            Assert.That(runs, Is.EqualTo(editing ? 2 : 3), "in the zoom box, come to with the keys");
            session.Canvas.Focus();
            ComboBox zoom = session.Window.Chrome.ZoomBox.ComboBox;
            Point p = session.Window.PointToClient(zoom.PointToScreen(new Point(12, zoom.Height / 2)));
            HeadlessRenderer.Click(session.Window, p.X, p.Y);
            session.Press(keys);
            Assert.That(runs, Is.EqualTo(editing ? 2 : 4), "in the zoom box, clicked");

            // a property's value is edited in a box of the grid's
            var value = new TextBox();
            Part<PropertyGrid>(session, "pgXmlNode").Controls.Add(value);
            value.Focus();
            session.Press(keys);
            Assert.That(runs, Is.EqualTo(editing ? 2 : 5), "in a property's value");
        }

        [Test]
        public void Delete_OnTheCanvasOrTheList_DeletesOnce()
        {
            using MapSession session = Open();
            session.Click(180, 150);
            session.Press(Keys.Delete);
            Assert.That(session.Window.Shapes.CountOf("Polygon"), Is.EqualTo(2));
            ClickRow(session, session.Window.Shapes.BoundsOf(Shape(session, 0)));
            session.Press(Keys.Delete);
            Assert.That(session.Window.Shapes.CountOf("Polygon"), Is.EqualTo(1));
            session.Do(Ids.EditUndo);
            session.Do(Ids.EditUndo);
            Assert.That(session.Window.Shapes.Names(), Is.EqualTo(new[] { "North", "East", "Polygon 3", "Sales regions", "Line 1" }));
        }

        [Test]
        public void TheTools_ShowWhichIsInHand_AndEscapePutsItDown()
        {
            using MapSession session = Open();
            ToolStripItem Item(string id) => RibbonItems(session).Single(i => session.Window.Chrome.CommandFor(i)?.Id == id);
            Item(Ids.ToolLine).PerformClick();
            Assert.That(Item(Ids.ToolLine).Checked, Is.True);
            Assert.That(Item(Ids.ToolSelect).Checked, Is.False);
            session.Press(Keys.Escape);
            Assert.That(Item(Ids.ToolLine).Checked, Is.False);
            Assert.That(Item(Ids.ToolSelect).Checked, Is.True);
        }

        [Test]
        public void TheZoom_IsSetFromTheBox_InSteps_AndToFit_AndBothPlacesShowIt()
        {
            using MapSession session = Open();
            MapChrome chrome = session.Window.Chrome;
            chrome.ZoomBox.Text = "150%";
            Assert.That(session.Canvas.Zoom, Is.EqualTo(1.5f));
            session.Do(Ids.ZoomIn);
            Assert.That(session.Canvas.Zoom, Is.EqualTo(2f));
            session.Do(Ids.ZoomOut);
            session.Do(Ids.ZoomOut);
            Assert.That(session.Canvas.Zoom, Is.EqualTo(1.25f));
            Assert.That(chrome.ZoomBox.Text, Is.EqualTo("125%"));
            Assert.That(chrome.StatusTexts.Last(), Is.EqualTo("125%"));
            session.Do(Ids.ZoomActualSize);
            Assert.That(session.Canvas.Zoom, Is.EqualTo(1f));

            // the wheel's zoom is shown rounded, and is not rounded for it
            session.Canvas.Zoom = 1.234f;
            Assert.That(chrome.ZoomBox.Text, Is.EqualTo("123%"));
            Assert.That(session.Canvas.Zoom, Is.EqualTo(1.234f));

            session.Do(Ids.ZoomFitMap);
            Assert.That(session.Canvas.Zoom * 540, Is.LessThan(session.Canvas.Width).And.GreaterThan(session.Canvas.Width / 3));
            Assert.That(session.Canvas.Modified, Is.False, "looking changes nothing");
        }

        // ── The list of shapes ───────────────────────────────────────────────────

        [Test]
        public void TheList_NamesTheShapesByKind()
        {
            using MapSession session = Open();
            Assert.That(session.Window.Shapes.Names(), Is.EqualTo(new[] { "North", "East", "Polygon 3", "Sales regions", "Line 1" }));
            Assert.That(session.Window.Chrome.StatusTexts[2], Is.EqualTo("Polygons: 3   Lines: 1   Text: 1"));
        }

        [Test]
        public void ChoosingARow_SelectsTheShapeOnTheCanvas()
        {
            using MapSession session = Open();
            ShapeList list = session.Window.Shapes;
            ClickRow(session, list.BoundsOf(Shape(session, 1)));
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 1) }));
            Assert.That(Part<PropertyGrid>(session, "pgXmlNode").SelectedObject, Is.InstanceOf<PropertyPolygon>());
            Assert.That(Part<SidePanel>(session, "_propertiesPanel").Header.Detail, Is.EqualTo("East"));

            ClickRow(session, list.BoundsOf(Shape(session, 4)), Keys.Control);
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 1), Shape(session, 4) }));
            ClickRow(session, list.BoundsOf(Shape(session, 1)), Keys.Control);
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 4) }));

            ClickRow(session, list.BoundsOf(Shape(session, 0)));
            ClickRow(session, list.BoundsOf(Shape(session, 2)), Keys.Shift);
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 0), Shape(session, 1), Shape(session, 2) }));
            Assert.That(session.Window.Chrome.StatusTexts[0], Is.EqualTo("3 shapes selected"));
        }

        [Test]
        public void TheKeys_WalkTheList()
        {
            using MapSession session = Open();
            ClickRow(session, session.Window.Shapes.BoundsOf(Shape(session, 0)));
            session.Press(Keys.Down);
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 1) }));
            session.Press(Keys.Up);
            session.Press(Keys.Shift | Keys.Down);
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 0), Shape(session, 1) }));
            session.Press(Keys.End);
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 3) }), "the line is last");
            session.Press(Keys.Left);
            Assert.That(session.Window.Shapes.BoundsOf(Shape(session, 3)), Is.EqualTo(Rectangle.Empty), "its group is closed");
        }

        [Test]
        public void SelectingOnTheCanvas_ShowsInTheList_AlsoInAGroupThatIsClosed()
        {
            using MapSession session = Open();
            ShapeList list = session.Window.Shapes;
            session.Click(180, 150);
            Assert.That(list.SelectedNames(), Is.EqualTo(new[] { "North" }));
            Assert.That(session.Window.Chrome.StatusTexts.Take(2), Is.EqualTo(new[] { "Polygon North", "Points: 6" }));
            session.Press(Keys.Tab);
            Assert.That(list.SelectedNames(), Is.EqualTo(new[] { "East" }));

            ClickRow(session, list.CaptionBounds("Polygon"));
            Assert.That(list.Names(), Is.EqualTo(new[] { "Sales regions", "Line 1" }));
            session.Click(180, 150);
            Assert.That(list.SelectedNames(), Is.EqualTo(new[] { "North" }), "it opens for it");
            session.Do(Ids.EditSelectAll);
            Assert.That(list.SelectedNames().Count(), Is.EqualTo(5));
        }

        [Test]
        public void TheList_FollowsWhatIsDrawnRenamedAndUndone_AndIsNotMadeAgainForAMove()
        {
            using MapSession session = Open();
            ShapeList list = session.Window.Shapes;
            session.Do(Ids.ToolLine);
            session.Click(400, 400);
            session.Click(450, 450);
            Assert.That(list.Names(), Does.Contain("Line 2"));
            session.Press(Keys.Escape);

            session.Click(180, 150);
            var polygon = new PropertyPolygon(session.Canvas) { Keys = new[] { "N", "Northern region" } };
            Assert.That(list.SelectedNames(), Is.EqualTo(new[] { "Northern region" }));
            Assert.That(session.Window.Chrome.StatusTexts[0], Is.EqualTo("Polygon Northern region"));
            Assert.That(Part<SidePanel>(session, "_propertiesPanel").Header.Detail, Is.EqualTo("Northern region"));
            session.Do(Ids.EditUndo);
            Assert.That(list.Names(), Does.Contain("North").And.Not.Contain("Northern region"));
            Assert.That(session.Window.Chrome.StatusTexts[0], Is.EqualTo("Polygon North"));

            int builds = list.Builds;
            session.Press(Keys.Right);
            session.Paint();
            Assert.That(list.Builds, Is.EqualTo(builds));
        }

        [Test]
        public void AShapeOutOfView_IsScrolledToWhenItsRowIsChosen()
        {
            using MapSession session = Open("<MapData><Polygon><Points>10,10,50,10,50,50,10,10</Points></Polygon><Polygon><Points>3000,2500,3050,2500,3050,2550,3000,2500</Points></Polygon></MapData>");
            ClickRow(session, session.Window.Shapes.BoundsOf(Shape(session, 1)));
            Assert.That(Ink(session), Is.GreaterThan(20), "its outline is on the canvas");
            Assert.That(session.Canvas.Zoom, Is.EqualTo(1f));
        }

        // How many pixels of the canvas have the colour of a selection.
        private static int Ink(MapSession session)
        {
            using SKBitmap picture = SKBitmap.Decode(session.Paint());
            Rectangle canvas = new Rectangle(session.Window.PointToClient(session.Canvas.PointToScreen(Point.Empty)), session.Canvas.Size);
            var blue = new SKColor(0x2f, 0x5b, 0xd8);
            return Enumerable.Range(canvas.Left, canvas.Width).Sum(x => Enumerable.Range(canvas.Top, canvas.Height).Count(y => picture.GetPixel(x, y) == blue));
        }

        [Test]
        public void ThousandsOfShapes_AreListedAndSelectedWithoutDelay()
        {
            var map = new StringBuilder("<MapData>");
            for (int i = 0; i < 5000; i++)
            {
                int x = i % 100 * 12, y = i / 100 * 12;
                map.Append($"<Polygon><Points>{x},{y},{x + 10},{y},{x + 10},{y + 10},{x},{y}</Points><Keys>K{i},Shape number {i}</Keys></Polygon>");
            }
            using MapSession session = Open(map.Append("</MapData>").ToString());
            ShapeList list = session.Window.Shapes;
            Assert.That(list.CountOf("Polygon"), Is.EqualTo(5000));
            int builds = list.Builds;

            var time = System.Diagnostics.Stopwatch.StartNew();
            ClickRow(session, list.BoundsOf(Shape(session, 3)));
            session.Press(Keys.End);        // the caption of the lines, which there are none of
            session.Press(Keys.Up);
            session.Press(Keys.Up);
            Assert.That(session.Canvas.SelectedList, Is.EqualTo(new[] { Shape(session, 4999) }));
            Rectangle row = list.BoundsOf(Shape(session, 4999));
            Assert.That(row.Top >= 0 && row.Bottom <= list.Height, Is.True, "the row is in view: " + row);
            session.Canvas.Focus();
            for (int i = 0; i < 20; i++)
                session.Press(Keys.Right);
            session.Do(Ids.EditSelectAll);
            session.Paint();
            Assert.That(list.SelectedNames().Count(), Is.EqualTo(5000));
            time.Stop();

            Assert.That(list.Builds, Is.EqualTo(builds), "neither moving nor selecting makes the rows again");
            Assert.That(time.Elapsed.TotalSeconds, Is.LessThan(10), "it takes a fraction of this");
            TestContext.Out.WriteLine("5,000 shapes: " + time.ElapsedMilliseconds + " ms");

            session.Do(Ids.EditDelete);
            Assert.That(list.CountOf("Polygon"), Is.Zero);
            session.Do(Ids.EditUndo);
            Assert.That(list.CountOf("Polygon"), Is.EqualTo(5000));
            Assert.That(list.Builds, Is.EqualTo(builds + 2), "once for each");
        }

        [Test]
        public void ThePanels_CanBeHiddenAndShown()
        {
            using MapSession session = Open();
            int width = session.Canvas.Width;
            session.Do(Ids.ViewShapesPanel);
            session.Do(Ids.ViewPropertiesPanel);
            session.Paint();
            Assert.That(session.Canvas.Width, Is.GreaterThan(width + 500));
            session.Do(Ids.ViewShapesPanel);
            session.Do(Ids.ViewPropertiesPanel);
            session.Paint();
            Assert.That(session.Canvas.Width, Is.EqualTo(width));
        }

        // ── Files ────────────────────────────────────────────────────────────────

        [Test]
        public void AChange_IsMarkedOnTheTabAndInTheTitle_UntilItIsSaved()
        {
            using MapSession session = Open();
            TabControl tabs = Part<TabControl>(session, "mainTC");
            Assert.That(tabs.TabPages[0].Text, Is.EqualTo("sample.xml"));
            session.Click(180, 150);
            session.Do(Ids.EditDelete);
            Assert.That(session.Canvas.Modified, Is.True, "deleting is a change");
            Assert.That(tabs.TabPages[0].Text, Is.EqualTo("sample.xml*"));
            Assert.That(session.Window.Text, Does.EndWith("sample.xml*"));
            Assert.That(session.Window.Chrome.UndoText(), Is.EqualTo("Undo Delete"));
            session.Do(Ids.FileSave);
            Assert.That(session.Canvas.Modified, Is.False);
            Assert.That(tabs.TabPages[0].Text, Is.EqualTo("sample.xml"));
            Assert.That(session.Canvas.CanUndo, Is.False, "as it always was");
            Assert.That(XDocument.Load(session.Canvas.File).Root.Elements("Polygon").Count(), Is.EqualTo(2));
        }

        [Test]
        public void ClosingAChangedMap_AsksOnce_AndCancelKeepsItOpen()
        {
            using MapSession session = Open();
            session.Click(180, 150);
            session.Press(Keys.Right);
            int[] given = AnswerMessageBox("Cancel");
            session.Do(Ids.FileExit);
            Assert.That(given[0], Is.EqualTo(1));
            Assert.That(session.Window.Visible, Is.True);
            given = AnswerMessageBox("No");
            session.Do(Ids.FileExit);
            Assert.That(given[0], Is.EqualTo(1));
            Assert.That(session.Window.Visible, Is.False);
        }

        [Test]
        public void AMapThatCannotBeWritten_KeepsItsNameAndItsChanges()
        {
            using MapSession session = Open();
            string file = session.Canvas.File;
            session.Click(180, 150);
            session.Press(Keys.Right);
            HeadlessRenderer.SaveFileResponse = _ => Path.Combine(Folder, "no such folder", "map.xml");
            try
            {
                int[] given = AnswerMessageBox("OK");
                session.Do(Ids.FileSaveAs);
                Assert.That(given[0], Is.EqualTo(1), "it says why");
            }
            finally
            {
                HeadlessRenderer.SaveFileResponse = null;
            }
            Assert.That(session.Canvas.File, Is.EqualTo(file));
            Assert.That(session.Canvas.Modified, Is.True);
        }

        [Test]
        public void OpenAndNew_ReplaceTheMap_AndOneThatCannotBeReadDoesNot()
        {
            using MapSession session = Open();
            session.Click(180, 150);
            string other = Write("<MapData><Text><Value>Other</Value><Location>5,5</Location></Text></MapData>", "other.xml"), bad = Write("<Nothing/>", "bad.xml");
            string next = bad;
            HeadlessRenderer.OpenFileResponse = _ => new[] { next };
            try
            {
                int[] given = AnswerMessageBox("OK");
                session.Do(Ids.FileOpen);
                Assert.That(given[0], Is.EqualTo(1), "it says why");
                Assert.That(session.Window.Shapes.Names(), Does.Contain("North"));
                next = other;
                session.Do(Ids.FileOpen);
            }
            finally
            {
                HeadlessRenderer.OpenFileResponse = null;
            }
            Assert.That(session.Window.Shapes.Names(), Is.EqualTo(new[] { "Other" }));
            Assert.That(session.Window.Text, Does.EndWith("other.xml"));
            Assert.That(session.Window.Shapes.SelectedNames(), Is.Empty);
            session.Do(Ids.FileNew);
            Assert.That(session.Window.Shapes.Names(), Is.Empty);
            Assert.That(session.Window.Text, Is.EqualTo("Map File Designer - untitled"));
        }

        // ── Theme and settings ───────────────────────────────────────────────────

        [Test]
        public void TheThemeSwitch_IsKeptForTheNextRun_WithWhatElseTheFileSays()
        {
            using (MapSession session = Open())
            {
                Assert.That(session.Window.Chrome.IsDarkTheme(), Is.False, "light until it is chosen");
                Assert.That(File.Exists(MapState.FileName), Is.False);
                File.WriteAllText(MapState.FileName, "<mapdesignerstate><Later>1</Later></mapdesignerstate>");
            }
            using (MapSession session = Open())
            {
                session.Window.Chrome.ThemeButton.PerformClick();
                Assert.That(session.Window.Chrome.IsDarkTheme(), Is.True);
            }
            Assert.That(XDocument.Load(MapState.FileName).Root.Element("Later")?.Value, Is.EqualTo("1"));
            using (MapSession session = Open())
                Assert.That(session.Window.Chrome.IsDarkTheme(), Is.True);
        }

        [TestCase("<mapdesignerstate><Theme>Neon</Theme></mapdesignerstate>")]
        [TestCase("<mapdesignerstate/>")]
        [TestCase("<somethingelse><Theme>Modern Dark</Theme></somethingelse>")]
        [TestCase("not xml")]
        [TestCase("")]
        public void SettingsThatCannotBeUsed_GiveTheLightTheme(string state)
        {
            File.WriteAllText(MapState.FileName, state);
            using MapSession session = Open();
            Assert.That(Theme.CurrentStyleSheets.LastOrDefault()?.Name, Is.EqualTo("Modern Light"));
        }

        [TestCase("Modern Light")]
        [TestCase("Modern Dark")]
        public void TheWindow_CanBeRead(string theme)
        {
            File.WriteAllText(MapState.FileName, $"<mapdesignerstate><Theme>{theme}</Theme></mapdesignerstate>");
            Application.UiScale = 2;
            try
            {
                using MapSession session = Open();
                ToolStripItem Item(string id) => RibbonItems(session).First(i => i.Name == id);
                RibbonReadability.Check(session.Window, session.Window.Chrome.Ribbon, Item(Ids.FileOpen), Item(Ids.ToolSelect));

                ShapeList list = session.Window.Shapes;
                session.Canvas.Select(new[] { Shape(session, 1) });
                using SKBitmap picture = SKBitmap.Decode(session.Window.CapturePng());
                Point origin = session.Window.PointToClient(list.PointToScreen(Point.Empty));
                foreach (var (what, row) in new[]
                         {
                             ("a row", list.BoundsOf(Shape(session, 0))), ("a selected row", list.BoundsOf(Shape(session, 1))), ("a caption", list.CaptionBounds("Text")),
                         })
                {
                    row.Offset(origin);
                    float Contrast(int left, int right) => RibbonReadability.InkContrast(picture, Rectangle.FromLTRB(left, row.Top + 3, right, row.Bottom - 4));
                    int indent = what == "a caption" ? 22 : 0;
                    Assert.That(Contrast(row.Left + 20 - indent, row.Left + 42 - indent), Is.GreaterThanOrEqualTo(3f), what + ": icon");
                    Assert.That(Contrast(row.Left + 44 - indent, row.Left + 72 - indent), Is.GreaterThanOrEqualTo(4.5f), what + ": text");
                    Assert.That(Contrast(row.Right - 24, row.Right - 6), Is.GreaterThanOrEqualTo(4.5f), what + ": key or count");
                }
                StatusStrip bar = session.Window.Chrome.StatusBar;
                int barTop = session.Window.PointToClient(bar.PointToScreen(Point.Empty)).Y;    // below the title bar, where that is drawn here
                Assert.That(RibbonReadability.InkContrast(picture, new Rectangle(4, barTop + 4, 80, bar.Height - 8)), Is.GreaterThanOrEqualTo(4.5f), "the status bar");
            }
            finally
            {
                Application.UiScale = 1;
            }
        }

        [Test]
        public void TheMapsOwnColours_AreTheSameInBothThemes_AndTheGroundIsTheThemes()
        {
            using MapSession session = Open();
            var seen = new List<(SKColor Fill, SKColor Paper, SKColor Ground)>();
            for (int i = 0; i < 2; i++)
            {
                using SKBitmap picture = SKBitmap.Decode(session.Paint());
                Point at = session.Window.PointToClient(session.Canvas.PointToScreen(Point.Empty));
                seen.Add((picture.GetPixel(at.X + 180, at.Y + 150), picture.GetPixel(at.X + 500, at.Y + 400), picture.GetPixel(at.X - 6, at.Y + 150)));
                session.Do(Ids.ViewToggleTheme);
            }
            Assert.That(seen.Select(s => s.Fill), Is.All.EqualTo(new SKColor(0xDC, 0xE6, 0xFB)));
            Assert.That(seen.Select(s => s.Paper), Is.All.EqualTo(SKColors.White));
            Assert.That(seen[0].Ground, Is.Not.EqualTo(seen[1].Ground));
            Assert.That(session.Canvas.Modified, Is.False);
        }

        // ── Dialogs and texts ────────────────────────────────────────────────────

        [Test]
        public void FindByKey_SelectsThePolygonsWithTheKeysChosen()
        {
            using MapSession session = Open();
            using var dialog = new DialogFindByKey(session.Canvas);
            dialog.Show();
            Assert.That(Under(dialog.Controls.OfType<Control>()).OfType<DialogHeader>().Single().Text, Is.EqualTo("Find Polygons By Key"));
            ListBox keys = Under(dialog.Controls.OfType<Control>()).OfType<ListBox>().Single();
            Assert.That(keys.Items.Cast<string>(), Does.Contain("North"));
            keys.SelectedIndex = keys.Items.IndexOf("North");
            ((Button)dialog.AcceptButton).PerformClick();
            Assert.That(session.Window.Shapes.SelectedNames(), Is.EqualTo(new[] { "North" }));
        }

        [Test]
        public void HelpSupportAndTheAboutBox_OpenTheirPages()
        {
            var opened = new List<string>();
            Action<string> usual = MapFile.OpenUrl;
            MapFile.OpenUrl = opened.Add;
            try
            {
                using MapSession session = Open();
                session.Do(Ids.HelpHelp);
                session.Do(Ids.HelpSupport);
                Assert.That(opened, Has.Count.EqualTo(2));

                using var about = new DialogAbout();
                about.Show();
                HeadlessRenderer.CapturePng(about, about.ClientSize.Width, about.ClientSize.Height);
                Control[] all = Under(about.Controls.OfType<Control>()).ToArray();
                Assert.That(all.OfType<DialogHeader>().Single().About, Does.StartWith("Version "));
                Assert.That(all.OfType<TextBox>().Single().Text, Does.Contain("fyiReporting Software, LLC").And.Contain("Apache License"), "the notice the licence requires");
                LinkLabel link = all.OfType<LinkLabel>().First();
                Point p = about.PointToClient(link.PointToScreen(new Point(20, link.Height / 2)));
                HeadlessRenderer.MouseDown(about, p.X, p.Y);
                HeadlessRenderer.MouseUp(about, p.X, p.Y);
                Assert.That(opened, Has.Count.EqualTo(3));
                Assert.That(opened, Is.All.StartWith("https://github.com/majorsilence/Reporting"));
            }
            finally
            {
                MapFile.OpenUrl = usual;
            }
        }

        [Test]
        public void TheTranslationsOfTheOldMenus_AreTheRibbonsNow()
        {
            CultureInfo.CurrentUICulture = new CultureInfo("ru-RU");
            using MapSession session = Open();
            Assert.That(session.Window.Text, Does.StartWith("Редактор карт"));
            Assert.That(session.Window.Chrome.Caption(Ids.ShapesFindByKey), Is.EqualTo("Выбрать по ключу..."));
            Assert.That(session.Window.Chrome.Caption(Ids.ViewShapesPanel), Is.EqualTo("Shapes list"), "new, so English");
        }

        [Test]
        public void AFileThatIsNotThere_GivenAtTheStart_LeavesANewMap()
        {
            int[] given = AnswerMessageBox("OK");
            using var session = new MapSession(Path.Combine(Folder, "none.xml"));
            Assert.That(given[0], Is.EqualTo(1));
            Assert.That(session.Canvas.IsEmpty, Is.True);
        }
    }
}
