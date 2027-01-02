using System;
using System.Collections;
using System.Collections.Generic;

namespace Majorsilence.Reporting.Rdl
{
	public class Page : IEnumerable, IDisposable
	{
		// note: all sizes are in points
		int _pageno;
		List<PageItem> _items;              // array of items on the page
		float _yOffset;                 // current y offset; top margin, page header, other details, ... 
		float _xOffset;                 // current x offset; margin, body taken into account?
		int _emptyItems;				// # of items which constitute empty
		bool _needSort;                 // need sort
		HashSet<PageItem> _beneath;     // drawn by a rectangle drawn beneath, taking no room; see Rectangle.DrawBeneathOf
		System.Collections.Generic.Dictionary<string, Rows> _PageExprReferences;    // needed to save page header/footer expressions
		Dictionary<(string Expression, Textbox Item), Rows> _PageItemReferences;

		public Page(int page)
		{
			_pageno = page;
			_items = new List<PageItem>();
			_emptyItems = 0;
			_needSort = false;
		}

		public PageItem this[int index]
		{
			get { return _items[index]; }
		}

		public int Count
		{
			get { return _items.Count; }
		}

		// Removes the items from the given index on.
		internal void RemoveObjectsFrom(int index)
		{
			if (index < _items.Count)
				_items.RemoveRange(index, _items.Count - index);
			if (_itemBlocks != null && index < _itemBlocks.Count)
				_itemBlocks.RemoveRange(index, _itemBlocks.Count - index);
			_emptyItems = Math.Min(_emptyItems, _items.Count);
			_numberingEnds?.RemoveAll(at => at > index);
		}

		// Layout blocks of _items, aligned with it, for the reports that can page across; null
		// otherwise.
		List<LayoutBlock> _itemBlocks;

		// The item counts at which something that ends the page numbering finished on this page;
		// one taken off the page again, with the items it drew, ends nothing.
		List<int> _numberingEnds;

		/// <summary>
		/// Something printed on this page asks that the page numbering start again on the next
		/// page (Custom ResetPageNumberAfter): the next page is page 1, and Globals!TotalPages
		/// on this page counts to here.
		/// </summary>
		internal bool EndsPageNumbering => _numberingEnds is { Count: > 0 };

		internal void EndPageNumbering() => (_numberingEnds ??= new List<int>()).Add(_items.Count);

		/// <summary>
		/// Puts an item beneath those on the page. One that has been on a page before, or a copy of
		/// one (a piece of a rectangle that runs on to later pages), keeps its place in the drawing
		/// order.
		/// </summary>
		public void InsertObject(PageItem pi)
		{
			DrawingContainer container = pi.Container;
			int order = pi.DrawingOrder;
			AddObjectInternal(pi);
			pi.Container = container;
			pi.DrawingOrder = order;
			_items.Insert(0, pi);
			if (Owner?.TrackBlocks == true)
				AlignBlocks(_items.Count - 1).Insert(0, Owner.CurrentBlock);
		}

		public void AddObject(PageItem pi)
		{
			AddObjectInternal(pi);
			_items.Add(pi);
			if (Owner?.TrackBlocks == true)
				AlignBlocks(_items.Count - 1).Add(Owner.CurrentBlock);
		}

		private List<LayoutBlock> AlignBlocks(int existingItems)
		{
			_itemBlocks ??= new List<LayoutBlock>(existingItems + 1);
			while (_itemBlocks.Count < existingItems)
				_itemBlocks.Add(null);
			return _itemBlocks;
		}

		internal void RemoveObject(PageItem pi)
		{
			int index = _items.IndexOf(pi);
			if (index < 0)
				return;
			_items.RemoveAt(index);
			if (_itemBlocks != null && index < _itemBlocks.Count)
				_itemBlocks.RemoveAt(index);
		}

		private void AddObjectInternal(PageItem pi)
		{
			pi.Page = this;
			Owner?.Report.TakePendingDocumentMap(pi);
			pi.ItemNumber = _items.Count;
			pi.Container = Owner?.Container;
			pi.DrawingOrder = Owner?.NextDrawingOrder() ?? 0;
			if (pi.ZIndex != 0 || pi.Container != null)
				_needSort = true;

			// adjust the page item locations
			pi.X += _xOffset;
			pi.Y += _yOffset;
			if (pi is PageLine)
			{
				PageLine pl = pi as PageLine;
				pl.X2 += _xOffset;
				pl.Y2 += _yOffset;
			}
			else if (pi is PagePolygon)
			{
				PagePolygon pp = pi as PagePolygon;
				for (int i = 0; i < pp.Points.Length; i++)
				{
					pp.Points[i].X += _xOffset;
					pp.Points[i].Y += _yOffset;
				}
			}
			else if (pi is PageCurve)
			{
				PageCurve pc = pi as PageCurve;
				for (int i = 0; i < pc.Points.Length; i++)
				{
					pc.Points[i].X += _xOffset;
					pc.Points[i].Y += _yOffset;
				}
			}
		}

		// The pages this page belongs to; set by Pages.AddPage.
		internal Pages Owner { get; set; }

		public bool IsEmpty()
		{
			for (int i = _emptyItems; i < _items.Count; i++)
				if (!(_items[i] is PageBodyFrame))
					return false;
			return true;
		}

		// Marks an item as drawn by a rectangle drawn beneath, which takes no room.
		internal void DrawBeneath(PageItem pi)
		{
			_beneath ??= new HashSet<PageItem>(ReferenceEqualityComparer.Instance);
			_beneath.Add(pi);
		}

		// Marks the items from index on so, and draws them at zindex, those not drawn further
		// beneath already. They are the contents of a rectangle and go where it does, in their own
		// order; only a negative zindex, beneath the whole page, has to be given to each.
		internal void DrawBeneath(int index, int zindex)
		{
			for (int i = index; i < _items.Count; i++)
			{
				PageItem pi = _items[i];
				DrawBeneath(pi);
				if (zindex >= 0 || pi.ZIndex <= zindex)
					continue;
				if (pi.ZIndex > 0)		// still orders it among the items around it
					pi.Container = new DrawingContainer(pi.Container, pi.ZIndex, pi.DrawingOrder);
				pi.ZIndex = zindex;
				_needSort = true;
			}
		}

		internal bool IsBeneath(PageItem pi)
		{
			return _beneath != null && _beneath.Contains(pi);
		}

		// The lowest point the tables, lists and matrixes of a subreport run on the page ended
		// at, since a table row last set it aside (TableRow.RunPageRow): below whatever they
		// drew by the blank foot of a last row. float.MinValue when none has.
		internal float SubreportEnd { get; set; } = float.MinValue;

		public void SortPageItems()
		{
			if (!_needSort)
				return;
			_items.Sort();
		}

		public void ResetEmpty()
		{
			_emptyItems = 0;
		}

		public void SetEmpty()
		{
			_emptyItems = _items.Count;
		}

		// How many of the page's items are taken as no content at all (IsEmpty, SetEmpty).
		internal int EmptyItems
		{
			get { return _emptyItems; }
			set { _emptyItems = value; }
		}

		public int PageNumber
		{
			get { return _pageno; }
			internal set { _pageno = value; }	// Pages.SplitAcross puts pages in between
		}

		// Another page across, for what does not fit the width of this one (HorizontalPaging). It has
		// this page's name and rows for page header and footer expressions, and the numbering ends
		// after the last of them.
		internal Page NewPageAcross()
		{
			Page p = new Page(_pageno)
			{
				PageName = PageName,
				Owner = Owner,
				_needSort = _needSort,
				_PageExprReferences = _PageExprReferences,
				_numberingEnds = _numberingEnds
			};
			return p;
		}

		// Give each page across only the textbox rows for page header/footer ReportItems that are
		// actually on it. A textbox with no page item (hidden on the page) stays with the first.
		internal void SplitPageItemReferences(IReadOnlyList<Page> pages)
		{
			Dictionary<(string Expression, Textbox Item), Rows> all = _PageItemReferences;
			if (all == null)
				return;
			var present = new HashSet<Textbox>[pages.Count];
			var presentAnywhere = new HashSet<Textbox>(ReferenceEqualityComparer.Instance);
			for (int i = 0; i < pages.Count; i++)
			{
				foreach (PageItem pi in pages[i]._items)
				{
					if (pi.SourceTextbox == null)
						continue;
					(present[i] ??= new HashSet<Textbox>(ReferenceEqualityComparer.Instance)).Add(pi.SourceTextbox);
					presentAnywhere.Add(pi.SourceTextbox);
				}
			}
			for (int i = 0; i < pages.Count; i++)
			{
				var kept = new Dictionary<(string, Textbox), Rows>();
				foreach (var kv in all)
					if ((present[i] != null && present[i].Contains(kv.Key.Item)) ||
						(i == 0 && !presentAnywhere.Contains(kv.Key.Item)))
						kept.Add(kv.Key, kv.Value);
				pages[i]._PageItemReferences = kept.Count == 0 ? null : kept;
			}
		}

		internal void EndNumberingAfter(bool ends)
		{
			if (!ends)
				_numberingEnds = null;
		}

		Dictionary<PageItem, (float X, float Width)> _clipAcross;

		internal (float X, float Width)? ClipAcrossOf(PageItem pi) =>
			_clipAcross != null && _clipAcross.TryGetValue(pi, out var clip) ? clip : null;

		/// <summary>
		/// Whether the item is cut to a band down the page because it spans more than one page across:
		/// returns its left edge and width, in points on the page.
		/// </summary>
		public bool TryGetClipAcross(PageItem pi, out float x, out float width)
		{
			if (_clipAcross != null && _clipAcross.TryGetValue(pi, out var clip))
			{
				x = clip.X;
				width = clip.Width;
				return true;
			}
			x = width = 0;
			return false;
		}

		internal void SetClipAcross(PageItem pi, float x, float width)
		{
			_clipAcross ??= new Dictionary<PageItem, (float, float)>(ReferenceEqualityComparer.Instance);
			_clipAcross[pi] = (x, width);
		}

		// Takes off what the page header or footer put past the right edge of the paper, as SSRS does.
		internal void RemoveItemsPast(float right, int from)
		{
			for (int i = _items.Count - 1; i >= from; i--)
				if (_items[i].X >= right && !(_items[i] is PageLine pl && pl.X2 < right))
				{
					_items.RemoveAt(i);
					if (_itemBlocks != null && i < _itemBlocks.Count)
						_itemBlocks.RemoveAt(i);
				}
		}

		internal void TakeItems()
		{
			_items.Clear();
			_itemBlocks = null;
		}

		internal LayoutBlock BlockAt(int index) =>
			_itemBlocks != null && index < _itemBlocks.Count ? _itemBlocks[index] : null;

		// Adds an item that is already where it goes on the page.
		internal void Place(PageItem pi)
		{
			pi.Page = this;
			_items.Add(pi);
			_itemBlocks?.Add(null);
		}

		/// <summary>Page numbering starts again at 1 on this page (PageBreak/ResetPageNumber).</summary>
		internal bool ResetPageNumber { get; set; }

		/// <summary>The page's name (PageName), or null.</summary>
		public string PageName { get; internal set; }

		public float XOffset
		{
			get { return _xOffset; }
			set { _xOffset = value; }
		}

		public float YOffset
		{
			get { return _yOffset; }
			set { _yOffset = value; }
		}

		/// <summary>
		/// Where the body's table starts on this page, at which the body's later columns start too when
		/// the report asks for it (ReportDefn.ColumnsStartLevel); NaN when no table starts here.
		/// </summary>
		internal float ColumnTop { get; set; } = float.NaN;

		// Where the headers of the tables around a subreport end on a page the subreport started;
		// NaN when none have printed (see Table.RunEnclosingHeaders).
		internal float EnclosingHeadersEnd { get; set; } = float.NaN;

		// The bottom rows of the tables around a subreport have printed on this page.
		internal bool EnclosingBottomRowsRun { get; set; }

		internal void AddPageExpressionRow(Report rpt, string exprname, Row r, Textbox item)
		{
			if (exprname == null)
				return;

			Row wrapper = null;
			if (r != null)
			{
				_PageExprReferences ??= new Dictionary<string, Rows>();
				if (!_PageExprReferences.TryGetValue(exprname, out Rows rows))
				{
					rows = new Rows(rpt);
					rows.Data = new List<Row>();
					_PageExprReferences.Add(exprname, rows);
				}
				wrapper = new Row(rows, r); // have to make a new copy
				wrapper.PageSource = item;
				wrapper.RowNumber = rows.Data.Count;
				rows.Data.Add(wrapper);
			}

			if (item != null)
			{
				_PageItemReferences ??= new Dictionary<(string, Textbox), Rows>();
				var key = (exprname, item);
				if (!_PageItemReferences.TryGetValue(key, out Rows itemRows))
				{
					itemRows = new Rows(rpt);
					itemRows.Data = new List<Row>();
					_PageItemReferences.Add(key, itemRows);
				}
				itemRows.Data.Add(r == null ? null : wrapper);
			}
		}

		internal Rows GetPageExpressionRows(string exprname)
		{
			if (_PageExprReferences == null)
				return null;

			Rows rows = null;
			_PageExprReferences.TryGetValue(exprname, out rows);
			return rows;
		}

		internal Rows GetPageExpressionRows(string exprname, Textbox item)
		{
			if (_PageItemReferences == null || exprname == null || item == null)
				return null;
			_PageItemReferences.TryGetValue((exprname, item), out Rows rows);
			return rows;
		}

		internal void ResetPageExpressions()
		{
			_PageExprReferences = null;     // clear it out; not needed once page header/footer are processed
			_PageItemReferences = null;
		}

		// What the page holds at a point, so that what is added after it can be taken off again
		// and run on another page: its items, and the rows they recorded for page header and
		// footer expressions.
		internal sealed class Contents
		{
			internal int Items;
			internal int EmptyItems;
			internal bool NeedSort;
			internal HashSet<PageItem> Beneath;
			internal bool EnclosingBottomRowsRun;
			internal float ColumnTop, EnclosingHeadersEnd, SubreportEnd;
			internal bool ResetPageNumber;
			internal string PageName;
			internal Dictionary<string, int> ExpressionRows;
			internal Dictionary<(string Expression, Textbox Item), int> ItemExpressionRows;
			internal List<int> NumberingEnds;
		}

		internal Contents MarkContents()
		{
			Contents c = new Contents
			{
				Items = _items.Count,
				EmptyItems = _emptyItems,
				NeedSort = _needSort,
				Beneath = _beneath == null ? null : new HashSet<PageItem>(_beneath, ReferenceEqualityComparer.Instance),
				EnclosingBottomRowsRun = EnclosingBottomRowsRun,
				ColumnTop = ColumnTop,
				EnclosingHeadersEnd = EnclosingHeadersEnd,
				SubreportEnd = SubreportEnd,
				ResetPageNumber = ResetPageNumber,
				PageName = PageName,
				NumberingEnds = _numberingEnds == null ? null : new List<int>(_numberingEnds)
			};
			if (_PageExprReferences != null)
			{
				c.ExpressionRows = new Dictionary<string, int>();
				foreach (KeyValuePair<string, Rows> kv in _PageExprReferences)
					c.ExpressionRows.Add(kv.Key, kv.Value.Data.Count);
			}
			if (_PageItemReferences != null)
			{
				c.ItemExpressionRows = new Dictionary<(string, Textbox), int>();
				foreach (KeyValuePair<(string Expression, Textbox Item), Rows> kv in _PageItemReferences)
					c.ItemExpressionRows.Add(kv.Key, kv.Value.Data.Count);
			}
			return c;
		}

		// Cuts the items added after c that run past bottom to end there.
		internal void ClipItemsAfter(Contents c, float bottom)
		{
			for (int i = c.Items; i < _items.Count; i++)
			{
				PageItem pi = _items[i];
				if (pi is PageLine || pi is PagePolygon)
					continue;
				if (pi.Y < bottom && pi.Y + pi.H > bottom)
				{
					pi.H = bottom - pi.Y;
					if (pi.SI?.BackgroundImage != null)
					{	// the style may be shared with other items: cut a copy
						StyleInfo si = (StyleInfo)pi.SI.Clone();
						si.BackgroundImage = (PageImage)si.BackgroundImage.Clone();
						si.BackgroundImage.H = pi.H;
						pi.SI = si;
					}
				}
			}
		}

		internal void RemoveContentsAfter(Contents c)
		{
			_items.RemoveRange(c.Items, _items.Count - c.Items);
			if (_itemBlocks != null && c.Items < _itemBlocks.Count)
				_itemBlocks.RemoveRange(c.Items, _itemBlocks.Count - c.Items);
			EnclosingBottomRowsRun = c.EnclosingBottomRowsRun;
			_emptyItems = Math.Min(c.EmptyItems, _items.Count);
			_needSort = c.NeedSort;
			_beneath = c.Beneath == null ? null : new HashSet<PageItem>(c.Beneath, ReferenceEqualityComparer.Instance);
			ColumnTop = c.ColumnTop;
			EnclosingHeadersEnd = c.EnclosingHeadersEnd;
			SubreportEnd = c.SubreportEnd;
			ResetPageNumber = c.ResetPageNumber;
			PageName = c.PageName;
			_numberingEnds = c.NumberingEnds == null ? null : new List<int>(c.NumberingEnds);
			if (_PageExprReferences != null)
			{
				List<string> added = new List<string>();
				foreach (KeyValuePair<string, Rows> kv in _PageExprReferences)
				{
					if (c.ExpressionRows != null && c.ExpressionRows.TryGetValue(kv.Key, out int count))
						kv.Value.Data.RemoveRange(count, kv.Value.Data.Count - count);
					else
						added.Add(kv.Key);
				}
				foreach (string name in added)
					_PageExprReferences.Remove(name);
			}
			if (_PageItemReferences != null)
			{
				var added = new List<(string, Textbox)>();
				foreach (var kv in _PageItemReferences)
				{
					if (c.ItemExpressionRows != null && c.ItemExpressionRows.TryGetValue(kv.Key, out int count))
						kv.Value.Data.RemoveRange(count, kv.Value.Data.Count - count);
					else
						added.Add(kv.Key);
				}
				foreach (var key in added)
					_PageItemReferences.Remove(key);
			}
		}

		internal sealed class PageSnapshot
		{
			internal Page Page;
			internal List<PageItem> Items;
			internal List<LayoutBlock> ItemBlocks;
			internal float XOffset, YOffset;
			internal int EmptyItems;
			internal bool NeedSort;
			internal HashSet<PageItem> Beneath;
			internal Dictionary<string, Rows> ExprRefs;
			internal Dictionary<(string Expression, Textbox Item), Rows> ItemRefs;
			internal Dictionary<Rows, List<Row>> ExprData;
			internal List<int> NumberingEnds;
			internal bool EnclosingBottomRowsRun;
			internal float ColumnTop, EnclosingHeadersEnd, SubreportEnd;
			internal bool ResetPageNumber;
			internal string PageName;
		}

		internal PageSnapshot TakeSnapshot()
		{
			var s = new PageSnapshot
			{
				Page = this, Items = new List<PageItem>(_items), ItemBlocks = _itemBlocks == null ? null : new List<LayoutBlock>(_itemBlocks), XOffset = _xOffset, YOffset = _yOffset,
				EmptyItems = _emptyItems, NeedSort = _needSort,
				Beneath = _beneath == null ? null : new HashSet<PageItem>(_beneath, ReferenceEqualityComparer.Instance),
				NumberingEnds = _numberingEnds == null ? null : new List<int>(_numberingEnds),
				EnclosingBottomRowsRun = EnclosingBottomRowsRun, ColumnTop = ColumnTop,
				EnclosingHeadersEnd = EnclosingHeadersEnd, SubreportEnd = SubreportEnd,
				ResetPageNumber = ResetPageNumber, PageName = PageName
			};
			if (_PageExprReferences != null)
			{
				s.ExprRefs = new Dictionary<string, Rows>(_PageExprReferences);
				s.ExprData = new Dictionary<Rows, List<Row>>(ReferenceEqualityComparer.Instance);
				foreach (Rows rows in _PageExprReferences.Values)
					if (!s.ExprData.ContainsKey(rows) && rows.Data != null)
						s.ExprData[rows] = new List<Row>(rows.Data);
			}
			if (_PageItemReferences != null)
			{
				s.ItemRefs = new Dictionary<(string, Textbox), Rows>(_PageItemReferences);
				s.ExprData ??= new Dictionary<Rows, List<Row>>(ReferenceEqualityComparer.Instance);
				foreach (Rows rows in _PageItemReferences.Values)
					if (!s.ExprData.ContainsKey(rows) && rows.Data != null)
						s.ExprData[rows] = new List<Row>(rows.Data);
			}
			return s;
		}

		internal void Restore(PageSnapshot s)
		{
			_items = new List<PageItem>(s.Items);
			_itemBlocks = s.ItemBlocks == null ? null : new List<LayoutBlock>(s.ItemBlocks);
			_xOffset = s.XOffset;
			_yOffset = s.YOffset;
			_emptyItems = s.EmptyItems;
			_needSort = s.NeedSort;
			_beneath = s.Beneath == null ? null : new HashSet<PageItem>(s.Beneath, ReferenceEqualityComparer.Instance);
			_numberingEnds = s.NumberingEnds == null ? null : new List<int>(s.NumberingEnds);
			EnclosingBottomRowsRun = s.EnclosingBottomRowsRun;
			ColumnTop = s.ColumnTop;
			EnclosingHeadersEnd = s.EnclosingHeadersEnd;
			SubreportEnd = s.SubreportEnd;
			ResetPageNumber = s.ResetPageNumber;
			PageName = s.PageName;
			_PageExprReferences = s.ExprRefs == null ? null : new Dictionary<string, Rows>(s.ExprRefs);
			_PageItemReferences = s.ItemRefs == null ? null : new Dictionary<(string, Textbox), Rows>(s.ItemRefs);
			if (s.ExprData != null)
			{
				foreach (var kv in s.ExprData)
				{
					if (kv.Key.Data == null)
						continue;
					kv.Key.Data.Clear();
					kv.Key.Data.AddRange(kv.Value);
				}
			}
		}

		#region IEnumerable Members

		public IEnumerator GetEnumerator()      // just loop thru the pages
		{
			return _items.GetEnumerator();
		}

		public void Dispose()
		{
			foreach (var pageItems in _items)
			{
				pageItems.Dispose();
			}
			_items.Clear();
			_itemBlocks = null;
			_PageExprReferences?.Clear();
			_PageItemReferences?.Clear();
		}

		#endregion
	}
}