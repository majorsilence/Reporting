
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.ComponentModel;            // need this for the properties metadata
using Majorsilence.Forms;
using Majorsilence.Forms.Design;
using System.Xml;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// PropertySubreport - The Rectangle specific Properties
    /// </summary>
    
    internal class PropertySubreport : PropertyReportItem
    {
        public PropertySubreport(DesignXmlDraw d, DesignCtl dc, List<XmlNode> ris) : base(d, dc, ris)
        {
        }

        [LocalizedCategory("Subreport")]
		[LocalizedDisplayName("Subreport_ReportName")]
		[LocalizedDescription("Subreport_ReportName")]
        [Editor(typeof(PropertySubreportUIEditor), typeof(UITypeEditor))]
        public string ReportName
        {
            get { return Draw.GetElementValue(Node, "ReportName", ""); }
            set
            {
                SetValue("ReportName", value);
            }
        }

        [LocalizedCategory("Subreport")]
		[LocalizedDisplayName("Subreport_Parameters")]
		[LocalizedDescription("Subreport_Parameters")]
		[Editor(typeof(PropertySubreportParametersUIEditor), typeof(UITypeEditor))]
        public string Parameters
        {
            get 
            { 
                XmlNode pn = this.Draw.GetNamedChildNode(this.Node, "Parameters");
                return (pn == null || pn.ChildNodes == null || pn.ChildNodes.Count == 0) ? 
                    "none defined" :
                    string.Format("{0} defined", pn.ChildNodes.Count);
            }
        }

        [LocalizedCategory("Subreport")]
		[LocalizedDisplayName("Subreport_NoRows")]
		[LocalizedDescription("Subreport_NoRows")]
        public PropertyExpr NoRows
        {
            get { return new PropertyExpr(this.Draw.GetElementValue(this.Node, "NoRows", "")); }
            set
            {
                if (value.Expression == null || value.Expression.Length == 0)
                    this.RemoveValue("NoRows");
                else
                    this.SetValue("NoRows", value.Expression);
            }
        }

        [LocalizedCategory("Subreport")]
		[LocalizedDisplayName("Subreport_MergeTransactions")]
		[LocalizedDescription("Subreport_MergeTransactions")]
        public bool MergeTransactions
        {
            get { return string.Compare(this.Draw.GetElementValue(this.Node, "MergeTransactions", "true"), "true", true)==0; }
            set
            {
                this.SetValue("MergeTransactions", value? "true": "false");
            }
        }

    }

    internal class PropertySubreportUIEditor : DialogPropertyEditor
    {
        public PropertySubreportUIEditor()
        {
        }

        public override async Task<object> EditValueAsync(ITypeDescriptorContext context, IServiceProvider provider, object value)
        {

            if ((context == null) || (provider == null))
                return value;

            // Access the Property Browser's UI display service
            IDialogEditorService editorService =
                (IDialogEditorService)provider.GetService(typeof(IDialogEditorService));

            if (editorService == null)
                return value;

            // Create an instance of the UI editor form
            PropertySubreport pr = context.Instance as PropertySubreport;
            if (pr == null)
                return value;

            using (SingleCtlDialog scd = new SingleCtlDialog(pr.DesignCtl, pr.Draw, pr.Nodes, SingleCtlTypeEnum.SubreportCtl, null))
            {
                // Display the UI editor dialog
                if (await editorService.ShowDialogAsync(scd) == DialogResult.OK)
                {
                    // Return the new property value from the UI editor form
                    return pr.ReportName;
                }

                return value;
            }
        }
    }

    internal class PropertySubreportParametersUIEditor : DialogPropertyEditor
    {
        public PropertySubreportParametersUIEditor()
        {
        }

        public override async Task<object> EditValueAsync(ITypeDescriptorContext context, IServiceProvider provider, object value)
        {

            if ((context == null) || (provider == null))
                return value;

            // Access the Property Browser's UI display service
            IDialogEditorService editorService =
                (IDialogEditorService)provider.GetService(typeof(IDialogEditorService));

            if (editorService == null)
                return value;

            // Create an instance of the UI editor form
            PropertySubreport pr = context.Instance as PropertySubreport;
            if (pr == null)
                return value;

            using (SingleCtlDialog scd = new SingleCtlDialog(pr.DesignCtl, pr.Draw, pr.Nodes, SingleCtlTypeEnum.SubreportCtl, null))
            {
                // Display the UI editor dialog
                if (await editorService.ShowDialogAsync(scd) == DialogResult.OK)
                {
                    // Return the new property value from the UI editor form
                    return pr.Parameters;
                }

                return value;
            }
        }
    }

}
