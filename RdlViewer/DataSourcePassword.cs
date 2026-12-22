
using System;
using System.Collections;
using System.ComponentModel;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// Summary description for ZoomTo.
    /// </summary>
    public partial class DataSourcePassword 
    {

        public DataSourcePassword()
        {
            //
            // Required for Windows Form Designer support
            //
            InitializeComponent();
            DialogStyle.Arrange(this, new DialogHeader(Text), new DialogRows().Note(label1).Line(tbPassPhrase), bOK, bCancel, new System.Drawing.Size(420, 180));

        }

        public string PassPhrase
        {
            get { return tbPassPhrase.Text; }
        }
    }
}
