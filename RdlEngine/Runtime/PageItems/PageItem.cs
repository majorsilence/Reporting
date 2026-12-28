using System;
using System.Collections.Generic;

namespace Majorsilence.Reporting.Rdl
{
	public class PageItem : ICloneable, IComparable
	{
		Page parent;            // parent page
		float x;                // x coordinate
		float y;                // y coordinate
		float h;                // height  --- line redefines as Y2
		float w;                // width   --- line redefines as X2
		string hyperlink;       //  a hyperlink the object should link to
		string bookmarklink;	//  a hyperlink within the report object should link to
		string bookmark;        //  bookmark text for this pageItem
		string tooltip;			//  a message to display when user hovers with mouse
		int zindex;             // zindex; the drawing order in the item's container (see DrawingContainer)
		int itemNumber;         //  original number of item
		StyleInfo si;			// all the style information evaluated
		bool allowselect = true;  // allow selection of this item
		string toggleKey;		//  the toggle instance this item is, when it is a visibility toggle textbox
		bool toggleExpanded;	//  whether the items it toggles are shown
		string userSortKey;		//  the interactive sort this item is, when it is a textbox with a UserSort
		UserSortDirection userSortDirection;	//  the direction it sorts in now
		List<DocumentMapLabel> documentMap;	// document-map labels this item is the target of; null when none

		/// <summary>
		/// How far, in points, an interactive viewer moves a toggle textbox's text right to draw
		/// its +/- glyph before it. The page item is laid out without it.
		/// </summary>
		public const float ToggleGlyphSpace = 10f;
		/// <summary>The side of the +/- glyph, in points.</summary>
		public const float ToggleGlyphSize = 7f;
		/// <summary>
		/// How far, in points, an interactive viewer moves a sort header's text in from the right
		/// to draw its sort glyph after it. The page item is laid out without it.
		/// </summary>
		public const float UserSortGlyphSpace = 10f;
		/// <summary>The side of the sort glyph (an up or down triangle, or both), in points.</summary>
		public const float UserSortGlyphSize = 7f;

		public Page Page
		{
			get { return parent; }
			set { parent = value; }
		}

		public bool AllowSelect
		{
			get { return allowselect; }
			set { allowselect = value; }
		}
		public float X
		{
			get { return x; }
			set { x = value; }
		}

		public float Y
		{
			get { return y; }
			set { y = value; }
		}

		public int ZIndex
		{
			get { return zindex; }
			set { zindex = value; }
		}

		public int ItemNumber
		{
			get { return itemNumber; }
			set { itemNumber = value; }
		}

		// The container whose contents the item is among, null for the page itself, and when it was
		// laid out, among everything in the report. Set as it is added to a page.
		internal DrawingContainer Container { get; set; }
		internal int DrawingOrder { get; set; }

		public float H
		{
			get { return h; }
			set { h = value; }
		}

		public float W
		{
			get { return w; }
			set { w = value; }
		}

		public string HyperLink
		{
			get { return hyperlink; }
			set { hyperlink = value; }
		}

		/// <summary>
		/// The report that a click on the item opens (a drill-through action): its file name, relative
		/// to this report's folder, with the parameters as an escaped query string. Null when it has none.
		/// </summary>
		public string DrillthroughLink { get; set; }

		public string BookmarkLink
		{
			get { return bookmarklink; }
			set { bookmarklink = value; }
		}

		public string Bookmark
		{
			get { return bookmark; }
			set { bookmark = value; }
		}

		/// <summary>
		/// The document-map labels that point at this item, outermost first: those of the labelled
		/// containers and group instances it is the first item drawn in, then its own. Empty when
		/// none do.
		/// </summary>
		public IReadOnlyList<DocumentMapLabel> DocumentMapLabels
		{
			get { return (IReadOnlyList<DocumentMapLabel>)documentMap ?? Array.Empty<DocumentMapLabel>(); }
		}

		internal void AddDocumentMapLabel(string label, int level)
		{
			if (string.IsNullOrEmpty(label))
				return;
			documentMap ??= new List<DocumentMapLabel>();
			documentMap.Add(new DocumentMapLabel(label, level));
		}

		internal void InsertDocumentMapLabels(List<DocumentMapLabel> labels)
		{
			documentMap ??= new List<DocumentMapLabel>();
			documentMap.InsertRange(0, labels);
		}

		public string Tooltip
		{
			get { return tooltip; }
			set { tooltip = value; }
		}

		public StyleInfo SI
		{
			get { return si; }
			set { si = value; }
		}

		/// <summary>
		/// Non-null when this item is an instance of a textbox named as a Visibility/ToggleItem:
		/// pass it to <see cref="Report.Toggle"/> to expand or collapse what it toggles, then build
		/// the pages again.
		/// </summary>
		public string ToggleKey
		{
			get { return toggleKey; }
			set { toggleKey = value; }
		}

		/// <summary>
		/// For a toggle (<see cref="ToggleKey"/> not null): true when the items it toggles are
		/// shown (draw a minus), false when they are hidden (draw a plus).
		/// </summary>
		public bool ToggleExpanded
		{
			get { return toggleExpanded; }
			set { toggleExpanded = value; }
		}

		/// <summary>
		/// Where an interactive viewer draws the +/- glyph of a toggle, in points on the page: a
		/// square of <see cref="ToggleGlyphSize"/> inside the left padding, in the first
		/// <see cref="ToggleGlyphSpace"/> of the text's room (the viewer draws the text that much
		/// further right), level with the first line.
		/// </summary>
		public void GetToggleGlyphBounds(out float x, out float y, out float size)
		{
			size = ToggleGlyphSize;
			float padLeft = si != null ? si.PaddingLeft : 0;
			float padTop = si != null ? si.PaddingTop : 0;
			float padBottom = si != null ? si.PaddingBottom : 0;
			float line = si != null ? si.FontSize * 1.2f : 12f;
			float room = Math.Min(h - padTop - padBottom, line);
			x = this.x + padLeft + (ToggleGlyphSpace - size) / 2;
			y = this.y + padTop + Math.Max(0, (room - size) / 2);
		}

		/// <summary>
		/// Non-null when this item is an instance of a textbox with a UserSort (an interactive
		/// sort header): pass it to <see cref="Report.ToggleUserSort"/> (or to
		/// <see cref="UserSortState.Toggle"/> on <see cref="Report.UserSort"/>) on a click, then
		/// build the pages again. Every instance of the textbox has the same key.
		/// </summary>
		public string UserSortKey
		{
			get { return userSortKey; }
			set { userSortKey = value; }
		}

		/// <summary>
		/// For a sort header (<see cref="UserSortKey"/> not null): the direction the report is
		/// sorted by it now -- draw an up triangle, a down one, or (None) both.
		/// </summary>
		public UserSortDirection UserSortDirection
		{
			get { return userSortDirection; }
			set { userSortDirection = value; }
		}

		/// <summary>
		/// Where an interactive viewer draws the sort glyph of a sort header, in points on the page:
		/// a square of <see cref="UserSortGlyphSize"/> inside the right padding, in the last
		/// <see cref="UserSortGlyphSpace"/> of the text's room (the viewer keeps the text that much
		/// further left), level with the first line. A click in it sorts.
		/// </summary>
		public void GetUserSortGlyphBounds(out float x, out float y, out float size)
		{
			size = UserSortGlyphSize;
			float padRight = si != null ? si.PaddingRight : 0;
			float padTop = si != null ? si.PaddingTop : 0;
			float padBottom = si != null ? si.PaddingBottom : 0;
			float line = si != null ? si.FontSize * 1.2f : 12f;
			float room = Math.Min(h - padTop - padBottom, line);
			x = this.x + w - padRight - UserSortGlyphSpace + (UserSortGlyphSpace - size) / 2;
			y = this.y + padTop + Math.Max(0, (room - size) / 2);
		}

		/// <summary>
		/// True when the point (<paramref name="px"/>, <paramref name="py"/>), in points on the
		/// page, is on the sort glyph of a sort header: the glyph's square widened to the whole
		/// <see cref="UserSortGlyphSpace"/>, so a click just beside it still counts.
		/// </summary>
		public bool UserSortGlyphContains(float px, float py)
		{
			if (userSortKey == null)
				return false;
			GetUserSortGlyphBounds(out float gx, out float gy, out float size);
			float slop = (UserSortGlyphSpace - size) / 2;
			return px >= gx - slop && px <= gx + size + slop
				&& py >= gy - slop && py <= gy + size + slop;
		}

		/// <summary>
		/// Whether a click at (<paramref name="px"/>, <paramref name="py"/>), in points on the page,
		/// on this item sorts by it (pass <see cref="UserSortKey"/> to
		/// <see cref="Report.ToggleUserSort"/>). Like a drill-down toggle, a sort header is clicked
		/// anywhere on it; when the textbox also toggles or links, only its sort glyph sorts and
		/// the rest of it does the other thing.
		/// </summary>
		public bool IsUserSortClick(float px, float py)
		{
			if (userSortKey == null)
				return false;
			if (toggleKey == null && hyperlink == null && bookmarklink == null && DrillthroughLink == null)
				return true;
			return UserSortGlyphContains(px, py);
		}

		/// <summary>
		/// The triangles of the sort glyph of a sort header sorted <paramref name="direction"/>,
		/// inside the square at (<paramref name="x"/>, <paramref name="y"/>) of side
		/// <paramref name="size"/> (any unit, y growing down): one pointing up for Ascending, one
		/// pointing down for Descending, and a small up one over a small down one when the report
		/// is not sorted by it (None). Each triangle is { x1, y1, x2, y2, x3, y3 }.
		/// </summary>
		public static float[][] GetUserSortGlyphTriangles(UserSortDirection direction, float x, float y, float size)
		{
			float mid = x + size / 2;
			float right = x + size;
			float bottom = y + size;
			switch (direction)
			{
				case UserSortDirection.Ascending:
					return new[] { new[] { x, bottom, mid, y, right, bottom } };
				case UserSortDirection.Descending:
					return new[] { new[] { x, y, right, y, mid, bottom } };
				default:
					float gap = size / 7f;				// between the two
					float half = (size - gap) / 2;
					return new[]
					{
						new[] { x, y + half, mid, y, right, y + half },
						new[] { x, bottom - half, right, bottom - half, mid, bottom },
					};
			}
		}

		/// <summary>What the item was drawn inside; null for the body's own items.</summary>
		internal LayoutBlock Block { get; set; }

		/// <summary>
		/// Left edge and width, in points on the page, that an item too wide for its page is cut to
		/// (HorizontalPaging); null for one drawn whole.
		/// </summary>
		internal (float X, float Width)? ClipAcross { get; set; }

		// A copy for another page across. Links to the item go to the first page it is on.
		internal PageItem CopyForPageAcross()
		{
			PageItem copy = (PageItem)MemberwiseClone();
			copy.documentMap = null;
			copy.bookmark = null;
			if (copy is PagePolygon pp)
				pp.Points = (System.Drawing.PointF[])pp.Points.Clone();
			else if (copy is PageCurve pc)
				pc.Points = (System.Drawing.PointF[])pc.Points.Clone();
			return copy;
		}

		internal void MoveAcross(float dx)
		{
			x += dx;
			if (this is PageLine pl)
				pl.X2 += dx;
			System.Drawing.PointF[] points = this is PagePolygon pp ? pp.Points : this is PageCurve pc ? pc.Points : null;
			for (int i = 0; points != null && i < points.Length; i++)
				points[i].X += dx;
		}

		#region ICloneable Members

		public object Clone()
		{
			return this.MemberwiseClone();
		}

		#endregion
		#region IComparable Members

		// Sort items into the order they are drawn in
		public int CompareTo(object obj)
		{
			return DrawingContainer.Compare(this, obj as PageItem);
		}

		internal void Dispose()
		{
			si = null;
			parent = null;
			Container = null;
		}

		#endregion
	}
}