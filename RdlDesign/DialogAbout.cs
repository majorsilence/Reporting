using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;

using System;
using System.Reflection;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// Summary description for DialogAbout.
    /// </summary>
    public partial class DialogAbout 
    {
        public DialogAbout()
        {
            //
            // Required for Windows Form Designer support
            //
            InitializeComponent();

            // A white-labelled application's own text goes above the licence notice, never in its place:
            // the fyiReporting licence requires the notice.
            var branding = ReportingBranding.Current;
            tbLicense.Text = string.IsNullOrWhiteSpace(branding.AboutText)
                ? Strings.DialogAbout_DialogAbout_About
                : branding.AboutText + Environment.NewLine + Environment.NewLine + Strings.DialogAbout_DialogAbout_About;

            if (!string.IsNullOrWhiteSpace(branding.DesignerName))
                label8.Text = branding.DesignerName;
            SetLink(linkLabel3, branding.EffectiveSupportUrl);
            SetLink(linkLabel4, branding.EffectiveWebsiteUrl);

            lVersion.Text = string.Format(Strings.DialogAbout_DialogAbout_Version, Assembly.GetExecutingAssembly().GetName().Version);
            lVMVersion.Text = string.Format(".NET {0}", Environment.Version);
            LayOut();
        }

        private void LayOut()
        {
            // a link has the theme's font size rather than its form's, and so has each of its states: one
            // that had the keyboard grew out of its place
            foreach (LinkLabel link in new[] { linkLabel3, linkLabel4 })
            {
                link.Font = label6.Font;
                link.LinkColor = ChromePalette.AccentText;
                foreach (ControlStyle state in new[] { link.StyleHover, link.StyleActive, link.StyleFocus, link.StyleFocusVisible })
                {
                    state.Font = link.Style.Font;
                    state.FontSize = link.Style.FontSize;
                }
            }
            tbLicense.TabIndex = 0;
            tbLicense.ScrollBars = ScrollBars.Vertical;
            var rows = new DialogRows()
                .Field(label6, linkLabel4)
                .Field(label5, linkLabel3)
                .Fill(150, tbLicense);
            Text = Text.Trim();
            var header = new DialogHeader(label8.Text, lVersion.Text + "    " + lVMVersion.Text,
                (h, size) => PanelPalette.Icon(h, Commands.DesignerCommandIds.HelpAbout, ChromePalette.AccentText, size));
            header.ShowTitle(label8);
            DialogStyle.Arrange(this, header, rows, bOK, bOK, new System.Drawing.Size(560, 440));
        }

        private static void SetLink(LinkLabel link, string url)
        {
            link.Text = url;
            link.Tag = url;
        }

        private void lnk_LinkClicked(object sender, LinkLabelLinkClickedEventArgs ea)
        {
            var lnk = (LinkLabel)sender;
            lnk.Links[lnk.Links.IndexOf(ea.Link)].Visited = true;
            // .NET Core only opens a URL through the shell when asked to; Process.Start (url) threw
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(lnk.Tag.ToString()) { UseShellExecute = true });
        }
    }
}
