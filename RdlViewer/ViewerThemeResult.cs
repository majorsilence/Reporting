// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Collections.Generic;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>The outcome of <see cref="RdlViewer.UseTheme"/> and <see cref="RdlViewer.UseThemeCss"/>.</summary>
    public sealed class ViewerThemeResult
    {
        internal ViewerThemeResult(IReadOnlyList<string> messages, bool fellBack)
        {
            Messages = messages;
            FellBack = fellBack;
        }

        /// <summary>Problems found, one line each (CSS warnings included); empty when there were none.</summary>
        public IReadOnlyList<string> Messages { get; }

        /// <summary>True when the theme could not be used and Default was applied instead.</summary>
        public bool FellBack { get; }
    }
}
