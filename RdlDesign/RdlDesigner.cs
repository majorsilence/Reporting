using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.WinformUtils;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Majorsilence.Forms;
using System.Xml;
using System.Threading.Tasks;
using System.ComponentModel;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign
{
	/// <summary>
	/// RdlDesigner is used for building and previewing RDL based reports.
	/// </summary>
	/// <example>
	/// The designer can be used from other applications by adding a reference to
	/// RdelDesigner.exe to your projects.
	/// <code lang="cs>
	/// Majorsilence.Reporting.RdlDesign.RdlDesigner designer = new Majorsilence.Reporting.RdlDesign.RdlDesigner("myFyiChannel", true);
	/// </code>
	/// <code lang="vb">
	/// Dim designer As New Majorsilence.Reporting.RdlDesign.RdlDesigner("myFyiChannel", true)
	/// designer.Show() 
	/// </code>
	/// </example>
	public partial class RdlDesigner : IMessageFilter, IDesignerHost
	{
		// The version should match what is set in program.cs

		// a property, not a static field: ReportingBranding.SettingsFolderName may be set after this type loads
		static string optFileName => Path.Combine(Majorsilence.Reporting.Rdl.Utility.Paths.MajorsilenceRoamingFolder(), "designerstate.xml");
		// (replaced by the saved list as the window loads; never null, so a report can be opened before then)
		SortedList<DateTime, string> _RecentFiles = new SortedList<DateTime, string>();
		List<Uri> _CurrentFiles = null;     // temporary variable for current files
		List<Uri> _TempReportFiles = null;      // temporary files created for report browsing
		int _RecentFilesMax = 5;            // # of items in recent files
		Process _ServerProcess = null;      // process for the RdlDesktop.exe --
		private Rdl.NeedPassword _GetPassword;
		private string _DataSourceReferencePassword = null;
		private bool bGotPassword = false;
		private static string DefaultHelpUrl => ReportingBranding.Current.EffectiveHelpUrl;
		private static string DefaultSupportUrl => ReportingBranding.Current.EffectiveSupportUrl;
		private string _HelpUrl;
		private string _SupportUrl;
		static private string[] _MapSubtypes = new string[] { "usa_map" };

		private bool _ShowPreviewWaitDialog = true;
		private bool _ShowEditLines = true;
		private bool _ShowReportItemOutline = false;
		private bool _ShowProperties = true;

		private NewLineChar _XmlNewLine = NewLineChar.Windows;
		private bool _PropertiesAutoHide = true;
		private readonly string TEMPRDL = "_tempfile_.rdl";
		private int TEMPRDL_INC = 0;


		static string _MeasureUnits;

		/// <summary>
		/// Raised before the built-in "Manage Data Sources" dialog opens (issue #469). A host that sets
		/// <see cref="DesignerCommandEventArgs.Handled"/> to <c>true</c> can show its own UI instead; the
		/// native dialog is skipped entirely. No subscribers means identical behavior to before this
		/// event existed.
		/// </summary>
		public event EventHandler<DesignerCommandEventArgs> DataSourcesPropertiesRequested;

		/// <summary>
		/// Raised before the built-in dataset-properties dialog opens (issue #469), naming the dataset
		/// involved. A host that sets <see cref="DesignerCommandEventArgs.Handled"/> to <c>true</c> can
		/// show its own UI instead; the native dialog, and the undo/XML bookkeeping around it, is
		/// skipped entirely. No subscribers means identical behavior to before this event existed.
		/// </summary>
		public event EventHandler<DesignerDataSetCommandEventArgs> DataSetPropertiesRequested;

		private IDesignerIconProvider _IconProvider;

		/// <summary>
		/// Lets a host application override individual icons of the designer window -- its ribbon, File
		/// menu and document row -- keeping the built-in Lucide icons for any it doesn't
		/// override (issue #468). See <see cref="IDesignerIconProvider"/> for the names it is asked for.
		/// No provider (the default) means the built-in icons throughout; setting it to null again puts
		/// them back.
		/// </summary>
		/// <remarks>
		/// A host's icon is shown as it is given: it is not recoloured for the theme, and is drawn in
		/// the item's 16 or 32 logical pixel square (a document row button shows it at its own size).
		/// </remarks>
		public IDesignerIconProvider IconProvider
		{
			get { return _IconProvider; }
			set
			{
				_IconProvider = value;
				ApplyIconProvider();
			}
		}

		private RdlDesigner()
		{
		}

		// The open reports in the order of their tabs, and the one of them that is showing. Only the
		// active one is visible in documentPanel; ActivateDocument is the one place that changes it.
		private readonly List<DesignerDocument> _documents = new List<DesignerDocument>();
		private DesignerDocument _activeDocument;
		private bool _syncingTabs;          // the tab row is being brought in line with the documents
		private string _captionDocument = "";   // what the window caption says about the active report

		/// <summary>
		/// The report the user is working on, null when none is open. Everything in the shell that
		/// acts on "the current report" asks here.
		/// </summary>
		internal DesignerDocument ActiveDocument => _activeDocument;

		/// <summary>Every open report, in the order of their tabs.</summary>
		// (a copy: closing a report takes it out of the list, and callers close as they go through it)
		internal IReadOnlyList<DesignerDocument> Documents => _documents.ToArray();

		DesignerDocument IDesignerHost.ActiveDocument => ActiveDocument;
		IReadOnlyList<DesignerDocument> IDesignerHost.Documents => Documents;
		IWin32Window IDesignerHost.DialogOwner => this;
		Task<string> IDesignerHost.GetPasswordAsync() => GetPasswordAsync();
		void IDesignerHost.ResetPassword() => ResetPassword();
		void IDesignerHost.ShowProperties(bool show) => ShowProperties(show);

		/// <summary>
		/// To retrieve / pass MeasureUnits parameter (see config file)
		/// </summary>
		public static string MeasureUnits
		{
			get { return _MeasureUnits; }
			set { _MeasureUnits = value; }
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
		public async Task OpenFileAsync(string filePath)
		{
			await this.OpenFileAsync(new Uri(filePath));
		}
		public async Task OpenFileAsync(Uri filePath)
		{
			await OpenDocumentAsync(filePath, null, false);
			RecentFilesMenu();
		}

		/// <summary>
		/// Open a file programmatically when the designer is already open.
		/// </summary>
		/// <param name="filePath"></param>
		/// <param name="connectionString">The connection string that will be used</param>
		public async Task OpenFileAsync(string filePath, string connectionString)
		{
			await OpenFileAsync(new Uri(filePath), connectionString);
		}
		public async Task OpenFileAsync(Uri filePath, string connectionString)
		{
			XmlDocument xmlDoc = new XmlDocument();
            string xml = await File.ReadAllTextAsync(filePath.AbsolutePath);
			xmlDoc.LoadXml(xml);

			foreach (XmlNode node in xmlDoc.GetElementsByTagName("ConnectString"))
			{
				node.InnerText = connectionString;
			}

			xmlDoc.Save(filePath.AbsolutePath);

			await OpenDocumentAsync(filePath, null, false);
			RecentFilesMenu();
		}

		// TODO: Event raise on file save (with path and name to saved file)
		// Properties to control which controls in the menu and toolbar are available.

		public event RdlDesign.RdlDesignerSavedFileEventHandler SavedFileEvent;

        private bool _openPreviousSession;
		/// <summary>
		/// Designer constructor.
		/// </summary>
		/// <param name="IpcChannelPortName">The IPC channel that the designer will use.</param>
		/// <param name="openPreviousSession">True or False open the previous reports that were open in the designer.</param>
		public RdlDesigner(string IpcChannelPortName, bool openPreviousSession)
		{
            InitializeComponent();
            CreateChrome();
            RegisterCommands();
            BuildShell();
            _openPreviousSession = openPreviousSession;
            ApplyBranding();
        }

        // The pictures are drawn in the theme's text colour, so a new theme draws them again.
        protected override void OnThemeChanged(EventArgs e)
        {
            ApplyShellIcons();
            ApplyFieldColors();
            base.OnThemeChanged(e);
        }

        // The pictures are bitmaps of the display's pixels: a new display scale draws them again.
        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            ApplyShellIcons();
            PlaceNewReportButton();     // the tabs' text has another width in the display's pixels
        }

        // The window knows the scale of the display it is on once it is shown; it was built before.
        protected override void OnLoad(EventArgs e)
        {
            ApplyShellIcons();
            base.OnLoad(e);
        }

        // White-labelling: what ReportingBranding.Current overrides; unset values keep the built-in text.
        private void ApplyBranding()
        {
            var branding = ReportingBranding.Current;
            if (!string.IsNullOrWhiteSpace(branding.DesignerName))
                Text = branding.DesignerName;
            if (branding.Icon != null)
                Icon = branding.Icon;
            if (_chrome.AboutMenuItem != null)
                _chrome.AboutMenuItem.Visible = branding.ShowAboutBox;
        }
        
        private async void RdlDesigner_Load(object sender, EventArgs e)
        {
            this.ShowWaiter();
            KeyPreview = true;
            await GetStartupStateAsync();

            // Initialize the recent file menu
            RecentFilesMenu();
            SyncCommandChecks();

            this.FormClosing += this.RdlDesigner_Closing;
            _GetPassword = new Rdl.NeedPassword(this.GetPassword);

            // the custom report items of the engine's configuration, under Insert
            BuildCustomItemsInsertMenu();

            // open up the current files if any
            if (_CurrentFiles != null && _openPreviousSession == true)
            {
                foreach (Uri file in _CurrentFiles)
                {
                    await OpenDocumentAsync(file, null, false);
                }
                _CurrentFiles = null;       // don't need this any longer
            }

            DesignTabChanged(this, new EventArgs());        // has the ribbon show the state the window starts in
            this.HideWaiter();
        }

        /// <summary>
        /// Handles mousewheel processing when window under mousewheel doesn't have focus
        /// </summary>
        /// <param name="m"></param>
        /// <returns></returns>
        // Raw Win32 message-loop plumbing (user32.dll WindowFromPoint/SendMessage P/Invoke,
        // WM_MOUSEWHEEL constant matching) -- fundamentally Windows-only and would fail at
        // runtime on Linux/macOS even if it compiled. Not needed under Majorsilence.Forms, which
        // routes wheel events to the control under the pointer anyway, so the filter is not even
        // registered: Application would keep the window alive for it. Kept for the API's sake.
        public bool PreFilterMessage(ref Message m)
        {
            return false;
        }

		private DockStyle GetPropertiesDockStyle(string l)
		{
			DockStyle ds;
			try
			{
				ds = (DockStyle)Enum.Parse(typeof(DockStyle), l, true);
			}
			catch
			{
				ds = DockStyle.Right;
			}

			return ds;
		}

		/// <summary>
		/// Handles right mouse button processing on current tab
		/// </summary>
		/// <param name="sender"></param>
		/// <param name="e"></param>
		void mainTC_MouseClick(object sender, MouseEventArgs e)
		{
			TabControl tc = sender as TabControl;
			if (tc == null)
				return;

			if (e.Button != MouseButtons.Right)
				return;
			Point p = e.Location;
			int current = -1;
			for (int i = 0; i < tc.TabCount; i++)
			{
				Rectangle r = tc.GetTabRect(i);
				if (r.Contains(p))
				{
					current = i;
					break;
				}
			}
			if (current != tc.SelectedIndex)
				return;             // didn't find the tab

			ContextMenuTB.Show(tc, p);
		}

		// The user chose a tab: its report becomes the active one.
		void mainTC_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (_syncingTabs)
				return;             // the shell is moving the selection itself

			DesignerDocument mc = mainTC.SelectedTab == null ? null : mainTC.SelectedTab.Tag as DesignerDocument;
			if (mc != null)
				ActivateDocument(mc);
		}

		/// <summary>
		/// Makes an open report the one the user is working on: it alone shows in the document area,
		/// its tab is selected, and the ribbon, properties window and status bar follow it.
		/// </summary>
		internal void ActivateDocument(DesignerDocument document)
		{
			if (document == null || document == _activeDocument || !_documents.Contains(document))
				return;

			ShowActiveDocument(document);
		}

		// Shows a report (none, once the last one has closed) in the document area and has the rest
		// of the shell follow it.
		private void ShowActiveDocument(DesignerDocument document)
		{
			_activeDocument = document;

			// the new one is shown before the old one is hidden, so the area is never empty in between
			if (document != null)
				document.Visible = true;
			foreach (DesignerDocument other in _documents)
			{
				if (other != document)
					other.Visible = false;
			}

			if (document != null && document.Tab != null && mainTC.SelectedTab != document.Tab)
			{
				_syncingTabs = true;
				try
				{
					mainTC.SelectTab(document.Tab);
				}
				finally
				{
					_syncingTabs = false;
				}
			}

			OnActiveDocumentChanged();
		}

		// What follows the active report: the ribbon, the properties window, the status bar, the
		// window caption and the keyboard focus.
		private void OnActiveDocumentChanged()
		{
			if (this._ValidateRdl != null)      // don't keep the validation open when the report changes
				this._ValidateRdl.Close();
			ClearValidationResult();            // what it found was about the other report

			DesignTabChanged(this, EventArgs.Empty);
			SelectionChanged(this, EventArgs.Empty);
			UpdateCaption();

			DesignerDocument mc = ActiveDocument;
			if (mc != null)
				mc.SetFocus();
		}

		// The window caption names the active report after the designer, "Designer - [report.rdl*]",
		// as it did while each report was a window of its own inside this one.
		private void UpdateCaption()
		{
			string caption = Text ?? "";
			if (_captionDocument.Length > 0 && caption.EndsWith(_captionDocument, StringComparison.Ordinal))
				caption = caption.Substring(0, caption.Length - _captionDocument.Length);

			DesignerDocument mc = ActiveDocument;
			_captionDocument = mc == null || mc.DisplayTitle.Length == 0 ? "" : " - [" + mc.DisplayTitle + "]";
			Text = caption + _captionDocument;
		}

		// A report was renamed (saved under another name), or its unsaved-changes mark came or went.
		private void DocumentTitleChanged(object sender, EventArgs e)
		{
			DesignerDocument mc = (DesignerDocument)sender;
			if (mc.Tab != null)
			{
				mc.Tab.Name = mc.Tab.Text = mc.Title;
				mc.Tab.ToolTipText = mc.SourceFile == null ? "" : mc.SourceFile.LocalPath;
				PlaceNewReportButton();     // the tab is as wide as its title
			}
			if (mc == ActiveDocument)
				UpdateCaption();
		}

		// Gives a report its tab and its place in the document area. It is not shown until activated.
		private void AddDocument(DesignerDocument mc)
		{
			TabPage tp = new TabPage();
			tp.Location = new System.Drawing.Point(0, 0);
			tp.Name = mc.Title;
			tp.TabIndex = 1;
			tp.Text = mc.Title;
			tp.Tag = mc;                // tie the report to the tabpage
			tp.ToolTipText = mc.SourceFile == null ? "" : mc.SourceFile.LocalPath;
			mc.Tab = tp;

			mc.Visible = false;
			mc.Dock = DockStyle.Fill;
			_documents.Add(mc);
			documentPanel.Controls.Add(mc);

			_syncingTabs = true;        // the first tab added selects itself; activation is ours to do
			try
			{
				mainTC.Controls.Add(tp);
			}
			finally
			{
				_syncingTabs = false;
			}
			PlaceNewReportButton();
		}

		// A report has closed: its tab and its control go, and when it was the active one the report
		// before it (the new first one, when it was the first) becomes active.
		private void DocumentClosed(object sender, EventArgs e)
		{
			RemoveDocument((DesignerDocument)sender);
		}

		private void RemoveDocument(DesignerDocument mc)
		{
			int index = _documents.IndexOf(mc);
			if (index >= 0)
				_documents.RemoveAt(index);

			mc.TitleChanged -= DocumentTitleChanged;
			mc.Closed -= DocumentClosed;

			// the report that is active once this one has gone
			DesignerDocument next = _activeDocument;
			if (mc == _activeDocument)
				next = _documents.Count == 0 ? null : _documents[Math.Max(index - 1, 0)];

			TabPage tp = mc.Tab;
			if (tp != null)
			{
				_syncingTabs = true;    // the selection moves about as the tab goes; activation is ours to do
				try
				{
					mainTC.Controls.Remove(tp);
				}
				finally
				{
					_syncingTabs = false;
				}
				tp.Tag = null;          // this is the Tab reference to the report
				mc.Tab = null;
				tp.Dispose();
				PlaceNewReportButton();
			}

			// its neighbour takes over (and takes the focus) before the closed report's control goes
			if (mc == _activeDocument)
				ShowActiveDocument(next);

			documentPanel.Controls.Remove(mc);
			mc.Dispose();
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal int RecentFilesMax
		{
			get { return _RecentFilesMax; }
			set { _RecentFilesMax = value; }
		}

		internal Rdl.NeedPassword SharedDatasetPassword
		{
			get { return _GetPassword; }
		}

		internal SortedList<DateTime, string> RecentFiles
		{
			get { return _RecentFiles; }
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal string HelpUrl
		{
			get
			{
				if (_HelpUrl != null && _HelpUrl.Length > 0)
					return _HelpUrl;
				return DefaultHelpUrl;
			}
			set
			{
				_HelpUrl = value.Length > 0 ? value : DefaultHelpUrl;
			}
		}

		static internal string[] MapSubtypes
		{
			get
			{
				return _MapSubtypes;
			}
			set
			{
				_MapSubtypes = value;
			}
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal bool ShowPreviewWaitDialog
		{
			get { return _ShowPreviewWaitDialog; }
			set { _ShowPreviewWaitDialog = value; }
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal bool ShowEditLines
		{
			get
			{
				return _ShowEditLines;
			}
			set
			{
				_ShowEditLines = value;
			}
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal bool PropertiesAutoHide
		{
			get { return _PropertiesAutoHide; }
			set { _PropertiesAutoHide = value; }
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal DockStyle PropertiesLocation
		{
			get
			{
				return _PropertiesLocation;
			}
			set
			{
				if (_PropertiesLocation == value)
					return;         // didn't change nothing to do
				_PropertiesLocation = value;

				mainSP.Dock = _PropertiesLocation;
				mainProperties.Dock = _PropertiesLocation;
				// Adjust the size of the property window so that it doesn't
				//   fill the whole main window
				switch (_PropertiesLocation)
				{
					case DockStyle.Left:
					case DockStyle.Right:
						mainProperties.Width = this.Width / 3;
						break;
					case DockStyle.Top:
					case DockStyle.Bottom:
						mainProperties.Height = this.Height / 3;
						break;
				}
			}
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal bool ShowReportItemOutline
		{
			get
			{
				return _ShowReportItemOutline;
			}
			set
			{
				_ShowReportItemOutline = value;
			}
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal NewLineChar XmlNewLine
		{
			get => _XmlNewLine;
			set => _XmlNewLine = value;
		}

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal string SupportUrl
		{
			get
			{
				if (_SupportUrl != null && _SupportUrl.Length > 0)
					return _SupportUrl;
				return DefaultSupportUrl;
			}
			set
			{
				_SupportUrl = value.Length > 0 ? value : DefaultSupportUrl;
			}
		}






		private async Task<bool> OkToSaveAsync()
		{
			foreach (DesignerDocument mc in Documents)
			{
				if (!await mc.OkToCloseAsync())
					return false;
			}
			return true;
		}

		private async Task CloseActiveDocumentAsync()
		{
			DesignerDocument mc = ActiveDocument;
			if (mc != null)
				await mc.CloseAsync();
		}

		// The user has answered "save changes?" for every report: closing the window asks no more.
		// Another window, or a handler of the host's, can still stop it from closing; the answer is
		// then forgotten, as it was not about what is changed from there on.
		private void CloseConfirmed(Action close)
		{
			SetCloseConfirmed(true);
			try
			{
				close();
			}
			finally
			{
				SetCloseConfirmed(false);
			}
		}

		private void SetCloseConfirmed(bool confirmed)
		{
			_exitConfirmed = confirmed;
			foreach (DesignerDocument mc in Documents)
				mc.CloseConfirmed = confirmed;
		}

		private async Task ExitAsync()
		{
			if (!await OkToSaveAsync())
				return;
			SaveStartupState();
			StopDesktopServer();
			CleanupTempFiles();
			CloseConfirmed(Application.Exit);
		}

		private async Task OpenReportsAsync()
		{
			DesignerDocument mc = ActiveDocument;
			OpenFileDialog ofd = new OpenFileDialog();
			if (mc != null)
			{
				try
				{
					ofd.InitialDirectory = Path.GetDirectoryName(mc.SourceFile.LocalPath);
				}
				catch
				{
				}
			}
			ofd.DefaultExt = "rdl";
			ofd.Filter = Strings.RdlDesigner_menuFileOpen_Click_ReportFilesFilter;
			ofd.FilterIndex = 1;
			ofd.CheckFileExists = true;
			ofd.Multiselect = true;
			try
			{
				if (await ofd.ShowDialogAsync(this) == DialogResult.OK)
				{
					foreach (string file in await PickedFiles.LocalPathsAsync(ofd))
					{
						await OpenDocumentAsync(new Uri(file), null, false);
					}
					RecentFilesMenu();      // update the menu for recent files
				}
			}
			finally
			{
				ofd.Dispose();
			}
		}

		// Opens a report as a document, from its file or from RDL text that has no file yet, and
		// makes it the active one. A file that is already open is not opened again: the document
		// that has it becomes the active one.
		internal async Task<DesignerDocument> OpenDocumentAsync(Uri file, string rdl, bool bMenuUpdate)
		{
			if (file != null)
			{
				foreach (DesignerDocument open in _documents)
				{
					if (open.SourceFile != null && file.LocalPath == open.SourceFile.LocalPath)
					{                           // we found it
						ActivateDocument(open);
						return open;
					}
				}
			}

			DesignerDocument mc = null;
			try
			{
				mc = new DesignerDocument(documentPanel.ClientSize.Width, documentPanel.ClientSize.Height);
				mc.OnSelectionChanged += new DesignerDocument.RdlChangeHandler(SelectionChanged);
				mc.OnSelectionMoved += new DesignerDocument.RdlChangeHandler(SelectionMoved);
				mc.OnReportItemInserted += new DesignerDocument.RdlChangeHandler(ReportItemInserted);
				mc.OnInsertCancelled += new DesignerDocument.RdlChangeHandler(ReportItemInserted);
				mc.OnDesignTabChanged += new DesignerDocument.RdlChangeHandler(DesignTabChanged);
				mc.OnOpenSubreport += OpenSubReportEvent;
				mc.OnHeightChanged += _chrome.HeightChanged;

				mc.Editor.DesignCtl.RdlDesigner = this;
				mc.RdlEditor.DesignerHost = this;
				mc.Viewer.GetDataSourceReferencePassword = _GetPassword;
				if (file != null)
				{
					mc.Viewer.Folder = Path.GetDirectoryName(file.LocalPath);
					await mc.SetSourceFileAsync(file);
					mc.Title = Path.GetFileName(file.LocalPath);
					mc.DrawCtl.Folder = Path.GetDirectoryName(file.LocalPath);
					mc.Viewer.ReportName = Path.GetFileNameWithoutExtension(file.LocalPath);
					NoteRecentFiles(file, bMenuUpdate);
				}
				else
				{
					await mc.RdlEditor.SetRdlTextAsync(rdl);
					mc.Viewer.ReportName = mc.Title = Strings.RdlDesigner_CreateMDIChild_Untitled;
				}
				mc.ShowEditLines(this._ShowEditLines);
				mc.ShowReportItemOutline = this.ShowReportItemOutline;
				_chrome.ApplyShowExpressions(mc.RdlEditor);
				mc.ShowPreviewWaitDialog(this._ShowPreviewWaitDialog);

				mc.TitleChanged += DocumentTitleChanged;
				mc.Closed += DocumentClosed;
				AddDocument(mc);        // its tab, and its place in the document area
			}
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, ex.Message);
				if (mc != null)
					RemoveDocument(mc);
				return null;
			}

			ActivateDocument(mc);
			return mc;
		}

		// The active report shows another view (Design, RDL text, Preview), or another report became
		// the active one: the window's properties panel and Validate RDL follow it, and the ribbon
		// shell follows it as the embeddable control's does.
		private void DesignTabChanged(object sender, System.EventArgs e)
		{
			DesignerDocument mc = ActiveDocument;
			DesignTabs tab = mc == null ? DesignTabs.Edit : mc.DesignTab;
			bool bShowProp = _ShowProperties;
			if (_PropertiesAutoHide && tab != DesignTabs.Design)
				bShowProp = false;
			if (tab != DesignTabs.Edit && this._ValidateRdl != null)
			{
				this._ValidateRdl.Close();
			}
			mainProperties.Visible = mainSP.Visible = bShowProp;

			_chrome.DesignTabChanged();
		}

		private void ReportItemInserted(object sender, System.EventArgs e) => _chrome.ReportItemInserted();

		private async void OpenSubReportEvent(object sender, SubReportEventArgs e)
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
				return;

			Uri file = new Uri(mc.Viewer.Folder);
			if (e.SubReportName[0] == Path.DirectorySeparatorChar)
			{
				file = new Uri(file.LocalPath + e.SubReportName);
			}
			else
			{
				file = new Uri(file.LocalPath + Path.DirectorySeparatorChar + e.SubReportName + ".rdl");
			}

			await OpenDocumentAsync(file, null, true);
		}

		private void SelectionMoved(object sender, System.EventArgs e) => _chrome.SelectionMoved();

		private void SelectionChanged(object sender, System.EventArgs e) => _chrome.SelectionChanged();

		private async Task ShowDataSourcesDialogAsync()
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
				return;

			var cmdArgs = new DesignerCommandEventArgs();
			DataSourcesPropertiesRequested?.Invoke(this, cmdArgs);
			if (cmdArgs.Handled)
				return;

			mc.Editor.StartUndoGroup(Strings.RdlDesigner_Undo_DataSourcesDialog);
			using (DialogDataSources dlgDS = new DialogDataSources(mc.SourceFile, mc.DrawCtl))
			{
				dlgDS.StartPosition = FormStartPosition.CenterParent;
				DialogResult dr = await dlgDS.ShowDialogAsync(this);
				mc.Editor.EndUndoGroup(dr == DialogResult.OK);
				if (dr == DialogResult.OK)
					mc.Modified = true;
			}
		}

		// Opens the properties of the dataset with this name. A name the report has no dataset for
		// (the Data Sets menu's "New" entry) makes a new one.
		private async Task ShowDataSetDialogAsync(string dsname)
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null || mc.DrawCtl == null || mc.ReportDocument == null)
				return;

			var cmdArgs = new DesignerDataSetCommandEventArgs(dsname);
			DataSetPropertiesRequested?.Invoke(this, cmdArgs);
			if (cmdArgs.Handled)
				return;

			mc.Editor.StartUndoGroup(Strings.RdlDesigner_Undo_DataSetDialog);

			// Find the dataset we need
			List<XmlNode> ds = new List<XmlNode>();
			DesignXmlDraw draw = mc.DrawCtl;
			XmlNode rNode = draw.GetReportNode();
			XmlNode dsNode = draw.GetCreateNamedChildNode(rNode, "DataSets");
			XmlNode dataset = null;

			// find the requested dataset: the entry of the Data Sets drop-down is called what the dataset is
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
				if (nAttr.Value == dsname)
					dataset = dNode;
			}

			bool bNew = false;
			if (dataset == null)    // this must be the "New" entry of the Data Sets drop-down
			{
				dataset = draw.CreateElement(dsNode, "DataSet", null);  // create empty node
				bNew = true;
			}
			ds.Add(dataset);

			using (PropertyDialog pd = new PropertyDialog(mc.DrawCtl, ds, PropertyTypeEnum.DataSets))
			{
				DialogResult dr = await pd.ShowDialogAsync(this);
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
					mc.Modified = true;
				}
				else if (bNew)  // if canceled and new DataSet get rid of temp node
				{
					dsNode.RemoveChild(dataset);
				}
				if (pd.Delete)  // user must have hit a delete button for this to get set
					dsNode.RemoveChild(dataset);

				if (!dsNode.HasChildNodes)      // If no dataset exists we remove DataSets
					draw.RemoveElement(rNode, "DataSets");

				mc.Editor.EndUndoGroup(pd.Changed || dr == DialogResult.OK);
			}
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

		private async Task NewReportAsync()
		{
			using (DialogDatabase dlgDB = new DialogDatabase(this))
			{
				dlgDB.StartPosition = FormStartPosition.CenterParent;
                if (!string.IsNullOrEmpty(NewReportConnectionString))
                    dlgDB.SetConnection(NewReportConnectionString, NewReportHideConnectionTab, NewReportConnectionType);
                dlgDB.SetParameters(NewReportParameters);
				//dlgDB.FormBorderStyle = FormBorderStyle.SizableToolWindow;

				// show modally
				await dlgDB.ShowDialogAsync(this);
				if (dlgDB.DialogResult == DialogResult.Cancel)
					return;
				string rdl = dlgDB.ResultReport;

				// Open the report the wizard generated; it has no file yet
				DesignerDocument mc = await OpenDocumentAsync(null, rdl, false);
				mc.Modified = true;
				// Force building of report names for new reports
				if (mc.DrawCtl.ReportNames == null) { }
			}
		}

		private async Task PrintActiveDocumentAsync()
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
			{
				return;
			}
			if (printChild != null)         // already printing
			{
				await MessageBox.ShowAsync(this, Strings.RdlDesigner_Show_PrintOneFile, Strings.RdlDesigner_Show_RDLDesign);
				return;
			}

			printChild = mc;
			try
			{
				await mc.PrintWithDialog(this);
			}
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, Strings.RdlDesigner_Show_PrintError + ex.Message, Strings.RdlDesigner_Show_RDLDesign);
			}
			finally
			{
				printChild = null;
			}
		}

		private async Task SaveActiveDocumentAsync()
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
				return;

			if (!await mc.FileSaveAsync())
				return;

			if (this.SavedFileEvent != null)
			{
				this.SavedFileEvent(this, new RdlDesignerSavedFileEvent(mc.SourceFile));
			}

			NoteRecentFiles(mc.SourceFile, true);

			if (mc.Editor != null)
				mc.Editor.ClearUndo();

			return;
		}

		// Exports the active report, as rendered in Preview, to a file the user chooses.
		private async Task ExportActiveDocumentAsync(Rdl.OutputPresentationType type, bool reportProgress)
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
				return;

			if (!reportProgress)
			{
				await mc.ExportAsync(type);
				return;
			}

			await ShowSaveInProgressAsync(mc.Title, async () => {
				await mc.ExportAsync(type);
			});
		}

		private async Task SaveActiveDocumentAsAsync()
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
				return;

			if (!await mc.FileSaveAs())
				return;

			mc.Viewer.Folder = Path.GetDirectoryName(mc.SourceFile.LocalPath);
			mc.Viewer.ReportName = Path.GetFileNameWithoutExtension(mc.SourceFile.LocalPath);

			if (this.SavedFileEvent != null)
			{
				this.SavedFileEvent(this, new RdlDesignerSavedFileEvent(mc.SourceFile));
			}

			NoteRecentFiles(mc.SourceFile, true);

			if (mc.Editor != null)
				mc.Editor.ClearUndo();

			return;
		}

		internal void ShowProperties(bool bShow)
		{
			_ShowProperties = bShow;
			DesignerDocument mc = ActiveDocument;
			if (mc == null || !_ShowProperties || mc.DesignTab != DesignTabs.Design)
				mainProperties.ResetSelection(null, null);
			else
				mainProperties.ResetSelection(mc.RdlEditor.DrawCtl, mc.RdlEditor.DesignCtl);

			if (mc != null && !_ShowProperties)
				mc.SetFocus();
			mainProperties.Visible = mainSP.Visible = _ShowProperties;
			SyncCommandChecks();
		}

		private async Task ShowAboutAsync()
		{
			if (!ReportingBranding.Current.ShowAboutBox)
				return;
			using (DialogAbout dlg = new DialogAbout())
			{
				await dlg.ShowDialogAsync(this);
			}
		}

		private async Task OpenHelpPageAsync()
		{
			try
			{
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(HelpUrl) { UseShellExecute = true });
			}
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, ex.Message + "\n\n" + Strings.RdlDesigner_Show_ResettingHelpURL, Strings.RdlDesigner_Show_HelpURLInvalid);
				_HelpUrl = DefaultHelpUrl;
			}
		}

		private async Task OpenSupportPageAsync()
		{
			try
			{
                using var p = new System.Diagnostics.Process()
                {
                    StartInfo = new ProcessStartInfo()
                    {
                        FileName = SupportUrl,
                        UseShellExecute = true
                    }
                };
                p.Start();

            }
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, ex.Message + "\n\n" + Strings.RdlDesigner_Show_ResettingSupportURL, Strings.RdlDesigner_Show_SupportURLInvalid);
				_SupportUrl = DefaultSupportUrl;
			}
		}

		internal RdlEditPreview GetEditor()
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
				return null;
			return mc.Editor;
		}

		private async Task ToggleDesktopServerAsync()
		{
			if (_ServerProcess == null)
				await StartDesktopServerAsync();
			else
				await StopDesktopServerAsync();
		}

		private async Task StartDesktopServerAsync()
		{
			if (_ServerProcess != null && !_ServerProcess.HasExited)
				return;

			string pswd = await GetPasswordAsync();

			try
			{
				string filename = string.Format("{0}{1}",
					AppDomain.CurrentDomain.BaseDirectory, "RdlDesktop.exe");

				ProcessStartInfo psi = new ProcessStartInfo(filename);
				if (pswd != null)
					psi.Arguments = "/p" + pswd;
				psi.RedirectStandardError = psi.RedirectStandardInput = psi.RedirectStandardOutput = true;
				psi.UseShellExecute = false;
				//psi.WindowStyle = ProcessWindowStyle.Hidden;
				psi.CreateNoWindow = true;
				_ServerProcess = Process.Start(psi);
			}
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, ex.Message, Strings.RdlDesigner_Show_UnableStartDesktop);
			}

			_chrome.SyncRibbonState();
			return;
		}

		private async Task StopDesktopServerAsync()
		{
			string error = StopDesktopServer();
			if (error != null)
				await MessageBox.ShowAsync(this, error, Strings.RdlDesigner_Show_ErrorStopProcess);
		}

		// Returns why the server could not be told to stop, or null.
		internal string StopDesktopServer()
		{
			if (_ServerProcess == null)
				return null;
			string error = null;
			if (!_ServerProcess.HasExited)
			{
				try
				{
					_ServerProcess.StandardInput.WriteLine("x");    // x stops the server
				}
				catch (Exception ex)
				{
					error = ex.Message;
				}
			}
			_ServerProcess = null;
			_chrome.SyncRibbonState();
			return error;
		}

		private async Task ShowOptionsAsync()
		{
			string SaveUnits = MeasureUnits;
			using (DialogToolOptions dlg = new DialogToolOptions(this))
			{
				await dlg.ShowDialogAsync(this);
				_chrome.SyncRibbonState();
				if (SaveUnits != MeasureUnits)
				{
					DesignerDocument mc = ActiveDocument;
					if (mc == null)
						return;
					if (mc.Editor == null)
					{
						return;
					}
					mc.Editor.DesignCtl._DrawPanel.Invalidate();
					mc.Editor.dcTopRuler.Invalidate();
					mc.Editor.dcLeftRuler.Invalidate();
				}
			}
		}

		private void ShowValidateRdl()
		{
			if (_ValidateRdl == null)
			{
				_ValidateRdl = new DialogValidateRdl(this);
				_ValidateRdl.Show();
			}
			else
				_ValidateRdl.BringToFront();
			return;
		}

		internal void ValidateSchemaClosing()
		{
			this._ValidateRdl = null;
		}

		// Each report with unsaved changes asks about itself; one the user cancels stays open and the
		// rest still close.
		private async Task CloseAllDocumentsAsync()
		{
			foreach (DesignerDocument mc in Documents)
			{
				await mc.CloseAsync();
			}
		}

		private async Task CloseAllDocumentsButActiveAsync()
		{
			DesignerDocument active = ActiveDocument;
			foreach (DesignerDocument mc in Documents)
			{
				if (mc == active)
					continue;
				await mc.CloseAsync();
			}
		}

		private bool _exitConfirmed;

		// Closing the main window with modified reports open: ask about all of them once, up front, then
		// close again with each report marked as answered. (Left to each report, a cancelled close would
		// have to be repeated once per modified report.)
		private async void RdlDesigner_Closing(object sender, Majorsilence.Forms.FormClosingEventArgs e)
		{
			if (!_exitConfirmed)
			{
				bool anyModified = false;
				foreach (DesignerDocument mc in Documents)
					anyModified |= mc.Modified;

				if (anyModified)
				{
					e.Cancel = true;
					if (await OkToSaveAsync())
						CloseConfirmed(Close);
					return;
				}
			}

			SaveStartupState();
			StopDesktopServer();
			CleanupTempFiles();
		}

		private void NoteRecentFiles(Uri name, bool bResetMenu)
		{
			if (name == null || PickedFiles.IsCopy(name))
			{
				return;
			}

			if (_RecentFiles.ContainsValue(name.LocalPath))
			{   // need to move it to top of list; so remove old one
				int loc = _RecentFiles.IndexOfValue(name.LocalPath);
				_RecentFiles.RemoveAt(loc);
			}
			if (_RecentFiles.Count >= _RecentFilesMax)
			{
				_RecentFiles.RemoveAt(0);   // remove the first entry
			}
			_RecentFiles.Add(DateTime.Now, name.LocalPath);
			if (bResetMenu)
			{
				RecentFilesMenu();
			}
			return;
		}

		internal void ResetPassword()
		{
			bGotPassword = false;
			_DataSourceReferencePassword = null;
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
				return _DataSourceReferencePassword;

			using (DataSourcePassword dlg = new DataSourcePassword())
			{
#pragma warning disable MFB001 // the engine has no way to wait for the answer
				DialogResult rc = dlg.ShowDialog();
#pragma warning restore MFB001
				bGotPassword = true;
				if (rc == DialogResult.OK)
					_DataSourceReferencePassword = dlg.PassPhrase;

				return _DataSourceReferencePassword;
			}
		}

		private async Task GetStartupStateAsync()
		{
			_RecentFiles = new SortedList<DateTime, string>();
			_CurrentFiles = new List<Uri>();
			_HelpUrl = DefaultHelpUrl;              // set as default
			_SupportUrl = DefaultSupportUrl;

			try
			{
				XmlDocument xDoc = new XmlDocument();
				xDoc.PreserveWhitespace = false;
                string xml = await System.IO.File.ReadAllTextAsync(optFileName);
				xDoc.LoadXml(xml);
				XmlNode xNode;
				xNode = xDoc.SelectSingleNode("//designerstate");

				string[] args = Environment.GetCommandLineArgs();
				for (int i = 1; i < args.Length; i++)
				{
					string larg = args[i].ToLower();
					if (larg == "/m" || larg == "-m")
						continue;

					if (File.Exists(args[i]))           // only add it if it exists
					{
						_CurrentFiles.Add(new Uri(args[i]));
					}
				}

				// Loop thru all the child nodes
				foreach (XmlNode xNodeLoop in xNode.ChildNodes)
				{
					switch (xNodeLoop.Name)
					{
						case "RecentFiles":
							DateTime now = DateTime.Now;
							now = now.Subtract(new TimeSpan(0, 1, 0, 0, 0));    // subtract an hour
							foreach (XmlNode xN in xNodeLoop.ChildNodes)
							{
								Uri file = new Uri(xN.InnerText.Trim());
								if (File.Exists(file.LocalPath)) // only add it if it exists 	
								{
									_RecentFiles.Add(now, file.LocalPath);
									now = now.AddSeconds(1);
								}
							}
							break;
						case "RecentFilesMax":
							try
							{
								this._RecentFilesMax = Convert.ToInt32(xNodeLoop.InnerText);
							}
							catch
							{
								this._RecentFilesMax = 5;
							}
							break;
						case "CurrentFiles":
							if (_CurrentFiles.Count > 0)    // don't open other current files if opened with argument
								break;
							foreach (XmlNode xN in xNodeLoop.ChildNodes)
							{
								Uri file = new Uri(xN.InnerText.Trim());
								if (File.Exists(file.LocalPath)) // only add it if it exists 
								{
									_CurrentFiles.Add(file);
								}
							}
							break;
						case "Toolbar":
							// the layout of the toolbars the ribbon replaced: an older state file still has it
							break;
						case "Help":
							if (xNodeLoop.InnerText.Length > 0)     //empty means to use the default
								_HelpUrl = xNodeLoop.InnerText;
							break;
						case "Support":
							if (xNodeLoop.InnerText.Length > 0)     //empty means to use the default
								_SupportUrl = xNodeLoop.InnerText;
							break;
						case "EditLines":
							_ShowEditLines = (xNodeLoop.InnerText.ToLower() == "true");
							break;
						case "ShowPreviewWaitDialog":
							_ShowPreviewWaitDialog = (xNodeLoop.InnerText.ToLower() == "true");
							break;
						case "OutlineReportItems":
							this.ShowReportItemOutline = (xNodeLoop.InnerText.ToLower() == "true");
							break;
						case "ShowTabbedInterface":
							// written by versions whose reports were windows that could be shown
							// without tabs; reports are always tabbed now, so it is read past
							break;
						case "PropertiesLocation":
							this.PropertiesLocation = GetPropertiesDockStyle(xNodeLoop.InnerText);
							break;
						case "PropertiesAutoHide":
							this._PropertiesAutoHide = (xNodeLoop.InnerText.ToLower() == "true");
							break;
						case "PropertiesView":
							// the properties panel's Common or All view, as it was left
							mainProperties.View = ParsePropertiesView(xNodeLoop.InnerText);
							break;
						case "ShowExpressions":
							_chrome.ShowExpressions = (xNodeLoop.InnerText.ToLower() == "true");
							break;
						case "XmlNewLine":
							if (Enum.TryParse<NewLineChar>(xNodeLoop.InnerText, out NewLineChar newLine))
								this._XmlNewLine = newLine;
							break;
						case "MapSubtypes":
							RdlDesigner.MapSubtypes = xNodeLoop.InnerText.Split(new char[] { ',' });
							break;
						case "CustomColors":
							break;
						case "units":
							MeasureUnits = xNodeLoop.InnerText;
							break;
						default:
							break;
					}
				}
			}
			catch (Exception ex)
			{       // Didn't sucessfully get the startup state but don't really care
				Console.WriteLine(string.Format("Exception in GetStartupState ignored.\n{0}\n{1}", ex.Message, ex.StackTrace));
			}

			return;
		}

		/// <summary>The properties panel's view as the state file names it ("common" or "all").</summary>
		internal static string PropertiesViewText(PropertiesView view) => view == PropertiesView.All ? "all" : "common";

		/// <summary>The properties panel's view from the state file; Common for anything it does not know.</summary>
		internal static PropertiesView ParsePropertiesView(string text) =>
			string.Equals(text?.Trim(), "all", StringComparison.OrdinalIgnoreCase) ? PropertiesView.All : PropertiesView.Common;

		private void SaveStartupState()
		{
			try
			{
				int[] colors = GetCustomColors();       // get custom colors

				XmlDocument xDoc = new XmlDocument();
				XmlProcessingInstruction xPI;
				xPI = xDoc.CreateProcessingInstruction("xml", "version='1.0' encoding='UTF-8'");
				xDoc.AppendChild(xPI);

				XmlNode xDS = xDoc.CreateElement("designerstate");
				xDoc.AppendChild(xDS);

				XmlNode xN;
				// Loop thru the current files
				XmlNode xFiles = xDoc.CreateElement("CurrentFiles");
				xDS.AppendChild(xFiles);
				foreach (DesignerDocument mc in Documents)
				{
					Uri file = mc.SourceFile;
					if (file == null)
					{
						continue;
					}
					xN = xDoc.CreateElement("file");
					xN.InnerText = file.LocalPath;
					xFiles.AppendChild(xN);
				}

				// Recent File Count
				XmlNode rfc = xDoc.CreateElement("RecentFilesMax");
				xDS.AppendChild(rfc);
				rfc.InnerText = this._RecentFilesMax.ToString();

				// Loop thru recent files list
				xFiles = xDoc.CreateElement("RecentFiles");
				xDS.AppendChild(xFiles);
				foreach (string f in _RecentFiles.Values)
				{
					xN = xDoc.CreateElement("file");
					xN.InnerText = f;
					xFiles.AppendChild(xN);
				}

				// Help File URL
				XmlNode hfu = xDoc.CreateElement("Help");
				xDS.AppendChild(hfu);
				hfu.InnerText = this._HelpUrl;

				// Map chart subtypes
				XmlNode hmap = xDoc.CreateElement("MapSubtypes");
				xDS.AppendChild(hmap);
				StringBuilder maps = new StringBuilder();
				for (int mi = 0; mi < MapSubtypes.Length; mi++)
				{
					maps.Append(MapSubtypes[mi]);
					if (mi + 1 < MapSubtypes.Length)
						maps.Append(',');
				}
				hmap.InnerText = maps.ToString();

				// Show Line numbers
				XmlNode bln = xDoc.CreateElement("EditLines");
				xDS.AppendChild(bln);
				bln.InnerText = this._ShowEditLines ? "true" : "false";

				// Show Preview Wait dialog
				XmlNode pwd = xDoc.CreateElement("ShowPreviewWaitDialog");
				xDS.AppendChild(pwd);
				pwd.InnerText = this.ShowPreviewWaitDialog ? "true" : "false";

				// Outline reportitems
				XmlNode ori = xDoc.CreateElement("OutlineReportItems");
				xDS.AppendChild(ori);
				ori.InnerText = this.ShowReportItemOutline ? "true" : "false";

				// Expressions in full on the design surface
				XmlNode exprs = xDoc.CreateElement("ShowExpressions");
				xDS.AppendChild(exprs);
				exprs.InnerText = _chrome.ShowExpressions ? "true" : "false";

				// PropertiesAutoHide
				XmlNode pah = xDoc.CreateElement("PropertiesAutoHide");
				xDS.AppendChild(pah);
				pah.InnerText = this._PropertiesAutoHide ? "true" : "false";

				// XmlNewLine
				XmlNode xnl = xDoc.CreateElement("XmlNewLine");
				xDS.AppendChild(xnl);
				xnl.InnerText = this._XmlNewLine.ToString();

				// PropertiesLocation
				string loc = "right";
				switch (_PropertiesLocation)
				{
					case DockStyle.Left:
						loc = "left";
						break;
					case DockStyle.Top:
						loc = "top";
						break;
					case DockStyle.Bottom:
						loc = "bottom";
						break;
				}
				XmlNode pl = xDoc.CreateElement("PropertiesLocation");
				xDS.AppendChild(pl);
				pl.InnerText = loc;

				// PropertiesView: the properties panel's Common or All view
				XmlNode pv = xDoc.CreateElement("PropertiesView");
				xDS.AppendChild(pv);
				pv.InnerText = PropertiesViewText(mainProperties.View);

				// Save the custom colors
				StringBuilder sb = new StringBuilder();
				foreach (int c in colors)
				{
					sb.Append(c.ToString());
					sb.Append(",");
				}
				sb.Remove(sb.Length - 1, 1);    // remove last ","

				xN = xDoc.CreateElement("CustomColors");
				xN.InnerText = sb.ToString();
				xDS.AppendChild(xN);

				//
				// Save Current Units used
				//
				xN = xDoc.CreateElement("units");
				xN.InnerText = MeasureUnits;
				xDS.AppendChild(xN);

				// Save the file
				Directory.CreateDirectory(Path.GetDirectoryName(optFileName)); //Create directory if not exist
				xDoc.Save(optFileName);
			}
			catch { }       // still want to leave even on error

			return;
		}

		static internal int[] GetCustomColors()
		{
			int white = 16777215;   // default to white (magic number)
			int[] cArray = new int[] {white, white, white, white,white, white, white, white,
									white, white, white, white, white, white, white, white};
			try
			{
				XmlDocument xDoc = new XmlDocument();
				xDoc.PreserveWhitespace = false;
				xDoc.Load(optFileName);
				XmlNode xNode;
				xNode = xDoc.SelectSingleNode("//designerstate");

				string tcolors = "";
				// Loop thru all the child nodes
				foreach (XmlNode xNodeLoop in xNode.ChildNodes)
				{
					if (xNodeLoop.Name != "CustomColors")
						continue;
					tcolors = xNodeLoop.InnerText;
					break;
				}
				string[] colorList = tcolors.Split(',');
				int i = 0;

				foreach (string c in colorList)
				{
					try { cArray[i] = int.Parse(c); }
					catch { cArray[i] = white; }
					i++;
					if (i >= cArray.Length)     // Only allow 16 custom colors
						break;
				}
			}
			catch
			{       // Didn't sucessfully get the startup state but don't really care
			}
			return cArray;
		}

		static internal void SetCustomColors(int[] colors)
		{
			StringBuilder sb = new StringBuilder();
			foreach (int c in colors)
			{
				sb.Append(c.ToString());
				sb.Append(",");
			}

			sb.Remove(sb.Length - 1, 1);    // remove last ","
			try
			{
				XmlDocument xDoc = new XmlDocument();
				xDoc.PreserveWhitespace = false;
				xDoc.Load(optFileName);
				XmlNode xNode;
				xNode = xDoc.SelectSingleNode("//designerstate");

				// Loop thru all the child nodes
				XmlNode cNode = null;
				foreach (XmlNode xNodeLoop in xNode.ChildNodes)
				{
					if (xNodeLoop.Name == "CustomColors")
					{
						cNode = xNodeLoop;
						break;
					}
				}

				if (cNode == null)
				{
					cNode = xDoc.CreateElement("CustomColors");
					xNode.AppendChild(cNode);
				}

				cNode.InnerText = sb.ToString();

				Directory.CreateDirectory(Path.GetDirectoryName(optFileName)); //Create directory if not exist
				xDoc.Save(optFileName);
			}
			catch (Exception e)
			{
				// Static helper called from several UserControls with no window reference to pass
				// through (BackgroundCtl, ChartAxisCtl, FontCtl, StyleBorderCtl, StyleCtl, StyleTextCtl) --
				// no owner is available here without changing all of those call sites.
				_ = MessageBox.ShowAsync(e.Message, Strings.RdlDesigner_Show_CustomColorSaveFailed);
			}
			return;
		}

		private async Task ShowReportInBrowserAsync()
		{
			DesignerDocument mc = ActiveDocument;
			if (mc == null)
				return;

			try
			{
				await StartDesktopServerAsync();        // start desktop if not already up

				DesktopConfig dc = DialogToolOptions.DesktopConfiguration;

				string rdlfile = Path.GetFileNameWithoutExtension(mc.SourceFile.LocalPath) + "_" + (++TEMPRDL_INC).ToString() + TEMPRDL;
				Uri file;
				if (Path.IsPathRooted(dc.Directory))
				{
					file = new Uri(dc.Directory + Path.DirectorySeparatorChar + rdlfile);
				}
				else
				{
					file = new Uri(AppDomain.CurrentDomain.BaseDirectory +
						dc.Directory + Path.DirectorySeparatorChar + rdlfile);
				}

				if (_TempReportFiles == null)
				{
					_TempReportFiles = new List<Uri>();
					_TempReportFiles.Add(file);
				}
				else
				{
					if (!_TempReportFiles.Contains(file))
					{
						_TempReportFiles.Add(file);
					}
				}
				StreamWriter sw = File.CreateText(file.LocalPath);
				sw.Write(mc.SourceRdl);
				sw.Close();
				// http://localhost:8080/aReport.rdl?rs:Format=HTML
				Uri url = new Uri(string.Format("http://localhost:{0}/{1}?rd:Format=HTML", dc.Port, rdlfile));
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });

			}
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, ex.Message, Strings.RdlDesigner_Show_UnableShowReport);
			}

		}

		private void CleanupTempFiles()
		{
			if (_TempReportFiles == null)
			{
				return;
			}
			foreach (Uri file in _TempReportFiles)
			{
				try
				{   // It's ok for the delete to fail
					File.Delete(file.LocalPath);
				}
				catch
				{ }
			}
			_TempReportFiles = null;
		}

		private async void RdlDesigner_DragDrop(object sender, DragEventArgs e)
		{
			try
			{
				string[] s = (string[])e.Data.GetData(DataFormats.FileDrop, false);
				int i;
				for (i = 0; i < s.Length; i++)
				{
					if (s[i].ToLower().EndsWith(".rdl"))
					{
						await OpenDocumentAsync(new Uri(s[i]), null, false);
					}
				}
			}
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, ex.Message, Strings.RdlDesigner_ShowD_Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
		}

		private void RdlDesigner_DragEnter(object sender, DragEventArgs e)
		{
			if (e.Data.GetDataPresent(DataFormats.FileDrop))
			{
				e.Effect = DragDropEffects.All;
			}
			else
			{
				e.Effect = DragDropEffects.None;
			}
		}

        private async Task ShowSaveInProgressAsync(string fileName,
            Func<Task> operation)
        {
            toolStripStatusLabel2.Text = $"Saving {fileName}";
            try
            {
                await operation();
                toolStripStatusLabel2.Text = $"Saved {fileName}";
            }
            catch
            {
                toolStripStatusLabel2.Text = $"Failed to save {fileName}";
            }
            
            await Task.Delay(4000);
            toolStripStatusLabel2.Text = string.Empty;
        }

	}

	public class RdlIpcObject : MarshalByRefObject
	{
		public RdlIpcObject()
		{
		}

		private List<string> _commands;

		//public List<string> Commands
		//{
		// get { return _commands; }
		// set { _commands = value; }
		//}

		public List<string> getCommands()
		{
			return _commands;
		}

		public void setCommands(List<string> value)
		{
			_commands = value;
		}

        public override object InitializeLifetimeService()
		{
			return null;
		}

	}

	public enum NewLineChar
	{
		[LocalizedDescription("Windows (CR LF)")]
		Windows,
		[LocalizedDescription("Unix (LF)")]
		Unix
	}
}
