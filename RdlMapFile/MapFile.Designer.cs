using Majorsilence.Forms;

namespace Majorsilence.Reporting.RdlMapFile
{
    partial class MapFile
    {
        private System.ComponentModel.Container components = new System.ComponentModel.Container();

        private void InitializeComponent()
        {
            Majorsilence.Forms.ComponentResourceManager resources = new Majorsilence.Forms.ComponentResourceManager(typeof(MapFile));
            this.mainTC = new Majorsilence.Forms.TabControl();
            this.pgXmlNode = new Majorsilence.Forms.PropertyGrid();
            this.SuspendLayout();
            //
            // mainTC
            //
            // The tab of the map, in the document row. There is one map at a time.
            this.mainTC.Name = "mainTC";
            this.mainTC.ShowToolTips = true;
            this.mainTC.TabStop = false;
            //
            // pgXmlNode
            //
            this.pgXmlNode.Name = "pgXmlNode";
            //
            // MapFile
            //
            resources.ApplyResources(this, "$this");
            this.ClientSize = new System.Drawing.Size(1180, 760);
            this.Name = "MapFile";
            this.ResumeLayout(false);
        }

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                components.Dispose();
            base.Dispose(disposing);
        }

        private TabControl mainTC;
        private PropertyGrid pgXmlNode;
    }
}
