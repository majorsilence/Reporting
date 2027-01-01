namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Whether a table row prints at the foot of the page it falls on, and not straight under the row
	/// before it (Rectangle.AtBottomOfPageOf, TableRows.PlaceAtBottom).
	/// </summary>
	internal enum FootOfPage
	{
		/// <summary>It prints under the row before it.</summary>
		No,
		/// <summary>It goes there with the rows after it, up to one that breaks the page.</summary>
		WithRowsAfter,
		/// <summary>It goes there alone.</summary>
		Row,
		/// <summary>It goes there with all the rows after it, where they fit and none breaks the page.</summary>
		RowsThatFit
	}
}
