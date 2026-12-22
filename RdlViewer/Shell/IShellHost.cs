// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using Majorsilence.Forms;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>What the ribbon shell (<see cref="ShellChrome"/>) needs to know of the window or control it is part of.</summary>
    internal interface IShellHost
    {
        /// <summary>The theme the chrome is painted in; null for the application's.</summary>
        ThemeScope PaintScope { get; }

        /// <summary>How many device pixels a logical one is where the chrome is shown.</summary>
        float DisplayScale { get; }

        /// <summary>Whether the owner is on screen (a tab row only places its tabs as it paints).</summary>
        bool IsShowing { get; }
    }
}
