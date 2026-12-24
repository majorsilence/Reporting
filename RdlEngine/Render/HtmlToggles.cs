using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// The drill-down of a table's rows in HTML output (Visibility/ToggleItem). A row shows only when
	/// each group it is in is open, and its details too. It names the toggles of all of them in
	/// data-toggles, outermost first and separated by |, each after + when it is open and - when it is
	/// closed. A click on a toggle changes its sign in every row that names it, so an outer group that is
	/// closed and opened again shows the groups within it as they were left, as a viewer's pages do.
	/// </summary>
	internal static class HtmlToggles
	{
		/// <summary>The script a click runs. ASP output leaves it to the page to include.</summary>
		internal const string Script = @"function hideShow(node, id) {
	var rows = document.getElementsByTagName('tr');
	for (var i = 0; i < rows.length; i++) {
		var toggles = rows[i].getAttribute('data-toggles');
		if (!toggles) continue;
		toggles = toggles.split('|');
		var named = false, closed = false;
		for (var t = 0; t < toggles.length; t++) {
			if (toggles[t].substring(1) == id) {
				toggles[t] = (toggles[t].charAt(0) == '-' ? '+' : '-') + id;
				named = true;
			}
			if (toggles[t].charAt(0) == '-') closed = true;
		}
		if (!named) continue;
		rows[i].setAttribute('data-toggles', toggles.join('|'));
		rows[i].style.display = closed ? 'none' : '';
	}
	var img = node.getElementsByTagName('img')[0];
	if (img && img.className == 'toggle') {
		var src = img.getAttribute('src');
		img.src = src.indexOf('plus.gif') >= 0 ? src.replace('plus.gif', 'minus.gif') : src.replace('minus.gif', 'plus.gif');
	}
}";

		/// <summary>
		/// What a toggle's cell or box is written with: the attributes that make it open and close what it
		/// toggles, and the picture, which goes before its text. Null when a click on it would open nothing.
		/// </summary>
		/// <param name="run">How many times the toggle has been run, this time included.</param>
		internal static async ValueTask<(string Attributes, string Picture)?> OfToggle(Report rpt, Textbox toggle, Row row, int run)
		{
			if (!toggle.IsToggle || toggle.Name == null)
				return null;
			foreach (Visibility v in toggle.ToggleTargets)
			{
				if (!(v.Parent is TableGroup || v.Parent is Details) || IsAfter(toggle, v.Parent) == null)
					continue;
				string picture = await v.IsInitiallyHidden(rpt, row).ConfigureAwait(false) ? "plus.gif" : "minus.gif";
				// need both hand and pointer because IE and Firefox use different names
				return ($" onClick=\"hideShow(this, '{toggle.Name.Nm}_{run}')\" onMouseOver=\"style.cursor ='hand';style.cursor ='pointer'\"",
					$"<img class='toggle' src=\"{picture}\" align=\"top\"/>");
			}
			return null;
		}

		/// <summary>
		/// Whether a toggle is written after the group or details it toggles, as one in a footer or below the
		/// table is, or before. Null when it is not written once for each instance of what holds them both, so
		/// that a click could not be told what it is for.
		/// </summary>
		private static bool? IsAfter(Textbox toggle, ReportLink toggled)
		{
			if (toggle.HidesDuplicates && !(toggle.Parent.Parent is TableCell))
				return null;		// where its text repeats it is not written

			bool footer = false;
			ReportLink from = toggle;
			for (ReportLink p = toggle.Parent; p != null; from = p, p = p.Parent)
			{
				ReportLink to = toggled;
				while (to != null && to.Parent != p)
					to = to.Parent;
				if (to == null)			// p holds the toggle alone
				{
					if (p is DataRegion && !(p is Table t && t.IsGrid) || p is StaticRows || p is Subtotal)
						return null;		// which has more instances than what is toggled, or none
					if (p is Header || p is Footer)
						footer = p is Footer;
					continue;
				}

				switch (p)			// p holds both: the toggle in from, what it toggles in to
				{
					case ReportItems items:
						return items.Items.IndexOf((ReportItem)from) > items.Items.IndexOf((ReportItem)to);
					case TableCells cells:
						return cells.Items.IndexOf((TableCell)from) > cells.Items.IndexOf((TableCell)to);
					case TableRows rows:
						return rows.Items.IndexOf((TableRow)from) > rows.Items.IndexOf((TableRow)to);
					case TableGroup _:
						return footer;
					case TableGroups groups:
						return groups.Items.IndexOf((TableGroup)from) < groups.Items.IndexOf((TableGroup)to) ? footer : (bool?)null;
					case Table _:
						return from is Header || from is Footer || from is TableGroups && to is Details ? footer : (bool?)null;
					case Matrix _:
						return from is Corner || from is RowGroupings && to is MatrixRows ? false : (bool?)null;
					default:
						return null;
				}
			}
			return null;		// in the page header or footer
		}

		/// <summary>
		/// Whether a table's row is hidden when the page opens, and the attributes that let its toggles
		/// show and hide it; empty when it has none. What has a toggle that could not open it (see IsAfter) is
		/// not hidden: there would be no way to it.
		/// </summary>
		internal static async ValueTask<(bool Hidden, string Attributes)> OfRow(Report rpt, TableRow tr, Row row)	// ValueTask: no allocation for a row without
		{
			ReportLink section = tr.Parent.Parent;		// the Details, or a Header or Footer
			Details details = section as Details;
			TableGroup own = section.Parent as TableGroup;		// whose header or footer it is; null for the table's
			TableGroups groups = own != null ? own.Parent as TableGroups : details?.OwnerTable.TableGroups;

			bool hidden = false, stays = false;
			string toggles = null, id = null;
			int count = groups == null ? 0 : groups.Items.Count;
			for (int i = 0; i <= count; i++)		// the groups are nested in the order listed, the details in them all
			{
				TableGroup tg = i < count ? groups.Items[i] : null;
				Visibility v = tg != null ? tg.Visibility : details?.Visibility;
				// A recursive group is not hidden with what is in it, as in pages (see Table.HideGroups).
				Textbox toggle = v?.ToggleTextbox;
				bool? after = toggle == null ? false : IsAfter(toggle, v.Parent);
				if (v != null && after != null && (tg == own || !IsRecursive(groups, details)))
				{
					bool closed = await v.IsInitiallyHidden(rpt, tg != null ? tg.FirstRow(rpt, row) : row).ConfigureAwait(false);
					hidden |= closed;
					// a row before its toggle is in the instance to come
					id = toggle?.Name == null ? null : toggle.Name.Nm + "_" + (toggle.RunCount(rpt) + (after == true ? 1 : 0));
					if (id != null)
						toggles = (toggles == null ? "" : toggles + "|") + (closed ? "-" : "+") + id;
					else
						stays |= closed;		// there is nothing to open it with
				}
				else
					id = null;
				if (tg == own)
					break;
			}

			// id is that of the row's own section, the last one looked at
			return (hidden, (id == null ? "" : $" id='{id}'") + (toggles == null || stays ? "" : $" data-toggles='{toggles}'"));
		}

		private static bool IsRecursive(TableGroups groups, Details details) =>
			details?.Grouping?.ParentGroup != null || groups != null && groups.Items.Exists(g => g.Grouping.ParentGroup != null);
	}
}
