using System;
using System.Xml;
using System.Collections;
using System.Collections.Specialized;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Data;
using System.Data.SqlClient;
using Majorsilence.Pdf.Security;
using Majorsilence.Reporting.Rdl;
using System.Threading.Tasks;
using System.Collections.Concurrent;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Main Report definition; this is the top of the tree that contains the complete
	/// definition of a instance of a report.
	///</summary>
	public partial class Report : IDisposable
	{
        // private definitions
		ReportDefn _Report;
		readonly bool _ownsDefinition = true;
		DataSources _DataSources;
		DataSets _DataSets;
		int _RuntimeName=0;		// used for the generation of unique runtime names
		IDictionary _LURuntimeName;		// Runtime names
		ICollection _UserParameters;	// User parameters
		internal ReportLog rl;	// report log
		RCache _Cache;

		// External images fetched over http, keyed by the resolved URL. Deliberately not in
		// _Cache: ResetRenderCache replaces that between building the pages and rendering
		// them, which is why every external image was fetched twice per report — once to lay
		// it out and again to draw it. Where the URL is an API that renders the image on
		// demand, the second call costs as much as the first and buys nothing.
		readonly System.Collections.Concurrent.ConcurrentDictionary<string, ExternalImage> _ExternalImages =
			new System.Collections.Concurrent.ConcurrentDictionary<string, ExternalImage>();

		/// <summary>
		/// The bytes and media type of an external image, held for the life of the report.
		/// </summary>
		internal sealed class ExternalImage
		{
			internal ExternalImage(byte[] content, string mimeType)
			{
				Content = content;
				MimeType = mimeType;
			}

			internal byte[] Content { get; }
			internal string MimeType { get; }
		}

		/// <summary>
		/// The image previously fetched from this URL, or null. Callers get the bytes and open
		/// their own stream over them: a stream is read once, and the same image is drawn more
		/// than once.
		/// </summary>
		internal ExternalImage GetExternalImage(string url)
		{
			if (string.IsNullOrEmpty(url))
				return null;
			_ExternalImages.TryGetValue(url, out var image);
			return image;
		}

		internal void AddExternalImage(string url, byte[] content, string mimeType)
		{
			if (!string.IsNullOrEmpty(url) && content != null)
				_ExternalImages[url] = new ExternalImage(content, mimeType);
		}

		/// <summary>
		/// When set, every External-source image value is resolved through this instead of the
		/// engine's own HttpClient/file handling (still once per distinct value, via the cache
		/// above). Null results fall back to the engine's missing-image behaviour.
		/// </summary>
		public IExternalImageResolver ExternalImageResolver { get; set; }

		// Some report runtime variables
		private string _Folder;			// folder name
		private string _ReportName;		// report name
		private string _CSS;			// after rendering ASPHTML; this is separate
		private string _JavaScript;		// after rendering ASPHTML; this is separate
		private object _CodeInstance;	// Instance of the class generated for the Code element
		private Page _CurrentPage;		// needed for page header/footer references
		private string _UserID;			// UserID of client executing the report
		private string _ClientLanguage;	// Language code of the client executing the report.
		private DataSourcesDefn _ParentConnections;	// When running subreport with merge transactions this is parent report connections

		internal int PageNumber=1;			// current page number
		internal int TotalPages=1;			// total number of pages in report
		// RDL 2008 R2+: PageNumber and TotalPages restart at a page break with ResetPageNumber;
		// these count the whole report. PageName is the current page's name.
		internal int OverallPageNumber=1;
		internal int OverallTotalPages=1;
		internal string PageName;
		internal DateTime ExecutionTime;	// start time of report execution
        
        private bool _itextpdf = true;
        /// <summary> 
        ///  True: Renderpdf will use Add elements by itextsharp code; 
        ///  False : Render pdf by the old way if my code gets error or don't need font embedded. 
        /// </summary> 
        public bool ItextPDF
        {
            get { return _itextpdf; }
            set { _itextpdf = value; }
        }

		/// <summary>
		/// Construct a runtime Report object using the compiled report definition.
		/// </summary>
		/// <param name="r"></param>
		public Report(ReportDefn r) : this(r, true)
		{
		}

		// ownsDefinition is false for a report made by CompiledReport.CreateReport: the definition is shared with
		// other reports (possibly running on other threads) and must neither be disposed nor have its settings
		// changed by this one.
		internal Report(ReportDefn r, bool ownsDefinition)
		{
			_ownsDefinition = ownsDefinition;
			_Report = r;
			_Cache = new RCache();
			rl = new ReportLog(r.rl);
			_ReportName = r.Name;
			_UserParameters = null;
			_LURuntimeName = new ListDictionary();	// shouldn't be very many of these
			if (r.Code != null)
				_CodeInstance = r.Code.Load(this);
			if (r.Classes != null)
				r.Classes.Load(this);
		}

        // Event for Subreport data retrieval
        /// <summary>
        /// Event invoked just prior to obtaining data for the subreport, after its parameters
        /// are set, so data set now is filtered with this instance's values.  Setting DataSet 
        /// and DataConnection information during this event affects only this instance
        /// of the Subreport.
        /// </summary>
        public event EventHandler<SubreportDataRetrievalEventArgs> SubreportDataRetrieval;
        protected virtual void OnSubreportDataRetrieval(SubreportDataRetrievalEventArgs e)
        {
            if (SubreportDataRetrieval != null)
                SubreportDataRetrieval(this, e);
        }
        internal void SubreportDataRetrievalTriggerEvent()
        {
            if (SubreportDataRetrieval != null)
            {
                OnSubreportDataRetrieval(new SubreportDataRetrievalEventArgs(this));
            }

        }
        internal bool IsSubreportDataRetrievalDefined
        {
            get { return SubreportDataRetrieval != null; }
        }

		internal Page CurrentPage
		{
			get {return _CurrentPage;}
			set {_CurrentPage = value;}
		}

		internal Rows GetPageExpressionRows(string exprname)
		{
			if (_CurrentPage == null)
				return null;

			return _CurrentPage.GetPageExpressionRows(exprname);
		}

		internal Rows GetPageExpressionRows(string exprname, Textbox item)
		{
			if (_CurrentPage == null)
				return null;
			return _CurrentPage.GetPageExpressionRows(exprname, item);
		}

        public async Task<bool> RunGetData()
        {
            return await RunGetData(null).ConfigureAwait(false);
        }
        
		/// <summary>
		/// Read all the DataSets in the report
		/// </summary>
		/// <param name="parms"></param>
		public async Task<bool> RunGetData(IDictionary parms)
		{
			ExecutionTime = DateTime.Now;
			await ResolveClientLanguageAsync().ConfigureAwait(false);
			bool bRows = await _Report.RunGetData(this, parms).ConfigureAwait(false);
			return bRows;
		}

		/// <summary>
		/// Renders the report using the requested presentation type.
		/// </summary>
		/// <param name="sg">IStreamGen for generating result stream</param>
		/// <param name="type">Presentation type: HTML, XML, PDF, or ASP compatible HTML</param>
		public async Task RunRender(IStreamGen sg, OutputPresentationType type)
		{
            await RunRender(sg, type, "").ConfigureAwait(false);
		}

        /// <summary>
        /// Renders the report to a stream. For PDF output the optional
        /// <paramref name="security"/> and <paramref name="signature"/> settings
        /// are applied; they are ignored for all other output types.
        /// </summary>
        public async Task RunRender(IStreamGen sg, OutputPresentationType type,
            PdfSecurity? security, PdfSignatureOptions? signature = null)
        {
            if (security == null && signature == null)
            {
                await RunRender(sg, type).ConfigureAwait(false);
                return;
            }

            switch (type)
            {
                case OutputPresentationType.PDF:
                case OutputPresentationType.RenderPdf_iTextSharp:
                case OutputPresentationType.PDFOldStyle:
                case OutputPresentationType.RenderPdf_Majorsilence:
                    if (sg == null)
                        throw new ArgumentException("IStreamGen cannot be null.", nameof(sg));
                    PageNumber = 1;
                    TotalPages = 1;
                    await ResolveClientLanguageAsync().ConfigureAwait(false);
                    IPresent ip = new RenderPdf_Raw(this, sg, security, signature);
                    await _Report.Run(ip).ConfigureAwait(false);
                    // Same ending as the unsecured path: without this the output file stays open
                    // and unflushed until the caller disposes the stream generator.
                    sg.CloseMainStream();
                    ResetRenderCache();
                    break;
                default:
                    await RunRender(sg, type).ConfigureAwait(false);
                    break;
            }
        }

		/// <summary>
		/// Renders the report using the requested presentation type.
		/// </summary>
		/// <param name="sg">IStreamGen for generating result stream</param>
		/// <param name="type">Presentation type: HTML, XML, PDF, MHT, or ASP compatible HTML</param>
		/// <param name="prefix">For HTML puts prefix allowing unique name generation</param>
		public async Task RunRender(IStreamGen sg, OutputPresentationType type, string prefix)
		{
			if (sg == null)
				throw new ArgumentException("IStreamGen argument cannot be null.", "sg");
			RenderHtml rh=null;

			RenderFormatName = MapRenderFormatName(type);
			PageNumber = 1;		// reset page numbers
			TotalPages = 1;
			await ResolveClientLanguageAsync().ConfigureAwait(false);
			IPresent ip;
			MemoryStreamGen msg = null;
			switch (type)
			{
                case OutputPresentationType.PDF:
                case OutputPresentationType.RenderPdf_iTextSharp:
                case OutputPresentationType.PDFOldStyle:
                case OutputPresentationType.RenderPdf_Majorsilence:
                    ip = new RenderPdf_Raw(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
				case OutputPresentationType.TIF:
                    ip = new RenderTif(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.TIFBW:
                    RenderTif rtif = new RenderTif(this, sg);
                    rtif.RenderColor = false;
                    ip = rtif;
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.SVG:
                    ip = new RenderSvg(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.XML:
					if (_Report.DataTransform != null && _Report.DataTransform.Length > 0)
					{
						msg = new MemoryStreamGen();
						ip = new RenderXml(this, msg);
                        await _Report.Run(ip).ConfigureAwait(false);
						RunRenderXmlTransform(sg, msg);
					}
					else
					{
						ip = new RenderXml(this, sg);
                        await _Report.Run(ip).ConfigureAwait(false);
					}
					break;
				case OutputPresentationType.MHTML:
                    await RunRenderMht(sg).ConfigureAwait(false);
					break;
                case OutputPresentationType.CSV:
                    ip = new RenderCsv(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.RTF:
                    ip = new RenderRtf(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.Word:       // a Word .docx document; RTF stays RTF
                    ip = new RenderDocx(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
				case OutputPresentationType.Excel2003:
                case OutputPresentationType.Excel2007:
					ip = new RenderExcel2007(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
					break;
                case OutputPresentationType.Excel97:
                    ip = new RenderExcel2007(this, sg, legacyXls: true);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.ExcelTableOnly:
                case OutputPresentationType.Excel2007DataOnly:
                    ip = new RenderExcel2007DataOnly(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.PPTX:
                    ip = new RenderPptx(this, sg);
                    await _Report.Run(ip).ConfigureAwait(false);
                    break;
                case OutputPresentationType.ASPHTML:
				case OutputPresentationType.HTML:
				default:
					ip = rh = new RenderHtml(this, sg);
					rh.Asp = (type == OutputPresentationType.ASPHTML);
					rh.Prefix = prefix;
                    await _Report.Run(ip).ConfigureAwait(false);
					// Retain the CSS and JavaScript
					if (rh != null)
					{
						_CSS = rh.CSS;
						_JavaScript = rh.JavaScript;
					}
					break;
			}

			sg.CloseMainStream();
            ResetRenderCache();
            return;
		}

		private async Task RunRenderMht(IStreamGen sg)
		{
			OneFileStreamGen temp = null;
			FileStream fs=null;
			try
			{
				string tempHtmlReportFileName = Path.ChangeExtension(Path.GetTempFileName(), "htm");
				temp = new OneFileStreamGen(tempHtmlReportFileName, true);
                await RunRender(temp, OutputPresentationType.HTML).ConfigureAwait(false);
				temp.CloseMainStream();

				// Create the mht file (into a temporary file position)
				MhtBuilder mhtConverter = new MhtBuilder();
				string fileName = Path.ChangeExtension(Path.GetTempFileName(), "mht");
                await mhtConverter.SavePageArchive(fileName, "file://" + tempHtmlReportFileName).ConfigureAwait(false);

				// clean up the temporary files
				foreach (string tempFileName in temp.FileList)
				{
					try
					{
						File.Delete(tempFileName);
					}
					catch{}
				}

				// Copy the mht file to the requested stream
				Stream os = sg.GetStream();
				fs = File.OpenRead(fileName);
				byte[] ba = new byte[4096];
				int rb=0;
				while ((rb = fs.Read(ba, 0, ba.Length)) > 0)
				{
					os.Write(ba, 0, rb);
				}
				
			}
			catch (Exception ex)
			{
				rl.LogError(8, "Error converting HTML to MHTML " + ex.Message + 
									Environment.NewLine + ex.StackTrace);
			}
			finally
			{
				if (temp != null)
					temp.CloseMainStream();
				if (fs != null)
					fs.Close();
                ResetRenderCache();
            }
		}

		/// <summary>
		/// RunRenderPdf will render a Pdf given the page structure
		/// </summary>
		/// <param name="sg"></param>
		/// <param name="pgs"></param>
		public async Task RunRenderPdf(IStreamGen sg, Pages pgs,
            PdfSecurity? security = null, PdfSignatureOptions? signature = null)
		{
			PageNumber = 1;		// reset page numbers
			TotalPages = 1;

            IPresent ip = new RenderPdf_Raw(this, sg, security, signature);
         
			try
			{
				ip.Start();
				await ip.RunPages(pgs).ConfigureAwait(false);
				await ip.End().ConfigureAwait(false);
			}
			finally
			{
				pgs.CleanUp();		// always want to make sure we cleanup to reduce resource usage
                ResetRenderCache();
            }

			return;
		}

		/// <summary>
		/// RunRenderTif will render a TIF given the page structure
		/// </summary>
		/// <param name="sg"></param>
		/// <param name="pgs"></param>
		public async Task RunRenderTif(IStreamGen sg, Pages pgs, bool bColor)
        {
            PageNumber = 1;		// reset page numbers
            TotalPages = 1;

            RenderTif ip = new RenderTif(this, sg);
            ip.RenderColor = bColor;
            try
            {
                ip.Start();
                await ip.RunPages(pgs).ConfigureAwait(false);
                await ip.End().ConfigureAwait(false);
            }
            finally
            {
                pgs.CleanUp();		// always want to make sure we cleanup to reduce resource usage
                ResetRenderCache();
            }

            return;
        }

		/// <summary>
		/// RunRenderSvg renders the given page structure as SVG, one image per page: page 1 to
		/// sg's main stream and each later page to a stream of its own (sg.GetIOStream), in order.
		/// </summary>
		public async Task RunRenderSvg(IStreamGen sg, Pages pgs)
		{
			PageNumber = 1;		// reset page numbers
			TotalPages = 1;

			RenderSvg ip = new RenderSvg(this, sg);
			try
			{
				ip.Start();
				await ip.RunPages(pgs).ConfigureAwait(false);
				await ip.End().ConfigureAwait(false);
			}
			finally
			{
				pgs.CleanUp();		// always want to make sure we cleanup to reduce resource usage
				ResetRenderCache();
			}
		}

		/// <summary>
		/// RunRenderPptx renders the given page structure as a PowerPoint presentation, one slide per page.
		/// </summary>
		public async Task RunRenderPptx(IStreamGen sg, Pages pgs)
		{
			PageNumber = 1;		// reset page numbers
			TotalPages = 1;

			RenderPptx ip = new RenderPptx(this, sg);
			try
			{
				ip.Start();
				await ip.RunPages(pgs).ConfigureAwait(false);
				await ip.End().ConfigureAwait(false);
			}
			finally
			{
				pgs.CleanUp();		// always want to make sure we cleanup to reduce resource usage
				ResetRenderCache();
			}
		}

		private void RunRenderXmlTransform(IStreamGen sg, MemoryStreamGen msg)
		{
			try
			{
				string file;
				if (_Report.DataTransform[0] != Path.DirectorySeparatorChar)
					file = this.Folder + Path.DirectorySeparatorChar + _Report.DataTransform;
				else
					file = this.Folder + _Report.DataTransform;
				XmlUtil.XslTrans(file, msg.GetText(), sg.GetStream());
			}	
			catch (Exception ex)
			{
				rl.LogError(8, "Error processing DataTransform " + ex.Message + "\r\n" + ex.StackTrace);
			}
			finally 
			{
				msg.Dispose();
			}
			return;
		}


		/// <summary>
		/// Build the Pages for this report.
		/// </summary>
		/// <returns></returns>
		public async Task<Pages> BuildPages()
		{
			PageNumber = 1;		// reset page numbers
			TotalPages = 1;

			Pages pgs = new Pages(this);
			pgs.PageHeight = _Report.PageHeight.Points;
			pgs.PageWidth = _Report.PageWidth.Points;
			try
			{
				await _Report.StartPages(pgs).ConfigureAwait(false);	// kick it off with a new page

                // Create all the pages
                await _Report.Body.RunPage(pgs).ConfigureAwait(false);
				EndDocumentMapBody();		// the page header and footer are not in the document map

				if (pgs.LastPage.IsEmpty() && pgs.PageCount > 1) // get rid of extraneous pages which
					pgs.RemoveLastPage();			//   can be caused by region page break at end
				pgs.SplitAcross(_Report);
				await pgs.RunHiddenByPage().ConfigureAwait(false);	// the page count is known now
				await pgs.RunTotalPagesTexts().ConfigureAwait(false);

				// Now create the headers and footers for all the pages (as needed)
				if (_Report.PageHeader != null)
                    await _Report.PageHeader.RunPage(pgs).ConfigureAwait(false);
				if (_Report.PageFooter != null)
                    await _Report.PageFooter.RunPage(pgs).ConfigureAwait(false);
				_CurrentPage = null;
				// clear out any runtime clutter
				foreach (Page pg in pgs)
					pg.ResetPageExpressions();

                pgs.SortPageItems();             // Handle ZIndex ordering of pages
			}
			catch (Exception e)
			{
				rl.LogError(8, "Exception running report\r\n" + e.Message + "\r\n" + e.StackTrace);
			}
			finally
			{
				pgs.CleanUp();		// always want to make sure we clean this up since 
                ResetRenderCache();
			}

			return pgs;
		}

		public NeedPassword GetDataSourceReferencePassword
		{
			get {return _Report.GetDataSourceReferencePassword;}
			set
			{
				// A change would affect every report using the shared definition.
				if (!_ownsDefinition)
					throw new InvalidOperationException("This report shares its definition with a CompiledReport. Set the data source reference password in CompiledReportOptions instead.");
				_Report.GetDataSourceReferencePassword = value;
			}
		}

		// Subreport.Run passes the running password on to the subreport's definition. A shared definition already
		// has the password it was compiled with.
		internal void PassPasswordToSubreport(NeedPassword np)
		{
			if (_ownsDefinition)
				_Report.GetDataSourceReferencePassword = np;
		}

		public ReportDefn ReportDefinition
		{
			get {return this._Report;}
		}

		internal void SetReportDefinition(ReportDefn r)
		{
			_Report = r;
            _UserParameters = null;     // force recalculation of user parameters
            _DataSets = null;           // force reload of datasets
		}

		// The definition set, with the data sets and parameters made for it, to go back to after
		// running something of the report around a subreport in the middle of the subreport.
		internal (ReportDefn Report, DataSets DataSets, ICollection Parameters) SaveReportDefinition() =>
			(_Report, _DataSets, _UserParameters);

		internal void RestoreReportDefinition((ReportDefn Report, DataSets DataSets, ICollection Parameters) saved) =>
			(_Report, _DataSets, _UserParameters) = saved;

		public string Description
		{
			get { return _Report.Description; }
		}

		public string Author
		{
			get { return _Report.Author; }
		}

		/// <summary>
		/// The PDF/A conformance level of the PDF this report renders to; <see cref="Majorsilence.Pdf.PdfConformance.None"/>
		/// (the default) leaves the PDF as before. A conformance level cannot be combined with PDF security.
		/// </summary>
		public Majorsilence.Pdf.PdfConformance PdfConformance { get; set; } = Majorsilence.Pdf.PdfConformance.None;

		/// <summary>
		/// When true, HTML output (<see cref="OutputPresentationType.HTML"/>, ASPHTML and MHTML) starts
		/// with a table of contents: a nested list of links to the report items and group instances
		/// that have a document-map label (Label, or DocumentMapLabel in RDL 2008+). False (the
		/// default) leaves the HTML as before. Nothing is written when the report has no labels.
		/// </summary>
		public bool HtmlDocumentMap { get; set; }

		public string CSS
		{
			get { return _CSS; }
		}

		public string JavaScript
		{
			get { return _JavaScript; }
		}
 
		internal object CodeInstance
		{
			get {return this._CodeInstance;}
		}

		internal string CreateRuntimeName(object ro)
		{
			_RuntimeName++;					// increment the name generator
			string name = "o" + _RuntimeName.ToString();
			_LURuntimeName.Add(name, ro);
			return name;			
		}

		public DataSources DataSources
		{
			get 
			{
				if (_Report.DataSourcesDefn == null)
					return null;
				if (_DataSources == null)
					_DataSources = new DataSources(this, _Report.DataSourcesDefn);
				return _DataSources;
			}
		}

		public DataSets DataSets
		{
			get 
			{ 
				if (_Report.DataSetsDefn == null)
					return null;
				if (_DataSets == null)
					_DataSets = new DataSets(this, _Report.DataSetsDefn); 

				return _DataSets;
			}
		}

		/// <summary>
		/// User provided parameters to the report.  IEnumerable is a list of UserReportParameter.
		/// </summary>
		public ICollection UserReportParameters
		{
			get 
			{
				if (_UserParameters != null)	// only create this once
					return _UserParameters;		//  since it can be expensive to build

				if (ReportDefinition.ReportParameters == null || ReportDefinition.ReportParameters.Count <= 0)
				{
                    List<UserReportParameter> parms = new List<UserReportParameter>(1);
                    _UserParameters = parms;
				}
				else
				{
                    List<UserReportParameter> parms = new List<UserReportParameter>(ReportDefinition.ReportParameters.Count);
					foreach (ReportParameter p in ReportDefinition.ReportParameters)
					{
						UserReportParameter urp = new UserReportParameter(this, p);
						parms.Add(urp);
					}
					parms.TrimExcess();
					_UserParameters = parms;
				}
				return _UserParameters;
			}
		}
		/// <summary>
		/// Globals!ReportServerUrl: the URL of the report server the report runs on, for the links
		/// reports build from it. The host sets it; empty by default, as there is no report server.
		/// </summary>
		public string ReportServerUrl { get; set; } = "";

		/// <summary>
		/// Get/Set the folder containing the report.
		/// </summary>
		public string Folder
		{
			get { return _Folder==null? _Report.ParseFolder: _Folder; }
			set { _Folder = value; }
		}

		/// <summary>
		/// Get/Set the report name.  Usually this is the file name of the report sans extension.
		/// </summary>
		public string Name
		{
			get { return _ReportName; }
			set { _ReportName = value; }
		}

		/// <summary>
		/// Returns the height of the page in points.
		/// </summary>
		public float PageHeightPoints
		{
			get { return _Report.PageHeight.Points;	}
		}
		/// <summary>
		/// Returns the width of the page in points.
		/// </summary>
		public float PageWidthPoints
		{
			get { return _Report.PageWidthPoints; }
		}
        /// <summary>
        /// Returns the left margin size in points.
        /// </summary>
        public float LeftMarginPoints
        {
            get { return _Report.LeftMargin.Points; }
        }
        /// <summary>
        /// Returns the right margin size in points.
        /// </summary>
        public float RightMarginPoints
        {
            get { return _Report.RightMargin.Points; }
        }
        /// <summary>
        /// Returns the top margin size in points.
        /// </summary>
        public float TopMarginPoints
        {
            get { return _Report.TopMargin.Points; }
        }
        /// <summary>
        /// Returns the bottom margin size in points.
        /// </summary>
        public float BottomMarginPoints
        {
            get { return _Report.BottomMargin.Points; }
        }
        /// <summary>
		/// Returns the maximum severity of any error.  4 or less indicating report continues running.
		/// </summary>
		public int ErrorMaxSeverity
		{
			get 
			{
				if (this.rl == null)
					return 0;
				else
					return rl.MaxSeverity;
			}
		}

		/// <summary>
		/// List of errors encountered so far.
		/// </summary>
		public IList ErrorItems
		{
			get
			{
				if (this.rl == null)
					return null;
				else
					return rl.ErrorItems;
			}
		}

		/// <summary>
		/// Clear all errors generated up to now.
		/// </summary>
		public void ErrorReset()
		{
			if (this.rl == null)
				return;
			rl.Reset();
			return;
		}

        public void Dispose()
        {
			_UserParameters = null;
			_DataSets = null;
			if (_Report != null)
			{
				if (_ownsDefinition)
					_Report.Dispose();
				_Report = null;
			}
			_Cache = null;
			// Held images can be large and there may be one per row; the report is done with
			// them now, and holding them until the object is collected would be the whole
			// point of the cache turning into a leak.
			_ExternalImages.Clear();
			_DataSources = null;
			_CurrentPage = null;
		}

        /// <summary>
        /// Get/Set the UserID, that is the running user.
        /// </summary>
        public string UserID
		{
			get { return _UserID == null? Environment.UserName: _UserID; }
			set { _UserID = value; }
		}
		/// <summary>
		/// Get/Set the three letter ISO language of the client of the report. When it has not been set the
		/// report's Language expression is evaluated, which is async: the getter blocks the calling thread
		/// while it does.
		/// </summary>
		[Obsolete("The getter blocks the calling thread. Read the language with GetClientLanguageAsync() and set it with SetClientLanguage().")]
		public string ClientLanguage
		{
			get { return Task.Run(async () => await GetClientLanguageAsync().ConfigureAwait(false)).GetAwaiter().GetResult(); }   // compatibility only
			set { _ClientLanguage = value; }
		}

		/// <summary>
		/// The three letter ISO language of the client of the report: the value given to
		/// <see cref="SetClientLanguage"/> if any, else the report's Language expression, else the current culture's.
		/// </summary>
		public async Task<string> GetClientLanguageAsync()
		{
			if (_ClientLanguage != null)
				return _ClientLanguage;

			if (_Report.Language != null)
				return await _Report.Language.EvaluateString(this, null).ConfigureAwait(false);

			return CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		}

		/// <summary>
		/// Sets the language of the client of the report; it takes precedence over the report's Language expression.
		/// </summary>
		public void SetClientLanguage(string language)
		{
			_ClientLanguage = language;
		}

		// The effective language, for synchronous readers (the report's embedded Code, through User.Language),
		// which cannot await. Worked out once at the start of RunGetData / RunRender.
		private string _clientLanguageResolved;

		internal async Task ResolveClientLanguageAsync()
		{
			_clientLanguageResolved = await GetClientLanguageAsync().ConfigureAwait(false);
		}

		internal string ClientLanguageResolved
		{
			get { return _ClientLanguage ?? _clientLanguageResolved ?? CultureInfo.CurrentCulture.ThreeLetterISOLanguageName; }
		}

		/// <summary>
		/// The client language exactly as supplied by the host, without the report-Language
		/// fallback above. User!Language must read this: the fallback evaluates the report's
		/// Language expression, and a report whose Language is "=User!Language" (a stock
		/// Report Builder default) would otherwise recurse forever.
		/// </summary>
		internal string ClientLanguageRaw => _ClientLanguage;

		/// <summary>
		/// SSRS-style name of the format currently being rendered (Globals!RenderFormat.Name):
		/// set at RunRender entry, empty before any render starts.
		/// </summary>
		internal string RenderFormatName { get; private set; } = "";

		private static string MapRenderFormatName(OutputPresentationType type)
		{
			switch (type)
			{
				case OutputPresentationType.PDF:
				case OutputPresentationType.PDFOldStyle:
				case OutputPresentationType.RenderPdf_iTextSharp:
				case OutputPresentationType.RenderPdf_Majorsilence:
					return "PDF";
				case OutputPresentationType.CSV: return "CSV";
				case OutputPresentationType.XML: return "XML";
				case OutputPresentationType.HTML:
				case OutputPresentationType.ASPHTML:
					return "HTML4.0";
				case OutputPresentationType.MHTML: return "MHTML";
				case OutputPresentationType.RTF: return "RTF";
				case OutputPresentationType.Word:
					return "WORDOPENXML";
				case OutputPresentationType.Excel2007:
				case OutputPresentationType.ExcelTableOnly:
				case OutputPresentationType.Excel2007DataOnly:
					return "EXCELOPENXML";
				case OutputPresentationType.Excel97:
					return "EXCEL";
				case OutputPresentationType.TIF:
				case OutputPresentationType.TIFBW:
				case OutputPresentationType.SVG:	// SSRS has no SVG renderer; its IMAGE renderer is the one that writes page images (TIFF, EMF, PNG ...)
					return "IMAGE";
				default:
					return type.ToString().ToUpperInvariant();
			}
		}

		internal DataSourcesDefn ParentConnections
		{
			get {return _ParentConnections; }
			set {_ParentConnections = value; }
		}

		internal RCache Cache
		{
			get {return _Cache;}
		}

		private void ResetRenderCache()
		{
			var old = _Cache;
			_Cache = new RCache();
			old.TransferRunDataTo(_Cache);
		}

		internal List<(int Id, ReportItem.WorkClass WorkClass, Page Page, float Bottom)> SnapshotItemPlacements()
			=> _Cache.SnapshotPlacements();

		internal void RestoreItemPlacements(List<(int Id, ReportItem.WorkClass WorkClass, Page Page, float Bottom)> placements)
			=> _Cache.RestorePlacements(placements);

		internal void ResetTextboxValues() => _Cache?.ResetTextboxValues();
	}

    internal class RCache
    {
        ConcurrentDictionary<RCacheKey, object> _RunCache;

        internal RCache()
        {
            _RunCache = new ConcurrentDictionary<RCacheKey, object>();
        }

        internal void Add(ReportLink rl, string name, object o)
        {
            _RunCache.TryAdd(GetKey(rl, name), o);
        }

        internal void AddReplace(ReportLink rl, string name, object o)
        {
            RCacheKey key = GetKey(rl, name);
            _RunCache.AddOrUpdate(key, o, (k, v) => o);
        }

		internal object Get(ReportLink rl, string name)
		{
			_RunCache.TryGetValue(GetKey(rl, name), out var value);
			return value;
		}

		internal List<(int Id, ReportItem.WorkClass WorkClass, Page Page, float Bottom)> SnapshotPlacements()
		{
			var placements = new List<(int, ReportItem.WorkClass, Page, float)>();
			foreach (var entry in _RunCache)
				if (entry.Key.Name == "riwc" && entry.Value is ReportItem.WorkClass wc)
					placements.Add((entry.Key.Id, wc, wc.CurrentPage, wc.BottomPosition));
			return placements;
		}

		internal void RestorePlacements(List<(int Id, ReportItem.WorkClass WorkClass, Page Page, float Bottom)> placements)
		{
			if (placements == null)
				return;
			foreach (var (id, wc, page, bottom) in placements)
			{
				RCacheKey key = GetKey(id, "riwc");
				ReportItem.WorkClass target = wc;
				if (_RunCache.TryGetValue(key, out object current) && current is ReportItem.WorkClass currentWc)
					target = currentWc;
				else
					_RunCache[key] = wc;
				target.CurrentPage = page;
				target.BottomPosition = bottom;
			}
		}

        internal void Remove(ReportLink rl, string name)
        {
            _RunCache.TryRemove(GetKey(rl, name), out _);
        }

        internal void Add(ReportDefn rd, string name, object o)
        {
            _RunCache.TryAdd(GetKey(rd, name), o);
        }

        internal void AddReplace(ReportDefn rd, string name, object o)
        {
            RCacheKey key = GetKey(rd, name);
            _RunCache.AddOrUpdate(key, o, (k, v) => o);
        }

        internal object Get(ReportDefn rd, string name)
        {
            _RunCache.TryGetValue(GetKey(rd, name), out var value);
            return value;
        }

        internal void Remove(ReportDefn rd, string name)
        {
            _RunCache.TryRemove(GetKey(rd, name), out _);
        }

        internal void Add(string key, object o)
        {
            _RunCache.TryAdd(new RCacheKey(int.MinValue, key), o);
        }

        internal void AddReplace(string key, object o)
        {
            _RunCache.AddOrUpdate(new RCacheKey(int.MinValue, key), o, (k, v) => o);
        }

        internal object Get(string key)
        {
            _RunCache.TryGetValue(new RCacheKey(int.MinValue, key), out var value);
            return value;
        }

        internal void Remove(string key)
        {
            _RunCache.TryRemove(new RCacheKey(int.MinValue, key), out _);
        }

        internal object Get(int i, string name)
        {
            _RunCache.TryGetValue(GetKey(i, name), out var value);
            return value;
        }

        internal void Remove(int i, string name)
        {
            _RunCache.TryRemove(GetKey(i, name), out _);
        }

        static RCacheKey GetKey(ReportLink rl, string name)
        {
            return GetKey(rl.ObjectNumber, name);
        }

        static RCacheKey GetKey(ReportDefn rd, string name)
        {
            if (rd.Subreport == null) // top level report use 0 
            {
                return GetKey(0, name);
            }
            else // Use the subreports object number
            {
                return GetKey(rd.Subreport.ObjectNumber, name);
            }
        }

        // A struct key: the lookup is made 8-12 times per table cell, and building "name" + number as a string
        // each time was a pair of allocations per lookup.
        static RCacheKey GetKey(int onum, string name)
        {
            return new RCacheKey(onum, name);
        }

        readonly struct RCacheKey : IEquatable<RCacheKey>
        {
            readonly int _id;
            readonly string _name;

			internal RCacheKey(int id, string name)
			{
				_id = id;
				_name = name;
			}

			internal string Name => _name;
			internal int Id => _id;

            internal bool IsParameterValue =>
                _name == ReportParameter.RuntimeValueKey || _name == ReportParameter.RuntimeValuesKey;

            public bool Equals(RCacheKey other) => _id == other._id && string.Equals(_name, other._name, StringComparison.Ordinal);
            public override bool Equals(object obj) => obj is RCacheKey k && Equals(k);
            public override int GetHashCode() => HashCode.Combine(_id, _name);
        }

        // What one render leaves for the next after a single RunGetData: the rows fetched, and
        // the report parameters' values, which every render reads again, and passes to each
        // subreport as it runs it. Without them every render after the first saw none.
		internal void TransferRunDataTo(RCache target)
		{
			foreach (var kvp in _RunCache)
			{
				if (kvp.Value is Rows || kvp.Key.IsParameterValue)
					target._RunCache.TryAdd(kvp.Key, kvp.Value);
			}
		}

		internal void ResetTextboxValues()
		{
			foreach (var kvp in _RunCache)
			{
				if (kvp.Value is TextboxRuntime tbr)
				{
					tbr.LastRow = null;
					tbr.LastValue = null;
					tbr.LastObject = null;
					tbr.RunHeight = 0;
				}
			}
		}
    }

	// holder objects for value types
	internal class ODateTime
	{
		internal DateTime dt;

		internal ODateTime(DateTime adt)
		{
			dt = adt;
		}
	}

	internal class ODecimal
	{
		internal decimal d;

		internal ODecimal(decimal ad)
		{
			d = ad;
		}
	}

	internal class ODouble
	{
		internal double d;

		internal ODouble(double ad)
		{
			d = ad;
		}
	}

	internal class OFloat
	{
		internal float f;

		internal OFloat(float af)
		{
			f = af;
		}
	}

	internal class OInt
	{
		internal int i;

		internal OInt(int ai)
		{
			i = ai;
		}
	}

    public class SubreportDataRetrievalEventArgs : EventArgs
    {
        public readonly Report Report;

        public SubreportDataRetrievalEventArgs(Report r)
        {
            Report = r;
        }
    }
}
