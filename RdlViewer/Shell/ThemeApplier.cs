// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Majorsilence.Forms;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>
    /// Applies a theme by the name a setting or a host application gives it: for the designer
    /// (DesignerTheme), the reader and <see cref="RdlViewer.UseTheme"/> alike.
    /// </summary>
    internal static class ThemeApplier
    {
        /// <summary>The theme name meaning "a CSS file", whose path is given alongside.</summary>
        internal const string Custom = "Custom";

        /// <summary>The default light look: neutral greys and one accent (Themes/modern-light.css).</summary>
        internal const string ModernLight = "Modern Light";

        /// <summary>The default dark look (Themes/modern-dark.css).</summary>
        internal const string ModernDark = "Modern Dark";

        /// <summary>
        /// The themes that can be applied by name, in the order they are offered: the two of this
        /// library, then the toolkit's own. <see cref="Custom"/> is not among them.
        /// </summary>
        internal static IReadOnlyList<string> Names { get; } = new[]
        {
            ModernLight, ModernDark,
            nameof(BuiltInTheme.Default), nameof(BuiltInTheme.Light), nameof(BuiltInTheme.Dark),
            nameof(BuiltInTheme.Classic), nameof(BuiltInTheme.Aero),
        };

        /// <summary>The stylesheet of <see cref="ModernLight"/> or <see cref="ModernDark"/>; null for any other name.</summary>
        internal static string ShippedCss(string theme)
        {
            string file = string.Equals(theme, ModernLight, StringComparison.OrdinalIgnoreCase) ? "modern-light.css"
                : string.Equals(theme, ModernDark, StringComparison.OrdinalIgnoreCase) ? "modern-dark.css"
                : null;
            if (file == null)
                return null;

            using Stream css = typeof(ThemeApplier).Assembly.GetManifestResourceStream("Majorsilence.Reporting.RdlViewer.Themes." + file);
            using var reader = new StreamReader(css);
            return reader.ReadToEnd();
        }

        /// <summary>
        /// Applies a theme by name (one of <see cref="Names"/>), or <see cref="Custom"/> with a CSS file, to
        /// <paramref name="scope"/> (null: the application's theme). Never throws for a bad theme: an
        /// unknown name, a missing file or a stylesheet with errors falls back to
        /// <see cref="BuiltInTheme.Default"/>, and the messages say why.
        /// </summary>
        internal static (IReadOnlyList<string> Messages, bool FellBack) Apply(ThemeScope scope, string theme, string cssPath)
        {
            if (string.IsNullOrWhiteSpace(theme) || string.Equals(theme, Custom, StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(cssPath))
                theme = nameof(BuiltInTheme.Default);

            if (!string.Equals(theme, Custom, StringComparison.OrdinalIgnoreCase))
            {
                string shipped = ShippedCss(theme);
                if (shipped != null)
                    return ApplyCss(scope, shipped, theme);
                if (!Enum.TryParse(theme, true, out BuiltInTheme builtIn))
                    return FallBack(scope, new List<string> { $"Unknown theme '{theme}'." });
                SetBuiltIn(scope, builtIn);
                return (Array.Empty<string>(), false);
            }

            string css;
            try
            {
                css = File.ReadAllText(cssPath);
            }
            catch (Exception ex)
            {
                return FallBack(scope, new List<string> { $"{cssPath}: {ex.Message}" });
            }

            return ApplyCss(scope, css, cssPath);
        }

        /// <summary>As <see cref="Apply"/>, with the CSS theme text itself.</summary>
        internal static (IReadOnlyList<string> Messages, bool FellBack) ApplyCss(ThemeScope scope, string css, string sourceName = null)
        {
            var sheet = ThemeStyleSheet.Parse(css ?? "");
            string prefix = string.IsNullOrEmpty(sourceName) ? "" : Path.GetFileName(sourceName) + " ";
            var messages = sheet.Diagnostics
                .Where(d => !ChromeColors.IsKnownVariableWarning(d))
                .Select(d => prefix + d).ToList();

            if (sheet.HasErrors)
                return FallBack(scope, messages);

            // a sheet without "extends" layers onto whatever is current; start it from Default so
            // re-applying the same file always gives the same result
            if (scope == null)
            {
                Theme.BeginUpdate();
                try
                {
                    Theme.SetBuiltInTheme(BuiltInTheme.Default);
                    Theme.ApplyStyleSheet(sheet);
                }
                finally
                {
                    Theme.EndUpdate();
                }
            }
            else
            {
                scope.BeginUpdate();
                try
                {
                    scope.SetBuiltInTheme(BuiltInTheme.Default);
                    scope.ApplyStyleSheet(sheet);
                }
                finally
                {
                    scope.EndUpdate();
                }
            }
            return (messages, false);
        }

        private static void SetBuiltIn(ThemeScope scope, BuiltInTheme theme)
        {
            if (scope == null)
                Theme.SetBuiltInTheme(theme);
            else
                scope.SetBuiltInTheme(theme);
        }

        private static (IReadOnlyList<string>, bool) FallBack(ThemeScope scope, List<string> messages)
        {
            SetBuiltIn(scope, BuiltInTheme.Default);
            messages.Add("Using the Default theme instead.");
            return (messages, true);
        }
    }
}
