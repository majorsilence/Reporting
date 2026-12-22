// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.IO;
using System.Linq;
using Majorsilence.Reporting.RdlViewer.Icons;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // The viewer's pictures are Lucide's, embedded as SVG; the designer and the reader find theirs here too.
    [TestFixture]
    public class ViewerIconTests
    {
        [Test]
        public void EveryIconNamed_IsEmbedded_AndEveryOneEmbedded_IsNamed()
        {
            Assert.That(ViewerIcons.Set.EmbeddedNames(),
                Is.EquivalentTo(ViewerIcons.Lucide.Values.Concat(ViewerIcons.SharedByDesignerAndReader).Distinct()));
        }

        [Test]
        public void LucidesLicence_IsEmbeddedBesideThem()
        {
            using Stream stream = typeof(ViewerIcons).Assembly.GetManifestResourceStream("Majorsilence.Reporting.RdlViewer.Icons.Lucide.LICENSE");
            Assert.That(stream, Is.Not.Null);
            string licence = new StreamReader(stream).ReadToEnd();
            Assert.That(licence, Does.StartWith("ISC License"));
            Assert.That(licence, Does.Contain("Feather"));
        }
    }
}
