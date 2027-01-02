

using System;
using System.Xml;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// DataRegion base class definition and processing.
	/// Warning if you inherit from DataRegion look at Expression.cs first.
	///</summary>
	[Serializable]
	internal class DataRegion : ReportItem
	{
		bool _KeepTogether;		// Indicates the entire data region (all
								// repeated sections) should be kept
								// together on one page if possible.
		Expression _NoRows;		// (string) Message to display in the DataRegion
								// (instead of the region layout) when
								// no rows of data are available.
								// Note: Style information on the data region applies to this text
		string _DataSetName;	// Indicates which data set to use for this data region.
								//Mandatory for top level DataRegions
								//(not contained within another
								//DataRegion) if there is not exactly
								//one data set in the report. If there is
								//exactly one data set in the report, the
								//data region uses that data set. (Note:
								//If there are zero data sets in the
								//report, data regions can not be used,
								//as there is no valid DataSetName to
								//use) Ignored for DataRegions that are
								//not top level.
		DataSetDefn _DataSetDefn;	//  resolved data set name;
		bool _PageBreakAtStart; // Indicates the report should page break
								//  at the start of the data region.
		bool _PageBreakAtEnd;	// Indicates the report should page break
								// at the end of the data region.
		Filters _Filters;		// Filters to apply to each row of data in the data region.
		DataRegion _ParentDataRegion;   // when DataRegions are nested; the nested regions have the parent set 
        Expression _PageBreakCondition;
		PageBreakDefn _PageBreak;	// RDL 2008+ PageBreak: Disabled and ResetPageNumber besides the location
        ReportDefn MyReport;
        internal DataRegion(ReportDefn r, ReportLink p, XmlNode xNode):base(r,p,xNode)
		{
			_KeepTogether=false;
			_NoRows=null;
			_DataSetName=null;
			_DataSetDefn=null;
			_PageBreakAtStart=false;
			_PageBreakAtEnd=false;
			_Filters=null;
            _PageBreakCondition = null;
            MyReport = r;
        }

		internal bool DataRegionElement(XmlNode xNodeLoop)
		{
			switch (xNodeLoop.Name.ToLowerInvariant())
			{
				case "keeptogether":
					_KeepTogether = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
					break;
				case "norows":
				case "norowsmessage":	// RDL 2008+ name
					_NoRows = new Expression(OwnerReport, this, xNodeLoop, ExpressionType.String);
					break;
				case "datasetname":
					_DataSetName = xNodeLoop.InnerText;
					break;
				case "pagebreakatstart":
					_PageBreakAtStart = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
					break;
				case "pagebreakatend":
					_PageBreakAtEnd = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
					break;
				case "pagebreak":
					_PageBreak = new PageBreakDefn(OwnerReport, this, xNodeLoop);
					_PageBreakAtStart |= _PageBreak.AtStart;
					_PageBreakAtEnd |= _PageBreak.AtEnd;
					break;
                case "pagebreakcondition":
                case "fyi:pagebreakcondition":
                    _PageBreakCondition = new Expression(OwnerReport, this, xNodeLoop, ExpressionType.Boolean);
                    break;
                case "filters":
					_Filters = new Filters(OwnerReport, this, xNodeLoop);
					break;
				default:	// Will get many that are handled by the specific
							//  type of data region: ie  list,chart,matrix,table
					if (ReportItemElement(xNodeLoop))	// try at ReportItem level
						break;
					return false;
			}
			return true;
		}

		// Handle parsing of function in final pass
		async override internal Task FinalPass()
		{
            if (this is Table)
            {   // Grids don't have any data responsibilities
                Table t = this as Table;
                if (t.IsGrid)
                {
                    await base.FinalPass().ConfigureAwait(false);
                    return;
                }
            }

			// DataRegions aren't allowed in PageHeader or PageFooter; 
			if (this.InPageHeaderOrFooter())
				OwnerReport.rl.LogError(8, String.Format("The DataRegion '{0}' is not allowed in a PageHeader or PageFooter", this.Name == null? "unknown": Name.Nm) );

			ResolveNestedDataRegions();

			if (_ParentDataRegion != null)		// when nested we use the dataset of the parent
			{
				_DataSetDefn = _ParentDataRegion.DataSetDefn;
			}
			else if (_DataSetName != null)
			{
				if (OwnerReport.DataSetsDefn != null)
					_DataSetDefn = (DataSetDefn) OwnerReport.DataSetsDefn.Items[_DataSetName];
				if (_DataSetDefn == null)
				{
					OwnerReport.rl.LogError(8, String.Format("DataSetName '{0}' not specified in DataSets list.", _DataSetName));
				}
			}
			else
			{		// No name but maybe we can default to a single Dataset
				if (_DataSetDefn == null && OwnerReport.DataSetsDefn != null &&
					OwnerReport.DataSetsDefn.Items.Count == 1)
				{
					foreach (DataSetDefn d in OwnerReport.DataSetsDefn.Items.Values) 
					{	
						_DataSetDefn = d;
						break;	// since there is only 1 this will obtain it
					}
				}
				if (_DataSetDefn == null)
					OwnerReport.rl.LogError(8, string.Format("{0} must specify a DataSetName.",this.Name == null? "DataRegions": this.Name.Nm));
			}

			await base.FinalPass().ConfigureAwait(false);

			if (_NoRows != null)
                await _NoRows.FinalPass().ConfigureAwait(false);
			if (_Filters != null)
                await _Filters.FinalPass().ConfigureAwait(false);
            if (_PageBreakCondition != null)
                await _PageBreakCondition.FinalPass().ConfigureAwait(false);
			if (_PageBreak != null)
				await _PageBreak.FinalPass().ConfigureAwait(false);

            return;
		}

		void ResolveNestedDataRegions()
		{
			ReportLink rl = this.Parent;
			while (rl != null)
			{
				if (rl is DataRegion)
				{
					this._ParentDataRegion = rl as DataRegion;
					break;
				}
				rl = rl.Parent;
			}
			return;
		}

		async override internal Task Run(IPresent ip, Row row)
		{
            await base.Run(ip, row).ConfigureAwait(false);
		}

		internal async Task RunPageRegionBegin(Pages pgs)
		{
			if (this.TC == null && this.PageBreakAtStart && !pgs.CurrentPage.IsEmpty()
				&& await PageBreakAllowed(pgs.Report).ConfigureAwait(false))
			{	// force page break at beginning of dataregion
				pgs.NextOrNew();
				pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
				if (_PageBreak != null)
					await _PageBreak.AfterBreak(pgs, null).ConfigureAwait(false);
			}
			await RunPageName(pgs, null).ConfigureAwait(false);
		}

		internal async Task RunPageRegionEnd(Pages pgs)
		{
			if (this.TC == null && this.PageBreakAtEnd && !pgs.CurrentPage.IsEmpty()
				&& await PageBreakAllowed(pgs.Report).ConfigureAwait(false))
			{	// force page break at end of dataregion
				pgs.NextOrNew();
				pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
				if (_PageBreak != null)
					await _PageBreak.AfterBreak(pgs, null).ConfigureAwait(false);
			}
		}

		// The region's own page break may be gated: by an fyi PageBreakCondition, which must be
		// true, and by 2008 R2's PageBreak/Disabled, which must not be.
		private async Task<bool> PageBreakAllowed(Report rpt)
		{
			if (_PageBreakCondition != null && !await _PageBreakCondition.EvaluateBoolean(rpt, null).ConfigureAwait(false))
				return false;
			return _PageBreak == null || !await _PageBreak.IsDisabled(rpt, null).ConfigureAwait(false);
		}

		internal async Task<bool> AnyRows(IPresent ip, Rows data)
		{
			if (data == null || data.Data == null ||
				data.Data.Count <= 0)
			{
				string msg;
				if (this.NoRows != null)
					msg = await NoRows.EvaluateString(ip.Report(), null).ConfigureAwait(false);
				else
					msg = null;
                await ip.DataRegionNoRows(this, msg).ConfigureAwait(false);
				return false;
			}

			return true;
		}

		internal async Task<bool> AnyRowsPage(Pages pgs, Rows data)
		{
			return (await AnyRowsPageResult(pgs, data).ConfigureAwait(false)).hasRows;
		}

		// Also says whether a NoRows message was printed: that occupies space, unlike an empty
		// region with nothing to show.
		internal async Task<(bool hasRows, bool printedNoRows)> AnyRowsPageResult(Pages pgs, Rows data)
		{
			if (data != null && data.Data != null &&
				data.Data.Count > 0)
				return (true, false);

			string msg;
			if (this.NoRows != null)
				msg = await NoRows.EvaluateString(pgs.Report, null).ConfigureAwait(false);
			else
				msg = null;

			if (msg == null)
				return (false, false);

			// OK we have a message we need to put out
			await RunPageRegionBegin(pgs).ConfigureAwait(false);				// still perform page break if needed

			PageText pt = new PageText(msg);
            await SetPagePositionAndStyle(pgs.Report, pt, null).ConfigureAwait(false);

			if (pt.SI.BackgroundImage != null)
				pt.SI.BackgroundImage.H = pt.H;		//   and in the background image

			pgs.CurrentPage.AddObject(pt);

			await RunPageRegionEnd(pgs).ConfigureAwait(false);					// perform end page break if needed

            SetPagePositionEnd(pgs, pt.Y + pt.H);
            
            return (false, true);
		}

		internal async Task<Rows> GetFilteredData(Report rpt, Row row)
		{
			try
			{
				Rows data;
				if (this._Filters == null)
				{
					if (this._ParentDataRegion == null)
					{
						data = DataSetDefn.Query.GetMyData(rpt);
						return data == null? null: new Rows(rpt, data);	// We need to copy in case DataSet is shared by multiple DataRegions
					}
					else
						return GetNestedData(rpt, row);
				}

				if (this._ParentDataRegion == null)
				{
					data = DataSetDefn.Query.GetMyData(rpt);
					if (data != null)
						data = new Rows(rpt, data);
				}
				else
					data = GetNestedData(rpt, row);

				if (data == null)
					return null;

				List<Row> ar = new List<Row>();
				foreach (Row r in data.Data)
				{
					if (await _Filters.Apply(rpt, r).ConfigureAwait(false))
						ar.Add(r);
				}
                ar.TrimExcess();
				data.Data = ar;
                await _Filters.ApplyFinalFilters(rpt, data, true).ConfigureAwait(false);

				// Adjust the rowcount
				int rCount = 0;
				foreach (Row r in ar)
				{
					r.RowNumber = rCount++;
				}
				return data;
			}
			catch (Exception e)
			{
				this.OwnerReport.rl.LogError(8, e.Message);
				return null;
			}
		}

		Rows GetNestedData(Report rpt, Row row)
		{
			if (row == null)
				return null;

			// The scope is the nearest one around the region. In a table that is what its cell is in,
			// whatever the table itself is in: a List's group holds all the table's rows.
			ReportLink rl = this.Parent;
			while (rl != null)
			{
				if (rl is TableGroup || rl is List || rl is MatrixCell || rl is Details)
					break;
				if ((rl is Header || rl is Footer) && rl.Parent is Table)
					return row.R == null ? null : new Rows(rpt, row.R, 0, row.R.Data.Count - 1, null);
				rl = rl.Parent;
			}
			if (rl == null)
				return null;			// should have been caught as an error

			Grouping g=null;
			if (rl is TableGroup)
			{
				TableGroup tg = rl as TableGroup;
				g = tg.Grouping;
			}
			else if (rl is List)
			{
				List l = rl as List;
				g = l.Grouping;
			}
			else if (rl is Details d)
			{
				// Details with a Grouping print once for each instance of it, else for each row. So do
				// those of a recursive group, whose instance's rows are those of the ones under it too.
				g = d.Grouping;
				if (g == null || g.ParentGroup != null)
				{
					int at = row.R == null ? -1 : row.R.Data.IndexOf(row);
					return at < 0 ? null : new Rows(rpt, row.R, at, at, null);
				}
			}
			else if (rl is MatrixCell)
			{
				MatrixCellEntry mce = this.GetMC(rpt);
				return new Rows(rpt, mce.Data);
			}
			if (g == null)
			{
				// A List without a Grouping, or a 2008 details group read as one, repeats for each
				// record, and that record is the scope of what it holds. RDL 2005 asks for a Grouping
				// in a List that holds data regions; without one they print the record too. A region
				// that names another dataset has no rows of it here.
				return NamesAnotherDataSet ? null : Rows.CreateFromRow(rpt, row);
			}

			GroupEntry ge = row.R.CurrentGroups[g.GetIndex(rpt)];

			return new Rows(rpt, row.R, ge.StartRow, ge.EndRow, null);
		}

		// A nested region has the dataset of the region around it, whatever its DataSetName.
		private bool NamesAnotherDataSet =>
			_DataSetName != null && OwnerReport.DataSetsDefn?[_DataSetName] != _DataSetDefn;

		internal void DataRegionFinish()
		{
			// All dataregion names need to be saved!
			if (this.Name != null)
			{
				try
				{
					OwnerReport.LUAggrScope.Add(this.Name.Nm, this);		// add to referenceable regions
				}
				catch // wish duplicate had its own exception
				{
					OwnerReport.rl.LogError(8, "Duplicate name '" + this.Name.Nm + "'.");
				}
			}
			return;
		}

		internal bool KeepTogether
		{
			get { return  _KeepTogether; }
			set {  _KeepTogether = value; }
		}

		internal Expression NoRows
		{
			get { return  _NoRows; }
			set {  _NoRows = value; }
		}

        internal string DataSetName
		{
			get { return  _DataSetName; }
			set {  _DataSetName = value; }
		}

		internal DataSetDefn DataSetDefn
		{
			get { return  _DataSetDefn; }
			set {  _DataSetDefn = value; }
		}

		internal bool PageBreakAtStart
		{
			get { return  _PageBreakAtStart; }
			set {  _PageBreakAtStart = value; }
		}

		internal bool PageBreakAtEnd
		{
			get { return  _PageBreakAtEnd; }
			set {  _PageBreakAtEnd = value; }
		}

		internal Filters Filters
		{
			get { return  _Filters; }
			set {  _Filters = value; }
		}
	}
}
