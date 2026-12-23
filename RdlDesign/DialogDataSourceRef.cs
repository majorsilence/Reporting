using System;
using System.Collections;
using System.ComponentModel;
using Majorsilence.Forms;
using System.Text;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;


namespace Majorsilence.Reporting.RdlDesign
{
	/// <summary>
	/// Summary description for DialogDataSourceRef.
	/// </summary>
	public partial class DialogDataSourceRef 
	{
			public DialogDataSourceRef()
		{
			//
			// Required for Windows Form Designer support
			//
			InitializeComponent();
			LayOut();

			string[] items = RdlEngineConfig.GetProviders();

			cbDataProvider.Items.AddRange(items);

			this.cbDataProvider.SelectedIndex = 0;
			this.bOK.Enabled = false;		
		}

		private DialogRows _rows;

		private void LayOut()
		{
			_rows = new DialogRows()
				.Field(DesignerDialogs.Label("Dialog.DataSourceRef.PassPhrase"), tbPassword, label6, tbPassword2)
				.Space(4)
				.Note(label2)
				.Line(tbFilename, bGetFilename)
				.Space(4)
				.Field(label3, cbDataProvider, lODBC, cbOdbcNames)
				.Note(label4)
				.Fill(60, tbConnection)
				.Line(ckbIntSecurity)
				.Note(label5)
				.Line(tbPrompt);
			ShowOdbcNames(false);
			DialogStyle.Arrange(this, DesignerDialogs.Header(this, Commands.DesignerCommandIds.DataCreateSharedDataSource, label1.Text),
				_rows, bOK, bCancel, new System.Drawing.Size(600, 480), true, left: new[] { bTestConnection });
		}

		private void ShowOdbcNames(bool show)
		{
			_rows.Show(lODBC, show);
			_rows.Show(cbOdbcNames, show);
		}

		private async void bGetFilename_Click(object sender, System.EventArgs e)
		{
			SaveFileDialog sfd = new SaveFileDialog();
			sfd.Filter = Strings.DialogDataSourceRef_bGetFilename_Click_DSRFilter;
			sfd.FilterIndex = 1;
			if (tbFilename.Text.Length > 0)
				sfd.FileName = tbFilename.Text;
			else
				sfd.FileName = "*.dsr";

			sfd.Title = Strings.DialogDataSourceRef_bGetFilename_Click_DSRTitle;
			sfd.OverwritePrompt = true;
			sfd.DefaultExt = "dsr";
			sfd.AddExtension = true;
            try
            {
                if (await sfd.ShowDialogAsync(this) == DialogResult.OK)
                    tbFilename.Text = sfd.FileName;
            }
            finally
            {
                sfd.Dispose();
            }
		}

		private void validate_TextChanged(object sender, System.EventArgs e)
		{
			if (this.tbFilename.Text.Length > 0 &&
				this.tbPassword.Text.Length > 0 &&
				this.tbPassword.Text == this.tbPassword2.Text &&
				this.tbConnection.Text.Length > 0)
				bOK.Enabled = true;
			else
				bOK.Enabled = false;
			return;
		}

		private async void bOK_Click(object sender, System.EventArgs e)
		{
			// Build the ConnectionProperties XML
			StringBuilder sb = new StringBuilder();
			sb.Append("<ConnectionProperties>");
			sb.AppendFormat("<DataProvider>{0}</DataProvider>", 
				this.cbDataProvider.Text);
			sb.AppendFormat("<ConnectString>{0}</ConnectString>", 
				Escaped(this.tbConnection.Text));
			sb.AppendFormat("<IntegratedSecurity>{0}</IntegratedSecurity>", 
				this.ckbIntSecurity.Checked? "true": "false");
			if (this.tbPrompt.Text.Length > 0)
				sb.AppendFormat("<Prompt>{0}</Prompt>",
					Escaped(this.tbPrompt.Text));
			sb.Append("</ConnectionProperties>");
			try
			{
				Rdl.DataSourceReference.Create(tbFilename.Text, sb.ToString(), tbPassword.Text);
			}
			catch (Exception ex)
			{
				await MessageBox.ShowAsync(this, ex.Message, Strings.DialogDataSourceRef_bOK_Click_UnableCreateDSR);
				return;
			}

			DialogResult = DialogResult.OK;
		}

		// text as XML content; the "&" first, or those of the other escapes would be escaped again
		private static string Escaped(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;");

		private async void bTestConnection_Click(object sender, System.EventArgs e)
		{
			if (await DesignerUtility.TestConnectionAsync(this.cbDataProvider.Text, tbConnection.Text, this))
				await MessageBox.ShowAsync(this, Strings.DialogDatabase_Show_ConnectionSuccessful, Strings.DesignerUtility_Show_TestConnection);

		}

		private void cbDataProvider_SelectedIndexChanged(object sender, System.EventArgs e)
		{
			if (cbDataProvider.Text == "ODBC")
			{
				ShowOdbcNames(true);
				DesignerUtility.FillOdbcNames(cbOdbcNames);
			}
			else
			{
				ShowOdbcNames(false);
			}

		}

		private void cbOdbcNames_SelectedIndexChanged(object sender, System.EventArgs e)
		{
			tbConnection.Text = "dsn=" + cbOdbcNames.Text + ";";
		}
	}
}
