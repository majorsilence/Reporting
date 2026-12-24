using System.Drawing;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Drawing2D;

using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlDesign
{
	/// <summary>
	/// It's very crazy control. Need replace it. TODO
	/// </summary>
    public class ColorPicker : ComboBox
    { 
        private const int RECTCOLOR_LEFT = 4;
        private const int RECTCOLOR_TOP = 2;
        private const int RECTCOLOR_WIDTH = 10;
        // Made when it is first opened: in a browser the first window an application makes fills the page.
        ColorPickerPopup _DropListBox;

        public ColorPicker()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList; // DropDownList
            DropDownHeight = 1;
            Font = new Font("Arial", 8, FontStyle.Bold | FontStyle.Italic);

			if (!DesignMode)
			{
				Items.AddRange(StaticLists.ColorList);
			}

            DrawItem += ColorPicker_DrawItem;
        }

        private void ColorPicker_DrawItem(object sender, DrawItemEventArgs e) => OnDrawItem(e);

        public override string Text
        {
            get
            {
                return base.Text;
            }
            set
            {
                string v = value == null ? "" : value;
                if (!this.Items.Contains(v))    // make sure item is always in the list
                    this.Items.Add(v);
                base.Text = v;
            }
        }
        private void OnDrawItem(DrawItemEventArgs e)
        {
            Graphics g = e.Graphics;
            // The bounds and the canvas are in the display's pixels, the sizes here are logical: at a
            // display scale of 2 the colour would be drawn at half its size, in the corner of the field.
            float scale = ChromePalette.Scale(this);
            GraphicsState unscaled = g.Save();
            g.ScaleTransform(scale, scale);
            var bounds = new RectangleF(e.Bounds.X / scale, e.Bounds.Y / scale, e.Bounds.Width / scale, e.Bounds.Height / scale);
            Color BlockColor = Color.Empty;
            int left = RECTCOLOR_LEFT;
            if (e.State == DrawItemState.Selected || e.State == DrawItemState.None)
            {
                using var back = new SolidBrush(e.BackColor);
                g.FillRectangle(back, bounds);
            }
            if (e.Index == -1)
            {
                BlockColor = SelectedIndex < 0 ? BackColor : DesignerUtility.ColorFromHtml(this.Text, Color.Empty);
            }
            else
                BlockColor = DesignerUtility.ColorFromHtml((string)this.Items[e.Index], Color.Empty);
            // Fill rectangle
            if (BlockColor.IsEmpty && this.Text.StartsWith("="))
            {
                using var ink = new SolidBrush(ChromePalette.AccentText);
                g.DrawString("fx", this.Font, ink, bounds);
            }
            else
            {
                using var fill = new SolidBrush(BlockColor);
                g.FillRectangle(fill, bounds.Left + left, bounds.Top + RECTCOLOR_TOP, RECTCOLOR_WIDTH,
                    bounds.Height - 2 * RECTCOLOR_TOP);
            }
            g.Restore(unscaled);
        }

        protected override void OnDropDownOpened(System.EventArgs e)
        {
            base.OnDropDownOpened(e);
            _DropListBox ??= new ColorPickerPopup(this);
            _DropListBox.Location = this.PointToScreen(new Point(0, this.Height));
            _DropListBox.Show();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _DropListBox?.Dispose();
            base.Dispose(disposing);
        }
    }
}
