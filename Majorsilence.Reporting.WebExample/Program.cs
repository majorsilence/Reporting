using System.Text;
using Majorsilence.Reporting.RdlAsp;
using Majorsilence.Reporting.WebDesigner;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRdlAsp(settings =>
{
    builder.Configuration.Bind("Settings", settings);
});

string reportsFolder = Path.Combine(builder.Environment.ContentRootPath, "Reports");

// Renders reports on the server, to HTML, PDF, Excel, CSV and PowerPoint.
builder.Services.AddRdlViewer(o =>
{
    o.ReportsFolder = reportsFolder;
});

// Compiles the <Code> of reports, also for the viewer in the browser.
Majorsilence.Reporting.RoslynCode.RoslynCodeCompiler.Register();

// The reports of the viewer in the browser. It gets them without their queries, which run here.
builder.Services.AddReportViewer(o =>
{
    o.ReportsFolder = reportsFolder;
});

// The databases that reports in the browser can query. They only know the name; the connection string stays here.
// Use an account that can only read: the designer sends its own SQL.
builder.Services.AddReportQueries(o =>
{
    o.Connections["Northwind"] = new ReportQueryConnection
    {
        DataProvider = "Microsoft.Data.Sqlite",
        ConnectionString = $"Data Source={Path.Combine(AppContext.BaseDirectory, "northwindEF.db")};Mode=ReadOnly",
    };
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

// The report designer and viewer run in the browser: the server only hands out their files, from the packages
// Majorsilence.Reporting.BrowserDesigner and Majorsilence.Reporting.BrowserViewer.
app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRdlViewer();

// Only for users who are signed in. This example has no sign-in, so while developing it lets everyone query its sample data.
var queries = app.MapReportQueries();
var viewer = app.MapReportViewer();
if (app.Environment.IsDevelopment())
{
    queries.AllowAnonymous();
    viewer.AllowAnonymous();
}

// Where the Designer page loads and saves reports. An application of yours would ask who the user is first
// (RequireAuthorization): everyone who reaches this can read and change the reports.
app.MapGet("/reports/{name}", (string name) => ReportFile(name) is { } file && File.Exists(file)
    ? Results.File(file, "application/xml")
    : Results.NotFound());
app.MapPut("/reports/{name}", async (string name, HttpRequest request) =>
{
    if (ReportFile(name) is not { } file)
        return Results.BadRequest("A report's name can have letters, digits, spaces, '-' and '_'.");
    using var reader = new StreamReader(request.Body, Encoding.UTF8);
    string rdl = await reader.ReadToEndAsync();
    if (string.IsNullOrWhiteSpace(rdl))
        return Results.BadRequest("The report is empty.");
    await File.WriteAllTextAsync(file, rdl, Encoding.UTF8);
    return Results.NoContent();
});

string? ReportFile(string name) => name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')
    ? Path.Combine(reportsFolder, name + ".rdl")
    : null;

app.Run();