
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>
    /// Summary description for DialogFindByKey.
    /// </summary>
    public partial class DialogFindByKey 
    {

        internal DialogFindByKey(DesignXmlDraw dxd)
        {
            _Draw = dxd;
            //
            // Required for Windows Form Designer support
            //
            InitializeComponent();

            // populate the keys
            SortedList<string, string> keys = _Draw.GetAllKeys();
            foreach (string key in keys.Keys)
                lbKeyList.Items.Add(key);
            LayOut();
        }

        private void LayOut()
        {
            lbKeyList.TabIndex = 0;
            var rows = new DialogRows().Fill(120, lbKeyList);
            var header = new DialogHeader(Text, label1.Text,
                (h, size) => MapIcons.Render(h, MapCommandIds.ShapesFindByKey, size, ChromePalette.AccentText));
            // the header says it
            Controls.Remove(label1);
            label1.Dispose();
            DialogStyle.Arrange(this, header, rows, bOK, bCancel, new System.Drawing.Size(400, 420), resizable: true);
        }

        private void bOK_Click(object sender, EventArgs e)
        {
            // ListBox.SelectedIndices is IEnumerable<int> in Majorsilence.Forms (no .Count) --
            // the capacity hint isn't worth materializing the sequence just to size the list.
            List<string> select = new List<string>();
            foreach (int si in lbKeyList.SelectedIndices)
            {
                select.Add(lbKeyList.Items[si].ToString());
            }

            _Draw.SelectByKey(select);

            this.Close();
        }

        private void bCancel_Click(object sender, EventArgs e)
        {
            this.Close();
        }
    }

}
