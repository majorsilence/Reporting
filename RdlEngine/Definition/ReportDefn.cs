
using System;
using System.Xml;
using System.Collections;
using System.Collections.Specialized;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Data;
using System.Data.SqlClient;
using Majorsilence.Reporting.Rdl;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Delegate used to ask for a Data Source Reference password used to decrypt the file.
	/// </summary>
	public delegate string NeedPassword();

	///<summary>
	/// Main Report definition; this is the top of the tree that contains the complete
	/// definition of a instance of a report.
	///</summary>
	[Serializable]
	public class ReportDefn : IDisposable				
	{
		internal int _ObjectCount=0;	// master object counter
		internal ReportLog rl;	// report log
		Name _Name;				// Name of the report
		string _Description;	// Description of the report
		string _Author;			// Author of the report
		int _AutoRefresh;		// Rate at which the report page automatically refreshes, in seconds.  Must be nonnegative.
		//    If omitted or zero, the report page should not automatically refresh.
		//    Max: 2147483647
		DataSourcesDefn _DataSourcesDefn;	// Describes the data sources from which
		internal NeedPassword GetDataSourceReferencePassword=null;

		//		data sets are taken for this report.
		DataSetsDefn _DataSetsDefn;	// Describes the data that is displayed as
									// part of the report
		Body _Body;				// Describes how the body of the report is structured
		ReportParameters _ReportParameters;	// Parameters for the report
		Custom _Customer;		// Custom information to be handed to the report engine
		Variables _Variables;	// RDL 2008+: report variables (Variables!Name.Value)
		Expression _InitialPageName;	// RDL 2008 R2+: the name of the first page, until an item names another
		RSize _Width;			// Width of the report
		PageHeader _PageHeader;	// The header that is output at the top of each page of the report.
		PageFooter _PageFooter;	// The footer that is output at the bottom of each page of the report.
		RSize _PageHeight;		// Default height for the report.  Default is 11 in.
		RSize _PageWidth;		// Default width for the report. Default is 8.5 in.
		RSize _LeftMargin;		// Width of the left margin. Default: 0 in
		RSize _RightMargin;		// Width of the right margin. Default: 0 in
		RSize _TopMargin;		// Width of the top margin. Default: 0 in
		RSize _BottomMargin;	// Width of the bottom margin. Default: 0 in
		EmbeddedImages _EmbeddedImages;	// Images embedded within the report
		Expression _Language;	// The primary language of the text. Default is server language.
		Code _Code;				// The <Code> element support; ie VB functions
		CodeModules _CodeModules;	// Code modules to make available to the
		//							report for use in expressions.
		Classes _Classes;		// Classes 0-1 Element Classes to instantiate during report initialization
		string _DataTransform;	// The location to a transformation to apply
		// to a report data rendering. This can be a full folder path (e.g. �/xsl/xfrm.xsl�),
		// relative path (e.g. �xfrm.xsl�).
		string _DataSchema;		// The schema or namespace to use for a report data rendering.
		string _DataElementName;	// Name of a top level element that
		//		represents the report data. Default: Report.
		DataElementStyleEnum _DataElementStyle;		//Indicates whether textboxes should
		//		render as elements or attributes.
		Subreport _Subreport;	// null if top level report; otherwise the subreport that loaded the report
		bool _ContainsSubreport;	// true if report contains a subreport

		int _DynamicNames=0;		// used for creating names on the fly during parsing
		// Following variables used for parsing/evaluating expressions
        List<ICacheData> _DataCache;	// contains all function that implement ICacheData
		IDictionary _LUGlobals;	// contains global and user properties
		IDictionary _LUUser;	// contains global and user properties
		IDictionary _LUReportItems;	// all TextBoxes in the report	IDictionary _LUGlobalsUser;		// contains global and user properties
		IDictionary _LUDynamicNames;	// for dynamic names
		IDictionary _LUAggrScope;	// Datasets, Dataregions, grouping names
		IDictionary _LUEmbeddedImages;	// Embedded images
		readonly string _ParseFolder;			// temporary folder for looking up things during parse/finalpass
		Type _CodeType;			// used for parsing of expressions; DONT USE AT RUNTIME

		string _OverwriteConnectionString; // To overwrite ConnectionString
		bool _OverwriteInSubreport; // Overwrite ConnectionString in subreport too
		bool _SkipDatabaseSchemaValidation; // When true, skip DB connection at parse time (for SetData() workflows)
		readonly XmlNode _xNode;

        /// <summary>
        /// EBN 31/03/2014
        /// Cross object
        /// </summary>
        private CrossDelegate _SubReportGetContent = new CrossDelegate();
        public CrossDelegate SubReportGetContent
        {
            get { return _SubReportGetContent; }
            set { _SubReportGetContent = value; }
        }

		// Constructor
		internal ReportDefn(XmlNode xNode, ReportLog replog, string folder, NeedPassword getpswd, int objcount, CrossDelegate crossdel,
			string overwriteConnectionString, bool overwriteInSubreport, bool skipDatabaseSchemaValidation = false)        // report has no parents
		{
            _xNode = xNode;
            rl = replog;                // used for error reporting
			_ObjectCount = objcount;    // starting number for objects in this report; 0 other than for subreports
			GetDataSourceReferencePassword = getpswd;
			_ParseFolder = folder;
			_Description = null;
			_Author = null;
			_AutoRefresh = -1;
			_DataSourcesDefn = null;
			_DataSetsDefn = null;
			_Body = null;
			_Width = null;
			_PageHeader = null;
			_PageFooter = null;
			_PageHeight = null;
			_PageWidth = null;
			_LeftMargin = null;
			_RightMargin = null;
			_TopMargin = null;
			_BottomMargin = null;
			_EmbeddedImages = null;
			_Language = null;
			_CodeModules = null;
			_Code = null;
			_Classes = null;
			_DataTransform = null;
			_DataSchema = null;
			_DataElementName = null;
			_DataElementStyle = DataElementStyleEnum.AttributeNormal;
			_LUReportItems = new Hashtable();       // to hold all the textBoxes
			_LUAggrScope = new ListDictionary();    // to hold all dataset, dataregion, grouping names
			_LUEmbeddedImages = new ListDictionary();   // probably not very many
			_LUDynamicNames = new Hashtable();
			_DataCache = new List<ICacheData>();

			// EBN 30/03/2014
			SubReportGetContent = crossdel;

			_OverwriteConnectionString = overwriteConnectionString;
			_OverwriteInSubreport = overwriteInSubreport;
			_SkipDatabaseSchemaValidation = skipDatabaseSchemaValidation;
		}

		public async Task InitializeAsync() { 
			// Run thru the attributes
			foreach(XmlAttribute xAttr in _xNode.Attributes)
			{
				switch (xAttr.Name.ToLowerInvariant())
				{
					case "name":
						_Name = new Name(xAttr.Value);
						break;
				}
			}

			int? pageColumns = null;
			XmlNode pageColumnSpacing = null;
			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in ReportChildren(_xNode))
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "description":
						_Description = xNodeLoop.InnerText;
						break;
					case "author":
						_Author = xNodeLoop.InnerText;
						break;
                    case "name":
                        _Name = new Name(xNodeLoop.InnerText);
                        break;
                    case "autorefresh":
						_AutoRefresh = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "datasources":
						_DataSourcesDefn = new DataSourcesDefn(this, null, xNodeLoop);
						break;
					case "datasets":
						_DataSetsDefn = new DataSetsDefn(this, null, xNodeLoop);
						break;
					case "body":
						_Body = new Body(this, null, xNodeLoop);
						break;
					case "reportparameters":
						_ReportParameters = new ReportParameters(this, null, xNodeLoop);
						break;
					case "width":
						_Width = new RSize(this, xNodeLoop);
						break;
					case "pageheader":
						_PageHeader = new PageHeader(this, null, xNodeLoop);
						break;
					case "pagefooter":
						_PageFooter = new PageFooter(this, null, xNodeLoop);
						break;
					case "pageheight":
						_PageHeight = new RSize(this, xNodeLoop);
						break;
					case "pagewidth":
						_PageWidth = new RSize(this, xNodeLoop);
						break;
					case "leftmargin":
						_LeftMargin = new RSize(this, xNodeLoop);
						break;
					case "rightmargin":
						_RightMargin = new RSize(this, xNodeLoop);
						break;
					case "topmargin":
						_TopMargin = new RSize(this, xNodeLoop);
						break;
					case "bottommargin":
						_BottomMargin = new RSize(this, xNodeLoop);
						break;
					case "embeddedimages":
						_EmbeddedImages = new EmbeddedImages(this, null, xNodeLoop);
						break;
					case "language":
						_Language =  new Expression(this, null, xNodeLoop, ExpressionType.String);
						break;
					case "consumecontainerwhitespace":
						_ConsumeContainerWhitespace = XmlUtil.Boolean(xNodeLoop.InnerText, this.rl);
						break;
					case "code":
						_Code = new Code(this, null, xNodeLoop);
						break;
					case "codemodules":
						_CodeModules = new CodeModules(this, null, xNodeLoop);
						break;
					case "classes":
						_Classes = new Classes(this, null, xNodeLoop);
						break;
					case "datatransform":
						_DataTransform = xNodeLoop.InnerText;
						break;
					case "dataschema":
						_DataSchema = xNodeLoop.InnerText;
						break;
					case "dataelementname":
						_DataElementName = xNodeLoop.InnerText;
						break;
					case "dataelementstyle":
						_DataElementStyle = Majorsilence.Reporting.Rdl.DataElementStyle.GetStyle(xNodeLoop.InnerText, this.rl);
						break;
					case "variables":
						_Variables = new Variables(this, null, xNodeLoop);
						break;
					// RDL 2008+ Page: multi-column layout (on Body in 2005), and the size of an
					// interactive (HTML) page, which this engine does not page by.
					case "columns":
						pageColumns = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "columnspacing":
						pageColumnSpacing = xNodeLoop;
						break;
					case "interactiveheight":
					case "interactivewidth":
						break;
					case "initialpagename":
						_InitialPageName = new Expression(this, null, xNodeLoop, ExpressionType.String);
						break;
					case "custom":
						_Customer = new Custom(this, null, xNodeLoop);
						_Kerning = string.Equals(CustomValue(_Customer, "Kerning"), "true", StringComparison.OrdinalIgnoreCase);
						_UnkernedCharacters = CustomValue(_Customer, "UnkernedCharacters") is { Length: > 0 } unkerned ? unkerned : null;
						_AdvanceUnitsPerInch = int.TryParse(CustomValue(_Customer, "AdvanceUnitsPerInch"), NumberStyles.None, CultureInfo.InvariantCulture, out int units) ? units : 0;
						_KerningByStretch = string.Equals(CustomValue(_Customer, "KerningByStretch"), "true", StringComparison.OrdinalIgnoreCase);
						_LineBreakFonts = LineBreakFont.FontsOf(_Customer.CustomXmlNode);
						_ColumnsAcrossThenDown = string.Equals(CustomValue(_Customer, "ColumnDirection"), "AcrossThenDown", StringComparison.OrdinalIgnoreCase);
						_ColumnsStartLevel = string.Equals(CustomValue(_Customer, "ColumnsStartLevel"), "true", StringComparison.OrdinalIgnoreCase);
						_ClipToMargins = string.Equals(CustomValue(_Customer, "ClipToMargins"), "true", StringComparison.OrdinalIgnoreCase);
						string expressionErrorText = CustomValue(_Customer, "ExpressionErrorText");
						if (expressionErrorText != null)
							_ExpressionErrorText = !string.Equals(expressionErrorText, "false", StringComparison.OrdinalIgnoreCase);
						_HorizontalPaging = !string.Equals(CustomValue(_Customer, "HorizontalPaging"), "false", StringComparison.OrdinalIgnoreCase);
						_DashPattern = DashPatternOf("DashPattern");
						_HairlineDashPattern = DashPatternOf("HairlineDashPattern");
						break;
					default:
						// don't know this element - log it
						this.rl.LogError(4, "Unknown Report element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}

			if (_Body == null)
				rl.LogError(8, "Body not specified for report.");
			else
			{
				if (pageColumns.HasValue)
					_Body.Columns = pageColumns.Value;
				if (pageColumnSpacing != null)
					_Body.ColumnSpacing = new RSize(this, pageColumnSpacing);
			}

			if (_Width == null)
			{
				WidthAssumed = true;
				rl.LogError(4, "Width not specified for report.  Assuming page width.");
			}

			if (rl.MaxSeverity <= 4)	// don't do final pass if already have serious errors
			{
				await FinalPass(_ParseFolder).ConfigureAwait(false);	// call final parser pass for expression resolution
			}

			// Cleanup any dangling resources
			if (_DataSourcesDefn != null)
				_DataSourcesDefn.CleanUp(null);
		}

		//
		async Task FinalPass(string folder)
		{
			// Now do some addition validation and final preparation

			// Create the Globals and User lookup dictionaries
			_LUGlobals = new ListDictionary();	// if entries grow beyond 10; make hashtable
			_LUGlobals.Add("PageNumber", new FunctionPageNumber());
			_LUGlobals.Add("TotalPages", new FunctionTotalPages());
			_LUGlobals.Add("ExecutionTime", new FunctionExecutionTime());
			_LUGlobals.Add("ReportFolder", new FunctionReportFolder());
			_LUGlobals.Add("ReportName", new FunctionReportName());
			_LUGlobals.Add("OverallPageNumber", new FunctionOverallPageNumber());
			_LUGlobals.Add("OverallTotalPages", new FunctionOverallTotalPages());
			_LUGlobals.Add("PageName", new FunctionPageName());
			_LUGlobals.Add("ReportServerUrl", new FunctionReportServerUrl());
			_LUUser = new ListDictionary();		// if entries grow beyond 10; make hashtable
			_LUUser.Add("UserID", new FunctionUserID());
			_LUUser.Add("Language", new FunctionUserLanguage());
			if (_CodeModules != null)
			{
                await _CodeModules.FinalPass().ConfigureAwait(false);
				_CodeModules.LoadModules();
			}
			if (_Classes != null)
			{
                await _Classes.FinalPass().ConfigureAwait(false);
				// _Classes.Load();
			}
			if (_Code != null)
			{
                await _Code.FinalPass().ConfigureAwait(false);
				_CodeType = _Code.CodeType();
			}

			if (_ReportParameters != null)      // report parameters might be used in data source connection strings
                await _ReportParameters.FinalPass().ConfigureAwait(false);
			if (_DataSourcesDefn != null)
                await _DataSourcesDefn.FinalPass().ConfigureAwait(false);
			if (_DataSetsDefn != null)
				await _DataSetsDefn.FinalPass().ConfigureAwait(false);
			if (_Variables != null)
                await _Variables.FinalPass().ConfigureAwait(false);
			if (_InitialPageName != null)
				await _InitialPageName.FinalPass().ConfigureAwait(false);
            await _Body.FinalPass().ConfigureAwait(false);
			if (_PageHeader != null)
                await _PageHeader.FinalPass().ConfigureAwait(false);
			if (_PageFooter != null)
                await _PageFooter.FinalPass().ConfigureAwait(false);
			if (_EmbeddedImages != null)
                await _EmbeddedImages.FinalPass().ConfigureAwait(false);
			if (_Language != null)
                await _Language.FinalPass().ConfigureAwait(false);
			// Last: a UserSort's expression is parsed in a group or data region that may be
			// anywhere in the report, which has to have had its own final pass.
			if (UserSorts != null)
				foreach (UserSort us in UserSorts)
					await us.FinalPass().ConfigureAwait(false);

            _DataCache.TrimExcess();	// reduce size of array of expressions that cache data
			return;
		}

		internal Type CodeType
		{
			get {return _CodeType;}
		}

		internal string ParseFolder
		{
			get {return _ParseFolder;}
		}

		internal int GetObjectNumber()
		{
			_ObjectCount++;
			return _ObjectCount;
		}

		internal void SetObjectNumber(int oc)
		{
			_ObjectCount = oc;
		}

		// Obtain the data for the report
		async internal Task<bool> RunGetData(Report rpt, IDictionary parms)
		{
            bool bRows = false;
			// Step 1- set the parameter values for the runtime
            if (parms != null && ReportParameters != null)
            {
                await ReportParameters.SetRuntimeValues(rpt, parms).ConfigureAwait(false);	// set the parameters
            }

			// Step 2- prep the datasources (ie connect and execute the queries)
            if (this._DataSourcesDefn != null)
            {
                await _DataSourcesDefn.ConnectDataSources(rpt).ConfigureAwait(false);
            }

			// Step 3- obtain the data; applying filters
			if (_DataSetsDefn != null)
			{
				ResetCachedData(rpt);
				bRows = await _DataSetsDefn.GetData(rpt).ConfigureAwait(false);
			}

			// Step 4- cleanup any DB connections
            if (_DataSourcesDefn != null)
            {
                if (!this.ContainsSubreport)
                {
                    _DataSourcesDefn.CleanUp(rpt);	// no subreports means that nothing will use this transaction
                }
            }

			return bRows;
		}

		internal string CreateDynamicName(object ro)
		{
			_DynamicNames++;					// increment the name generator
			string name = "o" + _DynamicNames.ToString();
			_LUDynamicNames.Add(name, ro);
			return name;			
		}

		internal IDictionary LUDynamicNames
		{
			get { return _LUDynamicNames; }
		}
 
		private void ResetCachedData(Report rpt)
		{
            foreach (ICacheData icd in this._DataCache)
            {
                icd.ClearCache(rpt);
            }
		}

		internal async Task Run(IPresent ip)
		{
			if (_Subreport == null)
			{	// do true intialization
				ip.Start();
			}

			if (ip.IsPagingNeeded())
			{
                await RunPage(ip).ConfigureAwait(false);
			}
			else
			{
				if (_PageHeader != null && !(ip is RenderXml))
                    await _PageHeader.Run(ip, null).ConfigureAwait(false);
                await _Body.Run(ip, null).ConfigureAwait(false);
				if (_PageFooter != null && !(ip is RenderXml))
                    await _PageFooter.Run(ip, null).ConfigureAwait(false);
			}

			if (_Subreport == null)
				await ip.End().ConfigureAwait(false);

			if (_DataSourcesDefn != null)
				_DataSourcesDefn.CleanUp(ip.Report());	// datasets may not have been cleaned up
		}

		// The Report's elements, with those of an RDL 2008+ Page element (page size, margins,
		// header and footer, which 2005 has on Report itself) in its place. The Page's own Style,
		// the printed page's border, has no 2005 counterpart.
		private static System.Collections.Generic.IEnumerable<XmlNode> ReportChildren(XmlNode report)
		{
			foreach (XmlNode child in report.ChildNodes)
			{
				if (child.NodeType == XmlNodeType.Element && child.LocalName == "Page")
				{
					foreach (XmlNode pageChild in child.ChildNodes)
						if (!(pageChild.NodeType == XmlNodeType.Element && pageChild.LocalName == "Style"))
							yield return pageChild;
				}
				else
					yield return child;
			}
		}

		// Layout blocks are only needed when the report can be paged across. Fixed content that fits
		// the page width is left alone, so it pays nothing for vertical layout.
		private bool HorizontalPagingEnabled(Pages pgs)
		{
			float width = PageWidth.Points - LeftMargin.Points - RightMargin.Points;
			if (width <= 0 || Body.Columns > 1 || ClipToMargins || !HorizontalPaging)
				return false;
			float edge = PageWidth.Points - LeftMargin.Points;
			return MayExceedWidth(_Body.ReportItems?.Items, 0f, edge);
		}

		// Whether any item can be wider than the printable area: dynamic regions (a matrix, a
		// tablix, a subreport) can grow, and fixed ones are measured from their design.
		private static bool MayExceedWidth(System.Collections.Generic.IEnumerable<ReportItem> items, float left, float width)
		{
			if (items == null)
				return false;
			foreach (ReportItem ri in items)
			{
				float itemLeft = left + (ri.Left == null ? 0f : ri.Left.Points);
				if (ri is Matrix || ri is Tablix || ri is Subreport)
					return true;
				if (ri is Table table)
				{
					float tableWidth = 0;
					foreach (TableColumn tc in table.TableColumns)
						tableWidth += tc.Width.Points;
					if (itemLeft + tableWidth > width + global::Majorsilence.Reporting.Rdl.HorizontalPaging.Tolerance)
						return true;
					foreach (TableRow tr in TableRowsOf(table))
						foreach (TableCell cell in tr.TableCells.Items)
							if (cell.ReportItems != null && MayExceedWidth(cell.ReportItems.Items, itemLeft, width))
								return true;
					continue;
				}
				if (ri is Rectangle rect)
				{
					if (ri.Width != null && itemLeft + ri.Width.Points > width + global::Majorsilence.Reporting.Rdl.HorizontalPaging.Tolerance)
						return true;
					if (rect.ReportItems != null && MayExceedWidth(rect.ReportItems.Items, itemLeft, width))
						return true;
					continue;
				}
				if (ri is List list)
				{
					if (list.ReportItems != null && MayExceedWidth(list.ReportItems.Items, itemLeft, width))
						return true;
					continue;
				}
				if (ri is Chart || ri is CustomReportItem || ri is Map || ri is Textbox || ri is Line || ri is Image)
				{
					if (ri.Width != null && itemLeft + ri.Width.Points > width + global::Majorsilence.Reporting.Rdl.HorizontalPaging.Tolerance)
						return true;
					continue;
				}
				return true;	// unknown region: take no chances
			}
			return false;
		}

		private static System.Collections.Generic.IEnumerable<TableRow> TableRowsOf(Table table)
		{
			if (table.Header?.TableRows != null)
				foreach (TableRow tr in table.Header.TableRows.Items)
					yield return tr;
			if (table.Details?.TableRows != null)
				foreach (TableRow tr in table.Details.TableRows.Items)
					yield return tr;
			if (table.Footer?.TableRows != null)
				foreach (TableRow tr in table.Footer.TableRows.Items)
					yield return tr;
			if (table.TableGroups != null)
				foreach (TableGroup tg in table.TableGroups.Items)
				{
					if (tg.Header?.TableRows != null)
						foreach (TableRow tr in tg.Header.TableRows.Items)
							yield return tr;
					if (tg.Footer?.TableRows != null)
						foreach (TableRow tr in tg.Footer.TableRows.Items)
							yield return tr;
				}
		}

		/// <summary>Adds the first page, named by InitialPageName, and resets the page globals.</summary>
		internal async Task StartPages(Pages pgs)
		{
			pgs.AddPage(new Page(1));
			Report rpt = pgs.Report;
			rpt.PageNumber = rpt.TotalPages = rpt.OverallPageNumber = rpt.OverallTotalPages = 1;
			rpt.ResetDocumentMap();
			rpt.PageName = null;
			if (_InitialPageName != null)
				pgs.SetPageName(await _InitialPageName.EvaluateString(rpt, null).ConfigureAwait(false));
		}

		internal async Task RunPage(IPresent ip)
		{
			Pages pgs = new Pages(ip.Report());
			pgs.TrackBlocks = HorizontalPagingEnabled(pgs);
			try
			{
				await StartPages(pgs).ConfigureAwait(false);	// kick it off with a new page

                // Create all the pages
                await _Body.RunPage(pgs).ConfigureAwait(false);
				pgs.Report.EndDocumentMapBody();	// the page header and footer are not in the document map

 				if (pgs.LastPage.IsEmpty()&& pgs.PageCount > 1)	// get rid of extraneous pages which
					pgs.RemoveLastPage();			//   can be caused by region page break at end
				pgs.SplitAcross(this);
				await pgs.RunHiddenByPage().ConfigureAwait(false);	// the page count is known now
				await pgs.RunTotalPagesTexts().ConfigureAwait(false);

				// Now create the headers and footers for all the pages (as needed)
				if (_PageHeader != null)
                    await _PageHeader.RunPage(pgs).ConfigureAwait(false);
				if (_PageFooter != null)
                    await _PageFooter.RunPage(pgs).ConfigureAwait(false);
				pgs.Report.CurrentPage = null;

                pgs.SortPageItems();             // Handle ZIndex ordering of pages

                await ip.RunPages(pgs).ConfigureAwait(false);
			}
			finally
			{
				pgs.CleanUp();		// always want to make sure we clean this up since 
				if (_DataSourcesDefn != null)
					_DataSourcesDefn.CleanUp(pgs.Report);	// ensure datasets are cleaned up
			}

			return;
		}

		internal string Description
		{
			get { return  _Description; }
			set {  _Description = value; }
		}

		internal string Author
		{
			get { return  _Author; }
			set {  _Author = value; }
		}

		internal int AutoRefresh
		{
			get { return  _AutoRefresh; }
			set {  _AutoRefresh = value; }
		}

        internal List<ICacheData> DataCache
		{
			get { return _DataCache; }
		}

		internal DataSourcesDefn DataSourcesDefn
		{
			get { return  _DataSourcesDefn; }
		}

		internal DataSetsDefn DataSetsDefn
		{
			get { return  _DataSetsDefn; }
		}

		internal Body Body
		{
			get { return  _Body; }
			set {  _Body = value; }
		}

		internal Code Code
		{
			get {return _Code;}
		}

		internal ReportParameters ReportParameters
		{
			get { return  _ReportParameters; }
			set {  _ReportParameters = value; }
		}

		internal Variables Variables
		{
			get { return _Variables; }
		}

		internal Custom Customer
		{
			get { return  _Customer; }
			set {  _Customer = value; }
		}

		bool _Kerning;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;Kerning&gt;true&lt;/Kerning&gt;&lt;/Custom&gt;</c>: its text is measured
		/// and drawn with the font's pair kerning, as GDI-based printing sets it, so that its lines are as wide
		/// as that output's. Off by default.
		/// </summary>
		internal bool Kerning => _Kerning;

		string _UnkernedCharacters;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;UnkernedCharacters&gt;.,&lt;/UnkernedCharacters&gt;&lt;/Custom&gt;</c>:
		/// with <see cref="Kerning"/>, no pair of which either character is one of these is kerned, where it
		/// is measured or drawn. GDI-based printing that kerns "To" and "AV" can leave "P." and "y," at their
		/// glyphs' own advances. Null, kerning every pair, by default.
		/// </summary>
		internal string UnkernedCharacters => _UnkernedCharacters;

		int _AdvanceUnitsPerInch;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;AdvanceUnitsPerInch&gt;1440&lt;/AdvanceUnitsPerInch&gt;&lt;/Custom&gt;</c>:
		/// its text is placed by a width that gives each glyph a whole number of these units, as a print
		/// layout kept in twips does, and drawn at the font's own advances. That width sets where
		/// right-aligned and centred text starts, where the next run of html text starts, and how much a
		/// justified line has left for its spaces, which share it in whole units, the odd ones going to the
		/// last. Lines break as they do without it. 0, placing text by its drawn width, by default.
		/// </summary>
		internal int AdvanceUnitsPerInch => _AdvanceUnitsPerInch;

		bool _KerningByStretch;

		/// <summary>
		/// The units per inch of a report with <c>&lt;Custom&gt;&lt;KerningByStretch&gt;true&lt;/KerningByStretch&gt;&lt;/Custom&gt;</c>
		/// beside <see cref="Kerning"/> and <see cref="AdvanceUnitsPerInch"/>: its lines are kerned as a print layout
		/// kerns them that shapes a stretch of letters, digits or punctuation at a time
		/// (<see cref="Majorsilence.Pdf.TrueTypeFont.KerningStretches"/>). A stretch with a ligature of its font's in
		/// it is not kerned, no pair is kerned across the end of one, and each pair takes whole units. In a
		/// value of several lines, html or a textbox that asks for it (PlacedByStretch), a line's kerned and
		/// unkerned parts are each placed where the width of the ones before them ends; a justified line, or
		/// any other value of one line, is one piece. It takes the place of <see cref="UnkernedCharacters"/>. 0 without it.
		/// </summary>
		internal int StretchKerningUnits => _KerningByStretch && _Kerning ? _AdvanceUnitsPerInch : 0;

		Dictionary<string, LineBreakFont> _LineBreakFonts;

		/// <summary>The report's LineBreakFont of that name, or null.</summary>
		internal LineBreakFont LineBreakFontOf(string name) =>
			_LineBreakFonts != null && _LineBreakFonts.TryGetValue(name, out LineBreakFont font) ? font : null;

		bool _ColumnsAcrossThenDown;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;ColumnDirection&gt;AcrossThenDown&lt;/ColumnDirection&gt;&lt;/Custom&gt;</c>:
		/// with the body in more than one column, a table's detail rows fill a line of columns left to right,
		/// one record to a column, before stepping down to the next line, as a sheet of labels prints. The
		/// default, DownThenAcross, fills a column to the foot of the page before starting the next.
		/// </summary>
		internal bool ColumnsAcrossThenDown => _ColumnsAcrossThenDown;

		bool _ColumnsStartLevel;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;ColumnsStartLevel&gt;true&lt;/ColumnsStartLevel&gt;&lt;/Custom&gt;</c>:
		/// with the body in more than one column, each column after the first starts level with the first,
		/// where the body's table starts on that page, below the body items above it, as Crystal Reports
		/// prints details in columns under its report header. Off by default: a column starts at the top of
		/// the page's body, as in Reporting Services.
		/// </summary>
		internal bool ColumnsStartLevel => _ColumnsStartLevel;

		bool _ClipToMargins;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;ClipToMargins&gt;true&lt;/ClipToMargins&gt;&lt;/Custom&gt;</c>: nothing in its
		/// PDF prints in the page's margins. What reaches past them is cut at their edge, as Crystal Reports
		/// prints a rule or a fill wider than the page. Off by default: it prints to the edge of the paper.
		/// </summary>
		internal bool ClipToMargins => _ClipToMargins;

		bool _ExpressionErrorText = true;

		/// <summary>
		/// Whether a textbox whose Value expression fails prints <c>#Error</c> (the default, as Reporting
		/// Services does) or the engine's former blank. <c>&lt;Custom&gt;&lt;ExpressionErrorText&gt;false
		/// &lt;/ExpressionErrorText&gt;&lt;/Custom&gt;</c> restores the blank.
		/// </summary>
		internal bool ExpressionErrorText => _ExpressionErrorText;
		bool _HorizontalPaging = true;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;HorizontalPaging&gt;false&lt;/HorizontalPaging&gt;&lt;/Custom&gt;</c>:
		/// content wider than the page is clipped at the right margin instead of being carried to
		/// further pages across. On by default, as Reporting Services prints it.
		/// </summary>
		internal bool HorizontalPaging => _HorizontalPaging;

		bool _ConsumeContainerWhitespace;

		/// <summary>
		/// The report's <c>&lt;ConsumeContainerWhitespace&gt;true&lt;/ConsumeContainerWhitespace&gt;</c>:
		/// contents grow into the blank space at the bottom of their container before the container grows,
		/// as Reporting Services lays them out. Off by default: a container grows by its contents' growth
		/// and the space the design leaves below them is kept.
		/// </summary>
		internal bool ConsumeContainerWhitespace => _ConsumeContainerWhitespace;

		(float Dash, float Gap)? _DashPattern;
		(float Dash, float Gap)? _HairlineDashPattern;

		/// <summary>
		/// The report's <c>&lt;Custom&gt;&lt;DashPattern&gt;12 4&lt;/DashPattern&gt;&lt;/Custom&gt;</c>: the lengths in
		/// points of the dashes and gaps its PDF draws Dashed lines and borders with. A dashed bottom border
		/// then starts its first dash at its right end, as Crystal Reports draws it; every other line starts
		/// at its left or top end. Null, the writer's own dashes, by default.
		/// </summary>
		internal (float Dash, float Gap)? DashPattern => _DashPattern;

		/// <summary>
		/// The same for lines thinner than half a point, <c>&lt;HairlineDashPattern&gt;11 5&lt;/HairlineDashPattern&gt;</c>:
		/// Crystal Reports draws a hairline's dashes a point shorter. Null where only
		/// <see cref="DashPattern"/> is given, which they then take.
		/// </summary>
		internal (float Dash, float Gap)? HairlineDashPattern => _HairlineDashPattern;

		// A dash and a gap in points, "12 4"; null when absent or not two finite lengths of at least the
		// 0.001 a PDF writes (StrokeStyle.WithDashPattern).
		private (float Dash, float Gap)? DashPatternOf(string name)
		{
			string text = CustomValue(_Customer, name);
			if (string.IsNullOrEmpty(text)) return null;
			string[] parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length == 2
				&& float.TryParse(parts[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float dash)
				&& float.TryParse(parts[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float gap)
				&& dash >= 0.001f && gap >= 0.001f && !float.IsInfinity(dash) && !float.IsInfinity(gap))
				return (dash, gap);
			rl.LogError(4, name + " '" + text + "' is not a dash and a gap in points, as in '12 4'. Ignored.");
			return null;
		}

		// The text of the named element directly under the report's Custom element, or null.
		private static string CustomValue(Custom custom, string name)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == name)
					return xNode.InnerText.Trim();
			}
			return null;
		}

		internal string Name
		{
			get { return _Name == null? null: _Name.Nm; }
			set { _Name = new Name(value); }
		}

		/// <summary>The report gives no Width: the page's stands in, and says nothing of the design.</summary>
		internal bool WidthAssumed { get; private set; }

		internal RSize Width
		{
			get 
			{
				if (_Width == null)			// Shouldn't be need since technically Width is required (I let it slip)	
					_Width = PageWidth;		// Not specified; assume page width

				return  _Width; 
			}
			set {  _Width = value; }
		}

		internal PageHeader PageHeader
		{
			get { return  _PageHeader; }
			set {  _PageHeader = value; }
		}

		internal PageFooter PageFooter
		{
			get { return  _PageFooter; }
			set {  _PageFooter = value; }
		}

		internal RSize PageHeight
		{
			get 
			{
				if (this.Subreport != null)
					return Subreport.OwnerReport.PageHeight;

				if (_PageHeight == null)			// default height is 11 inches
					_PageHeight = new RSize(this, "11 in");
				return  _PageHeight; 
			}
			set {  _PageHeight = value; }
		}

		internal float PageHeightPoints
		{
			get 
			{
				return PageHeight.Points;
			}
		}

		internal RSize PageWidth
		{
			get 
			{
				if (this.Subreport != null)
					return Subreport.OwnerReport.PageWidth;

				if (_PageWidth == null)				// default width is 8.5 inches
					_PageWidth = new RSize(this, "8.5 in");

				return  _PageWidth; 
			}
			set {  _PageWidth = value; }
		}

		internal float PageWidthPoints
		{
			get 
			{
				return PageWidth.Points;
			}
		}

		internal RSize LeftMargin
		{
			get 
			{
                if (Subreport != null)
                {
                    if (Subreport.Left == null)
                        Subreport.Left = new RSize(this, "0 in");
                    return Subreport.Left + Subreport.OwnerReport.LeftMargin + new RSize(this, Subreport.ContainerOffset.ToString(System.Globalization.CultureInfo.InvariantCulture) + "pt");
                }

				if (_LeftMargin == null)
					_LeftMargin = new RSize(this, "0 in");
				return  _LeftMargin; 
			}
			set {  _LeftMargin = value; }
		}

		internal RSize RightMargin
		{
			get 
			{ 
				if (Subreport != null)
					return Subreport.OwnerReport.RightMargin;

				if (_RightMargin == null)
					_RightMargin = new RSize(this, "0 in");
				return  _RightMargin; 
			}
			set {  _RightMargin = value; }
		}

		internal RSize TopMargin
		{
			get 
			{ 
				if (Subreport != null)
					return Subreport.OwnerReport.TopMargin;

				if (_TopMargin == null)
					_TopMargin = new RSize(this, "0 in");
				return  _TopMargin; 
			}
			set {  _TopMargin = value; }
		}

		internal float TopOfPage
		{
			get 
			{
				if (this.Subreport != null)
					return Subreport.OwnerReport.TopOfPage;

				float y = TopMargin.Points;
				if (this._PageHeader != null)
					y += _PageHeader.Height.Points;
				return y;
			}
		}

		internal RSize BottomMargin
		{
			get 
			{ 
				if (Subreport != null)
					return Subreport.OwnerReport.BottomMargin;

				if (_BottomMargin == null)
					_BottomMargin = new RSize(this, "0 in");
				return  _BottomMargin; 
			}
			set {  _BottomMargin = value; }
		}
 
		internal float BottomOfPage		// this is the y coordinate just above the page footer
		{
			get 
			{
				if (this.Subreport != null)
					return Subreport.OwnerReport.BottomOfPage;

				// calc size of bottom margin + footer
				float y = BottomMargin.Points;		
				if (this._PageFooter != null)
					y += _PageFooter.Height.Points;

				// now get the absolute coordinate
				y = PageHeight.Points - y;
				return y;
			}
		}

		internal EmbeddedImages EmbeddedImages
		{
			get { return  _EmbeddedImages; }
			set {  _EmbeddedImages = value; }
		}

		internal Expression Language
		{
			get { return  _Language; }
			set {  _Language = value; }
		}

		// The report's language when that needs no evaluation.
		internal bool TryEvalLanguage(out string language)
		{
			if (_Language == null)
			{
				language = CultureInfo.CurrentCulture.Name;
				return true;
			}

			return _Language.TryEvaluateString(out language);
		}

		internal async Task<string> EvalLanguage(Report rpt, Row r)
		{
			if (_Language == null)
			{
				CultureInfo ci = CultureInfo.CurrentCulture;
				return ci.Name;				
			}

			return await _Language.EvaluateString(rpt, r).ConfigureAwait(false);
		}

		internal CodeModules CodeModules
		{
			get { return  _CodeModules; }
			set {  _CodeModules = value; }
		}

		internal Classes Classes			  
		{
			get { return  _Classes; }
			set {  _Classes = value; }
		}

		internal string DataTransform
		{
			get { return  _DataTransform; }
			set {  _DataTransform = value; }
		}

		internal string DataSchema
		{
			get { return  _DataSchema; }
			set {  _DataSchema = value; }
		}

		internal string DataElementName
		{
			get 
			{
				return _DataElementName == null? "Report": _DataElementName;
			}
			set {  _DataElementName = value; }
		}

		internal DataElementStyleEnum DataElementStyle
		{
			get { return  _DataElementStyle; }
			set {  _DataElementStyle = value; }
		}

		internal IDictionary LUGlobals
		{
			get { return  _LUGlobals; }
		}

		internal IDictionary LUUser
		{
			get { return  _LUUser; }
		}
		
		internal IDictionary LUReportItems
		{
			get { return  _LUReportItems; }
		}
		
		internal IDictionary LUAggrScope
		{
			get { return  _LUAggrScope; }
		}

		internal IDictionary LUReportParameters
		{
			get 
			{
				if (_ReportParameters != null && 
					_ReportParameters.Items != null)
					return  _ReportParameters.Items; 
				else
					return null;
			}
		}

		internal IDictionary LUEmbeddedImages
		{
			get { return _LUEmbeddedImages; }
		}

		private static readonly string[] PageGlobals =
			{ "Globals!TotalPages", "Globals!OverallTotalPages", "Globals!PageNumber", "Globals!OverallPageNumber", "Globals!PageName" };

		string[] _PageNames;	// what an expression names to read one of them; see FindPageNames

		/// <summary>
		/// Whether an expression of this report reads the page count, number or name: the global
		/// itself, a parameter it is passed to a subreport in, or a calculated field that reads one
		/// of these.
		/// </summary>
		internal bool ReadsPageGlobals(Expression e) => ReadsOneOf(e, _PageNames ??= FindPageNames());

		// What an expression of this report names to read one of the page globals: the globals
		// themselves, in a subreport the parameters it is passed them in, and the calculated fields
		// that read one of these. Looked for once the report runs, when a subreport knows its parent.
		private string[] FindPageNames()
		{
			var names = new List<string>(PageGlobals);
			if (Subreport != null)
				foreach (SubreportParameter p in Subreport.PageParameters)
					names.Add("Parameters!" + p.Name.Nm);

			var calculated = new List<Field>();
			if (DataSetsDefn != null)
				foreach (DataSetDefn ds in DataSetsDefn.Items.Values)
					if (ds.Fields != null)
						foreach (Field f in ds.Fields)
							if (f.Value != null)
								calculated.Add(f);
			int i;		// one may read another, whichever comes first
			while ((i = calculated.FindIndex(f => ReadsOneOf(f.Value, names))) >= 0)
			{
				names.Add("Fields!" + calculated[i].Name.Nm);
				calculated.RemoveAt(i);
			}
			return names.ToArray();
		}

		private static bool ReadsOneOf(Expression e, IEnumerable<string> names)
		{
			string source = e?.Source;
			if (source == null)
				return false;
			foreach (string name in names)
				if (Names(source, name))
					return true;
			return false;
		}

		// Whether an expression names a global, parameter or field: Fields!Page is not Fields!Pages.
		private static bool Names(string source, string name)
		{
			for (int i = source.IndexOf(name, StringComparison.OrdinalIgnoreCase); i >= 0;
				i = source.IndexOf(name, i + 1, StringComparison.OrdinalIgnoreCase))
			{
				int end = i + name.Length;
				if (end == source.Length || !char.IsLetterOrDigit(source[end]) && source[end] != '_')
					return true;
			}
			return false;
		}

		internal Subreport Subreport
		{
			get { return _Subreport; }
			set { _Subreport = value; }
		}

		internal bool ContainsSubreport
		{
			get {return _ContainsSubreport;}
			set {_ContainsSubreport = value;}
		}

		internal string OverwriteConnectionString
		{
			get {return _OverwriteConnectionString;}
			set {_OverwriteConnectionString = value;}
		}

		internal bool OverwriteInSubreport
		{
			get {return _OverwriteInSubreport;}
			set {_OverwriteInSubreport = value;}
		}

		/// <summary>
		/// The interactive sorts (UserSort) on each level they sort: a Grouping, or a data region
		/// for its detail rows. Filled in the final pass; null when the report has none.
		/// </summary>
		internal Dictionary<ReportLink, List<UserSortBinding>> UserSortBindings { get; set; }

		/// <summary>The textboxes' UserSorts, given their final pass after everything else's.</summary>
		internal List<UserSort> UserSorts { get; set; }

		/// <summary>The report was parsed with RDLParser.NativeTablix; its subreports are too.</summary>
		internal bool NativeTablix { get; set; }

		/// <summary>The report or subreport was written to RDL 2008 or later and rewritten by
		/// Rdl2008Normalizer (or run natively). SSRS 2008+ semantics apply where they differ from
		/// this engine's 2005 shape, such as an unscoped aggregate in a detail row.</summary>
		internal bool Rdl2008OrLater { get; set; }

		internal bool SkipDatabaseSchemaValidation
		{
			get {return _SkipDatabaseSchemaValidation;}
			set {_SkipDatabaseSchemaValidation = value;}
		}

		internal int ErrorMaxSeverity
		{
			get 
			{
				if (this.rl == null)
					return 0;
				else
					return rl.MaxSeverity;
			}
		}

		internal IList ErrorItems
		{
			get
			{
				if (this.rl == null)
					return null;
				else
					return rl.ErrorItems;
			}
		}

		internal void ErrorReset()
		{
			if (this.rl == null)
				return;
			rl.Reset();
			return;
		}

		private bool _disposed = false;

		/// <summary>
		/// Dispose of resources held by ReportDefn including data sources and embedded images.
		/// </summary>
		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		/// <summary>
		/// Protected implementation of Dispose pattern.
		/// </summary>
		/// <param name="disposing">True if called from Dispose(), false if called from finalizer</param>
		protected virtual void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			if (disposing)
			{
				// Dispose managed resources
				if (_DataSourcesDefn != null)
				{
					_DataSourcesDefn.CleanUp(null);
					_DataSourcesDefn = null;
				}

				// Clear collections that may hold references to resources
				if (_DataCache != null)
				{
					_DataCache.Clear();
					_DataCache = null;
				}

				if (_LUReportItems != null)
				{
					_LUReportItems.Clear();
					_LUReportItems = null;
				}

				if (_LUAggrScope != null)
				{
					_LUAggrScope.Clear();
					_LUAggrScope = null;
				}

				if (_LUEmbeddedImages != null)
				{
					_LUEmbeddedImages.Clear();
					_LUEmbeddedImages = null;
				}

				if (_LUDynamicNames != null)
				{
					_LUDynamicNames.Clear();
					_LUDynamicNames = null;
				}

				if (_LUGlobals != null)
				{
					_LUGlobals.Clear();
					_LUGlobals = null;
				}

				if (_LUUser != null)
				{
					_LUUser.Clear();
					_LUUser = null;
				}

				// Clear references to other objects
				_DataSetsDefn = null;
				_Body = null;
				_PageHeader = null;
				_PageFooter = null;
				_EmbeddedImages = null;
				_ReportParameters = null;
				_Code = null;
				_CodeModules = null;
				_Classes = null;
			}

			_disposed = true;
		}
	}
}
