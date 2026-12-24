using System.Text;
using Majorsilence.Reporting.RdlAsp;
using Majorsilence.Reporting.WebDesigner;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRdlAsp(settings =>
{
    builder.Configuration.Bind("Settings", settings);
});

string reportsFolder = Path.Combine(builder.Environment.ContentRootPath, "Reports");

builder.Services.AddRdlViewer(o =>
{
    o.ReportsFolder = reportsFolder;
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
app.UseStaticFiles();

// The report designer runs in the browser: the server only hands out its published files.
string designerFolder = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, app.Configuration["DesignerFolder"] ?? "designer"));
if (Directory.Exists(designerFolder))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(designerFolder),
        RequestPath = "/designer",
    });
}

app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRdlViewer();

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