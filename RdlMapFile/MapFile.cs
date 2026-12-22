using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using Majorsilence.Forms;
using System.Xml;
using System.IO;
using Majorsilence.Reporting.RdlViewer.Shell;
using RdlMapFile.Resources;

namespace Majorsilence.Reporting.RdlMapFile
{
    public partial class MapFile : Form
    {
        private const int ShapesWidth = 264;
        private const int PropertiesWidth = 288;

        private readonly MapState _state;
        private DesignXmlDraw map;
        private readonly ShapeList _shapes;
        private readonly SidePanel _shapesPanel;
        private readonly SidePanel _propertiesPanel;
        private readonly Splitter _shapesSplitter;
        private readonly Splitter _propertiesSplitter;

        /// <summary>Opens the designer.</summary>
        /// <param name="file">The map to open; null for a new one.</param>
        public MapFile(string file)
        {
            _state = MapState.Load();
            ThemeApplier.Apply(null, _state.Theme, null);       // before anything is painted

            InitializeComponent();
            map = new DesignXmlDraw { Name = "map", TabIndex = 0, Zoom = 1F };
            _shapes = new ShapeList(map) { Name = "shapes", TabIndex = 1 };
            _shapes.DeleteRequested += (sender, e) => _chrome.Commands[MapCommandIds.EditDelete].Execute();
            _shapesPanel = new SidePanel("shapesPanel", MapStrings.Get("Shapes.Title"), _shapes, DockStyle.Left, ShapesWidth);
            _propertiesPanel = new SidePanel("propertiesPanel", MapStrings.Get("Panel.Properties"), pgXmlNode, DockStyle.Right, PropertiesWidth);
            _shapesSplitter = new Splitter { Name = "shapesSplitter", Dock = DockStyle.Left, Width = 4, MinSize = 160, MinExtra = 240 };
            _propertiesSplitter = new Splitter { Name = "propertiesSplitter", Dock = DockStyle.Right, Width = 4, MinSize = 200, MinExtra = 240 };

            _chrome = new MapChrome(this, mainTC, map, _shapes, components);
            RegisterCommands();
            _chrome.Build();

            // docked controls are laid out from the last one added to the first: the map's tab is on top,
            // and the canvas takes what is left
            Controls.Add(new CanvasHost(map));
            Controls.Add(_propertiesSplitter);
            Controls.Add(_propertiesPanel);
            Controls.Add(_shapesSplitter);
            Controls.Add(_shapesPanel);
            Controls.Add(_chrome.StatusBar);
            Controls.Add(_chrome.Ribbon);
            Controls.Add(_chrome.DocumentRow);

            map.ZoomChange += _ => _chrome.ShowZoom();
            map.XmlChange += map_XmlChange;
            map.SelectionChange += map_SelectionChange;
            map.ToolChange += _ => _chrome.SyncViewCommands();
            map.PointerChange += _ => _chrome.ShowPointer();
            this.Closing += MapFile_Closing;

            if (file != null)
            {
                map.SetMapFile(file);
                if (map.MapDoc == null)      // failed to open?
                    map.SetNew();           //  yes, just start a new one
            }
            else
                map.SetNew();
            ShowSaved();
        }

        // The pictures are drawn in the theme's text colour, at the display's scale.
        protected override void OnThemeChanged(EventArgs e)
        {
            _chrome?.ApplyThemeColors();
            base.OnThemeChanged(e);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            _chrome.ApplyThemeColors();
            _chrome.PlaceNewReportButton();     // the tab's text has another width in the display's pixels
        }

        // The window knows the scale of the display it is on once it is shown; it was built before.
        protected override void OnLoad(EventArgs e)
        {
            _chrome.ApplyThemeColors();
            base.OnLoad(e);
        }

        private bool _closeConfirmed;

        // The Closing event is synchronous and cancelable, but the "save changes?" and Save As dialogs are
        // awaited: a modified map cancels this close, asks, and closes again once the user has answered.
        void MapFile_Closing(object sender, CancelEventArgs e)
        {
            if (_closeConfirmed || !map.Modified)
                return;

            e.Cancel = true;
            _ = ConfirmAndCloseAsync();
        }

        private async System.Threading.Tasks.Task ConfirmAndCloseAsync()
        {
            if (await OkToCloseAsync())
            {
                _closeConfirmed = true;
                Close();
            }
        }

        void map_SelectionChange(DesignXmlDraw dxd)
        {
            XmlNode sNode = dxd.SelectedItem;
            ShowPropertiesHeader();
            _chrome.SyncViewCommands();
            if (sNode == null)
            {
                pgXmlNode.SelectedObject = null;
                return;
            }

            switch (sNode.Name)
            {
                case "Text":
                    pgXmlNode.SelectedObject = new PropertyText(this.map);
                    break;
                case "Polygon":
                    pgXmlNode.SelectedObject = new PropertyPolygon(this.map);
                    // expand the Keys property.  Makes it easier for user to identify the polygon
                    GridItem keys = findPropertyItem("Keys", findPropertyRoot());
                    if (keys != null)
                        keys.Expanded = true;
                    break;
                case "Lines":
                    pgXmlNode.SelectedObject = new PropertyLine(this.map);
                    break;
                default:
                    pgXmlNode.SelectedObject = null;
                    break;
            }

        }
        
        private GridItem findPropertyRoot()
        {
            // get the root item
            GridItem root = pgXmlNode.SelectedGridItem;
            if (root == null)
                return null;
            while (root.Parent != null)
            {
                root = root.Parent;
            }
            return root;
        }
        
        private GridItem findPropertyItem(string label, GridItem root) 
        {
            if (root == null)
                return null;
            if (root.Label == label)
                return root;
            // search the property grid's item tree for the indicated item
            foreach (GridItem gi in root.GridItems)
            {
                GridItem result = findPropertyItem(label, gi);
                if (result != null)
                    return result;
            }
            return null;
        }
 
        // The header names the shape whose properties show: the first, when several are selected.
        private void ShowPropertiesHeader()
        {
            if (map.SelectedList.Count == 1)
            {
                (string title, string name) = ShapeNames.Titled(map, map.SelectedItem, _shapes.NumberOf(map.SelectedItem));
                _propertiesPanel.Header.Set(MapIcons.OfShape(map.SelectedItem.Name), title, name);
            }
            else if (map.SelectedList.Count > 1)
                _propertiesPanel.Header.Set(null, MapStrings.Format("Status.Selected", map.SelectedList.Count), "");
            else
                _propertiesPanel.Header.Set(null, MapStrings.Get("Panel.Properties"), "");
        }

        void map_XmlChange(DesignXmlDraw dxd)
        {
            pgXmlNode.Refresh();
            ShowPropertiesHeader();
            SetTitle(true);
            _chrome.SyncViewCommands();
        }

        // The map is as its file has it: just opened, saved, or new.
        private void ShowSaved()
        {
            SetTitle(false);
            _chrome.SyncViewCommands();
        }

        private DialogResult AskToSave()
        {
            return MessageBox.Show(string.Format(Strings.MapFile_ShowB_WantSave, map.File == null ? Strings.MapFile_ShowB_Untitled : Path.GetFileName(map.File)),
                Strings.MapFile_ShowB_RdlMapFileDesigner, MessageBoxButtons.YesNoCancel);
        }

        private async System.Threading.Tasks.Task<bool> OkToCloseAsync()
        {
            if (!map.Modified)
                return true;

            DialogResult mb = AskToSave();
            if (mb == DialogResult.Cancel)
                return false;

            if (mb == DialogResult.No)
                return true;

            return await SaveAsync();
        }

        private async System.Threading.Tasks.Task<bool> SaveAsync()
        {
            // need to save file first then exit
            if (map.File == null && !await SaveAsAsync())
                return false;

            return WriteMapFile();
        }

        private bool WriteMapFile()
        {
            string file = map.File;

            StreamWriter writer = null;
            bool bOK = true;
            try
            {
                writer = new StreamWriter(file);
                writer.Write(map.MapSource);
                map.Modified = false;
                map.ClearUndo();
                ShowSaved();
            }
            catch (Exception ae)
            {
                bOK = false;
                MessageBox.Show(ae.Message + "\r\n" + ae.StackTrace);
            }
            finally
            {
                writer?.Close();        // null when the file cannot be written at all
            }
            if (bOK)
                map.Modified = false;
            return bOK;
                   
        }
/// <summary>
/// Asks user for file name and sets the map file name to user specified one
/// </summary>
/// <returns></returns>
        private async System.Threading.Tasks.Task<bool> SaveAsAsync()
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.DefaultExt = "xml";
            sfd.Filter = Strings.MapFile_SaveAs_RDL_MapFilesFilter;
            sfd.FilterIndex = 1;
            sfd.CheckFileExists = false;
            bool rc = false;
            try
            {
                if ( sfd.ShowDialog(this) == DialogResult.OK)
                {
                    map.File = sfd.FileName;
                    rc = true;
                }
            }
            finally
            {
                sfd.Dispose();
            }
            return rc;
        }

        private void SetTitle(bool bModified)
        {
            string title = Strings.MapFile_SetTitle_fyiReporting_MapFile_Designer + " - " +
                (map.File ?? Strings.MapFile_SetTitle_untitled) +
                (bModified ? "*" : "");

            if (Text != title)
                Text = title;
            _chrome.ShowDocument(map.File == null ? Strings.MapFile_SetTitle_untitled : Path.GetFileName(map.File), map.File ?? "", bModified);
        }

        private async System.Threading.Tasks.Task OpenAsync()
        {
            if (!await OkToCloseAsync())
                return;

            OpenFileDialog ofd = new OpenFileDialog();
            ofd.DefaultExt = "xml";
            ofd.Filter = Strings.MapFile_openToolStripMenuItem_Click_OpenMap;
            ofd.FilterIndex = 1;
            ofd.CheckFileExists = true;
            ofd.Multiselect = false;
            if (map.File != null)
            {
                try
                {
                    ofd.InitialDirectory = Path.GetDirectoryName(map.File);
                }
                catch
                {
                }
            }

            try
            {
                if ( ofd.ShowDialog(this) == DialogResult.OK)
                {
                    map.SetMapFile(ofd.FileName);
                    if (map.File == ofd.FileName)
                        ShowSaved();        // one that could not be opened leaves the map that was there
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, string.Format("{1} {0}", ofd.FileName, Strings.MapFile_openToolStripMenuItem_Click_ErrorOpening));
            }
            finally
            {
                ofd.Dispose();
            }

        }

        private void ChooseBackgroundImage()
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = Strings.MapFile_setBackgroundImageToolStripMenuItem_Click_OpenPicture;
            ofd.FilterIndex = 6;
            ofd.CheckFileExists = true;
            try
            {
                if ( ofd.ShowDialog(this) == DialogResult.OK)
                {
                    map.SetBackgroundImage(ofd.FileName);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, string.Format("{1} {0}", ofd.FileName, Strings.MapFile_openToolStripMenuItem_Click_ErrorOpening));
            }
            finally
            {
                ofd.Dispose();
            }

        }

        // A map that cannot be written under its new name keeps the one it had.
        private async System.Threading.Tasks.Task SaveAsNewFileAsync()
        {
            string file = map.File;
            if (await SaveAsAsync() && !WriteMapFile())
                map.File = file;
        }

        private async System.Threading.Tasks.Task NewAsync()
        {
            if (!await OkToCloseAsync())
                return;

            map.SetNew();
            ShowSaved();
        }

        private static void OpenLink(string url, string errorTitle)
        {
            try
            {
                OpenUrl(url);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, errorTitle);
            }
        }

        private void Import()
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = Strings.MapFile_importMenuItem_Click_OpenShape;
            ofd.FilterIndex = 0;
            ofd.CheckFileExists = true;
            try
            {
                if ( ofd.ShowDialog(this) == DialogResult.OK)
                {
                    map.ClearUndo();
                    ShapeFile sf = new ShapeFile();
                    sf.Read(ofd.FileName);
                    StringBuilder sb = new StringBuilder("<MapItems>", sf.Records.Count * 100);
                    float xOffset = (float)-sf.FileHeader.XMin;
                    float yOffset = (float)-sf.FileHeader.YMin;
                    //PointF offset = this.MercatorConversion(new PointF((float)sf.FileHeader.XMin, (float)sf.FileHeader.YMin));
                    //float xOffset = (float)-offset.X;
                    //float yOffset = (float)-offset.Y;
                    foreach (ShapeFileRecord sfr in sf.Records)
                    {
                        if (sfr.ShapeType == (int)ShapeType.Polygon)
                        {
                            HandlePolygon(sb, xOffset, yOffset, sfr);
                        }
                    }
                    
                    sb.Append("</MapItems>");
                    map.Paste(new Point(0, 0), sb.ToString());
                    map.ClearUndo();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, string.Format("{1} {0}", ofd.FileName, Strings.MapFile_openToolStripMenuItem_Click_ErrorOpening));
            }
            finally
            {
                ofd.Dispose();
            }

        }

        private void HandlePolygon(StringBuilder sb, float xOffset, float yOffset, ShapeFileRecord sfr)
        {
            // we'll use this key for all the polygons
            StringBuilder keys = new StringBuilder();
            keys.Append("<Keys>");
            int len = sfr.Attributes?.ItemArray.GetLength(0) ?? 0;      // none without the .dbf file beside it
            for (int j = 0; j < len; j++)
            {
                string key = sfr.Attributes.ItemArray[j].ToString();
                if (key.Length == 0)
                    continue;
                try { float.Parse(key); continue; }
                catch { } // not a number 
                keys.Append(key);
                if (j + 1 < len)
                    keys.Append(", ");
            }
            if (keys.ToString().EndsWith(", "))
                keys.Remove(keys.Length - 2, 2);
            keys.Append("</Keys>");
            string skeys = keys.ToString();

            for (int i = 0; i < sfr.NumberOfParts; i++)
            {
                sb.Append("<Polygon>");
                sb.Append("<Points>");
                int oldx = int.MaxValue;
                int oldy = int.MaxValue;
                int cp = 0;
                // Determine the starting index and the end index
                // into the points array that defines the figure.
                int start = sfr.Parts[i];
                int end;
                if (sfr.NumberOfParts > 1 && i != (sfr.NumberOfParts - 1))
                    end = sfr.Parts[i + 1];
                else
                    end = sfr.NumberOfPoints;

                // Add line segments to the figure.
                for (int j = start; j < end; j++)
                {
                    PointF ll = sfr.Points[j];
                    //PointF ll = MercatorConversion(sfr.Points[j]);        
                    int x = (int)((ll.X + xOffset) * 4);
                    int y = (int)(((-ll.Y) + yOffset) * 4);
                    if (x == oldx && y == oldy)         // we're truncating the data so some points are redundant
                        continue;
                    cp++;
                    oldx = x;
                    oldy = y;

                    sb.AppendFormat("{0},{1}", x, y);
                    if (j + 1 < sfr.Points.Count)
                        sb.Append(",");
                }
                if (cp == 1)
                    sb.AppendFormat(",{0},{1}", oldx, oldy);

                sb.Append("</Points>");
                sb.Append(skeys);
                sb.Append("</Polygon>");

            }
        }

        private PointF MercatorConversion(PointF ll)
        {
			double dLat = Degrees2Radians(ll.Y);
           
			if (Math.Abs(Math.Abs(dLat) - HALF_PI)  <= .0001f)
			{   // Not perfect but should be close;  latitude fails near poles (90 and -90 degree)
                dLat = Degrees2Radians(ll.Y < 0 ? -87f: 87f);
			}
            // see http://en.wikipedia.org/wiki/Mercator_projection for formula
			double y = Math.Log(Math.Tan(dLat)+ (1f / Math.Cos(dLat)));
			return new PointF(ll.X, (float)Radians2Degrees(y)); 
        }

        static double HALF_PI = Math.PI / 2;

        private double Degrees2Radians(double d)
        {
            return d * Math.PI / 180;
        }

        private double Radians2Degrees(double r)
        {
            return r * 180 / Math.PI;
        }

        private void ReducePoints()
        {
            int count = map.ReducePointCount();

            MessageBox.Show(string.Format("{1} {0}.", count, Strings.MapFile_reducePolygonPointsToolStripMenuItem_ReducePolygon), Strings.MapFile_reducePolygonPointsToolStripMenuItem_Click_Reduce_Polygon_Count);
        }

        private void FindByKey()
        {
            using var dialog = new DialogFindByKey(map);
            dialog.ShowDialog(this);            // it does all the work
        }
    }
}
