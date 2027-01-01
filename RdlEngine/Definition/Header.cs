

using System;
using System.Collections.Generic;
using System.Xml;
using System.IO;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Definition of the header rows for a table.
	///</summary>
	[Serializable]
	internal class Header : ReportLink, ICacheData
	{
		TableRows _TableRows;	// The header rows for the table or group
		bool _RepeatOnNewPage;	// Indicates this header should be displayed on
								// each page that the table (or group) is displayed		

		/// <summary>For a Tablix, which sets TableRows.</summary>
		internal Header(ReportDefn r, ReportLink p, bool repeatOnNewPage) : base(r, p)
		{
			_RepeatOnNewPage = repeatOnNewPage;
		}

		internal Header(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_TableRows=null;
			_RepeatOnNewPage=false;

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
					case "RepeatOnNewPage":
						_RepeatOnNewPage = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					default:
						break;
				}
			}
			if (_TableRows == null)
				OwnerReport.rl.LogError(8, "Header requires the TableRows element.");
		}
		
		async override internal Task FinalPass()
		{
            await _TableRows.FinalPass().ConfigureAwait(false);

			OwnerReport.DataCache.Add(this);
			return;
		}

		internal async Task Run(IPresent ip, Row row)
		{
            await _TableRows.Run(ip, row).ConfigureAwait(false);
			return;
		}

		internal async Task RunPage(Pages pgs, Row row, bool repeatOnly = false)
		{
			WorkClass wc = this.GetValue(pgs.Report);

			if (repeatOnly && wc.SkipRepeatOutput)
				return;
			if (wc.OutputRow == row && wc.OutputPage == pgs.CurrentPage && wc.OutputXOffset == pgs.CurrentPage.XOffset
				&& (repeatOnly || wc.OutputComplete || wc.OutputRows == null))
				return;

			Page p = pgs.CurrentPage;

			// If the header's own content is taller than a whole page, moving to a new
			// (equally-sized) page can never make it fit: RunPageNew -> RunPageHeader
			// would re-enter this exact method with the same inputs and recurse without
			// bound (confirmed via instrumentation: identical height/BottomOfPage on every
			// call, current page already empty). Only retry on a fresh page when the
			// current page actually has content on it already -- that's the case a new
			// page can genuinely help with. Otherwise, render on this page as-is and let
			// the content overflow rather than loop forever.
			bool currentPageAlreadyHasContent = !pgs.CurrentPage.IsEmpty();
			float height = p.YOffset + await HeightOfRows(pgs, row, repeatOnly).ConfigureAwait(false);
            height += await OwnerTable.GetPageFooterHeight(pgs, row).ConfigureAwait(false);
			// Rows not kept together are placed one by one on a page with nothing on it too: the
			// first prints there and the first that does not fit under it starts the next page.
			if (height > pgs.BottomOfPage
				&& Parent is TableGroup && !RepeatOnNewPage && !repeatOnly && !OwnerTable.KeepsGroupHeaderRowsTogether)
			{
				await RunPageRowByRow(pgs, row, 0).ConfigureAwait(false);
				wc.OutputRow = row;
				wc.OutputPage = pgs.CurrentPage;
				wc.OutputXOffset = pgs.CurrentPage.XOffset;
				return;
			}
			if (height > pgs.BottomOfPage && currentPageAlreadyHasContent)
			{
				Table t = OwnerTable;
				await t.RunPageFooter(pgs, row, false).ConfigureAwait(false);
				p = t.RunPageNew(pgs, p);
				if (RepeatOnNewPage)
				{
					await t.RunPageHeader(pgs, row, false, null).ConfigureAwait(false);
					return;
				}
				TableGroup stop = Parent as TableGroup;
				bool skipRepeat = false;
				if (stop == null && HasRepeatingRows)
				{
					skipRepeat = true;
					var groups = t.TableGroups?.Items;
					if (groups != null && groups.Count > 0)
						stop = groups[0];
				}
				wc.SkipRepeatOutput = skipRepeat;
				try
				{
					await t.RunPageHeader(pgs, row, false, stop).ConfigureAwait(false);
				}
				finally
				{
					wc.SkipRepeatOutput = false;
				}
			}

			bool sameOutput = wc.OutputRow == row && wc.OutputPage == pgs.CurrentPage && wc.OutputXOffset == pgs.CurrentPage.XOffset;
			bool completing = sameOutput && !repeatOnly && wc.OutputRows != null && !wc.OutputComplete;
			int firstChecked = _TableRows.FirstBelowRowAlone(_TableRows.Items.Count);
			if (firstChecked < _TableRows.Items.Count)
				await RunPageRowByRow(pgs, row, firstChecked).ConfigureAwait(false);
			else if (repeatOnly && !RepeatOnNewPage)
			{
				wc.OutputRows = new HashSet<int>();
				for (int i = 0; i < _TableRows.Items.Count; i++)
				{
					TableRow tr = _TableRows.Items[i];
					if (!tr.RepeatOnNewPage)
						continue;
					await _TableRows.PlaceAtBottom(pgs, row, i, _TableRows.Items.Count).ConfigureAwait(false);
					await tr.RunPage(pgs, row).ConfigureAwait(false);
					wc.OutputRows.Add(i);
				}
				wc.OutputComplete = false;
			}
			else if (completing)
			{
				for (int i = 0; i < _TableRows.Items.Count; i++)
				{
					if (wc.OutputRows.Contains(i))
						continue;
					await _TableRows.PlaceAtBottom(pgs, row, i, _TableRows.Items.Count).ConfigureAwait(false);
					await _TableRows.Items[i].RunPage(pgs, row).ConfigureAwait(false);
					wc.OutputRows.Add(i);
				}
				wc.OutputComplete = true;
			}
			else
			{
				await _TableRows.RunPage(pgs, row).ConfigureAwait(false);
				wc.OutputRows = null;
				wc.OutputComplete = true;
			}
			wc.OutputRow = row;
			wc.OutputPage = pgs.CurrentPage;
			wc.OutputXOffset = pgs.CurrentPage.XOffset;
			return;
		}

		// A group header whose rows are not kept together (Table.KeepsGroupHeaderRowsTogether):
		// each row prints where it fits, and the first that does not fit starts the next page,
		// with the rows after it. So do the rows of any header below one that goes to the foot of the
		// page alone: the rows before firstChecked fit.
		private async Task RunPageRowByRow(Pages pgs, Row row, int firstChecked)
		{
			Table t = OwnerTable;
			float footerHeight = await t.GetPageFooterHeight(pgs, row).ConfigureAwait(false);
			bool printed = false;
			for (int i = 0; i < _TableRows.Items.Count; i++)
			{
				TableRow tr = _TableRows.Items[i];
				Page p = pgs.CurrentPage;
				float h = await tr.HeightOfRow(pgs, row).ConfigureAwait(false);
				if (i >= firstChecked && h > 0 && p.YOffset + h + footerHeight > pgs.BottomOfPage && !p.IsEmpty())
				{
					if (printed)
						await t.RunPageFooter(pgs, row, false).ConfigureAwait(false);
					p = t.RunPageNew(pgs, p);
					await t.RunPageHeader(pgs, row, false, Parent as TableGroup).ConfigureAwait(false);
					await tr.HeightOfRow(pgs, row).ConfigureAwait(false);
					printed = false;
				}
				await _TableRows.RunPageRow(pgs, row, i, _TableRows.Items.Count).ConfigureAwait(false);
				if (h > 0)
					printed = true;
			}
		}

		internal Table OwnerTable
		{
			get 
			{
				for (ReportLink rl = this.Parent; rl != null; rl = rl.Parent)
				{
					if (rl is Table)
						return rl as Table;
				}

				return null; 
			}
		}

		internal TableRows TableRows
		{
			get { return  _TableRows; }
			set {  _TableRows = value; }
		}
 
		internal async Task<float> HeightOfRows(Pages pgs, Row r, bool repeatOnly = false)
		{
			if (!repeatOnly || RepeatOnNewPage)
				return await _TableRows.HeightOfRows(pgs, r).ConfigureAwait(false);
			float height = 0;
			foreach (TableRow tr in _TableRows.Items)
				if (tr.RepeatOnNewPage)
					height += await tr.HeightOfRow(pgs, r).ConfigureAwait(false);
			return height;
		}

		internal bool HasRepeatingRows
		{
			get
			{
				if (_TableRows == null)
					return false;
				foreach (TableRow tr in _TableRows.Items)
					if (tr.RepeatOnNewPage)
						return true;
				return false;
			}
		}

		internal bool HasKeepWithGroupAfter
		{
			get
			{
				if (_TableRows == null)
					return false;
				foreach (TableRow tr in _TableRows.Items)
					if (tr.KeepWithGroupAfter)
						return true;
				return false;
			}
		}

		internal bool RepeatOnNewPage
		{
			get { return  _RepeatOnNewPage; }
			set {  _RepeatOnNewPage = value; }
		}
		#region ICacheData Members

		public void ClearCache(Report rpt)
		{
			rpt.Cache.Remove(this, "wc");
		}

		#endregion

		private WorkClass GetValue(Report rpt)
		{
			WorkClass wc = rpt.Cache.Get(this, "wc") as WorkClass;
			if (wc == null)
			{
				wc = new WorkClass();
				rpt.Cache.Add(this, "wc", wc);
			}
			return wc;
		}

		private void SetValue(Report rpt, WorkClass w)
		{
			rpt.Cache.AddReplace(this, "wc", w);
		}

		class WorkClass
		{
			internal Row OutputRow;		// the previous outputed row
			internal float OutputXOffset;	// body column the header was last output in
			internal Page OutputPage;	// the previous outputed row
			internal HashSet<int> OutputRows;	// rows printed when only part of the header has run
			internal bool OutputComplete;	// all header rows printed for OutputRow/OutputPage
			internal bool SkipRepeatOutput;	// caller is moving the first full header itself
			internal WorkClass()
			{
				OutputRow = null;
				OutputPage = null;
				OutputRows = null;
				OutputComplete = false;
			}
		}
	}
}
