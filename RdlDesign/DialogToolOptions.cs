
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Threading.Tasks;
using System.Threading;
using Majorsilence.Forms;
using System.Xml;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;
using Majorsilence.Reporting.RdlDesign.Icons;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// Summary description for DialogAbout.
    /// </summary>
    public partial class DialogToolOptions 
    {

        bool bDesktop = false;
        bool bMaps = false;

        // Desktop server configuration
	    private XmlDocument _DesktopDocument;
	    private XmlNode _DesktopConfig;
	    private XmlNode _DesktopPort;
	    private XmlNode _DesktopDirectory;
	    private XmlNode _DesktopLocal;
	    private XmlNode _DesktopLanguage;
        private XmlNode _DesktopUnits;

        // a property, not a static field: ReportingBranding.SettingsFolderName may be set after this type loads
        static string optFileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Majorsilence.Reporting.Rdl.Utility.Paths.ApplicationFolderName, "config.xml");

        public DialogToolOptions(RdlDesigner rdl)
        {
            _RdlDesigner = rdl;
            //
            // Required for Windows Form Designer support
            //
            InitializeComponent();

            Init();
            Shown += ShowConfigError;
            return;
        }

        private void Init()
        {
            this.tbRecentFilesMax.Text = _RdlDesigner.RecentFilesMax.ToString();
            this.tbHelpUrl.Text = _RdlDesigner.HelpUrl;

            this.cbEditLines.Checked = _RdlDesigner.ShowEditLines;
            this.cbOutline.Checked = _RdlDesigner.ShowReportItemOutline;
            chkPBAutoHide.Checked = _RdlDesigner.PropertiesAutoHide;
            this.cbShowReportWaitDialog.Checked = _RdlDesigner.ShowPreviewWaitDialog;

            switch (_RdlDesigner.PropertiesLocation)
            {
                case DockStyle.Top:
                    this.rbPBTop.Checked = true;
                    break;
                case DockStyle.Bottom:
                    this.rbPBBottom.Checked = true;
                    break;
                case DockStyle.Right:
                    this.rbPBRight.Checked = true;
                    break;
                case DockStyle.Left:
                default:
                    this.rbPBLeft.Checked = true;
                    break;
            }

            comboXmlEndingLine.DataSource = Enum.GetValues(typeof(NewLineChar));
            comboXmlEndingLine.SelectedItem = _RdlDesigner.XmlNewLine;

			InitLanguages();

            InitDesktop();

            InitMaps();

            InitTheme();
            LayOut();

            bDesktop = bMaps = bTheme = false;	// start with no changes
        }

        private static void SetRows(TabPage page, DialogRows rows)
        {
            page.Controls.Clear();
            rows.Dock = DockStyle.Fill;
            page.Controls.Add(rows);
        }

        private void LayOut()
        {
            SetRows(tpGeneral, new DialogRows()
                .Field(label11, new DialogCell(tbLanguage, 240))
                .Field(new Label { Text = groupBox1.Text }, new DialogRows().Line(radioButtonInches, radioButtonCm, radioButtonMm))
                .Field(label12, new DialogCell(comboXmlEndingLine, 240))
                .Space()
                .Line(label1, new DialogCell(tbRecentFilesMax, 48), label2)
                .Space()
                .Note(label3)
                .Line(tbHelpUrl));
            var editor = new TabPage { Name = "tpEditor", Text = PanelStrings.Get("Dialog.Options.Editor") };
            SetRows(editor, new DialogRows()
                .Line(cbEditLines)
                .Line(cbOutline)
                .Line(cbShowReportWaitDialog)
                .Space()
                .Field(new Label { Text = gbPropLoc.Text }, new DialogRows()
                    .Line(rbPBLeft, rbPBRight, rbPBTop, rbPBBottom)
                    .Line(chkPBAutoHide)));
            SetRows(tpDesktop, new DialogRows()
                .Field(label6, new DialogCell(tbPort, 80))
                .Field(label9, tbDirectory, bBrowse)
                .Under(ckLocal)
                .Space()
                .Note(label7)
                .Note(label8));
            SetRows(tabPage1, new DialogRows()
                .Fill(120, lbMaps)
                .Line(bAddMap, bRemoveMap)
                .Note(label10));

            tabControl1.Add(tpGeneral, null, DesignerDialogs.Picture(Commands.DesignerCommandIds.ToolsOptions));
            tabControl1.Add(tpAppearance, null, DesignerDialogs.Picture(DesignerIcons.DialogAppearance));
            tabControl1.Add(editor, null, DesignerDialogs.Picture(Commands.DesignerCommandIds.ViewRdlText));
            tabControl1.Add(tpDesktop, null, DesignerDialogs.Picture(Commands.DesignerCommandIds.ToolsDesktopServer));
            tabControl1.Add(tabPage1, null, DesignerDialogs.Picture(DesignerIcons.DialogMaps));
            DialogStyle.Arrange(this, null, tabControl1, bOK, bCancel, new System.Drawing.Size(760, 460), true, between: new[] { bApply });
        }

		private void InitLanguages()
		{
			foreach (var cult in GetAvailableCultures())
			{
				tbLanguage.Items.Add(cult);
			}

			tbLanguage.SelectedItem = Thread.CurrentThread.CurrentCulture;
		}

        private void InitDesktop()
        {
            // No file yet is the normal first-run state, not an error: the defaults apply, and Apply
            // writes the file (HandleDesktop builds the document when there is none). Reporting it put
            // a "could not find config.xml" error box in front of every first opening of Options.
            if (!File.Exists(optFileName))
            {
                SetDesktopDefaults();
                return;
            }

            try
            {
                XmlDocument xDoc = _DesktopDocument = new XmlDocument();
                xDoc.PreserveWhitespace = true;
                xDoc.Load(optFileName);
                _DesktopConfig = xDoc.SelectSingleNode("//config");

                // Loop thru all the child nodes
				foreach (XmlNode xNodeLoop in _DesktopConfig.ChildNodes)
                {
                    if (xNodeLoop.NodeType != XmlNodeType.Element)
                        continue;
                    switch (xNodeLoop.Name.ToLower())
                    {
                        case "port":
                            this.tbPort.Text = xNodeLoop.InnerText;
                            _DesktopPort = xNodeLoop;
                            break;
                        case "localhostonly":
                            string tf = xNodeLoop.InnerText.ToLower();
                            this.ckLocal.Checked = !(tf == "false");
                            _DesktopLocal = xNodeLoop;
                            break;
                        case "serverroot":
                            this.tbDirectory.Text = xNodeLoop.InnerText;
                            _DesktopDirectory = xNodeLoop;
                            break;
						case "language":
		                    try
		                    {
								tbLanguage.SelectedItem = CultureInfo.GetCultureInfo(xNodeLoop.InnerText);
							}
		                    catch (CultureNotFoundException)
		                    {
			                    tbLanguage.SelectedItem = CultureInfo.InvariantCulture;
		                    }
		                    _DesktopLanguage = xNodeLoop;
		                    break;
                        case "cachedirectory":
                            // wd = xNodeLoop.InnerText;
                            break;
                        case "tracelevel":
                            break;
                        case "maxreadcache":
                            break;
                        case "maxreadcacheentrysize":
                            break;
                        case "mimetypes":
                            break;
                        case "theme":
                            _DesktopTheme = xNodeLoop;
                            break;
                        case "themecss":
                            _DesktopThemeCss = xNodeLoop;
                            break;
                        case "units":
                            _DesktopUnits = xNodeLoop;
                            if (MeasureUnits.IsMillimeters(xNodeLoop.InnerText))
                                this.radioButtonMm.Checked = true;
                            else if (MeasureUnits.IsCentimeters(xNodeLoop.InnerText))
                                this.radioButtonCm.Checked = true;
                            else
                                this.radioButtonInches.Checked = true;
                            break;
                        default:
                            break;
                    }
                }
            }
            catch (Exception ex)
            {		// Didn't sucessfully get the startup state: use defaults
                _configError = string.Format(Strings.DialogToolOptions_Show_ConfigError, ex.Message);
                SetDesktopDefaults();
            }

        }

        // Why the settings could not be read. They are read in the constructor, so it is shown with the dialog.
        private string _configError;

        private async void ShowConfigError(object sender, EventArgs e)
        {
            string error = _configError;
            _configError = null;
            if (error != null)
                await MessageBox.ShowAsync(this, error, Strings.DialogToolOptions_Show_Options);
        }

        private void SetDesktopDefaults()
        {
            _DesktopDocument = null;
            _DesktopConfig = null;
            this.tbPort.Text = "8080";
            this.ckLocal.Checked = true;
            this.tbDirectory.Text = "Examples";
        }

        private void InitMaps()
        {
            lbMaps.Items.Clear();
            lbMaps.Items.AddRange(RdlDesigner.MapSubtypes);
        }

        private bool Verify()
        {
            try
            {
                int i = Convert.ToInt32(this.tbRecentFilesMax.Text);
                return (i >= 1 || i <= 50);
            }
            catch
            {
                return false;
            }
        }

        private async void bOK_Click(object sender, System.EventArgs e)
        {
            if (await DoApplyAsync())
            {
                DialogResult = DialogResult.OK;
                this.Close();
            }
        }

        private async Task<bool> DoApplyAsync()
        {
            string error = Apply();
            if (error != null)
                await MessageBox.ShowAsync(this, error, Strings.DialogToolOptions_Show_Options);
            return error == null;
        }

        // Applies the options; returns why they could not be, or null.
        private string Apply()
        {
            lock (this)
            {
                try
                {
                    if (!Verify())
                        return Strings.DialogToolOptions_Show_RecentFilesMax;
                    HandleRecentFilesMax();
                    _RdlDesigner.HelpUrl = this.tbHelpUrl.Text;
                    RdlDesigner.MeasureUnits = SelectedUnits();
                    HandleShows();
                    HandleProperties();
                    if (bDesktop)
                        HandleDesktop();
                    if (bMaps)
                        HandleMaps();
                    if (bTheme)
                        HandleTheme();
                    bDesktop = bTheme = false;		// no changes now
                    return null;
                }
                catch (Exception ex)
                {
                    return ex.Message;
                }
            }
        }

        private void HandleProperties()
        {
            DockStyle ds = DockStyle.Right;
            if (this.rbPBTop.Checked)
                ds = DockStyle.Top;
            else if (this.rbPBBottom.Checked)
                ds = DockStyle.Bottom;
            else if (this.rbPBLeft.Checked)
                ds = DockStyle.Left;

            _RdlDesigner.PropertiesLocation = ds;
            _RdlDesigner.PropertiesAutoHide = chkPBAutoHide.Checked;
            _RdlDesigner.XmlNewLine = (NewLineChar)comboXmlEndingLine.SelectedItem;
        }

        private void HandleDesktop()
        {
            EnsureDesktopDocument();

            if (_DesktopPort == null)
            {
                _DesktopPort = _DesktopDocument.CreateElement("port");
				_DesktopConfig.AppendChild(_DesktopPort);
            }
            _DesktopPort.InnerText = this.tbPort.Text;

            if (_DesktopDirectory == null)
            {
                _DesktopDirectory = _DesktopDocument.CreateElement("serverroot");
				_DesktopConfig.AppendChild(_DesktopDirectory);
            }
            _DesktopDirectory.InnerText = this.tbDirectory.Text;

			// nothing is picked when the application runs in a language it has no translation for
			if (tbLanguage.SelectedItem is CultureInfo language)
			{
				if (_DesktopLanguage == null)
				{
					_DesktopLanguage = _DesktopDocument.CreateElement("language");
					_DesktopConfig.AppendChild(_DesktopLanguage);
				}
				_DesktopLanguage.InnerText = language.Name;
			}

			if (_DesktopLocal == null)
            {
                _DesktopLocal = _DesktopDocument.CreateElement("localhostonly");
				_DesktopConfig.AppendChild(_DesktopLocal);
            }
            _DesktopLocal.InnerText = this.ckLocal.Checked ? "true" : "false";


            if (_DesktopUnits == null)
            {
                _DesktopUnits = _DesktopDocument.CreateElement("units");
                _DesktopConfig.AppendChild(_DesktopUnits);
            }

            _DesktopUnits.InnerText = SelectedUnits();

            Directory.CreateDirectory(Path.GetDirectoryName(optFileName)); //Create directory if not exist
            _DesktopDocument.Save(optFileName);
            this._RdlDesigner.StopDesktopServer();		// close the server
        }

        // config.xml in memory: the loaded one, or a new empty <config> when there is none yet
        private void EnsureDesktopDocument()
        {
            if (_DesktopDocument == null)
            {
                _DesktopDocument = new XmlDocument();
                XmlProcessingInstruction xPI;
                xPI = _DesktopDocument.CreateProcessingInstruction("xml", "version='1.0' encoding='UTF-8'");
                _DesktopDocument.AppendChild(xPI);
            }

			if (_DesktopConfig == null)
			{
				_DesktopConfig = _DesktopDocument.CreateElement("config");
				_DesktopDocument.AppendChild(_DesktopConfig);
				// a new file names its theme: one without is an earlier version's, and keeps that look
				_DesktopTheme = SetConfigValue(_DesktopTheme, "theme", DesignerTheme.ModernLight);
			}
        }

        private void HandleMaps()
        {
            string[] maps = new string[lbMaps.Items.Count];
            for (int i = 0; i < lbMaps.Items.Count; i++)
            {
                maps[i] = lbMaps.Items[i] as string;
            }
            RdlDesigner.MapSubtypes = maps;
        }

        private void HandleRecentFilesMax()
        {
            // Handle the RecentFilesMax
            int i = Convert.ToInt32(this.tbRecentFilesMax.Text);
            if (i < 1 || i > 50)
                throw new Exception(Strings.DialogToolOptions_Error_RecentFilesMax);
            if (this._RdlDesigner.RecentFilesMax == i)	// if not different we don't need to do anything
                return;

            this._RdlDesigner.RecentFilesMax = i;

            // Make the list match the maximum size
            bool bChangeMenu = false;
            while (_RdlDesigner.RecentFiles.Count > _RdlDesigner.RecentFilesMax)
            {
                _RdlDesigner.RecentFiles.RemoveAt(0);	// remove the first entry
                bChangeMenu = true;
            }

            if (bChangeMenu)
                _RdlDesigner.RecentFilesMenu();			// reset the menu since the list changed
            return;
        }

        private void HandleShows()
        {
            _RdlDesigner.ShowEditLines = this.cbEditLines.Checked;
            _RdlDesigner.ShowReportItemOutline = this.cbOutline.Checked;
            _RdlDesigner.ShowPreviewWaitDialog = this.cbShowReportWaitDialog.Checked;

            foreach (DesignerDocument mc in _RdlDesigner.Documents)
            {
                mc.ShowEditLines(this.cbEditLines.Checked);
                mc.ShowReportItemOutline = this.cbOutline.Checked;
                mc.ShowPreviewWaitDialog(this.cbShowReportWaitDialog.Checked);
            }

        }

        private async void bApply_Click(object sender, System.EventArgs e)
        {
            await DoApplyAsync();
        }

        private void Desktop_Changed(object sender, System.EventArgs e)
        {
            bDesktop = true;
        }

        private async void bBrowse_Click(object sender, System.EventArgs e)
        {
            FolderBrowserDialog fbd = new FolderBrowserDialog();
            // Set the help text description for the FolderBrowserDialog.
            fbd.Description =
                "Select the directory that will contain reports.";

            // Do not allow the user to create new files via the FolderBrowserDialog.
            fbd.ShowNewFolderButton = false;
            //			fbd.RootFolder = System.Environment.SpecialFolder.MyComputer;
            fbd.SelectedPath = this.tbDirectory.Text.Length == 0 ?
                "Examples" : tbDirectory.Text;

            try
            {
                if (await fbd.ShowDialogAsync(this) == DialogResult.Cancel)
                    return;

                tbDirectory.Text = fbd.SelectedPath;
                bDesktop = true;		// we modified Desktop settings

            }
            finally
            {
                fbd.Dispose();
            }

            return;
        }

        static public DesktopConfig DesktopConfiguration
        {
            get
            {
                DesktopConfig dc = new DesktopConfig();
                try
                {
                    XmlDocument xDoc = new XmlDocument();
                    xDoc.Load(optFileName);
                    XmlNode xNode;
                    xNode = xDoc.SelectSingleNode("//config");

                    // Loop thru all the child nodes
                    foreach (XmlNode xNodeLoop in xNode.ChildNodes)
                    {
                        if (xNodeLoop.NodeType != XmlNodeType.Element)
                            continue;
                        switch (xNodeLoop.Name.ToLower())
                        {
                            case "serverroot":
                                dc.Directory = xNodeLoop.InnerText;
                                break;
                            case "port":
                                dc.Port = xNodeLoop.InnerText;
                                break;
							case "language":
		                        dc.Language = xNodeLoop.InnerText;
		                        break;
                            case "units":
                                dc.Units = xNodeLoop.InnerText;
                                break;
                            case "theme":
                                dc.Theme = xNodeLoop.InnerText;
                                break;
                            case "themecss":
                                dc.ThemeCss = xNodeLoop.InnerText;
                                break;
                        }
                    }
                    return dc;
                }
                catch (Exception ex)
                {
                    throw new Exception(string.Format(Strings.DialogToolOptions_Error_UnableConfig, ex.Message));
                }
            }
        }

        private async void bAddMap_Click(object sender, EventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.InitialDirectory = AppDomain.CurrentDomain.BaseDirectory;
            ofd.DefaultExt = "rdl";
            ofd.Filter = Strings.DialogToolOptions_bAddMap_Click_MapFilesFilter;
            ofd.FilterIndex = 1;
            ofd.CheckFileExists = true;
            ofd.Multiselect = true;
            try
            {
                if (await ofd.ShowDialogAsync(this) == DialogResult.OK)
                {
                    foreach (string file in ofd.FileNames)
                    {
                        string nm = Path.GetFileNameWithoutExtension(file);
                        if (!lbMaps.Items.Contains(nm))
                        {
                            lbMaps.Items.Add(nm);
                            bMaps = true;
                        }
                    }
                }
            }
            finally
            {
                ofd.Dispose();
            }
        }

        private void bRemoveMap_Click(object sender, EventArgs e)
        {
            if (lbMaps.SelectedIndex < 0)
                return;
            lbMaps.Items.RemoveAt(lbMaps.SelectedIndex);
            bMaps = true;
            return;
        }

		private static IEnumerable<CultureInfo> GetAvailableCultures()
		{
			var list = new List<CultureInfo>();

			var startupDir = Application.StartupPath;
			var asm = Assembly.GetEntryAssembly();

			var neutralCulture = CultureInfo.InvariantCulture;

			if (asm != null)
			{
				var attr = Attribute.GetCustomAttribute(asm, typeof(NeutralResourcesLanguageAttribute)) as NeutralResourcesLanguageAttribute;

				if (attr != null)
				{
					neutralCulture = CultureInfo.GetCultureInfo(attr.CultureName);
				}
			}

			list.Add(neutralCulture);

			if (asm != null)
			{
				var baseName = asm.GetName().Name;
				foreach (var dir in Directory.GetDirectories(startupDir))
				{
					// Check that the directory name is a valid culture
					var dirinfo = new DirectoryInfo(dir);
					CultureInfo tCulture;

					try
					{
						tCulture = CultureInfo.GetCultureInfo(dirinfo.Name);
					}
					// Not a valid culture : skip that directory
					catch (ArgumentException)
					{
						continue;
					}

					// Check that the directory contains satellite assemblies
					if (dirinfo.GetFiles(baseName + ".resources.dll").Length > 0)
					{
						list.Add(tCulture);
					}

				}
			}
			return list.AsReadOnly();
		}


        private void RadioButtonInches_CheckedChanged(object sender, EventArgs e)
        {
            bDesktop = true;
        }

        private string SelectedUnits()
        {
            if (this.radioButtonMm.Checked)
                return MeasureUnits.Millimeters;
            return this.radioButtonCm.Checked ? MeasureUnits.Centimeters : MeasureUnits.Inches;
        }

        private void RadioButtonMm_CheckedChanged(object sender, EventArgs e)
        {
            bDesktop = true;
        }

        private void RadioButtonCm_CheckedChanged(object sender, EventArgs e)
        {
            bDesktop = true;
        }

    }


    public class DesktopConfig
    {
        public string Directory;
        public string Port;
        public string Language;
        public string Units;
        /// <summary>A built-in theme name, or <see cref="DesignerTheme.Custom"/> for <see cref="ThemeCss"/>.</summary>
        public string Theme;
        /// <summary>The CSS theme file when <see cref="Theme"/> is Custom.</summary>
        public string ThemeCss;
    }
}
