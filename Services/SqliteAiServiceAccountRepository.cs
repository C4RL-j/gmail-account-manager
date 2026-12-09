using System.Globalization;
using System.IO;
using GoogleAccountManager.Models;
using Microsoft.Data.Sqlite;

namespace GoogleAccountManager.Services;

public sealed class SqliteAiServiceAccountRepository : IAiServiceAccountRepository
{
    private readonly SqliteGoogleAccountRepository _database;

    public SqliteAiServiceAccountRepository(string? databasePath = null)
    {
        _database = new SqliteGoogleAccountRepository(databasePath);
    }

    public string DatabasePath => _database.DatabasePath;

    public IReadOnlyList<AiServiceAccount> Load()
    {
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT a.Id, a.GoogleAccountId, a.ServiceType, a.DisplayLabel, a.CreatedAtUtc, g.Id
                FROM AiServiceAccounts AS a
                LEFT JOIN GoogleAccounts AS g ON g.Id = a.GoogleAccountId
                ORDER BY a.CreatedAtUtc DESC, a.ServiceType, a.Id;
                """;
            using var reader = command.ExecuteReader();
            var accounts = new List<AiServiceAccount>();
            while (reader.Read())
            {
                var serviceType = ReadRequiredString(reader, 2);
                var label = reader.IsDBNull(3) ? null : ReadRequiredString(reader, 3);
                if (!Guid.TryParseExact(ReadRequiredString(reader, 0), "D", out var id)
                    || id == Guid.Empty
                    || !Guid.TryParseExact(ReadRequiredString(reader, 1), "D", out var accountId)
                    || accountId == Guid.Empty
                    || reader.IsDBNull(5)
                    || serviceType != AiServiceDefinitions.NormalizeType(serviceType)
                    || label != AccountInputValidation.NormalizeOptional(label)
                    || !DateTime.TryParseExact(ReadRequiredString(reader, 4), "O", CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind, out var createdAt)
                    || createdAt.Kind != DateTimeKind.Utc)
                {
                    throw InvalidStoredData();
                }

                accounts.Add(new AiServiceAccount(id, accountId, serviceType, label, createdAt));
            }

            return accounts;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "load");
        }
    }

    public void Add(AiServiceAccount account)
    {
        if (account is null) throw new AccountRepositoryException("Choose an AI service and Google account before linking.");
        var serviceType = AiServiceDefinitions.NormalizeType(account.ServiceType)
            ?? throw new AccountRepositoryException("Choose a supported AI service.");
        if (account.GoogleAccountId == Guid.Empty) throw new AccountRepositoryException("Choose a Google account for this AI service.");
        if (account.Id == Guid.Empty || account.CreatedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new AccountRepositoryException("This AI service could not be linked. Close the dialog and try again.");
        }

        try
        {
            using var connection = _database.OpenDatabase();
            using var transaction = connection.BeginTransaction(deferred: false);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO AiServiceAccounts (Id, GoogleAccountId, ServiceType, DisplayLabel, CreatedAtUtc)
                VALUES ($id, $accountId, $serviceType, $label, $createdAtUtc);
                """;
            command.Parameters.AddWithValue("$id", account.Id.ToString("D"));
            command.Parameters.AddWithValue("$accountId", account.GoogleAccountId.ToString("D"));
            command.Parameters.AddWithValue("$serviceType", serviceType);
            command.Parameters.AddWithValue("$label", (object?)AccountInputValidation.NormalizeOptional(account.DisplayLabel) ?? DBNull.Value);
            command.Parameters.AddWithValue("$createdAtUtc", account.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
            SqliteAiCreditBalanceRepository.InsertUnknown(connection, transaction, account.Id, account.CreatedAtUtc);
            SqliteAiDownloadMonitoringRepository.InsertDisabled(connection, transaction, account.Id, account.CreatedAtUtc);
            transaction.Commit();
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 2067
            && exception.Message.Contains("AiServiceAccounts.GoogleAccountId", StringComparison.Ordinal))
        {
            throw new DuplicateAiServiceAccountException(exception);
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 787)
        {
            throw new AccountRepositoryException(
                "The selected Google account no longer exists. Reload your accounts and choose another account.", exception);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "link");
        }
    }

    public void Delete(Guid id)
    {
        if (id == Guid.Empty) throw MissingAccount();
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM AiServiceAccounts WHERE Id = $id;";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            if (command.ExecuteNonQuery() != 1) throw MissingAccount();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "unlink");
        }
    }

    private static string ReadRequiredString(SqliteDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && reader.GetValue(ordinal) is string value ? value : throw InvalidStoredData();

    private static AccountRepositoryException MissingAccount() => new(
        "This AI service association no longer exists. Reload your linked services and try again.");

    private static AccountRepositoryException InvalidStoredData() => new(
        "Some saved AI service information could not be read. The database has been preserved; restore a valid backup or check the file.");

    private static bool IsStorageException(Exception exception) => exception is
        SqliteException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static AccountRepositoryException CreateStorageError(Exception exception, string action)
    {
        var message = exception is SqliteException { SqliteErrorCode: 5 or 6 }
            ? "The account database is busy. Close other instances of the application and try again."
            : $"Could not {action} local AI service accounts. Check that the account database is accessible and try again. Existing data has been preserved.";
        return new AccountRepositoryException(message, exception);
    }
}
