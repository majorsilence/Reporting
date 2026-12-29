# Report designer for web pages

The Majorsilence Reporting designer as a web component. It is the desktop designer compiled to WebAssembly, so it runs in the
browser: your server only hands out its files.

## ASP.NET Core

```bash
dotnet add package Majorsilence.Reporting.BrowserDesigner
```

```csharp
app.MapStaticAssets();      // .NET 9 and later: serves the files compressed
```

```html
<script type="module" src="/_content/Majorsilence.Reporting.BrowserDesigner/report-designer.js"></script>
<majorsilence-report-designer id="designer" style="height: 700px"></majorsilence-report-designer>

<script type="module">
  const designer = document.getElementById('designer');

  // File > Save and Ctrl+S; throw an Error to tell the user why it failed
  designer.saveReport = async rdl => {
    const response = await fetch('/reports/sales', { method: 'PUT', body: rdl });
    if (!response.ok) throw new Error('The report was not saved.');
  };

  await customElements.whenDefined('majorsilence-report-designer');
  await designer.loadRdl(await (await fetch('/reports/sales')).text());
</script>
```

`/reports/sales` stands for your own code, which decides who may read and change reports.
[Majorsilence.Reporting.WebExample](https://github.com/majorsilence/Reporting/tree/main/Majorsilence.Reporting.WebExample) is a
complete application.

On .NET 8, `UseStaticFiles` has to be told about one file type, and sends the files uncompressed unless you add response
compression:

```csharp
var types = new FileExtensionContentTypeProvider();
types.Mappings[".dat"] = "application/octet-stream";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = types });
```

## Other servers

Each [release](https://github.com/majorsilence/Reporting/releases) has the same files as
`<version>-majorsilence-reporting-browser-designer.zip`. Serve the folder from the same site (origin) as your page and load
`report-designer.js` from there. `.wasm` files need the type `application/wasm`. Beside each file is a `.br` and a `.gz` for servers
that send precompressed files. Opened by itself, `index.html` is a designer that opens and saves files on the user's computer.

## The component

| | |
|---|---|
| `await loadRdl(rdl)` | Shows a report. Unsaved changes to the one before are lost. Fails when the text is not a report. |
| `await getRdl()` | The report as it is now. |
| `await isModified()` | Whether there are changes that were not saved. |
| `await addDataFile(name, content)` | Gives reports a file to preview with. |
| `saveReport` | Your function `async rdl => { ... }` for File > Save. Without it the user gets a file. |
| events `ready`, `change`, `error` | It has started; the user changed the report; it could not start. |

It works in Blazor, React and Angular as any custom element does; the
[migration notes](https://github.com/majorsilence/Reporting/blob/main/WebDesigner/MIGRATION.md) have an example for each. Moving the
element to another place in the page starts the designer again, without the report.

## Data for the preview

A preview uses the rows in the report itself, or JSON, XML or text your page supplies:

```js
await designer.addDataFile('sales.json', JSON.stringify({ Items: [{ Region: 'East', Amount: 120 }] }));
```

In the report, choose the data provider `Json`, the connection string `file=/data/sales.json` and the command text
`columns=Region,Amount;table=root_Items`. The file stays in the browser's memory.

### From a database

The browser cannot connect to a database, so your server runs the queries. In the ASP.NET Core application, with the package
`Majorsilence.Reporting.WebDesigner` and the package of the database's driver:

```csharp
builder.Services.AddReportQueries(o =>
{
    o.Connections["Sales"] = new ReportQueryConnection
    {
        DataProvider = "Microsoft.Data.SqlClient",
        ConnectionString = builder.Configuration.GetConnectionString("SalesReadOnly")!,
        Policy = "Report designers",      // optional: the authorization policy a user has to meet
    };
});

app.MapReportQueries();                   // POST /report-queries, only for users who are signed in
```

```html
<majorsilence-report-designer id="designer" query-endpoint="/report-queries"></majorsilence-report-designer>
```

In the report, choose the data provider `Remote` and the connection string `connection=Sales`. If your users sign in with a token
instead of a cookie, add `designer.queryHeaders = async () => ({ Authorization: 'Bearer ' + token })`.

> **Whoever can use a connection can send it any SQL.** The designer is there to write queries. Give each connection a database
> account that can only read, and only what those users may see.

The browser never gets a connection string. Parameters are bound, except for those with several values, which the report engine
writes into the query as quoted text, as it does on the desktop. A query with more than 50,000 rows or 30 seconds is refused: see
`MaxRows` and `Timeout`. ODBC, OLE DB and `MySQL.NET` connections only take queries without parameters.

Another .NET program, or the same report on a server, runs such a report after registering the provider with
`RdlEngineConfig.RegisterDataProvider("Remote", ...)`: see `RemoteConnection`.

## What it cannot do

- **Connect to a database itself:** your server has to run the queries, as above. Shared data sources are not available.
- **Run a report's `<Code>`** in a preview, unless it was compiled beforehand, or load its `<CodeModules>` assemblies. **Check
  Syntax** is hidden.
- **Sign PDFs, or encrypt them** with a certificate, or open encrypted reports.
- **Save SVG with several pages, or HTML with pictures:** these are more than one file.
- **Run from another site** than the page it is in.

It needs a current browser. The first visit downloads about 12 MB (compressed with Brotli); after that the browser has it.
