using System;
using System.Collections.Generic;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// What a page item was drawn inside, as far as paging across needs to know: the container and
	/// the containers around it. Set on each item as it is added to its page (Page.AddObject).
	/// </summary>
	internal sealed class LayoutBlock
	{
		internal enum BlockKind
		{
			/// <summary>Items placed freely: a rectangle, a list, a subreport.</summary>
			Items,
			/// <summary>A table or matrix: its content is in Cell blocks.</summary>
			Grid,
			/// <summary>A cell of a table or matrix.</summary>
			Cell
		}

		internal LayoutBlock Parent;
		internal BlockKind Kind;
		internal bool KeepTogether;		// move it whole to the next page, where it fits on one
		internal bool RowHeader;		// a Cell to repeat on each page the grid's columns go on to
		internal float Left, Width;		// of a Cell, which may hold less than its width
	}

	/// <summary>
	/// Pages a laid out report across, as SSRS does when it prints or exports to a page: what does not
	/// fit between the left and right margins goes on pages of its own, after the page it overflows and
	/// before the next one down.
	/// </summary>
	/// <remarks>
	/// An item that crosses the right edge and fits on a page moves whole to the start of the next page,
	/// and takes the items to the right of it along. One too wide for a page is drawn on every page it
	/// reaches, cut at the margins. A table or matrix breaks between columns, at the last column edge
	/// that no cell spans; where a cell spans them all (a title over the whole table), its columns are
	/// cut at the page's edge instead. The page count follows the body's width as well as its items, so
	/// a report designed too wide has the extra pages even with nothing on them.
	/// </remarks>
	internal sealed class HorizontalPaging
	{
		internal const float Tolerance = 0.1f;	// points; sums of column widths are not exact

		sealed class Node
		{
			internal PageItem Item;			// a leaf; null for a block
			internal LayoutBlock Block;
			internal List<Node> Children;
			internal float Left = float.MaxValue, Right = float.MinValue, Top = float.MaxValue, Bottom = float.MinValue;
			internal float Shift;

			internal float Width => Right - Left;

			internal void Include(Node n)
			{
				Left = Math.Min(Left, n.Left);
				Right = Math.Max(Right, n.Right);
				Top = Math.Min(Top, n.Top);
				Bottom = Math.Max(Bottom, n.Bottom);
			}
		}

		readonly float _margin;
		readonly float _width;		// between the margins
		readonly float _bodyWidth;
		readonly List<(Node Header, float Shift)> _repeats = new List<(Node, float)>();

		internal HorizontalPaging(float leftMargin, float pageWidth, float bodyWidth)
		{
			_margin = leftMargin;
			_width = pageWidth;
			_bodyWidth = bodyWidth;
		}

		/// <summary>
		/// The pages the page becomes, itself first; null when it all fits. An item drawn on more than
		/// one page is on the later ones as a copy, which copied is told of.
		/// </summary>
		internal List<Page> Split(Page page, Action<PageItem, PageItem> copied)
		{
			Node root = new Node { Children = new List<Node>() };
			var leaves = new List<Node>(page.Count);
			var blocks = new Dictionary<LayoutBlock, Node>(ReferenceEqualityComparer.Instance);
			foreach (PageItem pi in page)
			{
				Node leaf = Leaf(pi);
				leaves.Add(leaf);
				if (IsBodyFrame(pi))
				{
					pi.W = Math.Min(pi.W, _bodyWidth);
					leaf.Right = leaf.Left + pi.W;
					continue;
				}
				NodeOf(pi.Block, blocks, root).Children.Add(leaf);
			}
			Measure(root);

			int pages = Math.Max(1, (int)Math.Ceiling((_bodyWidth - Tolerance) / _width));
			if (pages == 1 && root.Right <= _width + Tolerance)
				return null;

			_repeats.Clear();
			PlaceItems(root, 0);

			foreach (Node n in leaves)
				pages = Math.Max(pages, LastPage(n, n.Shift) + 1);

			var result = new List<Page>(pages) { page };
			for (int i = 1; i < pages; i++)
				result.Add(page.NewPageAcross());

			page.TakeItems();
			foreach (Node n in leaves)
				Put(n, n.Shift, result, false, copied);
			foreach (var (header, shift) in _repeats)
				foreach (Node n in LeavesOf(header))
					Put(n, shift + n.Shift - header.Shift, result, true, copied);
			return result;
		}

		// Puts an item on every page it reaches once moved by shift: itself on the first, unless it
		// is to be repeated, and copies on the others.
		void Put(Node n, float shift, List<Page> pages, bool repeat, Action<PageItem, PageItem> copied)
		{
			int first = PageAt(n.Left + shift);
			int last = LastPage(n, shift);
			var items = new PageItem[last - first + 1];
			for (int i = 0; i < items.Length; i++)
			{
				items[i] = i == 0 && !repeat ? n.Item : n.Item.CopyForPageAcross();
				if (items[i] != n.Item)
					copied(n.Item, items[i]);
			}
			for (int i = 0; i < items.Length; i++)
			{
				items[i].MoveAcross(shift - (first + i) * _width);
				if (items.Length > 1)
					items[i].ClipAcross = (_margin, _width);
				pages[first + i].Place(items[i]);
			}
		}

		// Where the block's items go, given how far what is around it moved; returns how far its
		// right edge moved, which what stands to the right of it moves by too.
		float PlaceItems(Node block, float shift)
		{
			var placed = new List<(Node Node, float Moved)>(block.Children.Count);
			var children = new List<Node>(block.Children);
			children.Sort((a, b) => a.Left.CompareTo(b.Left));
			float right = block.Right + shift;
			foreach (Node n in children)
			{
				float s = shift;
				foreach (var (before, moved) in placed)
					if (moved > s && before.Right <= n.Left + Tolerance && before.Top < n.Bottom - Tolerance && n.Top < before.Bottom - Tolerance)
						s = moved;
				float m = Place(n, s);
				if (m > shift)
					placed.Add((n, m));
				right = Math.Max(right, n.Right + m);
			}
			return right - block.Right;
		}

		float Place(Node n, float shift)
		{
			float left = n.Left + shift;
			int page = PageAt(left);
			float edge = (page + 1) * _width;
			if (n.Right + shift <= edge + Tolerance)
			{
				Move(n, shift);
				return shift;
			}
			if (KeepTogether(n) && n.Width <= _width + Tolerance && left > page * _width + Tolerance)
			{
				Move(n, shift + edge - left);
				return shift + edge - left;
			}
			if (n.Item != null)
			{
				n.Shift = shift;
				return shift;
			}
			return n.Block.Kind == LayoutBlock.BlockKind.Grid ? PlaceGrid(n, shift) : PlaceItems(n, shift);
		}

		float PlaceGrid(Node grid, float shift)
		{
			var cells = new List<Node>(grid.Children);
			cells.Sort((a, b) => a.Left.CompareTo(b.Left));
			var headers = new List<Node>();
			float headerWidth = 0;
			foreach (Node c in cells)
				if (c.Block is { RowHeader: true })
				{
					headers.Add(c);
					headerWidth = Math.Max(headerWidth, c.Right - grid.Left);
				}
			float bodyLeft = grid.Left + headerWidth;

			int from = 0;		// cells before this one stay as they are placed
			int page = PageAt(grid.Left + shift);
			float lastShift = shift;
			foreach (Node c in cells)
				c.Shift = shift;
			while (true)
			{
				float edge = (page + 1) * _width;
				float cut = float.MaxValue;
				for (int i = from; i < cells.Count; i++)
					if (cells[i].Right + lastShift > edge + Tolerance)
						cut = Math.Min(cut, cells[i].Left);
				if (cut == float.MaxValue)
					break;

				// Back to a column edge that no cell spans. cells is in order of Left, so the ones
				// to the left of the cut are looked at from the right.
				for (int i = cells.Count - 1; i >= from; i--)
					if (cells[i].Left < cut - Tolerance && cells[i].Right > cut + Tolerance)
						cut = cells[i].Left;

				float start = page * _width;
				bool whole = cut <= bodyLeft + Tolerance;		// nothing but row headers would stay
				if (whole)
					cut = grid.Left;
				if (cut + lastShift > edge - Tolerance)
				{	// the columns end at the edge already
				}
				else if (cut + lastShift <= start + Tolerance || !whole && cut + lastShift <= start + headerWidth + Tolerance)
				{	// a column, or a cell spanning them, wider than the page: cut at the edge
					page++;
					continue;
				}
				lastShift = edge - cut;
				if (!whole && headerWidth > 0 && headerWidth < _width)
				{
					foreach (Node h in headers)
						_repeats.Add((h, edge - grid.Left));
					lastShift += headerWidth;
				}
				while (from < cells.Count && cells[from].Left < cut - Tolerance)
					from++;
				for (int i = from; i < cells.Count; i++)
					cells[i].Shift = lastShift;
				page++;
			}

			// A cell cut at the edge: a text in it is drawn on both pages, but what a container in it
			// holds is placed item by item.
			foreach (Node c in cells)
			{
				float s = c.Shift;
				Move(c, s);
				if (PageAt(c.Left + s) != LastPage(c, s) && c.Children is { } held)
					foreach (Node n in held)
						if (n.Item == null)
							Place(n, s);
			}
			return lastShift;
		}

		/// <summary>Whether the item is the report body's own background and border.</summary>
		internal static bool IsBodyFrame(PageItem pi) => pi.Block == null && pi is PageRectangle;

		static bool KeepTogether(Node n) => n.Item switch
		{
			null => n.Block.KeepTogether,
			PageRectangle or PageLine => false,
			_ => true
		};

		static void Move(Node n, float shift)
		{
			n.Shift = shift;
			if (n.Children != null)
				foreach (Node c in n.Children)
					Move(c, shift);
		}

		static IEnumerable<Node> LeavesOf(Node n)
		{
			if (n.Children == null)
				yield return n;
			else
				foreach (Node c in n.Children)
					foreach (Node leaf in LeavesOf(c))
						yield return leaf;
		}

		int PageAt(float x) => Math.Max(0, (int)Math.Floor((x + Tolerance) / _width));

		int LastPage(Node n, float shift) =>
			Math.Max(PageAt(n.Left + shift), (int)Math.Ceiling((n.Right + shift - Tolerance) / _width) - 1);

		static Node NodeOf(LayoutBlock block, Dictionary<LayoutBlock, Node> blocks, Node root)
		{
			if (block == null)
				return root;
			if (!blocks.TryGetValue(block, out Node n))
			{
				n = new Node { Block = block, Children = new List<Node>() };
				blocks.Add(block, n);
				NodeOf(block.Parent, blocks, root).Children.Add(n);
			}
			return n;
		}

		void Measure(Node n)
		{
			if (n.Children == null)
				return;
			foreach (Node c in n.Children)
			{
				Measure(c);
				n.Include(c);
			}
			if (n.Block is { Kind: LayoutBlock.BlockKind.Cell } cell)
			{
				n.Left = cell.Left - _margin;
				n.Right = Math.Max(n.Left + cell.Width, n.Right);
			}
		}

		// Left and right from the left margin.
		Node Leaf(PageItem pi)
		{
			var n = new Node { Item = pi };
			if (pi is PageLine pl)
			{
				(n.Left, n.Right) = (Math.Min(pl.X, pl.X2), Math.Max(pl.X, pl.X2));
				(n.Top, n.Bottom) = (Math.Min(pl.Y, pl.Y2), Math.Max(pl.Y, pl.Y2));
			}
			else
			{
				(n.Left, n.Right, n.Top, n.Bottom) = (pi.X, pi.X + pi.W, pi.Y, pi.Y + pi.H);
				System.Drawing.PointF[] points = pi is PagePolygon pp ? pp.Points : pi is PageCurve pc ? pc.Points : null;
				if (points != null)
					foreach (var p in points)
					{
						n.Left = Math.Min(n.Left, p.X);
						n.Right = Math.Max(n.Right, p.X);
					}
			}
			n.Left -= _margin;
			n.Right -= _margin;
			return n;
		}
	}
}
