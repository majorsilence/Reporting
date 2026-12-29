

using System;
using System.Xml;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Majorsilence.Reporting.RdlEngine.Resources;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// The definition of a Subreport (report name, parameters, ...).
	///</summary>
	[Serializable]
	internal class Subreport : ReportItem
	{
		string _ReportName;		// The full path (e.g. �/salesreports/orderdetails�) or
								// relative path (e.g. �orderdetails�) to a subreport.
								// Relative paths start in the same folder as the current
								// 
								// Cannot be an empty string (ignoring whitespace)
		SubReportParameters _Parameters;	//Parameters to the Subreport
								// If the subreport is executed without parameters
								// (and contains no Toggle elements), it will only be
								// executed once (even if it appears inside of a list,
								// table or matrix)
		Expression _NoRows;		// (string)	Message to display in the subreport (instead of the
								// region layout) when no rows of data are available
								// in any data set in the subreport
								// Note: Style information on the subreport applies to
								// this text.
		bool _MergeTransactions;	// Indicates that transactions in the subreport should
								//be merged with transactions in the parent report
								//(into a single transaction for the entire report) if the
								//data sources use the same connection.	
	
		ReportDefn _ReportDefn;	// loaded report definition
		SubreportParameter[] _PageCountParameters;	// those that read the page count; see PageCountParameters
		SubreportParameter[] _PageParameters;	//   and those that read the page number or name too

        // EBN 30/03/2014
        // Store the cross object
        CrossDelegate _SubReportGetContent = new CrossDelegate();

		internal Subreport(ReportDefn r, ReportLink p, XmlNode xNode) :base(r, p, xNode)
		{
			_ReportName=null;
			_Parameters=null;
			_NoRows=null;
			_MergeTransactions=true;
            _SubReportGetContent = r.SubReportGetContent;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "reportname":
						_ReportName = xNodeLoop.InnerText;
						break;
					case "parameters":
						_Parameters = new SubReportParameters(r, this, xNodeLoop);
						break;
					case "norows":
						_NoRows = new Expression(r, this, xNodeLoop, ExpressionType.String);
						break;
					case "mergetransactions":
						_MergeTransactions = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					default:	
						if (ReportItemElement(xNodeLoop))	// try at ReportItem level
							break;
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Image element " + xNodeLoop.Name + " ignored.");
						break;
				}
			}
		
			if (_ReportName == null)
				OwnerReport.rl.LogError(8, "Subreport requires the ReportName element.");
			
			OwnerReport.ContainsSubreport = true;	// owner report contains a subreport
		}

		// Handle parsing of function in final pass
		override async internal Task FinalPass()
		{
			await base.FinalPass().ConfigureAwait(false);

			// Subreports aren't allowed in PageHeader or PageFooter; 
			if (this.InPageHeaderOrFooter())
				OwnerReport.rl.LogError(8, String.Format("The Subreport '{0}' is not allowed in a PageHeader or PageFooter", this.Name == null? "unknown": Name.Nm) );

			if (_Parameters != null)
                await _Parameters.FinalPass().ConfigureAwait(false);
			if (_NoRows != null)
                await _NoRows.FinalPass().ConfigureAwait(false);

			_ReportDefn = await GetReport(OwnerReport.ParseFolder).ConfigureAwait(false);
            if (_ReportDefn != null)    // only null in error case (e.g. subreport not found)
			    _ReportDefn.Subreport = this;
			return;
		}

		async override internal Task Run(IPresent ip, Row row)
		{
			Report r = ip.Report();
            await base.Run(ip, row).ConfigureAwait(false);

			// need to save the owner report and nest in this defintion
			ReportDefn saveReport = r.ReportDefinition;
            NeedPassword np = r.GetDataSourceReferencePassword;   // get current password
            r.SetReportDefinition(_ReportDefn);
			r.Folder = _ReportDefn.ParseFolder;		// folder needs to get set since the id of the report is used by the cache
            r.PassPasswordToSubreport(np);
		
            DataSourcesDefn saveDS = r.ParentConnections;
			if (this.MergeTransactions)
				r.ParentConnections = saveReport.DataSourcesDefn;
			else
				r.ParentConnections = null;

			if (_Parameters == null)
			{	// When no parameters we only retrieve data once
                r.SubreportDataRetrievalTriggerEvent();
				if (r.Cache.Get(this, "report") == null)
				{
                    await r.RunGetData(null).ConfigureAwait(false);
                    if (!r.IsSubreportDataRetrievalDefined)       // if use has defined subreportdataretrieval they might
                        r.Cache.Add(this, "report", this);      //    set the data; so we don't cache
				}
			}
			else
			{
                await SetSubreportParameters(r, row).ConfigureAwait(false);
                r.SubreportDataRetrievalTriggerEvent();     // after the parameters: data set now is filtered with them
                await r.RunGetData(null).ConfigureAwait(false);
			}

            await ip.Subreport(this, row).ConfigureAwait(false);

			r.SetReportDefinition(saveReport);			// restore the current report
			r.ParentConnections = saveDS;				// restore the data connnections
		}

        // How far the container (a Rectangle) shifts the subreport right of the report margin
        internal float ContainerOffset { get; private set; }

        internal override bool IsDocumentMapContainer => true;

        async override internal Task RunPage(Pages pgs, Row row)
        {
        	int documentMap = await BeginDocumentMap(pgs.Report, row).ConfigureAwait(false);
        	try
        	{
        		await RunPageContents(pgs, row).ConfigureAwait(false);
        	}
        	finally
        	{
        		EndDocumentMap(pgs.Report, documentMap);
        	}
        }

        private async Task RunPageContents(Pages pgs, Row row)
		{
			Report r = pgs.Report;
			if (await IsHidden(r, row).ConfigureAwait(false))
				return;

            await base.RunPage(pgs, row).ConfigureAwait(false);

			// need to save the owner report and nest in this defintion
			ReportDefn saveReport = r.ReportDefinition;
            NeedPassword np = r.GetDataSourceReferencePassword;   // get current password

			r.SetReportDefinition(_ReportDefn);
			r.Folder = _ReportDefn.ParseFolder;		// folder needs to get set since the id of the report is used by the cache
            r.PassPasswordToSubreport(np);

			DataSourcesDefn saveDS = r.ParentConnections;
			if (this.MergeTransactions)
				r.ParentConnections = saveReport.DataSourcesDefn;
			else
			    r.ParentConnections = null;

            SubreportRun outerRun = pgs.PageCountRun;
            bool bRows = true;
			if (_Parameters == null)
			{	// When no parameters we only retrieve data once
                r.SubreportDataRetrievalTriggerEvent();
                SubreportWorkClass wc = r.Cache.Get(this, "report") as SubreportWorkClass;

				if (wc == null)
				{   // run report first time; 
					bRows = await r.RunGetData(null).ConfigureAwait(false);
                    if (!r.IsSubreportDataRetrievalDefined)       // if use has defined subreportdataretrieval they might set data
                        r.Cache.Add(this, "report", new SubreportWorkClass(bRows));	    // so we can't cache
				}
                else
                    bRows = wc.bRows;
			}
			else
			{
                await SetSubreportParameters(r, row).ConfigureAwait(false);		// apply the parameters
                if (PageCountParameters.Length > 0)
                    pgs.PageCountRun = new SubreportRun(this, row, pgs);
                // The event follows the parameters: SetData filters the rows it is given at once,
                // so data set in it before them was filtered with the previous instance's values.
                r.SubreportDataRetrievalTriggerEvent();
				bRows = await r.RunGetData(null).ConfigureAwait(false);
			}

			SetPageLeft(r);				// Set the Left attribute since this will be the margin for this report

			SetPagePositionBegin(pgs);

			if (TC == null)
			{	// SetPagePositionBegin leaves YOffset at the bottom of the item above (or the top
				// of the container); the subreport adds no gap of its own, so add it here.
				pgs.CurrentPage.YOffset += RelativeY(r);
				// and the container's offset, which is part of the body's left margin
				ContainerOffset = (Parent as ReportItems).GetXOffset(r) - OwnerReport.LeftMargin.Points;
			}

            float yOffset;

            // Run the subreport when some dataset returned a row, or when it has nothing to
            // repeat over rows. A subreport built around a table, list, matrix or chart has
            // nothing to show without rows and prints its NoRows message instead. One with no
            // data region - text, images, lines, the parameter values its parent passed - is
            // complete without a row, and printing nothing in its place lost all of it.
            if (bRows || !HasDataRegion(_ReportDefn.Body.ReportItems))
            {
                //
                // Run the subreport -- this is the major effort in creating the display objects in the page
                //
                Page startPage = pgs.CurrentPage;
                int firstItem = startPage.Count;
                bool firstPageOnly = FirstPageOnlyOf(Custom);
                int[] laterCounts = firstPageOnly ? pgs.CountsAfter(startPage) : null;
                float designedBottom = startPage.YOffset + (Height == null ? 0 : Height.Points);
                await r.ReportDefinition.Body.RunPage(pgs).ConfigureAwait(false);		// create a the subreport items
                if (firstPageOnly && pgs.CurrentPage != startPage)
                {
                    pgs.CutBackTo(startPage, laterCounts);
                    // A subreport cut at the foot of the page reaches the foot of the page: a
                    // frame around it is drawn down to there, not to the last thing that fitted.
                    // An empty box of that height stands for the room the cut rows had.
                    float top = designedBottom - (Height == null ? 0 : Height.Points);
                    var room = new PageRectangle { H = Math.Max(0, pgs.BottomOfPage - top), SI = new StyleInfo() };
                    startPage.AddObject(room);
                    room.X = 0;
                    room.Y = top;       // AddObject moves an item by the page's offset
                }
                yOffset = pgs.CurrentPage.YOffset;
                // A table row that holds the subreport ends no higher than its tables, lists
                // and matrixes do. What else it drew the row counts for itself, the text and
                // images and not the lines and boxes (TableRow.RunPageRow).
                pgs.CurrentPage.SubreportEnd = Math.Max(pgs.CurrentPage.SubreportEnd, yOffset);
                if (pgs.CurrentPage == startPage)
                    yOffset = Math.Max(yOffset, BottomOfItems(startPage, firstItem, designedBottom));
            }
            else
            {   // Handle NoRows message 
                string msg;
                if (this.NoRows != null)
                    msg = await NoRows.EvaluateString(pgs.Report, null).ConfigureAwait(false);
                else
                    msg = null;

                if (msg != null)
                {
                    PageText pt = new PageText(msg);
                    await SetPagePositionAndStyle(pgs.Report, pt, null).ConfigureAwait(false);

                    if (pt.SI.BackgroundImage != null)
                        pt.SI.BackgroundImage.H = pt.H;		//   and in the background image

                    pgs.CurrentPage.AddObject(pt);

                    yOffset = pt.Y + pt.H;
                }
                else
                    yOffset = pgs.CurrentPage.YOffset;
            }

			r.SetReportDefinition(saveReport);			// restore the current report
			r.ParentConnections = saveDS;				// restore the data connnections
			pgs.PageCountRun = outerRun;

			SetPagePositionEnd(pgs, yOffset);
		}

        // <Custom><FirstPageOnly>true</FirstPageOnly></Custom> asks that the subreport print what
        // fits on the page it starts on and no more: where its content would go on to another
        // page, what it put there is dropped and the report carries on from the page it started
        // on. It is for a subreport in a band that has a fixed place on the page, such as one
        // standing in for a page footer, which has no next page to continue on.
        private static bool FirstPageOnlyOf(Custom custom)
        {
            if (custom == null)
                return false;
            foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
            {
                if (xNode.Name == "FirstPageOnly")
                    return string.Equals(xNode.InnerText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        // Where a subreport ends on its own page: at the lowest bottom of what it drew there, and
        // no higher than its designed bottom. A table, list or matrix moves the page's offset on
        // past its rows, but a textbox, image, line or rectangle does not, so a subreport of
        // free-standing items ended where it started, and the items below it were drawn over its
        // content, or moved up into its designed space when the content fitted it.
        private static float BottomOfItems(Page p, int firstItem, float designedBottom)
        {
            float bottom = designedBottom;
            for (int i = firstItem; i < p.Count; i++)
            {
                PageItem pi = p[i];
                float itemBottom = pi is PageLine pl ? Math.Max(pl.Y, pl.Y2) : pi.Y + pi.H;
                bottom = Math.Max(bottom, itemBottom);
            }
            return bottom;
        }

        // Whether any item here, or inside a Rectangle here, is a data region. A nested
        // Subreport is not one: it decides for itself whether it has rows.
        private static bool HasDataRegion(ReportItems items)
        {
            if (items == null)
                return false;
            foreach (ReportItem ri in items.Items)
            {
                if (ri is DataRegion)
                    return true;
                if (ri is Rectangle rect && HasDataRegion(rect.ReportItems))
                    return true;
            }
            return false;
        }

        internal override void RemoveWC(Report rpt)
        {
            base.RemoveWC(rpt);

            if (_ReportDefn == null)
                return;

            _ReportDefn.Body.RemoveWC(rpt);
        }

		private async Task<ReportDefn> GetReport(string folder)
		{
			string prog;
			string name;

			if (_ReportName[0] == Path.DirectorySeparatorChar ||
				_ReportName[0] == Path.AltDirectorySeparatorChar)
				name = _ReportName;
			else 
				name = Path.Combine (folder, _ReportName);

			if(!Path.HasExtension (name))
				name = Path.ChangeExtension (name, ".rdl");

			// Load and Compile the report
			RDLParser rdlp;
			Report r;
			ReportDefn rdefn=null;
			try
			{
				prog = GetRdlSource(name);
				rdlp =  new RDLParser(prog);
				rdlp.Folder = folder;
				if(OwnerReport.OverwriteInSubreport)
				{
					rdlp.OverwriteConnectionString = OwnerReport.OverwriteConnectionString;
					rdlp.OverwriteInSubreport = OwnerReport.OverwriteInSubreport;
				}
				// A parent report parsed with SkipDatabaseSchemaValidation (real, documented
				// use case: "for SetData() workflows" per ReportDefn's own field comment --
				// pushing data directly instead of connecting to a live database) was never
				// propagated to its own subreports' *separate* RDLParser instance created
				// here, unlike OverwriteConnectionString/OverwriteInSubreport right above.
				// A subreport with its own DataSource then always tried a real DB connection
				// regardless of the parent's setting, failing outright in exactly the
				// SetData() scenario this flag exists to support ("System.Data.SqlClient.dll
				// could not be found" / "Unable to connect to datasource" in an environment
				// with no real database at all, confirmed via a real report's subreport).
				rdlp.SkipDatabaseSchemaValidation = OwnerReport.SkipDatabaseSchemaValidation;
				rdlp.NativeTablix = OwnerReport.NativeTablix;

				r = await rdlp.Parse(OwnerReport.GetObjectNumber()).ConfigureAwait(false);
				OwnerReport.SetObjectNumber(r.ReportDefinition.GetObjectNumber());
				if (r.ErrorMaxSeverity > 0) 
				{
					string err;
					if (r.ErrorMaxSeverity > 4)
						err = string.Format("Subreport {0} failed to compile with the following errors.", this._ReportName);
					else
						err = string.Format("Subreport {0} compiled with the following warnings.", this._ReportName);
					OwnerReport.rl.LogError(r.ErrorMaxSeverity, err);
					OwnerReport.rl.LogError(r.rl);	// log all these errors
					OwnerReport.rl.LogError(0, "End of Subreport errors");
				}
				// If we've loaded the report; we should tell it where it got loaded from
				if (r.ErrorMaxSeverity <= 4) 
				{	
					rdefn = r.ReportDefinition;
				}
			}
			catch (Exception ex)
			{
				OwnerReport.rl.LogError(8, string.Format("Subreport {0} failed with exception. {1}", this._ReportName, ex.Message));
			}
			return rdefn;
		}

		private string GetRdlSource(string name)
		{
			// TODO: at some point might want to provide interface so that read can be controlled
			//         by server:  would allow for caching etc.
            //if (this.OwnerReport)

            // EBN 30/03/2014
            // If a cross object has been defined, use it to get the content of the sub report
            if (_SubReportGetContent.SubReportGetContent != null)
            {
                try
                {
                    return _SubReportGetContent.SubReportGetContent(name);
                }
                catch
                {
                    return null;
                }
            }
   
            StreamReader fs=null;
			string prog=null;
			try
			{
				fs = new StreamReader(name);		
				prog = fs.ReadToEnd();
			}
			finally
			{
				if (fs != null)
					fs.Close();
			}

			return prog;
		}

		private Task SetSubreportParameters(Report rpt, Row row) =>
			SetSubreportParameters(rpt, row, _Parameters.Items);

		internal async Task SetSubreportParameters(Report rpt, Row row, IEnumerable<SubreportParameter> parameters)
		{
			UserReportParameter userp;
			foreach (SubreportParameter srp in parameters)
			{
				userp=null;						
				foreach (UserReportParameter urp in rpt.UserReportParameters)
				{
					if (urp.Name == srp.Name.Nm)
					{
						userp = urp;
						break;
					}
				}
				if (userp == null)
				{	// parameter name not found
					throw new Exception(
						string.Format(Strings.Subreport_Error_SubreportNotParameter, _ReportName, srp.Name.Nm));
				}
				object v = await srp.Value.Evaluate(rpt, row).ConfigureAwait(false);
				await userp.SetValueAsync(v).ConfigureAwait(false);
			}
		}

		internal string ReportName
		{
			get { return  _ReportName; }
			set {  _ReportName = value; }
		}

		internal ReportDefn ReportDefn
		{
			get { return _ReportDefn; }
		}

		// The parameters whose value reads the page count, which is 1 until every page is laid out.
		// Looked for when the subreport first runs: one inside another is read before the other
		// knows what it is passed itself.
		internal SubreportParameter[] PageCountParameters =>
			_PageCountParameters ??= ParametersWhere(OwnerReport.ReadsPageCount);

		// The parameters whose value depends on the page.
		internal SubreportParameter[] PageParameters =>
			_PageParameters ??= ParametersWhere(OwnerReport.ReadsPageGlobals);

		private SubreportParameter[] ParametersWhere(Predicate<Expression> reads) =>
			_Parameters == null
				? Array.Empty<SubreportParameter>()
				: _Parameters.Items.FindAll(p => reads(p.Value)).ToArray();

		internal SubReportParameters Parameters
		{
			get { return  _Parameters; }
			set {  _Parameters = value; }
		}

		internal Expression NoRows
		{
			get { return  _NoRows; }
			set {  _NoRows = value; }
		}

		internal bool MergeTransactions
		{
			get { return  _MergeTransactions; }
			set {  _MergeTransactions = value; }
		}
	}

    /// <summary>
    /// One run of a subreport that is passed the page count. The count is not known until every
    /// page is laid out; the texts that show it are worked out again then (Pages.RunTotalPagesTexts)
    /// with the parameters of the run they were drawn in, as the subreport may have run again
    /// since, for another row. A page number passed beside the count is that of the page the text
    /// is on, as in Crystal Reports: "Page 3 of 12" where the subreport goes on to page 3.
    /// </summary>
    internal sealed class SubreportRun
    {
        readonly Subreport _subreport;
        readonly Row _row;              // the row of the report around it that it ran for
        readonly SubreportRun _outer;   // the run of the subreport it is in, if that is passed the count too
        readonly List<(ReportParameter Parameter, (object, object) Value)> _values = new();

        internal SubreportRun(Subreport subreport, Row row, Pages pgs)
        {
            _subreport = subreport;
            _row = row;
            _outer = Of(subreport.OwnerReport, pgs.PageCountRun);
            foreach (ReportParameter p in subreport.ReportDefn.ReportParameters)
                _values.Add((p, p.SaveRuntimeValue(pgs.Report)));
        }

        /// <summary>
        /// The run of a report's own subreport, of the runs around what is being drawn: a table
        /// around a subreport draws its headers while the subreport runs. Null in the main report.
        /// </summary>
        internal static SubreportRun Of(ReportDefn report, SubreportRun run)
        {
            while (run != null && run._subreport.ReportDefn != report)
                run = run._outer;
            return run;
        }

        /// <summary>
        /// Makes the subreport the current one, with this run's parameters: the page count, now
        /// known, and the number in them are those of the page the globals are set for.
        /// </summary>
        internal async Task SetParameters(Report rpt)
        {
            if (_outer != null)
                await _outer.SetParameters(rpt).ConfigureAwait(false);
            rpt.SetReportDefinition(_subreport.ReportDefn);
            foreach (var (parameter, value) in _values)
                parameter.RestoreRuntimeValue(rpt, value);
            await _subreport.SetSubreportParameters(rpt, _row, _subreport.PageParameters).ConfigureAwait(false);
        }
    }

    class SubreportWorkClass
    {
        internal bool bRows;
        internal SubreportWorkClass(bool rows)
        {
            bRows = rows;
        }
    }
}
