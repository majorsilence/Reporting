// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl.Utility;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;
using SkiaSharp;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The properties panel: its header, its place-in-the-report line, the Common view's fields and
    // how they edit the report (as the grid does, one undo step each), and the Common | All choice.
    [TestFixture]
    [NonParallelizable]
    public class PropertiesPanelTests
    {
        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Description>Regional sales summary</Description>
  <Author>Peter</Author>
  <Width>7.5in</Width>
  <PageWidth>8.5in</PageWidth>
  <PageHeight>11in</PageHeight>
  <DataSources>
    <DataSource Name=""DS1""><ConnectionProperties><DataProvider>xml</DataProvider><ConnectString /></ConnectionProperties></DataSource>
  </DataSources>
  <DataSets>
    <DataSet Name=""Sales""><Query><DataSourceName>DS1</DataSourceName><CommandText>sales</CommandText></Query><Fields><Field Name=""Region""><DataField>Region</DataField></Field></Fields></DataSet>
  </DataSets>
  <Body>
    <Height>4in</Height>
    <ReportItems>
      <Textbox Name=""Title""><Top>0.25in</Top><Left>0.25in</Left><Width>3in</Width><Height>0.35in</Height><Value>Regional sales</Value><Style><FontSize>16pt</FontSize><Color>Navy</Color></Style></Textbox>
      <Textbox Name=""Subtitle""><Top>0.75in</Top><Left>0.25in</Left><Width>3in</Width><Height>0.3in</Height><Value>=Globals!ExecutionTime</Value><Style><FontSize>12pt</FontSize><Color>Navy</Color></Style></Textbox>
      <Line Name=""Rule""><Top>0.6in</Top><Left>0.25in</Left><Width>3in</Width><Height>0in</Height></Line>
      <Table Name=""SalesTable"">
        <DataSetName>Sales</DataSetName>
        <Top>1.5in</Top><Left>0.25in</Left>
        <TableColumns><TableColumn><Width>2in</Width></TableColumn></TableColumns>
        <Header><TableRows><TableRow><Height>0.3in</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""hRegion""><Value>Region</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows></Header>
        <Details><TableRows><TableRow><Height>0.3in</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""txtRegion""><Value>=Fields!Region.Value</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows></Details>
      </Table>
    </ReportItems>
  </Body>
</Report>";

        private RdlDesigner _designer;
        private IDisposable _uiThread;
        private string _settingsFolder;
        private DesignerDocument _document;

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();
            _settingsFolder = "PropertiesPanelTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
            _designer = new RdlDesigner("PropertiesPanelTests", false);
        }

        [TearDown]
        public void TearDown()
        {
            _designer.Dispose();
            _uiThread.Dispose();
            DesignerTheme.Apply(nameof(BuiltInTheme.Default), null);
            ReportingBranding.Current = new ReportingBranding();
            Paths.ApplicationFolderName = "MajorsilenceReporting";
            foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            {
                string dir = Path.Combine(Environment.GetFolderPath(folder), _settingsFolder);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        private static T Wait<T>(Task<T> task)
        {
            HeadlessRenderer.PumpUntil(() => task.IsCompleted);
            return task.GetAwaiter().GetResult();
        }

        private PropertyCtl Panel => DesignerShell.Field<PropertyCtl>(_designer, "mainProperties");

        private CommonPropertiesView Common => Panel.CommonView;

        private DesignCtl DesignCtl => (DesignCtl)typeof(PropertyCtl).GetField("_DesignCtl", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Panel);

        private XmlDocument Report => _document.ReportDocument;

        private XmlNode Node(string name) => Report.SelectSingleNode($"//*[@Name='{name}']");

        // Shows the window at the size of a desktop, opened on the test report.
        private void Open()
        {
            _designer.Size = new System.Drawing.Size(1440, 900);
            _designer.Show();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            HeadlessRenderer.PumpUntil(() => _designer.KeyPreview && clock.ElapsedMilliseconds > 150);
            _document = Wait(_designer.OpenDocumentAsync(null, Rdl, false));
            Pump();
        }

        private static void Pump(int milliseconds = 60)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            HeadlessRenderer.PumpUntil(() => clock.ElapsedMilliseconds > milliseconds);
        }

        // Selects report items on the design surface, as clicks (Ctrl for the second on) do.
        private void Select(params string[] names)
        {
            if (names.Length == 0)
                _document.DrawCtl.ClearSelected();
            else
            {
                _document.DrawCtl.SetSelection(Node(names[0]), false);
                foreach (string name in names.Skip(1))
                    _document.DrawCtl.AddSelection(Node(name));
            }
            DesignerShell.Invoke(_designer, "SelectionChanged", _designer, EventArgs.Empty);
            Pump();
        }

        private int UndoSteps => ((Stack)typeof(Undo).GetField("_actions", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(DesignCtl.UndoObject)).Count;

        private string Style(string item, string element) =>
            Node(item).SelectSingleNode($"*[local-name()='Style']/*[local-name()='{element}']")?.InnerText;

        private string Child(string item, string element) =>
            Node(item).SelectSingleNode($"*[local-name()='{element}']")?.InnerText;

        // Types into a Common field and presses Enter.
        private static void Type(TextField field, string text)
        {
            field.Box.Focus();
            field.Box.Text = text;
            field.Commit();
        }

        // Edits a property in the All view's grid as a user does: opens its row's editor, types, and
        // presses Enter. The grid's editing is the toolkit's own, reached by reflection.
        private void GridEdit(string parent, string property, string text)
        {
            Panel.View = PropertiesView.All;
            Pump();
            PropertyGrid grid = Panel.Grid;
            Type gridType = typeof(PropertyGrid);
            var rows = (IReadOnlyList<GridItem>)gridType.GetProperty("VisibleRows", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(grid);
            GridItem parentRow = rows.First(r => r.PropertyDescriptor?.Name == parent && r.Parent?.PropertyDescriptor == null);
            parentRow.Expanded = true;
            Pump();
            rows = (IReadOnlyList<GridItem>)gridType.GetProperty("VisibleRows", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(grid);
            int index = rows.ToList().FindIndex(r => r.PropertyDescriptor?.Name == property && r.Parent?.PropertyDescriptor?.Name == parent);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), $"the grid lists {parent}.{property}");
            gridType.GetMethod("BeginEdit", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(grid, new object[] { index });
            var editor = (Control)gridType.GetProperty("EditingControl", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(grid);
            Assert.That(editor, Is.Not.Null, "the grid opened an editor");
            editor.Text = text;
            gridType.GetMethod("EndEdit", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(grid, new object[] { true });
            Pump();
        }

        // ── Header and breadcrumb ────────────────────────────────────────────────

        [Test]
        public void Header_NamesATextbox_WithItsTypeNameAndIcon()
        {
            Open();
            Select("Title");

            Assert.That(Panel.HeaderType, Is.EqualTo("Text box"));
            Assert.That(Panel.HeaderName, Is.EqualTo("Title"));
            Assert.That(Panel.HeaderIconKey, Is.EqualTo(DesignerIcons.PanelItemPrefix + "Textbox"));
            Assert.That(DesignerIcons.LucideName(Panel.HeaderIconKey), Is.EqualTo("type"));
        }

        [Test]
        public void Header_NamesATable_WithItsTypeNameAndIcon()
        {
            Open();
            Select("SalesTable");

            Assert.That(Panel.HeaderType, Is.EqualTo("Table"));
            Assert.That(Panel.HeaderName, Is.EqualTo("SalesTable"));
            Assert.That(DesignerIcons.LucideName(Panel.HeaderIconKey), Is.EqualTo("table"));
        }

        [Test]
        public void Header_NamesTheReport_WhenNothingIsSelected()
        {
            Open();
            Select();

            Assert.That(Panel.HeaderType, Is.EqualTo("Report"));
            Assert.That(Panel.HeaderName, Is.Empty);
            Assert.That(DesignerIcons.LucideName(Panel.HeaderIconKey), Is.EqualTo("file-text"));
            Assert.That(Panel.SelectedObject, Is.InstanceOf<PropertyReport>());
            Assert.That(Common.SectionKeys, Is.EqualTo(new[] { "Panel.Section.Page", "Panel.Section.Report" }));
            Assert.That(Common.TextFieldFor("Author").Box.Text, Is.EqualTo("Peter"));
        }

        [Test]
        public void Breadcrumb_ShowsTheTableAndRowOfATextboxInACell()
        {
            Open();
            Select("txtRegion");

            Assert.That(Panel.Breadcrumb, Is.EqualTo(new[] { "SalesTable", "Detail" }));

            Select("hRegion");
            Assert.That(Panel.Breadcrumb, Is.EqualTo(new[] { "SalesTable", "Header" }));

            Select("Title");
            Assert.That(Panel.Breadcrumb, Is.EqualTo(new[] { "Body" }), "an item straight in the body shows the body");
        }

        [Test]
        public void Breadcrumb_ClickingTheTable_SelectsIt()
        {
            Open();
            Select("txtRegion");

            Panel.SelectItem(Node("SalesTable"));
            Pump();

            Assert.That(_document.DrawCtl.SelectedList, Is.EqualTo(new[] { Node("SalesTable") }));
            Assert.That(Panel.HeaderType, Is.EqualTo("Table"));
        }

        // ── Common | All ─────────────────────────────────────────────────────────

        [Test]
        public void TheSwitch_ChangesView_AndTheViewStaysAcrossSelections()
        {
            Open();
            Select("Title");
            Assert.That(Panel.View, Is.EqualTo(PropertiesView.Common), "Common is the first view");
            Assert.That(Panel.ShowsCommon, Is.True);
            Assert.That(Common.Visible && !Panel.Grid.Visible, Is.True);

            var viewSwitch = (SegmentedSwitch)Panel.Controls.Find("viewSwitch", true).Single();
            viewSwitch.SelectedIndex = 1;      // what a click on "All" does
            Assert.That(Panel.View, Is.EqualTo(PropertiesView.All));
            Assert.That(Panel.Grid.Visible && !Common.Visible, Is.True);

            Select("SalesTable");
            Assert.That(Panel.View, Is.EqualTo(PropertiesView.All), "the choice is kept for the next selection");
            Assert.That(Panel.Grid.Visible, Is.True);

            viewSwitch.SelectedIndex = 0;
            Select("Title");
            Assert.That(Panel.ShowsCommon, Is.True);
        }

        [Test]
        public void TheView_IsSavedInTheStateFile_AndReadBack()
        {
            var first = (Task)DesignerShell.Invoke(_designer, "GetStartupStateAsync");     // as the window does when it loads
            HeadlessRenderer.PumpUntil(() => first.IsCompleted);
            Panel.View = PropertiesView.All;
            DesignerShell.Invoke(_designer, "SaveStartupState");

            string state = Path.Combine(Paths.MajorsilenceRoamingFolder(), "designerstate.xml");
            var saved = new XmlDocument();
            saved.Load(state);
            Assert.That(saved.SelectSingleNode("/designerstate/PropertiesView")?.InnerText, Is.EqualTo("all"));

            using var next = new RdlDesigner("PropertiesPanelTests2", false);
            var panel = DesignerShell.Field<PropertyCtl>(next, "mainProperties");
            Assert.That(panel.View, Is.EqualTo(PropertiesView.Common), "a new window starts in Common");
            var load = (Task)DesignerShell.Invoke(next, "GetStartupStateAsync");
            HeadlessRenderer.PumpUntil(() => load.IsCompleted);
            Assert.That(panel.View, Is.EqualTo(PropertiesView.All), "the window reads the view it saved");
        }

        [Test]
        public void ATypeWithoutACommonLayout_IsShownInAll_WithoutChangingTheChoice()
        {
            Open();
            Select("Rule");

            Assert.That(Panel.View, Is.EqualTo(PropertiesView.Common));
            Assert.That(Panel.ShowsCommon, Is.False);
            Assert.That(Panel.Grid.Visible, Is.True);
            Assert.That(Common.Visible, Is.False);
            Assert.That(Panel.HeaderType, Is.EqualTo("Line"));

            Select("Title");
            Assert.That(Panel.ShowsCommon, Is.True, "the next textbox is shown in Common again");
        }

        // ── Editing ──────────────────────────────────────────────────────────────

        [Test]
        public void Width_TypedInCommon_ChangesTheReportAsTheGridDoes_InOneUndoStep()
        {
            Open();
            Select("Title");
            string before = Report.OuterXml;
            int steps = UndoSteps;

            TextField width = Common.TextFieldFor("Size.Width");
            Assert.That(width.Box.Text, Is.EqualTo("3in"));
            Type(width, "2in");

            Assert.That(Child("Title", "Width"), Is.EqualTo("2in"));
            Assert.That(UndoSteps, Is.EqualTo(steps + 1), "one edit is one undo step");
            string common = Report.OuterXml;
            string description = DesignCtl.UndoObject.Description;

            _designer.Commands["Edit.Undo"].Execute();      // as Ctrl+Z does
            Pump();
            Assert.That(Report.OuterXml, Is.EqualTo(before), "the step undoes the edit");
            Assert.That(Common.TextFieldFor("Size.Width").Box.Text, Is.EqualTo("3in"), "the field follows the undo");

            Select("Title");
            GridEdit("Size", "Width", "2in");
            Assert.That(Report.OuterXml, Is.EqualTo(common), "the grid makes the same change");
            Assert.That(DesignCtl.UndoObject.Description, Is.EqualTo(description), "with the same undo description");
        }

        [Test]
        public void AnInvalidWidth_IsRefused_AsTheGridRefusesIt()
        {
            Open();
            Select("Title");
            string before = Report.OuterXml;
            int steps = UndoSteps;

            TextField width = Common.TextFieldFor("Size.Width");
            Type(width, "abc");

            Assert.That(Common.LastRefusal, Is.Not.Null, "the value was refused");
            Assert.That(Report.OuterXml, Is.EqualTo(before));
            Assert.That(UndoSteps, Is.EqualTo(steps));
            Assert.That(width.Box.Text, Is.EqualTo("3in"), "the field goes back to the value");

            GridEdit("Size", "Width", "abc");
            Assert.That(Report.OuterXml, Is.EqualTo(before), "the grid refuses it too");
        }

        [Test]
        public void Escape_PutsBackTheValue_WithoutChangingTheReport()
        {
            Open();
            Select("Title");
            string before = Report.OuterXml;

            TextField width = Common.TextFieldFor("Size.Width");
            width.Box.Focus();
            width.Box.Text = "5in";
            width.Revert();

            Assert.That(width.Box.Text, Is.EqualTo("3in"));
            Assert.That(Report.OuterXml, Is.EqualTo(before));
        }

        [Test]
        public void Bold_AndAlignment_ChangeTheReport_AndFollowTheSelection()
        {
            Open();
            Select("Title");
            var style = (SizeAndStyleRow)Common.RowFor("Appearance.FontSize");
            var align = (ChoiceRow)Common.RowFor("Appearance.TextAlign");
            Assert.That(style.Bold.Checked, Is.False);

            style.Bold.PerformClick();
            Assert.That(Style("Title", "FontWeight"), Is.EqualTo("Bold"));
            Assert.That(((SizeAndStyleRow)Common.RowFor("Appearance.FontSize")).Bold.Checked, Is.True);

            align.ButtonFor("Center").PerformClick();
            Assert.That(Style("Title", "TextAlign"), Is.EqualTo("Center"));
            align = (ChoiceRow)Common.RowFor("Appearance.TextAlign");
            Assert.That(align.ButtonFor("Center").Checked, Is.True);
            Assert.That(align.ButtonFor("Left").Checked, Is.False);

            Select("Subtitle");
            Assert.That(((SizeAndStyleRow)Common.RowFor("Appearance.FontSize")).Bold.Checked, Is.False, "another item shows its own style");
            Assert.That(((ChoiceRow)Common.RowFor("Appearance.TextAlign")).ButtonFor("Center").Checked, Is.False);

            Select("Title");
            Assert.That(((SizeAndStyleRow)Common.RowFor("Appearance.FontSize")).Bold.Checked, Is.True);

            style = (SizeAndStyleRow)Common.RowFor("Appearance.FontSize");
            style.Bold.PerformClick();
            Assert.That(Style("Title", "FontWeight"), Is.EqualTo("Normal"), "pressed again, it is plain again");
        }

        [Test]
        public void TheColourField_ShowsAndChangesTheColour()
        {
            Open();
            Select("Title");

            TextField color = Common.TextFieldFor("Appearance.Color");
            Assert.That(color.Box.Text, Is.EqualTo("Navy"));
            Assert.That(color.Choices, Is.Not.Null.And.Not.Empty, "it offers the named colours");

            color.Choose("Red");
            Assert.That(Style("Title", "Color"), Is.EqualTo("Red"));

            Type(Common.TextFieldFor("Appearance.Color"), "#336699");
            Assert.That(Style("Title", "Color"), Is.EqualTo("#336699"));

            TextField fill = Common.TextFieldFor("Background.Color");
            fill.Choose("Yellow");
            Assert.That(Style("Title", "BackgroundColor"), Is.EqualTo("Yellow"));
        }

        [Test]
        public void TheValue_ShowsFx_AndFxOpensTheExpressionEditor()
        {
            Open();
            Select("Subtitle");
            var opened = new List<Form>();
            Common.ShowDialogAsync = dialog =>
            {
                opened.Add(dialog);
                // as if the expression were typed in the editor and OK pressed
                dialog.GetType().GetField("resultExpression", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(dialog, "=Globals!PageNumber");
                return Task.FromResult(DialogResult.OK);
            };

            TextField value = Common.TextFieldFor("Value");
            Assert.That(value.Box.Text, Is.EqualTo("=Globals!ExecutionTime"));
            Assert.That(value.ExpressionButton.Visible, Is.True, "the value offers the expression editor");
            int steps = UndoSteps;

            value.ExpressionButton.PerformClick();

            Assert.That(opened.Single(), Is.InstanceOf<DialogExprEditor>());
            Assert.That(Child("Subtitle", "Value"), Is.EqualTo("=Globals!PageNumber"));
            Assert.That(Common.TextFieldFor("Value").Box.Text, Is.EqualTo("=Globals!PageNumber"));
            Assert.That(UndoSteps, Is.EqualTo(steps + 1));

            // Cancel leaves it as it is
            Common.ShowDialogAsync = dialog => Task.FromResult(DialogResult.Cancel);
            Common.TextFieldFor("Value").ExpressionButton.PerformClick();
            Assert.That(Child("Subtitle", "Value"), Is.EqualTo("=Globals!PageNumber"));
        }

        [Test]
        public void SeveralItems_ShowTheirCommonFields_BlankWhereTheyDiffer()
        {
            Open();
            Select("Title", "Subtitle");

            Assert.That(Panel.HeaderName, Is.EqualTo("2 selected"));
            Assert.That(Common.TextFieldFor("Appearance.Color").Box.Text, Is.EqualTo("Navy"), "the same colour shows");
            TextField size = Common.TextFieldFor("Appearance.FontSize");
            Assert.That(size.Mixed, Is.True);
            Assert.That(size.Box.Text, Is.Empty, "different sizes show blank");
            Assert.That(Common.TextFieldFor("Size.Width").Box.Text, Is.EqualTo("3in"));
            Assert.That(Common.TextFieldFor("Location.Top").Box.Text, Is.Empty);

            int steps = UndoSteps;
            Type(size, "20pt");
            Assert.That(Style("Title", "FontSize"), Is.EqualTo("20pt"));
            Assert.That(Style("Subtitle", "FontSize"), Is.EqualTo("20pt"));
            Assert.That(UndoSteps, Is.EqualTo(steps + 1), "both change in one step");
            Assert.That(Common.TextFieldFor("Appearance.FontSize").Box.Text, Is.EqualTo("20pt"));
        }

        [Test]
        public void SectionsCollapse_AndStayCollapsed_ForTheNextSelection()
        {
            Open();
            Select("Title");
            try
            {
                SectionHeader text = Common.HeaderFor("Panel.Section.Text");
                text.PerformClick();
                Assert.That(CommonPropertiesView.IsCollapsed("Panel.Section.Text"), Is.True);
                Assert.That(Common.RowFor("Appearance.FontFamily").Visible, Is.False);

                Select("SalesTable");
                Assert.That(Common.HeaderFor("Panel.Section.Text").Expanded, Is.False, "the section stays closed");
                Assert.That(Common.RowFor("Appearance.FontFamily").Visible, Is.False);
            }
            finally
            {
                Common.SetCollapsed("Panel.Section.Text", false);
            }
        }

        [Test]
        public void MoreMenu_OffersPropertiesCopyDeleteAndHide()
        {
            Open();
            Select("Title");

            ContextMenuStrip menu = Panel.BuildMoreMenu();
            string[] names = menu.Items.OfType<ToolStripMenuItem>().Select(i => i.Name).ToArray();
            Assert.That(names, Is.EqualTo(new[] { CommonLayout.ActionPropertiesDialog, "Edit.Copy", "Edit.Delete", "Hide" }));
            Assert.That(menu.Items.OfType<ToolStripMenuItem>().All(i => i.Enabled), Is.True);

            menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Name == "Edit.Delete").PerformClick();
            Pump();
            Assert.That(Node("Title"), Is.Null, "Delete deletes the selected item");
        }

        [Test]
        public void TheEmbeddableDesigner_HasThePanel_InCommon_AndThreeHundredWide()
        {
            using var control = new RdlUserControl();
            control.Size = new System.Drawing.Size(1200, 700);
            var panel = DesignerShell.Field<PropertyCtl>(control, "mainProperties");
            var split = DesignerShell.Field<SplitContainer>(control, "splitContainer1");

            Assert.That(panel.View, Is.EqualTo(PropertiesView.Common));
            Assert.That(split.Panel2.Width, Is.EqualTo(PanelPalette.PanelWidth).Within(2), "the panel keeps its width as the control grows");
        }

        // ── Theme ────────────────────────────────────────────────────────────────

        [Test]
        public void InTheDarkTheme_ThePanelIsDark_AndItsTextReadable()
        {
            Open();
            DesignerTheme.Apply("Dark", null);
            Select("Title");
            Pump(200);

            using (ChromePalette.Enter(Panel))
            {
                Assert.That(ChromePalette.Contrast(ChromePalette.Text, ChromePalette.Surface), Is.GreaterThanOrEqualTo(7));
                Assert.That(ChromePalette.Contrast(ChromePalette.SecondaryText, ChromePalette.Surface), Is.GreaterThanOrEqualTo(4.5));
                Assert.That(ChromePalette.Contrast(ChromePalette.Text, ChromePalette.Field), Is.GreaterThanOrEqualTo(4.5));
                Assert.That(ChromePalette.Contrast(ChromePalette.AccentText, ChromePalette.Surface), Is.GreaterThanOrEqualTo(3));
            }

            // the panel as drawn: a dark background, with the header's type in light text on it
            using SKBitmap window = SKBitmap.Decode(HeadlessRenderer.CapturePng(_designer));
            int left = 0, top = 0;
            for (Control c = Panel; c != null && !ReferenceEquals(c, _designer); c = c.Parent)
            {
                left += c.Left;
                top += c.Top;
            }
            SKColor background = window.GetPixel(left + Panel.Width - 60, top + 8);
            Assert.That(Luminance(background), Is.LessThan(0.1), "the panel is dark");

            double best = 0;
            for (int y = top + 8; y < top + PanelPalette.HeaderHeight - 8; y++)
            {
                for (int x = left + 30; x < left + 110; x++)
                    best = Math.Max(best, Contrast(window.GetPixel(x, y), background));
            }
            Assert.That(best, Is.GreaterThanOrEqualTo(7), "the header's text stands out from the panel");
            Assert.That(Common.TextFieldFor("Size.Width").Box.BackColor.GetBrightness(), Is.LessThan(0.3f), "fields are dark too");
        }

        private static double Luminance(SKColor c)
        {
            static double Channel(byte v)
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(c.Red) + 0.7152 * Channel(c.Green) + 0.0722 * Channel(c.Blue);
        }

        private static double Contrast(SKColor a, SKColor b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }
    }
}
