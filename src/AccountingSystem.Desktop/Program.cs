using System.Security.Cryptography;
using AccountingSystem.API;
using AccountingSystem.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;

namespace AccountingSystem.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            return Run(args);
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Ledgerdesk could not start", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        var root = AppContext.BaseDirectory;
        var builder = LedgerdeskHost.CreateBuilder(args, root);
        var folder = LedgerdeskHost.DataFolder(builder.Configuration);
        using var books = LedgerdeskHost.LockBooks(folder);
        var connection = LedgerdeskHost.ConnectionString(folder);
        if (args is ["--restore", var file])
        {
            LocalBackup.Restore(connection, file);
            return 0;
        }

        if (!File.Exists(Path.Combine(root, "wwwroot", "index.html")))
            throw new InvalidOperationException("The interface files are missing. Open Ledgerdesk from its complete published folder.");

        while (true)
        {
            var session = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var app = LedgerdeskHost.Build(builder, connection, port: 0, desktopSession: session);
            var restore = RunWindow(app, folder, session);
            if (restore is null) return 0;

            try
            {
                using var database = new SqliteConnection(connection);
                SqliteConnection.ClearPool(database);
                LocalBackup.Restore(connection, restore);
                MessageBox.Show("The backup was restored. Ledgerdesk will reopen the restored books.", "Ledgerdesk",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception error)
            {
                MessageBox.Show(error.GetBaseException().Message, "Restore could not finish", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            builder = LedgerdeskHost.CreateBuilder(args, root);
        }
    }

    private static string? RunWindow(WebApplication app, string folder, string session)
    {
        var started = false;
        try
        {
            LedgerdeskHost.StartAsync(app).GetAwaiter().GetResult();
            started = true;
            using var window = new DesktopWindow(new Uri(app.Urls.Single()), folder, session);
            System.Windows.Forms.Application.Run(window);
            return window.RestoreFile;
        }
        finally
        {
            try
            {
                if (started) app.StopAsync().GetAwaiter().GetResult();
            }
            finally
            {
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
    }
}
