
using System;
using System.Drawing;
using System.Collections;
using System.ComponentModel;
using Majorsilence.Forms;
using System.Data;
using Majorsilence.Forms.Printing;
using System.IO;
using System.Xml;
using EncryptionProvider;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;
using EncryptionProvider.String;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// One report open in the designer: its editor (design surface, RDL text and preview), the file
    /// it came from and whether it has unsaved changes. It is a control, not a window: the shell
    /// that opened it decides where it shows, gives it a tab and takes it away once it has closed.
    /// </summary>
    internal partial class DesignerDocument
    {


        public delegate void RdlChangeHandler(object sender, EventArgs e);
        public event RdlChangeHandler OnSelectionChanged;
        public event RdlChangeHandler OnSelectionMoved;
        public event RdlChangeHandler OnReportItemInserted;
        public event RdlChangeHandler OnInsertCancelled;
        public event RdlChangeHandler OnDesignTabChanged;
        public event DesignCtl.OpenSubreportEventHandler OnOpenSubreport;
        public event DesignCtl.HeightEventHandler OnHeightChanged;

        /// <summary>Raised when <see cref="Title"/>, <see cref="DisplayTitle"/> or the file the report is saved in changes.</summary>
        public event EventHandler TitleChanged;

        /// <summary>Raised once the report has closed (see <see cref="CloseAsync"/>): whoever shows it takes it away.</summary>
        public event EventHandler Closed;

        Uri _SourceFile;
        string _Title = "";
        string _AnnouncedTitle = "";        // DisplayTitle as TitleChanged last told it

        private DesignerDocument() { }
        public DesignerDocument(int width, int height)
        {
            this.InitializeComponent();

            this.SuspendLayout();
            //
            // rdlDesigner
            //
            this.rdlDesigner.Name = "rdlDesigner";
            this.rdlDesigner.Size = new System.Drawing.Size(width, height);

            //
            // DesignerDocument
            //
            this.Size = new System.Drawing.Size(width, height);

            this.Name = "";

            this.ResumeLayout(false);
        }

        /// <summary>The tab the shell switches to this report with; null when it has none.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal TabPage Tab
        {
            get { return _Tab; }
            set { _Tab = value; }
        }

        /// <summary>
        /// What the report is called where it is listed: its file name, or "Untitled" until it has a file.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Title
        {
            get { return _Title; }
            set
            {
                _Title = value ?? "";
                AnnounceTitle(true);
            }
        }

        /// <summary><see cref="Title"/>, followed by "*" while the report has unsaved changes.</summary>
        public string DisplayTitle
        {
            get { return _Title.Length > 0 && Modified ? _Title + "*" : _Title; }
        }

        public RdlEditPreview Editor
        {
            get
            {
                return rdlDesigner.CanEdit ? rdlDesigner : null;	// only return when it can edit
            }
        }

        public RdlEditPreview RdlEditor
        {
            get
            {
                return rdlDesigner;			// always return
            }
        }

        public void ShowEditLines(bool bShow)
        {
            rdlDesigner.ShowEditLines(bShow);
        }

        internal void ShowPreviewWaitDialog(bool bShow)
        {
            rdlDesigner.ShowPreviewWaitDialog(bShow);
        }
        
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool ShowReportItemOutline
        {
            get { return rdlDesigner.ShowReportItemOutline; }
            set { rdlDesigner.ShowReportItemOutline = value; }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string CurrentInsert
        {
            get { return rdlDesigner.CurrentInsert; }
            set
            {
                rdlDesigner.CurrentInsert = value;
            }
        }

        public int CurrentLine
        {
            get { return rdlDesigner.CurrentLine; }
        }

        public int CurrentCh
        {
            get { return rdlDesigner.CurrentCh; }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal DesignTabs DesignTab
        {
			get
			{
				return rdlDesigner.DesignTab; 
			}
            set { rdlDesigner.DesignTab = value; }
        }

        internal DesignXmlDraw DrawCtl
        {
            get { return rdlDesigner.DrawCtl; }
        }

        public XmlDocument ReportDocument
        {
            get { return rdlDesigner.ReportDocument; }
        }

        internal void SetFocus()
        {
            rdlDesigner.SetFocus();
        }

        [Obsolete("Blocks the calling thread. Use GetSelectedStyleAsync().")]
        public StyleInfo SelectedStyle
        {
#pragma warning disable CS0618
            get { return rdlDesigner.SelectedStyle; }
#pragma warning restore CS0618
        }

        public Task<StyleInfo> GetSelectedStyleAsync()
        {
            return rdlDesigner.GetSelectedStyleAsync();
        }

        public string SelectionName
        {
            get { return rdlDesigner.SelectionName; }
        }

        public PointF SelectionPosition
        {
            get { return rdlDesigner.SelectionPosition; }
        }

        public SizeF SelectionSize
        {
            get { return rdlDesigner.SelectionSize; }
        }

        public void ApplyStyleToSelected(string name, string v)
        {
            rdlDesigner.ApplyStyleToSelected(name, v);
        }

        /// <summary>
        /// Saves the report, asking for a file name first when it has none.
        /// </summary>
        public async Task<bool> FileSaveAsync()
        {
            Uri file = SourceFile;
            if (file == null || file.LocalPath == "" || PickedFiles.IsCopy(file))		// if no file name then do SaveAs
                return await FileSaveAs();

            return await FileSave(file, GetRdlText());
        }

        // The text to write to the file; null when it had to be encrypted and could not be.
        private async Task<string> doPossibleEncryption(Uri file, String rdl)
        {
            String extension = Path.GetExtension(file.LocalPath);
            if (extension.Equals(".encrypted"))
            {
                StringEncryption enc = new StringEncryption(await Prompt.ShowDialogAsync("Please enter passkey", "Passkey?"));
                try
                {
                    rdl = enc.Encrypt(rdl);
                }
                catch (Exception)
                {
                    await MessageBox.ShowAsync(this, Properties.Resources.MDIChild_doPossibleEncryption_Unable_to_encrypt_file_);
                    return null;        // never the plain text in a file that says it is encrypted
                }
                
            }
            return rdl;
        }


        // chosen: the dialog the file was chosen in, when it gave no path and the report has to go through it as well.
        private async Task<bool> FileSave(Uri file, string rdl, SaveFileDialog chosen = null)
        {
            bool bOK = true;
            string saved = rdl;
            try
            {
                rdl = await doPossibleEncryption(file, rdl);
                if (rdl == null)
                    return false;
                using (StreamWriter writer = new StreamWriter(file.LocalPath))
                {
                    writer.Write(rdl);
                    //				editRDL.ClearUndo();
                    //				editRDL.Modified = false;
                    //				SetTitle();
                    //				statusBar.Text = "Saved " + curFileName;
                }
                if (chosen != null)
                {
                    await using FileStream copy = File.OpenRead(file.LocalPath);
                    await using Stream target = await chosen.OpenFileAsync();
                    await copy.CopyToAsync(target);
                }
            }
            catch (Exception ae)
            {
                bOK = false;
                await MessageBox.ShowAsync(this, ae.Message + "\r\n" + ae.StackTrace);
                //				statusBar.Text = "Save of file '" + curFileName + "' failed";
            }
            if (bOK && GetRdlText() == saved)       // not changed while it was being saved
                this.Modified = false;
            return bOK;
        }

        /// <summary>
        /// The file extension an export is saved with; Word is a .docx document
        /// </summary>
        internal static string ExportExtension(Rdl.OutputPresentationType type)
        {
            return type == OutputPresentationType.Word ? "docx" : type.ToString().ToLower();
        }

        public async Task<bool> ExportAsync(Rdl.OutputPresentationType type)
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Title = string.Format(Strings.MDIChild_Export_ExportTitleFormat, type.ToString().ToUpper());
            switch (type)
            {
                case  OutputPresentationType.CSV:
                    sfd.Filter = Strings.MDIChild_Export_CSV;
                    break;
                case OutputPresentationType.XML:
                    sfd.Filter = Strings.MDIChild_Export_XML;
                    break;
                case OutputPresentationType.PDF:
                case OutputPresentationType.PDFOldStyle:
                    sfd.Filter = Strings.MDIChild_Export_PDF;
                    break;
                case OutputPresentationType.TIF:
                    sfd.Filter = Strings.MDIChild_Export_TIF;
                    break;
                case OutputPresentationType.SVG:
                    sfd.Filter = Strings.MDIChild_Export_SVG;
                    break;
                case OutputPresentationType.PPTX:
                    sfd.Filter = Strings.MDIChild_Export_PPTX;
                    break;
                case OutputPresentationType.RTF:
                    sfd.Filter = Strings.MDIChild_Export_RTF;
                    break;
                case OutputPresentationType.Word:
                    sfd.Filter = Strings.MDIChild_Export_DOC;
                    break;
                case OutputPresentationType.ExcelTableOnly:
                case OutputPresentationType.Excel2007:
                    sfd.Filter = Strings.MDIChild_Export_Excel;
                    break;
                case OutputPresentationType.HTML:
                    sfd.Filter = Strings.MDIChild_Export_Web_Page;
                    break;
                case OutputPresentationType.MHTML:
                    sfd.Filter = Strings.MDIChild_Export_MHT;
                    break;
                default:
                    throw new Exception(Strings.MDIChild_Error_AllowedExportTypes);
            }
            sfd.FilterIndex = 1;

            if (SourceFile != null)
            {
                sfd.FileName = Path.GetFileNameWithoutExtension(SourceFile.LocalPath) + "." + ExportExtension(type);
            }
            else
            {
                sfd.FileName = PickedFiles.NameForNew(ExportExtension(type));
            }

            try
            {
                if (await sfd.ShowDialogAsync(this) != DialogResult.OK)
                    return false;

                // save the report in the requested rendered format 
                bool rc = true;
                // tif can be either in color or black and white; ask user what they want
                if (type == OutputPresentationType.TIF)
                {
                    DialogResult dr = await MessageBox.ShowAsync(this, Strings.MDIChild_ShowF_WantDisplayColorsInTIF, Strings.MDIChild_ShowF_Export, MessageBoxButtons.YesNoCancel);
                    if (dr == DialogResult.No)
                        type = OutputPresentationType.TIFBW;
                    else if (dr == DialogResult.Cancel)
                        return false;
                }
                try { await PickedFiles.SaveAsync(sfd, path => SaveAs(path, type), stream => rdlDesigner.SaveAs(stream, type)); }
                catch (Exception ex)
                {
                    await MessageBox.ShowAsync(this,
                        ex.Message, Strings.MDIChild_ShowG_ExportError,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    rc = false;
                }
                return rc;
            }
            finally
            {
                sfd.Dispose();
            }
        }

        public async Task<bool> FileSaveAs()
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Filter = Strings.MDIChild_FileSaveAs_RDLFilter;
            sfd.FilterIndex = 1;

            Uri file = SourceFile;

            sfd.FileName = file == null ? PickedFiles.NameForNew("rdl") : PickedFiles.IsCopy(file) ? Path.GetFileName(file.LocalPath) : file.LocalPath;
            try
            {
                if (await sfd.ShowDialogAsync(this) != DialogResult.OK)
                    return false;

                // User wants to save!
                string rdl = GetRdlText();
                bool hasPath = Path.IsPathRooted(sfd.FileName);
                string path = hasPath ? sfd.FileName : PickedFiles.NewCopyPath(sfd.FileName);
                if (!await FileSave(new Uri(path), rdl, hasPath ? null : sfd))
                    PickedFiles.Release(new Uri(path));
                else
                {	// Save was successful
                    _SourceFile = new Uri(path);
                    if (file != _SourceFile)
                        PickedFiles.Release(file);
					DrawCtl.Folder = Path.GetDirectoryName(path);
                    Title = Path.GetFileName(path);     // the report is now called after its new file
                    return true;
                }
            }
            finally
            {
                sfd.Dispose();
            }
            return false;
        }

        public string GetRdlText()
        {
            return this.rdlDesigner.GetRdlText();
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Modified
        {
            get { return rdlDesigner.Modified; }
            set
            {
                rdlDesigner.Modified = value;
                AnnounceTitle(false);
            }
        }

        /// <summary>
        /// The RDL file that is displayed; <see cref="SetSourceFileAsync"/> opens another.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Uri SourceFile
        {
            get { return _SourceFile; }
        }
        
        int _Load;                          // counts the calls of SetSourceFileAsync

        /// <summary>
        /// Opens a report. The document keeps the one it has until the new one has been read, passkey and all; when
        /// another is opened meanwhile, that one stays.
        /// </summary>
        public async Task SetSourceFileAsync(Uri file)
        {
            int load = ++_Load;
            string rdl = await GetRdlSourceAsync(file);
            if (load != _Load)
                return;

            _SourceFile = file;
            await this.rdlDesigner.SetRdlTextAsync(rdl);
        }

        private async Task<string> doPossibleDecryption(Uri file, String rdl)
        {

            if (Path.GetExtension(file.LocalPath).Equals(".encrypted"))
            {
                
                try
                {
                    StringEncryption enc = new StringEncryption(await Prompt.ShowDialogAsync("Please enter the passkey", "Passkey?"));
                    rdl = enc.Decrypt(rdl);
                }
                catch (Exception)
                {
                    await MessageBox.ShowAsync(this, Properties.Resources.MDIChild_doPossibleDecryption_Incorrect_passkey_entered_);
                }
            }

            return rdl;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string SourceRdl
        {
            get { return this.rdlDesigner.GetRdlText(); }
            set { this.rdlDesigner.SetRdlText(value); }
        }

        private async Task<string> GetRdlSourceAsync(Uri file)
        {
            StreamReader fs = null;
            string prog = null;
            try
            {
                fs = new StreamReader(file.LocalPath);
                prog = await fs.ReadToEndAsync();
            }
            finally
            {
                if (fs != null)
                    fs.Close();
            }

            prog = await doPossibleDecryption(file, prog);

            return prog;
        }

        /// <summary>
        /// Number of pages in the report.
        /// </summary>
        public int PageCount
        {
            get { return this.rdlDesigner.PageCount; }
        }

        /// <summary>
        /// Current page in view on report
        /// </summary>
        public int PageCurrent
        {
            get { return this.rdlDesigner.PageCurrent; }
        }

        /// <summary>
        /// Page height of the report.
        /// </summary>
        public float PageHeight
        {
            get { return this.rdlDesigner.PageHeight; }
        }
        /// <summary>
        /// Turns the Selection Tool on in report preview
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool SelectionTool
        {
            get
            {
                return this.rdlDesigner.SelectionTool;
            }
            set
            {
                this.rdlDesigner.SelectionTool = value;
            }
        }

        /// <summary>
        /// Page width of the report.
        /// </summary>
        public float PageWidth
        {
            get { return this.rdlDesigner.PageWidth; }
        }

        /// <summary>
        /// Zoom 
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public float Zoom
        {
            get { return this.rdlDesigner.Zoom; }
            set { this.rdlDesigner.Zoom = value; }
        }

        /// <summary>
        /// ZoomMode 
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ZoomEnum ZoomMode
        {
            get { return this.rdlDesigner.ZoomMode; }
            set { this.rdlDesigner.ZoomMode = value; }
        }

        /// <summary>
        /// Shows the print dialog for the report and prints it when the user chooses Print.
        /// </summary>
        /// <returns>True when the report was printed; false when the dialog was cancelled.</returns>
        public Task<bool> PrintWithDialog(Form owner) => rdlDesigner.PrintWithDialog(owner);

        public async Task SaveAs(string filename, OutputPresentationType type)
        {
            await rdlDesigner.SaveAs(filename, type);
        }

        /// <summary>
        /// Set once the user has answered the "save changes?" question for this report (including by the
        /// main window, which asks about every modified report at once), so closing does not ask again.
        /// </summary>
        internal bool CloseConfirmed { get; set; }

        bool _Closing;                      // CloseAsync is asking whether to save
        bool _IsClosed;

        /// <summary>
        /// Closes the report. One with unsaved changes first asks whether to save them, unless that
        /// was already answered (<see cref="CloseConfirmed"/>). Raises <see cref="Closed"/> when it closes.
        /// </summary>
        /// <returns>True when the report closed; false when the user cancelled and it stays open.</returns>
        public async Task<bool> CloseAsync()
        {
            if (_IsClosed)
                return true;
            if (_Closing)                   // already asking: that answer decides
                return false;

            _Closing = true;
            try
            {
                if (!CloseConfirmed && !await OkToCloseAsync())
                    return false;
            }
            finally
            {
                _Closing = false;
            }

            CloseConfirmed = true;
            _IsClosed = true;
            PickedFiles.Release(_SourceFile);
            if (Closed != null)
                Closed(this, EventArgs.Empty);
            return true;
        }

        /// <summary>
        /// True when the report can be closed: it is unmodified, or the user chose to save it (and it saved)
        /// or to discard the changes. False when the user cancelled.
        /// </summary>
        public async Task<bool> OkToCloseAsync()
        {
            if (!Modified)
                return true;

            DialogResult r = await AskToSaveChanges();
            if (r == DialogResult.Cancel)
                return false;
            if (r == DialogResult.Yes)
                return await FileSaveAsync();
            return true;
        }

        private Task<DialogResult> AskToSaveChanges()
        {
            return MessageBox.ShowAsync(this, String.Format(Strings.MDIChild_ShowH_WantSaveChanges,
                    _SourceFile == null ? Strings.MDIChild_ShowH_Untitled : Path.GetFileName(_SourceFile.LocalPath)),
                    ReportingBranding.Current.DesignerName ?? Strings.MDIChild_ShowH_fyiReportingDesigner,
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Exclamation, MessageBoxDefaultButton.Button3);
        }

        private void rdlDesigner_RdlChanged(object sender, System.EventArgs e)
        {
            AnnounceTitle(false);
        }

        private void rdlDesigner_HeightChanged(object sender, HeightEventArgs e)
        {
            if (OnHeightChanged != null)
                OnHeightChanged(this, e);
        }

        private void rdlDesigner_SelectionChanged(object sender, System.EventArgs e)
        {
            if (OnSelectionChanged != null)
                OnSelectionChanged(this, e);
        }

        private void rdlDesigner_DesignTabChanged(object sender, System.EventArgs e)
        {
            if (OnDesignTabChanged != null)
                OnDesignTabChanged(this, e);
        }

        private void rdlDesigner_ReportItemInserted(object sender, System.EventArgs e)
        {
            if (OnReportItemInserted != null)
                OnReportItemInserted(this, e);
        }

        private void rdlDesigner_InsertCancelled(object sender, System.EventArgs e)
        {
            if (OnInsertCancelled != null)
                OnInsertCancelled(this, e);
        }

        private void rdlDesigner_SelectionMoved(object sender, System.EventArgs e)
        {
            if (OnSelectionMoved != null)
                OnSelectionMoved(this, e);
        }

        private void rdlDesigner_OpenSubreport(object sender, SubReportEventArgs e)
        {
            if (OnOpenSubreport != null)
            {
                OnOpenSubreport(this, e);
            }
        }

        private async void rdlDesigner_SaveRequested(object sender, System.EventArgs e)
        {
            await FileSaveAsync();
        }



        // Tells whoever lists the report that what it is called has changed. The report changing, or
        // being saved, only counts when it changes DisplayTitle (the "*" comes or goes).
        private void AnnounceTitle(bool always)
        {
            string title = DisplayTitle;
            if (!always && title == _AnnouncedTitle)
                return;

            _AnnouncedTitle = title;
            if (TitleChanged != null)
                TitleChanged(this, EventArgs.Empty);
        }

        public Majorsilence.Reporting.RdlViewer.RdlViewer Viewer
        {
            get { return rdlDesigner.Viewer; }
        }

    }
}
