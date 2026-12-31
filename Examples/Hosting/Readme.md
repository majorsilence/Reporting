# Hosting the report viewer in each UI framework

The report viewer (`Majorsilence.Reporting.RdlViewer.RdlViewer`) is a Majorsilence.Forms control. Each host
package turns it into a native element for that framework. See the wiki page
[27x Hosting Controls](https://github.com/majorsilence/Reporting/wiki/27x-Hosting-Controls).

| Folder | Framework | Host package | Embed call |
|---|---|---|---|
| `WinForms` | Windows Forms | `Majorsilence.Forms.WinForms` | `ToWinFormsControl()` |
| `Wpf` | WPF | `Majorsilence.Forms.Wpf` | `ToWpfElement()` |
| `Avalonia` | Avalonia | `Majorsilence.Forms.Avalonia` | `ToAvaloniaControl()` |
| `Uno` | Uno Platform (Skia desktop) | `Majorsilence.Forms.Uno` | `ToUnoControl()` |
| `Gtk4` | GTK 4 (gir.core) | `Majorsilence.Forms.Gtk4` | `ToGtkWidget()` |
| `Terminal` | Terminal | `Majorsilence.Forms.Terminal` | `TerminalApplication.Use()` |
| `Browser` | WebAssembly | `Majorsilence.Forms.Avalonia` | `Application.RunBrowserAsync()` |
| `BrowserDesigner` | WebAssembly, with the designer | `Majorsilence.Forms.Avalonia` | `Application.RunBrowserAsync()` |

`Shared/ReportContent.cs` builds the viewer and toolstrip once; each host only embeds it. Keep a reference to
the viewer and call its normal API (`SetSourceFile`, `Rebuild`, `SaveAs`); the native element is only a container.

```
dotnet run --project Examples/Hosting/Avalonia [report.rdl]
```

WinForms and WPF run on Windows only. The default report is `Products.rdl` with its SQLite database.

`Browser` is published instead of run, and needs the workload `wasm-tools` (`wasm-tools-net10` too with the .NET 11
SDK). It targets `net10.0-browser`, and your own browser app has to as well: with `net10.0` you get the desktop build of
`Majorsilence.Forms.Avalonia`. Its sample reads JSON, since a browser cannot open database connections.

```
dotnet publish -c Release Examples/Hosting/Browser
node Examples/Hosting/Browser/check.mjs      # draws and uses the sample report in headless Chrome
```

In the browser, saving goes through the browser's file window or a download, printing makes a PDF and opens the browser's
print window, and a report's links open in a new tab (`http`, `https` and `mailto` only). SVG with several pages and HTML
with pictures take more than one file and cannot be saved there. Encrypted reports cannot be opened: the browser has no AES.

In an app of your own, register the barcodes and gauges your reports use, as `Shared/CustomReportItems.cs` does: publishing
leaves out what is only found by name.

To put the viewer in a web page you do not need to build it: the package
[`Majorsilence.Reporting.BrowserViewer`](../../Majorsilence.Reporting.BrowserViewer/README.md) has the published app.
`wwwroot/report-viewer.js` defines its element, `<majorsilence-report-viewer>`.

### The designer in the browser

`BrowserDesigner` hosts `RdlUserControl`. To put the designer in a web page you do not need to build it: the package
[`Majorsilence.Reporting.BrowserDesigner`](../../Majorsilence.Reporting.BrowserDesigner/README.md) has the published app. Build it yourself
to change it, for instance to register a data provider of your own. Publish and check it as above, with its own folder name.

- **Preview data:** the page puts files in the app's memory (`Page.AddDataFile`, called from `wwwroot/main.js`), and a report
  names them in its connection string: `file=/data/items.json`.
- **Between visits:** the recent reports (their content, since a browser does not tell where a file is), the units and work
  that was not saved are kept in the browser's `localStorage`. Closing the tab with unsaved changes asks first.
- **Left out, because a browser cannot do it:** every data provider but XML, Text, WebLog, Json and those you register
  yourself; shared data sources (encrypted files); **Check Syntax** for a report's code.
- **In a page of yours:** `wwwroot/report-designer.js` defines `<majorsilence-report-designer>`, with `loadRdl`, `getRdl`,
  `isModified`, `addDataFile` and `saveReport`. `wwwroot/embedded.html` is a small page that uses it. The app's files have to be on
  the same site as the page. [`WebDesigner/MIGRATION.md`](../../WebDesigner/MIGRATION.md) helps to move from the JavaScript designer.
- **Project settings:** publishing trims code that seems unused. The designer finds properties and resources by name, so
  your app needs the `CustomResourceTypesSupport`, `UseSystemResourceKeys` and `TrimmerRootAssembly` lines of
  `HostingBrowserDesigner.csproj`.

The packages need Majorsilence.Forms 26.13.1 or later. Version 26.12.0 moved its SkiaSharp-typed members
(`Graphics.FromCanvas`, `SkiaGraphics`, `SkiaConversions`) to the package `Majorsilence.Forms.Skia`, which comes with
the report engine; keep the `Majorsilence.Forms.*` packages you reference yourself on the same version.

## What the viewer shows while a report runs

The viewer shows its state where the pages go: that nothing is open, that the report is running, that it needs
parameters, or why it failed.

- `ShowProgress` (default `true`) shows, once a run takes longer than a moment, what it is doing and a **Cancel**
  button. Cancel gives the run up. It does not interrupt a query or a layout that has already started: that ends by
  itself in the background and its result is thrown away, so set a command timeout for a query that may run too long.
- `ShowWaitDialog` is now `false` by default, because the viewer shows its own progress. Set it to `true` to have the
  separate wait dialog of earlier versions instead; it has no Cancel button.
- `SaveAs`, `Print` and `CreatePrintDocument` throw `OperationCanceledException` when the user cancels the run they
  wait for.
- `ShowThumbnails` (default `false`) shows a column of page pictures beside the report, `ThumbnailsWidth` (default 160)
  wide. Clicking one goes to its page.

## Embedding the designer in WPF (issue #470)

There are two supported ways to put `RdlUserControl` (the embeddable designer) in a WPF window, depending on
which package you're on:

- **27.x — `ToWpfElement()`.** `RdlUserControl` is a Majorsilence.Forms control like the viewer, so it follows
  the same pattern as `Examples/Hosting/Wpf` above: `designer.ToWpfElement()` returns a
  `System.Windows.FrameworkElement` directly, with no `WindowsFormsHost` involved.
- **26.0.x (legacy) — `WindowsFormsHost`.** Before 27.x, embed `RdlUserControl` the same way as any WinForms
  control in WPF:

  ```csharp
  var designer = new Majorsilence.Reporting.RdlDesign.RdlUserControl();
  var host = new System.Windows.Forms.Integration.WindowsFormsHost { Child = designer };
  myWpfWindow.Content = host;
  ```

  Under `WindowsFormsHost` there is no WPF-native owner for a WinForms dialog box, and the control itself
  may have no WinForms `Form` ancestor at all — so any dialog the designer opens must be given the control
  itself as its owner (`MessageBox.Show(this, ...)`, not `MessageBox.Show(this.FindForm(), ...)` or no owner
  at all), since the control's own window handle is the only thing guaranteed to exist in that host. A dialog
  opened with no owner, or owned by a `Form` that doesn't exist, can appear behind the WPF window — which
  looks like a hang rather than a dialog waiting for input. That was exactly the cause of a reported
  `RdlUserControl.GetRdlText()` "hang": `DesignCtl`'s report-source getter caught an exception and showed an
  owner-less "Unable to create RDL" message box, which opened behind the host window. This has been audited
  and fixed for every `MessageBox.Show` call reachable from `RdlUserControl`'s own code path
  (`RdlUserControl.cs`, `RdlEditPreview.cs`, `DesignCtl.cs`) — each now passes `this` as the owner.

`RdlUserControl`'s document lifecycle (`OpenFile`/`SourceRdl`, `Modified`, `RdlChanged`, `GetRdlText()`) is the
same under either embedding path; see `EmbeddedDesignerTests` for the behavior this is tested against.

## Theming and white-labelling

The viewer and designer are Majorsilence.Forms controls, so they follow its
[CSS themes](https://github.com/majorsilence/Majorsilence.Forms/blob/main/docs/theming.md).

- **The whole application:** call `Theme.SetBuiltInTheme (BuiltInTheme.Dark)` or `Theme.LoadFromCssFile ("theme.css")`.
  The stand-alone designer does this from **File > Options > Appearance**, and its light/dark switch above the ribbon changes between "Modern Light"
  and "Modern Dark".
- **One designer or viewer:** give it its own theme without touching the rest of the host's UI.
  - `rdlUserControl.UseTheme ("Modern Dark")` takes a theme name. "Modern Light" and "Modern Dark" are the designer's
    own and come inside `Majorsilence.Reporting.RdlViewer`, with no file to deploy; the others are Majorsilence.Forms'
    built-in ones: "Default", "Light", "Dark", "Classic" and "Aero". `RdlViewer.UseTheme` takes the same names.
    A toolbar beside a viewer follows it with `toolbar.ThemeScope = viewer.ThemeScope`.
  - `rdlUserControl.UseTheme (DesignerTheme.Custom, "theme.css")` or `UseThemeCss (css)` takes a CSS theme; `RdlViewer` has both too.
    None of them throws for a bad theme: the result they return says what was wrong and whether the Default theme was used
    instead (`FellBack`, `Messages`).
  - Any viewer or designer control also accepts `control.ThemeScope = scope` with a Majorsilence.Forms `ThemeScope`.

  Its dialogs follow it. `Examples/SampleDesignerControl` shows two designers in one window, each with its own
  theme, with a "Toggle theme" button above each one so you can flip between Light and Dark without restarting
  (issue #471). Surfaces you can compare across both themes in that one running sample:
  - Ribbon, File menu, PropertyGrid, canvas, bands and selection handles — visible as soon as the report loads;
    select the Table or a cell to see selection handles and the PropertyGrid follow the theme.
  - The Edit tab's SQL/XML syntax highlighting — click the designer's **Edit** tab.
  - The expression editor dialog — select a cell with a `=Fields!...` value and open its `Value` property's
    "..." button in the PropertyGrid.

  The Data Sources and Dataset dialogs (below) follow the theme too — open them from the ribbon's **Data** tab.
- **Designer colours:** besides the Forms tokens, a theme can set the designer's own colours with `--rdl-*` variables
  (the area behind the page, bands, rulers, selection handles, ...).
  [`ReportDesigner/Themes/graphite.css`](../../ReportDesigner/Themes/graphite.css) lists every variable.
  The report page itself always stays white, so the canvas matches the output.

To ship the designer under your own name, set `ReportingBranding.Current` at startup, before creating a designer or viewer:

```csharp
ReportingBranding.Current = new ReportingBranding {
    DesignerName = "Acme Report Studio",        // window title, message boxes, About box
    ProductName = "Acme Reports",
    Icon = new Icon ("acme.ico"),
    HelpUrl = "https://acme.example/help",
    SupportUrl = "https://acme.example/support",
    WebsiteUrl = "https://acme.example",
    AboutText = "Copyright Acme Ltd.",
    SettingsFolderName = "AcmeReportStudio",    // keeps your settings apart from the stock designer's
};
```

- Anything left unset keeps the built-in text.
- `ShowAboutBox = false` hides About in the File menu.
- The About box always keeps the fyiReporting licence notice, which the licence requires. `AboutText` is shown above it.

## The embeddable designer's ribbon

`RdlUserControl` has the same chrome as the stand-alone designer: the ribbon (Home, Insert, Layout, Data, View),
the `fx` expression row and the status bar, with the same commands, the same enabled/checked rules and the same
keyboard shortcuts. What only a window of many reports has is left out: the report tabs and "+", Recent Files,
Options, Validate RDL and Help. Its **File** button holds New, Open, Save, Save As, Print and Export.

- `ShowFileButton = false` hides the File button and the Save button above the ribbon, for a host that keeps its
  own file handling. The control then leaves the File shortcuts (Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+P) to the host's form.
- `ShowThemeSwitch = true` shows the light/dark switch above the ribbon (hidden by default: the theme is usually the
  host's to choose). It changes that control's theme only, and the choice is not saved.
- The shortcuts work while the keyboard is somewhere in the control; a key pressed elsewhere on the host's form is
  the form's.

## Overriding ribbon/menu actions

`RdlDesigner` raises a cancellable event just before it opens a couple of its built-in dialogs, so a host
can show its own UI instead without replacing the ribbon (issue #469):

```csharp
designer.DataSourcesPropertiesRequested += (s, e) =>
{
    MyOwnDataSourceEditor.Show();
    e.Handled = true;          // skip the native "Manage Data Sources" dialog
};

designer.DataSetPropertiesRequested += (s, e) =>
{
    if (e.DataSetName == "Orders")
    {
        MyOwnDatasetEditor.Show(e.DataSetName);
        e.Handled = true;      // skip the native dataset-properties dialog
    }
    // otherwise fall through to the native dialog for every other dataset
};
```

Leaving `Handled` `false` (the default, and the behavior with no subscribers at all) runs the designer's
own dialog exactly as before these events existed.

## Host-supplied ribbon/menu icons

`RdlUserControl.IconProvider` (and `RdlDesigner.IconProvider` for the stand-alone shell) lets a host override
individual ribbon/menu icons, keyed by a stable name: the id of the command the item runs (`"File.Save"`,
`"Edit.Cut"`, `"Insert.Table"`, ...), or the older names the toolbar icons had (`"document_new"`, `"edit_cut"`,
`"format_justify_left"`, ...). `IDesignerIconProvider`'s documentation lists them:

```csharp
class DarkIcons : IDesignerIconProvider
{
    public Image GetIcon(string name) => name switch
    {
        "document_new" => MyDarkIcons.New,
        "edit_cut" => MyDarkIcons.Cut,
        _ => null,          // keep the built-in icon for everything else
    };
}

designer.IconProvider = new DarkIcons();
```

Returning `null` for a name keeps the built-in icon (drawn from the Lucide set in the theme's text colour), so a
host can override as few or as many icons as it wants. No provider (the default) means the built-in icons throughout.

## Opening and saving from your own code

`RdlUserControl` has `OpenFileAsync(Uri)`, `FileSaveAsync()` and `FileSaveAsAsync()`, which wait for the user without
blocking the window's thread:

```csharp
if (await designer.FileSaveAsync())
    Close();
```

`FileSave()` and `FileSaveAs()` still work on the desktop but block while a dialog is up, and are marked obsolete.

To save somewhere other than a file, set `SaveReportHandler`. File, Save, Ctrl+S and `FileSaveAsync()` then call it:

```csharp
designer.SaveReportHandler = async rdl =>
{
    await myDatabase.SaveReportAsync(reportId, rdl);    // the message of an exception is shown to the user
    return true;                                        // false: not saved, say nothing
};
```

## Data Sources and Dataset dialogs on the embeddable designer (issue #469/#470)

The ribbon's **Data** tab opens both dialogs. A host can also open them from its own UI:

```csharp
// Host-provided "Data Sources..." button:
await designer.ShowDataSourcesDialogAsync();

// Host-provided "Datasets" menu, built from the report's current datasets:
foreach (string name in designer.GetDataSetNames())
    AddMenuItem(name, async () => await designer.ShowDataSetDialogAsync(name));
AddMenuItem("New...", async () => await designer.ShowDataSetDialogAsync());   // no name -- creates a new dataset
```

`ShowDataSourcesDialog()` and `ShowDataSetDialog()` still work on the desktop but block while the dialog is up, and are
marked obsolete.

Both raise a cancellable event first — `DataSourcesPropertiesRequested` / `DataSetPropertiesRequested` — so a
host can show its own UI instead of the native dialog, the same pattern as "Overriding ribbon/menu actions"
above but on `RdlUserControl` rather than `RdlDesigner`:

```csharp
designer.DataSetPropertiesRequested += (s, e) =>
{
    if (e.DataSetName == "Orders")
    {
        MyOwnDatasetEditor.Show(e.DataSetName);
        e.Handled = true;      // skip the native dataset-properties dialog
    }
    // otherwise fall through to the native dialog for every other dataset
};
```

No subscribers (the default) runs the native dialog exactly as calling these methods always has.
