// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>What a viewer is showing where the pages go.</summary>
    internal enum ViewerState
    {
        /// <summary>No report has been given to it.</summary>
        Empty,
        /// <summary>The report is being run, for long enough that the viewer says so.</summary>
        Running,
        /// <summary>The report has a parameter that needs a value before it can run.</summary>
        ParametersRequired,
        /// <summary>The report could not be read, or could not be run.</summary>
        Error,
        /// <summary>The run was given up by the user.</summary>
        Stopped,
        /// <summary>The report's pages, or a report that is loaded once it is first shown.</summary>
        Report,
    }
}
