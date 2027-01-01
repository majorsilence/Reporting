# Report viewer for web pages

The Majorsilence Reporting viewer as a web component. It is the desktop viewer compiled to WebAssembly, so reports are drawn,
searched, printed and exported in the browser. Your server hands out the reports and runs their queries.

## ASP.NET Core

```bash
dotnet add package Majorsilence.Reporting.BrowserViewer
dotnet add package Majorsilence.Reporting.WebDesigner
```

The second package is the server side. A report also needs the package of its database's driver, as anywhere else.

```csharp
builder.Services.AddReportViewer(o => o.ReportsFolder = "Reports");

app.MapStaticAssets();      // .NET 9 and later: serves the files compressed
app.MapReportViewer();      // /report-viewer, only for users who are signed in
```

```html
<script type="module" src="/_content/Majorsilence.Reporting.BrowserViewer/report-viewer.js"></script>
<majorsilence-report-viewer id="viewer" report-name="Sales" style="height: 700px"></majorsilence-report-viewer>
```

[Majorsilence.Reporting.WebExample](https://github.com/majorsilence/Reporting/tree/main/Majorsilence.Reporting.WebExample) is a
complete application. For .NET 8 see the
[designer's readme](https://github.com/majorsilence/Reporting/blob/main/Majorsilence.Reporting.BrowserDesigner/README.md#aspnet-core).

### Who sees what

Whoever is signed in can see every report in the folder. To decide it yourself, or to keep reports elsewhere:

```csharp
builder.Services.AddReportViewer(o => o.FindReport = async (name, context) =>
    await MayUserSee(context.User, name) ? await LoadRdl(name) : null);
```

It is asked for each report, subreport and query.

- **The browser gets** the layout, expressions, filters and parameters of a report, and the rows its queries return. All rows: a
  filter or hidden column of the report does not keep anything from the user.
- **A report's `<Code>`** is compiled on the server and runs in the browser. For this, add the package `Majorsilence.Reporting.RoslynCode` to
  the server and call `RoslynCodeCompiler.Register()` when it starts. The code can use the VB functions, and .NET's basic types,
  collections, LINQ and regular expressions. Without the package, or when the code has an error (the server's log says which), the viewer
  says that the code cannot run.
- **The browser does not get** the queries, the connection strings or a comment in the report. It asks for a data set by its name, and
  the server runs the query of its own copy.
- **Report parameters** can be given any value, also one the report does not offer. Values are bound, never part of the SQL, unless
  the report itself builds its query out of them with an expression. For rows that depend on who asks, use `User!UserID` in the
  query's parameters: it is the name of the signed-in user, from the server.

When users may not even see those, let the server draw the report: `MapRdlViewer` makes HTML, PDF, Excel, CSV and PowerPoint. It has no
authorization of its own, so add yours.

A report made with the designer in the browser names a connection of `AddReportQueries` (`connection=Sales`). The viewer shows it to users
who meet that connection's `Policy`, or to everyone who may see the report with `OpenToReports = true`. Set that only when you trust
whoever can save reports on the server: they can then read anything the connection can.

A query with more than 50,000 rows or 30 seconds is refused: see `MaxRows` and `Timeout`. ODBC, OLE DB and other providers that have no
`@` parameters get the values as quoted text, as on the desktop: do not use them for reports that people you do not trust can open.

## Other servers

Each [release](https://github.com/majorsilence/Reporting/releases) has the same files as
`<version>-majorsilence-reporting-browser-viewer.zip`. Serve the folder from the same site (origin) as your page, `.wasm` files as
`application/wasm`, and use `loadRdl`: `MapReportViewer` needs ASP.NET Core. Opened by itself, `index.html` shows a sample.

## The component

| | |
|---|---|
| `report-name` | Attribute: the report to show. Changing it shows another one. |
| `endpoint` | Attribute: where `MapReportViewer` is, when not at `/report-viewer`. |
| `await loadReport(name, { Region: ['East', 'West'], Year: 2026 })` | Shows a report the server has, with values for its parameters. |
| `await loadRdl(rdl, parameters)` | Shows a report the page has. |
| `await addDataFile(name, content)` | Gives such a report JSON, XML or text, which it reads as `file=/data/<name>`. |
| `await refresh()` | Runs the report again, with new data. |
| `await pageCount()` | How many pages it has. |
| `requestHeaders` | Your function `async () => ({ Authorization: 'Bearer ' + token })`, when a cookie does not sign the user in. |
| events `ready`, `error` | The viewer has started; a report could not be loaded, which the element also shows. |

It works in Blazor, React and Angular as any custom element does. Moving the element to another place in the page starts it again.

## What it cannot do

- **Load the `<CodeModules>` assemblies** of a report, or run the `<Code>` of a report the page has (`loadRdl`).
- **Follow a drill-through** to another report, or show pictures that are files on the server.
- **Sign PDFs, or encrypt them** with a certificate, or open encrypted reports.
- **Save SVG with several pages, or HTML with pictures:** these are more than one file.
- **Run from another site** than the page it is in.

`MapRdlViewer` can still render reports that need the first two. The viewer needs a current browser; the first visit downloads about 12 MB
(compressed with Brotli), after that the browser has it.
