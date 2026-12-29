using System.Data;
using System.Data.Common;
using System.Text.Json;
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

/// <summary>A database that reports in a browser may query, known to them only by its name.</summary>
public sealed class ReportQueryConnection
{
    /// <summary>The data provider, as in a report's &lt;DataProvider&gt;: one from RdlEngineConfig.xml or registered with <see cref="RdlEngineConfig.RegisterDataProvider"/>.</summary>
    public string DataProvider { get; set; } = "";

    /// <summary>
    /// Use an account that can only read, and only what these users may see: whoever may use the connection can send it
    /// any SQL.
    /// </summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>The authorization policy a user has to meet for this connection. Without one, whoever is signed in may use it.</summary>
    public string? Policy { get; set; }

    /// <summary>
    /// Whether the reports of <see cref="ReportViewerEndpoints.MapReportViewer"/> can show data of this connection to users who do
    /// not meet <see cref="Policy"/>. Whoever can save a report on the server can then read with this connection too.
    /// </summary>
    public bool OpenToReports { get; set; }
}

public sealed class ReportQueryOptions
{
    /// <summary>The connections by name. A report names one with the connection string <c>connection=name</c>.</summary>
    public Dictionary<string, ReportQueryConnection> Connections { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A query with more rows is refused.</summary>
    public int MaxRows { get; set; } = 50_000;

    /// <summary>A query that takes longer is refused.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}

public static class ReportQueryEndpoints
{
    private const int MaxRequestBytes = 1024 * 1024;

    /// <summary>Sets up the connections that <see cref="MapReportQueries"/> offers.</summary>
    public static IServiceCollection AddReportQueries(this IServiceCollection services, Action<ReportQueryOptions> configure)
    {
        var options = new ReportQueryOptions();
        configure(options);
        services.AddAuthorization();
        return services.AddSingleton(options);
    }

    /// <summary>
    /// Runs the queries of reports in a browser: <c>POST {pattern}</c>, which the data provider <c>Remote</c> calls.
    /// </summary>
    /// <remarks>
    /// Only for users who are signed in. The result takes further conventions, such as RequireAuthorization with a policy
    /// or RequireRateLimiting. Whoever gets through can run any SQL the account of the connection allows.
    /// </remarks>
    public static IEndpointConventionBuilder MapReportQueries(this IEndpointRouteBuilder app, string pattern = "/report-queries")
    {
        if (app.ServiceProvider.GetService<ReportQueryOptions>() is not { } options)
            throw new InvalidOperationException("Call AddReportQueries on the services first: it sets up the connections.");
        ILogger log = app.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ReportQueryEndpoints));
        return app.MapPost(pattern, (HttpContext context, IAuthorizationService authorization) => HandleAsync(context, authorization, options, log))
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(HttpContext context, IAuthorizationService authorization, ReportQueryOptions options, ILogger log)
    {
        // Another site can have a signed-in user's browser post a form or text here, but not JSON.
        if (!context.Request.HasJsonContentType())
            return Refuse(StatusCodes.Status415UnsupportedMediaType, "The query has to be sent as application/json.");

        RemoteQuery query;
        try
        {
            using JsonDocument json = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            query = RemoteQuery.Parse(json.RootElement);
            if (query.Report != null || query.Parameters.Exists(p => p.Value is object?[]))
                throw new FormatException("it is for MapReportViewer.");
        }
        catch (Exception e) when (e is JsonException or FormatException)
        {
            return Refuse(StatusCodes.Status400BadRequest, "This is not a query: " + e.Message);
        }

        if (!options.Connections.TryGetValue(query.Connection, out ReportQueryConnection? connection))
            return Refuse(StatusCodes.Status404NotFound, $"The server has no connection '{query.Connection}'.");
        if (connection.Policy != null && !(await authorization.AuthorizeAsync(context.User, connection.Policy)).Succeeded)
            return Refuse(StatusCodes.Status403Forbidden, $"You may not use the connection '{query.Connection}'.");

        TimeSpan limit = query.Timeout > 0 && query.Timeout < options.Timeout.TotalSeconds ? TimeSpan.FromSeconds(query.Timeout) : options.Timeout;
        using var time = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        time.CancelAfter(limit);
        CancellationToken cancellation = time.Token;
        try
        {
            // On another thread, and not waited for past the limit: some drivers do not stop when they are told to.
            string answer = await Task.Run(() => RunAsync(query, connection, options.MaxRows, limit, cancellation), cancellation).WaitAsync(cancellation);
            log.LogInformation("{User} queried {Connection}", context.User.Identity?.Name, query.Connection);
            return Results.Text(answer, "application/json");
        }
        catch (Exception) when (cancellation.IsCancellationRequested)
        {
            return Refuse(StatusCodes.Status504GatewayTimeout, $"The query took longer than {limit.TotalSeconds:0.#} seconds.");
        }
        catch (UnavailableException e)
        {
            // The reason can name the server or the account.
            log.LogError(e.InnerException, "The connection {Connection} cannot be opened", query.Connection);
            return Refuse(StatusCodes.Status502BadGateway, $"The server cannot open the connection '{query.Connection}'. Its log has the reason.");
        }
        catch (Exception e)
        {
            log.LogInformation(e, "A query of {User} on {Connection} failed", context.User.Identity?.Name, query.Connection);
            return Refuse(StatusCodes.Status422UnprocessableEntity, e.Message);
        }
    }

    private static IResult Refuse(int status, string reason) => Results.Text(reason, "text/plain", statusCode: status);

    private sealed class UnavailableException(Exception reason) : Exception(reason.Message, reason);

    private static async Task<string> RunAsync(RemoteQuery query, ReportQueryConnection connection, int maxRows, TimeSpan limit, CancellationToken cancellation)
    {
        await using DbConnection database = await OpenAsync(connection, cancellation);
        string? sql = query.Tables ? RdlEngineConfig.GetTableSelect(connection.DataProvider, database) : query.CommandText;
        if (string.IsNullOrWhiteSpace(sql))
            return RemoteQuery.RowsToJson([], []);          // it opens

        await using DbCommand command = database.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = Math.Max(1, (int)Math.Ceiling(limit.TotalSeconds));
        if (query.StoredProcedure)
            command.CommandType = CommandType.StoredProcedure;
        if (query.Parameters.Count > 0 && RdlEngineConfig.DoParameterReplacement(connection.DataProvider, database))
            throw new NotSupportedException($"The data provider {connection.DataProvider} has no named parameters, so it only takes queries without parameters here.");
        foreach (var (name, type, value) in query.Parameters)
        {
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            if (value == null)
                parameter.DbType = DbTypeOf(type);
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        await using DbDataReader reader = await command.ExecuteReaderAsync(query.SchemaOnly ? CommandBehavior.SchemaOnly : CommandBehavior.SingleResult, cancellation);
        var columns = new (string Name, Type Type)[reader.FieldCount];
        for (int i = 0; i < columns.Length; i++)
            columns[i] = (reader.GetName(i), reader.GetFieldType(i));
        var rows = new List<object?[]>();
        while (!query.SchemaOnly && await reader.ReadAsync(cancellation))
        {
            cancellation.ThrowIfCancellationRequested();
            if (rows.Count == maxRows)
                throw new InvalidOperationException($"The query has more than {maxRows} rows, the most this server returns.");
            var row = new object[columns.Length];
            reader.GetValues(row);
            for (int i = 0; i < row.Length; i++)
                columns[i].Type = Holding(columns[i].Type, row[i]);
            rows.Add(row);
        }
        return RemoteQuery.RowsToJson(columns, rows);
    }

    private static async Task<DbConnection> OpenAsync(ReportQueryConnection connection, CancellationToken cancellation)
    {
        IDbConnection? opened = null;
        try
        {
            opened = RdlEngineConfig.GetConnection(connection.DataProvider, connection.ConnectionString);
            if (opened is not DbConnection database)
                throw new NotSupportedException($"'{connection.DataProvider}' is not the data provider of a database.");
            await database.OpenAsync(cancellation);
            return database;
        }
        catch (Exception e)
        {
            opened?.Dispose();
            throw new UnavailableException(e);
        }
    }

    // SQLite decides the type value by value: a column that starts with whole numbers can go on with fractions or text.
    internal static Type Holding(Type column, object? value)
    {
        if (value is null or DBNull || value.GetType() == column)
            return column;
        return IsNumber(column) && IsNumber(value.GetType()) ? typeof(double) : typeof(string);
    }

    private static bool IsNumber(Type type) => Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal;

    private static DbType DbTypeOf(Type type) => type == typeof(byte[]) ? DbType.Binary
        : type == typeof(Guid) ? DbType.Guid
        : type == typeof(TimeSpan) ? DbType.Time
        : type == typeof(DateTimeOffset) ? DbType.DateTimeOffset
        : Enum.Parse<DbType>(Type.GetTypeCode(type).ToString());
}
