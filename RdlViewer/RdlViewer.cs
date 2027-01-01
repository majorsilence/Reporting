using System;
using System.Collections;
using System.Collections.Specialized;
using System.Collections.Generic;
using System.Drawing;
using Majorsilence.Forms.Drawing;
using System.IO;
using Majorsilence.Forms;
using Majorsilence.Forms.Printing;
using System.Text;
using EncryptionProvider;
using EncryptionProvider.String;
using Majorsilence.Pdf.Security;
using Majorsilence.Reporting.RdlViewer.Resources;
using Majorsilence.Reporting.Rdl;
using Majorsilence.WinformUtils;
using System.ComponentModel;

namespace Majorsilence.Reporting.RdlViewer
{
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// RdlViewer displays RDL files or syntax. 
    /// </summary>
    public partial class RdlViewer : Majorsilence.Forms.UserControl
    {
        public delegate void HyperlinkEventHandler(object source, HyperlinkEventArgs e);

        public delegate void PageNavigationEventHandler(object sender, PageNavigationEventArgs e);

        /// <summary>
        /// Hyperlink invoked when report item with hyperlink is clicked on.
        /// </summary>
        public event HyperlinkEventHandler Hyperlink;
        public event EventHandler<SubreportDataRetrievalEventArgs> SubreportDataRetrieval;
        public event PageNavigationEventHandler PageNavigation;

        /// <summary>
        /// EBN 31/03/2014
        /// Delegate is used to provide the content of a sub report from an alternate source (server, database, memory, ...)
        /// </summary>
        /// <param name="SubReportName">Name and path of the subreport</param>
        /// <returns>The content of the sub report (XML content)</returns>
        private CrossDelegate SubReportGetContent = new CrossDelegate();

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public CrossDelegate.GetContent dSubReportGetContent
        {
            get { return SubReportGetContent.SubReportGetContent; }
            set { SubReportGetContent.SubReportGetContent = value; }
        }

        public NeedPassword GetDataSourceReferencePassword = null;

        /// <summary>Who the report is for, which it shows and uses as <c>User!UserID</c>. The user of this computer when null.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string UserID { get; set; }

        /// <summary>Gets the pictures a report only names (Source External), for a viewer that cannot read them itself. Null: it does.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IExternalImageResolver ExternalImageResolver { get; set; }

        /// <summary>
        /// Shows the report a drill-through leads to, given its name (without ".rdl") and the values for its parameters.
        /// Null: the viewer looks for it in the folder of this one.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<string, IReadOnlyDictionary<string, string>, Task> ShowDrillthrough { get; set; }
        /// <summary>
        /// File name to use
        /// </summary>
        private Uri _SourceFileName;
        /// <summary>
        /// Source Rdl; if provided overrides filename
        /// </summary>
        private string _SourceRdl;
        // A report the caller parsed (and may have given data) itself; see SetReport.
        private Report _externalReport;
        private Report _subscribedReport;      // the report whose subreport requests this viewer forwards
        /// <summary>
        /// Parameters to run the report
        /// </summary>
        private Dictionary<string, string> _Parameters;
        /// <summary>
        /// The Report
        /// </summary>
        private Report _Report;
        /// <summary>
        /// Folder for DataSourceReference (if file name not provided)
        /// </summary>
        private string _Folder;
        /// <summary>
        /// The pages of the report to view
        /// </summary>
        private Pages _pgs;
        /// <summary>
        /// The load in flight, if any. Callers that need pages while it runs await it rather than
        /// returning early with none.
        /// </summary>
        private Task _loadTask;
        /// <summary>
        /// Bumped whenever the source changes, so a load that started on the old source is
        /// discarded instead of showing the old report's pages.
        /// </summary>
        private int _sourceVersion;
        /// <summary>
        /// Last load of report failed
        /// </summary>
        private bool _loadFailed;
        /// <summary>
        /// Left margin; calculated based on size of window & scroll style
        /// </summary>
        private float _leftMargin;

        #region report information

        /// <summary>
        /// Width of page
        /// </summary>
        private float _PageWidth;
        /// <summary>
        /// Height of page
        /// </summary>
        private float _PageHeight;
        private string _ReportDescription;
        private string _ReportAuthor;
        private string _ReportName;
        private IList _errorMsgs;

        #endregion report information

        //private PageDrawing _pd;			// draws the pages of a report

        #region Zoom

        /// <summary>
        /// Zoom factor
        /// </summary>
        private float _zoom;
        private float DpiX;
        private float DpiY;
        private ZoomEnum _zoomMode = ZoomEnum.FitWidth;
        /// <summary>
        /// Right margin: 10 points
        /// </summary>
        private float _leftGap = 10;
        /// <summary>
        /// Left margin: 10 points
        /// </summary>
        private float _rightGap = 10;
        /// <summary>
        /// gap between pages: 10 points
        /// </summary>
        private float _pageGap = 10;

        #endregion

        #region Printing

        /// <summary>
        /// Compensate for non-printable region
        /// </summary>
        private bool _UseTrueMargins = true;

        #endregion Printing

        // Scrollbars
        private ScrollModeEnum _ScrollMode;

        // the main drawing panel


        private string _HighlightText = null;
        // text that should be highlighted when drawn
        private bool _HighlightCaseSensitive = false;
        // highlight text is case insensitive
        private bool _HighlightAll = false;
        // highlight all instances of Highlight text
        private PageItem _HighlightItem = null;
        // page item to highlight

        private bool _ShowParameters = true;
        private bool _ShowDocumentMap = true;
        private int _DocumentMapWidth = 200;
        private TreeView _DocumentMapTree;     // the report's document map, beside the pages; hidden when it has none
        private bool _documentMapNavigating;    // a node is being selected in code, not by the user
        private bool _ShowWaitDialog;           // show the wait dialog, not the progress in the control, when running report

        public RdlViewer()
        {
            // CustomReportItem init 
            RdlEngineConfig.GetCustomReportTypes();

            this.InitializeComponent();
            _DrawPanel.BorderStyle = BorderStyle.None;
            _SourceFileName = null;
            _SourceRdl = null;
            _Parameters = null;             // parameters to run the report
            _pgs = null;                        // the pages of the report to view
            _loadFailed = false;
            _PageWidth = 0;
            _PageHeight = 0;
            _ReportDescription = null;
            _ReportAuthor = null;
            _ReportName = null;
            _zoom = -1;                     // force zoom to be calculated

            // Get our graphics DPI					   
            Graphics g = null;
            try
            {
                g = this.CreateGraphics();
                DpiX = g.DpiX;
                DpiY = g.DpiY;
            }
            catch
            {
                DpiX = DpiY = 96;
            }
            finally
            {
                if (g != null)
                    g.Dispose();
            }

            _ScrollMode = ScrollModeEnum.Continuous;

            // tooltip 
            _vScrollToolTip = new ToolTip();
            _vScrollToolTip.AutomaticDelay = 100;   // .1 seconds
            _vScrollToolTip.AutoPopDelay = 1000;    // 1 second
            _vScrollToolTip.ReshowDelay = 100;      // .1 seconds
            _vScrollToolTip.InitialDelay = 10;      // .01 seconds
            _vScrollToolTip.ShowAlways = false;
            _vScrollToolTip.SetToolTip(_vScroll, "");

            _DrawPanel.Parent = this;

            _DrawPanel.MouseWheel += DrawPanelMouseWheel;

            _ParameterPanel = new ScrollableControl { Name = "_ParameterPanel" };

            _DocumentMapTree = new TreeView();
            _DocumentMapTree.Parent = this;
            _DocumentMapTree.Visible = false;
            _DocumentMapTree.HideSelection = false;
            _DocumentMapTree.AfterSelect += DocumentMapAfterSelect;

            _FindCtl = new RdlViewerFind();
            _FindCtl.Parent = this;
            _FindCtl.Viewer = this;
            _FindCtl.Visible = false;

            this.Layout += RdlViewer_Layout;
            this.SuspendLayout();

            // Must be added in this order for DockStyle to work correctly
            this.Controls.Add(_FindCtl);
            this.Controls.Add(_ParameterPanel);
            BuildChrome();
            ShowState();

            this.ResumeLayout(false);
        }

        public new bool Focus()
        {
            return (this._DrawPanel.Focus());
        }

        /// <summary>
        /// When true printing will compensate for non-printable area of paper
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool UseTrueMargins
        {
            get { return _UseTrueMargins; }
            set { _UseTrueMargins = value; }
        }

        /// <summary>
        /// Show the Wait Dialog when retrieving and rendering report when true. Default false: the
        /// control itself shows that the report is running, with a Cancel button (see
        /// <see cref="ShowProgress"/>); the dialog has none.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowWaitDialog
        {
            get { return _ShowWaitDialog; }
            set { _ShowWaitDialog = value; }
        }

        /// <summary>
        /// True if Parameter panel should be shown. 
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowParameterPanel
        {
            get
            {
                // Was: a blocking Task.Run(LoadPageIfNeeded).GetAwaiter().GetResult() to force the
                // report to load. That froze the UI thread (and re-ran the whole render) whenever
                // one of these was read from a layout / paint / status path -- e.g. dragging the
                // window. Return what is known now; the report loads on paint or via EnsureRendered.
                return _ShowParameters;
            }
            set
            {
                _ShowParameters = value;
                RdlViewer_Layout(this, null);               // re layout based on new report
                if (!value && _state == ViewerState.ParametersRequired)
                {
                    _settled = false;       // nowhere to ask for the values now: the next paint runs it without
                    SetState(ViewerState.Report);
                    _DrawPanel.Invalidate();
                }
                OnViewStateChanged();
            }
        }

        /// <summary>
        /// True when find panel is visible
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowFindPanel
        {
            get
            {
                return _FindCtl.Visible;
            }
            set
            {
                _FindCtl.Visible = value;
                RdlViewer_Layout(this, null);               // re layout based on new report
                OnViewStateChanged();
            }
        }

        /// <summary>
        /// True to show the report's document map (its Label / DocumentMapLabel entries) as a tree
        /// beside the pages. It is shown only when the report has entries. Default true.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowDocumentMap
        {
            get { return _ShowDocumentMap; }
            set
            {
                _ShowDocumentMap = value;
                RdlViewer_Layout(this, null);
                OnViewStateChanged();
            }
        }

        /// <summary>
        /// True when the report being viewed has a document map: whether <see cref="ShowDocumentMap"/>
        /// has anything to show.
        /// </summary>
        public bool HasDocumentMap => _DocumentMapTree.Nodes.Count > 0;

        /// <summary>The width, in pixels, of the document-map panel. Default 200.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int DocumentMapWidth
        {
            get { return _DocumentMapWidth; }
            set
            {
                _DocumentMapWidth = Math.Max(0, value);
                RdlViewer_Layout(this, null);
            }
        }

        /// <summary>
        /// The document map of the report being viewed (see <see cref="Pages.GetDocumentMap"/>);
        /// empty before it is rendered or when it has no labels.
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<DocumentMapEntry> DocumentMap =>
            _pgs?.GetDocumentMap() ?? (System.Collections.Generic.IReadOnlyList<DocumentMapEntry>)System.Array.Empty<DocumentMapEntry>();

        private bool DocumentMapVisible() => _ShowDocumentMap && HasDocumentMap;

        /// <summary>
        /// Causes the find panel to find the next item
        /// </summary>
        public async Task FindNext()
        {
            await _FindCtl.FindNext();
        }

        /// <summary>
        /// The color to use when highlighting the current found item
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color HighlightItemColor
        {
            get { return _DrawPanel.HighlightItemColor; }
            set { _DrawPanel.HighlightItemColor = value; }
        }

        /// <summary>
        /// The color to use when highlighting all
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color HighlightAllColor
        {
            get { return _DrawPanel.HighlightAllColor; }
            set { _DrawPanel.HighlightAllColor = value; }
        }

        /// <summary>
        /// The text to highlight when either HighLightAll is on or the HighLightItem is on.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string HighlightText
        {
            get { return _HighlightText; }
            set
            {
                _HighlightText = value;
                _DrawPanel.Invalidate();    // force redraw
            }
        }

        /// <summary>
        /// When HighlightText has a value; HighlightAll controls whether
        /// all page items with that text will be highlighted
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool HighlightAll
        {
            get { return _HighlightAll; }
            set
            {
                _HighlightAll = value;
                if (_HighlightText != null && _HighlightText.Length > 0)
                    _DrawPanel.Invalidate();    // force redraw when need to
            }
        }

        /// <summary>
        /// When HighlightText has a value; HighlightCaseSensitive controls whether
        /// the comparison is case sensitive.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool HighlightCaseSensitive
        {
            get { return _HighlightCaseSensitive; }
            set
            {
                _HighlightCaseSensitive = value;
                if (_HighlightText != null && _HighlightText.Length > 0)
                    _DrawPanel.Invalidate();    // force redraw when need to
            }
        }

        /// <summary>
        /// When used with HighlightText; HighlightPageItem will only highlight the selected item.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public PageItem HighlightPageItem
        {
            get { return _HighlightItem; }
            set
            {
                _HighlightItem = value;
                _DrawPanel.Invalidate();    // force redraw
            }
        }

        /// <summary>
        /// Returns the number of pages in the report.  0 is returned if no report has been loaded.
        /// </summary>
        public int PageCount
        {
            get
            {
                // Was: a blocking Task.Run(LoadPageIfNeeded).GetAwaiter().GetResult() to force the
                // report to load. That froze the UI thread (and re-ran the whole render) whenever
                // one of these was read from a layout / paint / status path -- e.g. dragging the
                // window. Return what is known now; the report loads on paint or via EnsureRendered.
                if (_pgs == null)
                    return 0;
                else
                    return _pgs.PageCount;
            }
        }

        /// <summary>
        /// Sets/Returns the page currently showing
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int PageCurrent
        {
            get
            {
                if (_pgs == null)
                    return 0;
                if (!_vScroll.Enabled)          // every page is in view: the one last asked for
                    return Math.Min(_pageInView, _pgs.PageCount);
                int pc = (int)(_pgs.PageCount * ((long)_vScroll.Value + PageHeight) / (double)_vScroll.Maximum) + 1;
                if (pc > _pgs.PageCount)
                    pc = _pgs.PageCount;
                return pc;
            }
            set
            {
                if (_pgs == null)
                    return;
                // Contributed by Henrique (h2a) 07/14/2006
                if (value <= _pgs.PageCount && value >= 1)
                {
                    if (!_vScroll.Enabled)      // nothing to scroll to
                    {
                        _pageInView = value;
                        ChangePageEvent();
                        return;
                    }
                    //					_vScroll.Value = (int)((double)_vScroll.Maximum / _pgs.PageCount * (value -1)); 

                    double scrollValue = ((double)_vScroll.Maximum * (value - 1)) / _pgs.PageCount;
                    _vScroll.Value = Math.Min((int)Math.Round(scrollValue), _vScroll.Maximum);

                    ShowPageTip();

                    _DrawPanel.Invalidate();
                    _DrawPanel.Refresh();
                    Refresh();
                    ChangePageEvent();
                }
                else
                    throw new ArgumentOutOfRangeException("PageCurrent", value, String.Format("Value must be between 1 and {0}.", _pgs.PageCount));
            }
        }

        /// <summary>
        /// Gets the report definition.
        /// </summary>
        public async Task<Report> Report()
        {
            await LoadPageIfNeeded();
            return _Report;    
        }

        /// <summary>
        /// Forces the report to get rebuilt especially after changing parameters or data.
        /// </summary>
        public async Task Rebuild()
        {
            // Aulofee customization - start. Code added (2 lines) to avoid to execute twice GetPages and so the SQL query (custo end). 
            if (_pgs == null)
            {
                // Run to be shown: a report that lacks a parameter value asks for it.
                _settled = false;
                await LoadPageIfNeeded(false);

                if (_Report == null && HasSource && _state != ViewerState.Stopped)
                    throw new Exception(Strings.RdlViewer_Error_Report_must_be_loaded_prior_to_Rebuild_being_called);
            }
            else
            {
                await RunAgain();
            }
            _vScroll.Value = 0;
            CalcZoom();
            _DrawPanel.Invalidate();
        }

        /// <summary>
        /// Gets/Sets the ScrollMode.  
        ///		SinglePage: Shows a single page shows in pane.
        ///		Continuous: Shows pages as a continuous vertical column.
        ///		Facing: Shows first page on right side of pane, then alternating
        ///				with single page scrolling.
        ///		ContinuousFacing: Shows 1st page on right side of pane, then alternating 
        ///				with continuous scrolling.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ScrollModeEnum ScrollMode
        {
            get { return _ScrollMode; }
            set
            {
                _ScrollMode = value;
                CalcZoom();
                this._DrawPanel.Invalidate();
            }
        }

        /// <summary>
        /// Enables/Disables the selection tool.  The selection tool allows the user
        /// to select text and images on the display and copy it to the clipboard.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool SelectTool
        {
            get { return _DrawPanel.SelectTool; }
            set
            {
                _DrawPanel.SelectTool = value;
                _bufferKey = null;          // the items that can be selected are found as the page is drawn
                OnViewStateChanged();
            }
        }

        /// <summary>
        /// Returns true when one or more PageItems are selected.
        /// </summary>
        public bool CanCopy
        {
            get { return _DrawPanel.CanCopy; }
        }

        /// <summary>
        /// Copies the current selection (if any) to the clipboard.
        /// </summary>
        public void Copy()
        {
            if (!CanCopy)
                return;

            Image im = _DrawPanel.SelectImage;
            if (im == null)
                Clipboard.SetDataObject(SelectText, true);
            else
            {
                Clipboard.SetImage(im);
                im.Dispose();
            }
        }

        /// <summary>
        /// The contents of the selected text.  Tab separate items on same y coordinate;
        /// newline separate items when y coordinate changes.   Order is based on user
        /// selection order.
        /// </summary>
        public string SelectText
        {
            get
            {
                return _DrawPanel.SelectText;
            }
        }

        /// <summary>
        /// Holds a file name that contains the RDL (Report Specification Language).  Setting
        /// this field will cause a new report to be loaded into the viewer.
        /// SourceFile is mutually exclusive with SourceRdl.  Setting SourceFile will nullify SourceRdl.
        /// </summary>
        public Uri SourceFile
        {
            get
            {
                return _SourceFileName;
            }
        }

        public async Task SetSourceFile(Uri value)
        {
            _SourceFileName = value;
            if (value != null)
            {
                _SourceRdl = null;
                _externalReport = null;
                DetachSubreportHandler();
            }
            SourceChanged();
            if (this.Visible)
            {
                await LoadPageIfNeeded(false);         // force load of report
                this._DrawPanel.Invalidate();
            }
        }

        /// <summary>
        /// Holds the XML source of the report in RDL (Report Specification Language).
        /// SourceRdl is mutually exclusive with SourceFile.  Setting SourceRdl will nullify SourceFile.
        /// </summary>
        public string SourceRdl
        {
            get { return _SourceRdl; }
        }

        public async Task SetSourceRdl(string value)
        {
            _SourceRdl = value;
            if (value != null)
            {
                _SourceFileName = null;
                _externalReport = null;
                DetachSubreportHandler();
            }
            SourceChanged();
            if (this.Visible)
            {
                await LoadPageIfNeeded(false);
                this._DrawPanel.Invalidate();
            }
        }

        /// <summary>
        /// Shows a report the caller has already parsed, for one whose data is pushed in code:
        /// parse the RDL with <see cref="RDLParser"/>, give its data sets their data with
        /// <c>DataSets[name].SetData(...)</c>, then hand it here. The pages are built from it once,
        /// with no second parse and no load without the data first. Like <see cref="SetSourceRdl"/>,
        /// it loads now when the control is visible and on first paint otherwise.
        /// <see cref="Rebuild"/> runs it again, with the data still on it.
        /// Setting <see cref="SetSourceRdl"/> or <see cref="SetSourceFile"/> replaces it.
        /// </summary>
        public async Task SetReport(Report report)
        {
            ArgumentNullException.ThrowIfNull(report);
            if (_subscribedReport != null && !ReferenceEquals(_subscribedReport, report))
                DetachSubreportHandler();
            _externalReport = report;
            _SourceRdl = null;
            _SourceFileName = null;
            SourceChanged();
            if (this.Visible)
            {
                await LoadPageIfNeeded(false);
                this._DrawPanel.Invalidate();
            }
        }

        /// <summary>
        /// Forces the report to load and the view to repaint now, regardless of whether the control
        /// currently reports itself as Visible. <see cref="SetSourceRdl"/> / <see cref="SetSourceFile"/>
        /// skip the load when the control is not Visible, on the theory that the first paint will do
        /// it lazily -- but on the tab switch that reveals a preview pane (notably inside an MDI
        /// child) the control is briefly not-Visible and that first paint never arrives, so the
        /// preview stays blank until Run Report is pressed. Callers that reveal the viewer should
        /// await this straight after setting the source.
        /// </summary>
        public async Task EnsureRendered()
        {
            _settled = false;
            await LoadPageIfNeeded(false);
            _DrawPanel.Invalidate();
        }

        /// <summary>
        /// Do not force report loading 
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string SourceRdlNoLoad
        {
            get { return _SourceRdl; }
            set
            {
                _SourceRdl = value;
                if (value != null)
                {
                    _SourceFileName = null;
                    _externalReport = null;
                    DetachSubreportHandler();
                }
                SourceChanged();
                //if (this.Visible)
                //{
                //    LoadPageIfNeeded();         // force load of report
                //    this._DrawPanel.Invalidate();
                //}
            }
        }

        /// <summary>
        /// Holds the folder to data source reference files when SourceFileName not available.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Folder
        {
            get { return _Folder; }
            set { _Folder = value; }
        }

        /// <summary>
        /// Parameters passed to report when run.  Parameters are separated by '&'.  For example,
        /// OrderID=10023&OrderDate=10/14/2002
        /// Note: these parameters will override the user specified ones.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Parameters
        {
            get
            {
                string result = "";

                // Check for zero to working form designer
                if (_Parameters != null)
                {
                    foreach (KeyValuePair<string, string> kvp in _Parameters)
                    {
                        result += String.Format("{0:s}={1:s};", kvp.Key, kvp.Value);
                    }
                }

                return result.TrimEnd(';');
            }
            set
            {
                SetReportParametersAmpersandSeparated(value);
            }
        }

        #region Parameter setting methods
        public void SetReportParametersAmpersandSeparated(string parameterString)
        {
            _Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ParametersChanged();
            if (String.IsNullOrEmpty(parameterString))
                return;
            String[] prms = parameterString.TrimEnd(';').Split('&');
            foreach (String p in prms)
            {
                int iEq = p.IndexOf("=");
                if (iEq > 0)
                {
                    string name = p.Substring(0, iEq);
                    string val = p.Substring(iEq + 1);
                    _Parameters.Add(name, val);
                }
            }
        }

        public void SetReportParametersAsJson(string jsonParameterString)
        {
            var dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(jsonParameterString);
            SetReportParameters(dict);
        }
        
        public void SetReportParameters(IDictionary<string, string> parameters)
        {
            _Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ParametersChanged();

            foreach (var parameter in parameters)
            {
                _Parameters[parameter.Key] = parameter.Value;
            }
        }

        // A report that waits for its parameters may have them now: the next paint sees.
        private void ParametersChanged()
        {
            if (_state != ViewerState.ParametersRequired)
                return;
            _settled = false;
            _DrawPanel.Invalidate();
            _StatePanel.Invalidate();
        }
        #endregion

        /// <summary>
        /// The height of the report page (in points) as defined within the report.
        /// </summary>
        public float PageHeight
        {
            get
            {
                // Was: a blocking Task.Run(LoadPageIfNeeded).GetAwaiter().GetResult() to force the
                // report to load. That froze the UI thread (and re-ran the whole render) whenever
                // one of these was read from a layout / paint / status path -- e.g. dragging the
                // window. Return what is known now; the report loads on paint or via EnsureRendered.
                return _PageHeight;
            }
        }

        /// <summary>
        /// The width of the report page (in points) as defined within the report.
        /// </summary>
        public float PageWidth
        {
            get
            {
                // Was: a blocking Task.Run(LoadPageIfNeeded).GetAwaiter().GetResult() to force the
                // report to load. That froze the UI thread (and re-ran the whole render) whenever
                // one of these was read from a layout / paint / status path -- e.g. dragging the
                // window. Return what is known now; the report loads on paint or via EnsureRendered.
                return _PageWidth;
            }
        }

        /// <summary>
        /// Description of the report.
        /// </summary>
        public string ReportDescription
        {
            get
            {
                // Was: a blocking Task.Run(LoadPageIfNeeded).GetAwaiter().GetResult() to force the
                // report to load. That froze the UI thread (and re-ran the whole render) whenever
                // one of these was read from a layout / paint / status path -- e.g. dragging the
                // window. Return what is known now; the report loads on paint or via EnsureRendered.
                return _ReportDescription;
            }
        }

        /// <summary>
        /// Author of the report.
        /// </summary>
        public string ReportAuthor
        {
            get
            {
                // Was: a blocking Task.Run(LoadPageIfNeeded).GetAwaiter().GetResult() to force the
                // report to load. That froze the UI thread (and re-ran the whole render) whenever
                // one of these was read from a layout / paint / status path -- e.g. dragging the
                // window. Return what is known now; the report loads on paint or via EnsureRendered.
                return _ReportAuthor;
            }
        }

        /// <summary>
        /// Name of the report.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string ReportName
        {
            get
            {
                return _ReportName;
            }
            set { _ReportName = value; }
        }

        /// <summary>
        /// Zoom factor.  For example, .5 is a 50% reduction, 2 is 200% increase.
        /// Setting this value will force ZoomMode to UseZoom.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public float Zoom
        {
            get { return _zoom; }
            set
            {
                _zoom = value;
                this._zoomMode = ZoomEnum.UseZoom;
                CalcZoom();         // this adjust any scrolling issues
                this._DrawPanel.Invalidate();
                OnViewStateChanged();
            }
        }

        /// <summary>
        /// ZoomMode.  Optionally, allows zoom to dynamically change depending on pane size.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ZoomEnum ZoomMode
        {
            get { return _zoomMode; }
            set
            {
                _zoomMode = value;
                CalcZoom();             // force zoom calculation
                this._DrawPanel.Invalidate();
                OnViewStateChanged();
            }
        }

        // Printing goes through Majorsilence.Forms.Printing.PrintDocument: its PrintPage handler is
        // handed the same Majorsilence.Forms.Graphics the screen paints with (in hundredths of an
        // inch), so each page is drawn by PageDrawing exactly as it is on screen, and the document
        // reaches the operating system's printing (the Windows spooler, CUPS on macOS and Linux).
        private int printCurrentPage;   // zero-based page the next PrintPage draws
        private int printEndPage;       // zero-based last page of the job

        /// <summary>
        /// Creates a <see cref="PrintDocument"/> for this report: named after it, with its page range
        /// limits, and with the report's own paper size and orientation.
        /// </summary>
        public async Task<PrintDocument> CreatePrintDocument()
        {
            await LoadPageIfNeeded();
            ThrowIfStopped();

            var pd = new PrintDocument();
            string name = SourceFile != null ? Path.GetFileNameWithoutExtension(SourceFile.LocalPath) : ReportName;
            pd.DocumentName = string.IsNullOrWhiteSpace(name) ? "Report" : name;

            int pageCount = _pgs?.PageCount ?? 0;
            pd.PrinterSettings.MinimumPage = 1;
            pd.PrinterSettings.MaximumPage = Math.Max(1, pageCount);
            pd.PrinterSettings.FromPage = 1;
            pd.PrinterSettings.ToPage = Math.Max(1, pageCount);

            if (_pgs != null && _pgs.PageWidth > 0 && _pgs.PageHeight > 0)
            {
                // The paper is the sheet (portrait); Landscape turns the drawing onto it. The printer is
                // asked for this paper only when it lists a matching size, otherwise it uses its default.
                int width = (int)Math.Round(_pgs.PageWidth * 100 / 72f);     // points to hundredths of an inch
                int height = (int)Math.Round(_pgs.PageHeight * 100 / 72f);
                bool landscape = width > height;
                pd.DefaultPageSettings.PaperSize = landscape
                    ? new PaperSize("Custom", height, width)
                    : new PaperSize("Custom", width, height);
                pd.DefaultPageSettings.Landscape = landscape;
                pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);   // the report carries its own margins
            }
            return pd;
        }

        /// <summary>
        /// Shows the print dialog for this report and prints it when the user chooses Print. In the browser
        /// the report is made into a PDF and the dialog is the browser's own.
        /// </summary>
        /// <param name="owner">The window the dialog belongs to.</param>
        /// <returns>True when the report was printed; false when the dialog was cancelled. The browser does
        /// not say which it was: true there means its dialog was opened.</returns>
        /// <exception cref="InvalidPrinterException">The printer refused the job.</exception>
        /// <exception cref="OperationCanceledException">The user cancelled the run of the report this waited for.</exception>
        public async Task<bool> PrintWithDialog(Form owner)
        {
            if (OperatingSystem.IsBrowser())
            {
                using var pdf = new MemoryStream();
                await SaveAs(pdf, OutputPresentationType.PDF);
                await BrowserPage.PrintPdfAsync(pdf.ToArray());
                return true;
            }

            using PrintDocument pd = await CreatePrintDocument();
            using var dlg = new PrintDialog
            {
                Document = pd,
                AllowSomePages = true,
                AllowCurrentPage = true,
            };
            if (await dlg.ShowDialogAsync(owner) != DialogResult.OK)
            {
                return false;
            }
            await Print(pd);
            return true;
        }

        /// <summary>
        /// Print the report to the printer, page range and copies in the document's PrinterSettings.
        /// </summary>
        /// <exception cref="InvalidPrinterException">The printer refused the job.</exception>
        public async Task Print(PrintDocument pd)
        {
            await LoadPageIfNeeded();
            ThrowIfStopped();
            if (_pgs == null || _pgs.PageCount == 0)
            {
                return;
            }

            int last = _pgs.PageCount - 1;
            switch (pd.PrinterSettings.PrintRange)
            {
                case PrintRange.SomePages:
                    printCurrentPage = Math.Clamp(pd.PrinterSettings.FromPage - 1, 0, last);
                    printEndPage = Math.Clamp(pd.PrinterSettings.ToPage - 1, printCurrentPage, last);
                    break;
                case PrintRange.CurrentPage:
                    printCurrentPage = printEndPage = Math.Clamp(PageCurrent - 1, 0, last);
                    break;
                case PrintRange.Selection:      // as before: the page named by FromPage
                    printCurrentPage = printEndPage = Math.Clamp(pd.PrinterSettings.FromPage - 1, 0, last);
                    break;
                default:
                    printCurrentPage = 0;
                    printEndPage = last;
                    break;
            }

            // Copies and collation are passed to the printer with the job, so it is printed once.
            pd.PrintPage += PrintPage;
            try
            {
                pd.Print();
            }
            finally
            {
                pd.PrintPage -= PrintPage;
                _DrawPanel.Invalidate();    // printing borrowed the panel's drawing state
            }
        }

        private void PrintPage(object sender, PrintPageEventArgs e)
        {
            var r = new System.Drawing.Rectangle(0, 0, int.MaxValue, int.MaxValue);

            // Account for the non-printable area of the paper. PrintableArea is in hundredths of an
            // inch; Draw works in the Graphics' pixels.
            PointF pageOffset = PointF.Empty;
            if (UseTrueMargins && _Report != null)
            {
                float x = e.PageSettings.PrintableArea.X * e.Graphics.DpiX / 100f;
                float y = e.PageSettings.PrintableArea.Y * e.Graphics.DpiY / 100f;
                float lm = _Report.LeftMarginPoints * e.Graphics.DpiX / 72f;
                float tm = _Report.TopMarginPoints * e.Graphics.DpiY / 72f;
                if (x > lm)      // the report's margin is inside the hardware margin
                    x = 0;
                if (y > tm)
                    y = 0;
                pageOffset = new PointF(-x, -y);
            }

            RunSynchronously(() => _DrawPanel.Draw(e.Graphics, printCurrentPage, r, false, pageOffset));

            printCurrentPage++;
            e.HasMorePages = printCurrentPage <= printEndPage;
        }

        // PrintPage is synchronous, PageDrawing.Draw is not (an HTML text box can fetch an image). With
        // no synchronization context a continuation resumes on the thread pool rather than queueing
        // for the UI thread this call is blocking, which would never come.
        private static void RunSynchronously(Func<Task> work)
        {
            SynchronizationContext context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                work().GetAwaiter().GetResult();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(context);
            }
        }


        /// <summary>
        /// Save the file.  The extension determines the type of file to save.
        /// </summary>
        /// <param name="FileName">Name of the file to be saved to.</param>
        /// <param name="type">Type of file to save.  Should be "pdf", "xml", "html", "mhtml", "csv", "rtf", "excel", "tif".</param>
        /// <summary>
        /// Save the file.  The extension determines the type of file to save.
        /// </summary>
        /// <param name="FileName">Name of the file to be saved to.</param>
        /// <param name="type">Type of file to save.  Should be "pdf", "xml", "html", "mhtml", "csv", "rtf", "excel", "tif".</param>
        /// <param name="security">Optional PDF encryption settings (password, permissions). Ignored for non-PDF output.</param>
        /// <param name="signature">Optional PKCS#7 digital signature to embed. Ignored for non-PDF output.</param>
        /// <exception cref="OperationCanceledException">The user cancelled the run of the report this waited for.</exception>
        public async Task SaveAs(string FileName, Majorsilence.Reporting.Rdl.OutputPresentationType type,
            PdfSecurity? security = null, PdfSignatureOptions? signature = null)
        {
            await LoadPageIfNeeded();
            ThrowIfStopped();
            await PendingWork(_Report);

            OneFileStreamGen sg = new OneFileStreamGen(FileName, true); // overwrite with this name
            if (!(type == OutputPresentationType.PDF || type == OutputPresentationType.PDFOldStyle ||
                type == OutputPresentationType.TIF || type == OutputPresentationType.TIFBW ||
                type == OutputPresentationType.SVG || type == OutputPresentationType.PPTX))
            {
                var ld = await GetParameters();        // split parms into dictionary
                await _Report.RunGetData(ld);                     // obtain the data (again)
            }
            try
            {
                switch (type)
                {
                    case OutputPresentationType.PDF:
                        _Report.ItextPDF = true;
                        await _Report.RunRenderPdf(sg, _pgs, security, signature);
                        break;
                    case OutputPresentationType.PDFOldStyle:
                        _Report.ItextPDF = false;
                        await _Report.RunRenderPdf(sg, _pgs, security, signature);
                        break;
                    case OutputPresentationType.TIF:
                        await _Report.RunRenderTif(sg, _pgs, true);
                        break;
                    case OutputPresentationType.TIFBW:
                        await _Report.RunRenderTif(sg, _pgs, false);
                        break;
                    case OutputPresentationType.SVG:    // one file per page: name.svg, name2.svg, ...
                        await _Report.RunRenderSvg(sg, _pgs);
                        break;
                    case OutputPresentationType.PPTX:   // one slide per page
                        await _Report.RunRenderPptx(sg, _pgs);
                        break;
                    case OutputPresentationType.CSV:
                        await _Report.RunRender(sg, OutputPresentationType.CSV);
                        break;
                    case OutputPresentationType.RTF:
                        await _Report.RunRender(sg, OutputPresentationType.RTF);
                        break;
                    case OutputPresentationType.Word:
                        await _Report.RunRender(sg, OutputPresentationType.Word);
                        break;
                    case OutputPresentationType.ExcelTableOnly:
                        await _Report.RunRender(sg, OutputPresentationType.ExcelTableOnly);
                        break;
                    case OutputPresentationType.Excel2007:
                        await _Report.RunRender(sg, OutputPresentationType.Excel2007);
                        break;
                    case OutputPresentationType.XML:
                        await _Report.RunRender(sg, OutputPresentationType.XML);
                        break;
                    case OutputPresentationType.HTML:
                        await _Report.RunRender(sg, OutputPresentationType.HTML);
                        break;
                    case OutputPresentationType.MHTML:
                        await _Report.RunRender(sg, OutputPresentationType.MHTML);
                        break;
                    default:
                        throw new Exception(Strings.RdlViewer_Error_UnsupportedExtension);
                }
            }
            finally
            {
                if (sg != null)
                {
                    sg.CloseMainStream();
                }


            }
            return;
        }

        /// <summary>
        /// Saves the report to a stream, which stays open: for a file the platform gives no path, as in the browser.
        /// </summary>
        /// <param name="stream">Where the report is written.</param>
        /// <param name="type">Type of file to save.</param>
        /// <param name="security">Optional PDF encryption settings (password, permissions). Ignored for non-PDF output.</param>
        /// <param name="signature">Optional PKCS#7 digital signature to embed. Ignored for non-PDF output.</param>
        /// <exception cref="NotSupportedException">The report takes more than one file in this format (SVG with
        /// several pages, HTML with pictures).</exception>
        /// <exception cref="OperationCanceledException">The user cancelled the run of the report this waited for.</exception>
        public async Task SaveAs(Stream stream, Majorsilence.Reporting.Rdl.OutputPresentationType type,
            PdfSecurity? security = null, PdfSignatureOptions? signature = null)
        {
            ArgumentNullException.ThrowIfNull(stream);
            // By way of a folder of its own, which shows whether the renderer needed more than the one file.
            string folder = Path.Combine(Path.GetTempPath(), "rdlviewer-" + Guid.NewGuid().ToString("N"));
            PickedFiles.CreatePrivateFolder(folder);
            try
            {
                string file = Path.Combine(folder, "report." + type.ToString().ToLowerInvariant());
                await SaveAs(file, type, security, signature);
                if (Directory.GetFileSystemEntries(folder).Length > 1)
                    throw new NotSupportedException(Strings.Viewer_SeveralFiles);
                using FileStream saved = File.OpenRead(file);
                await saved.CopyToAsync(stream);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        /// <summary>
        /// Finds the first instance of the search string.
        /// </summary>
        /// <param name="search"></param>
        /// <returns>null if not found</returns>
        public async Task<PageItem> Find(string search)
        {
            return await Find(search, null, RdlViewerFinds.None);
        }

        /// <summary>
        /// Find locates the next string after the passed location.  Use ScrollToPageItem to then
        /// reposition the Viewer on that item
        /// </summary>
        /// <param name="search">Text to search for</param>
        /// <param name="position">PageItem after which to start search.  null starts at beginning</param>
        /// <param name="options">Multiple options can be or'ed together.</param>
        /// <returns>null if not found</returns>
        public async Task<PageItem> Find(string search, PageItem position, RdlViewerFinds options)
        {
            await LoadPageIfNeeded();

            if (_pgs == null || _pgs.Count == 0)       // no report nothing to find
                return null;

            // initialize the loop direction and starting point
            int increment;
            int sPage;
            int sItem;
            if (((options & RdlViewerFinds.Backward) == RdlViewerFinds.Backward))
            {   // set to backward direction
                increment = -1;                 // go backwards
                sPage = _pgs.PageCount - 1;     // start at last page
                sItem = _pgs[sPage].Count - 1;  // start at bottom of last page
            }
            else
            {   // set to forward direction
                increment = 1;
                sPage = 0;
                sItem = 0;
            }

            bool bFirst = true;
            if (position != null)
            {
                sPage = position.Page.PageNumber - 1;   // start on same page as current
                sItem = position.ItemNumber + increment;  //   but on the item after/before the current one
            }

            if (!((options & RdlViewerFinds.MatchCase) == RdlViewerFinds.MatchCase))
                search = search.ToLower();          // should use Culture!!! todo

            PageItem found = null;
            for (int pi = sPage; pi < _pgs.Count && found == null && pi >= 0; pi = pi + increment)
            {
                Page p = _pgs[pi];
                if (bFirst)         // The first time sItem is already set
                    bFirst = false;
                else
                {
                    if (increment < 0)  // we're going backwards?
                        sItem = p.Count - 1;    // yes, start at bottom of page
                    else
                        sItem = 0;              // no, start at top of page
                }
                for (int pii = sItem; pii < p.Count && found == null && pii >= 0; pii = pii + increment)
                {
                    PageText pt = p[pii] as PageText;
                    if (pt == null)
                        continue;

                    if ((options & RdlViewerFinds.MatchCase) == RdlViewerFinds.MatchCase)
                    {
                        if (pt.Text.Contains(search))
                            found = pt;
                    }
                    else
                    {
                        if (pt.Text.ToLower().Contains(search))
                            found = pt;
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// Counts the matches of a search as <see cref="Find(string, PageItem, RdlViewerFinds)"/> finds
        /// them, on the pages there are; <c>Index</c> is where <paramref name="current"/> comes among
        /// them, counting from 1 (0 when it is not one).
        /// </summary>
        internal (int Index, int Count) CountMatches(string search, PageItem current, bool matchCase)
        {
            int index = 0, count = 0;
            if (_pgs == null || string.IsNullOrEmpty(search))
                return (index, count);
            string sought = matchCase ? search : search.ToLower();
            foreach (Page page in _pgs)
            {
                foreach (PageItem item in page)
                {
                    if (item is not PageText text || !(matchCase ? text.Text : text.Text.ToLower()).Contains(sought))
                        continue;
                    count++;
                    if (ReferenceEquals(item, current))
                        index = count;
                }
            }
            return (index, count);
        }

        // The pages shown, and the document map built from them.
        private void SetViewedPages(Pages pgs)
        {
            _DrawPanel.Pgs = pgs;
            _pageInView = 1;
            _HighlightItem = null;          // it was on the pages before
            _FindCtl.PagesChanged();
            _Thumbnails.Pages = _ShowThumbnails ? pgs : null;
            BuildDocumentMap(pgs);
        }

        private void BuildDocumentMap(Pages pgs)
        {
            bool wasVisible = _DocumentMapTree.Visible;
            _DocumentMapTree.Nodes.Clear();
            if (pgs != null)
            {
                foreach (DocumentMapNode n in DocumentMapNode.Build(pgs.GetDocumentMap()))
                    _DocumentMapTree.Nodes.Add(DocumentMapTreeNode(n));
                _DocumentMapTree.ExpandAll();
            }
            if (wasVisible != DocumentMapVisible())
                RdlViewer_Layout(this, null);
        }

        private static TreeNode DocumentMapTreeNode(DocumentMapNode n)
        {
            var node = new TreeNode(n.Entry.Label) { Tag = n.Entry };
            foreach (DocumentMapNode child in n.Children)
                node.Nodes.Add(DocumentMapTreeNode(child));
            return node;
        }

        private async void DocumentMapAfterSelect(object sender, TreeViewEventArgs e)
        {
            if (_documentMapNavigating || e.Node?.Tag is not DocumentMapEntry entry)
                return;
            await ScrollToDocumentMapEntry(entry);
        }

        /// <summary>
        /// Scrolls the pages so the item a document-map entry points at is at the top of the view,
        /// as clicking its node in the document map does.
        /// </summary>
        public async Task ScrollToDocumentMapEntry(DocumentMapEntry entry)
        {
            await LoadPageIfNeeded();
            if (entry == null || _pgs == null || entry.PageIndex < 0 || entry.PageIndex >= _pgs.PageCount)
                return;

            // Page p is drawn from p * (page height + gap) + gap down (PageDrawing.Draw); a gap's
            // worth above the item is left showing.
            float top = entry.PageIndex * (_pgs.PageHeight + _pageGap) + entry.Y;
            int maxV = Math.Max(_vScroll.Minimum, _vScroll.Maximum - _DrawPanel.Height);
            _vScroll.Value = Math.Min(Math.Max(PixelsY(Math.Max(0, top)), _vScroll.Minimum), Math.Min(maxV, _vScroll.Maximum));
            SetScrollControlsV();
            OnVScroll(_vScroll, new ScrollEventArgs(ScrollEventType.ThumbPosition, _vScroll.Maximum + 1)); // position is intentionally wrong

            // Horizontally only when the item's left is out of view.
            int left = PixelsX(entry.X + _leftMargin);
            if (!(_hScroll.Value <= left && left < _hScroll.Value + _DrawPanel.Width / this.Zoom))
            {
                int maxH = Math.Max(_hScroll.Minimum, _hScroll.Maximum - _DrawPanel.Width);
                _hScroll.Value = Math.Min(Math.Max(left, _hScroll.Minimum), Math.Min(maxH, _hScroll.Maximum));
                SetScrollControlsH();
                OnHScroll(_hScroll, new ScrollEventArgs(ScrollEventType.ThumbPosition, _hScroll.Maximum + 1));
            }
        }

        public async Task ScrollToPageItem(PageItem pi)
        {
            await LoadPageIfNeeded();
            if (_pgs == null || _pgs.PageCount <= 0)    // nothing to scroll to
                return;

            int sPage = 0;
            int sItem = 0;
            int itemVerticalOffset = 0;
            int itemHorzOffset = 0;
            int height = 0;
            int width = 0;
            if (pi != null)
            {
                sPage = pi.Page.PageNumber - 1;
                sItem = pi.ItemNumber;
                RectangleF rect = new RectangleF(PixelsX(pi.X + _leftMargin),
                                      PixelsY(pi.Y),
                                      PixelsX(pi.W),
                                      PixelsY(pi.H));
                itemVerticalOffset = (int)(rect.Top);
                itemHorzOffset = (int)rect.Left;
                width = (int)rect.Width;
                height = (int)(rect.Height);
            }

            // set the vertical scroll
            int scroll = (int)((double)_vScroll.Maximum * sPage / _pgs.PageCount) + itemVerticalOffset;

            // do we need to scroll vertically?
            if (!(_vScroll.Value <= scroll && _vScroll.Value + _DrawPanel.Height / this.Zoom >= scroll + height))
            {   // item isn't on visible part of window; force scroll
                int maxScroll = Math.Max(_vScroll.Minimum, _vScroll.Maximum - _DrawPanel.Height);
                _vScroll.Value = Math.Min(Math.Max(scroll, _vScroll.Minimum), Math.Min(maxScroll, _vScroll.Maximum));
                SetScrollControlsV();
                ScrollEventArgs sa = new ScrollEventArgs(ScrollEventType.ThumbPosition, _vScroll.Maximum + 1); // position is intentionally wrong
                OnVScroll(_vScroll, sa);
            }

            // set the horizontal scroll
            scroll = itemHorzOffset;

            // do we need to scroll horizontally?
            if (!(_hScroll.Value <= scroll && _hScroll.Value + _DrawPanel.Width / this.Zoom >= scroll + width))
            {   // item isn't on visible part of window; force scroll
                int maxScroll = Math.Max(_hScroll.Minimum, _hScroll.Maximum - _DrawPanel.Width);
                _hScroll.Value = Math.Min(Math.Max(scroll, _hScroll.Minimum), Math.Min(maxScroll, _hScroll.Maximum));
                SetScrollControlsH();
                ScrollEventArgs sa = new ScrollEventArgs(ScrollEventType.ThumbPosition, _hScroll.Maximum + 1); // position is intentionally wrong
                OnHScroll(_hScroll, sa);
            }
        }

        private Bitmap _buffer;
        // The view state _buffer was rendered for. A paint whose state matches just blits the
        // cached bitmap; only a real change (report, zoom, scroll, size, highlight) re-runs the
        // (expensive, async) page render. The old code disposed _buffer after every single paint
        // and re-rendered on the next one, so spurious repaints -- of which Avalonia raises many,
        // e.g. every frame while an MDI child is dragged -- turned into a full report re-render
        // loop that starved the drag and pegged the UI thread.
        private (object Pgs, float Zoom, int H, int V, int W, int Ht, object HiItem,
                 string HiText, bool HiCase, bool HiAll)? _bufferKey;
        private bool _renderInProgress;

        private (object, float, int, int, int, int, object, string, bool, bool) CurrentRenderKey()
            => (_pgs, _zoom, _hScroll.Value, _vScroll.Value,
                Math.Max(1, _DrawPanel.Width), Math.Max(1, _DrawPanel.Height),
                _HighlightItem, _HighlightText, _HighlightCaseSensitive, _HighlightAll);

        private async void DrawPanelPaint(object sender, Majorsilence.Forms.PaintEventArgs e)
        {
            // the page render below awaits; carry this paint's ThemeScope into it
            ChromeColors.SetRenderScope(ThemeScope.Current);
            using (var ground = new SolidBrush(PageGround()))
                e.Graphics.FillRectangle(ground, 0, 0, _DrawPanel.Width, _DrawPanel.Height);
            if (_pgs == null && _settled)
                return;                 // no pages, and it is known why: the state panel says
            try         // never want to die in here
            {
                var key = CurrentRenderKey();

                if (_buffer != null && _bufferKey.HasValue && _bufferKey.Value.Equals(key))
                {
                    e.Graphics.DrawImage(_buffer, 0, 0);   // nothing changed -- blit the cache
                    return;
                }

                if (_buffer != null)
                    e.Graphics.DrawImage(_buffer, 0, 0);   // show the stale frame while we re-render

                if (_renderInProgress)
                    return;                                // a render is already queued; don't stack them

                _renderInProgress = true;
                try
                {
                    await LoadPageIfNeeded(false);        // make sure we have something to show
                    if (_pgs == null || IsDisposed)
                        return;

                    if (_zoom < 0)
                        CalcZoom();             // new report or resize client requires new zoom factor

                    // Re-read: LoadPageIfNeeded / CalcZoom above may have moved zoom or scroll.
                    key = CurrentRenderKey();

                    var next = new Bitmap(Math.Max(1, _DrawPanel.Width), Math.Max(1, _DrawPanel.Height));
                    using (Graphics g = Graphics.FromImage(next))
                    {
                        using (var ground = new SolidBrush(PageGround()))
                            g.FillRectangle(ground, 0, 0, next.Width, next.Height);
                        await _DrawPanel.Draw(g, _zoom, _leftMargin, _pageGap,
                                PointsX(_hScroll.Value), PointsY(_vScroll.Value),
                                new System.Drawing.Rectangle(0, 0, next.Width, next.Height),
                                _HighlightItem, _HighlightText, _HighlightCaseSensitive, _HighlightAll);
                    }

                    _buffer?.Dispose();
                    _buffer = next;
                    _bufferKey = key;
                }
                finally
                {
                    _renderInProgress = false;
                }

                _DrawPanel.Invalidate();       // paint again -- this time the cache blits
                ChangePageEvent();             // however it came to be another page (a key, a resize)
            }
            catch (Exception) when (_state == ViewerState.Error)
            {
                // the report could not be loaded; the state panel says why
            }
            catch (Exception ex)
            {   // don't want to kill process if we die
                using (Font font = new Font("Arial", 8))
                using (var brush = new SolidBrush(ChromeColors.Text))
                    e.Graphics.DrawString(ex.Message + "\r\n" + ex.StackTrace, font, brush, 0, 0);
            }
        }

        // Behind the pages: the host's own BackColor when it gave the viewer one.
        private System.Drawing.Color PageGround() =>
            Style.BackgroundColor is { } own ? ChromeColors.FromToken(own) : Shell.ChromePalette.Ground;

        private void DrawPanelResize(object sender, EventArgs e)
        {
            CalcZoom();                         // calc zoom
            _DrawPanel.Invalidate();
        }

        private float POINTSIZEF = 72.27f;

        private float PointsX(float x)      // pixels to points
        {
            return x * POINTSIZEF / DpiX;
        }

        private float PointsY(float y)
        {
            return y * POINTSIZEF / DpiY;
        }

        private int PixelsX(float x)        // points to pixels
        {
            int r = (int)((double)x * DpiX / POINTSIZEF);
            if (r == 0 && x > .0001f)
                r = 1;
            return r;
        }

        private int PixelsY(float y)
        {
            int r = (int)((double)y * DpiY / POINTSIZEF);
            if (r == 0 && y > .0001f)
                r = 1;
            return r;
        }

        private void CalcZoom()
        {
            switch (_zoomMode)
            {
                case ZoomEnum.UseZoom:
                    if (_zoom <= 0)			// normalize invalid values
                        _zoom = 1;
                    break;                  // nothing to calculate
                case ZoomEnum.FitWidth:
                    CalcZoomFitWidth();
                    break;
                case ZoomEnum.FitPage:
                    CalcZoomFitPage();
                    break;
            }
            if (_zoom <= 0)
                _zoom = 1;
            float w = PointsX(_DrawPanel.Width);    // convert to points

            if (w > (this._PageWidth + _leftGap + _rightGap) * _zoom)
                _leftMargin = ((w - (this._PageWidth + _leftGap + _rightGap) * _zoom) / 2) / _zoom;
            else
                _leftMargin = _leftGap;
            if (_leftMargin < 0)
                _leftMargin = 0;
            SetScrollControls();            // zoom affects the scroll bars
            return;
        }

        private void CalcZoomFitPage()
        {
            try
            {
                float w = PointsX(_DrawPanel.Width);    // convert to points
                float h = PointsY(_DrawPanel.Height);
                float xratio = w / (this._PageWidth + _leftGap + _rightGap);
                float yratio = h / (this._PageHeight + this._pageGap + this._pageGap);
                _zoom = Math.Min(xratio, yratio);
            }
            catch
            {
                _zoom = 1;          // shouldn't ever happen but this routine must never throw exception
            }
        }

        private void CalcZoomFitWidth()
        {
            try
            {
                float w = PointsX(_DrawPanel.Width);    // convert to points
                float h = PointsY(_DrawPanel.Height);
                _zoom = w / (this._PageWidth + _leftGap + _rightGap);

            }
            catch
            {
                _zoom = 1;          // shouldn't ever happen but this routine must never throw exception
            }
        }

        // Takes the page size, description and parameters from a loaded report and forwards its
        // subreport data requests to SubreportDataRetrieval.
        private async Task<Report> UseReport(Report r)
        {
            _PageWidth = r.PageWidthPoints;
            _PageHeight = r.PageHeightPoints;
            _ReportDescription = r.Description;
            _ReportAuthor = r.Author;
            if (UserID != null)
                r.UserID = UserID;
            if (ExternalImageResolver != null)
                r.ExternalImageResolver = ExternalImageResolver;
            // A report given to SetReport can be loaded more than once; forward each request once.
            DetachSubreportHandler();
            r.SubreportDataRetrieval += r_SubreportDataRetrieval;
            _subscribedReport = r;
            await ParametersBuildAsync(r);
            return r;
        }

        private void DetachSubreportHandler()
        {
            if (_subscribedReport != null)
            {
                _subscribedReport.SubreportDataRetrieval -= r_SubreportDataRetrieval;
                _subscribedReport = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _attempt?.Abandon();
                _progressTimer?.Dispose();
                _toolTip?.Dispose();
                DetachSubreportHandler();
            }
            base.Dispose(disposing);
        }

        void r_SubreportDataRetrieval(object sender, SubreportDataRetrievalEventArgs e)
        {
            // The engine does not resume on the UI thread after an await (ConfigureAwait(false)), but
            // applications handle this event expecting the UI thread. The UI thread is awaiting, not
            // blocked, so handing the call to it here cannot deadlock.
            if (InvokeRequired)
                Invoke(new Action(() => RaiseSubreportDataRetrieval(e)));
            else
                RaiseSubreportDataRetrieval(e);
        }

        void RaiseSubreportDataRetrieval(SubreportDataRetrievalEventArgs e)
        {
            if (this.SubreportDataRetrieval != null)
                SubreportDataRetrieval(this, e);
        }

        private string GetReportEmptyMsg()
        {
            string prog = "<Report><Width>8.5in</Width><Body><Height>1in</Height><ReportItems><Textbox><Value></Value><Style><FontWeight>Bold</FontWeight></Style><Height>.3in</Height><Width>5 in</Width></Textbox></ReportItems></Body></Report>";
            return prog;
        }

        private string GetReportErrorMsg()
        {
            string data1 = @"<?xml version='1.0' encoding='UTF-8'?>
<Report> 
	<LeftMargin>.4in</LeftMargin><Width>8.5in</Width>
	<Author></Author>
	<DataSources>
		<DataSource Name='DS1'>
			<ConnectionProperties> 
				<DataProvider>xxx</DataProvider>
				<ConnectString></ConnectString>
			</ConnectionProperties>
		</DataSource>
	</DataSources>
	<DataSets>
		<DataSet Name='Data'>
			<Query>
				<DataSourceName>DS1</DataSourceName>
			</Query>
			<Fields>
				<Field Name='Error'> 
					<DataField>Error</DataField>
					<TypeName>String</TypeName>
				</Field>
			</Fields>";

            string data2 = @"
		</DataSet>
	</DataSets>
	<PageHeader>
		<Height>1 in</Height>
		<ReportItems>
			<Textbox><Top>.1in</Top><Value>" + System.Security.SecurityElement.Escape(ReportingBranding.Current.EffectiveProductName) + @"</Value><Style><FontSize>18pt</FontSize><FontWeight>Bold</FontWeight></Style></Textbox>
			<Textbox><Top>.1in</Top><Left>4.25in</Left><Value>=Globals!ExecutionTime</Value><Style><Format>dddd, MMMM dd, yyyy hh:mm:ss tt</Format><FontSize>12pt</FontSize><FontWeight>Bold</FontWeight></Style></Textbox>
			<Textbox><Top>.5in</Top><Value>Errors processing report</Value><Style><FontSize>12pt</FontSize><FontWeight>Bold</FontWeight></Style></Textbox>
		</ReportItems>
	</PageHeader>
	<Body><Height>3 in</Height>
		<ReportItems>
			<Table>
				<Style><BorderStyle>Solid</BorderStyle></Style>
				<TableColumns>
					<TableColumn><Width>7 in</Width></TableColumn>
				</TableColumns>
				<Header>
					<TableRows>
						<TableRow>
							<Height>15 pt</Height>
							<TableCells>
								<TableCell>
									<ReportItems><Textbox><Value>Messages</Value><Style><FontWeight>Bold</FontWeight></Style></Textbox></ReportItems>
								</TableCell>
							</TableCells>
						</TableRow>
					</TableRows>
					<RepeatOnNewPage>true</RepeatOnNewPage>
				</Header>
				<Details>
					<TableRows>
						<TableRow>
							<Height>12 pt</Height>
							<TableCells>
								<TableCell>
									<ReportItems><Textbox Name='ErrorMsg'><Value>=Fields!Error.Value</Value><CanGrow>true</CanGrow></Textbox></ReportItems>
								</TableCell>
							</TableCells>
						</TableRow>
					</TableRows>
				</Details>
			</Table>
		</ReportItems>
	</Body>
</Report>";

            StringBuilder sb = new StringBuilder(data1, data1.Length + data2.Length + 1000);
            // Build out the error messages
            sb.Append("<Rows>");
            foreach (string msg in _errorMsgs)
            {
                if (msg == null)
                    continue;
                sb.Append("<Row><Error>");
                string newmsg = msg.Replace("&", @"&amp;");
                newmsg = newmsg.Replace("<", @"&lt;");
                sb.Append(newmsg);
                sb.Append("</Error></Row>");
            }
            sb.Append("</Rows>");
            sb.Append(data2);
            return sb.ToString();
        }

        private async Task<IDictionary> GetParameters()
        {
            if (_Report != null && _Report.UserReportParameters != null && _Report.UserReportParameters.Count > 0)
            {
                Dictionary<string, object> runtimeParams = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (UserReportParameter urp in _Report.UserReportParameters)
                {
                    // Honor programmatically-set parameters over runtime/default values.
                    // Case-insensitive lookup so callers don't need to match RDL casing exactly.
                    if (_Parameters != null && _Parameters.ContainsKey(urp.Name))
                        runtimeParams[urp.Name] = _Parameters[urp.Name];
                    else
                        runtimeParams[urp.Name] = await urp.GetValueAsync();
                }
                // Merge any extra _Parameters entries not covered by UserReportParameters
                if (_Parameters != null)
                {
                    foreach (KeyValuePair<string, string> kvp in _Parameters)
                    {
                        if (!runtimeParams.ContainsKey(kvp.Key))
                            runtimeParams[kvp.Key] = kvp.Value;
                    }
                }
                return runtimeParams;
            }
            return _Parameters;
        }

        private void SetParameterValue(String key, String value)
        {
            if (_Parameters == null)
                _Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _Parameters[key] = value;
        }

        private async Task<string> GetRdlSource()
        {
            StreamReader fs = null;
            string prog = null;
            try
            {
                fs = new StreamReader(_SourceFileName.LocalPath);
                prog = fs.ReadToEnd();
            }
            finally
            {
                if (fs != null)
                    fs.Close();
            }

            prog = await doPossibleDecryption(prog);

            return prog;
        }

        private async Task<string> doPossibleDecryption(String rdl)
        {

            if (Path.GetExtension(_SourceFileName.LocalPath).Equals(".encrypted"))
            {

                try
                {
                    StringEncryption enc = new StringEncryption(await Prompt.ShowDialogAsync("Please enter the passkey", "Passkey?"));
                    rdl = enc.Decrypt(rdl);
                }
                catch (Exception ex) when (ex is not PlatformNotSupportedException)     // the browser has no AES: not the key's fault
                {
                    await MessageBox.ShowAsync(Strings.RdlViewer_doPossibleDecryption_Incorrect_Pass_key_entered_);
                }
            }

            return rdl;
        }

        // 15052008 AJM - Updating Render notification window - This could be improved to show current action in the future
        private async void showWait()
        {
            try
            {
                this.ShowWaiter();
            }
            catch (ObjectDisposedException)
            {
                // Just let it go
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(ex.Message, Strings.RdlViewer_ShowD_Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        
        private async Task ParametersBuildAsync(Report r)
        {
            // Remove all previous controls
            ClearParameterFields();
            foreach (UserReportParameter rp in r.UserReportParameters)
            {
                if (rp.Prompt == null || rp.Prompt.Length == 0)		// skip parameters that don't have a prompt
                    continue;

                // Create a control
                Control v;
                int width = 130;
                string[] displayValues = await rp.GetDisplayValuesAsync();
                if (displayValues == null)
                {
                    TextBox tb = new TextBox();
                    v = tb;
                    tb.Validated += ParameterLeft;
                }
                else
                {
                    ComboBox cb = new ComboBox();
                    cb.Leave += ParameterLeft;
                    v = cb;
                    foreach (string s in displayValues)
                    {
                        width = Math.Max(width, TextRenderer.MeasureText(s ?? "", cb.Font).Width + 34);    // and its arrow
                        cb.Items.Add(s);
                    }
                    width = Math.Min(width, 260);
                }
                if (_Parameters != null && _Parameters.ContainsKey(rp.Name))
                {
                    v.Text = _Parameters[rp.Name];
                }
                else
                {
                    // Start from the report's current value (a caller may have set one), else the default.
                    // A multivalue parameter holds a list; GetValueAsync gives only one value of it.
                    object[] defaultValues;
                    if (rp.MultiValue)
                    {
                        ArrayList current = await rp.GetValuesAsync();
                        defaultValues = current?.ToArray() ?? await rp.GetDefaultValueAsync();
                    }
                    else
                    {
                        object current = await rp.GetValueAsync();
                        defaultValues = current != null ? new object[] { current }
                            : await rp.GetDefaultValueAsync();
                    }
                    if (defaultValues != null)
                    {
                        StringBuilder sb = new StringBuilder();
                        for (int i = 0; i < defaultValues.Length; i++)
                        {
                            if (i > 0)
                                sb.Append(", ");
                            sb.Append(defaultValues[i]?.ToString());
                        }
                        string text = sb.ToString();
                        // A list parameter holds the data value; the combo shows the display value.
                        if (displayValues != null && defaultValues.Length == 1)
                        {
                            object[] dataValues = await rp.GetDataValuesAsync();
                            int ix = dataValues == null ? -1 : Array.FindIndex(dataValues, d => Equals(d?.ToString(), text));
                            if (ix >= 0 && ix < displayValues.Length)
                                text = displayValues[ix];
                        }
                        v.Text = text;
                    }
                }
                v.Tag = rp;
                AddParameterField(rp, v, width);
            }
            ApplyThemeColors();
            RdlViewer_Layout(this, null);
        }

        private void SetScrollControls()
        {
            if (_pgs == null)       // nothing loaded; nothing to do
            {
                _vScroll.Enabled = _hScroll.Enabled = false;
                _vScroll.Value = _hScroll.Value = 0;
                return;
            }
            SetScrollControlsV();
            SetScrollControlsH();
        }

        private void SetScrollControlsV()
        {
            // calculate the vertical scroll needed
            float h = PointsY(_DrawPanel.Height);   // height of pane
            if (_zoom * ((this._PageHeight + this._pageGap) * _pgs.PageCount + this._pageGap) <= h)
            {
                _vScroll.Enabled = false;
                _vScroll.Value = 0;
                return;
            }
            _vScroll.Minimum = 0;
            _vScroll.Maximum = (int)(PixelsY((this._PageHeight + this._pageGap) * _pgs.PageCount + this._pageGap));
            _vScroll.Value = Math.Min(_vScroll.Value, _vScroll.Maximum);
            if (this._zoomMode == ZoomEnum.FitPage)
            {
                _vScroll.LargeChange = (int)(_vScroll.Maximum / _pgs.PageCount);
                _vScroll.SmallChange = _vScroll.LargeChange;
            }
            else
            {
                _vScroll.LargeChange = (int)(Math.Max(_DrawPanel.Height, 0) / _zoom);
                _vScroll.SmallChange = _vScroll.LargeChange / 5;
            }
            _vScroll.Enabled = true;
            ShowPageTip();
            //			switch (_ScrollMode)
            //			{
            //				case ScrollModeEnum.SinglePage:
            //					break;
            //				case ScrollModeEnum.Continuous:
            //				case ScrollModeEnum.ContinuousFacing:
            //				case ScrollModeEnum.Facing:
            //					break;
            //			}
            return;
        }

        private void SetScrollControlsH()
        {
            // calculate the horizontal scroll needed
            float w = PointsX(_DrawPanel.Width);    // width of pane
            if (_zoomMode == ZoomEnum.FitPage ||
                _zoomMode == ZoomEnum.FitWidth ||
                _zoom * (this._PageWidth + this._leftGap + this._rightGap) <= w)
            {
                _hScroll.Enabled = false;
                _hScroll.Value = 0;
                return;
            }

            _hScroll.Minimum = 0;
            _hScroll.Maximum = (int)(PixelsX(this._PageWidth + this._leftGap + this._rightGap));
            _hScroll.Value = Math.Min(_hScroll.Value, _hScroll.Maximum);
            _hScroll.LargeChange = (int)(Math.Max(_DrawPanel.Width, 0) / _zoom);
            _hScroll.SmallChange = _hScroll.LargeChange / 5;
            _hScroll.Enabled = true;

            return;
        }

        private void OnHScroll(object sender, Majorsilence.Forms.ScrollEventArgs e)
        {
            if (_hScroll.IsDisposed)
                return;

            if (e.NewValue == _hScroll.Value)	// don't need to scroll if already there
                return;

            _DrawPanel.Invalidate();
        }

        private void OnVScroll(object sender, Majorsilence.Forms.ScrollEventArgs e)
        {
            if (_vScroll.IsDisposed)
                return;

            if (e.NewValue == _vScroll.Value)	// don't need to scroll if already there
                return;

            ShowPageTip();

            _DrawPanel.Invalidate();
            ChangePageEvent();
        }

        private int _pageInView = 1;    // which page counts as current while all of them are in view

        // The scroll bar's tip names the page it is at.
        private void ShowPageTip()
        {
            if (_pgs != null)
                _vScrollToolTip.SetToolTip(_vScroll, string.Format(Strings.Viewer_PageOf, PageCurrent, _pgs.PageCount));
        }

        private int previousPage = 1;

        private void ChangePageEvent()
        {
            int currentPage = PageCurrent;
            if (previousPage == currentPage)
                return;

            previousPage = currentPage;
            _Thumbnails.Current = currentPage;
            PageNavigation?.Invoke(this, new PageNavigationEventArgs(currentPage));
            OnViewStateChanged();
        }

        private void DrawPanelMouseWheel(object sender, MouseEventArgs e)
        {
            int wvalue;
            bool bCtrlOn = (Control.ModifierKeys & Keys.Control) == Keys.Control;

            if (bCtrlOn)
            {   // when ctrl key on and wheel rotated we zoom in or out
                float zoom = Zoom;

                if (e.Delta < 0)
                {
                    zoom -= .1f;
                    if (zoom < .1f)
                        zoom = .1f;
                }
                else
                {
                    zoom += .1f;
                    if (zoom > 10)
                        zoom = 10;
                }
                Zoom = zoom;
                _DrawPanel.Refresh();
                return;
            }

            if (e.Delta < 0)
            {
                if (_vScroll.Value < _vScroll.Maximum)
                {
                    wvalue = _vScroll.Value + _vScroll.SmallChange;

                    //Changed from forum, User: robertopisati http://www.fyireporting.com/forum/viewtopic.php?t=863
                    int maxScroll = (int)Math.Max(_vScroll.Minimum, _vScroll.Maximum - (_DrawPanel.Height / _zoom));
                    _vScroll.Value = Math.Min(Math.Max(wvalue, _vScroll.Minimum), Math.Min(maxScroll, _vScroll.Maximum));
                    _DrawPanel.Refresh();
                }
            }
            else
            {
                if (_vScroll.Value > _vScroll.Minimum)
                {
                    wvalue = _vScroll.Value - _vScroll.SmallChange;

                    _vScroll.Value = Math.Max(_vScroll.Minimum, wvalue);
                    _DrawPanel.Refresh();
                }
            }

            ChangePageEvent();
        }

        private async void DrawPanelKeyDown(object sender, KeyEventArgs e)
        {
            // Force scroll up and down
            if (e.KeyCode == Keys.Down)
            {
                if (!_vScroll.Enabled)
                    return;
                int wvalue = _vScroll.Value + _vScroll.SmallChange;
                int maxScroll = (int)Math.Max(_vScroll.Minimum, _vScroll.Maximum - (_DrawPanel.Height / _zoom));
                _vScroll.Value = Math.Min(Math.Max(wvalue, _vScroll.Minimum), Math.Min(maxScroll, _vScroll.Maximum));
                _DrawPanel.Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                if (!_vScroll.Enabled)
                    return;
                _vScroll.Value = Math.Max(_vScroll.Value - _vScroll.SmallChange, _vScroll.Minimum);
                _DrawPanel.Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.PageDown)
            {
                if (!_vScroll.Enabled)
                    return;
                int maxScroll = Math.Max(_vScroll.Minimum, _vScroll.Maximum - _DrawPanel.Height);
                _vScroll.Value = Math.Min(Math.Max(_vScroll.Value + _vScroll.LargeChange, _vScroll.Minimum), Math.Min(maxScroll, _vScroll.Maximum));
                _DrawPanel.Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.PageUp)
            {
                if (!_vScroll.Enabled)
                    return;
                _vScroll.Value = Math.Max(_vScroll.Value - _vScroll.LargeChange, _vScroll.Minimum);
                _DrawPanel.Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Home)
            {
                if (!_vScroll.Enabled)
                    return;
                _vScroll.Value = _vScroll.Minimum;
                _DrawPanel.Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.End)
            {
                if (!_vScroll.Enabled)
                    return;
                if (_pgs != null && _pgs.Count > 0)
                {
                    Page last = _pgs[_pgs.Count - 1];
                    if (last.Count > 0)
                    {
                        PageItem lastItem = last[last.Count - 1];
                        await this.ScrollToPageItem(lastItem);
                        e.Handled = true;
                    }
                }
            }
            else if (e.KeyCode == Keys.Left)
            {
                if (!_hScroll.Enabled)
                    return;
                if (e.Control)
                    _hScroll.Value = _hScroll.Minimum;
                else
                    _hScroll.Value = Math.Max(_hScroll.Value - _hScroll.SmallChange, _hScroll.Minimum);
                _DrawPanel.Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                if (!_hScroll.Enabled)
                    return;
                if (e.Control)
                {
                    int maxScroll = Math.Max(_hScroll.Minimum, _hScroll.Maximum - _DrawPanel.Width);
                    _hScroll.Value = Math.Min(maxScroll, _hScroll.Maximum);
                }
                else
                {
                    int maxScroll = Math.Max(_hScroll.Minimum, _hScroll.Maximum - _DrawPanel.Width);
                    _hScroll.Value = Math.Min(Math.Max(_hScroll.Value + _hScroll.SmallChange, _hScroll.Minimum), Math.Min(maxScroll, _hScroll.Maximum));
                }
                _DrawPanel.Refresh();
                e.Handled = true;
            }

        }

        internal void InvokeHyperlink(HyperlinkEventArgs hlea)
        {
            if (Hyperlink != null)
                Hyperlink(this, hlea);
        }

        /// <summary>
        /// Shows the report a drill-through action leads to in place of this one. <paramref name="link"/>
        /// is a <see cref="PageItem.DrillthroughLink"/>; the report is looked for in this one's folder.
        /// A host that shows it elsewhere handles <see cref="Hyperlink"/> and cancels it.
        /// </summary>
        internal async Task OpenDrillthrough(string link)
        {
            int query = link.IndexOf('?');
            string name = (query < 0 ? link : link.Substring(0, query)).Replace('\\', '/').TrimStart('/');
            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (query >= 0)
            {
                foreach (string pair in link.Substring(query + 1).Split('&'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq > 0)
                        parameters[Uri.UnescapeDataString(pair.Substring(0, eq))] = Uri.UnescapeDataString(pair.Substring(eq + 1));
                }
            }

            if (ShowDrillthrough != null)
            {
                await ShowDrillthrough(name.EndsWith(".rdl", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name, parameters);
                return;
            }

            string folder = _SourceFileName != null ? Path.GetDirectoryName(_SourceFileName.LocalPath) : _Folder;
            string file = Path.GetFullPath(Path.Combine(folder ?? "", name));
            if (!File.Exists(file))
                throw new FileNotFoundException(null, file);

            SetReportParameters(parameters);
            await SetSourceFile(new Uri(file));
        }

        bool _toggling;     // a toggle's or a sort's pages are being built; further clicks wait for them

        /// <summary>
        /// Expands or collapses the drill-down toggle (Visibility/ToggleItem) instance
        /// <paramref name="toggleKey"/> (a <see cref="PageItem.ToggleKey"/>) and lays the report
        /// out again from the data already read, keeping the scroll position.
        /// </summary>
        public Task ToggleItem(string toggleKey) =>
            toggleKey == null ? Task.CompletedTask : Relayout(r => r.Toggle(toggleKey));

        /// <summary>
        /// Sorts by the sort header (a textbox with a UserSort) <paramref name="userSortKey"/> (a
        /// <see cref="PageItem.UserSortKey"/>), as a click on it does: ascending first, then flipping
        /// each time. A plain click replaces the sort; <paramref name="additive"/> (a shift-click)
        /// adds it after the sorts already chosen. Lays the report out again from the data already
        /// read, keeping the scroll position.
        /// </summary>
        public Task SortItem(string userSortKey, bool additive = false) =>
            userSortKey == null ? Task.CompletedTask : Relayout(r => r.ToggleUserSort(userSortKey, additive));

        // Changes the report's interactive state and builds its pages again in place.
        private async Task Relayout(Action<Report> change)
        {
            if (_Report == null || _pgs == null || _toggling || _running)
                return;

            _toggling = true;
            try
            {
                int vScroll = _vScroll.Value;
                int hScroll = _hScroll.Value;

                await PendingWork(_Report);
                change(_Report);
                Pages pgs = await _Report.BuildPages();
                if (pgs == null)
                    return;

                _pgs = pgs;
                SetViewedPages(_pgs);
                CalcZoom();         // the page count may have changed: sets the scroll ranges
                _vScroll.Value = Math.Max(_vScroll.Minimum, Math.Min(vScroll, _vScroll.Maximum));
                _hScroll.Value = Math.Max(_hScroll.Minimum, Math.Min(hScroll, _hScroll.Maximum));
                _DrawPanel.Invalidate();
            }
            finally
            {
                _toggling = false;
            }
        }

        public void HideRunButton()
        {
            ShowParameterPanel = false;
        }

        public void ShowRunButton()
        {
            ShowParameterPanel = true;
        }
    }

    public enum RdlViewerFinds
    {
        None = 0,
        MatchCase = 1,
        Backward = 2
    }

    public enum ScrollModeEnum
    {
        SinglePage,
        Continuous,
        Facing,
        ContinuousFacing
    }

    public enum ZoomEnum
    {
        UseZoom,
        FitPage,
        FitWidth
    }

    /// <summary>
    /// HyperlinkEventArgs passed when a report item with a hyperlink defined is clicked on
    /// </summary>
    public class HyperlinkEventArgs : System.ComponentModel.CancelEventArgs
    {
        string _Hyperlink;
        // Hyperlink text
        public HyperlinkEventArgs(string hyperlink)
            : base()
        {
            _Hyperlink = hyperlink;
        }

        public string Hyperlink
        {
            get { return _Hyperlink; }
        }
    }

    public class PageNavigationEventArgs : EventArgs
    {
        public PageNavigationEventArgs(int newPage)
            : base()
        {
            _newPage = newPage;
        }

        private int _newPage;

        public int NewPage
        {
            get
            {
                return _newPage;
            }
        }

    }


}
