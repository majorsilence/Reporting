
using System;
using System.Reflection;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using RdlMapFile.Resources;

namespace Majorsilence.Reporting.RdlMapFile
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
	        lVersion.Text = string.Format(Strings.DialogAbout_Version,  Assembly.GetExecutingAssembly().GetName().Version);
	        lVMVersion.Text = string.Format(".NET {0}", Environment.Version);
            LayOut();
        }

        private void LayOut()
        {
            // a link has the theme's font size rather than its form's, and so has each of its states: one
            // that had the keyboard would grow out of its place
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
            var header = new DialogHeader(label8.Text, lVersion.Text + "    " + lVMVersion.Text,
                (h, size) => MapIcons.Render(h, MapCommandIds.HelpAbout, size, ChromePalette.AccentText));
            header.ShowTitle(label8);
            DialogStyle.Arrange(this, header, rows, bOK, bOK, new System.Drawing.Size(560, 440));
        }

        private void lnk_LinkClicked(object sender, LinkLabelLinkClickedEventArgs ea)
        {
            var lnk = (LinkLabel)sender;
            lnk.Links[lnk.Links.IndexOf(ea.Link)].Visited = true;
            MapFile.OpenUrl(lnk.Tag.ToString());
        }
    }
}
