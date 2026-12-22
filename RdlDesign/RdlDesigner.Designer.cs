using System;
using Majorsilence.Forms;
using System.Drawing;
using Majorsilence.Forms.Drawing;
using System.ComponentModel;
using System.Collections;

namespace Majorsilence.Reporting.RdlDesign
{
	public partial class RdlDesigner : Majorsilence.Forms.Form
	{
        private DesignerDocument printChild=null;
        private DialogValidateRdl _ValidateRdl=null;
        private DockStyle _PropertiesLocation = DockStyle.Right;

		// The parts of the window that are not the ribbon shell: the document tabs, the area the
		// active report shows in, the properties panel beside it and the status bar. The document
		// row, the ribbon and the expression row are built in RdlDesigner.Ribbon.cs (BuildShell),
		// which also fills the status bar and the tab context menu.
		private void InitializeComponent()
		{
			this.components = new System.ComponentModel.Container();
			Majorsilence.Forms.ComponentResourceManager resources = new Majorsilence.Forms.ComponentResourceManager(typeof(RdlDesigner));
			this.mainTC = new Majorsilence.Forms.TabControl();
			this.statusStrip1 = new Majorsilence.Forms.StatusStrip();
			this.statusSelected = new Majorsilence.Forms.ToolStripStatusLabel();
			this.toolStripStatusLabel2 = new Majorsilence.Forms.ToolStripStatusLabel();
			this.statusPosition = new Majorsilence.Forms.ToolStripStatusLabel();
			this.mainSP = new Majorsilence.Forms.Splitter();
			this.documentPanel = new Majorsilence.Forms.Panel();
			this.ContextMenuTB = new Majorsilence.Forms.ContextMenuStrip();
			this.MenuTBClose = new Majorsilence.Forms.ToolStripMenuItem();
			this.MenuTBSave = new Majorsilence.Forms.ToolStripMenuItem();
			this.MenuTBCloseAllButThis = new Majorsilence.Forms.ToolStripMenuItem();
			this.mainProperties = new Majorsilence.Reporting.RdlDesign.PropertyCtl();
			this.statusStrip1.SuspendLayout();
			this.ContextMenuTB.SuspendLayout();
			this.SuspendLayout();
			//
			// mainTC
			//
			// The row of document tabs; BuildShell puts it in the document row. It has no tabs yet
			// (report tabs are added as reports open), so no SelectedIndex is set here:
			// Majorsilence.Forms.TabStrip throws on an empty tab strip, and the first tab added is
			// selected anyway.
			this.mainTC.Name = "mainTC";
			this.mainTC.ShowToolTips = true;
			this.mainTC.TabIndex = 34;
			this.mainTC.SelectedIndexChanged += this.mainTC_SelectedIndexChanged;
			this.mainTC.MouseClick += this.mainTC_MouseClick;
			//
			// statusStrip1
			//
			this.statusStrip1.ImageScalingSize = new System.Drawing.Size(20, 20);
			this.statusStrip1.Items.AddRange(new Majorsilence.Forms.ToolStripItem[] {
            this.statusSelected,
            this.toolStripStatusLabel2,
            this.statusPosition});
			this.statusStrip1.Name = "statusStrip1";
			this.statusStrip1.TabIndex = 40;
			//
			// statusSelected
			//
			this.statusSelected.Name = "statusSelected";
			//
			// toolStripStatusLabel2
			//
			this.toolStripStatusLabel2.ForeColor = System.Drawing.Color.Gray;
			this.toolStripStatusLabel2.Name = "toolStripStatusLabel2";
			this.toolStripStatusLabel2.Text = "|";
			//
			// statusPosition
			//
			this.statusPosition.Name = "statusPosition";
			//
			// mainSP
			//
			this.mainSP.Dock = Majorsilence.Forms.DockStyle.Right;
			this.mainSP.Name = "mainSP";
			this.mainSP.Size = new System.Drawing.Size(2, 464);
			this.mainSP.TabIndex = 42;
			this.mainSP.TabStop = false;
			//
			// ContextMenuTB
			//
			this.ContextMenuTB.ImageScalingSize = new System.Drawing.Size(20, 20);
			this.ContextMenuTB.Items.AddRange(new Majorsilence.Forms.ToolStripItem[] {
            this.MenuTBClose,
            this.MenuTBSave,
            this.MenuTBCloseAllButThis});
			this.ContextMenuTB.Name = "ContextMenuTB";
			//
			// MenuTBClose
			//
			this.MenuTBClose.Name = "MenuTBClose";
			//
			// MenuTBSave
			//
			this.MenuTBSave.Name = "MenuTBSave";
			//
			// MenuTBCloseAllButThis
			//
			this.MenuTBCloseAllButThis.Name = "MenuTBCloseAllButThis";
			//
			// mainProperties
			//
			this.mainProperties.Dock = Majorsilence.Forms.DockStyle.Right;
			this.mainProperties.Name = "mainProperties";
			this.mainProperties.Size = new System.Drawing.Size(PropertiesPanelWidth, 464);
			this.mainProperties.TabIndex = 41;
			//
			// documentPanel
			//
			// Where the active report shows. It fills what the document row, the ribbon, the
			// expression row, the status bar and the properties panel leave, so it is first in
			// Controls: docked controls are laid out from the last one added to the first, and the
			// one that fills takes what is left.
			this.documentPanel.Dock = Majorsilence.Forms.DockStyle.Fill;
			this.documentPanel.Name = "documentPanel";
			//
			// RdlDesigner
			//
			this.AllowDrop = true;
			// the window's caption and icon; its sizes are set here, not scaled from a designer font
			resources.ApplyResources(this, "$this");
			this.ClientSize = new System.Drawing.Size(1284, 642);
			this.Controls.Add(this.documentPanel);
			this.Controls.Add(this.mainSP);
			this.Controls.Add(this.mainProperties);
			this.Controls.Add(this.statusStrip1);
			this.Name = "RdlDesigner";
			this.SizeGripStyle = Majorsilence.Forms.SizeGripStyle.Hide;
			this.WindowState = Majorsilence.Forms.FormWindowState.Maximized;
			this.Load += this.RdlDesigner_Load;
			this.DragDrop += this.RdlDesigner_DragDrop;
			this.DragEnter += this.RdlDesigner_DragEnter;
			this.statusStrip1.ResumeLayout(false);
			this.statusStrip1.PerformLayout();
			this.ContextMenuTB.ResumeLayout(false);
			this.ResumeLayout(false);
			this.PerformLayout();

		}

		protected override void Dispose( bool disposing )
		{
			if( disposing )
			{
				if (components != null)
				{
					components.Dispose();
				}
			}
			base.Dispose( disposing );
		}

        private TabControl mainTC;
        private StatusStrip statusStrip1;
        private Splitter mainSP;
        private Panel documentPanel;
        private PropertyCtl mainProperties;
        private ToolStripStatusLabel statusSelected;
        private ToolStripStatusLabel toolStripStatusLabel2;
        private ToolStripStatusLabel statusPosition;
		private ContextMenuStrip ContextMenuTB;
		private IContainer components;
		private ToolStripMenuItem MenuTBClose;
		private ToolStripMenuItem MenuTBSave;
		private ToolStripMenuItem MenuTBCloseAllButThis;
	}
}
