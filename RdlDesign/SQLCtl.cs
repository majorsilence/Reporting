using System;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using Majorsilence.Forms;
using System.Text;
using System.Xml;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// Summary description for ReportCtl.
    /// </summary>
    internal partial class SQLCtl
    {

        string _DataSource;
        DataTable _QueryParameters;

        internal SQLCtl(DesignXmlDraw dxDraw, string datasource, string sql, DataTable queryParameters)
        {
            _Draw = dxDraw;
            _DataSource = datasource;
            _QueryParameters = queryParameters;
            // This call is required by the Windows.Forms Form Designer.
            InitializeComponent();
            LayOut();

            // Initialize form using the style node values
            InitValues(sql);
        }

        private void LayOut()
        {
            DesignerDialogs.SqlSplit(splitContainer1, tvTablesColumns, bMove, tbSQL);
            var content = new Panel { Padding = DialogStyle.ContentPadding, MinimumSize = new System.Drawing.Size(480, 220) };
            content.Controls.Add(splitContainer1);
            DialogStyle.Arrange(this, DesignerDialogs.Header(this, "Ribbon.Menu.DataSets", "Dialog.Sql.About"), content, bOK, bCancel,
                new System.Drawing.Size(760, 480), true);
        }

        private void InitValues(string sql)
        {
			this.tbSQL.Text = sql.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

        }

        /// <summary>
        /// Fills out the tables, columns and parameters. Before the dialog is shown: reading the tables may ask for the
        /// pass phrase of a shared data source.
        /// </summary>
        internal async Task LoadTablesAsync()
        {
            // Get the schema information
            List<SqlSchemaInfo> si = await DesignerUtility.GetSchemaInfoAsync(_Draw, _DataSource);

            // suppress redraw until tree view is complete
            tvTablesColumns.BeginUpdate();
            if (si != null && si.Count > 0)
            {
                TreeNode ndRoot = new TreeNode("Tables");
                tvTablesColumns.Nodes.Add(ndRoot);
                bool bView = false;
                foreach (SqlSchemaInfo ssi in si)
                {
                    if (!bView && ssi.Type == "VIEW")
                    {	// Switch over to views
                        ndRoot = new TreeNode("Views");
                        tvTablesColumns.Nodes.Add(ndRoot);
                        bView = true;
                    }

                    // Add the node to the tree
                    TreeNode aRoot = new TreeNode(ssi.Name);
                    ndRoot.Nodes.Add(aRoot);
                    aRoot.Nodes.Add("");
                }
            }
            // Now do parameters
            TreeNode qpRoot = null;
            foreach (DataRow dr in _QueryParameters.Rows)
            {
                if (dr[0] == DBNull.Value || dr[1] == null)
                    continue;
                string pName = (string)dr[0];
                if (pName.Length == 0)
                    continue;
                if (qpRoot == null)
                {
                    qpRoot = new TreeNode("Query Parameters");
                    tvTablesColumns.Nodes.Add(qpRoot);
                }
                if (pName[0] != '@')
                {
                    pName = "@" + pName;
                }
                // Add the node to the tree
                TreeNode aRoot = new TreeNode(pName);
                qpRoot.Nodes.Add(aRoot);
            }

            tvTablesColumns.EndUpdate();
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal string SQL
        {
            get { return tbSQL.Text; }
            set { tbSQL.Text = value; }
        }

        private void bOK_Click(object sender, System.EventArgs e)
        {
            this.DialogResult = DialogResult.OK;
        }
        private async void tvTablesColumns_BeforeExpand(object sender, Majorsilence.Forms.TreeViewCancelEventArgs e)
        {
            await ExpandTableAsync(e.Node);
        }

        private async Task ExpandTableAsync(TreeNode tNode)
        {
            if (tNode.Parent == null)	// Check for Tables or Views
                return;

            if (tNode.FirstNode.Text != "")	// Have we already filled it out?
                return;

            // Need to obtain the column information for the requested table/view
            string sql = "SELECT * FROM " + DesignerUtility.NormalizeSqlName(tNode.Text);
            List<SqlColumn> tColumns = await DesignerUtility.GetSqlColumnsAsync(_Draw, _DataSource, sql);
            if (tColumns == null)       // no connection; the user has been told
                return;

            // suppress redraw until tree view is complete
            tvTablesColumns.BeginUpdate();
            bool bFirstTime = true;
            foreach (SqlColumn sc in tColumns)
            {
                if (bFirstTime)
                {
                    bFirstTime = false;
                    tNode.FirstNode.Text = sc.Name;
                }
                else
                    tNode.Nodes.Add(sc.Name);
            }

            tvTablesColumns.EndUpdate();
        }

        private async void bMove_Click(object sender, System.EventArgs e)
        {
            if (tvTablesColumns.SelectedNode == null ||
                tvTablesColumns.SelectedNode.Parent == null)
                return;		// this is the Tables/Views node

            TreeNode node = (TreeNode)tvTablesColumns.SelectedNode;
            string t = node.Text;
            if (tbSQL.Text == "")
            {
                if (node.Parent.Parent == null)
                {	// select table; generate full select for table
                    await ExpandTableAsync(node);	// make sure we've obtained the columns
                    if (node.FirstNode.Text == "")      // we could not; the user has been told
                        return;

                    StringBuilder sb = new StringBuilder("SELECT ");
                    TreeNode next = (TreeNode)node.FirstNode;
                    while (true)
                    {
                        sb.Append(DesignerUtility.NormalizeSqlName(next.Text));
                        next = (TreeNode)next.NextNode;
                        if (next == null)
                            break;
                        sb.Append(", ");
                    }
                    sb.Append(" FROM ");
                    sb.Append(DesignerUtility.NormalizeSqlName(node.Text));
                    t = sb.ToString();
                }
                else
                {	// select column; generate select of that column	
                    t = "SELECT " + DesignerUtility.NormalizeSqlName(node.Text) + " FROM " + DesignerUtility.NormalizeSqlName(node.Parent.Text);
                }
            }

            tbSQL.SelectedText = t;
        }

		private void tbSQL_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.Control && (e.KeyCode == Keys.A))
			{
				if (sender != null)
					((TextBox)sender).SelectAll();
				e.Handled = true;
			}
		}
    }
}
