

using System;
using System.Xml;
using System.IO;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// For tabular reports, defines the detail rows with grouping and sorting.
	///</summary>
	[Serializable]
	internal class Details : ReportLink
	{
		TableRows _TableRows;	// The details rows for the table. The details rows
								// cannot contain any DataRegions in any of their TableCells.
		Grouping _Grouping;		// The expressions to group the detail data by
		Sorting _Sorting;		// The expressions to sort the detail data by
		Visibility _Visibility;	// Indicates if the details should be hidden	
		Textbox _ToggleTextbox;	//  resolved TextBox for toggling visibility
		Variables _Variables;	// RDL 2008+ variables of the details group
	
		/// <summary>For a Tablix, which sets TableRows and Sorting.</summary>
		internal Details(ReportDefn r, ReportLink p) : base(r, p)
		{
		}

		internal Details(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_TableRows=null;
			_Grouping=null;
			_Sorting=null;
			_Visibility=null;
			_ToggleTextbox = null;
			_Variables = null;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name)
				{
					case "TableRows":
						_TableRows = new TableRows(r, this, xNodeLoop);
						break;
					case "Grouping":
						_Grouping = new Grouping(r, this, xNodeLoop);
						break;
					case "Sorting":
						_Sorting = new Sorting(r, this, xNodeLoop);
						break;
					case "Visibility":
						_Visibility = new Visibility(r, this, xNodeLoop);
						break;
					case "Variables":
						_Variables = new Variables(r, this, xNodeLoop);
						break;
					default:
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Details element " + xNodeLoop.Name + " ignored.");
						break;
				}
			}
			if (_TableRows == null)
				OwnerReport.rl.LogError(8, "Details requires the TableRows element.");
		}
		
		async override internal Task FinalPass()
		{
            await _TableRows.FinalPass().ConfigureAwait(false);
			if (_Grouping != null)
                await _Grouping.FinalPass().ConfigureAwait(false);
			if (_Sorting != null)
                await _Sorting.FinalPass().ConfigureAwait(false);
			if (_Variables != null)
                await _Variables.FinalPass().ConfigureAwait(false);
			if (_Visibility != null)
			{
                await _Visibility.FinalPass().ConfigureAwait(false);
				if (_Visibility.ToggleItem != null)
				{
					_ToggleTextbox = (Textbox) (OwnerReport.LUReportItems[_Visibility.ToggleItem]);
					if (_ToggleTextbox != null)
						_ToggleTextbox.IsToggle = true;
				}
			}
			return;
		}
		
		internal async Task Run(IPresent ip, Rows rs, int start, int end)
		{
			// if no rows output or rows just leave
			if (rs == null || rs.Data == null)
				return;

			// Each record is hidden or shown by its own values. With a ToggleItem every one is run: what
			// is written from here says itself how a collapsed record shows, or cannot expand one.
			bool hides = this.Visibility != null && Visibility.ToggleItem == null;
			for (int r=start; r <= end; r++)
			{
				if (hides && await Visibility.IsHidden(ip.Report(), rs.Data[r]).ConfigureAwait(false))
					continue;
                await _TableRows.Run(ip, rs.Data[r]).ConfigureAwait(false);
			}
			return;
		}
		
		// Prints the record on this page and tells whether it ran past the bottom, in which case it
		// is taken off the page again for the next one, as a row kept together is (TableRow.RunPage).
		private async Task<bool> RunsPastPage(Pages pgs, Row row)
		{
			Table.PageMark start = OwnerTable.MarkPage(pgs);

			OwnerTable.BeginBeneath(pgs.Report);
			await _TableRows.RunPage(pgs, row, false).ConfigureAwait(false);

			bool past = pgs.CurrentPage == start.Page ? start.Page.YOffset > pgs.BottomOfPage : start.LastPage;
			if (!past)
				return false;
			OwnerTable.EndBeneath(pgs, false);
			OwnerTable.TakeBackTo(pgs, start);
			return true;
		}

		internal async Task RunPage(Pages pgs, Rows rs, int start, int end, float footerHeight)
		{
			// if no rows output or rows just leave
			if (rs == null || rs.Data == null)
				return;

			Page p;

			// Body columns filled across then down: each record prints in the next column of the
			// line, at the line's top, and the line after the last column starts below the tallest
			// record in it. A record that does not fit starts a new page, in its first column.
			Body body = OwnerReport.Body;
			bool across = body.AcrossThenDown && OwnerReport.Subreport == null && OwnerTable.Parent?.Parent == body;
			float columnStep = across ? OwnerReport.Width.Points + body.ColumnSpacing.Points : 0;
			int column = 0;
			Page linePage = pgs.CurrentPage;
			float lineTop = linePage.YOffset, lineBottom = lineTop;

			Row row;
			int firstShown = -1;			// the first record not hidden
			for (int r=start; r <= end; r++)
			{
				row = rs.Data[r];
				// Each record is hidden or shown by its own values. A hidden one takes no room, and what
				// is kept with a group's first or last record is kept with the first or last one shown.
				if (this.Visibility != null && await Visibility.IsHidden(pgs.Report, row).ConfigureAwait(false))
					continue;
				if (firstShown < 0)
					firstShown = r;

				p = pgs.CurrentPage;			// this can change after running a row
				Page recordPage = p;
				float recordTop = p.YOffset;
				float hrows = await _TableRows.HeightOfRows(pgs, row).ConfigureAwait(false);	// height of all the rows in the details
				float height = p.YOffset + hrows;

                // add the footerheight that must be on every page
                height += await OwnerTable.GetPageFooterHeight(pgs, row).ConfigureAwait(false);

				bool withFooter = OwnerTable.KeepsGroupFootersWithLastRow && footerHeight > 0
					&& height + footerHeight > pgs.BottomOfPage		// or it makes no difference
					&& await IsLastShown(pgs.Report, rs, r, end).ConfigureAwait(false);
				if (withFooter)
					height += footerHeight;		// on last row; may need additional room for footer
				// A page that holds nothing yet but the headers repeated at its top is not left:
				// RunPageNew keeps it, as a new one would hold no more, so breaking would only
				// print the headers on it again. What does not fit runs past its bottom.
				// The record's rows are kept together as they grow. One that has started the page with
				// its group's header, and does not fit there either, stays under it.
				// The table knows a group by its first record, shown or not.
				bool underItsHeader = r == firstShown && OwnerTable.StaysUnderHeader(pgs.Report, rs.Data[start]);
				bool keepsGrown = OwnerTable.KeepsGrownDetailRowsTogether && OwnerReport.Body.Columns <= 1
					&& !underItsHeader && !p.IsEmpty();
				if (height > pgs.BottomOfPage && !p.IsEmpty() && !withFooter
					&& (!OwnerTable.KeepsDetailRowsTogether || underItsHeader))
				{
					// The record's rows are not kept together: each prints where it fits, and the first
					// that does not fit starts the next page with the rows after it.
					OwnerTable.BeginBeneath(pgs.Report);
					await _TableRows.RunPage(pgs, row, true).ConfigureAwait(false);
				}
				else if (height > pgs.BottomOfPage && !p.IsEmpty()
					|| keepsGrown && await RunsPastPage(pgs, row).ConfigureAwait(false))
				{
					if (r == firstShown && keepsGrown)
						OwnerTable.FirstRecordMoved(pgs.Report, rs.Data[start], p);
					if (across)
					{	// the page's footer goes below the last line, from the left edge
						p.XOffset = 0;
						p.YOffset = lineBottom;
					}
                    await OwnerTable.RunPageFooter(pgs, row, false).ConfigureAwait(false);
					p = OwnerTable.RunPageNew(pgs, p);
                    await OwnerTable.RunPageHeader(pgs, row, false, null).ConfigureAwait(false);
					recordPage = pgs.CurrentPage;
					recordTop = recordPage.YOffset;
					OwnerTable.BeginBeneath(pgs.Report);
                    await _TableRows.RunPage(pgs, row, true).ConfigureAwait(false);   // force checking since header + hrows might be > BottomOfPage
                }
                else if (!keepsGrown)	// or RunsPastPage has printed it
				{
					OwnerTable.BeginBeneath(pgs.Report);
                    await _TableRows.RunPage(pgs, row, hrows > pgs.BottomOfPage).ConfigureAwait(false);
				}
				// A record's rows print over what one of them draws beneath; the next record
				// prints below it (see Table.HoldBeneath).
				OwnerTable.EndBeneath(pgs);

				if (across)
				{
					p = pgs.CurrentPage;
					if (p != recordPage)
					{	// the record ran on to another page: the next line starts below it
						column = 0;
						linePage = p;
						lineTop = lineBottom = p.YOffset;
						p.XOffset = 0;
						continue;
					}
					if (recordPage != linePage)
					{	// the record started a new page, in its first column
						column = 0;
						linePage = recordPage;
						lineTop = lineBottom = recordTop;
					}
					lineBottom = Math.Max(lineBottom, p.YOffset);
					if (++column < body.Columns)
					{
						p.XOffset = columnStep * column;
						p.YOffset = lineTop;
					}
					else
					{
						column = 0;
						p.XOffset = 0;
						p.YOffset = lineTop = lineBottom;
					}
				}
			}
			if (across && column > 0)
			{	// what follows the records prints below their last line, from the left edge
				p = pgs.CurrentPage;
				p.XOffset = 0;
				p.YOffset = lineBottom;
			}
			return;
		}
  
		internal TableRows TableRows
		{
			get { return  _TableRows; }
			set {  _TableRows = value; }
		}

		internal Variables Variables
		{
			get { return _Variables; }
			set { _Variables = value; }
		}

		// Whether the records after r, up to end, are all hidden.
		private async Task<bool> IsLastShown(Report rpt, Rows rs, int r, int end)
		{
			if (this.Visibility == null)
				return r == end;
			while (++r <= end)
				if (!await Visibility.IsHidden(rpt, rs.Data[r]).ConfigureAwait(false))
					return false;
			return true;
		}

		internal Grouping Grouping
		{
			get { return  _Grouping; }
			set {  _Grouping = value; }
		}

		internal Sorting Sorting
		{
			get { return  _Sorting; }
			set {  _Sorting = value; }
		}

		internal Table OwnerTable
		{
			get { return (Table) (this.Parent); }
		}

		internal Visibility Visibility
		{
			get { return  _Visibility; }
			set {  _Visibility = value; }
		}

		internal Textbox ToggleTextbox
		{
			get { return  _ToggleTextbox; }
		}
	}
}
