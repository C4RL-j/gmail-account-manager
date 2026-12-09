using System.Globalization;
using System.IO;
using GoogleAccountManager.Models;
using Microsoft.Data.Sqlite;

namespace GoogleAccountManager.Services;

public sealed class SqliteAiDownloadMonitoringRepository : IAiDownloadMonitoringRepository
{
    private readonly SqliteGoogleAccountRepository _database;
    private const string SelectSettings = """
        SELECT m.AiServiceAccountId, m.Enabled, m.FolderPath, m.DailyDownloadCount,
            m.DailyCountDateLocal, m.UpdatedAtUtc, a.Id
        FROM AiDownloadMonitoring AS m
        LEFT JOIN AiServiceAccounts AS a ON a.Id = m.AiServiceAccountId
        """;

    public SqliteAiDownloadMonitoringRepository(string? databasePath = null)
    {
        _database = new SqliteGoogleAccountRepository(databasePath);
    }

    public string DatabasePath => _database.DatabasePath;

    public IReadOnlyList<AiDownloadMonitoring> Load()
    {
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = SelectSettings + " ORDER BY m.AiServiceAccountId;";
            using var reader = command.ExecuteReader();
            var settings = new List<AiDownloadMonitoring>();
            var folders = new List<string>();
            while (reader.Read())
            {
                var item = ReadSettings(reader);
                if (item.FolderPath is { } folder)
                {
                    if (folders.Any(other => DownloadFolderValidation.IsOverlapping(folder, other))) throw InvalidStoredData();
                    folders.Add(folder);
                }
                settings.Add(item);
            }
            return settings;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "load");
        }
    }

    public AiDownloadMonitoring SaveSettings(Guid aiServiceAccountId, bool enabled, string? folder, DateTime utcNow)
    {
        RequireInput(aiServiceAccountId, utcNow);
        var normalizedFolder = DownloadFolderValidation.NormalizePath(folder);
        if (!string.IsNullOrWhiteSpace(folder) && normalizedFolder is null)
            throw new AccountRepositoryException("Choose a valid folder on a local Windows drive.");
        if (enabled && normalizedFolder is null)
            throw new AccountRepositoryException("Select a download folder before enabling monitoring.");

        try
        {
            using var connection = _database.OpenDatabase();
            using var transaction = connection.BeginTransaction(deferred: false);
            var original = Find(connection, transaction, aiServiceAccountId);

            // Pausing must remain possible when an unchanged saved directory is unavailable.
            if (normalizedFolder is not null && (enabled
                || !string.Equals(normalizedFolder, original.FolderPath, StringComparison.OrdinalIgnoreCase)))
                normalizedFolder = DownloadFolderValidation.NormalizeAndValidate(normalizedFolder);

            if (normalizedFolder is not null)
            {
                using var check = connection.CreateCommand();
                check.Transaction = transaction;
                check.CommandText = "SELECT FolderPath FROM AiDownloadMonitoring WHERE AiServiceAccountId <> $id AND FolderPath IS NOT NULL;";
                check.Parameters.AddWithValue("$id", aiServiceAccountId.ToString("D"));
                using var reader = check.ExecuteReader();
                while (reader.Read())
                {
                    var other = ReadFolder(reader, 0)!;
                    if (DownloadFolderValidation.IsOverlapping(normalizedFolder, other))
                        throw new AccountRepositoryException("This folder overlaps a folder already assigned to another AI account, including paused accounts. Choose a separate folder.");
                }
            }

            var updated = original with { Enabled = enabled, FolderPath = normalizedFolder, UpdatedAtUtc = utcNow };
            Write(connection, transaction, updated);
            transaction.Commit();
            return updated;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "save");
        }
    }

    public AiDownloadMonitoring? IncrementDownload(Guid aiServiceAccountId, string expectedFolder,
        DateOnly localDate, DateTime utcNow)
    {
        RequireInput(aiServiceAccountId, utcNow);
        var normalizedExpected = DownloadFolderValidation.NormalizePath(expectedFolder)
            ?? throw new AccountRepositoryException("The monitored download folder is unavailable.");
        try
        {
            using var connection = _database.OpenDatabase();
            using var transaction = connection.BeginTransaction(deferred: false);
            var original = Find(connection, transaction, aiServiceAccountId);
            // Check the committed configuration after reserving the writer, not the callback's old snapshot.
            if (!original.Enabled || !string.Equals(original.FolderPath, normalizedExpected, StringComparison.OrdinalIgnoreCase)) return null;
            var count = original.DailyCountDateLocal == localDate ? original.DailyDownloadCount : 0;
            if (count == int.MaxValue)
                throw new AccountRepositoryException("Today's detected download count is too large to increase. The saved count has been preserved.");

            var updated = original with
            {
                DailyDownloadCount = count + 1,
                DailyCountDateLocal = localDate,
                UpdatedAtUtc = utcNow
            };
            Write(connection, transaction, updated);
            transaction.Commit();
            return updated;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "update");
        }
    }

    internal static void InsertDisabled(SqliteConnection connection, SqliteTransaction transaction, Guid accountId, DateTime utcNow)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO AiDownloadMonitoring (AiServiceAccountId, Enabled, FolderPath, DailyDownloadCount,
                DailyCountDateLocal, UpdatedAtUtc)
            VALUES ($id, 0, NULL, 0, NULL, $updated);
            """;
        command.Parameters.AddWithValue("$id", accountId.ToString("D"));
        command.Parameters.AddWithValue("$updated", utcNow.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    private static AiDownloadMonitoring Find(SqliteConnection connection, SqliteTransaction transaction, Guid id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectSettings + " WHERE m.AiServiceAccountId = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadSettings(reader) : throw MissingSettings();
    }

    private static void Write(SqliteConnection connection, SqliteTransaction transaction, AiDownloadMonitoring settings)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE AiDownloadMonitoring SET Enabled = $enabled, FolderPath = $folder, DailyDownloadCount = $count,
                DailyCountDateLocal = $date, UpdatedAtUtc = $updated WHERE AiServiceAccountId = $id;
            """;
        command.Parameters.AddWithValue("$id", settings.AiServiceAccountId.ToString("D"));
        command.Parameters.AddWithValue("$enabled", settings.Enabled ? 1 : 0);
        command.Parameters.AddWithValue("$folder", (object?)settings.FolderPath ?? DBNull.Value);
        command.Parameters.AddWithValue("$count", settings.DailyDownloadCount);
        command.Parameters.AddWithValue("$date", (object?)settings.DailyCountDateLocal?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? DBNull.Value);
        command.Parameters.AddWithValue("$updated", settings.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        if (command.ExecuteNonQuery() != 1) throw MissingSettings();
    }

    private static AiDownloadMonitoring ReadSettings(SqliteDataReader reader)
    {
        var folder = ReadFolder(reader, 2);
        if (!Guid.TryParseExact(ReadString(reader, 0), "D", out var id) || id == Guid.Empty
            || reader.IsDBNull(6) || reader.GetValue(1) is not long enabled || enabled is not (0 or 1)
            || (enabled == 1 && folder is null)
            || reader.GetValue(3) is not long count || count < 0 || count > int.MaxValue
            || !DateTime.TryParseExact(ReadString(reader, 5), "O", CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var updated) || updated.Kind != DateTimeKind.Utc) throw InvalidStoredData();
        DateOnly? countDate = null;
        if (!reader.IsDBNull(4))
        {
            if (!DateOnly.TryParseExact(ReadString(reader, 4), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date)) throw InvalidStoredData();
            countDate = date;
        }
        if (count > 0 && countDate is null) throw InvalidStoredData();
        return new AiDownloadMonitoring(id, enabled == 1, folder, (int)count, countDate, updated);
    }

    private static string? ReadFolder(SqliteDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal)) return null;
        var folder = ReadString(reader, ordinal);
        try
        {
            if (folder != DownloadFolderValidation.NormalizePath(folder)) throw InvalidStoredData();
            return folder;
        }
        catch (AccountRepositoryException) { throw InvalidStoredData(); }
    }

    private static string ReadString(SqliteDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && reader.GetValue(ordinal) is string value ? value : throw InvalidStoredData();

    private static void RequireInput(Guid id, DateTime utcNow)
    {
        if (id == Guid.Empty) throw MissingSettings();
        if (utcNow.Kind != DateTimeKind.Utc)
            throw new AccountRepositoryException("The monitoring update time is unavailable. Close the dialog and try again.");
    }

    private static AccountRepositoryException MissingSettings() => new(
        "This AI service monitoring configuration is no longer available. Reload your linked services and try again.");

    private static AccountRepositoryException InvalidStoredData() => new(
        "Some saved download monitoring information could not be read. The database has been preserved; restore a valid backup or check the file.");

    private static bool IsStorageException(Exception exception) => exception is
        SqliteException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static AccountRepositoryException CreateStorageError(Exception exception, string action)
    {
        var message = exception is SqliteException { SqliteErrorCode: 5 or 6 }
            ? "The account database is busy. Close other instances of the application and try again."
            : $"Could not {action} local download monitoring settings. Check that the account database is accessible and try again. Existing data has been preserved.";
        return new AccountRepositoryException(message, exception);
    }
}
