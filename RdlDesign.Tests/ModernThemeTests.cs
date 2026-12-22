// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl.Utility;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;
using Color = System.Drawing.Color;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // Modern Light and Modern Dark: the looks that come inside the viewer's assembly, which of the
    // themes a designer starts with, and whether the ribbon can be read in them.
    [TestFixture]
    [NonParallelizable]     // Theme, the display scale and the settings folder are process-wide
    public class ModernThemeTests
    {
        private const string Rdl = @"<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition""><Width>4in</Width><Body><Height>2in</Height></Body></Report>";

        private IDisposable _uiThread;
        private string _settingsFolder;

        private static string ConfigFile => Path.Combine(Paths.MajorsilenceRoamingFolder(), "config.xml");

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();
            _settingsFolder = "ModernThemeTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
            Theme.SetBuiltInTheme(BuiltInTheme.Default);
        }

        [TearDown]
        public void TearDown()
        {
            Application.UiScale = 1;
            Theme.SetBuiltInTheme(BuiltInTheme.Default);
            _uiThread.Dispose();
            ReportingBranding.Current = new ReportingBranding();
            Paths.ApplicationFolderName = "MajorsilenceReporting";
            foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            {
                string dir = Path.Combine(Environment.GetFolderPath(folder), _settingsFolder);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        private static void WriteConfig(string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile));
            File.WriteAllText(ConfigFile, "<?xml version=\"1.0\" encoding=\"UTF-8\"?><config>" + content + "</config>");
        }

        private static DesktopConfig SavedSettings()
        {
            try { return DialogToolOptions.DesktopConfiguration; }
            catch (Exception) { return null; }      // as the application takes it: there are none
        }

        private static Dictionary<string, object> Tokens() =>
            typeof(Theme).GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(p => p.PropertyType == typeof(Color)).ToDictionary(p => p.Name, p => p.GetValue(null));

        // ── The stylesheets ──────────────────────────────────────────────────────

        [TestCase(DesignerTheme.ModernLight, false)]
        [TestCase(DesignerTheme.ModernDark, true)]
        public void AModernTheme_AppliesByName_WithNothingToReport_AndSetsEveryDesignerColour(string name, bool dark)
        {
            DesignerThemeResult result = DesignerTheme.Apply(name.ToLowerInvariant(), null);

            Assert.That(result.Messages, Is.Empty);
            Assert.That(result.FellBack, Is.False);
            Assert.That(ChromeColors.IsDarkTheme, Is.EqualTo(dark));
            Assert.That(Theme.CurrentStyleSheets.SelectMany(s => s.Variables).Select(v => v.Name), Is.SupersetOf(ChromeColors.Variables),
                "each --rdl- variable, --rdl-warning and --rdl-error among them");
        }

        [TestCase(BuiltInTheme.Default)]
        [TestCase(BuiltInTheme.Light)]
        [TestCase(BuiltInTheme.Dark)]
        [TestCase(BuiltInTheme.Classic)]
        [TestCase(BuiltInTheme.Aero)]
        public void AnOldName_StillMeansTheToolkitsTheme(BuiltInTheme theme)
        {
            Theme.SetBuiltInTheme(theme);
            Dictionary<string, object> expected = Tokens();

            DesignerTheme.Apply(DesignerTheme.ModernDark, null);
            Assert.That(DesignerTheme.Apply(theme.ToString(), null).Messages, Is.Empty);

            Assert.That(Tokens(), Is.EqualTo(expected));
            Assert.That(DesignerTheme.BuiltInNames, Does.Contain(theme.ToString()));
        }

        // ── A host application ───────────────────────────────────────────────────

        [Test]
        public void ADesignerOrViewer_NobodyThemed_LeavesTheApplicationsThemeAlone()
        {
            Theme.SetBuiltInTheme(BuiltInTheme.Classic);
            Dictionary<string, object> before = Tokens();
            int sheets = Theme.CurrentStyleSheets.Count;

            using var host = new Form { Width = 1000, Height = 700 };
            var designer = new RdlUserControl { Dock = DockStyle.Fill };
            host.Controls.Add(designer);
            host.Controls.Add(new RdlViewer.RdlViewer { Dock = DockStyle.Bottom, Height = 200 });
            designer.SourceRdl = Rdl;
            host.Show();
            HeadlessRenderer.CapturePng(host);

            Assert.That(Tokens(), Is.EqualTo(before));
            Assert.That(Theme.CurrentStyleSheets, Has.Count.EqualTo(sheets));
            Assert.That(designer.ThemeScope, Is.Null);

            // and one that is themed keeps it to itself
            Assert.That(designer.UseTheme(DesignerTheme.ModernDark).Messages, Is.Empty);
            Assert.That(Tokens(), Is.EqualTo(before));
            using (designer.ThemeScope.Enter())
                Assert.That(ChromeColors.IsDarkTheme, Is.True);
        }

        // ── The settings ─────────────────────────────────────────────────────────

        private static string Applied()
        {
            Assert.That(DesignerTheme.ApplySaved(SavedSettings()).FellBack, Is.False);
            return Theme.CurrentStyleSheets.LastOrDefault()?.Name;
        }

        [Test]
        public void WithNoSettingsYet_TheDesignerStartsInModernLight()
        {
            Assert.That(File.Exists(ConfigFile), Is.False);
            Assert.That(Applied(), Is.EqualTo("Modern Light"));

            // the first setting saved, whichever it is, does not change that for the next start
            DialogToolOptions.SaveUnits("cm");
            Assert.That(SavedSettings().Theme, Is.EqualTo("Modern Light"));
            Assert.That(SavedSettings().Units, Is.EqualTo("cm"));
            Assert.That(Applied(), Is.EqualTo("Modern Light"));
        }

        [TestCase("<theme>Dark</theme>", BuiltInTheme.Dark)]
        [TestCase("<theme>Light</theme>", BuiltInTheme.Light)]
        [TestCase("<theme>Aero</theme>", BuiltInTheme.Aero)]
        [TestCase("<units>cm</units>", BuiltInTheme.Default)]       // from before there were themes
        public void SettingsAlreadyThere_KeepTheLookTheyHad(string config, BuiltInTheme theme)
        {
            WriteConfig(config);
            Theme.SetBuiltInTheme(theme);
            Dictionary<string, object> expected = Tokens();
            Theme.SetBuiltInTheme(BuiltInTheme.Default);

            Assert.That(Applied(), Is.Null, "no stylesheet");
            Assert.That(Tokens(), Is.EqualTo(expected));

            DialogToolOptions.SaveUnits("mm");
            Applied();
            Assert.That(Tokens(), Is.EqualTo(expected), "nor does saving another setting change it");
        }

        [TestCase(null, "Modern Light")]
        [TestCase("<units>cm</units>", "Default")]
        [TestCase("<theme>Dark</theme>", "Dark")]
        [TestCase("<theme>Modern Dark</theme>", "Modern Dark")]
        public void Options_ShowsTheThemeInUse(string config, string shown)
        {
            if (config != null)
                WriteConfig(config);
            using var designer = new RdlDesigner("ModernThemeTests", false);
            var load = (Task)DesignerShell.Invoke(designer, "GetStartupStateAsync");
            HeadlessRenderer.PumpUntil(() => load.IsCompleted);

            using var options = new DialogToolOptions(designer);

            var themes = (ComboBox)typeof(DialogToolOptions).GetField("cbTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(options);
            Assert.That(themes.SelectedItem.ToString(), Is.EqualTo(shown));
            Assert.That(themes.Items.Cast<object>().Select(i => i.ToString()), Is.SupersetOf(DesignerTheme.BuiltInNames));
        }

        // ── Readability, measured on what is drawn ───────────────────────────────

        [TestCase(DesignerTheme.ModernLight, false)]
        [TestCase(DesignerTheme.ModernDark, false)]
        [TestCase(DesignerTheme.ModernLight, true)]
        [TestCase(DesignerTheme.ModernDark, true)]
        public void TheRibbon_CanBeRead_AtRest_UnderThePointer_AndChecked(string theme, bool embedded)
        {
            Application.UiScale = 2;
            using Form window = embedded ? new Form() : new RdlDesigner("ModernThemeTests", false);
            object designer = window;
            if (embedded)
            {
                var control = new RdlUserControl { Dock = DockStyle.Fill, SourceRdl = Rdl };
                control.UseTheme(theme);
                window.Controls.Add(control);
                designer = control;
            }
            else
                DesignerTheme.Apply(theme, null);
            window.Show();
            if (window is RdlDesigner main)
            {
                HeadlessRenderer.PumpUntil(() => main.KeyPreview);
                Task open = main.OpenDocumentAsync(null, Rdl, false);
                HeadlessRenderer.PumpUntil(() => open.IsCompleted);
            }

            RibbonReadability.Check(window, DesignerShell.Ribbon(designer),
                DesignerShell.TabItem(designer, "Home", Ids.InsertTable), DesignerShell.TabItem(designer, "Home", Ids.ViewDesigner));
        }
    }
}
