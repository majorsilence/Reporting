
using System;
using System.Collections;
using System.ComponentModel;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// Summary description for FindTab.
    /// </summary>
    internal partial class FindTab 
    {
        public FindTab()
        {
            //
            // Required for Windows Form Designer support
            //
            InitializeComponent();
            LayOut();
        }

        internal FindTab(RdlEditPreview pad)
        {
            rdlEdit = pad;
			rdlEdit.FindTab = this;
            InitializeComponent();
            LayOut();
		}

        private DialogFooter _footer;

        // The buttons of the three pages share the row at the bottom; those of the page that shows are there.
        private void LayOut()
        {
            Add(tabFind, Commands.DesignerCommandIds.EditFind, new DialogRows()
                .Field(label1, txtFind)
                .Under(chkCase)
                .Field(new Label { Text = groupBox1.Text }, new DialogRows().Line(radioDown, radioUp)));
            Add(tabReplace, Commands.DesignerCommandIds.EditReplace, new DialogRows()
                .Field(label3, txtFindR)
                .Field(label2, txtReplace)
                .Under(chkMatchCase));
            Add(tabGoTo, Commands.DesignerCommandIds.EditGoTo, new DialogRows()
                .Field(label4, txtLine));

            _footer = DialogStyle.Arrange(this, null, tcFRG, btnNext, btnCancel, new System.Drawing.Size(620, 250),
                between: new[] { bCloseReplace, btnReplaceAll, btnReplace, btnFindNext, bCloseGoto, btnGoto });
            ShowButtons();
        }

        private void Add(TabPage page, string iconKey, DialogRows rows)
        {
            page.Controls.Clear();
            rows.Dock = DockStyle.Fill;
            page.Controls.Add(rows);
            tcFRG.Add(page, null, DesignerDialogs.Picture(iconKey));
        }

        private void ShowButtons()
        {
            TabPage page = tcFRG.SelectedTab;
            btnCancel.Visible = btnNext.Visible = page == tabFind;
            bCloseReplace.Visible = btnReplaceAll.Visible = btnReplace.Visible = btnFindNext.Visible = page == tabReplace;
            bCloseGoto.Visible = btnGoto.Visible = page == tabGoTo;
            Button accept = page == tabReplace ? btnFindNext : page == tabGoTo ? btnGoto : btnNext;
            AcceptButton = accept;
            CancelButton = page == tabReplace ? bCloseReplace : page == tabGoTo ? bCloseGoto : btnCancel;
            _footer.Primary = accept;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            FocusField();
        }

        private void FocusField() => (tcFRG.SelectedTab == tabReplace ? txtFindR : tcFRG.SelectedTab == tabGoTo ? txtLine : txtFind).Focus();

        private void btnNext_Click(object sender, System.EventArgs e)
        {
            rdlEdit.FindNext(this, txtFind.Text, chkCase.Checked, radioUp.Checked);
        }

        private void txtFind_TextChanged(object sender, System.EventArgs e)
        {
            if (txtFind.Text == "")
                btnNext.Enabled = false;
            else
                btnNext.Enabled = true;
        }

        private void btnFindNext_Click(object sender, System.EventArgs e)
        {
            rdlEdit.FindNext(this, txtFindR.Text, chkMatchCase.Checked, false);
            txtFind.Focus();
        }

        private void btnReplace_Click(object sender, System.EventArgs e)
        {
            rdlEdit.ReplaceNext(this, txtFindR.Text, txtReplace.Text, chkCase.Checked);
            txtFindR.Focus();
        }

        private void txtFindR_TextChanged(object sender, System.EventArgs e)
        {
            bool bEnable = (txtFindR.Text == "") ? false : true;
            btnFindNext.Enabled = bEnable;
            btnReplace.Enabled = bEnable;
            btnReplaceAll.Enabled = bEnable;

        }

        private void btnReplaceAll_Click(object sender, System.EventArgs e)
        {

            rdlEdit.ReplaceAll(this, txtFindR.Text, txtReplace.Text, chkMatchCase.Checked);
            txtFindR.Focus();
        }

        private async void btnGoto_Click(object sender, System.EventArgs e)
        {
            try
            {
                try
                {
                    int nLine = Int32.Parse(txtLine.Text);
                    rdlEdit.Goto(this, nLine);
                }
                catch (Exception ex)
                {
                    await MessageBox.ShowAsync(this, ex.Message, Strings.FindTab_ShowE_InvalidLN);
                }

                txtLine.Focus();

            }
            catch (Exception er)
            {
                er.ToString();
            }
        }

        private void btnCancel_Click(object sender, System.EventArgs e)
        {
            Close();
        }

        private void tcFRG_SelectedIndexChanged(object sender, System.EventArgs e)
        {
            ShowButtons();
            // with the arrow keys the list keeps the keyboard, so that the next arrow goes on from there
            if (!tcFRG.List.Focused)
                FocusField();
        }

		private void FindTab_FormClosed(object sender, FormClosedEventArgs e)
		{
			rdlEdit.ClearSearchHighlight();
		}

		public void FindNextClick()
		{
			if (!String.IsNullOrEmpty(txtFind.Text))
				btnNext.PerformClick();
		}
    }
}
