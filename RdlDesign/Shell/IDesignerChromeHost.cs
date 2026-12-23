// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// What the ribbon shell (<see cref="DesignerChrome"/>) needs from the designer it is built for:
    /// the designer window, which holds many reports, or the embeddable control, which holds one.
    /// Everything that differs between the two is asked for here; everything else the shell does
    /// itself, the same way for both.
    /// </summary>
    internal interface IDesignerChromeHost : IShellHost
    {
        /// <summary>What owns a message box or dialog the chrome raises.</summary>
        IWin32Window DialogOwner { get; }

        /// <summary>The window the designer is in; null while it is in none.</summary>
        Form OwnerForm { get; }

        /// <summary>The editor of the report the user is working on, whichever view it shows; null when there is none.</summary>
        RdlEditPreview ActiveEditor { get; }

        /// <summary>The editors of every open report (the alignment grid and the units apply to all of them).</summary>
        IEnumerable<RdlEditPreview> OpenEditors { get; }

        /// <summary>The host application's replacements for the built-in icons; null for none.</summary>
        IDesignerIconProvider IconProvider { get; }

        /// <summary>The properties panel the selection is shown in.</summary>
        PropertyCtl PropertiesPanel { get; }

        /// <summary>Whether the user wants the properties panel shown (it is hidden outside Design whatever this says).</summary>
        bool PropertiesShown { get; }

        /// <summary>Shows or hides the properties panel.</summary>
        void ShowProperties(bool show);

        /// <summary>Opens the data sources of the active report, giving the host application its say first.</summary>
        Task ShowDataSourcesDialogAsync();

        /// <summary>Opens the data set with this name, or a new one for null, giving the host application its say first.</summary>
        Task ShowDataSetDialogAsync(string name);

        /// <summary>Notes that the active report was changed by a dialog, so that it shows as unsaved.</summary>
        void MarkModified();
    }

    /// <summary>The parts of the ribbon shell one designer has and the other has not.</summary>
    internal sealed class DesignerChromeOptions
    {
        /// <summary>
        /// The tab row of the open reports, shown in the document row with "+" after it; null for a
        /// designer that holds one report and has neither.
        /// </summary>
        public TabControl DocumentTabs { get; set; }

        /// <summary>Whether the File menu lists the recently opened reports; when it does, this says whether there are any.</summary>
        public Func<bool> HasRecentFiles { get; set; }

        /// <summary>What the desktop server button reads (it starts or stops the server); used when that command is registered.</summary>
        public Func<string> DesktopServerText { get; set; }

        /// <summary>
        /// Whether a choice of measurement units is saved where Options keeps it. The designer window
        /// saves it; the embeddable control leaves the host application's settings alone.
        /// </summary>
        public bool PersistUnits { get; set; }

        /// <summary>The height of the row above the ribbon.</summary>
        public int DocumentRowHeight { get; set; } = 34;
    }
}
