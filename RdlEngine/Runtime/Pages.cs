

using Majorsilence.Reporting.RdlEngine.Resources;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms.Drawing;
using System.Drawing;  // value types (Color, Point, Size, Rectangle, ...) come from System.Drawing.Primitives

namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// Represents all the pages of a report.  Needed when you need
    /// render based on pages.  e.g. PDF
    ///</summary>
    public class Pages : IEnumerable, IDisposable
    {
        Bitmap _bm;                     // bitmap to build graphics object 
        Graphics _g;                    // graphics object
        Report _report;					// owner report
        List<Page> _pages;              // array of pages
        Page _currentPage;              // the current page; 1st page if null
        float _BottomOfPage;            // the bottom of the page
        float _PageHeight;              // default height for all pages
        float _PageWidth;               // default width for all pages

        public Pages(Report r)
        {
            _report = r;
            _pages = new List<Page>();  // array of Page objects

            _bm = new Bitmap(10, 10);   // create a small bitmap to base our graphics
            _g = Graphics.FromImage(_bm);
        }

        internal Report Report
        {
            get { return _report; }
        }

        public bool Kerning => _report?.ReportDefinition?.Kerning ?? false;
        public string UnkernedCharacters => _report?.ReportDefinition?.UnkernedCharacters;
        public int StretchKerningUnits => _report?.ReportDefinition?.StretchKerningUnits ?? 0;

        // The table rows now printing a subreport (or a Rectangle that may hold one), outermost
        // first. What is inside moves to new pages itself, and the tables around it print their
        // repeated headers on those pages, and their bottom rows on the ones left, as they do
        // where they move to a new page themselves (Table.RunEnclosingHeaders).
        internal List<EnclosingRow> EnclosingRows { get; } = new List<EnclosingRow>();

        internal sealed class EnclosingRow
        {
            internal Table Table;
            internal TableRow TableRow;
            internal Row Row;
            internal ReportDefn Definition;     // the report or subreport the table is in
            internal Page StartPage;            // where the row started: the table's headers are on it
            internal DrawingContainer Container;    // what the table's rows are drawn in
            internal LayoutBlock Block;         // the table's grid block, for its repeated headers
        }

        // What is being laid out goes in this container's place in the drawing order, or, when
        // null, in the page's own.
        internal DrawingContainer Container { get; set; }

        int _drawingOrder;

        internal int NextDrawingOrder() => ++_drawingOrder;

        // Starts the contents of a container drawn at a ZIndex, ordered when an item in it has a
        // ZIndex of its own; set Container back to what this returns when they are laid out.
        internal DrawingContainer BeginContents(int zindex, bool ordered)
        {
            DrawingContainer around = Container;
            if (zindex > 0 || ordered)
                Container = new DrawingContainer(around, Math.Max(zindex, 0), NextDrawingOrder());
            return around;
        }

		// The container now printing (Rectangle, Table, ...), which the items added are marked with.
		internal LayoutBlock CurrentBlock { get; set; }

		// Layout blocks are only needed when a report can overflow horizontally; reports that cannot
		// (paging off, or fixed content that fits the page) pay nothing for them.
		internal bool TrackBlocks { get; set; }

		internal LayoutBlock BeginBlock(LayoutBlock.BlockKind kind, bool keepTogether = false)
		{
			LayoutBlock around = CurrentBlock;
			if (!TrackBlocks)
			{
				CurrentBlock = null;
				return null;
			}
			CurrentBlock = new LayoutBlock { Parent = around, Kind = kind, KeepTogether = keepTogether };
			return around;
		}

        internal LayoutBlock BeginCell(float left, float width, bool rowHeader = false)
        {
            LayoutBlock around = BeginBlock(LayoutBlock.BlockKind.Cell);
            if (CurrentBlock != null)
            {
                CurrentBlock.Left = left;
                CurrentBlock.Width = width;
                CurrentBlock.RowHeader = rowHeader;
            }
            return around;
        }

        /// <summary>
        /// Puts what does not fit between the margins on further pages across (HorizontalPaging).
        /// Called once the body is laid out, before anything that needs the page count.
        /// </summary>
        internal void SplitAcross(ReportDefn rd)
        {
            float width = rd.PageWidth.Points - rd.LeftMargin.Points - rd.RightMargin.Points;
            // A body in columns has its own way across the page, and a report that asks to be cut
            // at its margins is not to go on past them.
            if (width <= 0 || rd.Body.Columns > 1 || rd.ClipToMargins || !rd.HorizontalPaging)
                return;

            // Content may use the right margin as it did before; pages are only added once it
            // reaches the edge of the paper.
            float edge = rd.PageWidth.Points - rd.LeftMargin.Points;
            var paging = new HorizontalPaging(rd.LeftMargin.Points, width, edge);
            var pages = new List<Page>(_pages.Count);
            bool split = false;
            foreach (Page p in _pages)
            {
                List<Page> across = paging.Split(p, ItemCopied);
                if (across == null)
                {
                    pages.Add(p);
                    continue;
                }
                split = true;
                for (int i = 0; i < across.Count; i++)
                    across[i].EndNumberingAfter(i == across.Count - 1);
                pages.AddRange(across);
            }
            if (!split)
                return;
            _pages = pages;
            for (int i = 0; i < _pages.Count; i++)
                _pages[i].PageNumber = i + 1;
            _currentPage = LastPage;
        }

        // A copy of a box is worked out for the page it is on, as the box is (RunTotalPagesTexts,
        // RunHiddenByPage).
        private void ItemCopied(PageItem item, PageItem copy)
        {
            for (int i = (_totalPagesTexts?.Count ?? 0) - 1; i >= 0; i--)
                if (_totalPagesTexts[i].Text == item)
					_totalPagesTexts.Add((_totalPagesTexts[i].Textbox, (PageText)copy, _totalPagesTexts[i].Row, _totalPagesTexts[i].Run));
            for (int i = (_hiddenByPage?.Count ?? 0) - 1; i >= 0; i--)
                if (_hiddenByPage[i].Drawn == item)
                    _hiddenByPage.Add((_hiddenByPage[i].Item, copy, _hiddenByPage[i].Row));
        }

        public Page this[int index]
        {
            get { return _pages[index]; }
        }

        public int Count
        {
            get { return _pages.Count; }
        }

        public void AddPage(Page p)
        {
            p.Owner = this;
            _pages.Add(p);
            _currentPage = p;
        }

        public void NextOrNew()
        {
            string name = _currentPage?.PageName;
            if (_currentPage == this.LastPage)
                AddPage(new Page(PageCount + 1));
            else
            {
                _currentPage = _pages[_currentPage.PageNumber];
                _currentPage.SetEmpty();
            }
            _currentPage.PageName ??= name;     // a page keeps the name of the one before it until named again
            //Allows using PageNumber in report body.
            //Important! This feature is NOT included in RDL specification!
            //PageNumber will be wrong if element using it will cause carry to next page after render.
            Report.PageNumber = LogicalPageNumber(_currentPage);
            Report.OverallPageNumber = _currentPage.PageNumber;
            Report.PageName = _currentPage.PageName;
        }

        /// <summary>
        /// A page break with ResetPageNumber has just started the current page: its numbering
        /// (Globals!PageNumber and TotalPages) starts again at 1.
        /// </summary>
        internal void ResetPageNumber()
        {
            _currentPage.ResetPageNumber = true;
            Report.PageNumber = 1;
        }

        /// <summary>Names the current page and the pages after it, until another name is set.</summary>
        internal void SetPageName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return;
            _currentPage.PageName = name;
            Report.PageName = name;
        }

        /// <summary>
        /// The page's number since the last page that reset the numbering: one a break with
        /// ResetPageNumber started, or one after a page that ends the numbering
        /// (Page.EndsPageNumbering).
        /// </summary>
        internal int LogicalPageNumber(Page p)
        {
            int n = 1;
            for (int i = p.PageNumber - 1; i > 0 && !StartsNumbering(i); i--)
                n++;
            return n;
        }

        /// <summary>The number of pages from the last reset before the page to the next reset after it.</summary>
        internal int LogicalTotalPages(Page p)
        {
            int total = LogicalPageNumber(p);
            for (int i = p.PageNumber; i < _pages.Count && !StartsNumbering(i); i++)
                total++;
            return total;
        }

        // Whether the page at index i (from 0) is page 1 of its numbering.
        private bool StartsNumbering(int i) =>
            _pages[i].ResetPageNumber || i > 0 && _pages[i - 1].EndsPageNumbering;

        /// <summary>Sets the report's page globals for an expression evaluated on page p.</summary>
        internal void SetPageGlobals(Page p)
        {
            Report.PageNumber = LogicalPageNumber(p);
            Report.TotalPages = LogicalTotalPages(p);
            Report.OverallPageNumber = p.PageNumber;
            Report.OverallTotalPages = PageCount;
            Report.PageName = p.PageName;
        }

        /// <summary>
        /// CleanUp should be called after every render to reduce resource utilization.
        /// </summary>
        public void CleanUp()
        {
            if (_g != null)
            {
                _g.Dispose();
                _g = null;
            }
            if (_bm != null)
            {
                _bm.Dispose();
                _bm = null;
            }
        }

        // The innermost subreport running that is passed the page count or number; null outside such a one.
        internal SubreportRun PageRun { get; set; }

        // Body textboxes that read Globals!TotalPages, with the row each was run for, and in a
        // subreport that is passed it or the page number, the run. The count is only known once the body is
        // laid out; until then it is 1.
        List<(Textbox Textbox, PageText Text, Row Row, SubreportRun Run)> _totalPagesTexts;

        internal void AddTotalPagesText(Textbox tb, PageText pt, Row row, SubreportRun run)
        {
            if (_totalPagesTexts == null)
                _totalPagesTexts = new List<(Textbox, PageText, Row, SubreportRun)>();
            _totalPagesTexts.Add((tb, pt, row, run));
        }

        /// <summary>
        /// Works out again, with the page count, each body textbox that reads Globals!TotalPages
        /// (a "Page N of M" box in a table header repeated on every page, say), with the number
        /// of the page it is on. A box taken off its page again, as when rows are moved to the
        /// next page, is left alone. One in a subreport that is passed the count or the number is worked out with
        /// the parameters its run had, and the count and the page's number in them.
        /// </summary>
        internal async Task RunTotalPagesTexts()
        {
            if (_totalPagesTexts == null)
                return;
            var placed = new HashSet<PageItem>();
            foreach (Page p in _pages)
                foreach (PageItem pi in p)
                    placed.Add(pi);
            Report.TotalPages = PageCount;
            var definition = Report.SaveReportDefinition();
            SubreportRun current = null;
            Page page = null;
            foreach (var (tb, pt, row, run) in _totalPagesTexts)
            {
                if (!placed.Contains(pt))
                    continue;
                SetPageGlobals(pt.Page);
                if (run != current || run != null && pt.Page != page)
                {
                    Report.RestoreReportDefinition(definition);
                    if (run != null)
                        await run.SetParameters(Report).ConfigureAwait(false);
                    (current, page) = (run, pt.Page);
                }
                // The textbox keeps the value it last worked out for a row, and the same box can
                // print for the same row on two pages (a table's bottom rows): each is worked out
                // again with its own page's number.
				TextboxRuntime runtime = TextboxRuntime.GetTextboxRuntime(Report, tb);
                runtime.LastRow = null;
                runtime.RunRow = null;
                runtime.RunValues.Clear();
                if (pt is PageTextHtml pth)
                {
                    pth.Text = await tb.RunHtmlTextAsync(Report, row).ConfigureAwait(false);
                    pth.Reset();
                    await pth.Build(G).ConfigureAwait(false);
                }
                else
                    tb.SetTextWithPageCount(pt, await tb.RunText(Report, row).ConfigureAwait(false));
            }
            Report.RestoreReportDefinition(definition);
            _totalPagesTexts = null;
        }

        // Body items whose Hidden reads the page number or the page count, with what each drew
        // and the row it was run for.
        List<(ReportItem Item, PageItem Drawn, Row Row)> _hiddenByPage;

        internal void AddHiddenByPage(ReportItem item, PageItem drawn, Row row)
        {
            if (_hiddenByPage == null)
                _hiddenByPage = new List<(ReportItem, PageItem, Row)>();
            _hiddenByPage.Add((item, drawn, row));
        }

        /// <summary>
        /// Works out, with the page count, each body item whose Hidden reads the page number or
        /// the page count, on the page it was drawn on, and takes it off that page if it is
        /// hidden there: totals shown on the last page only, a note on every page but the first.
        /// What was taken off its page again, as when rows are moved to the next page, is left
        /// alone.
        /// </summary>
        internal async Task RunHiddenByPage()
        {
            if (_hiddenByPage == null)
                return;
            var placed = new HashSet<PageItem>();
            foreach (Page p in _pages)
                foreach (PageItem pi in p)
                    placed.Add(pi);
            foreach (var (item, drawn, row) in _hiddenByPage)
            {
                if (!placed.Contains(drawn))
                    continue;
                SetPageGlobals(drawn.Page);
                if (await item.IsHidden(Report, row).ConfigureAwait(false))
                    drawn.Page.RemoveObject(drawn);
            }
            _hiddenByPage = null;
        }

        /// <summary>
        /// The document map of the report: every document-map label (<c>Label</c> or
        /// <c>DocumentMapLabel</c>) of the report items and group instances laid out, in report
        /// order, with the page and position of the item each points at. Empty when the report
        /// has no labels.
        /// </summary>
        public IReadOnlyList<DocumentMapEntry> GetDocumentMap()
        {
            var entries = new List<DocumentMapEntry>();
            for (int i = 0; i < _pages.Count; i++)
                foreach (PageItem pi in ItemsInReportOrder(_pages[i]))
                    foreach (DocumentMapLabel l in pi.DocumentMapLabels)
                        entries.Add(new DocumentMapEntry(l.Label, l.Level, i, pi.X, pi.Y));
            return entries;
        }

        // The items of a page that carry document-map labels, in the order they were laid out
        // (SortPageItems puts them in drawing order; see DrawingContainer).
        internal static List<PageItem> ItemsInReportOrder(Page p)
        {
            var items = new List<PageItem>();
            foreach (PageItem pi in p)
                if (pi.DocumentMapLabels.Count > 0)
                    items.Add(pi);
            return items.OrderBy(pi => pi.ItemNumber).ToList();     // stable: items inserted first share a number
        }

        public void SortPageItems()
        {
            foreach (Page p in this)
            {
                p.SortPageItems();
            }
        }

        public float BottomOfPage
        {
            get { return _BottomOfPage; }
            set { _BottomOfPage = value; }
        }

        public Page CurrentPage
        {
            get
            {
                if (_currentPage != null)
                    return _currentPage;

                if (_pages.Count >= 1)
                {
                    _currentPage = _pages[0];
                    return _currentPage;
                }

                return null;
            }

            set
            {
                _currentPage = value;
#if DEBUG
                if (value == null)
                    return;
                foreach (Page p in _pages)
                {
                    if (p == value)
                        return;
                }
                throw new Exception(Strings.Pages_Error_CurrentPageMustInList);
#endif
            }
        }

        public Page FirstPage
        {
            get
            {
                if (_pages.Count <= 0)
                    return null;
                else
                    return _pages[0];
            }
        }

        public Page LastPage
        {
            get
            {
                if (_pages.Count <= 0)
                    return null;
                else
                    return _pages[_pages.Count - 1];
            }
        }

        public float PageHeight
        {
            get { return _PageHeight; }
            set { _PageHeight = value; }
        }

        public float PageWidth
        {
            get { return _PageWidth; }
            set { _PageWidth = value; }
        }

        // How many items each page after the given one holds, for CutBackTo.
        internal int[] CountsAfter(Page p)
        {
            int[] counts = new int[_pages.Count - p.PageNumber];
            for (int i = 0; i < counts.Length; i++)
                counts[i] = _pages[p.PageNumber + i].Count;
            return counts;
        }

		// Takes back what was put on the pages after the given one since CountsAfter was read:
		// pages added since are removed, pages that were there keep the items they had, and the
		// given page is the current one again.
		internal void CutBackTo(Page p, int[] countsAfter)
		{
			int keep = p.PageNumber + countsAfter.Length;
			while (_pages.Count > keep)
				_pages.RemoveAt(_pages.Count - 1);
			for (int i = 0; i < countsAfter.Length; i++)
				_pages[p.PageNumber + i].RemoveObjectsFrom(countsAfter[i]);
			_currentPage = p;
			Report.PageNumber = LogicalPageNumber(p);
			Report.OverallPageNumber = p.PageNumber;
			Report.PageName = p.PageName;
		}

		internal sealed class LayoutSnapshot
		{
			internal List<Page> Pages;
			internal List<Page.PageSnapshot> PageStates;
			internal Page CurrentPage;
			internal int DrawingOrder;
			internal int PageNumber, TotalPages, OverallPageNumber, OverallTotalPages;
			internal string PageName;
			internal List<(Textbox Textbox, PageText Text, Row Row, SubreportRun Run)> TotalPagesTexts;
			internal List<(ReportItem Item, PageItem Drawn, Row Row)> HiddenByPage;
			internal int DocumentMapDepth;
			internal List<DocumentMapLabel> PendingDocumentMap;
			internal List<(int Id, ReportItem.WorkClass WorkClass, Page Page, float Bottom)> ItemPlacements;
			internal Body Body;
			internal int BodyColumn;
			internal bool HasBodyColumn;
		}

		internal LayoutSnapshot SnapshotLayout()
		{
			var s = new LayoutSnapshot
			{
				Pages = new List<Page>(_pages),
				PageStates = new List<Page.PageSnapshot>(),
				CurrentPage = _currentPage,
				DrawingOrder = _drawingOrder,
				PageNumber = _report.PageNumber,
				TotalPages = _report.TotalPages,
				OverallPageNumber = _report.OverallPageNumber,
				OverallTotalPages = _report.OverallTotalPages,
				PageName = _report.PageName,
				TotalPagesTexts = _totalPagesTexts == null ? null : new List<(Textbox, PageText, Row, SubreportRun)>(_totalPagesTexts),
				HiddenByPage = _hiddenByPage == null ? null : new List<(ReportItem, PageItem, Row)>(_hiddenByPage)
			};
			foreach (Page p in _pages)
				s.PageStates.Add(p.TakeSnapshot());
			(s.DocumentMapDepth, s.PendingDocumentMap) = _report.SnapshotDocumentMap();
			s.ItemPlacements = _report.SnapshotItemPlacements();
			s.Body = _report.ReportDefinition?.Body;
			if (s.Body != null)
			{
				s.HasBodyColumn = true;
				s.BodyColumn = s.Body.GetCurrentColumn(_report);
			}
			return s;
		}

		internal void RestoreLayout(LayoutSnapshot s)
		{
			foreach (Page.PageSnapshot ps in s.PageStates)
				ps.Page.Restore(ps);
			_pages.Clear();
			_pages.AddRange(s.Pages);
			_currentPage = s.CurrentPage;
			_drawingOrder = s.DrawingOrder;
			_report.PageNumber = s.PageNumber;
			_report.TotalPages = s.TotalPages;
			_report.OverallPageNumber = s.OverallPageNumber;
			_report.OverallTotalPages = s.OverallTotalPages;
			_report.PageName = s.PageName;
			_totalPagesTexts = s.TotalPagesTexts == null ? null : new List<(Textbox, PageText, Row, SubreportRun)>(s.TotalPagesTexts);
			_hiddenByPage = s.HiddenByPage == null ? null : new List<(ReportItem, PageItem, Row)>(s.HiddenByPage);
			_report.RestoreDocumentMap(s.DocumentMapDepth, s.PendingDocumentMap);
			_report.RestoreItemPlacements(s.ItemPlacements);
			if (s.HasBodyColumn && s.Body != null)
				s.Body.SetCurrentColumn(_report, s.BodyColumn);
		}

        public void RemoveLastPage()
        {
            Page lp = LastPage;

            if (lp == null)             // if no last page nothing to do
                return;

            _pages.RemoveAt(_pages.Count - 1);  // remove the page

            if (this.CurrentPage == lp) // reset the current if necessary
            {
                if (_pages.Count <= 0)
                    CurrentPage = null;
                else
                    CurrentPage = _pages[_pages.Count - 1];
            }

            return;
        }

        public Graphics G
        {
            get
            {
                if (_g == null)
                {
                    _bm = new Bitmap(10, 10);   // create a small bitmap to base our graphics
                    _g = Graphics.FromImage(_bm);
                }
                return _g;
            }
        }

        public int PageCount
        {
            get { return _pages.Count; }
        }

        #region IEnumerable Members

        public IEnumerator GetEnumerator()      // just loop thru the pages
        {
            return _pages.GetEnumerator();
        }

        public void Dispose()
        {
            foreach (var page in _pages)
            {
                page.Dispose();
            }
            CleanUp();
            _pages.Clear();
            _pages = null;
            _report.Dispose();
        }

        #endregion
    }
}
