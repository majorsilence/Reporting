using System;

namespace Majorsilence.Reporting.Rdl
{
	public class PageRectangle : PageItem, ICloneable
	{
		public PageRectangle()
		{
		}
		#region ICloneable Members

		new public object Clone()
		{
			return this.MemberwiseClone();
		}

		#endregion
	}

	/// <summary>
	/// The background and border of a body (a report's or a subreport's), which is as wide as the
	/// body, not content: horizontal paging leaves it out when measuring what overflows.
	/// </summary>
	internal sealed class PageBodyFrame : PageRectangle
	{
	}
}