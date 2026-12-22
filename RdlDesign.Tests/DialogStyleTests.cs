// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.Rdl.Utility;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    /// <summary>
    /// What every dialog of the designer and viewer has in common: it opens and draws in both default
    /// themes and at a display scale of 2, nothing in it is cut off or covered at its smallest size, its
    /// text can be read, and Enter, Escape and the keyboard work in it.
    /// </summary>
    [TestFixture]
    public class DialogStyleTests
    {
        private RdlDesigner _designer;
        private IDisposable _uiThread;
        private string _settingsFolder;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();
            _settingsFolder = "DialogStyleTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable("MF_HEADLESS_SCALE", null);
            _designer?.Dispose();
            _designer = null;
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

        private static DataTable Parameters()
        {
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Value", typeof(string));
            table.Rows.Add("@Most", "=1");
            return table;
        }

        internal static readonly string[] All =
        {
            "About", "DataSourceRef", "DataSources", "EmbeddedImages", "Expression", "FilterOperator", "ListOfStrings",
            "NewChart", "NewMatrix", "NewTable", "Options", "ValidValues", "ValidateRdl", "Wizard", "WizardShared", "Find",
            "DrillParameters", "SqlHelper", "ItemProperties", "ChartProperties", "MatrixProperties", "TableProperties", "ReportProperties",
            "DataSet", "SingleInteractivity", "SingleBorder", "SingleFont", "SingleBackground", "SingleParameters", "SingleGrouping",
            "SingleModules", "SingleCode", "Messages", "PassPhrase",
        };

        internal static Form Open(string name, Func<RdlDesigner> designer)
        {
            DesignXmlDraw draw = DialogOutputTests.Draw();
            XmlNode body = draw.ReportDocument.SelectSingleNode("//*[local-name()='Body']");
            List<XmlNode> Items(string item) => new List<XmlNode> { DialogOutputTests.Named(draw, item) };
            Form Single(SingleCtlTypeEnum type, string item = "Title", string[] names = null) =>
                new SingleCtlDialog(null, draw, Items(item), type, names);

            switch (name)
            {
                case "About": return new DialogAbout();
                case "DataSourceRef": return new DialogDataSourceRef();
                case "DataSources": return new DialogDataSources(null, draw);
                case "EmbeddedImages": return new DialogEmbeddedImages(draw);
                case "Expression": return new DialogExprEditor(draw, "=Fields!Total.Value * 2", DialogOutputTests.Named(draw, "txtRegion"), true);
                case "FilterOperator": return new DialogFilterOperator("Equal");
                case "ListOfStrings": return new DialogListOfStrings(new List<string> { "North", "South" });
                case "NewChart": return new DialogNewChart(draw, body);
                case "NewMatrix": return new DialogNewMatrix(draw, body);
                case "NewTable": return new DialogNewTable(draw, body);
                case "Options": return new DialogToolOptions(designer());
                case "ValidValues": return new DialogValidValues(new List<ParameterValueItem>());
                case "ValidateRdl": return new DialogValidateRdl(designer());
                case "Wizard":
                case "WizardShared":
                    var wizard = new DialogDatabase((RdlUserControl)null);
                    ComboBox kinds = DialogOutputTests.Get<ComboBox>(wizard, "cbConnectionTypes");
                    if (name == "Wizard")
                        kinds.SelectedItem = "SQL";     // the one with the most to ask
                    else
                        kinds.SelectedIndex = 0;
                    // what it would otherwise ask the database for, once the kind of connection is picked
                    DialogOutputTests.GiveColumns(wizard);
                    DialogOutputTests.Get<TreeView>(wizard, "tvTablesColumns").Nodes.Add("Tables");
                    return wizard;
                case "Find": return new FindTab(new RdlEditPreview());
                case "DrillParameters": return new DrillParametersDialog("Detail", new List<DrillParameter> { new DrillParameter("Region", "=1", "false") });
                case "SqlHelper": return new SQLCtl(DialogOutputTests.Draw(NoSources), "", "SELECT 1", Parameters());
                case "ItemProperties": return new PropertyDialog(draw, Items("Title"), PropertyTypeEnum.ReportItems);
                case "ChartProperties": return new PropertyDialog(draw, Items("Trend"), PropertyTypeEnum.ReportItems);
                case "MatrixProperties": return new PropertyDialog(draw, Items("Cross"), PropertyTypeEnum.ReportItems);
                case "TableProperties": return new PropertyDialog(draw, Items("SalesTable"), PropertyTypeEnum.ReportItems);
                case "ReportProperties": return new PropertyDialog(draw, null, PropertyTypeEnum.Report);
                case "DataSet": return new PropertyDialog(draw, Items("Sales"), PropertyTypeEnum.DataSets);
                case "SingleInteractivity": return Single(SingleCtlTypeEnum.InteractivityCtl);
                case "SingleBorder": return Single(SingleCtlTypeEnum.BorderCtl);
                case "SingleFont": return Single(SingleCtlTypeEnum.FontCtl);
                case "SingleBackground": return Single(SingleCtlTypeEnum.BackgroundCtl);
                case "SingleParameters": return Single(SingleCtlTypeEnum.ReportParameterCtl);
                case "SingleGrouping": return Single(SingleCtlTypeEnum.GroupingCtl, "Regions");
                case "SingleModules": return Single(SingleCtlTypeEnum.ReportModulesClassesCtl);
                case "SingleCode": return Single(SingleCtlTypeEnum.ReportCodeCtl);
                case "Messages": return new DialogMessages(new ArrayList { "The field 'Regoin' is not in the data set.", "Unknown element 'Colour' ignored." });
                case "PassPhrase": return new DataSourcePassword();
                default: throw new ArgumentException(name);
            }
        }

        private const string NoSources = @"<Report><Body><Height>1in</Height></Body></Report>";

        private Form Open(string name) => Open(name, () => _designer ??= new RdlDesigner("DialogStyleTests", false));

        internal static IEnumerable<Control> Under(Control control)
        {
            foreach (Control child in control.Controls)
            {
                yield return child;
                foreach (Control below in Under(child))
                    yield return below;
            }
        }

        internal static IEnumerable<Control> Under(Form form)
        {
            foreach (Control child in form.Controls)
            {
                yield return child;
                foreach (Control below in Under(child))
                    yield return below;
            }
        }

        // Each page of a dialog in turn, or the dialog once when it has none.
        internal static IEnumerable<string> Pages(Form form)
        {
            SidePages pages = form.Controls.OfType<SidePages>().SingleOrDefault();
            if (pages == null)
            {
                yield return form.Text;
                yield break;
            }
            foreach (TabPage page in pages.Pages.ToArray())
            {
                if (page.Name == "ReportPreview")
                    continue;       // runs the report, which needs its database
                pages.SelectedTab = page;
                yield return form.Text + " / " + page.Text;
            }
        }

        private static byte[] Draw(Form form, Size size) => HeadlessRenderer.CapturePng(form, size.Width, size.Height);

        // ── Geometry ─────────────────────────────────────────────────────────────

        // Laid out by the shared style, so that every control has a place of its own.
        private static bool IsLaidOut(Control control) => control is DialogRows || control is DialogFooter || control is SidePages;

        private static List<string> Misplaced(Form form, string page)
        {
            var wrong = new List<string>();
            var area = new Rectangle(Point.Empty, form.ClientSize);
            Check(form.Controls.Cast<Control>(), area, page);
            return wrong;

            string Name(Control c) => $"{page}: {c.GetType().Name} '{c.Name}' '{c.Text}' {c.Bounds}";

            void Check(IEnumerable<Control> controls, Rectangle inside, string where)
            {
                Control[] shown = controls.Where(c => c.Visible && c.Width > 0 && c.Height > 0).ToArray();
                for (int i = 0; i < shown.Length; i++)
                {
                    if (!inside.Contains(shown[i].Bounds))
                        wrong.Add(Name(shown[i]) + " is cut off by " + inside);
                    for (int j = i + 1; j < shown.Length; j++)
                    {
                        if (shown[i].Bounds.IntersectsWith(shown[j].Bounds))
                            wrong.Add(Name(shown[i]) + " overlaps " + Name(shown[j]));
                    }
                    if (shown[i] is Button || shown[i] is CheckBox || shown[i] is RadioButton || shown[i] is Label)
                    {
                        // a label may have been given several lines
                        Size needed = TextRenderer.MeasureText(shown[i].Text, shown[i].Font, new Size(shown[i].Width, int.MaxValue),
                            shown[i] is Label ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
                        if (IsLaidOut(shown[i].Parent) && !(shown[i] is LinkLabel) && (needed.Height > shown[i].Height || !(shown[i] is Label) && needed.Width > shown[i].Width))
                            wrong.Add(Name(shown[i]) + $" needs {needed} for its text");
                    }
                    if (shown[i] is Label && shown[i].Enabled && ChromePalette.Contrast(shown[i] is LinkLabel link ? link.LinkColor : shown[i].ForeColor, ChromePalette.Surface) < 4.5f)
                        wrong.Add(Name(shown[i]) + " cannot be read: " + shown[i].ForeColor);
                    if (IsLaidOut(shown[i]))
                        Check(shown[i].Controls.Cast<Control>(), new Rectangle(0, 0, shown[i].Width, shown[i].Height), where);
                    else if (shown[i] is TabPage tab)
                        CheckPage(tab);
                    else if (shown[i].GetType() == typeof(Panel))
                        Check(shown[i].Controls.Cast<Control>(), new Rectangle(0, 0, shown[i].Width, shown[i].Height), where);
                }
            }

            // an editor drawn at fixed places: all of it is there, or can be scrolled to
            void CheckPage(TabPage tab)
            {
                if (!tab.AutoScroll)
                {
                    Check(tab.Controls.Cast<Control>(), new Rectangle(0, 0, tab.Width, tab.Height), page);
                    return;
                }
                Control editor = tab.Controls.Cast<Control>().First(c => c is UserControl);
                foreach (Control part in editor.Controls)
                {
                    if (part is Label && part.Enabled && ChromePalette.Contrast(part.ForeColor, ChromePalette.Surface) < 4.5f)
                        wrong.Add(Name(part) + " cannot be read: " + part.ForeColor);
                    if (part.Visible && (part.Right > editor.Width || part.Bottom > editor.Height))
                        wrong.Add(Name(part) + $" is cut off by its editor ({editor.Width}x{editor.Height})");
                }
                if (editor.Width < tab.AutoScrollMinSize.Width || editor.Height < tab.AutoScrollMinSize.Height)
                    wrong.Add($"{page}: the editor is squeezed to {editor.Width}x{editor.Height}, and is {tab.AutoScrollMinSize} large");
            }
        }

        [Test]
        public void ADialog_ShowsAllOfItself_InBothThemesAndScales_AtItsSmallestToo(
            [ValueSource(nameof(All))] string name, [Values(1, 2)] int scale, [Values("Modern Light", "Modern Dark")] string theme)
        {
            Environment.SetEnvironmentVariable("MF_HEADLESS_SCALE", scale.ToString());      // a display at that scale
            DesignerTheme.Apply(theme, null);
            using Form form = Open(name);
            form.Show();

            var wrong = new List<string>();
            Size size = form.Size;
            Draw(form, size);
            foreach (string page in Pages(form))
            {
                Assert.That(Draw(form, size), Is.Not.Empty);
                wrong.AddRange(Misplaced(form, page));
            }
            if (!form.MinimumSize.IsEmpty)
            {
                Draw(form, form.MinimumSize);
                foreach (string page in Pages(form))
                {
                    Assert.That(Draw(form, form.MinimumSize), Is.Not.Empty);
                    wrong.AddRange(Misplaced(form, page + " at its smallest"));
                }
            }
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        [Test]
        public void ADialog_ShowsAllOfItself_WhereTheFontIsLargerThanItWasDrawnFor([ValueSource(nameof(All))] string name)
        {
            // as on Linux; the font of macOS is as wide as the one the forms were drawn with
            Application.SetDefaultFont(new Majorsilence.Forms.Drawing.Font("Arial", 10f));
            try
            {
                ADialog_ShowsAllOfItself_InBothThemesAndScales_AtItsSmallestToo(name, 1, "Modern Light");
            }
            finally
            {
                Application.SetDefaultFont(null);
            }
        }

        [Test]
        public void ADialog_IsAsMuchLargerAsWhatIsDrawnInIt([ValueSource(nameof(All))] string name)
        {
            Size size, least;
            using (Form one = Open(name))
                (size, least) = (one.ClientSize, one.MinimumSize);
            try
            {
                Application.UiScale = 2;
                using Form two = Open(name);
                Assert.That(two.ClientSize, Is.EqualTo(size * 2));
                Assert.That(two.MinimumSize.Width, Is.EqualTo(least.Width * 2).Within(40), "its frame does not grow with it");
            }
            finally
            {
                Application.UiScale = 1;
            }
        }

        // ── What host applications use ───────────────────────────────────────────

        internal static readonly Type[] PublicTypes =
        {
            typeof(DialogAbout), typeof(ColorPickerPopup), typeof(DialogExprEditor), typeof(DialogDatabase), typeof(DialogDatabase.ConnectionType),
            typeof(DefaultReportParameter), typeof(DialogDataSourceRef), typeof(DialogValidateRdl), typeof(DialogFilterOperator),
            typeof(DialogToolOptions), typeof(DesktopConfig), typeof(DialogListOfStrings), typeof(DialogMessages), typeof(DataSourcePassword),
        };

        internal static string PublicSurface() => string.Join("\n", PublicTypes.SelectMany(t => new[] { t.Name }.Concat(EmbeddedDesignerApiTests.Surface(t).Select(m => "  " + m)))) + "\n";

        [Test]
        public void ThePublicDialogs_KeepTheirMembers()
        {
            // written from the dialogs as they were before they were laid out anew; the one line that added is the
            // override ProcessDialogKey of DialogExprEditor, for Enter in its list
            string file = Path.Combine(TestContext.CurrentContext.TestDirectory, "Templates", "DialogOutput", "public-dialogs.txt");
            Assert.That(PublicSurface(), Is.EqualTo(File.ReadAllText(file).ReplaceLineEndings("\n")));
        }
    }
}
