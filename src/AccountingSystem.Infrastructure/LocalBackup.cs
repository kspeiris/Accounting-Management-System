using Microsoft.Data.Sqlite;

namespace AccountingSystem.Infrastructure;

public sealed class LocalBackup(string connectionString)
{
    public async Task SaveDaily(DateOnly date, CancellationToken ct)
    {
        var sourcePath = new SqliteConnectionStringBuilder(connectionString).DataSource;
        var folder = Path.Combine(Path.GetDirectoryName(sourcePath)!, "Backups");
        Directory.CreateDirectory(folder);
        var name = Path.Combine(folder, $"ledgerdesk-{date:yyyy-MM-dd}.sqlite");
        if (File.Exists(name)) return;
        var temporary = name + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using var snapshot = Snapshot();
            await using (var copy = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
                await snapshot.CopyToAsync(copy, ct);
            File.Move(temporary, name);
        }
        finally { File.Delete(temporary); }
    }

    public FileStream Snapshot()
    {
        var sourcePath = new SqliteConnectionStringBuilder(connectionString).DataSource;
        var temporary = Path.Combine(Path.GetDirectoryName(sourcePath)!, ".backup-" + Guid.NewGuid().ToString("N"));
        try
        {
            Copy(connectionString, CreateConnectionString(temporary, SqliteOpenMode.ReadWriteCreate));
            return new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.DeleteOnClose);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    public static void Restore(string target, string sourceFile)
    {
        var input = Path.GetFullPath(sourceFile);
        var targetPath = new SqliteConnectionStringBuilder(target).DataSource;
        if (!File.Exists(input) || string.Equals(input, targetPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose a separate Ledgerdesk backup file.");
        var source = CreateConnectionString(input, SqliteOpenMode.ReadOnly);
        using (var connection = new SqliteConnection(source))
        {
            connection.Open();
            using var check = connection.CreateCommand();
            check.CommandText = "PRAGMA integrity_check;";
            if (check.ExecuteScalar() as string != "ok") throw new InvalidOperationException("The backup did not pass the integrity check.");
            check.CommandText = "SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND name IN ('__EFMigrationsHistory', 'Companies', 'Journals', 'JournalLines');";
            if (Convert.ToInt32(check.ExecuteScalar()) != 4) throw new InvalidOperationException("The file is not a Ledgerdesk backup.");
            check.CommandText = "PRAGMA foreign_key_check;";
            using var violations = check.ExecuteReader();
            if (violations.Read()) throw new InvalidOperationException("The backup contains broken relationships.");
        }
        if (File.Exists(targetPath))
        {
            var previous = Path.Combine(Path.GetDirectoryName(targetPath)!, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.sqlite");
            Copy(target, CreateConnectionString(previous, SqliteOpenMode.ReadWriteCreate));
        }
        Copy(source, CreateConnectionString(targetPath, SqliteOpenMode.ReadWriteCreate));
    }

    private static string CreateConnectionString(string path, SqliteOpenMode mode) =>
        new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false, DefaultTimeout = 10 }.ToString();

    private static void Copy(string from, string to)
    {
        using var source = new SqliteConnection(from);
        using var destination = new SqliteConnection(to);
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
    }
}
