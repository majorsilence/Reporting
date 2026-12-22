namespace Majorsilence.Reporting.RdlDesign
{
    partial class RdlUserControl
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Component Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        // The report and the properties panel side by side. The ribbon shell above them and the status
        // bar below are built in code (BuildShell in RdlUserControl.cs), as the designer window's are.
        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            Majorsilence.Forms.ComponentResourceManager resources = new Majorsilence.Forms.ComponentResourceManager(typeof(RdlUserControl));
            this.DoubleBuffered = true;
            this.splitContainer1 = new Majorsilence.Forms.SplitContainer();
            this.rdlEditPreview1 = new Majorsilence.Reporting.RdlDesign.RdlEditPreview();
            this.mainProperties = new Majorsilence.Reporting.RdlDesign.PropertyCtl();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer1)).BeginInit();
            this.splitContainer1.Panel1.SuspendLayout();
            this.splitContainer1.Panel2.SuspendLayout();
            this.splitContainer1.SuspendLayout();
            this.SuspendLayout();
            //
            // splitContainer1
            //
            resources.ApplyResources(this.splitContainer1, "splitContainer1");
            this.splitContainer1.Name = "splitContainer1";
            //
            // splitContainer1.Panel1
            //
            this.splitContainer1.Panel1.Controls.Add(this.rdlEditPreview1);
            //
            // splitContainer1.Panel2
            //
            this.splitContainer1.Panel2.Controls.Add(this.mainProperties);
            //
            // rdlEditPreview1
            //
            this.rdlEditPreview1.CurrentInsert = null;
            resources.ApplyResources(this.rdlEditPreview1, "rdlEditPreview1");
            this.rdlEditPreview1.Modified = false;
            this.rdlEditPreview1.Name = "rdlEditPreview1";
            this.rdlEditPreview1.SelectedText = "";
            this.rdlEditPreview1.SelectionTool = false;
            this.rdlEditPreview1.Zoom = 1F;
            this.rdlEditPreview1.ZoomMode = Majorsilence.Reporting.RdlViewer.ZoomEnum.UseZoom;
            //
            // mainProperties
            //
            resources.ApplyResources(this.mainProperties, "mainProperties");
            this.mainProperties.Name = "mainProperties";
            //
            // RdlUserControl
            //
            resources.ApplyResources(this, "$this");
            this.AutoScaleMode = Majorsilence.Forms.AutoScaleMode.Dpi;
            this.Controls.Add(this.splitContainer1);
            this.Name = "RdlUserControl";
            this.splitContainer1.Panel1.ResumeLayout(false);
            this.splitContainer1.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer1)).EndInit();
            this.splitContainer1.ResumeLayout(false);
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private RdlEditPreview rdlEditPreview1;
        private Majorsilence.Forms.SplitContainer splitContainer1;
        private PropertyCtl mainProperties;

    }
}
