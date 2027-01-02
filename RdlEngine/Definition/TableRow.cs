

using System;
using System.Xml;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using Majorsilence.Reporting.RdlEngine.Resources;
using System.Threading.Tasks;

using Majorsilence.Forms.Drawing;
using System.Drawing;  // value types (Color, Point, Size, Rectangle, ...) come from System.Drawing.Primitives

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// TableRow represents a Row in a table.  This can be part of a header, footer, or detail definition.
	///</summary>
	[Serializable]
	internal class TableRow : ReportLink
	{
		TableCells _TableCells;	// Contents of the row. One cell per column
		RSize _Height;				// Height of the row
		Visibility _Visibility;		// Indicates if the row should be hidden		
		bool _CanGrow;			// indicates that row height can increase in size
		bool _CanShrink;		// indicates that row height can decrease in size
		internal bool RepeatOnNewPage;	// a heading row repeated on each page (RDL 2008 member)
		internal bool KeepWithGroupAfter;	// a heading row kept with the group after it (RDL 2008 member)
		List<Textbox> _GrowList;	// list of TextBox's that need to be checked for growth
		List<TableCell> _Covering;	// cells of rows above that span into this row
		List<TableCell> _SpanEnds;	// those of them whose span ends with this row

		/// <summary>
		/// A Tablix row: its TablixRow's height, a visibility (the row's own, else its hierarchy
		/// member's), and the cells from their CellContents (null for a position a span covers).
		/// </summary>
		internal TableRow(ReportDefn r, ReportLink p, XmlNode height, XmlNode visibility, IEnumerable<XmlNode> cellContents, bool repeatOnNewPage = false, bool keepWithGroupAfter = false) : base(r, p)
		{
			RepeatOnNewPage = repeatOnNewPage;
			KeepWithGroupAfter = keepWithGroupAfter;
			_TableCells = new TableCells(r, this, cellContents);
			if (height != null)
				_Height = new RSize(r, height);
			else
				OwnerReport.rl.LogError(8, "TablixRow requires the Height element.");
			if (visibility != null)
				_Visibility = new Visibility(r, this, visibility);
		}

		internal TableRow(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_TableCells=null;
			_Height=null;
			_Visibility=null;
			_CanGrow = false;
			_CanShrink = false;
			_GrowList = null;
			RepeatOnNewPage = xNode.Attributes != null
				&& string.Equals(xNode.Attributes["RepeatOnNewPage"]?.Value, "true", StringComparison.OrdinalIgnoreCase);
			KeepWithGroupAfter = xNode.Attributes != null
				&& string.Equals(xNode.Attributes["KeepWithGroup"]?.Value, "After", StringComparison.OrdinalIgnoreCase);

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name)
				{
					case "TableCells":
						_TableCells = new TableCells(r, this, xNodeLoop);
						break;
					case "Height":
						_Height = new RSize(r, xNodeLoop);
						break;
					case "Visibility":
						_Visibility = new Visibility(r, this, xNodeLoop);
						break;
					default:
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown TableRow element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			if (_TableCells == null)
				OwnerReport.rl.LogError(8, "TableRow requires the TableCells element.");
			if (_Height == null)
				OwnerReport.rl.LogError(8, "TableRow requires the Height element.");
		}
		
		async override internal Task FinalPass()
		{
            await _TableCells.FinalPass().ConfigureAwait(false);
			if (_Visibility != null)
                await _Visibility.FinalPass().ConfigureAwait(false);

			// A cell spanning rows is sized with the last of them (see HeightOfRow), not its first.
			var sized = new List<TableCell>();
			foreach (TableCell tc in _TableCells.Items)
				if (tc.RowSpan <= 1)
					sized.Add(tc);
			if (_SpanEnds != null)
				sized.AddRange(_SpanEnds);

			foreach (TableCell tc in sized)
			{
				ReportItem ri = tc.ReportItems?.Items.Count > 0 ? tc.ReportItems.Items[0] : null;
				if (!(ri is Textbox))
					continue;
				Textbox tb = ri as Textbox;
				if (tb.CanGrow)
				{
					if (this._GrowList == null)
						_GrowList = new List<Textbox>();
					_GrowList.Add(tb);
					_CanGrow = true;
				}
				if (tb.CanShrink && tc.RowSpan <= 1)	// a spanning cell's shrinking leaves the rows' heights be
					_CanShrink = true;
			}

			if (_CanGrow)				// shrink down the resulting list
                _GrowList.TrimExcess();

			return;
		}

		internal async Task Run(IPresent ip, Row row)
		{
			if (this.Visibility != null && await Visibility.IsHidden(ip.Report(), row).ConfigureAwait(false))
				return;

            await ip.TableRowStart(this, row).ConfigureAwait(false);
            await _TableCells.Run(ip, row).ConfigureAwait(false);
			ip.TableRowEnd(this, row);
			return ;
		}
 
		// place: run after a page break before the row, and before the row itself; see TableRows.RunPageRow.
		internal async Task RunPage(Pages pgs, Row row, Func<Task> place = null)
		{
			if (this.Visibility != null && await Visibility.IsHidden(pgs.Report, row).ConfigureAwait(false))
				return;

			// A Rectangle that fills the row's only cell stands for the whole row, so its page
			// breaks, which it does not act on itself in a table cell, break the table before or
			// after the row. A header repeated on each new page runs again on the page a break
			// starts, so its rows neither break the page nor move to another.
			bool repeated = false;
			if (this.Parent?.Parent is Header header)
				repeated = this.RepeatOnNewPage || header.RepeatOnNewPage;
			Rectangle band = repeated ? null : BandRectangle();
			if (band != null && (band.PageBreakAtStart || band.PageBreakAtEnd)
				&& await band.IsHidden(pgs.Report, row).ConfigureAwait(false))
				band = null;

			if (band != null && band.PageBreakAtStart && !pgs.CurrentPage.IsEmpty())
				await RunPageNew(pgs, row).ConfigureAwait(false);
			if (place != null)
				await place().ConfigureAwait(false);

			if (!repeated && KeepTogether() && !pgs.CurrentPage.IsEmpty())
				await RunPageKeptTogether(pgs, row).ConfigureAwait(false);
			else
				await RunPageRow(pgs, row).ConfigureAwait(false);

			if (band != null && band.PageBreakAtEnd && !pgs.CurrentPage.IsEmpty())
				await RunPageNew(pgs, row).ConfigureAwait(false);
		}

		// A row whose Rectangle is to be kept together, and which ran past the bottom of a page
		// that already held something, is taken off that page and run again at the top of the
		// next, as a row whose measured height does not fit is. Its height is not known until
		// it has run: what a Rectangle or Subreport holds grows. A row that does not fit on a
		// page of its own runs across the break from the top of the next page.
		private async Task RunPageKeptTogether(Pages pgs, Row row)
		{
			Page page = pgs.CurrentPage;
			bool lastPage = page == pgs.LastPage;
			float x = page.XOffset;
			float y = page.YOffset;
			Page.Contents before = page.MarkContents();
			var bottomRows = this.Table.MarkBottomRows(pgs);

			await RunPageRow(pgs, row).ConfigureAwait(false);

			bool overflowed = pgs.CurrentPage == page
				? page.XOffset == x && page.YOffset > pgs.BottomOfPage
				: lastPage && OwnerReport.Body.Columns <= 1;	// only pages the row itself started
			if (!overflowed)
				return;

			while (pgs.LastPage != page)
				pgs.RemoveLastPage();
			pgs.CurrentPage = page;
			page.RemoveContentsAfter(before);
			Table.RestoreBottomRows(bottomRows);
			page.XOffset = x;
			page.YOffset = y;

			Rectangle band = BandRectangle();
			if (band != null && band.SubreportStartsPage && band.FindBreak(pgs) is var (index, above))
			{
				// What is above the subreport stays, and the subreport starts the next page.
				band.SetPart(pgs.Report, 0, index, above);
				await RunPageRow(pgs, row).ConfigureAwait(false);
				page.YOffset = y + above;
				band.SetPart(pgs.Report, index, int.MaxValue, above);
				await RunPageNew(pgs, row).ConfigureAwait(false);
				await RunPageRow(pgs, row, above).ConfigureAwait(false);
				band.SetPart(pgs.Report, 0, int.MaxValue, 0);
				return;
			}

			await RunPageNew(pgs, row).ConfigureAwait(false);
			await RunPageRow(pgs, row).ConfigureAwait(false);
		}

		// The table leaves the page here, so the Footer's bottom rows print at its foot first, as
		// they do where a group or a row that does not fit moves the table to the next page. Not
		// when this row is one of those bottom rows itself: they are printing already.
		private async Task RunPageNew(Pages pgs, Row row)
		{
			Table t = this.Table;
			if (!IsBottomRow())
				await t.RunPageBottomRows(pgs, row, false).ConfigureAwait(false);
			t.RunPageNew(pgs, pgs.CurrentPage);
			await t.RunPageHeader(pgs, row, false, FirstGroupNotAround()).ConfigureAwait(false);
		}

		/// <summary>The outermost group of the table that this row comes after (Table.FirstGroupNotAround),
		/// or null for a row of no footer.</summary>
		internal TableGroup FirstGroupNotAround() =>
			this.Parent?.Parent is Footer footer ? this.Table.FirstGroupNotAround(footer) : null;

		// above: how much of the row printed on the page before (see RunPageKeptTogether).
		private async Task RunPageRow(Pages pgs, Row row, float above = 0)
		{
			// A Rectangle or Subreport in a cell grows with what it holds, which HeightOfRow
			// does not measure ahead of drawing it: a growing textbox or a subreport's rows
			// inside one were drawn past the row's bottom and over the rows after it. So the
			// row takes the height its items actually reached, where that is more. Only text
			// and images count: a line or a box drawn past the row's bottom is drawn so on
			// purpose, over the rows after it.
			//
			// A row whose Rectangle or Subreport ran on to another page while it drew ends where
			// they ended on that page, which is where they leave the page's offset. Its own
			// height was measured from its top on the page it started on, and added again below
			// their end it left a gap of that height above the row after it.
			//
			// A subreport's table ends below the last thing it drew where its last row has room
			// under its text. That room is the subreport's, and the row holds it too: a
			// subreport whose closing total sat 6pt above the foot of its last row had the row
			// after it start 6pt early.
			//
			// Nor does what a Rectangle drawn beneath draws (Rectangle.DrawBeneathOf): like a
			// watermark it takes no room, and the rows after it print over it. A row whose
			// Rectangle is drawn so takes only its own height, which may be none. The group
			// header, detail record or footer the row is in still ends below the Rectangle's
			// Height and what it drew (see Table.HoldBeneath), so a group's footer and the next
			// record or group print below it.
			Page page = pgs.CurrentPage;
			float top = page.YOffset;
			HashSet<PageItem> before = HoldsContainers()
				? new HashSet<PageItem>(System.Linq.Enumerable.Cast<PageItem>(page), ReferenceEqualityComparer.Instance)
				: null;

			float outerSubreportEnd = page.SubreportEnd;
			page.SubreportEnd = float.MinValue;

			// Not a header repeated on each page, nor a row kept at the bottom of it: those print on
			// the pages the table starts and leaves, and a subreport too tall for one, leaving the
			// page itself, would print it again without end.
			bool encloses = before != null && !(this.Parent?.Parent is Header header && (header.RepeatOnNewPage || this.RepeatOnNewPage)) && !IsBottomRow();
			if (encloses)
                pgs.EnclosingRows.Add(new Pages.EnclosingRow { Table = this.Table, TableRow = this, Row = row,
                    Definition = pgs.Report.ReportDefinition, StartPage = page, Container = pgs.Container,
                    Block = pgs.CurrentBlock });
            await _TableCells.RunPage(pgs, row).ConfigureAwait(false);
			if (encloses)
				pgs.EnclosingRows.RemoveAt(pgs.EnclosingRows.Count - 1);

			float subreportEnd = page.SubreportEnd;
			page.SubreportEnd = Math.Max(outerSubreportEnd, subreportEnd);

			WorkClass wc = GetWC(pgs.Report);
			float height = Math.Max(0, wc.CalcHeight - above);
			if (before != null && pgs.CurrentPage == page)
			{
				float reached = height;
				float beneath = 0;
				foreach (PageItem pi in page)
				{
					if (before.Contains(pi) || !(pi is PageText || pi is PageImage))
						continue;
					if (page.IsBeneath(pi))
						beneath = Math.Max(beneath, pi.Y + pi.H - top);
					else
						reached = Math.Max(reached, pi.Y + pi.H - top);
				}
				Rectangle band = BandRectangle();
				if (band == null || !band.DrawBeneath)
					reached = Math.Max(reached, subreportEnd - top);
				// Past rounding at the band's edge only, which must not move every row down.
				if (reached > height + 0.5f)
					height = reached;
				if (band != null && band.DrawBeneath)
					Table.HoldBeneath(pgs.Report, page, top + Math.Max(beneath, band.Height == null ? 0 : band.Height.Points));
			}
			else if (before != null)
				height = 0;
			pgs.CurrentPage.YOffset += height;
		}

		private bool HoldsContainers()
		{
			foreach (TableCell tc in _TableCells.Items)
				if (tc.ReportItems != null && tc.ReportItems.Items.Count > 0
					&& (tc.ReportItems.Items[0] is Majorsilence.Reporting.Rdl.Rectangle || tc.ReportItems.Items[0] is Subreport))
					return true;
			return false;
		}

		// The Rectangle in the row's only cell, if that is what the row holds.
		private Rectangle BandRectangle()
		{
			if (_TableCells.Items.Count != 1)
				return null;
			TableCell tc = _TableCells.Items[0];
			if (tc.ReportItems == null || tc.ReportItems.Items.Count != 1)
				return null;
			return tc.ReportItems.Items[0] as Rectangle;
		}

		/// <summary>
		/// Whether running the row breaks the page before it (start) or after it (end), as RunPage
		/// breaks it: through the Rectangle that is all the row holds, when the row prints.
		/// </summary>
		internal async Task<bool> BreaksPage(Pages pgs, Row row, bool start)
		{
			if (this.Parent?.Parent is Header h && h.RepeatOnNewPage)
				return false;
			Rectangle band = BandRectangle();
			if (band == null || !(start ? band.PageBreakAtStart : band.PageBreakAtEnd))
				return false;
			if (this.Visibility != null && await Visibility.IsHidden(pgs.Report, row).ConfigureAwait(false))
				return false;
			return !await band.IsHidden(pgs.Report, row).ConfigureAwait(false);
		}

		/// <summary>Whether the row holds a Subreport, in its cells or the Rectangles within them.</summary>
		internal bool HoldsSubreport
		{
			get
			{
				foreach (TableCell tc in _TableCells.Items)
					if (HoldsSubreportIn(tc.ReportItems))
						return true;
				return false;
			}
		}

		private static bool HoldsSubreportIn(ReportItems items)
		{
			if (items == null)
				return false;
			foreach (ReportItem ri in items.Items)
				if (ri is Subreport || ri is Rectangle r && HoldsSubreportIn(r.ReportItems))
					return true;
			return false;
		}

		/// <summary>Whether the row prints at the foot of the page, and with what (Rectangle.AtBottomOfPageOf).</summary>
		internal FootOfPage AtBottomOfPage
		{
			get { return BandRectangle()?.AtBottomOfPage ?? FootOfPage.No; }
		}

		private bool KeepTogether()
		{
			foreach (TableCell tc in _TableCells.Items)
				if (tc.ReportItems != null && tc.ReportItems.Items.Count > 0
					&& tc.ReportItems.Items[0] is Rectangle rect && rect.KeepTogether)
					return true;
			return false;
		}

		internal void AddCoveringCell(TableCell tc, bool endsHere)
		{
			_Covering ??= new List<TableCell>();
			int at = 0;		// in column order
			while (at < _Covering.Count && _Covering[at].ColIndex < tc.ColIndex)
				at++;
			_Covering.Insert(at, tc);
			if (endsHere)
				(_SpanEnds ??= new List<TableCell>()).Add(tc);
		}

		/// <summary>Cells of rows above that span into this row, in column order; null when none.</summary>
		internal List<TableCell> CoveringCells
		{
			get { return _Covering; }
		}

		/// <summary>The cells of rows above whose span ends with this row; null when none.</summary>
		internal List<TableCell> SpanEnds
		{
			get { return _SpanEnds; }
		}

		/// <summary>The columns of the row taken by cells spanning into it from rows above.</summary>
		internal int CoveredColumns
		{
			get
			{
				int n = 0;
				if (_Covering != null)
					foreach (TableCell tc in _Covering)
						n += tc.ColSpan;
				return n;
			}
		}

		internal TableCells TableCells
		{
			get { return  _TableCells; }
			set {  _TableCells = value; }
		}

		internal RSize Height
		{
			get { return  _Height; }
			set {  _Height = value; }
		}
        internal async Task<float> HeightOfRow(Pages pgs, Row r)
        {
            return await HeightOfRow(pgs.Report, pgs.G, r).ConfigureAwait(false);
        }
		internal async Task<float> HeightOfRow(Report rpt, Graphics g, Row r)
		{
			WorkClass wc = GetWC(rpt);
			if (this.Visibility != null && await Visibility.IsHidden(rpt, r).ConfigureAwait(false))
			{
				wc.CalcHeight = 0;
				return 0;
			}

			float defnHeight = _Height.Points;
			if (!_CanGrow && !_CanShrink)
			{
				wc.CalcHeight = defnHeight;
				return defnHeight;
			}

			// Determine the row height from the natural (content) height of each cell.
			// A fixed cell always needs the defined height; a CanGrow cell may exceed
			// it; a CanShrink cell may fall below it.  The row takes the tallest
			// requirement of its cells.
			TableColumns tcs = this.Table.TableColumns;
			float height = 0;
			foreach (TableCell tc in _TableCells.Items)
			{
				if (tc.RowSpan > 1)
					continue;	// sized with the last row it spans, below
				Textbox tb = tc.ReportItems.Items[0] as Textbox;
				float cellHeight;
				if (tb != null && (tb.CanGrow || tb.CanShrink))
				{
					int ci = tb.TC.ColIndex;
					if (await tcs[ci].IsHidden(rpt, r).ConfigureAwait(false))    // if column is hidden don't use in calculation
						continue;
					float content = await tb.RunTextCalcHeight(rpt, g, r).ConfigureAwait(false);
					if (tb.CanGrow && !tb.CanShrink)
						cellHeight = Math.Max(content, defnHeight);  // grow only
					else
						cellHeight = content;                        // shrink-only or grow+shrink
				}
				else
					cellHeight = defnHeight;                         // fixed item needs full height
				height = Math.Max(height, cellHeight);
			}

			// Preserve prior behaviour: a CanGrow row never drops below its defined
			// height.  A CanShrink-only row may shrink but never exceed it.
			if (_CanGrow)
				height = Math.Max(height, defnHeight);
			else
				height = Math.Min(height, defnHeight);

			// A growing cell spanning rows that ends with this one: what the rows above it in the
			// span leave of its text, this row makes room for. Those rows have been measured
			// already: rows are measured top down.
			if (_SpanEnds != null && _CanGrow)
			{
				foreach (TableCell tc in _SpanEnds)
				{
					if (!(tc.ReportItems?.Items.Count > 0 && tc.ReportItems.Items[0] is Textbox tb) || !tb.CanGrow)
						continue;
					if (await tcs[tc.ColIndex].IsHidden(rpt, r).ConfigureAwait(false))
						continue;
					float content = await tb.RunTextCalcHeight(rpt, g, r).ConfigureAwait(false);
					float above = 0;	// the span's rows but this one
					if (this.Parent is TableRows trs)
						for (int i = trs.Items.IndexOf(tc.Row); i >= 0 && i < trs.Items.Count && trs.Items[i] != this; i++)
							above += trs.Items[i].HeightCalc(rpt);
					height = Math.Max(height, content - above);
				}
			}

			wc.CalcHeight = height;
			return wc.CalcHeight;
		}

		internal float HeightCalc(Report rpt)
		{
			WorkClass wc = GetWC(rpt);
			return wc.CalcHeight;
		}

        private Table Table
        {
            get
            {
                ReportLink p= this.Parent;
                while (p != null)
                {
                    if (p is Table)
                        return p as Table;
                    p = p.Parent;
                }
                throw new Exception(Strings.TableRow_Error_TableRowNotRelatedToTable);
            }
        }

		// Whether this row is one of the table Footer's rows printed at the foot of every page.
		private bool IsBottomRow()
		{
			if (this.Parent is not TableRows trs || trs.Parent is not Footer f || f.BottomRows == 0)
				return false;
			return trs.Items.IndexOf(this) >= trs.Items.Count - f.BottomRows;
		}

            internal Visibility Visibility
		{
			get { return  _Visibility; }
			set {  _Visibility = value; }
		}

		internal bool CanGrow
		{
			get { return _CanGrow; }
		}

		internal bool CanShrink
		{
			get { return _CanShrink; }
		}

		internal List<Textbox> GrowList
		{
			get { return _GrowList; }
		}

		private WorkClass GetWC(Report rpt)
		{
			WorkClass wc = rpt.Cache.Get(this, "wc") as WorkClass;
			if (wc == null)
			{
				wc = new WorkClass(this);
				rpt.Cache.Add(this, "wc", wc);
			}
			return wc;
		}

		private void RemoveWC(Report rpt)
		{
			rpt.Cache.Remove(this, "wc");
		}

		class WorkClass
		{
			internal float CalcHeight;		// dynamic when CanGrow true
			internal WorkClass(TableRow tr)
			{
				CalcHeight = tr.Height.Points;
			}
		}
	}
}
