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

		/// <summary>The instance of a toggle that a row written now is in: the last one written.</summary>
		private static string CurrentId(Report rpt, Textbox toggle) => toggle.Name.Nm + "_" + toggle.RunCount(rpt);

		/// <summary>The id of the instance of a toggle whose cell is about to be written.</summary>
		internal static string NextId(Report rpt, Textbox toggle) => toggle.Name.Nm + "_" + (toggle.RunCount(rpt) + 1);

		/// <summary>
		/// Whether a table's row is hidden when the page opens, and the attributes that let its toggles
		/// show and hide it; empty when it has none.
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
				if (v != null && (tg == own || !IsRecursive(groups, details)))
				{
					bool closed = await v.IsInitiallyHidden(rpt, tg != null ? tg.FirstRow(rpt, row) : row).ConfigureAwait(false);
					hidden |= closed;
					id = v.ToggleTextbox?.Name == null ? null : CurrentId(rpt, v.ToggleTextbox);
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
