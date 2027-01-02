

using System;
using System.Collections;
using System.Collections.Generic;
using Draw = Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Imaging;
using System.Text;
using System.IO;
using System.Net;
using Majorsilence.Reporting.RdlEngine.Resources;
using System.Net.Http;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl.Utility;

namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// PageTextHtml handles text that should to be formatted as HTML.  It only handles
    /// a subset of HTML (e.g. "<b>,<br>, ..."
    ///</summary>
    public class PageTextHtml : PageText, IEnumerable, ICloneable
	{
		List<PageItem> _items=null;
		Stack _StyleStack;				// work variable when processing styles
		float _TotalHeight=0;
		float _textWidth;				// the width inside the padding, which each line is aligned in
		float _blockLeft, _blockRight;	// the margins of the division being laid out, inside that width
		float _textLeft;				// where that width starts
		int _firstLineEnd;				// where the first line's items end in _items; 0 until it is laid out
		float _lineLeft;				// the current line's left inset (block or list)
		public PageTextHtml(string t) : base(t)
		{
		}

		/// <summary>
		/// How far apart a &lt;tab&gt;'s stops are: the box's own interval, which its plain text
		/// keeps too (Textbox.TabStopIntervalOf). The fixed default put a box that sets its
		/// own interval's tabs at other stops as html than as plain text.
		/// </summary>
		internal float TabStopInterval { get; set; } = Textbox.TabStopPoints;

		/// <summary>Whether its runs are measured with the font's pair kerning, as the PDF draws them (ReportDefn.Kerning).</summary>
		internal bool Kerning { get; set; }

		/// <summary>The characters no pair is kerned beside (ReportDefn.UnkernedCharacters); null kerns every pair.</summary>
		internal string UnkernedCharacters { get; set; }

		/// <summary>The units an inch has that its runs are placed in (ReportDefn.AdvanceUnitsPerInch); 0 places them by their drawn widths.</summary>
		internal int AdvanceUnitsPerInch { get; set; }

		/// <summary>The units its runs are kerned in a stretch at a time (ReportDefn.StretchKerningUnits); 0 kerns them pair by pair.</summary>
		internal int StretchKerningUnits { get; set; }

		/// <summary>How its lines break by the report's own widths, where the box asks for that; null otherwise.</summary>
		internal HtmlLineBreaks LineBreaks { get; set; }

		/// <summary>True for an HTML-marked run converted from RDL 2008+: do not fetch image sources.</summary>
		internal bool NoImageFetch { get; set; }

		/// <summary>
		/// Reset will force a recalculation of the embedded PageItems;
		/// </summary>
		public void Reset()
		{
			_items = null;
		}

		public float TotalHeight
		{
			get 
			{
				if (_items == null)
					throw new Exception(Strings.PageTextHtml_Error_BuildMethodMustCalledPriorTotalHeight);
				return _TotalHeight;
			}
		}

		public async Task Build(Draw.Graphics g)
		{
            Draw.Drawing2D.Matrix transform = g.Transform;
            try
            {
                g.ResetTransform();
                await BuildPrivate(g).ConfigureAwait(false);
            }
            finally
            {
                g.Transform = transform;
            }
            return;
        }

		private async Task BuildPrivate(Draw.Graphics g)
        {
            PageText model = new PageText("");
            model.AllowSelect = false;
            model.Page = this.Page;
			model.HyperLink=null;
			model.Tooltip=null;
			int fontSizeModel = 3;

			if (_items != null)		// this has already been built
				return;
            _items = new List<PageItem>();
			_StyleStack = new Stack();

			// The first item is always a text box with the border and background attributes
			PageText pt = new PageText("");
            pt.AllowSelect = true;                // This item represents HTML item for selection in RdlViewer
            pt.Page = this.Page;
            pt.HtmlParent = this;
			pt.X = this.X;
			pt.Y = this.Y;
			pt.H = this.H;
			pt.W = this.W;
			pt.CanGrow = false;
			pt.AllowOverflow = AllowOverflow;
			pt.SI = this.SI.Clone() as StyleInfo;
			pt.SI.PaddingBottom = pt.SI.PaddingLeft = pt.SI.PaddingRight = pt.SI.PaddingTop = 0;
			pt.SI.TextAlign = TextAlignEnum.Left;
			_items.Add(pt);

			// Now we create multiple items that represent what is in the box
			PageTextHtmlLexer hl = new PageTextHtmlLexer(this.Text);
			List<string> tokens = hl.Lex();
			List<string> broken = this.NoWrap ? null : this.LineBreaks?.Break(tokens, this.TabStopInterval);
			_firstLineEnd = 0;

			// The text sits inside the box's own padding, as plain text does. The first item's
			// padding is zeroed above, so measuring against it put the text against the border.
			float padLeft = this.SI.PaddingLeft, padTop = this.SI.PaddingTop;
			float textWidth = this.W - padLeft - this.SI.PaddingRight;
			_textWidth = textWidth;
			_textLeft = this.X + padLeft;
			// Lines break WrapInset short of the right, and are still aligned across the full
			// width, as plain text is (Textbox.WrapInsetPoints).
			textWidth -= this.WrapInset;
			// Broken by the report's widths, its lines end at a LineEnd and nowhere else.
			if (broken != null)
			{
				tokens = broken;
				textWidth = float.MaxValue;
			}
			// A box asked not to wrap ends its lines at the text's own line breaks alone, as it does
			// with plain text, and is cut at its sides below.
			else if (this.NoWrap)
				textWidth = float.MaxValue;
			// Now set the default style for the rest of the members
			StyleInfo si = this.SI.Clone() as StyleInfo;
			si.BStyleBottom = si.BStyleLeft = si.BStyleRight = si.BStyleTop = BorderStyleEnum.None;
			// Each run's position already holds the box's padding, and the renderers add a run's
			// own padding when they draw it; kept, the text sat one padding too low and too far right.
			si.PaddingBottom = si.PaddingLeft = si.PaddingRight = si.PaddingTop = 0;
			pt.SI.TextAlign = TextAlignEnum.Left;
			pt.SI.VerticalAlign = VerticalAlignEnum.Top;
			si.BackgroundColor = System.Drawing.Color.Empty;
			si.BackgroundGradientType = BackgroundGradientTypeEnum.None;
			si.BackgroundImage = null;

			bool bFirstInLine=true;
			StringBuilder sb = new StringBuilder(); // this will hold the accumulating line
			float lineXPos=0;
			float xPos = 0;
			float yPos = 0;
			float maxLineHeight=0;
			float maxDescent=0;
			float descent;				// working value for descent
			System.Drawing.SizeF ms;
			bool bWhiteSpace=false;
			bool endsInBreak = false;	// a <br> is the last thing, but for closing tags
			List<PageItem> lineItems = new List<PageItem>();
            bool bIsOrderedList = false;
			int? OlLiCount = null;	//Maintains number of OL items; zero indicates UL item (bullet)
			// The style only changes at an html command, so the text runs between two commands share one copy.
			StyleInfo runStyle = null;
			StyleInfo paragraphStyle = null;	// the style a <p> pushed, which its end or the next <p> pops
			// The margins of the division the text is in (margin-left and margin-right in its
			// style, in points): its lines start blockLeft in and break blockRight short.
			float blockLeft = 0, blockRight = 0;
			float lineLeft = 0;
			float blockAfter = 0;
			var blockStates = new Stack<(float after, float left, float right, float lineLeft)>();
			var listItemStyles = new Stack<(int depth, bool pushed, float prevLineLeft, float after)>();
			var listStates = new Stack<(bool ordered, int? count)>();
			int listDepth = 0;
			_lineLeft = _blockLeft = _blockRight = 0;
			foreach (string token in tokens)
			{
				if (token[0] == PageTextHtmlLexer.HTMLCMD)		// indicates an HTML command
				{
					// A space before a change of style belongs to the text before it. Held
					// for the next word, it went into the new style: "NOT <u>PAID</u>"
					// underlined the space as well as the word.
					if (bWhiteSpace && sb.Length != 0)
					{
						StyleInfo before = CurrentStyle(si);
						float spaced = this.MeasureString(" x", before, g, out descent).Width;
						float bare = this.MeasureString("x", before, g, out descent).Width;
						if (xPos + spaced - bare < textWidth - blockRight)
						{
							sb.Append(' ');
							xPos += spaced - bare;
							bWhiteSpace = false;
						}
					}
					// we need to create a PageText since the styleinfo is changing
					if (sb.Length != 0)
					{
						pt = new PageText(sb.ToString());
                        pt.AllowSelect = false;
                        pt.Page = this.Page;
                        pt.HtmlParent = this;
						pt.HyperLink = model.HyperLink;
						pt.Tooltip = model.Tooltip;
						pt.NoClip = true;
						sb.Clear();
						pt.X = this.X + padLeft + lineXPos;
						pt.Y = this.Y + padTop + yPos;
						pt.CanGrow = false;
						pt.AllowOverflow = AllowOverflow;
						pt.SI = runStyle ??= CurrentStyle(si).Clone() as StyleInfo;
						_items.Add(pt);
						lineItems.Add(pt);
						ms = this.MeasureString(pt.Text, pt.SI, g, out descent);
						maxDescent = Math.Max(maxDescent, descent);
						pt.W = AdvanceUnitsPerInch > 0 ? this.MeasureString(pt.Text, pt.SI, g, out _, AdvanceUnitsPerInch).Width : ms.Width;
						pt.H = ms.Height;
						pt.Descent = descent;
						maxLineHeight = Math.Max(maxLineHeight, ms.Height);
						lineXPos = AdvanceUnitsPerInch > 0 ? lineXPos + pt.W : xPos;
					}
					// Now reset the styleinfo
					runStyle = null;
					StyleInfo cs = CurrentStyle(si);
					string ltoken = token.Substring(1,Math.Min(token.Length-1,10)).ToLower();
					endsInBreak = ltoken.StartsWith("<br") || endsInBreak && ltoken.StartsWith("</");
					if (ltoken == "<b>" || ltoken == "<strong>")
						cs.FontWeight = FontWeightEnum.Bold;
					else if (ltoken == "</b>" || ltoken == "</strong>")
						cs.FontWeight = FontWeightEnum.Normal;
					else if (ltoken == "<i>" || ltoken == "<cite>" || ltoken == "<var>" || ltoken == "<em>")
						cs.FontStyle = FontStyleEnum.Italic;
					else if (ltoken == "</i>" || ltoken == "</cite>" || ltoken == "</var>" || ltoken == "</em>")
						cs.FontStyle = FontStyleEnum.Normal;
					else if (ltoken == "<code>" || ltoken == "<samp>")
						cs.FontFamily = "Courier New";
					else if (ltoken == "</code>" || ltoken == "</samp>")
						cs.FontFamily = this.SI.FontFamily;
					else if (ltoken == "<kbd>")
					{
						cs.FontFamily = "Courier New";
						cs.FontWeight = FontWeightEnum.Bold;
					}
					else if (ltoken == "</kdd>")
					{
						cs.FontFamily = this.SI.FontFamily;
						cs.FontWeight = FontWeightEnum.Normal;
					}
					else if (ltoken == "<big>")
					{	// big makes it bigger by 20% for each time over the baseline of 3
						fontSizeModel++;
						float inc = 1;
						for (int i=3; i < fontSizeModel; i++)
						{
							inc += .2f;
						}
						float h = this.SI.FontSize * inc;
						cs.FontSize = h;
					}
					else if (ltoken == "</big>")
					{	// undoes the effect of big
						fontSizeModel--;
						float inc = 1;
						for (int i=3; i < fontSizeModel; i++)
						{
							inc += .2f;
						}
						float h = this.SI.FontSize / inc;
						cs.FontSize = h;
					}
					else if (ltoken == "<small>")
					{	// small makes it smaller by 20% for each time under the baseline of 3
						fontSizeModel--;
						float inc = 1;
						for (int i=3; i > fontSizeModel; i--)
						{
							inc += .2f;
						}
						float h = this.SI.FontSize / inc;
						cs.FontSize = h;
					}
					else if (ltoken == "</small>")
					{	// undoes the effect of small
						fontSizeModel++;
						float inc = 1;
						for (int i=3; i > fontSizeModel; i--)
						{
							inc += .2f;
						}
						float h = this.SI.FontSize * inc;
						cs.FontSize = h;
					}
					else if (ltoken.StartsWith("<tab"))
					{	// to the next stop, every TabStopInterval from the line's start, as a tab in plain text goes
						float stop = ((int)Math.Floor(xPos / TabStopInterval) + 1) * TabStopInterval;
						// A division's left margin is a stop too, for a first line that starts
						// left of it: a bullet's text lines up with the lines under it.
						if (xPos < blockLeft && blockLeft < stop)
							stop = blockLeft;
						xPos = lineXPos = stop;
						bFirstInLine = false;
						bWhiteSpace = false;
					}
					else if (token == HtmlLineBreaks.LineEnd)
					{
						yPos += LinePitch(maxLineHeight, lineItems, cs);
						// not its paragraph's last line: justified, it is spread
						NormalizeLineHeight(lineItems, maxLineHeight, maxDescent, g);
						maxDescent = maxLineHeight = 0;
						xPos = lineXPos = lineLeft;
						bFirstInLine = true;
						bWhiteSpace = false;
					}
					else if (ltoken.StartsWith("<br"))
					{
						// A line holding nothing is as tall as the style its break is in. The
						// height was carried from the line before instead, and every line after
						// it as well: under a heading in a larger size, each line of the text
						// below was set at the heading's height.
						if (!HoldsText(lineItems) && yPos > 0)
							maxLineHeight = this.MeasureString("X", cs, g, out descent).Height;
						yPos += LinePitch(maxLineHeight, lineItems, cs);
						NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
						maxDescent = maxLineHeight = 0;
						xPos = lineXPos = lineLeft;
						bFirstInLine = true;
						bWhiteSpace = false;
					}
                    else if (ltoken.StartsWith("<hr"))
                    {   // Add a line
                        // Process existing line if any
                        yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));
                        NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
                        maxLineHeight = xPos = lineXPos = maxDescent = 0;
                        bFirstInLine = true;
                        bWhiteSpace = false;

                        PageLine pl = new PageLine();
                        pl.AllowSelect = false;
                        pl.Page = this.Page;
                        const int horzLineHeight = 10;
                        pl.SI = cs.Clone() as StyleInfo;
                        pl.SI.BStyleLeft = BorderStyleEnum.Ridge;
                        pl.Y = pl.Y2 = this.Y + yPos + (horzLineHeight / 2);
                        pl.X = this.X;
                        pl.X2 = pl.X + this.W;
                        _items.Add(pl);
                        yPos += horzLineHeight;  // skip past horizontal line
                    }
                    else if (ltoken.StartsWith("<p"))
					{
						yPos += maxLineHeight * 2;
						NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
						maxLineHeight = xPos = lineXPos = maxDescent = 0;
						bFirstInLine = true;
						bWhiteSpace = false;
						// A paragraph's alignment lasts to its end, or to the next paragraph,
						// which ends it whether or not it was closed.
						if (paragraphStyle != null && CurrentStyle(si) == paragraphStyle)
							PopStyle();
						// A bare <p> stays in the style it is in; only one with attributes has its own.
						paragraphStyle = ltoken == "<p>" ? null : HandleBlock(token.Substring(1), CurrentStyle(si));
					}
					else if (ltoken == "</p>")
					{
						if (paragraphStyle != null && CurrentStyle(si) == paragraphStyle)
							PopStyle();
						paragraphStyle = null;
					}
					else if (ltoken.StartsWith("<div") || ltoken == "</div>")
					{	// a division starts and ends a line, with no space around it as a paragraph has
						if (lineItems.Count > 0)
						{
							yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));
							NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
							maxLineHeight = xPos = lineXPos = maxDescent = 0;
							bFirstInLine = true;
							bWhiteSpace = false;
						}
						if (ltoken == "</div>")
						{
							PopStyle();
							if (blockAfter != 0)
								yPos += blockAfter;
							if (blockStates.Count > 0)
							{
								var outer = blockStates.Pop();
								blockAfter = outer.after;
								_blockLeft = blockLeft = outer.left;
								_blockRight = blockRight = outer.right;
								lineLeft = outer.lineLeft;
								_lineLeft = lineLeft;
							}
							else
							{
								blockAfter = 0;
								blockLeft = blockRight = _blockLeft = _blockRight = 0;
								lineLeft = 0;
								_lineLeft = 0;
							}
							xPos = lineXPos = 0;
						}
						else
						{
							blockStates.Push((blockAfter, blockLeft, blockRight, lineLeft));
							HandleBlock(token.Substring(1), cs);
							// Its margins, and its first line's indent from the left one: negative
							// for a hanging first line, as a bullet's is.
							string blockStyle = StyleOf(token.Substring(1));
							float marginTop = StylePoints(blockStyle, "margin-top");
							if (marginTop != 0)
								yPos += marginTop;
							blockAfter = StylePoints(blockStyle, "margin-bottom");
							_blockLeft = blockLeft = StylePoints(blockStyle, "margin-left");
							_blockRight = blockRight = StylePoints(blockStyle, "margin-right");
							lineLeft = blockLeft;
							_lineLeft = lineLeft;
							xPos = lineXPos = Math.Max(0, blockLeft + StylePoints(blockStyle, "text-indent"));
						}
					}
					else if (ltoken.StartsWith("<a"))
					{
						BuildAnchor(token.Substring(1), cs, model);
					}
                    else if (ltoken.StartsWith("<img"))
                    {
                        if (NoImageFetch)
                            continue;
                        PageImage pimg = await BuildImage(g, token.Substring(1), cs, model).ConfigureAwait(false);
                        if (pimg != null)   // We got an image; add to process list
                        {
                            pimg.Y = this.Y + yPos;
                            pimg.X = this.X;
                            _items.Add(pimg);
                            yPos += pimg.H;	        // Increment y position
                            maxLineHeight = xPos = lineXPos = maxDescent = 0;
                            bFirstInLine = true;
                            bWhiteSpace = false;
                        }
                    }
                    else if (ltoken == "</a>")
                    {
                        model.HyperLink = model.Tooltip = null;
                        PopStyle();
                    }
                    else if (ltoken.StartsWith("<span"))
                    {   // from the style it is in, so it keeps its division's alignment
                        HandleStyle(token.Substring(1), cs);
                    }
                    else if (ltoken == "</span>")
                    {   // we really should match span and font but it shouldn't matter very often?
                        PopStyle();
                    }
                    else if (ltoken.StartsWith("<font"))
                    {
                        HandleFont(token.Substring(1), cs);
                    }
                    else if (ltoken == "</font>")
                    {   // we really should match span and font but it shouldn't matter very often?
                        PopStyle();
                    }
					else if (ltoken.StartsWith("<ol") || ltoken.StartsWith("<ul"))
					{
						if (lineItems.Count > 0)
						{
							yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));
							NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
							maxLineHeight = maxDescent = 0;
						}
						xPos = lineXPos = 0;
						bFirstInLine = true;
						bWhiteSpace = false;
						listStates.Push((bIsOrderedList, OlLiCount));
						listDepth++;

						bIsOrderedList = ltoken.StartsWith("<ol");
						OlLiCount = null;
					}
					else if (ltoken.StartsWith("<li"))
					{
						if (lineItems.Count > 0)
						{
							yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));
							NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
							maxLineHeight = maxDescent = 0;
						}
						// An omitted </li> closes the previous item at this level or deeper.
						while (listItemStyles.Count > 0 && listItemStyles.Peek().depth >= listDepth)
						{
							var open = listItemStyles.Pop();
							if (open.pushed)
								PopStyle();
							lineLeft = open.prevLineLeft;
							_lineLeft = lineLeft;
							yPos += open.after;
						}
						bFirstInLine = true;
						bWhiteSpace = false;

						if (OlLiCount == null)
							OlLiCount = 0;
						if (bIsOrderedList)
						{
							var valueMatch = System.Text.RegularExpressions.Regex.Match(token, @"\bvalue\s*=\s*[""']?(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
							if (valueMatch.Success && int.TryParse(valueMatch.Groups[1].Value, out int explicitValue))
								OlLiCount = explicitValue;
							else
								OlLiCount++;
						}

						string liStyle = StyleOf(token.Substring(1));
						float liLeft = 0f, liTop = 0f, liAfter = 0f, liIndent = 0f;
						bool pushed = false;
						if (!string.IsNullOrEmpty(liStyle))
						{
							HandleStyle(token.Substring(1), CurrentStyle(si));
							pushed = true;
							liLeft = StylePoints(liStyle, "margin-left");
							liTop = StylePoints(liStyle, "margin-top");
							liAfter = StylePoints(liStyle, "margin-bottom");
							liIndent = StylePoints(liStyle, "text-indent");
						}
						yPos += liTop;

						string marker = bIsOrderedList ? OlLiCount + ". " : "• ";
						StyleInfo markerStyle = CurrentStyle(si).Clone() as StyleInfo;
						float markerWidth = this.MeasureString(marker, markerStyle, g, out descent).Width;
						float itemLeft = blockLeft + liLeft + Math.Max(0, listDepth - 1) * 18f;
						// The marker hangs 12pt in; the item's text follows it with a gap, and
						// wrapped lines sit under the text as a list has them.
						float textInset = Math.Max(30f, 12f + markerWidth + 6f);
						listItemStyles.Push((listDepth, pushed, lineLeft, liAfter));
						lineLeft = itemLeft + textInset;
						_lineLeft = lineLeft;
						xPos = lineXPos = lineLeft + liIndent;
						PageText markerPt = new PageText(marker);
						markerPt.AllowSelect = false;
						markerPt.Page = this.Page;
						markerPt.HtmlParent = this;
						markerPt.NoClip = true;
						markerPt.CanGrow = false;
						markerPt.SI = markerStyle;
						markerPt.X = this.X + padLeft + itemLeft + 12f;
						markerPt.Y = this.Y + padTop + yPos;
						markerPt.W = markerWidth;
						markerPt.H = this.MeasureString(marker, markerStyle, g, out descent).Height;
						markerPt.Descent = descent;
						_items.Add(markerPt);
						lineItems.Add(markerPt);
						maxLineHeight = Math.Max(maxLineHeight, markerPt.H);
						maxDescent = Math.Max(maxDescent, descent);
					}
					else if (ltoken == "</li>")
					{
						if (lineItems.Count > 0)
						{
							yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));
							NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
							maxLineHeight = maxDescent = 0;
						}
						xPos = lineXPos = 0;
						bFirstInLine = true;
						bWhiteSpace = false;
						if (listItemStyles.Count > 0)
						{
							var open = listItemStyles.Pop();
							if (open.pushed)
								PopStyle();
							lineLeft = open.prevLineLeft;
							_lineLeft = lineLeft;
							yPos += open.after;
						}
					}
					else if (ltoken.StartsWith("</ol") || ltoken.StartsWith("</ul"))
					{
						if (lineItems.Count > 0)
						{
							yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));
							NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
							maxLineHeight = maxDescent = 0;
						}
						xPos = lineXPos = 0;
						bFirstInLine = true;
						bWhiteSpace = false;
						while (listItemStyles.Count > 0 && listItemStyles.Peek().depth >= listDepth)
						{
							var open = listItemStyles.Pop();
							if (open.pushed)
								PopStyle();
							lineLeft = open.prevLineLeft;
							_lineLeft = lineLeft;
							yPos += open.after;
						}
						listDepth = Math.Max(0, listDepth - 1);
						if (listStates.Count > 0)
						{
							var state = listStates.Pop();
							bIsOrderedList = state.ordered;
							OlLiCount = state.count;
						}
						else
						{
							bIsOrderedList = false;
							OlLiCount = null;
						}
						if (listItemStyles.Count == 0)
						{
							lineLeft = blockLeft;
							_lineLeft = lineLeft;
						}
					}
                    continue;
				}
				if (token == PageTextHtmlLexer.WHITESPACE)
				{
					if (!bFirstInLine)
						bWhiteSpace = true;
					continue;
				}

				if (token != PageTextHtmlLexer.EOF)
				{
					string ntoken;
                    if (token == PageTextHtmlLexer.NBSPString)
                        ntoken = bWhiteSpace ? "  " : " ";
                    else
                        ntoken = bWhiteSpace ? " " + token : token;
                    ntoken = ntoken.Replace(PageTextHtmlLexer.NBSP, ' ');

					bWhiteSpace = false;			// can only use whitespace once
					endsInBreak = false;
					ms = this.MeasureString(ntoken, CurrentStyle(si), g, out descent);
					if (xPos + ms.Width < textWidth - blockRight)
					{
                        bFirstInLine = false;
						sb.Append(ntoken);

						maxDescent = Math.Max(maxDescent, descent);
						maxLineHeight = Math.Max(maxLineHeight, ms.Height);
						xPos += ms.Width;
						continue;
					}
				}
				else if (sb.Length == 0)	// EOF and no previous string means we're done
				{
					// Text that ends in a closing tag has its last runs already set on the line,
					// at the tag, and that line is finished here as any other: placed, aligned and
					// counted. It was left as it stood, so "Total <b>12.00</b>" right-aligned
					// printed at the left, a smaller last run sat above the line's baseline, and a
					// growing box was a line short.
					if (lineItems.Count > 0)
					{
						yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));
						NormalizeLineHeight(lineItems, maxLineHeight, maxDescent);
					}
					// A line break at the end leaves an empty line after it, as a line feed at the
					// end of plain text does. Without it a growing box whose text, or a field in
					// it, ended in a line break grew a line shorter than as plain text.
					else if (endsInBreak)
					{
						StyleInfo last = CurrentStyle(si);
						yPos += LinePitch(this.MeasureString("X", last, g, out descent).Height, lineItems, last);
					}
					continue;
				}

				pt = new PageText(sb.ToString());
                pt.AllowSelect = false;
                pt.Page = this.Page;
                pt.HtmlParent = this;
                pt.NoClip = true;
				pt.HyperLink = model.HyperLink;
				pt.Tooltip = model.Tooltip;
				sb.Clear();
				sb.Append(token.Replace(PageTextHtmlLexer.NBSP, ' '));
				pt.SI = runStyle ??= CurrentStyle(si).Clone() as StyleInfo;
				ms = this.MeasureString(pt.Text, pt.SI, g, out descent);
				pt.X = this.X + padLeft + lineXPos;
				pt.Y = this.Y + padTop + yPos;
				pt.H = ms.Height;
				pt.W = AdvanceUnitsPerInch > 0 ? this.MeasureString(pt.Text, pt.SI, g, out _, AdvanceUnitsPerInch).Width : ms.Width;
				pt.Descent = descent;
				pt.CanGrow = false;
				pt.AllowOverflow = AllowOverflow;
				_items.Add(pt);
				lineItems.Add(pt);
				maxDescent = Math.Max(maxDescent, descent);
				maxLineHeight = Math.Max(maxLineHeight, ms.Height);
				yPos += LinePitch(maxLineHeight, lineItems, CurrentStyle(si));	// Increment y position
				// A line the next word did not fit on is not its paragraph's last: justified, it is spread.
				NormalizeLineHeight(lineItems, maxLineHeight, maxDescent, token != PageTextHtmlLexer.EOF ? g : null);
					maxLineHeight = maxDescent = 0;	// start line height over
					lineXPos = lineLeft;

					// Now set the xPos just after the current token
					ms = this.MeasureString(token, CurrentStyle(si), g, out descent);
					xPos = lineLeft + ms.Width;
			}
		
			// A box that may not grow shows the lines that fit in it and no more, as plain text
			// does (RenderPdf_Raw.MaxLines): its runs are drawn unclipped, so the lines past its
			// bottom printed over whatever was below. The first line always shows, with those of its
			// runs that are smaller than the rest and so start lower. A line fits
			// when its letters do, its ascent and descent: the space a line keeps below them
			// belongs to the line after it. Asking a run's whole measured height dropped the last
			// line of a box exactly four 13.5pt lines tall, which plain text prints.
				if (!this.CanGrow && !this.AllowOverflow && this.H > 0)
			{
				PageItem box = _items[0];
				float firstLine = this.Y + padTop + 0.01f, bottom = this.Y + this.H - this.SI.PaddingBottom + 0.01f;
				var first = new HashSet<PageItem>(_items.GetRange(0, _firstLineEnd));
				_items.RemoveAll(pi => pi != box && pi is PageText run && !first.Contains(run)
					&& run.Y > firstLine && run.Y + LetterHeight(run) > bottom);
			}
			if (this.NoWrap)
				CutAtSides(g);

			// The box's vertical alignment applies to the runs as well as plain text.
			if (this.SI.VerticalAlign != VerticalAlignEnum.Top && _items.Count > 1)
			{
				float inner = this.H - padTop - this.SI.PaddingBottom;
				float spare = inner - yPos;
				if (spare > 0)
				{
					float shift = this.SI.VerticalAlign == VerticalAlignEnum.Middle ? spare / 2f : spare;
					for (int i = 1; i < _items.Count; i++)
					{
						_items[i].Y += shift;
						if (_items[i] is PageLine line)
							line.Y2 += shift;
					}
				}
			}
			_TotalHeight = yPos;		// set the calculated height of the result
			_StyleStack = null;
			return;
		}

		// Cuts the lines of a box asked not to wrap at its sides, inside its padding, as those of
		// plain text are (RenderPdf_Raw.AddText, bClipSides): a run past them is left out, and one
		// that reaches past a side is given the part of the box it is in and cut there.
		private void CutAtSides(Draw.Graphics g)
		{
			float left = _textLeft, right = _textLeft + _textWidth;
			if (right <= left)
				return;
			const float hair = 0.01f;
			for (int i = 1; i < _items.Count; i++)
			{
				if (_items[i] is not PageText run || string.IsNullOrEmpty(run.Text))
					continue;
				float end = run.X + run.W;
				if (run.X >= right - hair || end <= left + hair)
				{
					_items.RemoveAt(i--);
					continue;
				}
				bool pastLeft = run.X < left - hair, pastRight = end > right + hair;
				if (pastLeft && pastRight && run.Text.Length > 1)
				{
					// Cut at one side only: the run is made two, at the first letter that ends in the box.
					int at = 1;
					float width;
					while ((width = this.MeasureString(run.Text.Substring(0, at), run.SI, g, out _).Width) + run.X <= left + hair
						&& at < run.Text.Length - 1)
						at++;
					var rest = (PageText) run.Clone();
					rest.Text = run.Text.Substring(at);
					rest.X = run.X + width;
					rest.W = end - rest.X;
					run.Text = run.Text.Substring(0, at);
					run.W = width;
					_items.Insert(i + 1, rest);
					i--;		// each of the two is looked at again
					continue;
				}
				if (!pastLeft && !pastRight)
					continue;
				if (pastLeft && run.Text.TrimEnd(' ') is { Length: > 0 } drawn && drawn.Length < run.Text.Length)
				{	// it is drawn back from its end, where the space after it is not counted
					end -= this.MeasureString(run.Text, run.SI, g, out _).Width - this.MeasureString(drawn, run.SI, g, out _).Width;
					run.Text = drawn;
				}
				run.SI = (StyleInfo) run.SI.Clone();		// its other runs may share the style
				run.SI.TextAlign = pastLeft ? TextAlignEnum.Right : TextAlignEnum.Left;
				run.X = Math.Max(run.X, left);
				run.W = Math.Min(end, right) - run.X;
				run.NoClip = false;
				run.NoWrap = run.ClipSides = true;
			}
		}

		private void BuildAnchor(string token, StyleInfo oldsi, PageText model)
		{
			StyleInfo si= oldsi.Clone() as StyleInfo;	// always push a StyleInfo
			_StyleStack.Push(si);						//   since they will always be popped

			Hashtable ht = ParseHtmlCmd(token);

			string href = (string) ht["href"];
			if (href == null || href.Length < 1)
				return;
			model.HyperLink = model.Tooltip = href;
			si.TextDecoration = TextDecorationEnum.Underline;
			si.Color = System.Drawing.Color.Blue;
		}

        private async Task<PageImage> BuildImage(Draw.Graphics g, string token, StyleInfo oldsi, PageText model)
        {
            PageTextHtmlCmdLexer hc = new PageTextHtmlCmdLexer(token.Substring(4));
            Hashtable ht = hc.Lex();

            string src = (string)ht["src"];
            if (src == null || src.Length < 1)
                return null;

            string alt = (string)ht["alt"];

            string height = (string)ht["height"];
            string width = (string)ht["width"];
            string align = (string)ht["align"];

            Stream strm = null;
            Draw.Image im = null;
            PageImage pi = null;
            try
            {
                // Obtain the image stream
                if (src.StartsWith("http:") || src.StartsWith("file:") || src.StartsWith("https:"))
                {
                    using (HttpClient client = new HttpClient())
                    {
						client.AddMajorsilenceReportingUserAgent();
                        strm = await client.GetStreamAsync(src).ConfigureAwait(false);
                    }
                }
                else
                {
                    strm = new FileStream(src, System.IO.FileMode.Open, FileAccess.Read);
                }

                im = Draw.Image.FromStream(strm);
                int h = im.Height;
                int w = im.Width;
                MemoryStream ostrm = new MemoryStream();
                ImageFormat imf;
                imf = ImageFormat.Jpeg;
                im.Save(ostrm, imf);
                byte[] ba = ostrm.ToArray();
                ostrm.Close();
                pi = new PageImage(imf, ba, w, h);
                pi.AllowSelect = false;
                pi.Page = this.Page;
                pi.HyperLink = model.HyperLink;
                pi.Tooltip = alt == null ? model.Tooltip : alt;
                pi.X = 0;
                pi.Y = 0;

                pi.W = RSize.PointsFromPixels(g, width != null ? Convert.ToInt32(width) : w);
                pi.H = RSize.PointsFromPixels(g, height != null ? Convert.ToInt32(height) : h);
                pi.SI = new StyleInfo();
            }
            catch
            {
                pi = null;
            }
            finally
            {
                if (strm != null)
                    strm.Close();
                if (im != null)
                    im.Dispose();
            }

            return pi;
        }

		private StyleInfo CurrentStyle(StyleInfo def)
		{
			if (_StyleStack == null  || _StyleStack.Count == 0)
				return def;
			else
				return (StyleInfo) _StyleStack.Peek();
		}

		private void HandleStyle(string token, StyleInfo model)
		{
			StyleInfo si= model.Clone() as StyleInfo;	// always push a StyleInfo
			_StyleStack.Push(si);						//   since they will always be popped

			Hashtable ht = ParseHtmlCmd(token);
			string style = (string) ht["style"];

            HandleStyleString(style, si);

            return;
        }

		// A tag's style attribute; null when it has none.
		internal static string StyleOf(string tag) => (string) ParseHtmlCmd(tag)["style"];

		// The value a style string gives name ("margin-left:27.75pt"); null when it is not there.
		internal static string StyleValue(string style, string name)
		{
			if (string.IsNullOrEmpty(style))
				return null;
			foreach (string item in style.Split(';'))
			{
				string[] val = item.Split(':');
				if (val.Length == 2 && val[0].Trim().ToLowerInvariant() == name)
					return val[1].Trim();
			}
			return null;
		}

		// A length in points from a style string; 0 when it is not there or is in another unit.
		internal static float StylePoints(string style, string name) =>
			StyleValue(style, name) is { } length && length.EndsWith("pt")
				&& float.TryParse(length.Substring(0, length.Length - 2),
					System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float points)
				? points : 0;

		// A paragraph or division: its style, with its align attribute as text-align, pushed for
		// the lines inside it. Returns what was pushed.
		private StyleInfo HandleBlock(string token, StyleInfo model)
		{
			HandleStyle(token, model);
			StyleInfo si = CurrentStyle(model);
			string align = (string) ParseHtmlCmd(token)["align"];
			if (align != null)
				HandleStyleString("text-align:" + align, si);
			return si;
		}

        private void HandleFont(string token, StyleInfo model)
        {
            StyleInfo si = model.Clone() as StyleInfo;	// always push a StyleInfo
            _StyleStack.Push(si);						//   since they will always be popped

            PageTextHtmlCmdLexer hc = new PageTextHtmlCmdLexer(token.Substring(5));
            Hashtable ht = hc.Lex();

            string style = (string)ht["style"];
            HandleStyleString(style, si);

            string color = (string)ht["color"];
            if (color != null && color.Length > 0)
                si.Color = XmlUtil.ColorFromHtml(color, si.Color);

            string size = (string)ht["size"];
            if (size != null && size.Length > 0)
                HandleStyleFontSize(si, size);

            string face = (string)ht["face"];
            if (face != null && face.Length > 0)
                si.FontFamily = face;

            return;
        }

        private void HandleStyleString(string style, StyleInfo si)
        {
            if (style == null || style.Length < 1)
                return;

			string[] styleList = style.Split(new char[] {';'});

			foreach (string item in styleList)
			{
				string[] val = item.Split(new char[] {':'});
				if (val.Length != 2)
					continue;			// must be illegal syntax
				string tval = val[1].Trim();
				switch (val[0].ToLower().Trim())
				{
					case "background":
					case "background-color":
						si.BackgroundColor = XmlUtil.ColorFromHtml(tval, si.Color);
						break;
					case "color":
						si.Color = XmlUtil.ColorFromHtml(tval, si.Color);
						break;
					case "font-family":
						si.FontFamily = tval;
						break;
					case "font-size":
						HandleStyleFontSize(si, tval);
						break;
					case "line-height":
						// in points, the distance from a line in this style to the next
						if (tval.EndsWith("pt") && float.TryParse(tval.Substring(0, tval.Length - 2),
								System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lineHeight))
							si.LineHeight = lineHeight;
						break;
					case "font-style":
						// "normal" too, so a run can be upright in an italic box.
						if (tval == "italic")
							si.FontStyle = FontStyleEnum.Italic;
						else if (tval == "normal")
							si.FontStyle = FontStyleEnum.Normal;
						break;
					case "text-decoration":
						switch (tval)
						{
							case "underline": si.TextDecoration = TextDecorationEnum.Underline; break;
							case "overline": si.TextDecoration = TextDecorationEnum.Overline; break;
							case "line-through": si.TextDecoration = TextDecorationEnum.LineThrough; break;
							case "none": si.TextDecoration = TextDecorationEnum.None; break;
						}
						break;
					case "font-weight":
						HandleStyleFontWeight(si, tval);
						break;
					case "text-align":
						switch (tval.ToLower())
						{
							case "left": si.TextAlign = TextAlignEnum.Left; break;
							case "center": si.TextAlign = TextAlignEnum.Center; break;
							case "right": si.TextAlign = TextAlignEnum.Right; break;
							case "justify": si.TextAlign = TextAlignEnum.Justified; break;
						}
						break;
				}
			}
			
			return;
		}

		private void HandleStyleFontSize(StyleInfo si, string size)
		{
			try
			{
				int i = size.IndexOf("pt");

				if (i > 0)
				{
					size = size.Remove(i, 2);
					float n = float.Parse(size, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
					if (size[0] == '+')
						si.FontSize += n;
					else
						si.FontSize = n;
					return;
				}
				i = size.IndexOf("%");
				if (i > 0)
				{
					size = size.Remove(i, 1);
					float n = float.Parse(size, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
					si.FontSize = n*si.FontSize;
					return;
				}
				switch (size)
				{
					case "xx-small":
						si.FontSize = 6;
						break;
					case "x-small":
						si.FontSize = 8;
						break;
					case "small":
						si.FontSize = 10;
						break;
					case "medium":
						si.FontSize = 12;
						break;
					case "large":
						si.FontSize = 14;
						break;
					case "x-large":
						si.FontSize = 16;
						break;
					case "xx-large":
						si.FontSize = 18;
						break;
                    case "1":
                        si.FontSize = 8;
                        break;
                    case "2":
                        si.FontSize = 10;
                        break;
                    case "3":
                        si.FontSize = 12;
                        break;
                    case "4":
                        si.FontSize = 14;
                        break;
                    case "5":
                        si.FontSize = 18;
                        break;
                    case "6":
                        si.FontSize = 24;
                        break;
                    case "7":
                        si.FontSize = 36;
                        break;
                }
			}
			catch {}		// lots of user errors will cause an exception; ignore
			return;
		}

		private void HandleStyleFontWeight(StyleInfo si, string w)
		{
			try
			{
				w = w.Trim().ToLowerInvariant();
				switch (w)
				{
					case "thin":
					case "100":
						si.FontWeight = FontWeightEnum.W100;
						break;
					case "extralight":
					case "ultralight":
					case "200":
						si.FontWeight = FontWeightEnum.W200;
						break;
					case "light":
					case "300":
						si.FontWeight = FontWeightEnum.W300;
						break;
					case "medium":
					case "500":
						si.FontWeight = FontWeightEnum.W500;
						break;
					case "400":
						si.FontWeight = FontWeightEnum.W400;
						break;
					case "semibold":
					case "demibold":
					case "600":
						si.FontWeight = FontWeightEnum.W600;
						break;
					case "700":
						si.FontWeight = FontWeightEnum.W700;
						break;
					case "extrabold":
					case "ultrabold":
					case "800":
						si.FontWeight = FontWeightEnum.W800;
						break;
					case "heavy":
					case "black":
					case "900":
						si.FontWeight = FontWeightEnum.W900;
						break;
					case "bold":
						si.FontWeight = FontWeightEnum.Bold;
						break;
					case "bolder":
						if (si.FontWeight > FontWeightEnum.Bolder)
						{
							if (si.FontWeight < FontWeightEnum.W900)
								si.FontWeight++;
						}
						else if (si.FontWeight == FontWeightEnum.Normal)
							si.FontWeight = FontWeightEnum.W700;
						else if (si.FontWeight == FontWeightEnum.Bold)
							si.FontWeight = FontWeightEnum.W900;
						else if (si.FontWeight != FontWeightEnum.Bolder)
							si.FontWeight = FontWeightEnum.Normal;
						break;
					case "lighter":
						if (si.FontWeight > FontWeightEnum.Bolder)
						{
							if (si.FontWeight > FontWeightEnum.W100)
								si.FontWeight--;
						}
						else if (si.FontWeight == FontWeightEnum.Normal)
							si.FontWeight = FontWeightEnum.W300;
						else if (si.FontWeight == FontWeightEnum.Bold)
							si.FontWeight = FontWeightEnum.W400;
						else if (si.FontWeight != FontWeightEnum.Lighter)
							si.FontWeight = FontWeightEnum.Normal;
						break;
					case "normal":
						si.FontWeight = FontWeightEnum.Normal;
						break;
				}
			}
			catch {}		// lots of user errors will cause an exception; ignore
			return;
		}

		private void PopStyle()
		{
			if (_StyleStack != null && _StyleStack.Count > 0)
				_StyleStack.Pop();
		}

		// The distance to the next line: the LineHeight of the line's runs when one is set, the
		// greatest where they differ, as plain text is drawn, unless the line holds something
		// taller. A line of no text takes the style it is in. A run's LineHeight is the box's, or
		// a line-height its html sets: text in two sizes was all set at the box's one pitch, a
		// line in the smaller size as far apart as one in the larger. An unset LineHeight is NaN.
		private float LinePitch(float maxLineHeight, List<PageItem> lineItems, StyleInfo current)
		{
			float pitch = float.NaN;
			bool any = false;
			foreach (PageItem pi in lineItems)
				if (pi is PageText run)
				{
					any = true;
					float height = run.SI.LineHeight;
					if (!float.IsNaN(height) && (float.IsNaN(pitch) || height > pitch))
						pitch = height;
				}
			if (!any)
				pitch = current.LineHeight;
			return pitch > maxLineHeight ? pitch : maxLineHeight;
		}

		private static bool HoldsText(List<PageItem> lineItems) => lineItems.Exists(pi => pi is PageText);

		// spreadIn is the Graphics to measure with for a line that is not its paragraph's last,
		// which justified is spread across the width; null for any other line.
		private void NormalizeLineHeight(List<PageItem> lineItems, float maxLineHeight, float maxDescent, Draw.Graphics spreadIn = null)
		{
			// Each line is aligned on its own, as plain text is. Every line used to start at
			// the left edge whatever the box's TextAlign, so centred or right-aligned rich
			// text printed flush left. A line takes the alignment of the paragraph it is in
			// (text-align or align on a <p> or <div>), which its text carries, and otherwise the
			// box's: a centred title over a body at the left printed all at the box's one
			// alignment. A justified line is set at the left, and spread if it is not its
			// paragraph's last.
			TextAlignEnum align = this.SI.TextAlign;
			foreach (PageItem pi in lineItems)
				if (pi is PageText)
				{
					align = pi.SI.TextAlign;
					break;
				}
			if (align == TextAlignEnum.Justified && spreadIn != null)
				SpreadLine(lineItems, spreadIn);
			else if (StretchKerningUnits > 0)
				PlaceParts(lineItems);
			float shift = 0;
			if (align == TextAlignEnum.Center || align == TextAlignEnum.Right)
			{
				float left = float.MaxValue, right = float.MinValue;
				foreach (PageItem pi in lineItems)
				{
					left = Math.Min(left, pi.X);
					right = Math.Max(right, pi.X + pi.W);
				}
				if (right > left)
				{
					// The line is aligned inside the box, or the list item it belongs to,
					// not at the box origin: the marker and list inset are part of the bounds.
					float leftBound = _textLeft + Math.Max(_blockLeft, _lineLeft);
					float rightBound = _textLeft + _textWidth - _blockRight;
					shift = align == TextAlignEnum.Center
						? (leftBound + rightBound - left - right) / 2f
						: rightBound - right;
				}
			}

			foreach (PageItem pi in lineItems)
			{
				pi.X += shift;
				if (pi is PageText)
				{	// force the text to line up
					PageText pt = (PageText) pi;
					if (pt.H >= maxLineHeight)
						continue;

					pt.Y += maxLineHeight - pt.H;
					if (pt.Descent > 0 && pt.Descent < maxDescent)
						pt.Y -= (maxDescent - pt.Descent);
				}
			}
			if (_firstLineEnd == 0 && lineItems.Count > 0)
				_firstLineEnd = _items.Count;
			lineItems.Clear();
		}

		// Each run cut into the parts of it that are kerned and those that are not, each of them set
		// where the width the ones before it are placed by ends (ReportDefn.StretchKerningUnits).
		private void PlaceParts(List<PageItem> lineItems)
		{
			for (int i = 0; i < lineItems.Count; i++)
			{
				if (lineItems[i] is not PageText run || StretchFont(run) is not { } font)
					continue;
				string text = run.Text;
				var parts = font.KerningStretches(text);
				if (parts.Count == 1)
					SetKerned(run, parts[0].Kerned);
				if (parts.Count < 2)
					continue;
				int at = _items.LastIndexOf(run);
				float x = run.X;
				for (int p = 0; p < parts.Count; p++)
				{
					PageText part = p == 0 ? run : (PageText) run.Clone();
					part.Text = text.Substring(parts[p].Start, parts[p].Length);
					SetKerned(part, parts[p].Kerned);
					part.X = x;
					part.W = PartWidth(font, part.Text, part.SI, wholeAdvances: true);
					x += part.W;
					if (p == 0)
						continue;
					_items.Insert(++at, part);
					lineItems.Insert(++i, part);
				}
			}
		}

		private static void SetKerned(PageText part, bool kerned)
		{
			if (part.SI.Unkerned != kerned)
				return;
			part.SI = (StyleInfo) part.SI.Clone();
			part.SI.Unkerned = !kerned;
		}

		// The font a run is kerned by the stretch in; null where the report does not ask for that, or
		// the font does not have all of its characters.
		private Majorsilence.Pdf.TrueTypeFont StretchFont(PageText run)
		{
			if (StretchKerningUnits <= 0 || string.IsNullOrEmpty(run.Text))
				return null;
			var font = RenderPdf_Raw.DrawnFont(run.SI.FontFamily, run.SI.IsFontBold(), run.SI.FontStyle == FontStyleEnum.Italic);
			return font != null && Style.HasEveryCharacter(font, run.Text) ? font : null;
		}

		private float PartWidth(Majorsilence.Pdf.TrueTypeFont font, string text, StyleInfo si, bool wholeAdvances) =>
			si.Unkerned ? font.GetWidthPoint(text, si.FontSize, false, null, wholeAdvances ? StretchKerningUnits : 0)
				: font.GetStretchWidthPoint(text, si.FontSize, StretchKerningUnits, wholeAdvances);

		// A justified line spread to the full width, as plain text spreads every line of a
		// justified paragraph but its last: each run is cut into its words, a word keeping the
		// spaces after it, and the room the line leaves at the right is shared out evenly between
		// the spaces that separate two words, so two spaces after a full stop take twice a single
		// one's share, as Crystal Reports spreads them. Lines used to be set at the left, ragged.
		private void SpreadLine(List<PageItem> lineItems, Draw.Graphics g)
		{
			var words = new List<(PageText word, int spacesBefore)>();
			float placedRight = 0;	// where the line's text ends as it is placed (AdvanceUnitsPerInch)
			bool anyWord = false;	// a word set before
			int spaces = 0;			// and the spaces since it
			for (int i = 0; i < lineItems.Count; i++)
			{
				if (lineItems[i] is not PageText run || run.Text.Length == 0)
					continue;
				string text = run.Text;
				int at = _items.LastIndexOf(run);
				int start = 0;
				// The words of a run stand by its drawn width, whatever width it is placed by.
				float drawn = AdvanceUnitsPerInch > 0 ? this.MeasureString(text, run.SI, g, out _).Width : run.W;
				if (AdvanceUnitsPerInch > 0 && text.Trim().Length > 0)
					placedRight = run.X + this.MeasureString(text.TrimEnd(), run.SI, g, out _, AdvanceUnitsPerInch).Width;
				// Kerned by the stretch, a word is cut where its line stops or starts being kerned.
				var font = StretchFont(run);
				var parts = font?.KerningStretches(text);
				int part = 0;
				float runX = run.X, partX = run.X;	// partX: where the part starts
				for (int k = 1; k <= text.Length; k++)
				{
					// a word starts after a space; spaces the run starts with go with its first word
					bool partEnds = parts != null && k < text.Length && k == parts[part].Start + parts[part].Length;
					if (k < text.Length && !partEnds && !(text[k] != ' ' && text[k - 1] == ' ' && text.AsSpan(start, k - start).Trim(' ').Length > 0))
						continue;
					PageText word = start == 0 ? run : (PageText) run.Clone();
					// where the word starts, from the run's end, so the run's own spacing is kept
					if (parts != null)
					{
						SetKerned(word, parts[part].Kerned);
						string whole = text.Substring(parts[part].Start, parts[part].Length);
						float width = PartWidth(font, whole, word.SI, false);
						word.X = partX + width - PartWidth(font, whole.Substring(start - parts[part].Start), word.SI, false);
						if (partEnds)
						{
							partX += width;
							part++;
						}
					}
					else if (start > 0)
						word.X = runX + drawn - this.MeasureString(text.Substring(start), run.SI, g, out _).Width;
					word.Text = text.Substring(start, k - start);
					if (word != run)
						_items.Insert(++at, word);
					bool blank = word.Text.Trim(' ').Length == 0;
					int leading = word.Text.Length - word.Text.TrimStart(' ').Length;
					words.Add((word, !blank && anyWord ? spaces + leading : 0));
					anyWord |= !blank;
					spaces = blank ? spaces + leading : word.Text.Length - word.Text.TrimEnd(' ').Length;
					start = k;
				}
			}
			lineItems.Clear();
			foreach (var w in words)
			{
				w.word.W = this.MeasureString(w.word.Text, w.word.SI, g, out _).Width;
				lineItems.Add(w.word);
			}
			// Spaces at the end of the line are no gap.
			int last = words.Count - 1;
			while (last >= 0 && words[last].word.Text.Trim().Length == 0)
				last--;
			if (last <= 0)
				return;
			int gaps = 0;
			for (int i = 0; i <= last; i++)
				gaps += words[i].spacesBefore;
			if (AdvanceUnitsPerInch > 0)
			{	// what is left goes to the spaces in whole units
				int spare = (int) Math.Round((_textLeft + _textWidth - _blockRight - placedRight) * AdvanceUnitsPerInch / 72.0);
				if (gaps == 0 || spare <= 0)
					return;
				int before = 0;
				foreach (var w in words)
				{
					before += w.spacesBefore;
					w.word.X += RenderPdf_Raw.SpreadUnits(spare, gaps, Math.Min(before, gaps)) * 72f / AdvanceUnitsPerInch;
				}
				return;
			}
			PageText end = words[last].word;
			float right = end.X + this.MeasureString(end.Text.TrimEnd(), end.SI, g, out _).Width;
			float extra = gaps == 0 ? 0 : (_textLeft + _textWidth - _blockRight - right) / gaps;
			if (extra <= 0)
				return;
			int passed = 0;
			foreach (var w in words)
			{
				passed += w.spacesBefore;
				w.word.X += extra * passed;
			}
		}

		private static Hashtable ParseHtmlCmd(string token)
		{
			Hashtable ht = new Hashtable();
			int k = 0;
			while (k < token.Length && !char.IsWhiteSpace(token[k]) && token[k] != '>')
				k++;
			while (k < token.Length)
			{
				while (k < token.Length && char.IsWhiteSpace(token[k]))
					k++;
				if (k >= token.Length || token[k] == '>' || token[k] == '/')
					break;
				int start = k;
				while (k < token.Length && !char.IsWhiteSpace(token[k]) && token[k] != '=' && token[k] != '>' && token[k] != '/')
					k++;
				string name = token.Substring(start, k - start).ToLowerInvariant();
				while (k < token.Length && char.IsWhiteSpace(token[k]))
					k++;
				string value = "";
				if (k < token.Length && token[k] == '=')
				{
					k++;
					while (k < token.Length && char.IsWhiteSpace(token[k]))
						k++;
					if (k < token.Length && (token[k] == '"' || token[k] == '\''))
					{
						char q = token[k++];
						int vs = k;
						while (k < token.Length && token[k] != q)
							k++;
						value = token.Substring(vs, k - vs);
						if (k < token.Length)
							k++;
					}
					else
					{
						int vs = k;
						while (k < token.Length && !char.IsWhiteSpace(token[k]) && token[k] != '>')
							k++;
						value = token.Substring(vs, k - vs);
					}
				}
				if (name.Length > 0 && !ht.ContainsKey(name))
					ht.Add(name, value);
			}
			return ht;
		}

		private System.Drawing.SizeF MeasureString(string s, StyleInfo si, Draw.Graphics g, out float descent, int unitsPerInch = 0)
		{
			Draw.StringFormat drawFormat=null;
			System.Drawing.SizeF ms = System.Drawing.SizeF.Empty;
			descent = 0;				
			if (s == null || s.Length == 0)
				return ms;
			try
			{
				// STYLE
				Draw.FontStyle fs = 0;
				if (si.FontStyle == FontStyleEnum.Italic)
					fs |= Draw.FontStyle.Italic;

				// WEIGHT
				switch (si.FontWeight)
				{
					case FontWeightEnum.Bold:
					case FontWeightEnum.Bolder:
					case FontWeightEnum.W500:
					case FontWeightEnum.W600:
					case FontWeightEnum.W700:
					case FontWeightEnum.W800:
					case FontWeightEnum.W900:
						fs |= Draw.FontStyle.Bold;
						break;
					default:
						break;
				}

				var cache = _measureCaches.GetValue(g, _ => new MeasureCache());
				var key = (si.FontFamilyFull, si.FontSize, fs);
				var cached = cache.GetFont(key, si, g, CreateMeasureFont);
				descent = cached.descent;

				var sizeKey = new SizeKey(key.Item1, key.Item2, key.Item3, this.Kerning && !si.Unkerned, this.UnkernedCharacters, unitsPerInch, StretchKerningUnits, s);
				if (cache.TryGetSize(sizeKey, out var known))
					return known;

				System.Drawing.SizeF run = g.MeasureRun(s, cached.font);

				// The run's letters are as tall as the drawn font's ascent and descent, without
				// its line gap; the graphics library's measured cell is taller and includes it.
				ms.Height = si.FontSize * LettersPerPoint(cached.drawn);
				// The width is that of the font the PDF draws the run in, as plain text's is
				// (Style.WrappedHeight), where that font has every character of it. The graphics
				// library can give each glyph whole pixels, as it does on Linux: a 9pt Arial line
				// measured 2% wide there, and lost its last word to the next line.
				ms.Width = cached.drawn != null && Style.HasEveryCharacter(cached.drawn, s)
					? StretchKerningUnits > 0 ? PartWidth(cached.drawn, s, si, unitsPerInch > 0)
						: cached.drawn.GetWidthPoint(s, si.FontSize, this.Kerning, this.UnkernedCharacters, unitsPerInch)
					: RSize.PointsFromPixels(g, run.Width);		// convert to points from pixels
				cache.SetSize(sizeKey, ms);
				return ms;
			}
			finally
			{
				if (drawFormat != null)
					drawFormat.Dispose();
			}
		}

		// The height of a run's letters in points: the ascent and descent of the font the PDF
		// draws it in, from the font's hhea table, as RenderPdf_Raw.MaxLines asks of plain text's
		// last line; the PDF's own estimate where that font is not found. The graphics library's
		// cell ascent and descent run taller for some fonts (Calibri's are 1.22 of its size,
		// its hhea's 1.0), and its measured line is taller still. A font's letters per point of
		// size are looked up once: finding the drawn font is not cheap, and every run is asked.
		private static float LetterHeight(PageText run)
		{
			var key = (run.SI.FontFamily ?? "", run.SI.IsFontBold(), run.SI.FontStyle == FontStyleEnum.Italic);
			float perPoint = _lettersPerPoint.GetOrAdd(key, k =>
				LettersPerPoint(RenderPdf_Raw.DrawnFont(k.Item1, k.Item2, k.Item3)));
			return run.SI.FontSize * perPoint;
		}

		private static float LettersPerPoint(Majorsilence.Pdf.TrueTypeFont ttf) =>
			ttf != null && ttf.UnitsPerEm > 0
				? (float) (ttf.Ascender - ttf.Descender) / ttf.UnitsPerEm
				: 0.905f + 0.212f;

		private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, bool, bool), float> _lettersPerPoint =
			new System.Collections.Concurrent.ConcurrentDictionary<(string, bool, bool), float>();

		private static (Draw.Font, float, Majorsilence.Pdf.TrueTypeFont) CreateMeasureFont((string, float, Draw.FontStyle) key, StyleInfo si, Draw.Graphics g)
		{
			Draw.FontStyle fs = key.Item3;
			var drawn = RenderPdf_Raw.DrawnFont(si.FontFamily, si.IsFontBold(), si.FontStyle == FontStyleEnum.Italic);
			try
			{
				Draw.FontFamily ff = si.GetFontFamily();
				Draw.Font f = new Draw.Font(ff, si.FontSize, fs);
				// following algorithm comes from the C# Font Metrics documentation
				// FontFamily keeps a typeface's metrics for the process (Majorsilence.Forms 26.11.5)
				float descentPixel = si.FontSize * ff.GetCellDescent(fs) / ff.GetEmHeight(fs);
				return (f, RSize.PointsFromPixels(g, descentPixel), drawn);
			}
			catch
			{
				return (new Draw.Font("Arial", si.FontSize, fs), 0f, drawn);	// usually because font not found
			}
		}

		// What a run's size depends on. Not a tuple: one of eight values keeps the last in a nested
		// tuple, which is boxed each time the key is hashed or compared until the JIT has optimised
		// the code, and every word of a text is looked up.
		private readonly record struct SizeKey(string FontFamily, float FontSize, Draw.FontStyle FontStyle, bool Kerning,
			string UnkernedCharacters, int UnitsPerInch, int StretchKerningUnits, string Text);

		// What has been measured with one Graphics. Looking up a font and its metrics is slow, the
		// same words are measured over and over, and a long text is laid out again for every page
		// it is split over, so fonts and measurements are kept for as long as the Graphics lives.
		sealed class MeasureCache
		{
			const int MaxKeptWordSizes = 50000;
			readonly Dictionary<(string, float, Draw.FontStyle), (Draw.Font font, float descent, Majorsilence.Pdf.TrueTypeFont drawn)> _fonts =
				new Dictionary<(string, float, Draw.FontStyle), (Draw.Font, float, Majorsilence.Pdf.TrueTypeFont)>();
			readonly Dictionary<SizeKey, System.Drawing.SizeF> _sizes =
				new Dictionary<SizeKey, System.Drawing.SizeF>();

			public (Draw.Font font, float descent, Majorsilence.Pdf.TrueTypeFont drawn) GetFont((string, float, Draw.FontStyle) key, StyleInfo si, Draw.Graphics g,
				Func<(string, float, Draw.FontStyle), StyleInfo, Draw.Graphics, (Draw.Font, float, Majorsilence.Pdf.TrueTypeFont)> create)
			{
				lock (this)
				{
					if (!_fonts.TryGetValue(key, out var f))
						_fonts[key] = f = create(key, si, g);
					return f;
				}
			}

			public bool TryGetSize(SizeKey key, out System.Drawing.SizeF size)
			{
				lock (this)
					return _sizes.TryGetValue(key, out size);
			}

			public void SetSize(SizeKey key, System.Drawing.SizeF size)
			{
				lock (this)
				{
					if (_sizes.Count >= MaxKeptWordSizes)
						_sizes.Clear();
					_sizes[key] = size;
				}
			}
		}

		static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Draw.Graphics, MeasureCache> _measureCaches =
			new System.Runtime.CompilerServices.ConditionalWeakTable<Draw.Graphics, MeasureCache>();

		#region IEnumerable Members

		public IEnumerator GetEnumerator()
		{
            if (_items == null)
                return null;
			return _items.GetEnumerator();
		}

		#endregion

		#region ICloneable Members

		new public object Clone()
		{
			return this.MemberwiseClone();
		}

		#endregion
	}
}
