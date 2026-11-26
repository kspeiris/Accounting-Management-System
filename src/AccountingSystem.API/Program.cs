using System.Diagnostics;
using System.Net;
using System.Text.Json.Serialization;
using AccountingSystem.Domain;
using AccountingSystem.Infrastructure;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var published = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args,
    ContentRootPath = published ? AppContext.BaseDirectory : null });
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
var port = builder.Configuration.GetValue("LEDGERDESK_PORT", 5187);
builder.WebHost.ConfigureKestrel(server =>
{
    server.Listen(IPAddress.Loopback, port);
    server.Limits.MaxRequestBodySize = 32 * 1024 * 1024;
});
var folder = Path.GetFullPath(builder.Configuration["LEDGERDESK_DATA"] ??
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ledgerdesk"));
Directory.CreateDirectory(folder);
var database = Path.Combine(folder, "ledger.sqlite");
var connectionString = new SqliteConnectionStringBuilder { DataSource = database, ForeignKeys = true, DefaultTimeout = 10 }.ToString();

using var owner = new FileStream(Path.Combine(folder, "ledger.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
if (args is ["--restore", var restoreFile])
{
    LocalBackup.Restore(connectionString, restoreFile);
    Console.WriteLine($"Restored {database}");
    return;
}

builder.Services.AddDbContext<BooksDb>(options => options.UseSqlite(connectionString));
builder.Services.AddScoped<BookService>();
builder.Services.AddSingleton(new LocalBackup(connectionString));
if (builder.Configuration.GetValue("LEDGERDESK_AUTOMATION", true)) builder.Services.AddHostedService<LocalMaintenance>();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 10 * 1024 * 1024);
var app = builder.Build();

app.Use(async (context, next) =>
{
    var request = context.Request;
    if (request.Host.Host is not ("127.0.0.1" or "localhost") ||
        request.Headers["Sec-Fetch-Site"] == "cross-site" ||
        request.Headers.TryGetValue("Origin", out var origin) && origin != $"http://{request.Host}" &&
            !(app.Environment.IsDevelopment() && origin == "http://127.0.0.1:5173"))
    {
        context.Response.StatusCode = 403;
        return;
    }
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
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

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BooksDb>();
    await db.Database.MigrateAsync();
    await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
}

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
await app.StartAsync();
var openBrowser = builder.Configuration.GetValue("LEDGERDESK_OPEN_BROWSER", published);
if (openBrowser)
{
    try { Process.Start(new ProcessStartInfo($"http://127.0.0.1:{port}/") { UseShellExecute = true }); }
    catch (Exception error) { app.Logger.LogWarning(error, "Open Ledgerdesk at http://127.0.0.1:{Port}/", port); }
}
await app.WaitForShutdownAsync();
