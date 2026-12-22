using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// Applies the designer's theme: one of its own two (<see cref="ModernLight"/>, <see cref="ModernDark"/>),
    /// one of the Majorsilence.Forms built-in themes, or a CSS theme file
    /// (see Majorsilence.Forms docs/theming.md; the designer also reads <c>--rdl-*</c> variables).
    /// </summary>
    public static class DesignerTheme
    {
        /// <summary>The setting value meaning "a CSS file", whose path is stored alongside.</summary>
        public const string Custom = ThemeApplier.Custom;

        /// <summary>The default light look, and what the designer starts with until another is chosen.</summary>
        public const string ModernLight = ThemeApplier.ModernLight;

        /// <summary>The default dark look: what the light/dark switch changes to from a light theme.</summary>
        public const string ModernDark = ThemeApplier.ModernDark;

        /// <summary>The themes with a name of their own offered in Options, in display order; none of them needs a file.</summary>
        public static IReadOnlyList<string> BuiltInNames => ThemeApplier.Names;

        /// <summary>
        /// Applies the theme of the designer's settings: the one saved, <see cref="BuiltInTheme.Default"/>
        /// when the settings were saved without one (by a version that had no themes), and
        /// <see cref="ModernLight"/> when there are no settings yet.
        /// </summary>
        /// <param name="settings">What <see cref="DialogToolOptions.DesktopConfiguration"/> read; null when there was nothing to read.</param>
        public static DesignerThemeResult ApplySaved(DesktopConfig settings) =>
            settings == null ? Apply(ModernLight, null) : Apply(settings.Theme, settings.ThemeCss);

        /// <summary>The folder next to the executable whose <c>*.css</c> files Options lists.</summary>
        public static string ThemesDirectory => Path.Combine(AppContext.BaseDirectory, "Themes");

        /// <summary>The <c>*.css</c> files shipped in <see cref="ThemesDirectory"/>.</summary>
        public static IReadOnlyList<string> ShippedThemeFiles()
        {
            try
            {
                return Directory.Exists(ThemesDirectory)
                    ? Directory.GetFiles(ThemesDirectory, "*.css").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray()
                    : Array.Empty<string>();
            }
            catch (Exception)
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>
        /// Applies <paramref name="theme"/> (one of <see cref="BuiltInNames"/>, or <see cref="Custom"/> with
        /// <paramref name="cssPath"/>). Never throws for a bad theme: an unknown name, a missing file or a
        /// stylesheet with errors falls back to <see cref="BuiltInTheme.Default"/>.
        /// </summary>
        public static DesignerThemeResult Apply(string theme, string cssPath) => ApplyCore(null, theme, cssPath);

        /// <summary>
        /// As <see cref="Apply"/>, but into <paramref name="scope"/> rather than the application theme --
        /// for one designer or viewer among others (<c>control.ThemeScope = scope</c>).
        /// </summary>
        public static DesignerThemeResult ApplyTo(ThemeScope scope, string theme, string cssPath)
        {
            ArgumentNullException.ThrowIfNull(scope);
            return ApplyCore(scope, theme, cssPath);
        }

        private static DesignerThemeResult ApplyCore(ThemeScope scope, string theme, string cssPath)
        {
            var (messages, fellBack) = ThemeApplier.Apply(scope, theme, cssPath);
            return new DesignerThemeResult(messages, fellBack);
        }

        /// <summary>Applies CSS theme text; see <see cref="Apply"/> for the fallback.</summary>
        public static DesignerThemeResult ApplyCss(string css, string sourceName = null) => ApplyCssCore(null, css, sourceName);

        /// <summary>As <see cref="ApplyCss"/>, but into <paramref name="scope"/>; see <see cref="ApplyTo"/>.</summary>
        public static DesignerThemeResult ApplyCssTo(ThemeScope scope, string css, string sourceName = null)
        {
            ArgumentNullException.ThrowIfNull(scope);
            return ApplyCssCore(scope, css, sourceName);
        }

        private static DesignerThemeResult ApplyCssCore(ThemeScope scope, string css, string sourceName)
        {
            var (messages, fellBack) = ThemeApplier.ApplyCss(scope, css, sourceName);
            return new DesignerThemeResult(messages, fellBack);
        }
    }

    /// <summary>The outcome of <see cref="DesignerTheme.Apply"/>.</summary>
    public sealed class DesignerThemeResult
    {
        internal DesignerThemeResult(IReadOnlyList<string> messages, bool fellBack)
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
