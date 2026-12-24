using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using Majorsilence.Forms.Drawing;
using System.Data;
using System.Linq;
using System.Text;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.Rdl;
using System.IO;
using System.Globalization;
using System.Xml;
using Majorsilence.Forms.Printing;
using System.Threading.Tasks;
using Majorsilence.Reporting.RdlDesign.Commands;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// The report designer as a control a host application puts on its own form: one report, with
    /// the designer window's ribbon (Home, Insert, Layout, Data, View), expression row and status
    /// bar, less what only a window of many reports has (the report tabs and "+", Recent Files,
    /// Options, Help).
    /// </summary>
    public partial class RdlUserControl : UserControl
    {
        private Rdl.NeedPassword _GetPassword;
        private bool bGotPassword = false;
        private string _DataSourceReferencePassword = null;
        public delegate void RdlChangeHandler(object sender, EventArgs e);

        private bool _ShowProperties = true;

        public event RdlDesign.RdlDesignerSavedFileEventHandler SavedFileEvent;

        /// <summary>
        /// Raised when the user changes the report. Loading a report (OpenFile, SourceFile, SourceRdl)
        /// does not raise it; check Modified to see whether there are unsaved changes.
        /// </summary>
        public event RdlChangeHandler RdlChanged;

        /// <summary>
        /// Raised by <see cref="ShowDataSourcesDialogAsync"/> before the built-in "Manage Data Sources" dialog
        /// opens (issue #469). A host that sets <see cref="DesignerCommandEventArgs.Handled"/> to <c>true</c>
        /// can show its own UI instead; the native dialog is skipped entirely. No subscribers means identical
        /// behavior to before this event existed.
        /// </summary>
        public event EventHandler<DesignerCommandEventArgs> DataSourcesPropertiesRequested;

        /// <summary>
        /// Raised by <see cref="ShowDataSetDialogAsync"/> before the built-in dataset-properties dialog opens
        /// (issue #469), naming the dataset involved. A host that sets
        /// <see cref="DesignerCommandEventArgs.Handled"/> to <c>true</c> can show its own UI instead; the
        /// native dialog, and the undo/XML bookkeeping around it, is skipped entirely. No subscribers means
        /// identical behavior to before this event existed.
        /// </summary>
        public event EventHandler<DesignerDataSetCommandEventArgs> DataSetPropertiesRequested;

        /// <summary>
        /// Gives this designer a theme of its own -- one of <see cref="DesignerTheme.BuiltInNames"/>
        /// (Modern Light, Modern Dark, Default, Light, Dark, Classic, Aero) or <see cref="DesignerTheme.Custom"/> with a CSS file -- leaving the rest of the host
        /// application on its theme. Creates the control's <see cref="Control.ThemeScope"/> when it has none.
        /// Never throws for a bad theme; see <see cref="DesignerTheme.Apply"/>.
        /// </summary>
        public DesignerThemeResult UseTheme(string theme, string cssPath = null)
            => Themed(DesignerTheme.ApplyTo(EnsureThemeScope(), theme, cssPath));

        /// <summary>As <see cref="UseTheme"/>, from CSS theme text (Majorsilence.Forms docs/theming.md, plus <c>--rdl-*</c> variables).</summary>
        public DesignerThemeResult UseThemeCss(string css)
            => Themed(DesignerTheme.ApplyCssTo(EnsureThemeScope(), css));

        private ThemeScope EnsureThemeScope() => ThemeScope ??= new ThemeScope();

        // The ribbon's pictures are drawn in the theme's text colour: a theme of the control's own
        // draws them again, as a change of the application's theme does (OnThemeChanged).
        private DesignerThemeResult Themed(DesignerThemeResult result)
        {
            ThemeChangedHere();
            Invalidate(true);
            return result;
        }

        private void ThemeChangedHere()
        {
            _chrome?.ApplyShellIcons();
            _chrome?.ApplyFieldColors();
        }

        protected override void OnThemeChanged(EventArgs e)
        {
            ThemeChangedHere();
            base.OnThemeChanged(e);
        }

        // In another parent the control may be under another theme and on another display.
        protected override void OnParentChanged(EventArgs e)
        {
            ThemeChangedHere();
            base.OnParentChanged(e);
        }

        /// <summary>Draws the ribbon's pictures for the display the control is shown on, which it knows once it is.</summary>
        protected override void OnLoad(EventArgs e)
        {
            _chrome?.ApplyShellIcons();
            base.OnLoad(e);
        }

        /// <summary>Draws the ribbon's pictures again for the display's new scale.</summary>
        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            _chrome?.ApplyShellIcons();
            base.OnDpiChangedAfterParent(e);
        }

        public RdlUserControl()
        {
            InitializeComponent();

            _chrome = new DesignerChrome(new ChromeHost(this), new DesignerChromeOptions { DocumentRowHeight = DocumentRowHeight }, components);
            RegisterCommands();
            BuildShell();

            _GetPassword = new Rdl.NeedPassword(this.GetPassword);

            rdlEditPreview1.OnSelectionChanged += (sender, e) => _chrome.SelectionChanged();
            rdlEditPreview1.OnReportItemInserted += (sender, e) => _chrome.ReportItemInserted();
            rdlEditPreview1.OnInsertCancelled += (sender, e) => _chrome.ReportItemInserted();
            rdlEditPreview1.OnOpenSubreport += OpenSubReportEvent;
            rdlEditPreview1.OnSelectionMoved += (sender, e) => _chrome.SelectionMoved();
            rdlEditPreview1.OnHeightChanged += _chrome.HeightChanged;
            rdlEditPreview1.OnDesignTabChanged += DesignTabChanged;
            rdlEditPreview1.OnRdlChanged += (sender, e) => RdlChanged?.Invoke(this, e);
            mainProperties.HidePropertiesClicked += delegate(object sender, EventArgs e)
            {
                ShowProperties(!_ShowProperties);
            };

            // The properties panel starts as wide as the designer window's (its Common view is laid
            // out for it) and keeps that width as the control is resized; the splitter still moves.
            splitContainer1.FixedPanel = FixedPanel.Panel2;
            splitContainer1.SplitterDistance = Math.Max(0, splitContainer1.Width - splitContainer1.SplitterWidth - PanelPalette.PanelWidth);

            DesignTabChanged(this, EventArgs.Empty);    // the ribbon shows the state the control starts in
        }


        /// <summary>
        /// Open a file programmatically when the designer is already open.
        /// </summary>
        /// <param name="filePath">The full path to the rdl report.</param>
        /// <example>
        /// An example of opening a designer form and loading one report.
        /// <code lang="cs">
        /// Majorsilence.Reporting.RdlDesign.RdlDesigner designer = new Majorsilence.Reporting.RdlDesign.RdlDesigner("myFyiChannel");
        /// designer.Show();
        /// designer.OpenFile(@"Path\to\a\report.rdl");
        /// </code>
        /// <code lang="vb">
        /// Dim designer As New Majorsilence.Reporting.RdlDesign.RdlDesigner("myFyiChannel")
        /// designer.Show() 
        /// designer.OpenFile("Path\to\a\report.rdl")
        /// </code>
        /// </example>
        /// <remarks>
        /// You can open as many reports as you want by calling this function. The only limitation is that
        /// the designer must already be running by having called the Show() function first.
        /// </remarks>
        public void OpenFile(string filePath)
        {
            this.OpenFile(new Uri(filePath));
        }
        public void OpenFile(Uri filePath)
        {
            if (LoadReport(filePath, null) is (var error, var caption))
                _ = MessageBox.ShowAsync(this, error, caption);
        }

        /// <summary>
        /// Opens a file as <see cref="OpenFile(Uri)"/> does, without blocking when it has to say that it could not:
        /// the one to use in a browser (WebAssembly).
        /// </summary>
        public Task OpenFileAsync(Uri filePath) => LoadReportAsync(filePath, null);

        public Majorsilence.Reporting.RdlViewer.RdlViewer Viewer
        {
            get { return rdlEditPreview1.Viewer; }
        }

        internal void ResetPassword()
        {
            bGotPassword = false;
            _DataSourceReferencePassword = null;
        }

        Uri _SourceFile;
        /// <summary>
        /// The RDL file that should be displayed.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Uri SourceFile
        {
            get { return _SourceFile; }
            set
            {
                string error = LoadSourceFile(value);
                if (error != null)
                    _ = MessageBox.ShowAsync(this, error, Strings.RdlEditPreview_Show_Report);
            }
        }

        // Shows a file's report. Returns what is wrong with its RDL, which is then shown as text, or null.
        private string LoadSourceFile(Uri file)
        {
            Uri previous = _SourceFile;
            _SourceFile = file;
            string error = LoadSourceRdl(GetRdlSource() ?? "");
            if (previous != file)
                PickedFiles.Release(previous);
            return error;
        }

        private string LoadSourceRdl(string rdl)
        {
            string error = rdlEditPreview1.LoadRdlText(rdl);
            ReportLoaded();
            return error;
        }

        private string GetRdlSource()
        {
            StreamReader fs = null;
            string prog = null;
            try
            {
   

                fs = new StreamReader(_SourceFile.LocalPath);
                prog = fs.ReadToEnd();
            }
            catch
            { }
            finally
            {
                if (fs != null)
                    fs.Close();
            }

            return prog;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string SourceRdl
        {
            get { return this.rdlEditPreview1.GetRdlText(); }
            set
            {
                this.rdlEditPreview1.SetRdlText(value);
                ReportLoaded();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string CurrentInsert
        {
            get { return rdlEditPreview1.CurrentInsert; }
            set
            {
                rdlEditPreview1.CurrentInsert = value;
            }
        }

        private IDesignerIconProvider _IconProvider;

        /// <summary>
        /// Lets a host application override individual icons of this designer -- its ribbon, File menu
        /// and the row above the ribbon -- keeping the built-in Lucide icons for any it doesn't
        /// override (issue #468). The names it is asked for are the designer window's: see
        /// <see cref="IDesignerIconProvider"/>. No provider (the default) means the built-in icons
        /// throughout; setting it to null again puts them back.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IDesignerIconProvider IconProvider
        {
            get { return _IconProvider; }
            set
            {
                _IconProvider = value;
                _chrome.ApplyIconProvider();
            }
        }

        /// <summary>The pass phrase for shared data source files, asking for it the first time; null when the user gave none.</summary>
        internal async Task<string> GetPasswordAsync()
        {
            if (bGotPassword)
                return _DataSourceReferencePassword;

            using (DataSourcePassword dlg = new DataSourcePassword())
            {
                DialogResult rc = await dlg.ShowDialogAsync(this);
                bGotPassword = true;
                if (rc == DialogResult.OK)
                    _DataSourceReferencePassword = dlg.PassPhrase;

                return _DataSourceReferencePassword;
            }
        }

        /// <summary>
        /// The pass phrase for shared data source files, for the report engine: it asks for one in the middle of reading a
        /// report and cannot wait for it, so this blocks. The designer itself uses <see cref="GetPasswordAsync"/>.
        /// </summary>
        private string GetPassword()
        {
            if (bGotPassword)
            {
                return _DataSourceReferencePassword;
            }

            using (DataSourcePassword dlg = new DataSourcePassword())
            {
#pragma warning disable MFB001 // the engine has no way to wait for the answer
                DialogResult rc = dlg.ShowDialog();
#pragma warning restore MFB001
                bGotPassword = true;
                if (rc == DialogResult.OK)
                {
                    _DataSourceReferencePassword = dlg.PassPhrase;
                }

                return _DataSourceReferencePassword;
            }
        }

        internal Rdl.NeedPassword SharedDatasetPassword
        {
            get { return _GetPassword; }
        }

        /// <summary>
        /// Parameters preset in every report created with the New Report wizard.
        /// </summary>
        public List<DefaultReportParameter> NewReportParameters { get; } = new List<DefaultReportParameter>();

        /// <summary>
        /// Optional connection preset in the New Report wizard.
        /// </summary>
        public string NewReportConnectionString { get; set; }
        public bool NewReportHideConnectionTab { get; set; }
        public DialogDatabase.ConnectionType NewReportConnectionType { get; set; } = DialogDatabase.ConnectionType.MSSQL;

        /// <summary>
        /// Saves the report in the host's own place, such as a database or a web server, in place of a file: File, Save and
        /// <see cref="FileSaveAsync"/> give it the RDL. It returns true once the report is saved, false when the user gave up;
        /// the message of an exception is shown to the user. Save As still writes a file.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<string, Task<bool>> SaveReportHandler { get; set; }

        private async Task<bool> SaveWithHostAsync()
        {
            string rdl = GetRdlText();
            try
            {
                if (!await SaveReportHandler(rdl))
                    return false;
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(this, ex.Message);
                return false;
            }
            if (GetRdlText() == rdl)        // else the user went on editing while it was saved
                Modified = false;
            return true;
        }

        // File, New: the New Report wizard, with the connection and parameters the host preset.
        private async Task NewReportAsync()
        {
            using (DialogDatabase dlgDB = new DialogDatabase(this))
            {
                dlgDB.StartPosition = FormStartPosition.CenterParent;
                if (!string.IsNullOrEmpty(NewReportConnectionString))
                    dlgDB.SetConnection(NewReportConnectionString, NewReportHideConnectionTab, NewReportConnectionType);
                dlgDB.SetParameters(NewReportParameters);
                dlgDB.FormBorderStyle = FormBorderStyle.SizableToolWindow;

                // show modally
                await dlgDB.ShowDialogAsync(this);
                if (dlgDB.DialogResult == DialogResult.Cancel)
                    return;
                string rdl = dlgDB.ResultReport;

                // Load the report the wizard generated
                ShowReportItemOutline = false;
                await LoadReportAsync(null, rdl);
            }
        }

        /// <summary>
        /// Saves the report where it came from, asking for a file name first when it came from no file. Blocks while
        /// it asks, which a browser (WebAssembly) does not allow: use <see cref="FileSaveAsync"/> there.
        /// </summary>
        /// <returns>True when it was saved.</returns>
        [Obsolete("Blocks the calling thread. Use FileSaveAsync().")]
#pragma warning disable MFB001 // blocks, as its remarks say: not for a browser
        public bool FileSave()
        {
            if (!HasFileToSaveTo)
                return FileSaveAs();

            Exception error = WriteReport(SourceFile, GetRdlText());
            if (error != null)
                MessageBox.Show(this, error.Message + "\r\n" + error.StackTrace);
            else
                Modified = false;
            return error == null;
        }
#pragma warning restore MFB001

        /// <summary>Saves the report where it came from, asking for a file name first when it came from no file.</summary>
        /// <returns>True when it was saved.</returns>
        public async Task<bool> FileSaveAsync()
        {
            if (SaveReportHandler != null)
                return await SaveWithHostAsync();

            if (!HasFileToSaveTo)
                return await FileSaveAsAsync();

            Exception error = WriteReport(SourceFile, GetRdlText());
            if (error != null)
                await MessageBox.ShowAsync(this, error.Message + "\r\n" + error.StackTrace);
            else
                Modified = false;
            return error == null;
        }

        private bool HasFileToSaveTo => SourceFile != null && SourceFile.LocalPath != "" && !PickedFiles.IsCopy(SourceFile);

        // Writes a report to a file. Returns why it could not, or null.
        private static Exception WriteReport(Uri file, string rdl)
        {
            try
            {
                using (var writer = new StreamWriter(file.LocalPath))
                    writer.Write(rdl);
            }
            catch (Exception ex)
            {
                return ex;
            }
            return null;
        }

        public string GetRdlText()
        {
            return this.rdlEditPreview1.GetRdlText();
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Modified
        {
            get { return rdlEditPreview1.Modified; }
            set
            {
                rdlEditPreview1.Modified = value;
                SetTitle();
            }
        }

        private void SetTitle()
        {
            string title = this.Text;
            if (title.Length < 1)
                return;
            char m = title[title.Length - 1];
            if (this.Modified)
            {
                if (m != '*')
                    title = title + "*";
            }
            else if (m == '*')
                title = title.Substring(0, title.Length - 1);

            if (title != this.Text)
                this.Text = title;
            return;
        }


        // Loads a report into the control, from its file or from RDL text. Returns what to tell the user when it
        // could not be, or could only be shown as text; or null.
        private (string Error, string Caption)? LoadReport(Uri file, string rdl)
        {
            try
            {
                string invalid;
                Viewer.GetDataSourceReferencePassword = _GetPassword;
                if (file != null)
                {
                    Viewer.Folder = Path.GetDirectoryName(file.LocalPath);
                    invalid = LoadSourceFile(file);
                    Text = Path.GetFileName(file.LocalPath);
                    Viewer.Folder = Path.GetDirectoryName(file.LocalPath);
                    Viewer.ReportName = Path.GetFileNameWithoutExtension(file.LocalPath);
                }
                else
                {
                    PickedFiles.Release(_SourceFile);
                    _SourceFile = null;     // or Save would write the new report over the one that was open
                    invalid = LoadSourceRdl(rdl);
                    Viewer.ReportName = Text = Strings.RdlDesigner_CreateMDIChild_Untitled;
                }

                ShowEditLines(true);
                ShowPreviewWaitDialog(true);
                return invalid == null ? null : (invalid, Strings.RdlEditPreview_Show_Report);
            }
            catch (Exception ex)
            {
                return (ex.Message, "");
            }
        }

        private async Task LoadReportAsync(Uri file, string rdl)
        {
            if (LoadReport(file, rdl) is (var error, var caption))
                await MessageBox.ShowAsync(this, error, caption);
        }

        public void ShowEditLines(bool bShow)
        {
            rdlEditPreview1.ShowEditLines(bShow);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool ShowReportItemOutline
        {
            get { return rdlEditPreview1.ShowReportItemOutline; }
            set { rdlEditPreview1.ShowReportItemOutline = value; }
        }

        internal void ShowPreviewWaitDialog(bool bShow)
        {
            rdlEditPreview1.ShowPreviewWaitDialog(bShow);
        }


        /// <summary>
        /// Zoom 
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public float Zoom
        {
            get { return rdlEditPreview1.Zoom; }
            set { rdlEditPreview1.Zoom = value; }
        }

        /// <summary>
        /// ZoomMode 
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ZoomEnum ZoomMode
        {
            get { return rdlEditPreview1.ZoomMode; }
            set { rdlEditPreview1.ZoomMode = value; }
        }

        private async void OpenSubReportEvent(object sender, SubReportEventArgs e)
        {
  
            Uri file = new Uri(this.Viewer.Folder);
            if (e.SubReportName[0] == Path.DirectorySeparatorChar)
            {
                file = new Uri(file.LocalPath + e.SubReportName);
            }
            else
            {
                file = new Uri(file.LocalPath + Path.DirectorySeparatorChar + e.SubReportName + ".rdl");
            }

            ShowReportItemOutline = false;
            await LoadReportAsync(file, null);
        }

        // The report shows another view: the properties panel shows the selection in Design only,
        // and the ribbon shell follows the view as the designer window's does.
        private void DesignTabChanged(object sender, EventArgs e)
        {
            ShowProperties(_ShowProperties);
            _chrome.DesignTabChanged();
        }

        internal void ShowProperties(bool bShow)
        {
            _ShowProperties = bShow;
            // the selection on the design surface, or nothing outside Design or with no report loaded
            _chrome.SetProperties();

            // View, Properties shows the panel again once it is hidden
            mainProperties.Visible = splitContainer1.Panel2.Visible = _ShowProperties;
            splitContainer1.Panel2Collapsed = !_ShowProperties;
            if (_ShowProperties)
                splitContainer1.Panel2.Show();
            else
                splitContainer1.Panel2.Hide();

            _chrome?.SyncCommandChecks();
        }

        public void ApplyStyleToSelected(string name, string v)
        {

            rdlEditPreview1.ApplyStyleToSelected(name, v);
        }

        /// <summary>
        /// Turns the Selection Tool on in report preview
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool SelectionTool
        {
            get
            {
                return rdlEditPreview1.SelectionTool;
            }
            set
            {
                rdlEditPreview1.SelectionTool = value;
            }
        }

        /// <summary>
        /// The file extension an export is saved with; Word is a .docx document
        /// </summary>
        private static string ExportExtension(Rdl.OutputPresentationType type)
        {
            return type == OutputPresentationType.Word ? "docx" : type.ToString().ToLower();
        }

        public async Task<bool> ExportAsync(Rdl.OutputPresentationType type)
        {
            SaveFileDialog sfd = new SaveFileDialog();
			sfd.Title = string.Format(Strings.MDIChild_Export_ExportTitleFormat, type.ToString().ToUpper());
			switch (type)
            {
				case OutputPresentationType.CSV:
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
                try { await PickedFiles.SaveAsync(sfd, path => SaveAsAsync(path, type), stream => rdlEditPreview1.SaveAs(stream, type)); }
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

        public async Task SaveAsAsync(string filename, OutputPresentationType type)
        {
            await rdlEditPreview1.SaveAs(filename, type);
        }

        public int PageCount
        {
            get { return rdlEditPreview1.PageCount; }
        }


        /// <summary>
        /// Page height of the report.
        /// </summary>
        public float PageHeight
        {
            get { return rdlEditPreview1.PageHeight; }
        }


        /// <summary>
        /// Page width of the report.
        /// </summary>
        public float PageWidth
        {
            get { return rdlEditPreview1.PageWidth; }
        }

        /// <summary>
        /// Current page in view on report
        /// </summary>
        public int PageCurrent
        {
            get { return rdlEditPreview1.PageCurrent; }
        }

        /// <summary>
        /// Shows the print dialog for the report and prints it when the user chooses Print.
        /// </summary>
        /// <returns>True when the report was printed; false when the dialog was cancelled.</returns>
        public Task<bool> PrintWithDialog() => rdlEditPreview1.PrintWithDialog(FindForm());


        // File, Open: the report the user chooses takes the place of the one in the control.
        private async Task OpenReportWithDialogAsync()
        {
            OpenFileDialog ofd = new OpenFileDialog();

            try
            {
                ofd.InitialDirectory = Path.GetDirectoryName(SourceFile.LocalPath);
            }
            catch
            {
            }

            ofd.DefaultExt = "rdl";
            ofd.Filter = Strings.RdlUserControl_openToolStripButton1_Click_ReportFilesFilter;
            ofd.FilterIndex = 1;
            ofd.CheckFileExists = true;
            ofd.Multiselect = true;
            try
            {
                if (await ofd.ShowDialogAsync(this) == DialogResult.OK)
                    await LoadReportAsync(new Uri((await PickedFiles.LocalPathsAsync(ofd))[0]), null);
            }
            finally
            {
                ofd.Dispose();
            }
        }

        /// <summary>
        /// Saves the report under a name the user chooses. Blocks while it asks, which a browser (WebAssembly) does not
        /// allow: use <see cref="FileSaveAsAsync"/> there.
        /// </summary>
        /// <returns>True when it was saved.</returns>
        [Obsolete("Blocks the calling thread. Use FileSaveAsAsync().")]
#pragma warning disable MFB001 // blocks, as its remarks say: not for a browser
        public bool FileSaveAs()
        {
            using SaveFileDialog sfd = SaveDialog();
            if (sfd.ShowDialog(this) != DialogResult.OK)
                return false;

            var file = new Uri(sfd.FileName);
            Exception error = WriteReport(file, GetRdlText());
            if (error != null)
            {
                MessageBox.Show(this, error.Message + "\r\n" + error.StackTrace);
                return false;
            }
            Modified = false;
            SavedAs(file, sfd.FileName);
            return true;
        }
#pragma warning restore MFB001

        /// <summary>Saves the report under a name the user chooses.</summary>
        /// <returns>True when it was saved.</returns>
        public async Task<bool> FileSaveAsAsync()
        {
            using SaveFileDialog sfd = SaveDialog();
            if (await sfd.ShowDialogAsync(this) != DialogResult.OK)
                return false;

            bool hasPath = Path.IsPathRooted(sfd.FileName);
            var file = new Uri(hasPath ? sfd.FileName : PickedFiles.NewCopyPath(sfd.FileName));
            string rdl = GetRdlText();
            Exception error = WriteReport(file, rdl);
            if (error == null && !hasPath)
            {
                try
                {
                    await using FileStream copy = File.OpenRead(file.LocalPath);
                    await using Stream target = await sfd.OpenFileAsync();
                    await copy.CopyToAsync(target);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            }
            if (error != null)
            {
                PickedFiles.Release(file);
                await MessageBox.ShowAsync(this, error.Message + "\r\n" + error.StackTrace);
                return false;
            }
            if (GetRdlText() == rdl)        // not changed while the file chosen was being written
                Modified = false;
            SavedAs(file, sfd.FileName);
            return true;
        }

        private SaveFileDialog SaveDialog()
        {
            Uri file = SourceFile;
            return new SaveFileDialog
            {
                Filter = Strings.MDIChild_FileSaveAs_RDLFilter,
                FilterIndex = 1,
                FileName = file == null ? PickedFiles.NameForNew("rdl") : PickedFiles.IsCopy(file) ? Path.GetFileName(file.LocalPath) : file.LocalPath,
            };
        }

        private void SavedAs(Uri file, string title)
        {
            Text = title;
            Uri previous = _SourceFile;
            _SourceFile = file;
            if (previous != file)
                PickedFiles.Release(previous);
        }

        /// <summary>
        /// Opens the built-in "Manage Data Sources" dialog for the loaded report (issue #469/#470). Unlike
        /// the stand-alone <c>RdlDesigner</c> shell, <see cref="RdlUserControl"/> has no menu or toolbar
        /// button of its own for this -- a host wires its own UI to call this method.
        /// Raises <see cref="DataSourcesPropertiesRequested"/> first; if the host sets
        /// <c>Handled = true</c> there, the native dialog is skipped.
        /// </summary>
        public Task ShowDataSourcesDialogAsync() => ShowDataSourcesDialog(dialog => dialog.ShowDialogAsync(this));

        /// <summary>
        /// Does what <see cref="ShowDataSourcesDialogAsync"/> does, but blocks while the dialog is up, which a browser
        /// (WebAssembly) does not allow.
        /// </summary>
        [Obsolete("Blocks the calling thread. Use ShowDataSourcesDialogAsync().")]
#pragma warning disable MFB001, MFB002 // blocks, as its remarks say: not for a browser
        public void ShowDataSourcesDialog() => ShowDataSourcesDialog(ShowBlocking).GetAwaiter().GetResult();
#pragma warning restore MFB001, MFB002

        // For the members that block: the dialog has been answered when this returns, so nothing is left to wait for.
#pragma warning disable MFB001, MFB002 // blocks, as its remarks say: not for a browser
        private Task<DialogResult> ShowBlocking(Form dialog) => Task.FromResult(dialog.ShowDialog(this));
#pragma warning restore MFB001, MFB002

        private async Task ShowDataSourcesDialog(Func<Form, Task<DialogResult>> show)
        {
            var cmdArgs = new DesignerCommandEventArgs();
            DataSourcesPropertiesRequested?.Invoke(this, cmdArgs);
            if (cmdArgs.Handled)
                return;

            rdlEditPreview1.StartUndoGroup(Strings.RdlDesigner_Undo_DataSourcesDialog);
            using (DialogDataSources dlgDS = new DialogDataSources(SourceFile, rdlEditPreview1.DrawCtl))
            {
                dlgDS.StartPosition = FormStartPosition.CenterParent;
                DialogResult dr = await show(dlgDS);
                rdlEditPreview1.EndUndoGroup(dr == DialogResult.OK);
                if (dr == DialogResult.OK)
                    Modified = true;
            }
        }

        /// <summary>
        /// The names of every DataSet currently defined on the loaded report, in document order -- lets a
        /// host build its own "manage dataset" menu/list to call <see cref="ShowDataSetDialogAsync"/> with
        /// (mirroring what <c>RdlDesigner</c>'s own Data &gt; Datasets submenu lists).
        /// </summary>
        public string[] GetDataSetNames()
        {
            DesignXmlDraw draw = rdlEditPreview1.DrawCtl;
            if (draw == null || rdlEditPreview1.ReportDocument == null)
                return Array.Empty<string>();

            XmlNode rNode = draw.GetReportNode();
            XmlNode dsNode = draw.GetNamedChildNode(rNode, "DataSets");
            if (dsNode == null)
                return Array.Empty<string>();

            List<string> names = new List<string>();
            foreach (XmlNode dNode in dsNode)
            {
                if (dNode.Name != "DataSet")
                    continue;
                XmlAttribute nAttr = dNode.Attributes["Name"];
                if (nAttr == null)
                    continue;
                names.Add(nAttr.Value);
            }
            return names.ToArray();
        }

        /// <summary>
        /// Opens the built-in dataset-properties dialog for the loaded report (issue #469/#470), the same
        /// dialog <c>RdlDesigner</c>'s Data &gt; Datasets submenu opens. Pass the name of an existing
        /// DataSet (see <see cref="GetDataSetNames"/>) to edit it, or <c>null</c>/empty to create a new one.
        /// Raises <see cref="DataSetPropertiesRequested"/> first, naming the dataset involved; if the host
        /// sets <c>Handled = true</c> there, the native dialog (and the undo/XML bookkeeping around it) is
        /// skipped entirely.
        /// </summary>
        public Task ShowDataSetDialogAsync(string dataSetName = null) => ShowDataSetDialog(dataSetName, dialog => dialog.ShowDialogAsync(this));

        /// <summary>
        /// Does what <see cref="ShowDataSetDialogAsync"/> does, but blocks while the dialog is up, which a browser
        /// (WebAssembly) does not allow.
        /// </summary>
        [Obsolete("Blocks the calling thread. Use ShowDataSetDialogAsync().")]
#pragma warning disable MFB001, MFB002 // blocks, as its remarks say: not for a browser
        public void ShowDataSetDialog(string dataSetName = null) => ShowDataSetDialog(dataSetName, ShowBlocking).GetAwaiter().GetResult();
#pragma warning restore MFB001, MFB002

        private async Task ShowDataSetDialog(string dataSetName, Func<Form, Task<DialogResult>> show)
        {
            DesignXmlDraw draw = rdlEditPreview1.DrawCtl;
            if (draw == null || rdlEditPreview1.ReportDocument == null)
                return;

            string label = string.IsNullOrEmpty(dataSetName) ? Strings.RdlDesigner_menuData_Popup_New : dataSetName;

            var cmdArgs = new DesignerDataSetCommandEventArgs(label);
            DataSetPropertiesRequested?.Invoke(this, cmdArgs);
            if (cmdArgs.Handled)
                return;

            rdlEditPreview1.StartUndoGroup(Strings.RdlDesigner_Undo_DataSetDialog);

            List<XmlNode> ds = new List<XmlNode>();
            XmlNode rNode = draw.GetReportNode();
            XmlNode dsNode = draw.GetCreateNamedChildNode(rNode, "DataSets");
            XmlNode dataset = null;

            // find the requested dataset: its name equals the label passed in
            int dsCount = 0;        // count of the datasets
            string onlyOneDsname = null;
            foreach (XmlNode dNode in dsNode)
            {
                if (dNode.Name != "DataSet")
                    continue;
                XmlAttribute nAttr = dNode.Attributes["Name"];
                if (nAttr == null)  // shouldn't really happen
                    continue;
                if (dsCount == 0)
                    onlyOneDsname = nAttr.Value;        // we keep track of 1st name;

                dsCount++;
                if (nAttr.Value == label)
                    dataset = dNode;
            }

            bool bNew = false;
            if (dataset == null)    // no match -- this must be a new dataset
            {
                dataset = draw.CreateElement(dsNode, "DataSet", null);  // create empty node
                bNew = true;
            }
            ds.Add(dataset);

            using (PropertyDialog pd = new PropertyDialog(draw, ds, PropertyTypeEnum.DataSets))
            {
                DialogResult dr = await show(pd);
                if (pd.Changed || dr == DialogResult.OK)
                {
                    if (dsCount == 1)
                    // if we used to just have one DataSet we may need to fix up DataRegions
                    //	that were defaulting to that name
                    {
                        dsCount = 0;
                        bool bUseName = false;
                        foreach (XmlNode dNode in dsNode)
                        {
                            if (dNode.Name != "DataSet")
                                continue;
                            XmlAttribute nAttr = dNode.Attributes["Name"];
                            if (nAttr == null)  // shouldn't really happen
                                continue;

                            dsCount++;
                            if (onlyOneDsname == nAttr.Value)
                                bUseName = true;
                        }
                        if (bUseName && dsCount > 1)
                        {
                            foreach (XmlNode drNode in draw.ReportNames.ReportItems)
                            {
                                switch (drNode.Name)
                                {
                                    // If a DataRegion doesn't have a dataset name specified use previous one
                                    case "Table":
                                    case "List":
                                    case "Matrix":
                                    case "Chart":
                                        XmlNode aNode = draw.GetNamedChildNode(drNode, "DataSetName");
                                        if (aNode == null)
                                            draw.CreateElement(drNode, "DataSetName", onlyOneDsname);
                                        break;
                                    default:
                                        break;
                                }
                            }
                        }
                    }
                    Modified = true;
                }
                else if (bNew)  // if canceled and new DataSet get rid of temp node
                {
                    dsNode.RemoveChild(dataset);
                }
                if (pd.Delete)  // user must have hit a delete button for this to get set
                    dsNode.RemoveChild(dataset);

                if (!dsNode.HasChildNodes)      // If no dataset exists we remove DataSets
                    draw.RemoveElement(rNode, "DataSets");

                rdlEditPreview1.EndUndoGroup(pd.Changed || dr == DialogResult.OK);
            }
        }

        // File, Save: saved where it came from (Save As, when it came from no file), and the host told.
        private async Task SaveReportAsync()
        {
            if (!await FileSaveAsync())
                return;
            if (SaveReportHandler != null)
            {   // no file to tell of, and what was edited meanwhile can still be undone
                if (rdlEditPreview1.CanEdit && !Modified)
                    rdlEditPreview1.ClearUndo();
                return;
            }

            this.SavedFileEvent?.Invoke(this, new RdlDesignerSavedFileEvent(SourceFile));

            if (rdlEditPreview1.CanEdit)
                rdlEditPreview1.ClearUndo();
        }

        // File, Save As: as Save, under the name the user chooses.
        private async Task SaveReportAsAsync()
        {
            if (!await FileSaveAsAsync())
                return;

            this.SavedFileEvent?.Invoke(this, new RdlDesignerSavedFileEvent(SourceFile));

            if (rdlEditPreview1.CanEdit)
                rdlEditPreview1.ClearUndo();
        }

        private bool isPrinting = false;
        // File, Print: one report at a time.
        private async Task PrintReportAsync()
        {

            if (isPrinting == true)			// already printing
            {
                await MessageBox.ShowAsync(this, Strings.RdlUserControl_Show_PrintOneFile, Strings.RdlUserControl_Show_RDLDesign);
                return;
            }

            isPrinting = true;
            try
            {
                await PrintWithDialog();
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(this, Strings.RdlUserControl_Show_PrintError + ex.Message, Strings.RdlUserControl_Show_RDLDesign);
            }
            finally
            {
                isPrinting = false;
            }
        }

    }
}
