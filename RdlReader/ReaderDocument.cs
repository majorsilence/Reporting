// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer;

namespace Majorsilence.Reporting.RdlReader
{
    /// <summary>
    /// One open report of the reader: a viewer filling the document area while the report's tab is the
    /// selected one.
    /// </summary>
    public class ReaderDocument : UserControl
    {
        private readonly RdlViewer.RdlViewer rdlViewer1;

        public ReaderDocument()
        {
            rdlViewer1 = new RdlViewer.RdlViewer { Dock = DockStyle.Fill, Name = "rdlViewer1" };
            rdlViewer1.WarningsShownElsewhere = true;       // on the ribbon
            Controls.Add(rdlViewer1);
            Name = "ReaderDocument";
        }

        /// <summary>
        /// The RDL file that should be displayed.
        /// </summary>
        public Uri SourceFile
        {
            get { return this.rdlViewer1.SourceFile; }
        }

        /// <summary>
        /// Shows a report file. It is run now when the document is on screen, else when it comes on screen.
        /// </summary>
        public async Task SetSourceFile(Uri file)
        {
            await this.rdlViewer1.SetSourceFile(file);
        }

        /// <summary>
        /// Gets or sets the report parameters. Each parameter should be separated with an &amp; character.
        /// They are for the next run: set them before the file.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Parameters
        {
            get { return this.rdlViewer1.Parameters; }
            set { this.rdlViewer1.Parameters = value; }
        }

        /// <summary>The viewer that shows the report.</summary>
        public RdlViewer.RdlViewer Viewer
        {
            get { return this.rdlViewer1; }
        }

        /// <summary>What the report is called on its tab and in the window's caption.</summary>
        internal string Title => SourceFile == null ? "" : Path.GetFileName(SourceFile.LocalPath);

        /// <summary>The report's tab.</summary>
        internal TabPage Tab { get; set; }
    }
}
