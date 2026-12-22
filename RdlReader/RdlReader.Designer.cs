using System;
using Majorsilence.Forms;

namespace Majorsilence.Reporting.RdlReader
{
    public partial class RdlReader : Majorsilence.Forms.Form
    {
        private System.ComponentModel.Container components = new System.ComponentModel.Container();

        private void InitializeComponent()
        {
            Majorsilence.Forms.ComponentResourceManager resources = new Majorsilence.Forms.ComponentResourceManager(typeof(RdlReader));
            this.mainTC = new Majorsilence.Forms.TabControl();
            this.documentPanel = new Majorsilence.Forms.Panel();
            this.tabMenu = new Majorsilence.Forms.ContextMenuStrip(this.components);
            this.SuspendLayout();
            //
            // mainTC
            //
            // The row of report tabs, in the document row; the reports themselves are in documentPanel.
            this.mainTC.Name = "mainTC";
            this.mainTC.ShowToolTips = true;
            this.mainTC.SelectedIndexChanged += this.mainTC_SelectedIndexChanged;
            this.mainTC.MouseClick += this.mainTC_MouseClick;
            //
            // documentPanel
            //
            // First in Controls: docked controls are laid out from the last one added to the first, and
            // the one that fills takes what the document row and the ribbon leave.
            this.documentPanel.Dock = Majorsilence.Forms.DockStyle.Fill;
            this.documentPanel.Name = "documentPanel";
            //
            // RdlReader
            //
            resources.ApplyResources(this, "$this");
            this.ClientSize = new System.Drawing.Size(1180, 760);
            this.Controls.Add(this.documentPanel);
            this.Name = "RdlReader";
            this.WindowState = Majorsilence.Forms.FormWindowState.Maximized;
            this.ResumeLayout(false);
        }

        protected override void Dispose( bool disposing )
        {
            if( disposing )
            {
                components.Dispose();
            }
            base.Dispose( disposing );
        }

        private TabControl mainTC;
        private Panel documentPanel;
        private ContextMenuStrip tabMenu;
    }
}
