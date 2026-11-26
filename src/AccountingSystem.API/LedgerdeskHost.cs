using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using AccountingSystem.Domain;
using AccountingSystem.Infrastructure;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.API;

/// <summary>Starts the local accounting service for the browser or Windows desktop.</summary>
public static class LedgerdeskHost
{
    public const string DesktopSessionHeader = "X-Ledgerdesk-Session";

    public static WebApplicationBuilder CreateBuilder(string[] args, string? contentRoot = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(LedgerdeskHost).Assembly.GetName().Name,
            ContentRootPath = contentRoot
        });
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole();
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
        return builder;
    }

    public static string DataFolder(IConfiguration configuration) =>
        Path.GetFullPath(configuration["LEDGERDESK_DATA"] ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ledgerdesk"));

    public static FileStream LockBooks(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new FileStream(Path.Combine(folder, "ledger.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error) when ((error.HResult & 0xFFFF) is 32 or 33)
        {
            throw new InvalidOperationException("These books are already open. Close the other Ledgerdesk window or service first.", error);
        }
    }

    public static string ConnectionString(string folder) => new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(folder, "ledger.sqlite"),
        ForeignKeys = true,
        DefaultTimeout = 10
    }.ToString();

    public static WebApplication Build(WebApplicationBuilder builder, string connectionString, int port, string? desktopSession = null)
    {
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.Listen(IPAddress.Loopback, port);
            server.Limits.MaxRequestBodySize = 32 * 1024 * 1024;
        });
        builder.Services.AddDbContext<BooksDb>(options => options.UseSqlite(connectionString));
        builder.Services.AddScoped<BookService>();
        builder.Services.AddSingleton(new LocalBackup(connectionString));
        if (builder.Configuration.GetValue("LEDGERDESK_AUTOMATION", true)) builder.Services.AddHostedService<LocalMaintenance>();
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
        builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 10 * 1024 * 1024);

        var app = builder.Build();
        var sessionBytes = desktopSession is null ? null : Encoding.ASCII.GetBytes(desktopSession);
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address) ||
                request.Host.Host is not ("127.0.0.1" or "localhost") ||
                request.Headers["Sec-Fetch-Site"] == "cross-site" ||
                request.Headers.TryGetValue("Origin", out var origin) && origin != $"http://{request.Host}" &&
                    !(sessionBytes is null && app.Environment.IsDevelopment() && origin == "http://127.0.0.1:5173") ||
                sessionBytes is not null && !HasDesktopSession(request, sessionBytes))
            {
                context.Response.StatusCode = 403;
                return;
            }

            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.XFrameOptions = "DENY";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Content-Security-Policy"] =
                "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            if (request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
            try
            {
                await next();
            }
            catch (Exception error) when (!context.Response.HasStarted)
            {
                var (status, title) = error switch
                {
                    BusinessRuleException rule => (rule.Status, rule.Message),
                    BadHttpRequestException bad => (bad.StatusCode, "The request is invalid."),
                    DbUpdateConcurrencyException => (409, "The record changed. Reload and try again."),
                    DbUpdateException { InnerException: SqliteException { SqliteExtendedErrorCode: 2067 or 1555 } } =>
                        (409, "A record with this identifier already exists."),
                    SqliteException { SqliteErrorCode: 5 or 6 } => (409, "The database is busy. Retry the operation."),
                    OverflowException => (400, "A financial value exceeds the supported range."),
                    _ => (500, "The application could not complete this request.")
                };
                if (status >= 500) app.Logger.LogError(error, "Request failed for {Method} {Path}", request.Method, request.Path);
                await Results.Problem(statusCode: status, title: title).ExecuteAsync(context);
            }
        });

        app.UseDefaultFiles();
        app.UseStaticFiles();
        var api = app.MapGroup("/api/v1");
        api.MapGet("/health", async (BooksDb db, CancellationToken ct) =>
            await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready", database = "sqlite" }) : Results.StatusCode(503));
        api.MapGet("/backup", (LocalBackup backup) => Results.File(backup.Snapshot(), "application/x-sqlite3",
            $"ledgerdesk-{DateTime.Now:yyyy-MM-dd-HHmmss}.sqlite"));
        ApiRoutes.Register(api);
        app.MapFallback("/api/{**path}", () => Results.NotFound());
        app.MapFallbackToFile("index.html");
        return app;
    }

    public static async Task StartAsync(WebApplication app, CancellationToken ct = default)
    {
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BooksDb>();
            await db.Database.MigrateAsync(ct);
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
        }
        await app.StartAsync(ct);
    }

    private static bool HasDesktopSession(HttpRequest request, byte[] expected) =>
        request.Headers.TryGetValue(DesktopSessionHeader, out var value) && value.Count == 1 &&
        value[0] is { } text && text.Length == expected.Length &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(text), expected);
}
