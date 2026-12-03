using System;
using Majorsilence.Forms;
using Majorsilence.Forms.Printing;
using Majorsilence.Forms.Drawing;
using System.Resources;
using System.Reflection;
using System.IO;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Resources;
using System.ComponentModel;

namespace Majorsilence.Reporting.RdlViewer
{
    public class ViewerToolstrip : ToolStrip
    {
        public ViewerToolstrip()
        {
            Init();
        }

        public ViewerToolstrip(RdlViewer viewer)
        {
            Init();
            this.Viewer = viewer;
        }

        private RdlViewer _viewer = null;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public RdlViewer Viewer
        { 
            get{ return _viewer; }
            set
            { 
                _viewer = value;
                this.Viewer.PageNavigation += HandlePageNavigation;
            } 
        }

        private ToolStripTextBox currentPage = new ToolStripTextBox();
        private ToolStripLabel pageCount = new ToolStripLabel("");

        private void Init()
        {
            InitializeToolBar();
     
        }

        private async void OpenClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            using var dlg = new OpenFileDialog();
            if (await dlg.ShowDialogAsync(this) != DialogResult.OK)
            {
                return;
            }

            try
            {
                if (Path.IsPathRooted(dlg.FileName))
                {
                    await Viewer.SetSourceFile(new Uri(dlg.FileName));
                }
                else
                {
                    // The browser (and Android/iOS) pickers give no local path: read the file through the platform.
                    using var reader = new StreamReader(await dlg.OpenFileAsync());
                    await Viewer.SetSourceRdl(await reader.ReadToEndAsync());
                }
                await Viewer.Rebuild();
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(ex.Message, "Open");
                return;
            }

            currentPage.Text = Viewer.PageCurrent.ToString();
            pageCount.Text = "/" + Viewer.PageCount;
        }

        private async void PrintClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            try
            {
                await Viewer.PrintWithDialog(FindForm());
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(ex.Message, "Print");
            }
        }

        private async void SaveAsClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            try
            {
                await Viewer.SaveAsWithDialog(this);
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(ex.Message, "Save As");
            }
        }

        private void FirstPageClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            Viewer.PageCurrent = 1;
        }

        private void PreviousPageClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            if (Viewer.PageCurrent == 1)
            {
                return;
            }

            Viewer.PageCurrent -= 1;

        }

        private void NextPageClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            if (Viewer.PageCurrent == Viewer.PageCount)
            {
                return;
            }
            Viewer.PageCurrent += 1;

        }

        private void LastPageClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            Viewer.PageCurrent = Viewer.PageCount;
        }

        private void ZoomInClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            Viewer.Zoom += 0.5f;
        }

        private void ZoomOutClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            Viewer.Zoom -= 0.5f;
        }

        private void InitializeToolBar()
        {

           

            this.Items.Add(new ToolStripButton("Open", GetImage("document-open.png"), OpenClicked));
            this.Items.Add(new ToolStripButton("Save As", GetImage("document-save.png"), SaveAsClicked));
            this.Items.Add(new ToolStripButton("Print", GetImage("document-print.png"), PrintClicked));
            this.Items.Add(new ToolStripButton("<<", (Image)null, FirstPageClicked));
            this.Items.Add(new ToolStripButton("<", (Image)null, PreviousPageClicked));
            this.Items.Add(new ToolStripButton(">", (Image)null, NextPageClicked));
            this.Items.Add(new ToolStripButton(">>", (Image)null, LastPageClicked));
            this.Items.Add(this.currentPage);
            this.Items.Add(this.pageCount);
            this.Items.Add(new ToolStripButton("Zoom In", (Image)null, ZoomInClicked));
            this.Items.Add(new ToolStripButton("Zoom Out", (Image)null, ZoomOutClicked));
            this.Items.Add(new ToolStripButton("Document Map", (Image)null, DocumentMapClicked));
        }

        // Shows or hides the document map; it shows only for a report that has one.
        private void DocumentMapClicked(object sender, System.EventArgs e)
        {
            if (Viewer == null)
            {
                return;
            }

            Viewer.ShowDocumentMap = !Viewer.ShowDocumentMap;
        }


        void HandlePageNavigation(object sender, PageNavigationEventArgs e)
        {
            currentPage.Text = e.NewPage.ToString();
        }

        // fileName is under Resources/. The manifest names follow the root namespace; they were looked up
        // under the old fyiReporting.RdlViewer one, found nothing, and the buttons had no images.
        private Bitmap GetImage(string fileName)
        {

            var assembly = Assembly.GetExecutingAssembly();

            using (Stream stream = assembly.GetManifestResourceStream(typeof(ViewerToolstrip).Namespace + ".Resources." + fileName))
            {
                return new Bitmap(stream);
            }

        }

    }
}

