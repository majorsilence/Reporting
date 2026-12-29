# From the JavaScript designer and viewer to the ones in WebAssembly

- [From `<report-designer>` to `<majorsilence-report-designer>`](#from-report-designer-to-majorsilence-report-designer)
- [From `<report-viewer>` to `<majorsilence-report-viewer>`](#from-report-viewer-to-majorsilence-report-viewer)

# From `<report-designer>` to `<majorsilence-report-designer>`

The JavaScript designer is no longer in this package: the `<report-designer>` component, the Blazor component `RdlDesigner`,
the npm packages `@majorsilence/report-designer-react` and `@majorsilence/report-designer-angular`, and the server side
`AddRdlDesigner` / `MapRdlDesigner` with their options, among them `SchemaConnections`.

Its replacement is the desktop designer, compiled to WebAssembly. It opens the same RDL files.

## Set it up

1. Add the package: `dotnet add package Majorsilence.Reporting.BrowserDesigner`
2. Serve its files, with `app.MapStaticAssets()` on .NET 9 or later. Its
   [readme](../Majorsilence.Reporting.BrowserDesigner/README.md) has .NET 8, other servers and the list of what it cannot do.
3. Put the component in the page:

```html
<script type="module" src="/_content/Majorsilence.Reporting.BrowserDesigner/report-designer.js"></script>
<majorsilence-report-designer id="designer" style="height: 700px"></majorsilence-report-designer>
```

`Majorsilence.Reporting.WebExample` does this in an ASP.NET Core application, with loading and saving on the server.

## What changes

| `<report-designer>` | `<majorsilence-report-designer>` |
|---|---|
| `getRdl()` returns a string | `await getRdl()` |
| `loadRdl(xml)` | `await loadRdl(xml)`; fails when the text is not a report |
| `rdl` attribute | `loadRdl(xml)` |
| `save-endpoint` | `designer.saveReport = async rdl => { ... }`, called by File > Save; throw an `Error` to say why it failed |
| `load-endpoint` | fetch the report in your page and call `loadRdl` |
| `preview-endpoint` | none: the browser runs the report |
| schema lookup (`/schema`), `SchemaConnections` | `query-endpoint` and `MapReportQueries`, with the connections in `AddReportQueries` |

New: `isModified()`, and the events `ready`, `change` and `error`.

**Preview data.** A preview uses the rows in the report, or JSON, XML or text the page supplies:
`await designer.addDataFile('sales.json', json)`, which a report reads with the provider `Json` and the connection string
`file=/data/sales.json`. A report can
also query a database through your server: see the [readme](../Majorsilence.Reporting.BrowserDesigner/README.md#from-a-database).

**Load and save endpoints.** `MapRdlDesigner` mapped `/load` and `/save` without asking who the user is. Write your own, with your
application's authorization; the end of `Majorsilence.Reporting.WebExample/Program.cs` has both.

## In a framework

It is an ordinary custom element, so no wrapper package is needed.

**Blazor**, with a small module of your own (`designer.js`: `export const getRdl = el => el.getRdl(); export const loadRdl = (el, rdl) => el.loadRdl(rdl);`):

```razor
<majorsilence-report-designer @ref="_designer" style="height: 700px"></majorsilence-report-designer>
@code {
    ElementReference _designer;
    // var module = await JS.InvokeAsync<IJSObjectReference>("import", "./designer.js");
    // string rdl = await module.InvokeAsync<string>("getRdl", _designer);
}
```

**React:**

```jsx
const designer = useRef(null);
useEffect(() => {
  designer.current.saveReport = save;
  designer.current.loadRdl(rdl);
}, []);
return <majorsilence-report-designer ref={designer} style={{ height: 700 }} />;
```

**Angular:** add `CUSTOM_ELEMENTS_SCHEMA` to the component's `schemas`, put `<majorsilence-report-designer #designer>` in its
template, and call `loadRdl` and `getRdl` on `designer.nativeElement`.

# From `<report-viewer>` to `<majorsilence-report-viewer>`

The JavaScript viewer is no longer in this package either: the `<report-viewer>` component, the Blazor component `RdlReportViewer`, and
the npm packages in `npm/react-viewer` and `npm/angular-viewer`. Its replacement is the desktop viewer, compiled to WebAssembly.

`AddRdlViewer` / `MapRdlViewer` stay as they were, for applications that have the server render a report.

1. Add the package: `dotnet add package Majorsilence.Reporting.BrowserViewer`
2. On the server, `AddReportViewer(o => o.ReportsFolder = "Reports")`, `app.MapReportViewer()` and `app.MapStaticAssets()`. Its
   [readme](../Majorsilence.Reporting.BrowserViewer/README.md) says who sees what, and what the viewer cannot do.
3. Put the component in the page:

```html
<script type="module" src="/_content/Majorsilence.Reporting.BrowserViewer/report-viewer.js"></script>
<majorsilence-report-viewer report-name="Sales" style="height: 700px"></majorsilence-report-viewer>
```

| `<report-viewer>` | `<majorsilence-report-viewer>` |
|---|---|
| `report-name` | the same, or `await loadReport(name, parameters)` |
| `render-endpoint`, `parameters-endpoint` | `endpoint`, only when `MapReportViewer` is not at `/report-viewer` |
| `rdl` attribute | `await loadRdl(rdl, parameters)`; its data has to be in the report or given with `addDataFile` |
| `refresh()` | `await refresh()` |

**The browser now runs the report.** It gets the layout and all rows of the queries, though not the queries or connection strings. A report
whose rows a user may only see summed up or filtered needs a query that does so, or `MapRdlViewer`.

**Users have to be signed in,** which `MapRdlViewer` never asked for. `MapReportViewer().AllowAnonymous()` opens it to everyone.
