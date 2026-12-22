using RdlReader.Resources;

using System;
using System.Reflection;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlReader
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

            tbLicense.Text = Strings.DialogAbout_About;

	        lVersion.Text = string.Format(Strings.DialogAbout_Version, Assembly.GetExecutingAssembly().GetName().Version);
            LayOut();
        }

        private void LayOut()
        {
            // a link has the theme's font size rather than its form's, and so has each of its states: one
            // that had the keyboard would grow out of its place
            foreach (LinkLabel link in new[] { linkLabel1, linkLabel2 })
            {
                link.Font = label3.Font;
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
                .Field(label3, linkLabel1)
                .Field(label4, linkLabel2)
                .Fill(150, tbLicense);
            var header = new DialogHeader(label1.Text, lVersion.Text,
                (h, size) => ViewerIcons.Set.Render(ReaderIcons.Lucide[ReaderCommandIds.HelpAbout], size, ChromePalette.Scale(h), ChromePalette.AccentText));
            header.ShowTitle(label1);
            DialogStyle.Arrange(this, header, rows, bOK, bOK, new System.Drawing.Size(560, 440));
        }

        /// <summary>Opens a web page or an e-mail; a test puts its own in place of the browser.</summary>
        // .NET only opens an address through the shell when asked to
        internal static Action<string> OpenUrl { get; set; } = url =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

        private void lnk_LinkClicked(object sender, LinkLabelLinkClickedEventArgs ea)
        {
            try
            {
                var lnk = (LinkLabel)sender;
                lnk.Links[lnk.Links.IndexOf(ea.Link)].Visited = true;
                OpenUrl(lnk.Tag.ToString());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Strings.DialogAbout_ShowD_Exception, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
