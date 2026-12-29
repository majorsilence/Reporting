using System;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// A place in the drawing order of a page that holds others: that of what a rectangle, list,
	/// table, matrix or subreport holds, or the body, page header or page footer. An RDL ZIndex
	/// orders an item among those of the same container only, so items are drawn by the ZIndex of
	/// what they are in under the innermost container that holds them both, and where those are the
	/// same by which was laid out first. The box of a rectangle or list is not in its own
	/// container but next to it, just before it at the same ZIndex, and so beneath all it holds.
	///
	/// RDL has no negative ZIndex. Here one is a layer beneath the whole page, whatever container
	/// the item is in, the lowest first.
	///
	/// Only containers that make a difference have one: those with a ZIndex, and those holding an
	/// item with one. The contents of the others go in the container around them.
	/// </summary>
	internal sealed class DrawingContainer
	{
		private readonly DrawingContainer _parent;	// null: the page itself
		private readonly int _zindex;
		private readonly int _order;
		private readonly int _depth;

		internal DrawingContainer(DrawingContainer parent, int zindex, int order)
		{
			_parent = parent;
			_zindex = zindex;
			_order = order;
			_depth = parent == null ? 1 : parent._depth + 1;
		}

		/// <summary>Compares two items of a page: the lesser is drawn first.</summary>
		internal static int Compare(PageItem a, PageItem b)
		{
			int rc = Math.Min(a.ZIndex, 0).CompareTo(Math.Min(b.ZIndex, 0));
			if (rc != 0)
				return rc;

			DrawingContainer ca = a.Container, cb = b.Container;
			int za = Math.Max(a.ZIndex, 0), zb = Math.Max(b.ZIndex, 0);
			int oa = a.DrawingOrder, ob = b.DrawingOrder;
			while (ca != cb)
			{
				int da = ca == null ? 0 : ca._depth, db = cb == null ? 0 : cb._depth;
				if (da >= db)
				{
					za = ca._zindex;
					oa = ca._order;
					ca = ca._parent;
				}
				if (db >= da)
				{
					zb = cb._zindex;
					ob = cb._order;
					cb = cb._parent;
				}
			}

			rc = za.CompareTo(zb);
			if (rc == 0)
				rc = oa.CompareTo(ob);
			return rc != 0 ? rc : a.ItemNumber.CompareTo(b.ItemNumber);
		}
	}
}
