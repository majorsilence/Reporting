// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Globalization;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlMapFile.Tests
{
    // What the tests of the map designer share: the headless backend, and folders of the test's own for
    // its maps and for the designer's settings, never the user's.
    public abstract class MapTests
    {
        private string _settingsFolder;
        private string _usualSettingsFolder;
        private CultureInfo _culture;
        private IDisposable _context;

        private protected string Folder { get; private set; }

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _context = HeadlessRenderer.UseSynchronizationContext();
            _culture = CultureInfo.CurrentUICulture;
            _usualSettingsFolder = ReportingBranding.Current.SettingsFolderName;
            _settingsFolder = "MapTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
            Folder = Path.Combine(Path.GetTempPath(), _settingsFolder);
            Directory.CreateDirectory(Folder);
        }

        [TearDown]
        public void TearDown()
        {
            string settings = Path.GetDirectoryName(MapState.FileName);
            Assert.That(settings, Does.EndWith(_settingsFolder));       // before anything is deleted
            if (Directory.Exists(settings))
                Directory.Delete(settings, true);
            Directory.Delete(Folder, true);
            ReportingBranding.Current.SettingsFolderName = _usualSettingsFolder;
            CultureInfo.CurrentUICulture = _culture;
            ThemeApplier.Apply(null, "Default", null);
            _context.Dispose();
        }

        private protected string Write(string map, string name = "sample.xml")
        {
            string file = Path.Combine(Folder, name);
            File.WriteAllText(file, map);
            return file;
        }
    }
}
