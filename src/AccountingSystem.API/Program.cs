using System.Diagnostics;
using AccountingSystem.API;
using AccountingSystem.Infrastructure;

var published = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
var builder = LedgerdeskHost.CreateBuilder(args, published ? AppContext.BaseDirectory : null);
var folder = LedgerdeskHost.DataFolder(builder.Configuration);
using var books = LedgerdeskHost.LockBooks(folder);
var connection = LedgerdeskHost.ConnectionString(folder);

if (args is ["--restore", var restoreFile])
{
    LocalBackup.Restore(connection, restoreFile);
    Console.WriteLine($"Restored {Path.Combine(folder, "ledger.sqlite")}");
    return;
}

var port = builder.Configuration.GetValue("LEDGERDESK_PORT", 5187);
var openBrowser = builder.Configuration.GetValue("LEDGERDESK_OPEN_BROWSER", published);
await using var app = LedgerdeskHost.Build(builder, connection, port);
await LedgerdeskHost.StartAsync(app);
if (openBrowser)
{
    var address = app.Urls.Single();
    try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
    catch (Exception error) { app.Logger.LogWarning(error, "Open Ledgerdesk at {Address}", address); }
}
await app.WaitForShutdownAsync();
