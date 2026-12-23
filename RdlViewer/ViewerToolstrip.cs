using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Resources;
using Majorsilence.Reporting.RdlViewer.Shell;
using Color = System.Drawing.Color;
using Size = System.Drawing.Size;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// The toolbar of a <see cref="RdlViewer"/>: open, export, print, the pages, the zoom, find, the
    /// selection tool, the document map, the page thumbnails and the report's warnings. Put it beside a
    /// viewer and set <see cref="Viewer"/>; its items are enabled by what the viewer shows.
    /// </summary>
    public class ViewerToolstrip : ToolStrip
    {
        private const int IconSize = 16;

        private readonly Dictionary<ToolStripItem, string> _icons = new Dictionary<ToolStripItem, string>();
        private RdlViewer _viewer;
        private Func<Task> _openReport;
        private ViewerPageBox _pageBox;
        private bool _syncing;

        private ToolStripButton openButton;
        private ToolStripDropDownButton exportMenu;
        private ToolStripButton printButton;
        private ToolStripButton firstPageButton;
        private ToolStripButton previousPageButton;
        private ToolStripLabel pageLabel;
        private ToolStripTextBox currentPage;
        private ToolStripLabel pageCount;
        private ToolStripButton nextPageButton;
        private ToolStripButton lastPageButton;
        private ToolStripButton zoomOutButton;
        private ToolStripDropDownButton zoomMenu;
        private ToolStripButton zoomInButton;
        private ToolStripButton findButton;
        private ToolStripButton selectButton;
        private ToolStripButton documentMapButton;
        private ToolStripButton thumbnailsButton;
        private ToolStripButton warningsButton;

        /// <summary>A toolbar with no viewer yet: everything on it is disabled.</summary>
        public ViewerToolstrip()
        {
            InitializeToolBar();
        }

        /// <summary>The toolbar of a viewer.</summary>
        public ViewerToolstrip(RdlViewer viewer)
        {
            InitializeToolBar();
            this.Viewer = viewer;
        }

        /// <summary>The viewer the toolbar acts on; null for none.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public RdlViewer Viewer
        {
            get { return _viewer; }
            set
            {
                if (ReferenceEquals(_viewer, value))
                    return;
                Detach();
                _viewer = value;
                if (_viewer != null)
                {
                    _viewer.ViewStateChanged += ViewerChanged;
                    _viewer.WarningsShownElsewhere = true;
                    _openReport = OpenAsync;
                    _viewer.OpenReport = _openReport;
                }
                ShowViewerState();
            }
        }

        private void Detach()
        {
            if (_viewer == null)
                return;
            _viewer.ViewStateChanged -= ViewerChanged;
            if (_viewer.IsDisposed)
                return;
            _viewer.WarningsShownElsewhere = false;
            if (ReferenceEquals(_viewer.OpenReport, _openReport))
                _viewer.OpenReport = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Detach();
            base.Dispose(disposing);
        }

        // ── The items ────────────────────────────────────────────────────────────

        private void InitializeToolBar()
        {
            ImageScalingSize = new Size(IconSize, IconSize);
            GripStyle = ToolStripGripStyle.Hidden;
            Padding = new Padding(4, 0, 4, 0);
            Renderer = new ToggleRenderer();

            openButton = Button(ViewerIcons.Open, Strings.Viewer_OpenReport, async () => await OpenAsync());
            exportMenu = new ToolStripDropDownButton { Name = ViewerIcons.Export, Text = Strings.Viewer_Export, ToolTipText = Strings.Viewer_Export };
            UseIcon(exportMenu, ViewerIcons.Export);
            foreach (ViewerExport.Format format in ViewerExport.Formats())
            {
                var entry = new ToolStripMenuItem(format.Name)
                {
                    Name = ViewerIcons.ExportPrefix + format.Id,
                    ShortcutKeyDisplayString = "." + format.Extension,
                };
                UseIcon(entry, format.IconKey);
                entry.Click += async (sender, e) =>
                {
                    if (Viewer != null)
                        await ViewerExport.SaveAsync(Viewer, FindForm(), format);
                };
                exportMenu.DropDownItems.Add(entry);
            }
            Items.Add(exportMenu);
            printButton = Button(ViewerIcons.Print, Strings.Viewer_Print, async () => await ViewerExport.PrintAsync(Viewer, FindForm()));

            Items.Add(new ToolStripSeparator());
            firstPageButton = Button(ViewerIcons.FirstPage, Strings.Viewer_FirstPage, () => GoTo(1));
            previousPageButton = Button(ViewerIcons.PreviousPage, Strings.Viewer_PreviousPage, () => GoTo(Viewer.PageCurrent - 1));
            pageLabel = new ToolStripLabel(Strings.Viewer_Page);
            Items.Add(pageLabel);
            currentPage = new ToolStripTextBox { Name = "Viewer.PageBox", AutoSize = false, Size = new Size(40, 22) };
            _pageBox = new ViewerPageBox(currentPage.TextBox, () => Viewer);
            Items.Add(currentPage);
            pageCount = new ToolStripLabel("") { Name = "Viewer.PageCount" };
            Items.Add(pageCount);
            nextPageButton = Button(ViewerIcons.NextPage, Strings.Viewer_NextPage, () => GoTo(Viewer.PageCurrent + 1));
            lastPageButton = Button(ViewerIcons.LastPage, Strings.Viewer_LastPage, () => GoTo(Viewer.PageCount));

            Items.Add(new ToolStripSeparator());
            zoomOutButton = Button(ViewerIcons.ZoomOut, Strings.Viewer_ZoomOut, () => Viewer.ZoomStep(closer: false));
            zoomMenu = new ToolStripDropDownButton
            {
                Name = "Viewer.Zoom",
                Text = Strings.Viewer_Zoom,
                ToolTipText = Strings.Viewer_Zoom,
                DisplayStyle = ToolStripItemDisplayStyle.Text,
            };
            ViewerZoomMenu.Fill(zoomMenu, () => Viewer, UseIcon);
            Items.Add(zoomMenu);
            zoomInButton = Button(ViewerIcons.ZoomIn, Strings.Viewer_ZoomIn, () => Viewer.ZoomStep(closer: true));

            Items.Add(new ToolStripSeparator());
            findButton = Button(ViewerIcons.Find, Strings.Viewer_Find, () => Viewer.ShowFindPanel = !Viewer.ShowFindPanel, showText: true);

            // At the far end: what changes the view rather than acts on the report.
            selectButton = Button(ViewerIcons.SelectTool, Strings.Viewer_SelectTool, () => Viewer.SelectTool = !Viewer.SelectTool, atEnd: true);
            documentMapButton = Button(ViewerIcons.DocumentMap, Strings.Viewer_DocumentMap, () => Viewer.ShowDocumentMap = !Viewer.ShowDocumentMap, atEnd: true);
            thumbnailsButton = Button(ViewerIcons.Thumbnails, Strings.Viewer_Thumbnails, () => Viewer.ShowThumbnails = !Viewer.ShowThumbnails, atEnd: true);
            warningsButton = Button(ViewerIcons.Warnings, "", async () => await Viewer.ShowWarnings(), showText: true, atEnd: true);

            ApplyIcons();
            ShowViewerState();
        }

        // A button showing a picture, and beside it its name when that is asked for.
        private ToolStripButton Button(string iconKey, string text, Action click, bool showText = false, bool atEnd = false)
        {
            var button = new ToolStripButton
            {
                Name = iconKey,
                Text = text,
                ToolTipText = text,
                DisplayStyle = showText ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Image,
                Alignment = atEnd ? ToolStripItemAlignment.Right : ToolStripItemAlignment.Left,
            };
            UseIcon(button, iconKey);
            button.Click += (sender, e) =>
            {
                if (Viewer != null)
                    click();
            };
            Items.Add(button);
            return button;
        }

        // ── What they do ─────────────────────────────────────────────────────────

        private async Task OpenAsync()
        {
            RdlViewer viewer = Viewer;
            if (viewer == null)
                return;

            using var dialog = new OpenFileDialog { Filter = Strings.Viewer_OpenFilter, CheckFileExists = true };
            if (await dialog.ShowDialogAsync(FindForm()) != DialogResult.OK)
                return;

            try
            {
                await viewer.SetSourceFile(new Uri(await LocalFile(dialog)));
                await viewer.EnsureRendered();
            }
            catch (Exception) when (viewer.State == ViewerState.Error)
            {
                // the viewer says what is wrong with the file, where the report would be
            }
        }

        // The path of the chosen file. The browser and phones give only its name and its content, which is put
        // in a file of the application's own (in the browser's memory, there) under that name.
        private static async Task<string> LocalFile(OpenFileDialog dialog)
        {
            if (Path.IsPathRooted(dialog.FileName))
                return dialog.FileName;

            string folder = Path.Combine(Path.GetTempPath(), "rdlviewer-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Path.GetFileName(dialog.FileName));
            await using Stream chosen = await dialog.OpenFileAsync();
            await using FileStream copy = File.Create(path);
            await chosen.CopyToAsync(copy);
            return path;
        }

        // To a page; the nearest there is when there is no such page.
        private void GoTo(int page)
        {
            if (Viewer == null || Viewer.PageCount == 0)
                return;
            Viewer.PageCurrent = Math.Clamp(page, 1, Viewer.PageCount);
            ShowViewerState();
        }

        // ── Showing the viewer's state ───────────────────────────────────────────

        private void ViewerChanged(object sender, EventArgs e) => ShowViewerState();

        private void ShowViewerState()
        {
            if (_syncing || warningsButton == null || IsDisposed)
                return;
            _syncing = true;
            try
            {
                bool report = Viewer != null && Viewer.State == ViewerState.Report && Viewer.PageCount > 0;
                int page = report ? Viewer.PageCurrent : 0, count = report ? Viewer.PageCount : 0;

                openButton.Enabled = Viewer != null && Viewer.State != ViewerState.Running;
                foreach (ToolStripItem item in new ToolStripItem[] { exportMenu, printButton, zoomOutButton, zoomMenu, zoomInButton, findButton, selectButton, thumbnailsButton, pageLabel, pageCount })
                    item.Enabled = report;
                currentPage.Enabled = currentPage.TextBox.Enabled = report;
                firstPageButton.Enabled = previousPageButton.Enabled = page > 1;
                nextPageButton.Enabled = lastPageButton.Enabled = page < count;
                documentMapButton.Enabled = report && Viewer.HasDocumentMap;

                findButton.Checked = Viewer != null && Viewer.ShowFindPanel;
                selectButton.Checked = Viewer != null && Viewer.SelectTool;
                thumbnailsButton.Checked = Viewer != null && Viewer.ShowThumbnails;
                documentMapButton.Checked = documentMapButton.Enabled && Viewer.ShowDocumentMap;

                ShowPage();
                zoomMenu.Text = report ? Viewer.ZoomText() : Strings.Viewer_FitWidth;

                bool warnings = report && Viewer.Messages.Count > 0;
                warningsButton.Visible = warningsButton.Enabled = warnings;
                if (warnings)
                {
                    warningsButton.Text = Viewer.Messages.Count.ToString(CultureInfo.CurrentCulture);
                    warningsButton.ToolTipText = Viewer.WarningsText();
                }
                Invalidate();
            }
            finally
            {
                _syncing = false;
            }
        }

        private void ShowPage()
        {
            _pageBox.ShowPage();
            pageCount.Text = _pageBox.OfPages;
        }

        // ── Pictures ─────────────────────────────────────────────────────────────

        private void UseIcon(ToolStripItem item, string iconKey) => _icons[item] = iconKey;

        // Draws every picture again, in the theme's colours and at the display's scale.
        private void ApplyIcons()
        {
            if (warningsButton == null)
                return;
            float scale = ChromePalette.Scale(this);
            using (ChromePalette.Enter(this))
            {
                Color ink = ChromePalette.Text, warning = ChromeColors.Warning;
                foreach (KeyValuePair<ToolStripItem, string> icon in _icons)
                    icon.Key.Image = ViewerIcons.Render(icon.Value, IconSize, scale, icon.Key == warningsButton ? warning : ink);
                warningsButton.ForeColor = warning;
                RdlViewer.ApplyFieldColors(currentPage.TextBox);
            }
            Invalidate();
        }

        protected override void OnThemeChanged(EventArgs e)
        {
            base.OnThemeChanged(e);
            ApplyIcons();
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            ApplyIcons();       // the parent may have a theme, and a display scale, of its own
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            ApplyIcons();
        }

        // Draws a button that is on in the accent's tint. The toolkit fills it as a hovered one, which
        // under a dark theme is a light grey that the theme's light text cannot be read on.
        private sealed class ToggleRenderer : ToolStripRenderer
        {
            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if (e.Item is ToolStripButton { Checked: true } button)
                {
                    ChromeDrawing.Pill(e.Graphics, button.Bounds, ChromePalette.Selected, 3);
                    e.Handled = true;
                }
                base.OnRenderButtonBackground(e);
            }
        }
    }
}
