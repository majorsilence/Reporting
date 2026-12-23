// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.Rdl.Utility;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    /// <summary>
    /// What the dialogs do: the keyboard, the steps of the wizard, what Apply, OK, Cancel and undo keep,
    /// the options and the expression editor.
    /// </summary>
    [TestFixture]
    public class DialogBehaviourTests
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
            _settingsFolder = "DialogBehaviourTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
        }

        [TearDown]
        public void TearDown()
        {
            Application.UiScale = 1;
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

        private Form Open(string name) => DialogStyleTests.Open(name, Designer);

        private RdlDesigner Designer()
        {
            if (_designer == null)
            {
                _designer = new RdlDesigner("DialogBehaviourTests", false);
                var load = (Task)DesignerShell.Invoke(_designer, "GetStartupStateAsync");
                HeadlessRenderer.PumpUntil(() => load.IsCompleted);
            }
            return _designer;
        }

        private static T Get<T>(object owner, string name) => DialogOutputTests.Get<T>(owner, name);

        // Runs what a test does to a dialog while it is shown modally. The dialog is closed whatever
        // happens: a test that left it open would wait for it forever.
        private static void DuringModal(Action<Form> act, List<Exception> failures)
        {
            Platform.Backend.Post(() =>
            {
                Form dialog = Application.OpenForms.Cast<Form>().Last(f => f.Visible && f.Modal);
                try
                {
                    act(dialog);
                }
                catch (Exception e)
                {
                    failures.Add(e);
                }
                finally
                {
                    if (dialog.Visible)
                        dialog.Close();
                }
            });
        }

        private static DialogResult Modal(Form dialog, Action<Form> act)
        {
            var failures = new List<Exception>();
            DuringModal(act, failures);
            DialogResult result = dialog.ShowDialog();
            Assert.That(failures, Is.Empty);
            return result;
        }

        // ── The keyboard ─────────────────────────────────────────────────────────

        [Test]
        public void Escape_ClosesADialog([ValueSource(typeof(DialogStyleTests), nameof(DialogStyleTests.All))] string name)
        {
            using Form dialog = Open(name);
            Assert.That(dialog.CancelButton, Is.Not.Null, "the button Escape presses");
            bool closed = false;
            DialogResult result = Modal(dialog, form =>
            {
                HeadlessRenderer.KeyDown(form, Keys.Escape);
                closed = !form.Visible;
            });
            Assert.That(closed, Is.True, "still open");
            Assert.That(result, Is.Not.EqualTo(DialogResult.None).Or.EqualTo(DialogResult.OK));
        }

        // The control that has the keyboard, wherever it is in the window.
        private static Control FocusIn(Form form)
        {
            Control at = form.ActiveControl;
            while (at is UserControl { ActiveControl: { } inside } && inside != at)
                at = inside;
            return at;
        }

        [Test]
        public void ADialog_OpensWithTheKeyboardInItsContent_AndTabGoesAllAroundIt(
            [ValueSource(typeof(DialogStyleTests), nameof(DialogStyleTests.All))] string name)
        {
            using Form dialog = Open(name);
            dialog.Show();
            Control first = FocusIn(dialog);
            Assert.That(first, Is.Not.Null, "nothing has the keyboard");
            DialogFooter footer = dialog.Controls.OfType<DialogFooter>().Single();
            Assert.That(footer.Contains(first), Is.False, "it starts on " + first.Name);

            var seen = new List<Control>();
            for (int i = 0; i < 150; i++)
            {
                HeadlessRenderer.KeyDown(dialog, Keys.Tab);
                Control now = FocusIn(dialog);
                Assert.That(now, Is.Not.Null, "Tab lost the keyboard after " + seen.LastOrDefault()?.Name);
                Assert.That(now.Visible && now.Enabled, Is.True, now.Name);
                // the editor part of a combo box is not named by its container: a repeat is not yet the way around
                if (!seen.Contains(now))
                    seen.Add(now);
            }
            // an editor that takes Tab as text keeps it; there Ctrl+Tab or the mouse leaves it
            if (seen.LastOrDefault() is TextBoxBase { AcceptsTab: true })
                return;
            Button[] buttons = footer.Controls.OfType<Button>().Where(b => b.Visible && b.Enabled).ToArray();
            Assert.That(seen, Is.SupersetOf(buttons), "Tab reaches every button");
            int[] order = buttons.OrderBy(b => b.Left).Select(b => seen.IndexOf(b)).ToArray();
            Assert.That(order, Is.Ordered, "from left to right");
        }

        [Test]
        public void EveryDialog_HasOnePrimaryButton_AndEnterPressesIt(
            [ValueSource(typeof(DialogStyleTests), nameof(DialogStyleTests.All))] string name)
        {
            using Form dialog = Open(name);
            dialog.Show();
            DialogFooter footer = dialog.Controls.OfType<DialogFooter>().Single();
            Assert.That(footer.Primary, Is.Not.Null);
            Assert.That(dialog.AcceptButton, Is.SameAs(footer.Primary));
            Button[] row = footer.Controls.OfType<Button>().Where(b => b.Visible).ToArray();
            Assert.That(footer.Primary.Left, Is.EqualTo(row.Max(b => b.Left)), "the primary button is the last");
        }

        [Test]
        public void Enter_AcceptsADialog()
        {
            using var dialog = new DialogFilterOperator("Like");
            Assert.That(Modal(dialog, form => HeadlessRenderer.KeyDown(form, Keys.Enter)), Is.EqualTo(DialogResult.OK));
            Assert.That(dialog.Operator, Is.EqualTo("Like"));
        }

        // ── The wizard ───────────────────────────────────────────────────────────

        [Test]
        public void TheWizard_GoesForwardAndBack_AndLeavesOutWhatDoesNotApply()
        {
            using var wizard = (DialogDatabase)Open("Wizard");
            wizard.Show();
            var pages = Get<SidePages>(wizard, "tcDialog");
            Button Named(string name) => DialogStyleTests.Under(wizard).OfType<Button>().Single(b => b.Name == name);
            Button back = Named("btnBack"), next = Named("btnNext"), finish = Named("btnOK");

            Assert.That(back.Enabled, Is.False, "nothing is before the first step");
            Assert.That(wizard.AcceptButton, Is.SameAs(next));
            next.PerformClick();
            Assert.That(pages.SelectedTab.Name, Is.EqualTo("DBConnection"));
            back.PerformClick();
            Assert.That(pages.SelectedIndex, Is.Zero);

            // an empty report has nothing to group
            Get<RadioButton>(wizard, "rbEmpty").Checked = true;
            TabPage[] without = pages.Pages.Where(p => !p.Enabled).ToArray();
            Assert.That(without, Is.Not.Empty);
            pages.SelectedTab = pages.Pages.TakeWhile(p => p.Enabled).Last();
            next.PerformClick();
            Assert.That(pages.SelectedTab.Enabled, Is.True);
            Assert.That(without, Does.Not.Contain(pages.SelectedTab));

            // the last step has no next: there Enter finishes
            Assert.That(pages.Pages.Last().Name, Is.EqualTo("ReportPreview"));
            Assert.That(finish.Visible, Is.True);
        }

        // ── Properties ───────────────────────────────────────────────────────────

        private RdlUserControl _control;

        private Form HostWith(string report)
        {
            var host = new Form { ClientSize = new Size(1000, 700) };
            _control = new RdlUserControl { Dock = DockStyle.Fill, SourceRdl = report };
            host.Controls.Add(_control);
            host.Show();
            return host;
        }

        private RdlEditPreview Edit => Get<RdlEditPreview>(_control, "rdlEditPreview1");
        private XmlDocument Document => Edit.ReportDocument;
        private XmlNode Node(string xpath) => Document.SelectSingleNode(xpath);
        private static string At(string path) => "/*" + string.Concat(path.Split('/').Select(p => p == "" ? "" : p.StartsWith('@') ? "/" + p : $"/*[local-name()='{p}']"));

        private void During(Action<Form> act, Action open)
        {
            var failures = new List<Exception>();
            DuringModal(act, failures);
            open();
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void Properties_ApplyKeeps_CancelDoesNot()
        {
            DesignXmlDraw draw = DialogOutputTests.Draw();
            XmlNode title = DialogOutputTests.Named(draw, "Title");
            string Left() => title.SelectSingleNode("*[local-name()='Left']").InnerText;
            PropertyDialog Dialog() => new PropertyDialog(draw, new List<XmlNode> { title }, PropertyTypeEnum.ReportItems);
            void Move(Form form, string left) =>
                Get<TextBox>(Get<List<UserControl>>(form, "_TabPanels").OfType<PositionCtl>().Single(), "tbLeft").Text = left;

            using (PropertyDialog cancelled = Dialog())
            {
                string before = draw.ReportDocument.OuterXml;   // its editors make the elements they need when they are made
                DialogResult result = Modal(cancelled, form =>
                {
                    Move(form, "2in");
                    HeadlessRenderer.KeyDown(form, Keys.Escape);
                });
                Assert.That(result, Is.EqualTo(DialogResult.Cancel));
                Assert.That(cancelled.Changed, Is.False);
                Assert.That(draw.ReportDocument.OuterXml, Is.EqualTo(before));
            }

            using (PropertyDialog applied = Dialog())
            {
                Modal(applied, form =>
                {
                    Move(form, "2in");
                    Get<Button>(form, "bApply").PerformClick();
                    Assert.That(form.Visible, Is.True, "Apply leaves it open");
                    Assert.That(Left(), Is.EqualTo("2in"));
                    Move(form, "3in");
                    Get<Button>(form, "bCancel").PerformClick();
                });
                Assert.That(applied.Changed, Is.True, "what was applied counts as a change");
                Assert.That(Left(), Is.EqualTo("2in"));
            }
        }

        [Test]
        public void Properties_AreUndoneInOneGo_AndCancellingThemLeavesNothingToUndo()
        {
            using Form host = HostWith(DialogOutputTests.Report);
            DesignCtl surface = Edit.DesignCtl;
            DesignXmlDraw draw = Get<DesignXmlDraw>(surface, "_DrawPanel");
            XmlNode Title() => DialogOutputTests.Named(draw, "Title");
            string Value(string name) => Title().SelectSingleNode($"*[local-name()='{name}']").InnerText;
            void Properties()
            {
                Task shown = surface.ShowPropertiesAsync();
                HeadlessRenderer.PumpUntil(() => shown.IsCompleted);
                shown.GetAwaiter().GetResult();
            }
            void Set(Form form, string box, string value) =>
                Get<TextBox>(Get<List<UserControl>>(form, "_TabPanels").OfType<PositionCtl>().Single(), box).Text = value;
            draw.SetSelection(Title(), false);
            string left = Value("Left"), top = Value("Top");

            During(form =>
            {
                Set(form, "tbLeft", "2in");
                HeadlessRenderer.KeyDown(form, Keys.Escape);
            }, Properties);
            // the editors leave the empty elements they made as they opened; what was typed is not kept
            Assert.That(Value("Left"), Is.EqualTo(left));
            Assert.That(Edit.CanUndo, Is.False);

            During(form =>
            {
                Set(form, "tbLeft", "2in");
                Get<Button>(form, "bApply").PerformClick();
                Set(form, "tbTop", "1.5in");
                Get<Button>(form, "bOK").PerformClick();
            }, Properties);
            Assert.That(new[] { Value("Left"), Value("Top") }, Is.EqualTo(new[] { "2in", "1.5in" }));

            Edit.Undo();
            Assert.That(new[] { Value("Left"), Value("Top") }, Is.EqualTo(new[] { left, top }));
            Assert.That(Edit.CanUndo, Is.False, "one step, Apply and OK together");
        }

        // ── Data sources and data sets, through a host's entry points ────────────

        [Test]
        public void DataSources_AreAdded_Changed_AndRemoved_AndUndoneInOneGo()
        {
            using Form host = HostWith(DialogOutputTests.Report);
            string before = Document.OuterXml;

            During(form =>
            {
                Get<ListBox>(form, "lbDataSources").SelectedIndex = 1;
                Get<Button>(form, "bRemove").PerformClick();
                Get<Button>(form, "bAdd").PerformClick();
                Get<TextBox>(form, "tbDSName").Text = "Extra";
                Get<TextBox>(form, "tbConnection").Text = "Data Source=c.db";
                Get<Button>(form, "bOK").PerformClick();
            }, _control.ShowDataSourcesDialog);
            string[] names = Document.SelectNodes(At("DataSources/DataSource/@Name")).Cast<XmlNode>().Select(n => n.Value).ToArray();
            Assert.That(names, Is.EqualTo(new[] { "DS1", "Extra" }));

            Edit.Undo();
            Assert.That(Document.OuterXml, Is.EqualTo(before));

            During(form =>
            {
                Get<TextBox>(form, "tbDSName").Text = "Never";
                HeadlessRenderer.KeyDown(form, Keys.Escape);
            }, _control.ShowDataSourcesDialog);
            Assert.That(Document.OuterXml, Is.EqualTo(before), "Cancel leaves the report as it was");
        }

        [Test]
        public void TheFirstDataSource_CanBeAddedToAReportWithNone()
        {
            using Form host = HostWith("<Report xmlns=\"http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition\"><Width>5in</Width><DataSources /><Body><Height>1in</Height></Body></Report>");
            During(form =>
            {
                Get<Button>(form, "bAdd").PerformClick();
                Get<TextBox>(form, "tbDSName").Text = "First";
                Assert.That(Get<Button>(form, "bOK").Enabled, Is.True);
                Get<Button>(form, "bOK").PerformClick();
            }, _control.ShowDataSourcesDialog);
            Assert.That(Node(At("DataSources/DataSource/@Name"))?.Value, Is.EqualTo("First"));
        }

        [Test]
        public void ADataSet_IsAdded_Changed_AndDeleted()
        {
            using Form host = HostWith(DialogOutputTests.Report);
            void Rename(Form form, string name) =>
                Get<TextBox>(Get<List<UserControl>>(form, "_TabPanels").OfType<DataSetsCtl>().Single(), "tbDSName").Text = name;

            During(form => HeadlessRenderer.KeyDown(form, Keys.Escape), () => _control.ShowDataSetDialog());
            Assert.That(_control.GetDataSetNames(), Is.EqualTo(new[] { "Sales" }), "a new one that is cancelled is gone");

            During(form =>
            {
                Rename(form, "Stock");
                Get<Button>(form, "bOK").PerformClick();
            }, () => _control.ShowDataSetDialog());
            Assert.That(_control.GetDataSetNames(), Is.EqualTo(new[] { "Sales", "Stock" }));

            During(form =>
            {
                Rename(form, "Shelf");
                Get<Button>(form, "bApply").PerformClick();
                HeadlessRenderer.KeyDown(form, Keys.Escape);
            }, () => _control.ShowDataSetDialog("Stock"));
            Assert.That(_control.GetDataSetNames(), Is.EqualTo(new[] { "Sales", "Shelf" }));

            During(form =>
            {
                // it asks first
                Get<Button>(form, "bDelete").PerformClick();
                Assert.That(form.Visible, Is.True);
                DialogStyleTests.Under(Application.OpenForms.Cast<Form>().Last(f => f.Visible))
                    .OfType<Button>().First(b => b.Text is "Yes" or "&Yes" or "OK").PerformClick();
                HeadlessRenderer.PumpUntil(() => !form.Visible);
            }, () => _control.ShowDataSetDialog("Shelf"));
            Assert.That(_control.GetDataSetNames(), Is.EqualTo(new[] { "Sales" }));
        }

        // ── Options ──────────────────────────────────────────────────────────────

        private string ConfigFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), _settingsFolder, "config.xml");

        [Test]
        public void Options_ReadAnOldSettingsFile_AndKeepWhatTheyDoNotShow()
        {
            // settings of features that are gone (and one nobody knows) are no reason to lose the rest
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
            File.WriteAllText(ConfigFile, "<?xml version='1.0' encoding='UTF-8'?><config><port>9090</port><localhostonly>false</localhostonly>"
                + "<serverroot>Reports</serverroot><tracelevel>3</tracelevel><cachedirectory>cache</cachedirectory><ShowTabbedInterface>true</ShowTabbedInterface>"
                + "<Toolbar><Item>New</Item></Toolbar><units>cm</units><theme>Dark</theme></config>");
            using (var options = new DialogToolOptions(Designer()))
            {
                options.Show();
                Assert.That(Get<TextBox>(options, "tbPort").Text, Is.EqualTo("9090"));
                Assert.That(Get<CheckBox>(options, "ckLocal").Checked, Is.False);
                Assert.That(Get<TextBox>(options, "tbDirectory").Text, Is.EqualTo("Reports"));
                Assert.That(Get<RadioButton>(options, "radioButtonCm").Checked, Is.True);
                Assert.That(Get<ComboBox>(options, "cbTheme").SelectedItem.ToString(), Is.EqualTo("Dark"));
                Assert.That(Get<SidePages>(options, "tabControl1").Pages.Select(p => p.Text), Has.None.Contains("Toolbar"));

                Get<TextBox>(options, "tbPort").Text = "9191";
                Get<CheckBox>(options, "cbEditLines").Checked = false;
                ThemeCard dark = DialogStyleTests.Under(options).OfType<ThemeCard>().Single(c => c.Text == DesignerTheme.ModernDark);
                dark.PerformClick();
                Assert.That(dark.Checked, Is.True);
                Assert.That(Get<ComboBox>(options, "cbTheme").SelectedItem.ToString(), Is.EqualTo(DesignerTheme.ModernDark));
                Get<Button>(options, "bOK").PerformClick();
                Assert.That(options.DialogResult, Is.EqualTo(DialogResult.OK));
            }

            var saved = new XmlDocument();
            saved.Load(ConfigFile);
            string Value(string name) => saved.SelectSingleNode("/config/" + name)?.InnerText;
            Assert.That(Value("port"), Is.EqualTo("9191"));
            Assert.That(Value("theme"), Is.EqualTo(DesignerTheme.ModernDark));
            Assert.That(Value("units"), Is.EqualTo("cm"));
            Assert.That(Value("tracelevel"), Is.EqualTo("3"));
            Assert.That(Value("Toolbar"), Is.EqualTo("New"));
            Assert.That(Value("ShowTabbedInterface"), Is.EqualTo("true"));
            Assert.That(_designer.ShowEditLines, Is.False);
        }

        [Test]
        public void Options_CancelledChangeNothing()
        {
            using var options = new DialogToolOptions(Designer());
            bool lines = _designer.ShowEditLines;
            Modal(options, form =>
            {
                Get<TextBox>(form, "tbPort").Text = "9191";
                Get<CheckBox>(form, "cbEditLines").Checked = !lines;
                HeadlessRenderer.KeyDown(form, Keys.Escape);
            });
            Assert.That(File.Exists(ConfigFile), Is.False);
            Assert.That(_designer.ShowEditLines, Is.EqualTo(lines));
        }

        // ── The expression editor ────────────────────────────────────────────────

        private static DialogExprEditor Expression(string expression, string node = "txtRegion", DesignXmlDraw draw = null)
        {
            draw ??= DialogOutputTests.Draw();
            return new DialogExprEditor(draw, expression, DialogOutputTests.Named(draw, node), true);
        }

        private static void Pick(DialogExprEditor dialog, string category, Func<TreeNode, bool> which)
        {
            var tree = Get<TreeView>(dialog, "tvOp");
            TreeNode group = tree.Nodes.Cast<TreeNode>().First(n => n.Text == category);
            tree.SelectedNode = group.Nodes.Cast<TreeNode>().First(which);
        }

        [Test]
        public void Insert_PutsInWhatIsPicked_AsItAlwaysDid()
        {
            using DialogExprEditor dialog = Expression("");
            dialog.Show();
            Control editor = Get<Control>(dialog, "scintilla1");
            Button insert = Get<Button>(dialog, "bCopy");

            var tree = Get<TreeView>(dialog, "tvOp");
            tree.SelectedNode = tree.Nodes.Cast<TreeNode>().First(n => n.Text == "Fields");
            insert.PerformClick();
            Assert.That(editor.Text, Is.Empty, "a heading puts nothing in");

            Pick(dialog, "Fields", n => n.Text.Contains("Region"));
            insert.PerformClick();
            Assert.That(editor.Text, Is.EqualTo("={Region}"), "the first insertion makes it an expression");
            Pick(dialog, "Operators", n => n.Text.Trim() == "&");
            string sign = tree.SelectedNode.Text;
            insert.PerformClick();
            Assert.That(editor.Text, Is.EqualTo("={Region}" + sign));
        }

        [Test]
        public void Enter_InTheTree_Inserts_AndDoesNotCloseTheDialog()
        {
            using DialogExprEditor dialog = Expression("");
            Modal(dialog, form =>
            {
                Pick(dialog, "Fields", n => n.Text.Contains("Region"));
                Get<TreeView>(dialog, "tvOp").Focus();
                HeadlessRenderer.KeyDown(form, Keys.Enter);
                Assert.That(form.Visible, Is.True);
                Assert.That(Get<Control>(dialog, "scintilla1").Text, Is.EqualTo("={Region}"));
            });
        }

        [TestCase("=Fields!Region.Value & \"x\"", "txtRegion", "Valid")]
        [TestCase("={Total} * 2", "txtRegion", "Valid")]
        [TestCase("=Sum(Fields!Total.Value)", "md", "Valid")]
        [TestCase("=Parameters!Most.Value + 1", "Title", "Valid")]
        [TestCase("=Fields!Regoin.Value", "txtRegion", "Invalid")]
        [TestCase("=Sum(Fields!Total.Value", "md", "Invalid")]
        [TestCase("=1 +", "Title", "Invalid")]
        [TestCase("=NoSuchFunction(1)", "Title", "Invalid")]
        [TestCase("Just text", "Title", "Unknown")]
        [TestCase("", "Title", "Unknown")]
        public void AnExpression_IsCheckedByTheEngine(string expression, string node, string expected)
        {
            DesignXmlDraw draw = DialogOutputTests.Draw();
            using DialogExprEditor dialog = Expression(expression, node, draw);
            string before = draw.ReportDocument.OuterXml;       // looking up its fields names its groups
            dialog.Show();
            HeadlessRenderer.PumpUntil(() => dialog.Checking.IsCompleted);
            var line = Get<ExpressionCheckLine>(dialog, "_checkLine");
            Assert.That(line.Result.ToString(), Is.EqualTo(expected), line.Text);
            Assert.That(line.Text, expected == "Unknown" ? Is.Empty : Is.Not.Empty);
            Assert.That(draw.ReportDocument.OuterXml, Is.EqualTo(before), "the report itself is not touched");
        }

        [Test]
        public void TheCheck_FollowsTheTyping()
        {
            using DialogExprEditor dialog = Expression("=1 + 1", "Title");
            dialog.Show();
            var line = Get<ExpressionCheckLine>(dialog, "_checkLine");
            HeadlessRenderer.PumpUntil(() => line.Result == ExpressionCheck.Result.Valid);
            Get<Control>(dialog, "scintilla1").Text = "=1 + ";
            HeadlessRenderer.PumpUntil(() => line.Result == ExpressionCheck.Result.Invalid);
            Assert.That(line.Result, Is.EqualTo(ExpressionCheck.Result.Invalid));
        }

        // ── Colours ──────────────────────────────────────────────────────────────

        [TestCase(DesignerTheme.ModernLight)]
        [TestCase(DesignerTheme.ModernDark)]
        public void TheTextOfDialogs_CanBeRead(string theme)
        {
            DesignerTheme.Apply(theme, null);
            Color text = ChromePalette.Text, surface = ChromePalette.Surface;
            Color selected = ChromePalette.Selected, selection = Theme.TextSelectionBackgroundColor;
            using var form = new Form();
            using var footer = new DialogFooter(null, new[] { new Button { Text = "OK" } }, null);
            form.Controls.Add(footer);
            foreach (var (what, ink, back) in new[]
            {
                ("text", text, surface), ("text in a field", text, ChromePalette.Field), ("the line under a title", ChromePalette.SecondaryText, surface),
                ("an accent", ChromePalette.AccentText, surface), ("the page that is shown", text, selected),
                ("the primary button", ChromePalette.OnAccent, ChromePalette.AccentFill), ("an error", ChromeColors.Error, surface),
                ("selected text", text, selection), ("a selected SQL keyword", Syntax.SyntaxColors.Keyword(Color.Blue), selection),
                ("a band of a table", DesignerColors.DecoratorText, DesignerColors.Decorator),
            })
                Assert.That(ChromePalette.Contrast(ink, back), Is.GreaterThanOrEqualTo(4.5), what);
        }

        [TestCase(DesignerTheme.ModernLight)]
        [TestCase(DesignerTheme.ModernDark)]
        public void TheBandLabelsOfATable_AreNotCyan(string theme)
        {
            DesignerTheme.Apply(theme, null);
            Assert.That(DesignerColors.Decorator.GetSaturation() * (1 - Math.Abs(2 * DesignerColors.Decorator.GetBrightness() - 1)), Is.LessThan(0.35));
            foreach (Color group in new[] { Color.LightBlue, Color.LightGreen, Color.LightYellow, Color.Pink, Color.Orange, Color.Aquamarine })
            {
                Color band = DesignerColors.TableGroup(group);
                Assert.That(ChromePalette.Contrast(DesignerColors.TextOn(band), band), Is.GreaterThanOrEqualTo(4.5), group.Name);
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        public void TheSwatchOfAColourField_FillsItsHeight(int scale)
        {
            Application.UiScale = scale;
            using var form = new Form { ClientSize = new Size(200, 80) };
            var picker = new ColorPicker { Location = new Point(10, 10), Width = 150 };
            form.Controls.Add(picker);
            picker.Text = "Red";
            form.Show();
            using var picture = SkiaSharp.SKBitmap.Decode(HeadlessRenderer.CapturePng(form, 200 * scale, 80 * scale));
            var red = (from x in Enumerable.Range(0, picture.Width) from y in Enumerable.Range(0, picture.Height)
                       where picture.GetPixel(x, y) == new SkiaSharp.SKColor(255, 0, 0) select (x, y)).ToArray();
            Assert.That(red, Is.Not.Empty);
            int height = red.Max(p => p.y) - red.Min(p => p.y) + 1;
            Assert.That(height, Is.GreaterThan(picker.Height * scale * 0.5), $"{height} of {picker.Height * scale} pixels");
            int width = red.Max(p => p.x) - red.Min(p => p.x) + 1;
            Assert.That(width, Is.EqualTo(10 * scale).Within(1), "it is 10 logical pixels wide");
        }
    }
}
