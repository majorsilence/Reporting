

using System;
using Majorsilence.Reporting.Rdl;
using System.IO;
using System.Collections;
using Majorsilence.Forms.Drawing;
using System.Drawing;  // value types (Color, Point, Size, Rectangle, ...) come from System.Drawing.Primitives
using Majorsilence.Forms.Drawing.Imaging;
using System.Text;
using System.Xml;
using System.Globalization;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	
	///<summary>
	/// Renders a report to HTML.   This handles some page formating but does not do true page formatting.
	///</summary>
	internal class RenderHtml: IPresent
	{
		Report r;					// report
		StringWriter tw;			// temporary location where the output is going
		IStreamGen _sg;				// stream generater
		Hashtable _styles;			// hash table of styles we've generated
		int cssId=1;				// ID for css when names are usable or available
		bool bScriptToggle=false;	// need to generate toggle javascript in header
		bool bScriptTableSort=false; // need to generate table sort javascript in header
		Bitmap _bm=null;			// bm and
		Graphics _g=null;			//		  g are needed when calculating string heights
		bool _Asp=false;			// denotes ASP.NET compatible HTML; e.g. no <html>, <body>
									//    separate JavaScript and CSS
		string _Prefix="";			// prefix to generating all HTML names (e.g. css, ...
		string _CSS;				// when ASP we put the CSS into a string
		string _JavaScript;			//     as well as any required javascript
		int _SkipMatrixCols=0;		// # of matrix columns to skip
		HtmlDocumentMap _map;		// the table of contents, when Report.HtmlDocumentMap asks for one

		public RenderHtml(Report rep, IStreamGen sg)
		{
			r = rep;
			_sg = sg;					// We need this in future

			tw = new StringWriter();	// will hold the bulk of the HTML until we generate
			// final file
			_styles = new Hashtable();
		}
        public void Dispose() 
		{
			// These should already be cleaned up; but in case of an unexpected error 
			//   these still need to be disposed of
			if (_bm != null)
				_bm.Dispose();
			if (_g != null)
				_g.Dispose();
		}

		public Report Report()
		{
			return r;
		}

		public bool Asp
		{
			get {return _Asp;}
			set {_Asp = value;}
		}

		public string JavaScript
		{
			get {return _JavaScript;}
		}

		public string CSS
		{
			get {return _CSS;}
		}

		public string Prefix
		{
			get {return _Prefix;}
			set 
			{
				_Prefix = value==null? "": value;
				if (_Prefix.Length > 0 &&
					_Prefix[0] == '_')
					_Prefix = "a" + _Prefix;	// not perfect but underscores as first letter don't work
			}
		}

		public bool IsPagingNeeded()
		{
			return false;
		}

		public void Start()		
		{
			if (r.HtmlDocumentMap)
				_map = new HtmlDocumentMap(_Prefix);
			return;
		}

		// The id of the anchor for what is written next for ri, or null when no document-map label
		// points at it. ownLabel: ri's own label counts (a container's points at what it holds).
		private async Task<string> DocumentMapAnchorId(ReportItem ri, Row row, bool ownLabel = true)
		{
			if (_map == null)
				return null;
			return await _map.Anchor(r, ri, row, ownLabel).ConfigureAwait(false);
		}

		// An empty anchor written before ri: in a grid it takes ri's grid area, so it neither
		// shifts the items nor takes a cell of its own.
		private string DocumentMapAnchor(ReportItem ri, string id)
		{
			if (id == null)
				return "";
			GridLayout grid = GridContaining(ri);
			return grid == null
				? string.Format("<a id='{0}'></a>", id)
				: string.Format("<a id='{0}' style=\"{1}align-self: start; justify-self: start;\"></a>", id, grid.Placement(ri));
		}

		private async Task WriteDocumentMapAnchor(ReportItem ri, Row row)
		{
			tw.Write(DocumentMapAnchor(ri, await DocumentMapAnchorId(ri, row).ConfigureAwait(false)));
		}

		// Output to a single in-memory stream has no place to put sibling image files
		// (relative links would dangle), so charts and images are inlined as data URIs.
		bool InlineImages => !_Asp && _sg is MemoryStreamGen;

		string FixupRelativeName(string relativeName)
		{
			if (_sg is OneFileStreamGen)
			{
				if (relativeName[0] == Path.DirectorySeparatorChar || relativeName[0] == Path.AltDirectorySeparatorChar)
					relativeName = relativeName.Substring(1);
			}
            else if (!(relativeName[0] == Path.DirectorySeparatorChar || relativeName[0] == Path.AltDirectorySeparatorChar))
            {
                if (_Asp)
                    relativeName = "/" + relativeName;      // Hack for Firefox
                else
                    relativeName = Path.DirectorySeparatorChar + relativeName;
            }
			return relativeName;
		}
		// puts the JavaScript into the header
		private void ScriptGenerate(TextWriter ftw)
		{
			if (bScriptToggle || bScriptTableSort)
			{
				ftw.WriteLine("<script language=\"javascript\">");
			}

			if (bScriptToggle)
			{
				ftw.WriteLine("var dname='';");
				ftw.WriteLine(@"function hideShow(node, hideCount, showID) {
if (navigator.appName.toLowerCase().indexOf('netscape') > -1) 
	dname = 'table-row';
else
	dname = 'block';

 var tNode;
 for (var ci=0;ci<node.childNodes.length;ci++) {
     if (node.childNodes[ci].tagName && node.childNodes[ci].tagName.toLowerCase() == 'img') tNode = node.childNodes[ci];
 }
	var rows = findObject(showID);
	if (rows[0].style.display == dname) {hideRows(rows, hideCount); tNode.src='plus.gif';}
	else {
	   tNode.src='minus.gif';
	   for (var i = 0; i < rows.length; i++) {
		  rows[i].style.display = dname;
	   }
	}
}
function hideRows(rows, count) {
    var row;
	if (navigator.appName.toLowerCase().indexOf('netscape') > -1) 
	{
		for (var r=0; r < rows.length; r++) {
			row = rows[r];
			row.style.display = 'none';
			var imgs = row.getElementsByTagName('img');
			for (var ci=0;ci<imgs.length;ci++) {
				if (imgs[ci].className == 'toggle') {
					imgs[ci].src='plus.gif';
				}
			}
		}
	return;
	}
 if (rows.tagName == 'TR')
    row = rows;
 else
    row = rows[0];   	
 while (count > 0) {
   row.style.display = 'none';
   var imgs = row.getElementsByTagName('img');
   for (var ci=0;ci<imgs.length;ci++) {
      if (imgs[ci].className == 'toggle') {
		     imgs[ci].src='plus.gif';
      }
   }
   row = row.nextSibling;
   count--;
 }
}
function findObject(id) {
	if (navigator.appName.toLowerCase().indexOf('netscape') > -1) 
	{
	   var a = new Array();
	   var count=0;
	   for (var i=0; i < document.all.length; i++)
	   {
	      if (document.all[i].id == id)
			a[count++] = document.all[i];
	   }
		return a;
	} 
	else 
	{
	    var o = document.all[id];
		if (o.tagName == 'TR')
		{
		   var a = new Array();
		   a[0] = o;
		   return a;
		}
		return o;
	} 
}
");
 
			}

			if (bScriptTableSort)
			{
				ftw.WriteLine("var SORT_INDEX;");
				ftw.WriteLine("var SORT_DIR;");

				ftw.WriteLine("function sort_getInnerText(element) {");
				ftw.WriteLine("	if (typeof element == 'string') return element;");
				ftw.WriteLine("	if (typeof element == 'undefined') return element;");
				ftw.WriteLine("	if (element.innerText) return element.innerText;");
				ftw.WriteLine("	var s = '';");
	
				ftw.WriteLine("	var cn = element.childNodes;");
				ftw.WriteLine("	for (var i = 0; i < cn.length; i++) {");
				ftw.WriteLine("		switch (cn[i].nodeType) {");
				ftw.WriteLine("			case 1:");		// element node
				ftw.WriteLine("				s += sort_getInnerText(cn[i]);");
				ftw.WriteLine("				break;");
				ftw.WriteLine("			case 3:");		// text node
				ftw.WriteLine("				s += cn[i].nodeValue;");
				ftw.WriteLine("				break;");
				ftw.WriteLine("		}");
				ftw.WriteLine("	}");
				ftw.WriteLine("	return s;");
				ftw.WriteLine("}");

				ftw.WriteLine("function sort_table(node, sortfn, header_rows, footer_rows) {");
				ftw.WriteLine("    var arrowNode;");	// arrow node
				ftw.WriteLine("    for (var ci=0;ci<node.childNodes.length;ci++) {");
				ftw.WriteLine("        if (node.childNodes[ci].tagName && node.childNodes[ci].tagName.toLowerCase() == 'span') arrowNode = node.childNodes[ci];");
				ftw.WriteLine("    }");

				ftw.WriteLine("    var td = node.parentNode;");
				ftw.WriteLine("    SORT_INDEX = td.cellIndex;");	// need to remember SORT_INDEX in compare function
				ftw.WriteLine("    var table = sort_getTable(td);");

				ftw.WriteLine("    var sortnext;");
				ftw.WriteLine("    if (arrowNode.getAttribute('sortdir') == 'down') {");
				ftw.WriteLine("        arrow = '&nbsp;&nbsp;&uarr;';");
				ftw.WriteLine("        SORT_DIR = -1;");			// descending SORT_DIR in compare function
				ftw.WriteLine("        sortnext = 'up';");
				ftw.WriteLine("    } else {");
				ftw.WriteLine("        arrow = '&nbsp;&nbsp;&darr;';");
				ftw.WriteLine("        SORT_DIR = 1;");				// ascending SORT_DIR in compare function
				ftw.WriteLine("        sortnext = 'down';");
				ftw.WriteLine("    }");
    
				ftw.WriteLine("    var newRows = new Array();");
				ftw.WriteLine("    for (j=header_rows;j<table.rows.length-footer_rows;j++) { newRows[j-header_rows] = table.rows[j]; }");

				ftw.WriteLine("    newRows.sort(sortfn);");

				// We appendChild rows that already exist to the tbody, so it moves them rather than creating new ones
				ftw.WriteLine("    for (i=0;i<newRows.length;i++) {table.tBodies[0].appendChild(newRows[i]);}");
    
				// Reset all arrows and directions for next time
				ftw.WriteLine("    var spans = document.getElementsByTagName('span');");
				ftw.WriteLine("    for (var ci=0;ci<spans.length;ci++) {");
				ftw.WriteLine("        if (spans[ci].className == 'sortarrow') {");
				// in the same table as us?
				ftw.WriteLine("            if (sort_getTable(spans[ci]) == sort_getTable(node)) {");
				ftw.WriteLine("                spans[ci].innerHTML = '&nbsp;&nbsp;&nbsp;';");
				ftw.WriteLine("                spans[ci].setAttribute('sortdir','up');");
				ftw.WriteLine("            }");
				ftw.WriteLine("        }");
				ftw.WriteLine("    }");
        
				ftw.WriteLine("    arrowNode.innerHTML = arrow;");
				ftw.WriteLine("    arrowNode.setAttribute('sortdir',sortnext);");
				ftw.WriteLine("}");

				ftw.WriteLine("function sort_getTable(el) {");
				ftw.WriteLine("	if (el == null) return null;");
				ftw.WriteLine("	else if (el.nodeType == 1 && el.tagName.toLowerCase() == 'table')");
				ftw.WriteLine("		return el;");
				ftw.WriteLine("	else");
				ftw.WriteLine("		return sort_getTable(el.parentNode);");
				ftw.WriteLine("}");

				ftw.WriteLine("function sort_cmp_date(c1,c2) {");
				ftw.WriteLine("    t1 = sort_getInnerText(c1.cells[SORT_INDEX]);");
				ftw.WriteLine("    t2 = sort_getInnerText(c2.cells[SORT_INDEX]);");
				ftw.WriteLine("    dt1 = new Date(t1);");
				ftw.WriteLine("    dt2 = new Date(t2);");
				ftw.WriteLine("    if (dt1==dt2) return 0;");
				ftw.WriteLine("    if (dt1<dt2) return -SORT_DIR;");
				ftw.WriteLine("    return SORT_DIR;");
				ftw.WriteLine("}");

				// numeric - removes any extraneous formating characters before parsing
				ftw.WriteLine("function sort_cmp_number(c1,c2) {"); 
				ftw.WriteLine("    t1 = sort_getInnerText(c1.cells[SORT_INDEX]).replace(/[^0-9.]/g,'');");
				ftw.WriteLine("    t2 = sort_getInnerText(c2.cells[SORT_INDEX]).replace(/[^0-9.]/g,'');");
				ftw.WriteLine("    n1 = parseFloat(t1);");
				ftw.WriteLine("    n2 = parseFloat(t2);");
				ftw.WriteLine("    if (isNaN(n1)) n1 = Number.MAX_VALUE");
				ftw.WriteLine("    if (isNaN(n2)) n2 = Number.MAX_VALUE");
				ftw.WriteLine("    return (n1 - n2)*SORT_DIR;");
				ftw.WriteLine("}");

				// For string we first do a case insensitive comparison;
				//   when equal we then do a case sensitive comparison
				ftw.WriteLine("function sort_cmp_string(c1,c2) {");
				ftw.WriteLine("    t1 = sort_getInnerText(c1.cells[SORT_INDEX]).toLowerCase();");
				ftw.WriteLine("    t2 = sort_getInnerText(c2.cells[SORT_INDEX]).toLowerCase();");
				ftw.WriteLine("    if (t1==t2) return sort_cmp_casesensitive(c1,c2);");
				ftw.WriteLine("    if (t1<t2) return -SORT_DIR;");
				ftw.WriteLine("    return SORT_DIR;");
				ftw.WriteLine("}");

				ftw.WriteLine("function sort_cmp_casesensitive(c1,c2) {");
				ftw.WriteLine("    t1 = sort_getInnerText(c1.cells[SORT_INDEX]);");
				ftw.WriteLine("    t2 = sort_getInnerText(c2.cells[SORT_INDEX]);");
				ftw.WriteLine("    if (t1==t2) return 0;");
				ftw.WriteLine("    if (t2<t2) return -SORT_DIR;");
				ftw.WriteLine("    return SORT_DIR;");
				ftw.WriteLine("}");
			}

			if (bScriptToggle || bScriptTableSort)
			{
				ftw.WriteLine("</script>");
			}

			return;
		}

		// handle the Action tag
		private async ValueTask<string> Action(Action a, Row r, string t, string tooltip)	// ValueTask: no allocation when it completes at once (no action, table cells)
		{
			if (a == null)
				return t;
			
			string result = t;
			if (a.Hyperlink != null)
			{	// Handle a hyperlink
				string url = await a.HyperLinkValue(this.r, r).ConfigureAwait(false);
				if (tooltip == null)
					result = String.Format("<a target=\"_top\" href=\"{0}\">{1}</a>", url, t);
				else
					result = String.Format("<a target=\"_top\" href=\"{0}\" title=\"{1}\">{2}</a>", url, tooltip, t);
			}
			else if (a.Drill != null)
			{	// Handle a drill through
				StringBuilder args= new StringBuilder("<a target=\"_top\" href=\"");
				if (_Asp)	// for ASP we go thru the default page and pass it as an argument
					args.Append("Default.aspx?rs:url=");
				args.Append(a.Drill.ReportName);
				args.Append(".rdl");
				if (a.Drill.DrillthroughParameters != null)
				{
					bool bFirst = !_Asp;		// ASP already have an argument
					foreach (DrillthroughParameter dtp in a.Drill.DrillthroughParameters.Items)
					{
						if (!await dtp.OmitValue(this.r, r).ConfigureAwait(false))
						{
							if (bFirst)
							{	// First parameter - prefixed by '?'
								args.Append('?');
								bFirst = false;
							}
							else
							{	// Subsequant parameters - prefixed by '&'
								args.Append('&');
							}
							args.Append(dtp.Name.Nm);
							args.Append('=');
							args.Append(dtp.ValueValue(this.r, r));
						}
					}
				}
				args.Append('"');
				if (tooltip != null)
					args.Append(String.Format(" title=\"{0}\"", tooltip));
				args.Append(">");
				args.Append(t);
				args.Append("</a>");
				result = args.ToString();
			}
			else if (a.BookmarkLink != null)
			{	// Handle a bookmark
				string bm = await a.BookmarkLinkValue(this.r, r).ConfigureAwait(false);
				if (tooltip == null)
					result = String.Format("<a href=\"#{0}\">{1}</a>", bm, t);
				else
					result = String.Format("<a href=\"#{0}\" title=\"{1}\">{2}</a>", bm, tooltip, t);
			}

			return result;
		}

		// A textbox with a UserSort (interactive sort, #636): a link that shows the direction it
		// sorts in now (up, down, or both when it does not) and, followed, asks the host to render
		// the report again sorted the next way: Report.UserSortUrl plus rs:SortId, rs:SortDirection
		// and rs:SortState (the sorts already applied). A shift-click adds rs:SortAdditive=true, to
		// add the sort to those rather than replace them. Null when the textbox has no usable UserSort.
		private string UserSortLink(Textbox tb)
		{
			UserSort us = tb.UserSort;
			if (us == null || us.SortExpression == null || tb.Name == null)
				return null;

			string key = us.Key;
			UserSortState state = r.UserSort;
			UserSortDirection current = state?.GetDirection(key) ?? UserSortDirection.None;
			UserSortDirection next = current == UserSortDirection.Ascending ? UserSortDirection.Descending : UserSortDirection.Ascending;

			string url = r.UserSortUrl ?? "";
			var href = new StringBuilder(url);
			if (url.IndexOf('?') < 0)
				href.Append('?');
			else if (!url.EndsWith("?") && !url.EndsWith("&"))
				href.Append('&');
			href.Append(UserSortState.SortIdParameter).Append('=').Append(Uri.EscapeDataString(key));
			href.Append('&').Append(UserSortState.SortDirectionParameter).Append('=').Append(next.ToString());
			string sorted = state?.ToString();
			if (!string.IsNullOrEmpty(sorted))
				href.Append('&').Append(UserSortState.SortStateParameter).Append('=').Append(Uri.EscapeDataString(sorted));

			string glyph, label;
			switch (current)
			{
				case UserSortDirection.Ascending:
					glyph = "&#x25B2;";		// up triangle
					label = "Sorted ascending; sort descending";
					break;
				case UserSortDirection.Descending:
					glyph = "&#x25BC;";		// down triangle
					label = "Sorted descending; sort ascending";
					break;
				default:
					glyph = "&#x21C5;";		// up and down arrows
					label = "Sort ascending";
					break;
			}

			return string.Format(
				"<a class=\"rdl-usersort\" data-sort-direction=\"{0}\" href=\"{1}\" title=\"{2}\" aria-label=\"{2}\" style=\"text-decoration:none;margin-left:0.3em\""
				+ " onclick=\"if(event.shiftKey){{location.href=this.href+'&amp;{3}=true';return false;}}\">{4}</a>",
				current.ToString().ToLowerInvariant(), System.Net.WebUtility.HtmlEncode(href.ToString()), label,
				UserSortState.SortAdditiveParameter, glyph);
		}

		private string Bookmark(string bm, string t)
		{
			if (bm == null)
				return t;

			return String.Format("<div id=\"{0}\">{1}</div>", bm, t);
		}

		// Generate the CSS styles and put them in the header
		private void CssGenerate(TextWriter ftw)
		{
			if (_styles.Count <= 0)
				return;

			if (!_Asp)
				ftw.WriteLine("<style type='text/css'>");

			// Browsers default <th> to center-aligned text, but the RDL's "General" alignment
			// (used whenever a cell has no explicit TextAlign, header or not) means left for
			// text - which is how the PDF renderer draws it and how <td> already behaves with
			// no CSS at all. Cells with an explicit TextAlign still win: an id-qualified rule
			// like "th#cssN {text-align:Center;}" is more specific than this bare-element rule.
			ftw.WriteLine("th {text-align: left;}");

			// Browsers also default <body> to a non-zero margin, which offsets every item
			// positioned via "position: absolute; left: 0; top: 0;" away from the page edge.
			// The PDF renderer has no such default, so a report item designed to bleed to the
			// edge of the page (e.g. Top/Left 0 with Width equal to PageWidth) renders inset
			// from the edge in HTML unless that default margin is reset.
			ftw.WriteLine("body {margin: 0; padding: 0;}");

			// The entire report body is wrapped in a plain, unstyled <table> purely so its
			// single cell can host the "position: relative;" div that every report item is
			// absolutely positioned against. Browsers default <table> to a 2px border-spacing
			// and <td>/<th> to a small default padding, both of which shift that div (and so
			// every item positioned relative to it) away from the page edge just like the
			// <body> margin did. Explicit per-cell padding from the RDL (always emitted, even
			// as "0pt" - see Style.GetCSS) still overrides this default.
			ftw.WriteLine("table {border-spacing: 0;} td, th {padding: 0; margin: 0;}");

			foreach (CssCacheEntry cce in _styles.Values)
			{
				int i = cce.Css.IndexOf('{');
				if (cce.Name.IndexOf('#') >= 0)
					ftw.WriteLine("{0} {1}", cce.Name, cce.Css.Substring(i));
				else
					ftw.WriteLine(".{0} {1}", cce.Name, cce.Css.Substring(i));
			}

			if (!_Asp)
				ftw.WriteLine("</style>");
		}

		private async ValueTask<string> CssAdd(Style s, ReportLink rl, Row row)
		{
			return await CssAdd(s, rl, row, false, float.MinValue, float.MinValue).ConfigureAwait(false);
		}
		
		private async ValueTask<string> CssAdd(Style s, ReportLink rl, Row row, bool bForceRelative)
		{
			return await CssAdd(s, rl, row, bForceRelative, float.MinValue, float.MinValue).ConfigureAwait(false);
		}
		private async ValueTask<string> CssAdd(Style s, ReportLink rl, Row row, bool bForceRelative, float h, float w)
		{
			string css;
			string prefix = CssPrefix(s, rl);
			if (_Asp && prefix == "table#")
				bForceRelative = true;

			string position = await CssPosition(rl, row, bForceRelative, h, w).ConfigureAwait(false);

			// A constant style with no positioning (every table cell) always gives the same css, so the class
			// name is remembered per (style, item) and the long css string is not rebuilt and hashed per cell.
			bool constantCss = s != null && position.Length == 0 && s.ConstantStyle;
			if (constantCss && _constantCssNames.TryGetValue((s, rl), out string known))
				return known;

			if (s != null)
				css = prefix + "{" + position + await s.GetCSS(r, row, true).ConfigureAwait(false) + "}";
			else if (rl is Table || rl is Matrix)
				css = prefix + "{" + position + "border-collapse:collapse;}";
			else
				css = prefix + "{" + position + "}";

			CssCacheEntry cce = (CssCacheEntry) _styles[css];
			if (cce == null)
			{
				string name = prefix + this.Prefix + "css" + cssId++.ToString();
				cce = new CssCacheEntry(css, name);
				_styles.Add(cce.Css, cce);
			}

			int i = cce.Name.IndexOf('#');
			string result = i > 0 ? cce.Name.Substring(i+1) : cce.Name;
			if (constantCss)
				_constantCssNames[(s, rl)] = result;
			return result;
		}

		// css class names of items with a constant style and no positioning; per render, so no locking
		private readonly System.Collections.Generic.Dictionary<(Style, ReportLink), string> _constantCssNames = new System.Collections.Generic.Dictionary<(Style, ReportLink), string>();

		// The body and each rectangle lay their items out as a CSS grid whose lines are the items' design
		// edges, with every row allowed to grow: a data region that renders taller than it was drawn pushes
		// the items below it down, as the paginated renderers and SSRS do. Absolute positioning at the
		// design Top (the previous approach) stacked the items below a grown table on top of its rows.
		private sealed class GridLayout
		{
			private readonly System.Collections.Generic.List<float> _rows = new System.Collections.Generic.List<float>();
			private readonly System.Collections.Generic.List<float> _cols = new System.Collections.Generic.List<float>();
			private readonly System.Collections.Generic.Dictionary<ReportItem, (int RowStart, int RowEnd, int ColStart, int ColEnd)> _cells =
				new System.Collections.Generic.Dictionary<ReportItem, (int, int, int, int)>();
			private int _rowTracks;
			private int _colTracks;

			// Edges closer than this are one grid line. Report designers rarely align items exactly:
			// an item drawn half a point into the one above it would otherwise share a (growing) track
			// with it and be drawn over its last half point of growth instead of after it.
			private const float SnapPoints = 1.5f;

			internal GridLayout(Report rpt, ReportItems items)
			{
				var tops = new System.Collections.Generic.SortedSet<float> { 0 };
				var lefts = new System.Collections.Generic.SortedSet<float> { 0 };
				foreach (ReportItem ri in items.Items)
				{
					var (top, bottom, left, right) = Edges(rpt, ri);
					tops.Add(top); tops.Add(bottom);
					lefts.Add(left); lefts.Add(right);
				}
				Snap(tops, _rows);
				Snap(lefts, _cols);
				_rowTracks = _rows.Count - 1;
				_colTracks = _cols.Count - 1;
				foreach (ReportItem ri in items.Items)
				{
					var (top, bottom, left, right) = Edges(rpt, ri);
					// Grid lines are 1-based; an item with no height or width still occupies one track.
					int rs = Line(_rows, top), re = Line(_rows, bottom);
					int cs = Line(_cols, left), ce = Line(_cols, right);
					if (re == rs) re++;
					if (ce == cs) ce++;
					_rowTracks = Math.Max(_rowTracks, re - 1);
					_colTracks = Math.Max(_colTracks, ce - 1);
					_cells[ri] = (rs, re, cs, ce);
				}
			}

			private static void Snap(System.Collections.Generic.SortedSet<float> edges, System.Collections.Generic.List<float> lines)
			{
				foreach (float edge in edges)
				{
					if (lines.Count == 0 || edge - lines[lines.Count - 1] > SnapPoints)
						lines.Add(edge);
				}
			}

			// The 1-based grid line nearest the edge.
			private static int Line(System.Collections.Generic.List<float> lines, float edge)
			{
				int nearest = 0;
				for (int i = 1; i < lines.Count; i++)
				{
					if (Math.Abs(lines[i] - edge) < Math.Abs(lines[nearest] - edge))
						nearest = i;
				}
				return nearest + 1;
			}

			private static (float Top, float Bottom, float Left, float Right) Edges(Report rpt, ReportItem ri)
			{
				float top = ri.Top == null ? 0 : ri.Top.Points;
				float left = ri.LeftCalc(rpt);
				return (top, top + (ri.Height == null ? 0 : ri.Height.Points), left, left + ri.WidthOrOwnerWidth(rpt));
			}

			internal string Placement(ReportItem ri)
			{
				var c = _cells[ri];
				return string.Format(NumberFormatInfo.InvariantInfo, "grid-row: {0} / {1}; grid-column: {2} / {3}; ", c.RowStart, c.RowEnd, c.ColStart, c.ColEnd);
			}

			// Columns are the design widths; rows are the design heights at least, so a region that renders
			// shorter than it was drawn leaves the space the designer left, as SSRS does.
			internal string Template()
			{
				var sb = new StringBuilder("display: grid; align-content: start; justify-content: start; grid-template-columns:");
				for (int i = 0; i < _colTracks; i++)
					sb.AppendFormat(NumberFormatInfo.InvariantInfo, " {0:0.###}pt", Track(_cols, i));
				sb.Append("; grid-template-rows:");
				for (int i = 0; i < _rowTracks; i++)
					sb.AppendFormat(NumberFormatInfo.InvariantInfo, " minmax({0:0.###}pt, auto)", Track(_rows, i));
				sb.Append("; ");
				return sb.ToString();
			}

			private static float Track(System.Collections.Generic.List<float> lines, int i)
				=> i + 1 < lines.Count ? lines[i + 1] - lines[i] : 0;
		}

		private readonly System.Collections.Generic.Dictionary<ReportItems, GridLayout> _grids = new System.Collections.Generic.Dictionary<ReportItems, GridLayout>();

		private GridLayout GridFor(ReportItems items)
		{
			if (!_grids.TryGetValue(items, out GridLayout grid))
				_grids[items] = grid = new GridLayout(r, items);
			return grid;
		}

		// The body, and a rectangle outside any table or matrix cell, lay their items out as a grid. Page
		// headers and footers keep absolute positioning: they are fixed-height and clipped, so nothing in
		// them grows. A rectangle in a cell keeps its table markup, as its items are not positioned at all.
		private static bool IsGridContainer(ReportItems items)
		{
			if (items == null)
				return false;
			if (items.Parent is Body)
				return true;
			if (!(items.Parent is Rectangle))
				return false;
			for (ReportLink p = items.Parent.Parent; p != null; p = p.Parent)
			{
				if (p is TableCell || p is RowGrouping || p is MatrixCell || p is ColumnGrouping || p is Corner)
					return false;
			}
			return true;
		}

		private GridLayout GridContaining(ReportItem ri)
			=> ri.Parent is ReportItems items && IsGridContainer(items) ? GridFor(items) : null;

		private async ValueTask<string> CssPosition(ReportLink rl,Row row, bool bForceRelative, float h, float w)
		{
			if (!(rl is ReportItem))		// if not a report item then no position
				return "";

			// no positioning within a table
			for (ReportLink p=rl.Parent; p != null; p=p.Parent)
			{
				if (p is TableCell)
					return "";
				if (p is RowGrouping ||
					p is MatrixCell ||
					p is ColumnGrouping ||
					p is Corner)
				{
					StringBuilder sb2 = new StringBuilder();
					if (h != float.MinValue)
						sb2.AppendFormat(NumberFormatInfo.InvariantInfo, "height: {0}pt; ", h);
					if (w != float.MinValue)
						sb2.AppendFormat(NumberFormatInfo.InvariantInfo, "width: {0}pt; ", w);
					return sb2.ToString();
				}
			}

			// TODO: optimize by putting this into ReportItem and caching result???
			ReportItem ri = (ReportItem) rl;

			StringBuilder sb = new StringBuilder();

			GridLayout grid = GridContaining(ri);
			if (grid != null)
			{
				if (ri is List)
				{
					// Every entry of a list shares this css, so the entries flow inside the wrapper ListStart
					// placed on the grid; the list's own height keeps the entries from collapsing.
					sb.AppendFormat(NumberFormatInfo.InvariantInfo, "position: relative; height: {0}pt; ", await ((List)ri).HeightOfList(r, GetGraphics, row).ConfigureAwait(false));
					return sb.ToString();
				}
				sb.Append(grid.Placement(ri));
				if (!(ri is Matrix || ri is Image || ri is Chart) && ri.Width != null)
					sb.AppendFormat(NumberFormatInfo.InvariantInfo, "width: {0}; ", ri.Width.CSS);
				if (ri is Rectangle)
				{
					// A rectangle grows with its items (it is a grid itself); its design height is the minimum.
					if (ri.Height != null)
						sb.AppendFormat(NumberFormatInfo.InvariantInfo, "min-height: {0}; ", ri.Height.CSS);
				}
				else if (!(ri is Matrix || ri is Table || ri is Image || ri is Chart) && ri.Height != null)
					sb.AppendFormat(NumberFormatInfo.InvariantInfo, "height: {0}; ", ri.Height.CSS);
				return sb.ToString();
			}

			if (ri.Left != null && ri.Left.Size > 0)
			{
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "left: {0}; ", ri.Left.CSS);
			}
            if (ri is Matrix || ri is Image || ri is Chart)
            { }
            else 
            {
				if (ri.Width != null)
					sb.AppendFormat(NumberFormatInfo.InvariantInfo, "width: {0}; ", ri.Width.CSS);
			}
            if (ri.Top != null && ri.Top.Size > 0)
			{
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "top: {0}pt; ", ri.Gap(this.r));
			}
			if (ri is List)
			{
				List l = ri as List;
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "height: {0}pt; ", await l.HeightOfList(r, GetGraphics,row).ConfigureAwait(false));
			}
			else if (ri is Matrix || ri is Table || ri is Image || ri is Chart)
			{}
			else if (ri.Height != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "height: {0}; ", ri.Height.CSS);

			if (sb.Length > 0)
			{
				if (bForceRelative)
					sb.Insert(0, "position: relative; ");
				else
					sb.Insert(0, "position: absolute; ");
			}

			return sb.ToString();
		}

		private Graphics GetGraphics
		{
			get 
			{
				if (_g == null)
				{
					_bm = new Bitmap(10, 10);
					_g = Graphics.FromImage(_bm);
				}
				return _g;
			}
		}

		private string CssPrefix(Style s, ReportLink rl)
		{
			string cssPrefix=null;
			ReportLink p;

			if (rl is Rectangle rect)
			{
				cssPrefix = IsGridContainer(rect.ReportItems) ? "div#" : "table#";
			}
			else if (rl is Table || rl is Matrix)
			{
				cssPrefix = "table#";
			}
			else if (rl is Body)
			{
				cssPrefix = "body#";
			}
			else if (rl is Line)
			{
				cssPrefix = "table#";
			}
			else if (rl is List)
			{
				cssPrefix = "";
			}
			else if (rl is Subreport)
			{
				cssPrefix = "";
			}
			else if (rl is Chart)
			{	
				cssPrefix = "";
			}
			if (cssPrefix != null)
				return cssPrefix;

			// now find what the style applies to
			for (p=rl.Parent; p != null; p=p.Parent)
			{
				if (p is TableCell)
				{
					bool bHead = false;
					ReportLink p2;
					for (p2=p.Parent; p2 != null; p2=p2.Parent)
					{
						Type t2 = p2.GetType();
						if (t2 == typeof(Header))
						{
							if (p2.Parent is Table)
								bHead=true;
							break;
						}
					}
					if (bHead)
						cssPrefix = "th#";
					else
						cssPrefix = "td#";
					break;
				}
				else if (p is RowGrouping ||
					p is MatrixCell ||
					p is ColumnGrouping ||
					p is Corner)
				{
					cssPrefix = "td#";
					break;
				}
			}

			return cssPrefix == null? "": cssPrefix;
		}

		public async Task End()
		{
			string bodyCssId;
			if (r.ReportDefinition.Body != null)
				bodyCssId = await CssAdd(r.ReportDefinition.Body.Style, r.ReportDefinition.Body, null).ConfigureAwait(false);		// add the style for the body
			else
				bodyCssId = null;

			TextWriter ftw = _sg.GetTextWriter();	// the final text writer location

			if (_Asp)
			{
				// do any required JavaScript
				StringWriter sw = new StringWriter();
				ScriptGenerate(sw);
				_JavaScript = sw.ToString();
				sw.Close();
				// do any required CSS
				sw = new StringWriter();
				CssGenerate(sw);
				_CSS = sw.ToString();
				sw.Close();
			}
			else
            {
                ftw.WriteLine("<!DOCTYPE html>");
				ftw.WriteLine("<html>");

				// handle the <head>: description, javascript and CSS goes here
				ftw.WriteLine("<head>");
                ftw.WriteLine("<meta charset=\"utf-8\">");

				ScriptGenerate(ftw);
				CssGenerate(ftw);

				if (r.Description != null)	// Use description as title if provided
					ftw.WriteLine(string.Format(@"<title>{0}</title>", XmlUtil.XmlAnsi(r.Description)));

				ftw.WriteLine(@"</head>");
			}

			// Always want an HTML body - even if report doesn't have a body stmt
			if (!this._Asp)
				ftw.Write(bodyCssId != null ? string.Format("<body id='{0}'>", bodyCssId) : "<body>");
			if (_map != null && _map.Count > 0)
				_map.Write(ftw);		// the table of contents goes before the report
			if (this._Asp)
				ftw.WriteLine("<table style=\"position: relative;\">");
			else
				ftw.WriteLine("<table>");

			foreach (ReadOnlyMemory<char> chunk in tw.GetStringBuilder().GetChunks())	// not copied into one (large object heap) string first
				ftw.Write(chunk.Span);

			if (this._Asp)
				ftw.WriteLine(@"</table>");
			else
				ftw.WriteLine(@"</table></body></html>");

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
			return;
		}

		// Body: main container for the report
		public void BodyStart(Body b)
		{
			if (b.ReportItems != null && b.ReportItems.Items.Count > 0)
				tw.WriteLine("<tr><td><div style=\"POSITION: relative; {0}\">", GridFor(b.ReportItems).Template());
		}

		public void BodyEnd(Body b)
		{
			if (b.ReportItems != null && b.ReportItems.Items.Count > 0)
				tw.WriteLine("</div></td></tr>");
		}
		
		public void PageHeaderStart(PageHeader ph)
		{
			if (ph.ReportItems != null && ph.ReportItems.Items.Count > 0)
				tw.WriteLine("<tr><td><div style=\"overflow: clip; POSITION: relative; HEIGHT: {0};\">", ph.Height.CSS);
		}

		public void PageHeaderEnd(PageHeader ph)
		{
			if (ph.ReportItems != null && ph.ReportItems.Items.Count > 0)
				tw.WriteLine("</div></td></tr>");
		}
		
		public void PageFooterStart(PageFooter pf)
		{
			if (pf.ReportItems != null && pf.ReportItems.Items.Count > 0)
				tw.WriteLine("<tr><td><div style=\"overflow: clip; POSITION: relative; HEIGHT: {0};\">", pf.Height.CSS);
		}

		public void PageFooterEnd(PageFooter pf)
		{
			if (pf.ReportItems != null && pf.ReportItems.Items.Count > 0)
				tw.WriteLine("</div></td></tr>");
		}

		public async Task Textbox(Textbox tb, string t, Row row)
		{
            if (await tb.IsHtml(r, row).ConfigureAwait(false))		// we leave the text as is (except to handle unicode) when request is to treat as html
            {                               //   this can screw up the generated HTML if not properly formed HTML
                t = XmlUtil.HtmlAnsi(t);
            }
            else
            {									
				// make all the characters browser readable
				t = XmlUtil.XmlAnsi(t);
				t = t.Replace("\r\n", "<br/>").Replace("\r", "<br/>").Replace("\n", "<br/>");

				// handle any specified bookmark
				t = Bookmark(await tb.BookmarkValue(r, row).ConfigureAwait(false), t);

				// handle any specified actions
				t = await Action(tb.Action, row, t, await tb.ToolTipValue(r, row).ConfigureAwait(false)).ConfigureAwait(false);
			}
			// an interactive sort header: its text, then the sort link (not inside an action's link)
			string sortLink = UserSortLink(tb);
			if (sortLink != null)
				t = t + sortLink;

			// a document-map label points at the text: the anchor goes inside the cell or box with it
			string anchorId = await DocumentMapAnchorId(tb, row).ConfigureAwait(false);
			if (anchorId != null)
				t = string.Format("<a id='{0}'></a>", anchorId) + t;

			// determine if we're in a tablecell
			Type tp = tb.Parent.Parent.GetType();
			bool bCell;
			if (tp == typeof(TableCell) ||
				tp == typeof(Corner) ||
				tp == typeof(DynamicColumns) ||
				tp == typeof(DynamicRows) ||
				tp == typeof(StaticRow) ||
				tp == typeof(StaticColumn) ||
				tp == typeof(Subtotal) ||
				tp == typeof(MatrixCell))
				bCell = true;
			else
				bCell = false;

			// A rectangle outside a cell is a grid (see GridLayout); only the table-markup rectangle wraps its items in cells.
			bool bRectangleCell = tp == typeof(Rectangle) && !IsGridContainer((ReportItems)tb.Parent);
			if (bRectangleCell)
				tw.Write("<td>");

			if (bCell)
			{	// The cell has the formatting for this text
				if (t == "")
					tw.Write("<br />");		// must have something in cell for formating
				else
					tw.Write(t);
			}
			else
			{	// Formatting must be specified
				string cssName = await CssAdd(tb.Style, tb, row).ConfigureAwait(false);	// get the style name for this item

				tw.Write("<div class='{0}'>{1}</div>", cssName, t);
			}

			if (bRectangleCell)
				tw.Write("</td>");
		}

		public async Task DataRegionNoRows(DataRegion d, string noRowsMsg)			// no rows in table
		{
			if (noRowsMsg == null)
				noRowsMsg = "";
			if (_map != null)	// the message is what the data region's label points at
			{
				string anchorId = await DocumentMapAnchorId(d, null, false).ConfigureAwait(false);
				if (anchorId != null)
					noRowsMsg = string.Format("<a id='{0}'></a>", anchorId) + noRowsMsg;
			}

			bool bTableCell = d.Parent.Parent.GetType() == typeof(TableCell);

			if (bTableCell)
			{
				if (noRowsMsg == "")
					tw.Write("<br />");
				else
					tw.Write(noRowsMsg);
			}
			else
			{
				string cssName = await CssAdd(d.Style, d, null).ConfigureAwait(false);	// get the style name for this item
				tw.Write("<div class='{0}'>{1}</div>", cssName, noRowsMsg);
			}
			return;
		}

		// Lists
		public async Task<bool> ListStart(List l, Row r)
		{
			if (_map != null)
				await _map.BeginItem(this.r, l, r).ConfigureAwait(false);
			// identifiy reportitem it if necessary
			string bookmark = await l.BookmarkValue(this.r, r).ConfigureAwait(false);
			if (bookmark != null)	//
				tw.WriteLine("<div id=\"{0}\">", bookmark);		// can't use the table id since we're using for css style
			GridLayout grid = GridContaining(l);
			if (grid != null)		// the entries flow inside this wrapper, which takes the list's place on the grid
				tw.WriteLine("<div style=\"{0}\">", grid.Placement(l));
			return true;
		}

		public async Task ListEnd(List l, Row r)
		{
			if (GridContaining(l) != null)
				tw.WriteLine("</div>");
			string bookmark = await l.BookmarkValue(this.r, r).ConfigureAwait(false);
			if (bookmark != null)
				tw.WriteLine("</div>");
			_map?.End();
		}

		public async Task ListEntryBegin(List l, Row r)
		{
			string cssName = await CssAdd(l.Style, l, r, true).ConfigureAwait(false);	// get the style name for this item; force to be relative
			tw.WriteLine();
			tw.WriteLine("<div class={0}>", cssName);
			if (_map != null)	// an entry of a grouped list is an instance of its group
				await _map.BeginGroup(this.r, l.Grouping, r).ConfigureAwait(false);
		}

		public void ListEntryEnd(List l, Row r)
		{
			_map?.End();
			tw.WriteLine();
			tw.WriteLine("</div>");
		}

		// Tables					// Report item table
		public async Task<bool> TableStart(Table t, Row row)
		{
			if (_map != null)
				await _map.BeginItem(r, t, row).ConfigureAwait(false);
			string cssName = await CssAdd(t.Style, t, row).ConfigureAwait(false);	// get the style name for this item

			// Determine if report custom defn want this table to be sortable
			if (IsTableSortable(t))
			{
				this.bScriptTableSort = true;
			}

			string bookmark = await t.BookmarkValue(r, row).ConfigureAwait(false);
			if (bookmark != null)
				tw.WriteLine("<div id=\"{0}\">", bookmark);		// can't use the table id since we're using for css style

			// Calculate the width of all the columns
			int width = await t.WidthInPixels(r, row).ConfigureAwait(false);
			if (width <= 0)
				tw.WriteLine("<table id='{0}'>", cssName);
			else
				tw.WriteLine("<table id='{0}' width={1}>", cssName, width);

			return true;
		}

		public bool IsTableSortable(Table t)
		{
			if (t.TableGroups != null || t.Details == null || 
				t.Details.TableRows == null || t.Details.TableRows.Items.Count != 1)		
				return false;	// can't have tableGroups; must have 1 detail row

			// A UserSort on any of its textboxes sorts it on the server instead (#636): the
			// client-side sort from the Custom element is only the fallback for tables without one.
			if (HasUserSort(t))
				return false;

			// Determine if report custom defn want this table to be sortable
			bool bReturn = false;
			if (t.Custom != null)
			{
				// Loop thru all the child nodes
				foreach(XmlNode xNodeLoop in t.Custom.CustomXmlNode.ChildNodes)
				{
					if (xNodeLoop.Name == "HTML")
					{
						if (xNodeLoop.LastChild.InnerText.ToLower() == "true")
						{
							bReturn = true;
						}
						break;
					}
				}
			}
			return bReturn;
		}

		// True when a textbox in the table has a UserSort.
		static bool HasUserSort(Table t)
		{
			var sorts = t.OwnerReport.UserSorts;
			if (sorts == null)
				return false;
			foreach (UserSort us in sorts)
			{
				if (us.SortExpression != null && UserSort.RegionOf(us.Textbox) == t)
					return true;
			}
			return false;
		}

		public async Task TableEnd(Table t, Row row)
		{
			string bookmark = await t.BookmarkValue(r, row).ConfigureAwait(false);
			if (bookmark != null)
				tw.WriteLine("</div>"); 
			tw.WriteLine("</table>");
			_map?.End();
			return;
		}
 
		public void TableBodyStart(Table t, Row row)
		{
			tw.WriteLine("<tbody>");
		}

		public void TableBodyEnd(Table t, Row row)
		{
			tw.WriteLine("</tbody>");
		}

		public void TableFooterStart(Footer f, Row row)
		{
			tw.WriteLine("<tfoot>");
		}

		public void TableFooterEnd(Footer f, Row row)
		{
			tw.WriteLine("</tfoot>");
		}

		public void TableHeaderStart(Header h, Row row)
		{
			tw.WriteLine("<thead>");
		}

		public void TableHeaderEnd(Header h, Row row)
		{
			tw.WriteLine("</thead>");
		}

		public async Task TableRowStart(TableRow tr, Row row)
		{
			if (_map != null)	// the groups begun since the last row take their labels from this one
				await _map.ResolveGroups(r, row).ConfigureAwait(false);
			tw.Write("\t<tr");
			ReportLink rl = tr.Parent.Parent;
			Visibility v=null;
			Row visibilityRow = row;	// the record Hidden is evaluated on
			Textbox togText=null;		// holds the toggle text box if any
			if (rl is Details)
			{
				Details d = (Details) rl;
				v = d.Visibility;
				togText = d.ToggleTextbox;
			}
			else if (rl.Parent is TableGroup)
			{
				TableGroup tg = (TableGroup) rl.Parent;
				v = tg.Visibility;
				togText = tg.ToggleTextbox;
				if (v != null)
					visibilityRow = tg.FirstRow(this.r, row);
			}

			StringBuilder rowStyle = new StringBuilder();
			if (tr.Height != null)
				rowStyle.AppendFormat(NumberFormatInfo.InvariantInfo, "height: {0};", tr.Height.CSS);

			if (v != null &&
				v.Hidden != null)
			{
				bool bHide = await v.Hidden.EvaluateBoolean(r, visibilityRow).ConfigureAwait(false);
				if (bHide)
					rowStyle.Append("display:none;");
			}

			if (rowStyle.Length > 0)
				tw.Write(" style=\"{0}\"", rowStyle.ToString());

			if (togText != null && togText.Name != null)
			{
				string name = togText.Name.Nm + "_" + togText.RunCount(this.r).ToString();
				tw.Write(" id='{0}'", name);
			}

			tw.Write(">");
		}

		public void TableRowEnd(TableRow tr, Row row)
		{
			tw.WriteLine("</tr>");
		}

		public async Task TableCellStart(TableCell t, Row row)
		{
			string cellType = t.InTableHeader? "th": "td";

			ReportItem r = t.ReportItems.Items[0];

			string cssName = await CssAdd(r.Style, r, row).ConfigureAwait(false);	// get the style name for this item

			tw.Write("<{0} id='{1}'", cellType, cssName);

			// calculate width of column
			if (t.InTableHeader && t.OwnerTable.TableColumns != null)
			{
				// Calculate the width across all the spanned columns
				int width = 0;
				for (int ci=t.ColIndex; ci < t.ColIndex + t.ColSpan; ci++)
				{
					TableColumn tc = t.OwnerTable.TableColumns.Items[ci] as TableColumn;
					if (tc != null && tc.Width != null)
						width += tc.Width.PixelsX;
				}
				if (width > 0)
					tw.Write(" width={0}", width);
			}

			if (t.ColSpan > 1)
				tw.Write(" colspan={0}", t.ColSpan);
			if (t.RowSpan > 1)
				tw.Write(" rowspan={0}", t.RowSpan);

			Textbox tb = r as Textbox;
			if (tb != null &&				// have textbox
				tb.IsToggle &&				//   and its a toggle
				tb.Name != null)			//   and need name as well
			{
				int groupNestCount = t.OwnerTable.GetGroupNestCount(this.r);
				if (groupNestCount > 0) // anything to toggle?
				{
					string name = tb.Name.Nm + "_" + (tb.RunCount(this.r)+1).ToString();
					bScriptToggle = true;

					// need both hand and pointer because IE and Firefox use different names
					tw.Write(" onClick=\"hideShow(this, {0}, '{1}')\" onMouseOver=\"style.cursor ='hand';style.cursor ='pointer'\">", groupNestCount, name);
                    tw.Write("<img class='toggle' src=\"plus.gif\" align=\"top\"/>");
				}
				else
                    tw.Write("<img src=\"empty.gif\" align=\"top\"/>");
			}
			else
				tw.Write(">");

			if (t.InTableHeader)
			{	
				// put the second half of the sort tags for the column; if needed
				// first half ---- <a href="#" onclick="sort_table(this,sort_cmp_string,1,0);return false;">
				// next half follows text  ---- <span class="sortarrow">&nbsp;&nbsp;&nbsp;</span></a></th>

				string sortcmp = SortType(t, tb);	// obtain the sort type
				if (sortcmp != null)				// null if sort not needed
				{
					int headerRows, footerRows;
					headerRows = t.OwnerTable.Header.TableRows.Items.Count;	// since we're in header we know we have some rows
					if (t.OwnerTable.Footer != null &&
						t.OwnerTable.Footer.TableRows != null)
						footerRows = t.OwnerTable.Footer.TableRows.Items.Count;
					else
						footerRows = 0;
					tw.Write("<a href=\"#\" title='Sort' onclick=\"sort_table(this,{0},{1},{2});return false;\">",sortcmp, headerRows, footerRows);
				}
			}

			return;
		}

		private string SortType(TableCell tc, Textbox tb)
		{
			// return of null means don't sort
			if (tb == null || !IsTableSortable(tc.OwnerTable))
				return null;

			// default is true if table is sortable;
			//   but user may place override on Textbox custom tag
			if (tb.Custom != null)
			{
				// Loop thru all the child nodes
				foreach(XmlNode xNodeLoop in tb.Custom.CustomXmlNode.ChildNodes)
				{
					if (xNodeLoop.Name == "HTML")
					{
						if (xNodeLoop.LastChild.InnerText.ToLower() == "false")
						{
							return null;
						}
						break;
					}
				}
			}

			// Must find out the type of the detail column
			Details d = tc.OwnerTable.Details;
			if (d == null)
				return null;
			TableRow tr = d.TableRows.Items[0] as TableRow;
			if (tr == null)
				return null;
			TableCell dtc = tr.TableCells.Items[tc.ColIndex] as TableCell;
			if (dtc == null)
				return null;
			Textbox dtb = dtc.ReportItems.Items[0] as Textbox;
			if (dtb == null)
				return null;

			string sortcmp;
			switch (dtb.Value.Type)
			{
				case TypeCode.DateTime:
					sortcmp = "sort_cmp_date";
					break;
				case TypeCode.Int16:
				case TypeCode.UInt16:
				case TypeCode.Int32:
				case TypeCode.UInt32:
				case TypeCode.Int64:
				case TypeCode.UInt64:
				case TypeCode.Decimal:
				case TypeCode.Single:
				case TypeCode.Double:
					sortcmp = "sort_cmp_number";
					break;
				case TypeCode.String:
					sortcmp = "sort_cmp_string";
					break;
				case TypeCode.Empty:	// Not a type we know how to sort
				default:		
					sortcmp = null;
					break;
			}

			return sortcmp;
		}

		public void TableCellEnd(TableCell t, Row row)
		{
			string cellType = t.InTableHeader? "th": "td";
			Textbox tb = t.ReportItems.Items[0] as Textbox;
			if (cellType == "th" && SortType(t, tb) != null)
			{	// put the second half of the sort tags for the column
				// first half ---- <a href="#" onclick="sort_table(this,sort_cmp_string,1,0);return false;">
				// next half follows text  ---- <span class="sortarrow">&nbsp;&nbsp;&nbsp;</span></a></th>
				tw.Write("<span class=\"sortarrow\">&nbsp;&nbsp;&nbsp;</span></a>");
			}

			tw.Write("</{0}>", cellType);
			return;
		}

        public async Task<bool> MatrixStart(Matrix m, MatrixCellEntry[,] matrix, Row r, int headerRows, int maxRows, int maxCols)				// called first
		{
			if (_map != null)
				await _map.BeginItem(this.r, m, r).ConfigureAwait(false);
			string bookmark = await m.BookmarkValue(this.r, r).ConfigureAwait(false);
			if (bookmark != null)
				tw.WriteLine("<div id=\"{0}\">", bookmark);		// can't use the table id since we're using for css style

			// output some of the table styles
			string cssName = await CssAdd(m.Style, m, r).ConfigureAwait(false);	// get the style name for this item

			tw.WriteLine("<table id='{0}'>", cssName);
			return true;
		}

		public void MatrixColumns(Matrix m, MatrixColumns mc)	// called just after MatrixStart
		{
		}

		public async Task MatrixCellStart(Matrix m, ReportItem ri, int row, int column, Row r, float h, float w, int colSpan)
		{
			if (ri == null)			// Empty cell?
			{
				if (_SkipMatrixCols == 0)
					tw.Write("<td>");
				_matrixRowGroupLabels.Push(-1);
				return;
			}

			_matrixRowGroupLabels.Push(_map == null ? -1 : await MatrixRowGroupStart(m, ri, r).ConfigureAwait(false));

			string cssName = await CssAdd(ri.Style, ri, r, false, h, w).ConfigureAwait(false);	// get the style name for this item

			await tw.WriteAsync($"<td id='{cssName}'").ConfigureAwait(false);
			if (colSpan != 1)
			{
				tw.Write(" colspan={0}", colSpan);
				_SkipMatrixCols=-(colSpan-1);	// start it as negative as indicator that we need this </td>
			}
			else
				_SkipMatrixCols=0;
			if (ri is Textbox)
			{
				Textbox tb = (Textbox) ri;
				if (tb.IsToggle && tb.Name != null)		// name is required for this
				{
					string name = tb.Name.Nm + "_" + (tb.RunCount(this.r)+1).ToString();

					bScriptToggle = true;	// we need to generate JavaScript in header
					// TODO -- need to calculate the hide count correctly
					tw.Write(" onClick=\"hideShow(this, {0}, '{1}')\" onMouseOver=\"style.cursor ='hand'\"", 0, name);
				}
			}

			tw.Write(">");
		}

		public Task MatrixCellEnd(Matrix m, ReportItem ri, int row, int column, Row r)
		{
			if (_matrixRowGroupLabels.Count > 0)
				_map?.DropPendingFrom(_matrixRowGroupLabels.Pop());
			if (_SkipMatrixCols == 0)
				tw.Write("</td>");
			else if (_SkipMatrixCols < 0)
			{
				tw.Write("</td>");
				_SkipMatrixCols = -_SkipMatrixCols;
			}
			else
				_SkipMatrixCols--;
			return Task.CompletedTask;
		}

		// Where a matrix row group label queued at each open matrix cell waits (-1 for none), so
		// one the cell wrote nothing for is dropped at its end. A stack: a cell can hold a matrix.
		readonly System.Collections.Generic.Stack<int> _matrixRowGroupLabels = new System.Collections.Generic.Stack<int>();

		// A 2005 matrix's dynamic row header cell is the start of an instance of its row grouping,
		// and r is the instance's first row: the instance's document-map label goes on what the
		// cell writes. Column groups are not in the document map (an instance of one runs down
		// every row), as in the paged document map. A Tablix run as a pivot is not handled here:
		// its row headers do not say which group they belong to.
		private async Task<int> MatrixRowGroupStart(Matrix m, ReportItem ri, Row r)
		{
			if (m is TablixPivot || m.RowGroupings == null)
				return -1;
			int labelledAbove = 0;
			foreach (RowGrouping rg in m.RowGroupings.Items)
			{
				Grouping g = rg.DynamicRows?.Grouping;
				if (g == null)
					continue;
				ReportItems header = rg.DynamicRows.ReportItems;
				if (header != null && header.Items.Count > 0 && header.Items[0] == ri)
					return await _map.RowGroupStart(this.r, g, labelledAbove, r).ConfigureAwait(false);
				if (g.Label != null)
					labelledAbove++;
			}
			return -1;
		}

		public void MatrixRowStart(Matrix m, int row, Row r)
		{
			tw.Write("\t<tr");

			tw.Write(">");
		}

		public void MatrixRowEnd(Matrix m, int row, Row r)
		{
			tw.WriteLine("</tr>");
		}

		public async Task MatrixEnd(Matrix m, Row r)				// called last
		{
			tw.Write("</table>");

			string bookmark = await m.BookmarkValue(this.r, r).ConfigureAwait(false);
			if (bookmark != null)
				tw.WriteLine("</div>");		
			_map?.End();
			return;
		}

		public async Task Chart(Chart c, Row r, ChartBase cb)
		{
			string relativeName;

			if (InlineImages)
			{
				using (var ms = new MemoryStream())
				{
					await cb.SaveAsync(this.r, ms, ImageFormat.Png).ConfigureAwait(false);
					relativeName = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
				}
			}
			else
			{
				Stream io = _sg.GetIOStream(out relativeName, "png");
				try
				{
					await cb.SaveAsync(this.r, io, ImageFormat.Png).ConfigureAwait(false);
				}
				finally
				{
					io.Flush();
					io.Close();
				}

				relativeName = FixupRelativeName(relativeName);
			}

			await WriteDocumentMapAnchor(c, r).ConfigureAwait(false);

			// Create syntax in a string buffer
			StringWriter sw = new StringWriter();

			string bookmark = await c.BookmarkValue(this.r, r).ConfigureAwait(false);
			if (bookmark != null)
				sw.WriteLine("<div id=\"{0}\">", bookmark);		// can't use the table id since we're using for css style

			string cssName = await CssAdd(c.Style, c, null).ConfigureAwait(false);	// get the style name for this item

			sw.Write("<img src=\"{0}\" class='{1}'", relativeName, cssName);
			string tooltip = await c.ToolTipValue(this.r, r).ConfigureAwait(false);
			if (tooltip != null)
				sw.Write(" alt=\"{0}\"", tooltip);
			if (c.Height != null)
				sw.Write(" height=\"{0}\"", c.Height.PixelsY.ToString());
			if (c.Width != null)
				sw.Write(" width=\"{0}\"", c.Width.PixelsX.ToString());
			sw.Write(">");
			if (bookmark != null)
				sw.Write("</div>");

			tw.Write(await Action(c.Action, r, sw.ToString(), tooltip).ConfigureAwait(false));
			
			return;
		}

		public async Task Image(Image i, Row r, string mimeType, Stream ioin)
        {
            string relativeName;
            string suffix;

            switch (mimeType)
            {
                case "image/bmp":
                    suffix = "bmp";
                    break;
                case "image/jpeg":
                    suffix = "jpeg";
                    break;
                case "image/gif":
                    suffix = "gif";
                    break;
                case "image/png":
                case "image/x-png":
                    suffix = "png";
                    break;
                default:
                    suffix = "unk";
                    break;
            }


            if (i.ImageSource == ImageSourceEnum.Embedded) // embedded image in html
            { 
                if (!string.IsNullOrWhiteSpace(i.EmbeddedImageData))
                {
                    relativeName = "data:" + mimeType + ";base64," + i.EmbeddedImageData;
                }
                else
                {
                    relativeName = "data:" + mimeType + ";base64," + await WriteImageToBase64String(ioin).ConfigureAwait(false);
                }
              
            }
            else if (InlineImages)
            {
                relativeName = "data:" + mimeType + ";base64," + await WriteImageToBase64String(ioin).ConfigureAwait(false);
            }
            else
            {
                relativeName = await WriteImageToFile(ioin, suffix).ConfigureAwait(false);
                relativeName = FixupRelativeName(relativeName);
            }

            // Create syntax in a string buffer
            StringWriter sw = new StringWriter();

            await WriteDocumentMapAnchor(i, r).ConfigureAwait(false);
            string bookmark = await i.BookmarkValue(this.r, r).ConfigureAwait(false);
            if (bookmark != null)
                sw.WriteLine("<div id=\"{0}\">", bookmark);     // we're using for css style

            string cssName = await CssAdd(i.Style, i, null).ConfigureAwait(false);    // get the style name for this item

            sw.Write("<img src=\"{0}\" class='{1}'", relativeName, cssName);

            string tooltip = await i.ToolTipValue(this.r, r).ConfigureAwait(false);
            if (tooltip != null)
                sw.Write(" alt=\"{0}\"", tooltip);
            int h = i.Height == null ? -1 : i.Height.PixelsY;
            int w = i.Width == null ? -1 : i.Width.PixelsX;
            switch (i.Sizing)
            {
                case ImageSizingEnum.AutoSize:
                    break;          // this is right
                case ImageSizingEnum.Clip:
                    break;          // not sure how to clip it    
                case ImageSizingEnum.Fit:
                    if (h > 0)
                        sw.Write(" height=\"{0}\"", h.ToString());
                    if (w > 0)
                        sw.Write(" width=\"{0}\"", w.ToString());
                    break;
                case ImageSizingEnum.FitProportional:
                    break;          // would have to create an image to handle this
            }

            sw.Write("/>");

            if (bookmark != null)
                sw.Write("</div>");

            tw.Write(await Action(i.Action, r, sw.ToString(), tooltip).ConfigureAwait(false));
        }

        private async Task<string> WriteImageToBase64String(Stream ioin)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                ioin.Position = 0;
                await ioin.CopyToAsync(ms).ConfigureAwait(false);
                byte[] imageBytes = ms.ToArray();
                return Convert.ToBase64String(imageBytes);
            }
        }

        private async Task<string> WriteImageToFile(Stream ioin, string suffix)
        {
            string relativeName;
            Stream io = _sg.GetIOStream(out relativeName, suffix);
            try
            {
                if (ioin.CanSeek)       // ioin.Length requires Seek support
                {
                    byte[] ba = new byte[ioin.Length];
                    ioin.ReadExactly(ba, 0, ba.Length);
                    io.Write(ba, 0, ba.Length);
                }
                else
                {
                    byte[] ba = new byte[1000];     // read a 1000 bytes at a time
                    while (true)
                    {
                        int length = ioin.Read(ba, 0, ba.Length);
                        if (length <= 0)
                            break;
                        io.Write(ba, 0, length);
                    }
                }
            }
            finally
            {
                await io.FlushAsync().ConfigureAwait(false);
                io.Close();
            }

            return relativeName;
        }

        public async Task Line(Line l, Row r)
		{
			bool bVertical;
			string t;
			if (l.Height == null || l.Height.PixelsY > 0)	// only handle horizontal rule
			{
				if (l.Width == null || l.Width.PixelsX > 0)	//    and vertical rules
					return;
				bVertical = true;
				t = "<TABLE style=\"border-collapse:collapse;BORDER-STYLE: none;WIDTH: {0}; POSITION: absolute; LEFT: {1}; TOP: {2}; HEIGHT: {3}; BACKGROUND-COLOR:{4};\"><TBODY><TR style=\"WIDTH:{0}\"><TD style=\"WIDTH:{0}\"></TD></TR></TBODY></TABLE>";
			}
			else
			{
				bVertical = false;			
				t = "<TABLE style=\"border-collapse:collapse;BORDER-STYLE: none;WIDTH: {0}; POSITION: absolute; LEFT: {1}; TOP: {2}; HEIGHT: {3}; BACKGROUND-COLOR:{4};\"><TBODY><TR style=\"HEIGHT:{3}\"><TD style=\"HEIGHT:{3}\"></TD></TR></TBODY></TABLE>";
			}

			string width, left, top, height, color;
			Style s = l.Style;

			left = l.Left == null? "0px": l.Left.CSS;
			top = l.Top == null? "0px": l.Top.CSS;

			if (bVertical)
			{
				height = l.Height == null? "0px": l.Height.CSS;
				// width comes from the BorderWidth
				if (s != null && s.BorderWidth != null && s.BorderWidth.Default != null)
					width = await s.BorderWidth.Default.EvaluateString(this.r, r).ConfigureAwait(false);
				else
					width = "1px";
			}
			else
			{
				width = l.Width == null? "0px": l.Width.CSS;
				// height comes from the BorderWidth
				if (s != null && s.BorderWidth != null && s.BorderWidth.Default != null)
					height = await s.BorderWidth.Default.EvaluateString(this.r, r).ConfigureAwait(false);
				else
					height = "1px";
			}

			if (s != null && s.BorderColor != null && s.BorderColor.Default != null)
				color = await s.BorderColor.Default.EvaluateString(this.r, r).ConfigureAwait(false);
			else
				color = "black";
			
			await WriteDocumentMapAnchor(l, r).ConfigureAwait(false);
			tw.WriteLine(t, width, left, top, height, color);
			return;
		}

		public async Task<bool> RectangleStart(Rdl.Rectangle rect, Row r)
		{
			if (_map != null)
				await _map.BeginItem(this.r, rect, r).ConfigureAwait(false);
			string cssName = await CssAdd(rect.Style, rect, r).ConfigureAwait(false);	// get the style name for this item

			string bookmark = await rect.BookmarkValue(this.r, r).ConfigureAwait(false);
			if (bookmark != null)
				tw.WriteLine("<div id=\"{0}\">", bookmark);		// can't use the table id since we're using for css style

			if (IsGridContainer(rect.ReportItems))
			{
				tw.WriteLine("<div id='{0}' style=\"{1}\">", cssName, GridFor(rect.ReportItems).Template());
				return true;
			}

			// Calculate the width of all the columns
			int width = rect.Width == null? -1: rect.Width.PixelsX;
			if (width < 0)
				tw.WriteLine("<table id='{0}'><tr>", cssName);
			else
				tw.WriteLine("<table id='{0}' width={1}><tr>", cssName, width);

			return true;
		}

		public async Task RectangleEnd(Rdl.Rectangle rect, Row r)
		{
			if (IsGridContainer(rect.ReportItems))
				tw.WriteLine("</div>");
			else
				tw.WriteLine("</tr></table>");
			string bookmark = await rect.BookmarkValue(this.r, r).ConfigureAwait(false);
			if (bookmark != null)
				tw.WriteLine("</div>"); 
			_map?.End();
			return;
		}

		// Subreport:  
		public async Task Subreport(Subreport s, Row r)
		{
			string cssName = await CssAdd(s.Style, s, r).ConfigureAwait(false);	// get the style name for this item

			tw.WriteLine("<div class='{0}'>", cssName);

			if (_map != null)	// what the subreport writes nests beneath its label
				await _map.BeginItem(this.r, s, r).ConfigureAwait(false);
            await s.ReportDefn.Run(this).ConfigureAwait(false);
			_map?.End();
			
			tw.WriteLine("</div>");
            return;
        }
		public void GroupingStart(Grouping g)			// called at start of grouping
		{
		}
		public void GroupingInstanceStart(Grouping g)	// called at start for each grouping instance
		{
			_map?.BeginGroup(g);
		}
		public void GroupingInstanceEnd(Grouping g)	// called at start for each grouping instance
		{
			_map?.End();
		}
		public void GroupingEnd(Grouping g)			// called at end of grouping
		{
		}
		public Task RunPages(Pages pgs)	// we don't have paging turned on for html
		{
            return Task.CompletedTask;
        }
	}
	

	class CssCacheEntry
	{
		string _Css;					// css 
		string _Name;					// name of entry

		public CssCacheEntry(string css, string name)
		{
			_Css = css;
			_Name = name;				
		}

		public string Css
		{
			get { return  _Css; }
			set { _Css = value; }
		}

		public string Name
		{
			get { return  _Name; }
			set { _Name = value; }
		}
	}
}
