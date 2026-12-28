using System;

namespace Majorsilence.Reporting.Rdl
{
	public class PageText : PageItem, ICloneable
	{
		string text;            // the text
		float descent;          // in some cases the Font descent will be recorded; 0 otherwise
		bool bGrow;
		bool _NoClip = false;		// on drawing disallow clipping
		bool _ClipSides = false;	// on drawing cut a line too wide for the box at its sides
		bool _NoWrap = false;		// break the text only at its own line breaks, never to fit the width
		PageTextHtml _HtmlParent = null;

		public PageText(string t)
		{
			text = t;
			descent = 0;
			bGrow = false;
		}

		public PageTextHtml HtmlParent
		{
			get { return _HtmlParent; }
			set { _HtmlParent = value; }
		}

		public string Text
		{
			get { return text; }
			set { text = value; }
		}

		public float Descent
		{
			get { return descent; }
			set { descent = value; }
		}
		public bool NoClip
		{
			get { return _NoClip; }
			set { _NoClip = value; }
		}

		internal bool ClipSides
		{
			get { return _ClipSides; }
			set { _ClipSides = value; }
		}

		internal bool NoWrap
		{
			get { return _NoWrap; }
			set { _NoWrap = value; }
		}

		// How much narrower than the box, on the right, its lines break; they are still drawn
		// and aligned against the box's full width (Textbox.WrapInsetPoints).
		internal float WrapInset { get; set; }

		public bool CanGrow
		{
			get { return bGrow; }
			set { bGrow = value; }
		}

		// A box whose CanGrow was left out wraps and draws every line (as the Windows
		// renderer does), without growing the row it sits in. Explicit CanGrow=false clips.
		internal bool AllowOverflow { get; set; }
		#region ICloneable Members

		new public object Clone()
		{
			return this.MemberwiseClone();
		}

		#endregion
	}
}