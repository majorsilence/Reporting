using System.Collections;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Xml;
using Majorsilence.Reporting.Data;
using Majorsilence.Reporting.Rdl;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Majorsilence.Reporting.WebDesigner;

public sealed class ReportViewerOptions
{
    /// <summary>
    /// Finds a report by its name: its RDL, or null when there is none or this user may not see it. It is asked for each
    /// report, subreport and query, so it is the place to decide who may see what. Without it, whoever is signed in may
    /// see every report in <see cref="ReportsFolder"/>.
    /// </summary>
    public Func<string, HttpContext, Task<string?>>? FindReport { get; set; }

    /// <summary>
    /// Finds a picture a report names (Source External), given the names of the report and the picture: null when there is
    /// none or this user may not see it. The browser says which picture, so it can be any name. Without it, the pictures
    /// are the PNG, JPEG, GIF and BMP files in <see cref="ReportsFolder"/>, for whoever may see the report.
    /// </summary>
    public Func<string, string, HttpContext, Task<byte[]?>>? FindPicture { get; set; }

    /// <summary>The folder with the reports, <c>name.rdl</c>, and with what their data sources and pictures refer to.</summary>
    public string ReportsFolder { get; set; } = "Reports";

    /// <summary>A query with more rows is refused.</summary>
    public int MaxRows { get; set; } = 50_000;

    /// <summary>A query that takes longer is refused.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>The server side of the report viewer that runs in the browser (Majorsilence.Reporting.BrowserViewer).</summary>
public static class ReportViewerEndpoints
{
    private const int MaxRequestBytes = 1024 * 1024;

    /// <summary>Sets up the reports that <see cref="MapReportViewer"/> offers.</summary>
    public static IServiceCollection AddReportViewer(this IServiceCollection services, Action<ReportViewerOptions>? configure = null)
    {
        var options = new ReportViewerOptions();
        configure?.Invoke(options);
        services.AddAuthorization();
        return services.AddSingleton(options);
    }

    /// <summary>
    /// Hands out reports to the viewer in the browser, and runs their queries:
    /// <list type="bullet">
    ///   <item><c>GET {pattern}/reports?name=</c>: a report and its subreports, without their queries and connection strings</item>
    ///   <item><c>POST {pattern}/data</c>: the rows of one of a report's data sets, for the parameters given</item>
    ///   <item><c>GET {pattern}/pictures?report=&amp;name=</c>: a picture the report names</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// Only for users who are signed in. The result takes further conventions, such as RequireAuthorization with a policy.
    /// A user can give any value for a report parameter, also one the report does not list. A query that has to depend on
    /// who asks can use <c>User!UserID</c>, which is the name of the signed-in user here.
    /// A report whose data provider is <c>Remote</c> uses the connections of <see cref="ReportQueryEndpoints.AddReportQueries"/>, for
    /// users who meet the connection's policy or when it is <see cref="ReportQueryConnection.OpenToReports"/>.
    /// </remarks>
    public static IEndpointConventionBuilder MapReportViewer(this IEndpointRouteBuilder app, string pattern = "/report-viewer")
    {
        if (app.ServiceProvider.GetService<ReportViewerOptions>() is not { } options)
            throw new InvalidOperationException("Call AddReportViewer on the services first: it sets up the reports.");
        var server = new Server(options, app.ServiceProvider.GetService<ReportQueryOptions>(), app.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ReportViewerEndpoints)));

        RouteGroupBuilder group = app.MapGroup(pattern);
        group.MapGet("/reports", (string name, HttpContext context) => server.ReportAsync(name, context));
        // As a Delegate: a lambda with only an HttpContext is taken for a RequestDelegate, which has no result.
        group.MapPost("/data", (Delegate)((HttpContext context) => server.DataAsync(context))).WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes));
        group.MapGet("/pictures", (string report, string name, HttpContext context) => server.PictureAsync(report, name, context));
        group.RequireAuthorization();
        return group;
    }

    private sealed class Server(ReportViewerOptions options, ReportQueryOptions? connections, ILogger log)
    {
        private readonly ConcurrentDictionary<string, Compiled> _compiled = new(StringComparer.OrdinalIgnoreCase);

        private sealed record Compiled(string Rdl, Task<CompiledReport> Report, long At);

        private async Task<string?> FindAsync(string name, HttpContext context)
        {
            if (options.FindReport != null)
                return await options.FindReport(name, context);
            string? file = ViewerEndpoints.ResolveReportPath(options.ReportsFolder, name);
            return file != null && File.Exists(file) ? await File.ReadAllTextAsync(file, context.RequestAborted) : null;
        }

        internal async Task<IResult> ReportAsync(string name, HttpContext context)
        {
            string? rdl = await FindAsync(name, context);
            if (rdl == null)
                return NotFound(name);
            try
            {
                var (report, subreports) = BrowserReport.ForBrowser(rdl, name);
                var found = new Dictionary<string, string>();
                var toFind = new Queue<string>(subreports);
                var seen = new HashSet<string>(subreports);
                while (toFind.TryDequeue(out string? subreport))
                {
                    if (await FindAsync(subreport, context) is not { } itsRdl)
                        continue;           // the viewer says so where the subreport would be
                    (found[subreport], subreports) = BrowserReport.ForBrowser(itsRdl, subreport);
                    foreach (string next in subreports.Where(seen.Add))
                        toFind.Enqueue(next);
                }
                context.Response.Headers.CacheControl = "no-store";
                return Results.Json(new Dictionary<string, object?> { ["name"] = name, ["rdl"] = report, ["subreports"] = found, ["user"] = UserOf(context) });
            }
            catch (XmlException e)
            {
                log.LogError(e, "{Report}, or a subreport of it, is not a report", name);
                return Refuse(StatusCodes.Status500InternalServerError, $"'{name}' is not a report the viewer can read.");
            }
        }

        internal async Task<IResult> PictureAsync(string report, string name, HttpContext context)
        {
            if (await FindAsync(report, context) == null)
                return NotFound(report);
            byte[]? picture = null;
            if (options.FindPicture != null)
                picture = await options.FindPicture(report, name, context);
            else if (PictureFile(name) is { } file && File.Exists(file))
                picture = await File.ReadAllBytesAsync(file, context.RequestAborted);
            if (picture == null || PictureType(picture) is not { } type)
                return Refuse(StatusCodes.Status404NotFound, $"There is no picture '{name}'.");
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.Bytes(picture, type);
        }

        // By its first bytes: null for what is not a picture, whatever its name.
        private static string? PictureType(ReadOnlySpan<byte> content) =>
            content.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']) ? "image/png"
            : content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
            : content.StartsWith("GIF8"u8) ? "image/gif"
            : content.StartsWith("BM"u8) ? "image/bmp"
            : null;

        // Null for a place outside the folder of the reports.
        private string? PictureFile(string name)
        {
            string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.ReportsFolder)) + Path.DirectorySeparatorChar;
            try
            {
                string file = Path.GetFullPath(Path.Combine(folder, name.Replace('\\', '/')));
                bool named = Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".jpe" or ".gif" or ".bmp";
                return named && file.StartsWith(folder, StringComparison.Ordinal) ? file : null;
            }
            catch (ArgumentException)       // a name no file can have
            {
                return null;
            }
        }

        internal async Task<IResult> DataAsync(HttpContext context)
        {
            // Another site can have a signed-in user's browser post a form or text here, but not JSON.
            if (!context.Request.HasJsonContentType())
                return Refuse(StatusCodes.Status415UnsupportedMediaType, "The request has to be sent as application/json.");
            RemoteQuery query;
            try
            {
                using JsonDocument json = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
                query = RemoteQuery.Parse(json.RootElement);
                if (query.Report == null || query.CommandText == null)
                    throw new FormatException("it does not name a report and a data set.");
            }
            catch (Exception e) when (e is JsonException or FormatException)
            {
                return Refuse(StatusCodes.Status400BadRequest, "This is not a request for data: " + e.Message);
            }
            // More would be written into the query as text, see Query.BindLists.
            if (query.Parameters.Sum(p => p.Value is object?[] list ? list.Length : 1) > Query.MostBoundValues)
                return Refuse(StatusCodes.Status422UnprocessableEntity, $"More than {Query.MostBoundValues} values were chosen, the most this server takes.");

            string? rdl = await FindAsync(query.Report, context);
            if (rdl == null)
                return NotFound(query.Report);
            if (!await MayUseConnectionAsync(rdl, query.CommandText, context))
                return Refuse(StatusCodes.Status403Forbidden, $"You may not see the data '{query.CommandText}' of the report '{query.Report}'.");

            string user = UserOf(context);
            string language = context.Request.GetTypedHeaders().AcceptLanguage.OrderByDescending(l => l.Quality ?? 1).FirstOrDefault()?.Value.Value ?? "";
            var time = options.Timeout;
            try
            {
                // Not waited for past the limit: some drivers do not stop when they are told to.
                string answer = await Task.Run(() => RunAsync(query, rdl, user, language)).WaitAsync(time, context.RequestAborted);
                return Results.Text(answer, "application/json");
            }
            catch (TimeoutException)
            {
                return Refuse(StatusCodes.Status504GatewayTimeout, $"The data took longer than {time.TotalSeconds:0.#} seconds.");
            }
            catch (RefusedException e)
            {
                return Refuse(StatusCodes.Status422UnprocessableEntity, e.Message);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The reason can have the query or the name of the server in it, which the browser is not to know.
                log.LogError(e, "The data set {DataSet} of the report {Report} cannot be read", query.CommandText, query.Report);
                return Refuse(StatusCodes.Status502BadGateway, $"The server cannot read the data '{query.CommandText}' of the report '{query.Report}'. Its log has the reason.");
            }
        }

        private async Task<bool> MayUseConnectionAsync(string rdl, string dataSet, HttpContext context) =>
            connections == null || BrowserReport.ConnectionOf(rdl, dataSet) is not { } name
            || !connections.Connections.TryGetValue(name, out ReportQueryConnection? connection) || connection.Policy == null || connection.OpenToReports
            || (await context.RequestServices.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.User, connection.Policy)).Succeeded;

        private sealed class RefusedException(string message) : Exception(message);

        private async Task<string> RunAsync(RemoteQuery query, string rdl, string user, string language)
        {
            using Report report = (await CompileAsync(query.Report!, rdl)).CreateReport();
            report.Folder = options.ReportsFolder;
            report.UserID = user;
            if (language.Length > 0 && language != "*")
                report.SetClientLanguage(language);

            List<(string Name, Type Type)> columns = ReportDataSetReader.Columns(report, query.CommandText!);
            if (query.SchemaOnly)
                return RemoteQuery.RowsToJson(columns, []);

            var parameters = query.Parameters.Select(p => KeyValuePair.Create(p.Name.TrimStart('@'), p.Value is object?[] list ? new ArrayList(list) : p.Value));
            List<object?[]> rows = await ReportDataSetReader.ReadAsync(report, query.CommandText!, parameters!,
                options.MaxRows == int.MaxValue ? int.MaxValue : options.MaxRows + 1, Math.Max(1, (int)Math.Ceiling(options.Timeout.TotalSeconds)));
            if (rows.Count > options.MaxRows)
                throw new RefusedException($"The data '{query.CommandText}' has more than {options.MaxRows} rows, the most this server returns.");
            for (int i = 0; i < columns.Count; i++)
            {
                Type? type = null;
                foreach (object?[] row in rows)
                    if (row[i] is { } value and not DBNull)
                        type = type == null ? value.GetType() : ReportQueryEndpoints.Holding(type, value);
                columns[i] = (columns[i].Name, type ?? columns[i].Type);
            }
            return RemoteQuery.RowsToJson(columns, rows);
        }

        // Compiling asks the database about every query of the report, so it is kept as long as the report is the same. One with
        // messages is only kept for a moment: the database may just have been away.
        private async Task<CompiledReport> CompileAsync(string name, string rdl)
        {
            Compiled compiled = _compiled.AddOrUpdate(name, _ => Compile(rdl), (_, had) => had.Rdl == rdl && !Outdated(had) ? had : Compile(rdl));
            return await compiled.Report;

            Compiled Compile(string text) => new(text, Task.Run(() =>
                CompiledReport.CompileAsync(BrowserReport.ForQueries(text, connections), new CompiledReportOptions { Folder = options.ReportsFolder })), Environment.TickCount64);
        }

        private static bool Outdated(Compiled compiled)
        {
            if (Environment.TickCount64 - compiled.At < 10_000 || !compiled.Report.IsCompleted)
                return false;
            if (!compiled.Report.IsCompletedSuccessfully)
                return true;
            using Report report = compiled.Report.Result.CreateReport();
            return report.ErrorItems?.Count > 0;
        }

        private static string UserOf(HttpContext context) => context.User.Identity?.Name ?? "";

        private static IResult NotFound(string name) => Refuse(StatusCodes.Status404NotFound, $"There is no report '{name}'.");

        private static IResult Refuse(int status, string reason) => Results.Text(reason, "text/plain", statusCode: status);
    }
}
