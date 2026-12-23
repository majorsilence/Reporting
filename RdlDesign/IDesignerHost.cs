// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Collections.Generic;
using System.Threading.Tasks;
using Majorsilence.Forms;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// What the designer's dialogs and controls need from the shell window that hosts the open
    /// reports. They ask for it through here instead of reaching for the shell window itself, so
    /// the way the shell arranges its documents can change without touching them.
    /// </summary>
    internal interface IDesignerHost
    {
        /// <summary>The report the user is working on; null when none is open.</summary>
        DesignerDocument ActiveDocument { get; }

        /// <summary>Every open report.</summary>
        IReadOnlyList<DesignerDocument> Documents { get; }

        /// <summary>The window to own a message box or dialog raised on the host's behalf.</summary>
        IWin32Window DialogOwner { get; }

        /// <summary>The pass phrase for shared data source (.dsr) files, asking for it the first time; null when the user gave none.</summary>
        Task<string> GetPasswordAsync();

        /// <summary>Forgets the pass phrase so the next <see cref="GetPasswordAsync"/> asks again.</summary>
        void ResetPassword();

        /// <summary>Shows or hides the properties window.</summary>
        void ShowProperties(bool show);
    }

    /// <summary>Finds the <see cref="IDesignerHost"/> a control belongs to.</summary>
    internal static class DesignerHostFinder
    {
        /// <summary>
        /// The host of the report <paramref name="control"/> is part of, or of the shell window it
        /// sits in. Null when there is none: the embeddable <see cref="RdlUserControl"/> has no host.
        /// </summary>
        internal static IDesignerHost HostOf(Control control)
        {
            for (Control c = control; c != null; c = c.Parent)
            {
                if (c is IDesignerHost host)
                    return host;
                if (c is RdlEditPreview editor && editor.DesignerHost != null)
                    return editor.DesignerHost;
            }

            return control?.FindForm() as IDesignerHost;
        }

        /// <summary>The open report <paramref name="control"/> is part of; null when it is not inside one.</summary>
        internal static DesignerDocument DocumentOf(Control control)
        {
            for (Control c = control; c != null; c = c.Parent)
            {
                if (c is DesignerDocument document)
                    return document;
            }

            return null;
        }
    }
}
