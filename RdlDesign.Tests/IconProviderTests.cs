// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using Majorsilence.Forms;
using Majorsilence.Forms.Drawing;
using NUnit.Framework;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // Issue #468: a host should be able to override individual icons of the embeddable designer
    // (keyed by a stable name) while keeping the built-in defaults for icons it doesn't override.
    // The control has the designer window's ribbon, and asks for its icons by the same names.
    [TestFixture]
    public class IconProviderTests
    {
        private class FixedIconProvider : IDesignerIconProvider
        {
            private readonly string _name;
            private readonly Image _icon;

            public FixedIconProvider(string name, Image icon)
            {
                _name = name;
                _icon = icon;
            }

            public Image GetIcon(string name) => name == _name ? _icon : null;
        }

        [Test]
        public void NoProvider_LeavesBuiltInIconsUnchanged()
        {
            using var designer = new RdlUserControl();
            ToolStripMenuItem newEntry = DesignerShell.FileEntry(designer, Ids.FileNew);
            Image original = newEntry.Image;

            Assert.That(designer.IconProvider, Is.Null);
            Assert.That(original, Is.Not.Null, "New has a built-in icon");
            Assert.That(newEntry.Image, Is.SameAs(original));
        }

        [Test]
        public void SettingProvider_OverridesOnlyTheNamedIcon()
        {
            using var designer = new RdlUserControl();
            ToolStripMenuItem newEntry = DesignerShell.FileEntry(designer, Ids.FileNew);
            ToolStripItem cut = DesignerShell.TabItem(designer, "Home", Ids.EditCut);
            Image originalCutIcon = cut.Image;

            // the name the control's toolbar button had: a provider written for it keeps working
            var replacement = new Bitmap(16, 16);
            designer.IconProvider = new FixedIconProvider("document_new", replacement);

            Assert.That(newEntry.Image, Is.SameAs(replacement), "overridden icon is swapped in");
            Assert.That(cut.Image, Is.SameAs(originalCutIcon), "icons the provider returns null for keep their default");
        }

        [Test]
        public void AProvider_IsAskedByCommandId_AsTheWindowsIs()
        {
            using var designer = new RdlUserControl();
            ToolStripItem table = DesignerShell.TabItem(designer, "Insert", Ids.InsertTable);
            Button save = DesignerShell.RowButton(designer, Ids.FileSave);
            Image builtIn = table.Image;

            var tableIcon = new Bitmap(32, 32);
            designer.IconProvider = new FixedIconProvider(Ids.InsertTable, tableIcon);
            Assert.That(table.Image, Is.SameAs(tableIcon));

            var saveIcon = new Bitmap(16, 16);
            designer.IconProvider = new FixedIconProvider("document_save", saveIcon);
            Assert.That(save.Image, Is.SameAs(saveIcon), "the row above the ribbon too");
            Assert.That(table.Image, Is.SameAs(builtIn), "a new provider: the last one's icons are gone");

            designer.IconProvider = null;
            Assert.That(save.Image, Is.Null, "no provider: the row's button draws its built-in icon itself");
        }
    }
}
