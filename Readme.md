# Majorsilence Reporting (formerly My-FyiReporting)

Majorsilence Reporting is an open-source .NET reporting framework for building, rendering, and viewing RDL-based reports — a self-hosted alternative to SQL Server Reporting Services (SSRS) and Crystal Reports. It targets .NET 8 and .NET 10, renders reports to PDF and other formats from a variety of data sources, and ships both a fluent C# API for generating reports and a Windows drag-and-drop visual designer.

[![NuGet](https://img.shields.io/nuget/v/Majorsilence.Reporting.RdlEngine.SkiaSharp.svg?label=NuGet)](https://www.nuget.org/packages/Majorsilence.Reporting.RdlEngine.SkiaSharp/)
[![License](https://img.shields.io/github/license/majorsilence/Reporting.svg)](LICENSE.txt)
[![linux](https://github.com/majorsilence/Reporting/actions/workflows/linux.yml/badge.svg?branch=main)](https://github.com/majorsilence/Reporting/actions/workflows/linux.yml)
[![mac](https://github.com/majorsilence/Reporting/actions/workflows/mac.yml/badge.svg?branch=main)](https://github.com/majorsilence/Reporting/actions/workflows/mac.yml)
[![windows](https://github.com/majorsilence/Reporting/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/majorsilence/Reporting/actions/workflows/windows.yml)

```bash
dotnet add package Majorsilence.Reporting.RdlCreator.SkiaSharp
dotnet add package Majorsilence.Reporting.RdlEngine.SkiaSharp
dotnet add package Majorsilence.Reporting.RdlCri.SkiaSharp
```

**The core engine, report designer, and report viewer all support Linux, macOS, and Windows — the designer and viewer are built on [Majorsilence.Forms](https://github.com/majorsilence/Majorsilence.Forms), a cross-platform WinForms-API-compatible framework. Existing System.Windows.Forms host apps can still embed them as real WinForms controls via `Majorsilence.Forms.WinForms`'s `ToWinFormsControl()`, WPF, Avalonia, Uno, GTK 4 and terminal hosts follow the same pattern (see [Hosting in your UI framework](https://github.com/majorsilence/Reporting/wiki/27x-Hosting-Controls)).**

If you have any question about Majorsilence Reporting or want to discuss it, a discussion group is available here:

https://github.com/majorsilence/Reporting/discussions

**The report viewer and designer also run in web pages**, as WebAssembly: see
[Majorsilence.Reporting.BrowserViewer](Majorsilence.Reporting.BrowserViewer/README.md) and
[Majorsilence.Reporting.BrowserDesigner](Majorsilence.Reporting.BrowserDesigner/README.md).

# Documentation
See the [projects wiki](https://github.com/majorsilence/My-FyiReporting/wiki).

# Download

See the [downloads page](https://github.com/majorsilence/My-FyiReporting/wiki/Downloads).

Alternatively if you want keep up with the latest version you can always use Git

```bash
git clone https://github.com/majorsilence/Reporting.git
```

# Quick start

Add the [NuGet packages above](#majorsilence-reporting-formerly-my-fyireporting) to your project.

If running on linux install the [required fonts](https://github.com/majorsilence/My-FyiReporting/wiki/Linux---PDF-export-and-Fonts).

```bash
sudo apt install ttf-mscorefonts-installer
```

### Custom fonts for PDF export

Fonts shipped with your app, or kept in a folder the renderer does not scan, can be registered once at startup, before rendering. Registrations are process-wide.

```cs
using Majorsilence.Reporting.Rdl;

PdfFonts.RegisterFont("MICR Encoding", regular: "/app/fonts/MICREncoding.ttf");
PdfFonts.RegisterFontDirectory("/app/fonts");     // each font under the family it declares
PdfFonts.AddFallbackFamily("Noto Sans CJK JP");   // tried before the built-in fallbacks
```

A family you register replaces an installed one of the same name. Without code (RdlCmd, RdlMcp), set `MAJORSILENCE_PDF_FONT_DIRS` to a list of font folders separated by `:` (`;` on Windows).

You are now ready to create and generate reports.

## c# example, create report, connected to an sql database

See [Database Providers](https://github.com/majorsilence/My-FyiReporting/wiki/Database-Providers-Howto).

```cs
using Majorsilence.Reporting.RdlCreator;

// One time per app instance
RdlEngineConfig.RdlEngineConfigInit();

string dataProvider = "[PLACEHOLDER/Json/Microsoft.Data.SqlClient/MySQL.NET/Firebird.NET 2.0/Microsoft.Data.Sqlite/PostgreSQL";
var create = new Majorsilence.Reporting.RdlCreator.Create();

using var report = await create.GenerateRdl(dataProvider,
    connectionString,
    "SELECT CategoryID, CategoryName, Description FROM Categories",
    pageHeaderText: "DataProviderTest TestMethod1");

string filepath = System.IO.Path.Combine(Environment.CurrentDirectory, "PLACEHOLDER.pdf");
using var ofs = new Majorsilence.Reporting.Rdl.OneFileStreamGen(filepath, true);
await report.RunGetData(null);
await report.RunRender(ofs, Majorsilence.Reporting.Rdl.OutputPresentationType.PDF);
```

## c# example, create a pdf document

```cs
using Majorsilence.Reporting.RdlCreator;

// One time per app instance
RdlEngineConfig.RdlEngineConfigInit();

var document = new Majorsilence.Reporting.RdlCreator.Document()
{
    Description = "Sample report",
    Author = "John Doe",
    PageHeight = "11in",
    PageWidth = "8.5in",
    //Width = "7.5in",
    TopMargin = ".25in",
    LeftMargin = ".25in",
    RightMargin = ".25in",
    BottomMargin = ".25in"
}
.WithPage((page) =>
{
    page.WithHeight("10in")
    .WithWidth("7.5in")
    .WithText(new Text
    {
        Name = "TheSimplePageText",
        Top = ".1in",
        Left = ".1in",
        Width = "6in",
        Height = ".25in",
        Value = new Value { Text = "Text Area 1" },
        Style = new Style { FontSize = "12pt", FontWeight = "Bold" }
    });
});

using var fileStream = new FileStream("PLACEHOLDER.pdf", FileMode.Create, FileAccess.Write);
await document.Create(fileStream);
```

## c# load an existing rdl report via RdlEngine

note: Notice the namespace and type difference of Majorsilence.Reporting.RdlCreator.Report for creating new rdl reports versus Majorsilence.Reporting.Rdl.Report for running a report.

```cs
using Majorsilence.Reporting.Rdl;

// One time per app instance
RdlEngineConfig.RdlEngineConfigInit();

var rdlp = new RDLParser(System.IO.File.ReadAllText(@"C:\path\to\report\file.rdl"));
using var report = await rdlp.Parse();

string filepath = System.IO.Path.Combine(Environment.CurrentDirectory, "PLACEHOLDER.pdf");
using var ofs = new Majorsilence.Reporting.Rdl.OneFileStreamGen(filepath, true);
await report.RunGetData(null);
await report.RunRender(ofs, Majorsilence.Reporting.Rdl.OutputPresentationType.PDF);
```


# Development
Majorsilence Reporting is developed with the following workflow:

* Nothing happens for weeks or months
* Someone needs it to do something it doesn't already do
* That person implements that something and submits a pull request
* Repeat

If it doesn't have a feature that you want it to have, add it.  If it has a bug you need fixed, fix it.

See [Contribute](https://github.com/majorsilence/My-FyiReporting/wiki/Contribute).

## Building

CI and releases run through one [Cake.Sdk](https://cakebuild.net/docs/running-builds/runners/cake-sdk) script,
`build/build.cs` (needs the .NET 10 SDK or later; the Cake.Sdk version is pinned in `global.json`). The GitHub
workflows keep only what Actions has to own (triggers, runners, `setup-dotnet`, artifacts, service containers,
the draft release and the nuget.org push) and call a target per step, so any step can be reproduced locally from
the repository root:

```bash
dotnet build/build.cs -- --target=Info              # list what this machine would do
dotnet build/build.cs -- --target=Build
dotnet build/build.cs -- --target=Test
dotnet build/build.cs -- --target=Aot --arch=x64    # Native AOT RdlCmd/RdlNative/PdfNative for this OS
dotnet build/build.cs -- --target=Aot --cross=osx   # on Linux: the macOS AOT zips (what CI ships); AotVerify runs them on a Mac
dotnet build/build.cs -- --target=Package           # release zips and NuGet packages into Release-Builds/build-output
```

The full list of targets is at the top of `build/build.cs`. Most of the solution also targets net11.0, so a full
build needs the .NET 11 SDK installed alongside 10.

Pushing again to a pull request or branch cancels the CI runs still going for the commit before it.

## Branches and releases

Versions are `year.release.build`.

| Branch | Purpose |
| --- | --- |
| `release/26.0.x` | Stable 26.0.x line. Only bug fixes and security fixes. Tagged `v26.0.N`. |
| `main` | Development toward the 27.x.x releases planned for 2027. Includes the modernization work. |

* Fixes for the stable line target `release/26.0.x` and are then merged or cherry-picked forward into `main`.
* New features and breaking changes target `main`.

# Benchmarks

## one

BenchmarkDotNet v0.15.2, macOS 26.0.1 (25A362) [Darwin 25.0.0]
Apple M2, 1 CPU, 8 logical and 8 physical cores
.NET SDK 9.0.200
  [Host]     : .NET 8.0.13 (8.0.1325.6609), Arm64 RyuJIT AdvSIMD
  Job-AKATUD : .NET 8.0.13 (8.0.1325.6609), Arm64 RyuJIT AdvSIMD

BuildConfiguration=Release-DrawingCompat  RunStrategy=Throughput  

| Method     | Mean     | Error     | StdDev    | Ratio | RatioSD | Gen0     | Gen1     | Allocated | Alloc Ratio |
|----------- |---------:|----------:|----------:|------:|--------:|---------:|---------:|----------:|------------:|
| NestedJson | 5.401 ms | 0.0560 ms | 0.0935 ms |  0.99 |    0.03 | 390.6250 | 125.0000 |   3.12 MB |        1.00 |


|Threads|Duration|Source|Calls/Sec|Total Calls|Errors|
|-------|--------|------|---------:|----------:|-----:|
|1|30|JsonDataProviderBenchmark|162|4,873|0|
|20|30|JsonDataProviderBenchmark|362|10,865|0|
|20|30|JsonDataProviderBenchmark|363|10,894|0|
|30|30|JsonDataProviderBenchmark|334|10,043|0|
|40|30|JsonDataProviderBenchmark|316|9,497|0|
|50|30|JsonDataProviderBenchmark|296|8,905|0|


## two

BenchmarkDotNet v0.15.2, Windows 11 (10.0.26100.6584/24H2/2024Update/HudsonValley)
Intel Core i5-8350U CPU 1.70GHz (Max: 1.90GHz) (Kaby Lake R), 1 CPU, 8 logical and 4 physical cores
.NET SDK 8.0.414
  [Host]     : .NET 8.0.20 (8.0.2025.41914), X64 RyuJIT AVX2
  Job-AKATUD : .NET 8.0.20 (8.0.2025.41914), X64 RyuJIT AVX2

BuildConfiguration=Release-DrawingCompat  RunStrategy=Throughput  

| Method     | Mean     | Error    | StdDev   | Median   | Ratio | RatioSD | Gen0     | Gen1     | Allocated | Alloc Ratio |
|----------- |---------:|---------:|---------:|---------:|------:|--------:|---------:|---------:|----------:|------------:|
| NestedJson | 16.67 ms | 0.796 ms | 2.140 ms | 15.84 ms |  1.01 |    0.17 | 727.2727 | 272.7273 |   3.24 MB |        1.00 |


|Threads|Duration|Source|Calls/Sec|Total Calls|Errors|
|-------|--------|------|---------:|----------:|-----:|
|1|30|JsonDataProviderBenchmark|34|1,009|0|
|20|30|JsonDataProviderBenchmark|64|1,920|0|
|20|30|JsonDataProviderBenchmark|63|1,893|0|
|30|30|JsonDataProviderBenchmark|58|1,739|0|
|40|30|JsonDataProviderBenchmark|49|1,497|0|
|50|30|JsonDataProviderBenchmark|51|1,546|0|

## three

BenchmarkDotNet v0.15.2, Linux Ubuntu 24.04.3 LTS (Noble Numbat)
AMD Ryzen 5 3600 4.21GHz, 1 CPU, 12 logical and 6 physical cores
.NET SDK 8.0.120
[Host]     : .NET 8.0.20 (8.0.2025.41914), X64 RyuJIT AVX2
Job-AKATUD : .NET 8.0.20 (8.0.2025.41914), X64 RyuJIT AVX2

BuildConfiguration=Release-DrawingCompat  RunStrategy=Throughput

| Method     | Mean     | Error     | StdDev    | Ratio | RatioSD | Gen0     | Gen1     | Allocated | Alloc Ratio |
|----------- |---------:|----------:|----------:|------:|--------:|---------:|---------:|----------:|------------:|
| NestedJson | 5.542 ms | 0.1100 ms | 0.2011 ms |  1.00 |    0.05 | 359.3750 | 125.0000 |   2.94 MB |        1.00 |


|Threads|Duration|Source|Calls/Sec|Total Calls|Errors|
|-------|--------|------|---------:|----------:|-----:|
|1|30|JsonDataProviderBenchmark|152|4,571|0|
|20|30|JsonDataProviderBenchmark|403|12,115|0|
|20|30|JsonDataProviderBenchmark|406|12,196|0|
|30|30|JsonDataProviderBenchmark|358|10,757|0|
|40|30|JsonDataProviderBenchmark|315|9,460|0|
|50|30|JsonDataProviderBenchmark|290|8,720|0|


# License

The entire project is Apache 2.0 licensed with select sub projects tri-licensed.  Original code is apache 2.0 only.  New projects are tri-licensed as of 26.0.0.


## Report viewers

For new desktop integrations, use [Majorsilence.Reporting.RdlViewer](RdlViewer/RdlViewer.csproj), the Majorsilence.Forms viewer, which also runs on Avalonia and prints through the operating system. See [RdlReader](RdlReader/) for a standalone report reader.

The viewer reports progress, missing parameters and errors in the control itself, and can show page thumbnails (`ShowThumbnails`). The designer, the reader and the map designer have a ribbon in place of menus and toolbars, and come in two themes of their own, "Modern Light" and "Modern Dark"; `UseTheme` gives one viewer or embedded designer a theme without changing the rest of your application. See [Hosting the report viewer](Examples/Hosting/Readme.md) for these options.

The 27.x desktop packages need Majorsilence.Forms 26.13.1 or later.

The legacy Avalonia viewer packages, `Majorsilence.Reporting.UI.RdlAvalonia` and `Majorsilence.Reporting.UI`, are maintenance-only. The GTK3 viewer library (`RdlGtk3`) is also in maintenance mode; use the Majorsilence.Forms viewer for new desktop integrations.

## Apache 2.0 Licensed
- DataProviders
- EncryptionProver
- Majorsilence.WinformUtils
- RdlAsp.Mvc
- RdlCmd
- RdlCri
- RdlDesign
- RdlDesktop
- RdlEngine
- RdlGtk3
- RdlGtk3Viewer
- RdlMapFile
- RdlReader
- RdlViewer
- ReportDesigner

## Tri Licensed
- MIT License               — see LICENSE-MIT in sub folders
- Apache License 2.0        — see LICENSE-APACHE in sub folders
- BSD 2-Clause License      — see LICENSE-BSD in sub folders

tri-licensed projects

- Majorsilence.Spreadsheet
- Majorsilence.Pdf
- Majorsilence.Pdf.Security
- Majorsilence.Reporting.UI
- Majorsilence.Reporting.UI.RdlAvalonia
- PdfNative
- RdlCreator
- RdlNative
- WebDesigner
