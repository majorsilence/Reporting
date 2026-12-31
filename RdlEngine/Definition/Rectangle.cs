

using System;
using System.Threading.Tasks;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Represent the rectangle report item.
	///</summary>
	[Serializable]
	internal class Rectangle : ReportItem
	{
		ReportItems _ReportItems;	// Report items contained within the bounds of the rectangle.
		bool _PageBreakAtStart;		// Indicates the report should page break at the start of the rectangle.
		bool _PageBreakAtEnd;		// Indicates the report should page break at the end of the rectangle.		
		PageBreakDefn _PageBreak;	// RDL 2008+ PageBreak: Disabled and ResetPageNumber besides the location
		bool _SubreportStartsPage;	// See SubreportStartsPageOf.
		bool _KeepTogether;			// Indicates the rectangle should be kept on one page if it can be.
		FootOfPage _AtBottomOfPage;	// its table row prints at the foot of the page; see AtBottomOfPageOf
		bool _DrawBeneath;			// drawn beneath what follows it, taking no room; see DrawBeneathOf
		bool _ResetPageNumberAfter;	// the page numbering starts again on the next page; see ResetPageNumberAfterOf

		// constructor that doesn't process syntax
		internal Rectangle(ReportDefn r, ReportLink p, XmlNode xNode, bool bNoLoop):base(r,p,xNode)
		{
			_ReportItems=null;
			_PageBreakAtStart=false;
			_PageBreakAtEnd=false;
		}

		internal Rectangle(ReportDefn r, ReportLink p, XmlNode xNode):base(r,p,xNode)
		{
			_ReportItems=null;
			_PageBreakAtStart=false;
			_PageBreakAtEnd=false;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "reportitems":
						_ReportItems = new ReportItems(r, this, xNodeLoop);
						break;
					case "pagebreakatstart":
						_PageBreakAtStart = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "pagebreakatend":
						_PageBreakAtEnd = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "pagebreak":
						_PageBreak = new PageBreakDefn(r, this, xNodeLoop);
						_PageBreakAtStart |= _PageBreak.AtStart;
						_PageBreakAtEnd |= _PageBreak.AtEnd;
						break;
					case "keeptogether":
						_KeepTogether = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					default:	
						if (ReportItemElement(xNodeLoop))	// try at ReportItem level
							break;
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Rectangle element " + xNodeLoop.Name + " ignored.");
						break;
				}
			}

			_DrawBeneath = DrawBeneathOf(Custom);
			_AtBottomOfPage = AtBottomOfPageOf(Custom);
			_SubreportStartsPage = SubreportStartsPageOf(Custom);
			_ResetPageNumberAfter = ResetPageNumberAfterOf(Custom);
		}

		// <Custom><ResetPageNumberAfter>true</ResetPageNumberAfter></Custom> asks that the page
		// numbering start again after the page the rectangle ends on, whether or not a page break
		// follows it: the next page is page 1, and Globals!TotalPages counts the pages up to and
		// including the one it ends on. A hidden rectangle resets nothing. See Page.EndsPageNumbering.
		private static bool ResetPageNumberAfterOf(Custom custom)
		{
			if (custom == null)
				return false;
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "ResetPageNumberAfter")
					return string.Equals(xNode.InnerText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}

		// <Custom><SubreportStartsPage>true</SubreportStartsPage></Custom> on the Rectangle that is
		// all a table row holds, one kept together, asks that a subreport in it that does not fit
		// in what is left of the page start the next one on its own: the items above the subreport
		// stay where they are, and it and the items from its top down go on. Without it the row
		// moves whole. See TableRow.RunPageKeptTogether.
		private static bool SubreportStartsPageOf(Custom custom)
		{
			if (custom == null)
				return false;
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "SubreportStartsPage")
					return string.Equals(xNode.InnerText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}

		// How the band's items printed the last time they ran, in order: what is asked to place the
		// break (FindBreak), and, when they run in two parts, which part is running.
		private sealed class BandRun
		{
			internal readonly System.Collections.Generic.List<(float Top, float Bottom, bool LeftPage, bool Prints)> Items = new();
			internal int From, To = int.MaxValue;
			internal float Above;       // the room the items of the first part took, left out of the second
			internal float Top;         // where the band started, on the page the first part is on
		}

		private BandRun GetBandRun(Report rpt)
		{
			if (rpt.Cache.Get(this, "bandrun") is BandRun run)
				return run;
			run = new BandRun();
			rpt.Cache.Add(this, "bandrun", run);
			return run;
		}

		// Sets the part of the items to run: those before index, or those from it on, which start
		// above lower down the band than the top they are now to print at. With no index, all.
		internal void SetPart(Report rpt, int from, int to, float above)
		{
			BandRun run = GetBandRun(rpt);
			run.From = from;
			run.To = to;
			run.Above = above;
		}

		// The first item to go to the next page, and how far down the band it starts; null to move
		// the band whole: something other than a subreport did not fit, or nothing above prints.
		// A subreport beside the one that does not fit, running down past its top, goes with it.
		internal (int Index, float Above)? FindBreak(Pages pgs)
		{
			BandRun run = GetBandRun(pgs.Report);
			int over = run.Items.FindIndex(i => i.LeftPage || i.Bottom > pgs.BottomOfPage + 0.5f);
			if (over < 0 || !HoldsSubreport(_ReportItems.Items[over]))
				return null;
			float top = run.Items[over].Top;
			for (int i = over - 1; i >= 0; i--)
			{
				if (run.Items[i].Top < top && run.Items[i].Bottom > top + 0.5f && HoldsSubreport(_ReportItems.Items[i]))
				{
					top = run.Items[i].Top;
					i = over;       // another may run down past this one's top
				}
			}
			int first = run.Items.FindIndex(i => i.Top > top - 0.1f);
			bool printsAbove = false;
			for (int i = 0; i < first; i++)
				printsAbove |= run.Items[i].Prints;
			return printsAbove ? (first, top - run.Top) : null;
		}

		private static bool HoldsSubreport(ReportItem item) =>
			item is Subreport || item is Rectangle { _ReportItems: not null } r && r._ReportItems.Items.Exists(HoldsSubreport);

		private async Task RunBandItems(Pages pgs, Row row, float xOffset, float bandTop)
		{
			Report rpt = pgs.Report;
			BandRun run = GetBandRun(rpt);
			_ReportItems.SetXOffset(rpt, xOffset);
			DrawingContainer around = _ReportItems.BeginContents(pgs);
			if (run.From > 0)
			{
				// What the first part printed is above the band's new top, as far as it was before.
				float shift = bandTop - run.Above - run.Top;
				for (int i = 0; i < run.From; i++)
					_ReportItems.Items[i].MovePosition(rpt, pgs.CurrentPage, shift);
				pgs.CurrentPage.YOffset = bandTop - run.Above;
			}
			else
				run.Top = bandTop;
			run.Items.Clear();
			for (int i = run.From; i < _ReportItems.Items.Count && i < run.To; i++)
			{
				ReportItem item = _ReportItems.Items[i];
				item.SetPagePositionBegin(pgs);
				Page page = pgs.CurrentPage;
				float top = page.YOffset + item.RelativeY(rpt);
				int count = page.Count;
				float outerEnd = page.SubreportEnd;
				page.SubreportEnd = float.MinValue;

				await item.RunPage(pgs, row).ConfigureAwait(false);

				float bottom = Math.Max(top, page.SubreportEnd);
				page.SubreportEnd = Math.Max(outerEnd, page.SubreportEnd);
				bool prints = false;
				for (int k = count; k < page.Count; k++)
				{
					if (!(page[k] is PageText || page[k] is PageImage))
						continue;
					bottom = Math.Max(bottom, page[k].Y + page[k].H);
					prints |= page[k] is not PageText { Text: null or "" };
				}
				run.Items.Add((top, bottom, pgs.CurrentPage != page, prints));
			}
			pgs.Container = around;
		}

		// <Custom><DrawBeneath>true</DrawBeneath></Custom> asks that a rectangle be drawn beneath
		// what follows it, as a backdrop or a watermark is, and take no room: neither it nor what
		// it holds makes its container or its table row taller, and what it holds is drawn at its
		// ZIndex, a subreport's rows included. In a table row of its own, the rows after it print
		// over it, and its group header, detail record or footer still ends below its Height (see
		// TableRow.RunPageRow and Table.HoldBeneath).
		private static bool DrawBeneathOf(Custom custom)
		{
			if (custom == null)
				return false;
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "DrawBeneath")
					return string.Equals(xNode.InnerText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}

		// <Custom><PrintAtBottomOfPage>true</PrintAtBottomOfPage></Custom> on the Rectangle that is
		// all a table row holds asks that the row print at the foot of the page it falls on, and
		// not straight under the row before it: it is moved down so that it and the rows after
		// it in its header, footer or details end at the bottom of the page (above the table's
		// FooterRowsAtBottomOfPage, where it has those). See TableRows.PlaceAtBottom.
		// Row moves the row alone to the foot of the page, whatever is after it: the rows after it
		// start the next page. RowsThatFit moves it with the rows after it, but only where all of
		// them fit on the page and none starts a new one; elsewhere it prints straight under the
		// row before it.
		private static FootOfPage AtBottomOfPageOf(Custom custom)
		{
			if (custom == null)
				return FootOfPage.No;
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "PrintAtBottomOfPage")
					return xNode.InnerText.Trim().ToLowerInvariant() switch
					{
						"true" => FootOfPage.WithRowsAfter,
						"row" => FootOfPage.Row,
						"rowsthatfit" => FootOfPage.RowsThatFit,
						_ => FootOfPage.No,
					};
			}
			return FootOfPage.No;
		}

		async override internal Task FinalPass()
		{
            await base.FinalPass().ConfigureAwait(false);

			if (_ReportItems != null)
                await _ReportItems.FinalPass().ConfigureAwait(false);

			return;
		}
 
		async override internal Task Run(IPresent ip, Row row)
		{
            await base.Run(ip, row).ConfigureAwait(false);

			if (_ReportItems == null)
				return;

			if (await ip.RectangleStart(this, row).ConfigureAwait(false))
			{
                await _ReportItems.Run(ip, row).ConfigureAwait(false);
                await ip.RectangleEnd(this, row).ConfigureAwait(false);
			}
		}

		internal override bool IsDocumentMapContainer => true;

		async override internal Task RunPage(Pages pgs, Row row)
		{
			int documentMap = await BeginDocumentMap(pgs.Report, row).ConfigureAwait(false);
			LayoutBlock around = pgs.BeginBlock(LayoutBlock.BlockKind.Items, _KeepTogether);
			try
			{
				await RunPageContents(pgs, row).ConfigureAwait(false);
			}
			finally
			{
				pgs.CurrentBlock = around;
				EndDocumentMap(pgs.Report, documentMap);
			}
		}

		private async Task RunPageContents(Pages pgs, Row row)
		{
			Report r = pgs.Report;
            bool bHidden = await IsHidden(r, row).ConfigureAwait(false);

			SetPagePositionBegin(pgs);

            // Handle page breaking at start
            if (this.PageBreakAtStart && !IsTableOrMatrixCell(r) && !pgs.CurrentPage.IsEmpty() && !bHidden
                && !await PageBreakDisabled(r, row).ConfigureAwait(false))
            {	// force page break at beginning of dataregion
                pgs.NextOrNew();
                pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
                if (_PageBreak != null)
                    await _PageBreak.AfterBreak(pgs, row).ConfigureAwait(false);
            }
            string pageNameBefore = pgs.CurrentPage.PageName;
            string reportPageNameBefore = pgs.Report.PageName;
            if (!bHidden && !IsTableOrMatrixCell(r))
                await RunPageName(pgs, row).ConfigureAwait(false);

            if (bHidden || !_KeepTogether || !IsInBody)
            {
                await RunPageBody(pgs, row, bHidden).ConfigureAwait(false);
                return;
            }

            // KeepTogether: what the rectangle holds can grow, so its height is known only once
            // it has run. Run it; if it ran past the bottom of a page that holds something above
            // it, take it off and run it whole from the top of the next page.
			PagePlace place = MarkPlace(pgs);
			place.PageName = pageNameBefore;
			place.ReportPageName = reportPageNameBefore;
			bool startedEmpty = place.Page.IsEmpty();
			bool lastPage = place.Page == pgs.LastPage;
			bool overflowed = await RunPageBody(pgs, row, bHidden).ConfigureAwait(false);
			if (!overflowed || startedEmpty)
				return;
			// Only pages this rectangle started can be taken back.
			if (pgs.LastPage != place.Page && !(lastPage && OwnerReport.Body.Columns <= 1))
				return;

			Pages.LayoutSnapshot firstLayout = pgs.SnapshotLayout();
			ReturnToPlace(pgs, place);
			StartNextPageAtTop(pgs);
			if (!IsTableOrMatrixCell(r))
				await RunPageName(pgs, row).ConfigureAwait(false);
			SetPlacedAtPageTop(r, true);
			bool overflowedAtTop;
			try
			{
				overflowedAtTop = await RunPageBody(pgs, row, bHidden).ConfigureAwait(false);
			}
			finally
			{
				SetPlacedAtPageTop(r, false);
			}
			// Taller than a page: the first layout (in its old place) is put back rather
			// than laying the rectangle out a third time.
			if (overflowedAtTop)
				pgs.RestoreLayout(firstLayout);
		}

        // Lays the rectangle out where the page is positioned, and says whether it ran past the
        // bottom of the page it started on.
        private async Task<bool> RunPageBody(Pages pgs, Row row, bool bHidden)
        {
            Report r = pgs.Report;
			PageRectangle pr = new PageRectangle();
            await SetPagePositionAndStyle(r, pr, row).ConfigureAwait(false);
            float? bottom = null;       // set when the rectangle ends on a later page
            bool overflowed = false;
			if (pr.SI.BackgroundImage != null)
				pr.SI.BackgroundImage.H = pr.H;		//   and in the background image

            if (!bHidden)
            {
                Page p = pgs.CurrentPage;
                if (_SubreportStartsPage && GetBandRun(r) is var run && (run.From > 0 || run.To < int.MaxValue))
                    pr.H = run.From > 0 ? Math.Max(0, pr.H - run.Above) : Math.Min(pr.H, run.Above);
                p.AddObject(pr);
                if (_DrawBeneath)
                    p.DrawBeneath(pr);

                if (_ReportItems != null)
                {
                    float saveY = p.YOffset;
       //             p.YOffset += (Top == null ? 0 : this.Top.Points);
                    p.YOffset = pr.Y;       // top of rectangle is base for contained report items
                    int pageIndex = IndexOf(pgs, p);
                    var itemsBefore = new System.Collections.Generic.List<int>();
                    for (int i = pageIndex; i < pgs.Count; i++)
                        itemsBefore.Add(pgs[i].Count);
                    float xOffset = GetOffsetCalc(pgs.Report) + LeftCalc(r);
                    if (_SubreportStartsPage)
                        await RunBandItems(pgs, row, xOffset, pr.Y).ConfigureAwait(false);
                    else
                        await _ReportItems.RunPage(pgs, row, xOffset).ConfigureAwait(false);
                    p.YOffset = saveY;
                    if (pgs.CurrentPage == p)
                    {
                        // What a rectangle drawn beneath holds is drawn beneath with it.
                        if (_DrawBeneath)
                            p.DrawBeneath(itemsBefore[0], ZIndex);
                        GrowToContents(p, itemsBefore[0], pr);
                    }
                    else
                        bottom = SplitAcrossPages(pgs, pageIndex, itemsBefore, pr);
                }
                overflowed = bottom.HasValue || pgs.CurrentPage != p || pr.Y + pr.H > pgs.BottomOfPage + 0.5f;
                if (_ResetPageNumberAfter)
                    pgs.CurrentPage.EndPageNumbering();

                // Handle page breaking at end
                if (this.PageBreakAtEnd && !IsTableOrMatrixCell(r) && !pgs.CurrentPage.IsEmpty()
                    && !await PageBreakDisabled(r, row).ConfigureAwait(false))
                {	// force page break at beginning of dataregion
                    pgs.NextOrNew();
                    pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
                    if (_PageBreak != null)
                        await _PageBreak.AfterBreak(pgs, row).ConfigureAwait(false);
                    bottom = pgs.CurrentPage.YOffset;   // what follows starts at the top of the new page
                }
            }
//			SetPagePositionEnd(pgs, pgs.CurrentPage.YOffset);
            if (bHidden)
                SetPagePositionEndHidden(pgs, pr.Y + pr.H);
            else
                SetPagePositionEnd(pgs, bottom ?? pr.Y + pr.H);

			return overflowed;
        }

        // A rectangle grows with what it holds, as in SSRS: a subreport or a growing text box
        // can print past its designed bottom, and the border, the background and the items
        // placed below the rectangle follow it down. Only on the rectangle's own page. What a
        // rectangle drawn beneath draws takes no room, and the rectangle does not grow to hold it.
        // Shared with Body.RunPage, which wraps the report body's own items the same way,
        // for the top-level report's Body/Style and a subreport's.
        internal static void GrowToContents(Page p, int firstContained, PageRectangle pr)
        {
            float bottom = pr.Y + pr.H;
            for (int i = firstContained; i < p.Count; i++)
            {
                PageItem pi = p[i];
                if (p.IsBeneath(pi))
                    continue;
                float itemBottom = pi is PageLine pl ? Math.Max(pl.Y, pl.Y2) : pi.Y + pi.H;
                bottom = Math.Max(bottom, itemBottom);
            }
            pr.H = bottom - pr.Y;
            if (pr.SI.BackgroundImage != null)
                pr.SI.BackgroundImage.H = pr.H;
        }

        // As SSRS splits a rectangle whose items run onto later pages: the first page keeps the top and
        // side borders down to its last item there, a middle page has the sides, and the last page the
        // sides and the bottom border below its last item. Returns where the items below the rectangle
        // are placed from on the page its items ended on: the bottom of the piece there or, when the
        // items ended by breaking onto a page that holds none of them, that page's offset, as a table
        // that ends with a page break leaves it. When none of its items stayed on its first page, the
        // rectangle starts on the page its first item moved to, top border and background included,
        // rather than print empty on the first page, past its bottom and under the footer (#709).
        internal static float SplitAcrossPages(Pages pgs, int pageIndex, System.Collections.Generic.List<int> itemsBefore, PageRectangle pr)
        {
            int lastIndex = IndexOf(pgs, pgs.CurrentPage);
            Page firstPage = pgs[pageIndex];
            bool moveBox = itemsBefore[0] >= firstPage.Count && !firstPage.IsBeneath(pr)
                && HoldsItemsAfter(pgs, pageIndex, lastIndex, itemsBefore);
            if (moveBox)
                firstPage.RemoveObject(pr);
            else
                GrowToContents(firstPage, itemsBefore[0], pr);
            var bottomBorder = pr.SI.BStyleBottom;
            pr.SI = (StyleInfo)pr.SI.Clone();
            pr.SI.BStyleBottom = BorderStyleEnum.None;

            float end = pgs[lastIndex].YOffset;
            PageRectangle lastPiece = pr;
            for (int i = pageIndex + 1; i <= lastIndex; i++)
            {
                Page q = pgs[i];
                int first = FirstItemOn(i, pageIndex, itemsBefore);
                if (first >= q.Count)
                    continue;
                var (top, itemsBottom) = ItemsBounds(q, first);
                PageRectangle piece;
                if (moveBox)
                {
                    piece = pr;             // the rectangle itself starts here
                    moveBox = false;
                }
                else
                {
                    piece = (PageRectangle)pr.Clone();
                    piece.SI = (StyleInfo)pr.SI.Clone();
                    piece.SI.BStyleTop = BorderStyleEnum.None;
                    piece.SI.BStyleBottom = BorderStyleEnum.None;
                    piece.SI.BackgroundImage = null;
                }
                float x = pr.X, w = pr.W;
                q.InsertObject(piece);      // behind the items it holds, also when the page is sorted
                piece.ItemNumber = -1;      // and before them in report order (Pages.ItemsInReportOrder)
                piece.X = x;
                piece.Y = top;
                piece.W = w;
                piece.H = itemsBottom - top;
                if (piece.SI.BackgroundImage != null)
                    piece.SI.BackgroundImage.H = piece.H;
                lastPiece = piece;
                if (i == lastIndex)
                    end = piece.Y + piece.H;
            }
            lastPiece.SI.BStyleBottom = bottomBorder;   // the last piece drawn closes the rectangle
            return end;
        }

        // The index of the rectangle's first item on page i: on a page that existed before its
        // items ran, the page's count then; on a page they added, the first one.
        private static int FirstItemOn(int i, int pageIndex, System.Collections.Generic.List<int> itemsBefore)
            => i - pageIndex < itemsBefore.Count ? itemsBefore[i - pageIndex] : 0;

        private static bool HoldsItemsAfter(Pages pgs, int pageIndex, int lastIndex, System.Collections.Generic.List<int> itemsBefore)
        {
            for (int i = pageIndex + 1; i <= lastIndex; i++)
            {
                if (FirstItemOn(i, pageIndex, itemsBefore) < pgs[i].Count)
                    return true;
            }
            return false;
        }

        private static (float Top, float Bottom) ItemsBounds(Page p, int first)
        {
            float top = float.MaxValue, bottom = float.MinValue;
            for (int i = first; i < p.Count; i++)
            {
                PageItem pi = p[i];
                top = Math.Min(top, pi is PageLine tl ? Math.Min(tl.Y, tl.Y2) : pi.Y);
                bottom = Math.Max(bottom, pi is PageLine bl ? Math.Max(bl.Y, bl.Y2) : pi.Y + pi.H);
            }
            return (top, bottom);
        }

        internal static int IndexOf(Pages pgs, Page p)
        {
            for (int i = 0; i < pgs.Count; i++)
            {
                if (pgs[i] == p)
                    return i;
            }
            return pgs.Count - 1;
        }

        internal override void RemoveWC(Report rpt)
        {
            base.RemoveWC(rpt);

            if (this._ReportItems == null)
                return;

            foreach (ReportItem ri in this._ReportItems.Items)
            {
                ri.RemoveWC(rpt);
            }
        }

		internal ReportItems ReportItems
		{
			get { return  _ReportItems; }
			set {  _ReportItems = value; }
		}

		private async Task<bool> PageBreakDisabled(Report r, Row row)
			=> _PageBreak != null && await _PageBreak.IsDisabled(r, row).ConfigureAwait(false);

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

		// Only a Rectangle that fills a table row acts on these two: see TableRow.RunPage.
		internal bool SubreportStartsPage
		{
			get { return _SubreportStartsPage; }
		}

		internal bool KeepTogether
		{
			get { return  _KeepTogether; }
			set {  _KeepTogether = value; }
		}

		internal FootOfPage AtBottomOfPage
		{
			get { return  _AtBottomOfPage; }
		}

		internal bool DrawBeneath
		{
			get { return  _DrawBeneath; }
		}
	}
}
