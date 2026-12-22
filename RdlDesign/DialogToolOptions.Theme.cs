using System;
using System.IO;
using System.Linq;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlDesign
{
    // Options > Appearance: the designer's theme (issue #448), saved in config.xml as
    // <theme> (a built-in name or "Custom") and <themecss> (the CSS file for Custom).
    public partial class DialogToolOptions
    {
        private TabPage tpAppearance;
        private ComboBox cbTheme;
        private TextBox tbThemeFile;
        private Button bThemeBrowse;
        private TextBox tbThemeMessages;
        private XmlNode _DesktopTheme;
        private XmlNode _DesktopThemeCss;
        private bool bTheme = false;
        private ThemeCard[] _themeCards;    // the two default themes, as pictures; the list has them all

        // A ComboBox entry: what is shown, and the (theme, cssPath) setting it stands for.
        private sealed class ThemeChoice
        {
            public string Text;
            public string Theme;
            public string CssPath;      // null for a built-in; "" for "Custom" until a file is chosen
            public override string ToString() => Text;
        }

        private void InitTheme()
        {
            tpAppearance = new TabPage { Text = Strings.DialogToolOptions_Appearance, Name = "tpAppearance", Tag = "appearance" };

            cbTheme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            tbThemeFile = new TextBox();
            bThemeBrowse = new Button { Text = "..." };
            tbThemeMessages = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
            _themeCards = new[]
            {
                new ThemeCard(DesignerTheme.ModernLight, false),
                new ThemeCard(DesignerTheme.ModernDark, true),
            };
            foreach (ThemeCard card in _themeCards)
                card.Click += (s, e) => cbTheme.SelectedItem = cbTheme.Items.Cast<ThemeChoice>().First(c => c.Theme == card.Text);
            SetRows(tpAppearance, new DialogRows()
                .Fill(104, new DialogCell(_themeCards[0], 170), new DialogCell(_themeCards[1], 170))
                .Field(new Label { Text = Strings.DialogToolOptions_Theme }, cbTheme)
                .Field(new Label { Text = Strings.DialogToolOptions_ThemeFile }, tbThemeFile, bThemeBrowse)
                .Fill(60, tbThemeMessages));

            foreach (string name in DesignerTheme.BuiltInNames)
                cbTheme.Items.Add(new ThemeChoice { Text = name, Theme = name });
            foreach (string file in DesignerTheme.ShippedThemeFiles())
                cbTheme.Items.Add(new ThemeChoice { Text = Path.GetFileNameWithoutExtension(file), Theme = DesignerTheme.Custom, CssPath = file });
            var custom = new ThemeChoice { Text = Strings.DialogToolOptions_ThemeCustom, Theme = DesignerTheme.Custom, CssPath = "" };
            cbTheme.Items.Add(custom);

            // select what config.xml says (InitDesktop has already found the nodes)
            string theme = _DesktopTheme?.InnerText;
            string css = _DesktopThemeCss?.InnerText ?? "";
            ThemeChoice selected = null;
            foreach (ThemeChoice c in cbTheme.Items)
            {
                bool match = string.Equals(theme, DesignerTheme.Custom, StringComparison.OrdinalIgnoreCase)
                    ? c.CssPath != null && string.Equals(c.CssPath, css, StringComparison.OrdinalIgnoreCase)
                    : c.CssPath == null && string.Equals(c.Theme, theme, StringComparison.OrdinalIgnoreCase);
                if (match) { selected = c; break; }
            }
            if (selected == null && string.Equals(theme, DesignerTheme.Custom, StringComparison.OrdinalIgnoreCase))
                selected = custom;
            // what is in use when config.xml names no theme, or there is no config.xml (DesignerTheme.ApplySaved)
            string unsaved = _DesktopConfig == null ? DesignerTheme.ModernLight : nameof(BuiltInTheme.Default);
            cbTheme.SelectedItem = selected ?? cbTheme.Items.Cast<ThemeChoice>().First(c => c.Theme == unsaved);
            tbThemeFile.Text = css;
            UpdateThemeFileEnabled();

            cbTheme.SelectedIndexChanged += (s, e) =>
            {
                if (cbTheme.SelectedItem is ThemeChoice c && !string.IsNullOrEmpty(c.CssPath))
                    tbThemeFile.Text = c.CssPath;
                UpdateThemeFileEnabled();
                bTheme = true;
            };
            tbThemeFile.TextChanged += (s, e) => bTheme = true;
            bThemeBrowse.Click += bThemeBrowse_Click;
        }

        private void UpdateThemeFileEnabled()
        {
            bool custom = cbTheme.SelectedItem is ThemeChoice c && c.CssPath == "";
            tbThemeFile.Enabled = bThemeBrowse.Enabled = custom;
            string theme = (cbTheme.SelectedItem as ThemeChoice)?.Theme;
            foreach (ThemeCard card in _themeCards)
                card.Checked = card.Text == theme;
        }

        private async void bThemeBrowse_Click(object sender, EventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Filter = Strings.DialogToolOptions_ThemeFilter,
                FilterIndex = 1,
                CheckFileExists = true,
                InitialDirectory = Directory.Exists(DesignerTheme.ThemesDirectory) ? DesignerTheme.ThemesDirectory : AppContext.BaseDirectory,
            };
            try
            {
                if (await ofd.ShowDialogAsync(this) == DialogResult.OK)
                    tbThemeFile.Text = ofd.FileName;
            }
            finally
            {
                ofd.Dispose();
            }
        }

        private void HandleTheme()
        {
            var choice = cbTheme.SelectedItem as ThemeChoice;
            string theme = choice?.Theme ?? DesignerTheme.ModernLight;
            string css = choice?.CssPath == null ? "" : tbThemeFile.Text.Trim();

            var messages = DesignerTheme.Apply(theme, css).Messages;
            tbThemeMessages.Text = messages.Count == 0 ? Strings.DialogToolOptions_ThemeApplied : string.Join(Environment.NewLine, messages);

            EnsureDesktopDocument();
            _DesktopTheme = SetConfigValue(_DesktopTheme, "theme", theme);
            _DesktopThemeCss = SetConfigValue(_DesktopThemeCss, "themecss", css);
            Directory.CreateDirectory(Path.GetDirectoryName(optFileName));
            _DesktopDocument.Save(optFileName);
        }

        /// <summary>
        /// Applies a theme and saves it in config.xml as this dialog's Appearance tab does, without
        /// the dialog: what the designer window's light/dark switch does. The other settings in the
        /// file are left as they are.
        /// </summary>
        /// <param name="theme">A built-in theme's name, or <see cref="DesignerTheme.Custom"/>.</param>
        /// <param name="cssPath">The CSS file for <see cref="DesignerTheme.Custom"/>; empty otherwise.</param>
        internal static DesignerThemeResult ApplyAndSaveTheme(string theme, string cssPath)
        {
            DesignerThemeResult result = DesignerTheme.Apply(theme, cssPath);
            SaveSettings(("theme", theme), ("themecss", cssPath ?? ""));
            return result;
        }

        /// <summary>
        /// Saves the measurement units in config.xml as this dialog's General tab does, without the
        /// dialog: what the designer window's status bar does, so that the dialog shows the units in
        /// use the next time it opens. The other settings in the file are left as they are.
        /// </summary>
        internal static void SaveUnits(string units)
        {
            SaveSettings(("units", units));
        }

        // Sets values in config.xml, creating the file when there is none.
        private static void SaveSettings(params (string Name, string Value)[] settings)
        {
            var document = new XmlDocument { PreserveWhitespace = false };
            XmlNode config = null;
            try
            {
                if (File.Exists(optFileName))
                {
                    document.Load(optFileName);
                    config = document.SelectSingleNode("//config");
                }
            }
            catch (XmlException)
            {
                // not a settings file any more; started again below
            }

            if (config == null)
            {
                document = new XmlDocument();
                document.AppendChild(document.CreateXmlDeclaration("1.0", "UTF-8", null));
                config = document.AppendChild(document.CreateElement("config"));
                // A file without a theme is one of an earlier version's, and keeps the look that had.
                // This one is new: it says which theme is in use.
                SetConfigValue(document, config, "theme", DesignerTheme.ModernLight);
            }

            foreach ((string name, string value) in settings)
                SetConfigValue(document, config, name, value);
            Directory.CreateDirectory(Path.GetDirectoryName(optFileName));
            document.Save(optFileName);
        }

        private static void SetConfigValue(XmlDocument document, XmlNode config, string name, string value)
        {
            XmlNode node = config.SelectSingleNode(name) ?? config.AppendChild(document.CreateElement(name));
            node.InnerText = value;
        }

        private XmlNode SetConfigValue(XmlNode node, string name, string value)
        {
            if (node == null)
            {
                node = _DesktopDocument.CreateElement(name);
                _DesktopConfig.AppendChild(node);
            }
            node.InnerText = value;
            return node;
        }
    }
}
