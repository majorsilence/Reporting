// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Globalization;
using System.Resources;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>The strings of the window (MapFile.resx) for its panels and its canvas.</summary>
    internal static class MapStrings
    {
        private static readonly ResourceManager s_strings = new ResourceManager(typeof(MapFile));

        /// <summary>A string in the current language, English where it has no translation; the key itself when there is none.</summary>
        internal static string Get(string key) => s_strings.GetString(key, CultureInfo.CurrentUICulture) ?? key;

        /// <summary>A string with values in it.</summary>
        internal static string Format(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, Get(key), values);
    }
}
