
using System;
using System.Collections.Generic;
using System.Text;
using System.ComponentModel;            // need this for the properties metadata
using System.Xml;
using System.Globalization;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Design;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// PropertyAction - 
    /// </summary>
    [TypeConverter(typeof(PropertyBorderConverter)),
       Editor(typeof(PropertyBorderUIEditor), typeof(System.Drawing.Design.UITypeEditor))]
    internal class PropertyBorder : IReportItem
    {
        PropertyReportItem pri;
        string[] _subitems;
        string[] _names;

        public PropertyBorder(PropertyReportItem ri)
        {
            pri = ri;
            _names = null;
            _subitems = new string[] { "Style", "", "" };
        }

        public PropertyBorder(PropertyReportItem ri, params string[] names)
        {
            pri = ri;
            _names = names;

            if (names == null)
            {
                _subitems = new string[] { "Style", "", "" };
            }
            else
            {
                // now build the array used to get/set values
                _subitems = new string[names.Length + 3];
                int i = 0;
                foreach (string s in names)
                    _subitems[i++] = s;

                _subitems[i++] = "Style";
            }
        }

        internal string[] Names
        {
            get { return _names; }
        }
        
        public override string ToString()
        {
            _subitems[_subitems.Length - 2] = "BorderStyle";
            _subitems[_subitems.Length - 1] = "Default";
            return pri.GetWithList("none", _subitems);
        }
        #region IReportItem Members
        public PropertyReportItem GetPRI()
        {
            return this.pri;
        }

        #endregion
    }

    internal class PropertyBorderConverter : StringConverter
    {
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
        {
            return false;
        }

        public override bool CanConvertTo(ITypeDescriptorContext context,
                                          System.Type destinationType)
        {
            if (destinationType == typeof(PropertyBorder))
                return true;
            
            return base.CanConvertTo(context, destinationType);
        }

        public override object ConvertTo(ITypeDescriptorContext context, 
            CultureInfo culture, object value, Type destinationType)
        {
            if (destinationType == typeof(string) && value is PropertyBorder)
            {
                PropertyBorder pb = value as PropertyBorder;
                return pb.ToString();
            }

            return base.ConvertTo(context, culture, value, destinationType);
        }

    }

    internal class PropertyBorderUIEditor : DialogPropertyEditor
    {
        public PropertyBorderUIEditor()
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
            IReportItem iri = context.Instance as IReportItem;
            if (iri == null)
                return value;
            PropertyReportItem pri = iri.GetPRI();

            PropertyBorder pb = value as PropertyBorder;
            if (pb == null)
                return value;

            using (SingleCtlDialog scd = new SingleCtlDialog(pri.DesignCtl, pri.Draw, pri.Nodes, SingleCtlTypeEnum.BorderCtl, pb.Names))
            {
                // Display the UI editor dialog
                if (await editorService.ShowDialogAsync(scd) == DialogResult.OK)
                {
                    // Return the new property value from the UI editor form
                    return new PropertyBorder(pri, pb.Names);
                }

                return value;
            }

        }
    }
}