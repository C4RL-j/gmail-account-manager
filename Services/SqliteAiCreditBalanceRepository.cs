using System.Globalization;
using System.IO;
using GoogleAccountManager.Models;
using Microsoft.Data.Sqlite;

namespace GoogleAccountManager.Services;

public sealed class SqliteAiCreditBalanceRepository : IAiCreditBalanceRepository
{
    private readonly SqliteGoogleAccountRepository _database;
    private const string SelectBalances = """
        SELECT b.AiServiceAccountId, b.RemainingAmount, b.TotalAllowance, b.BalanceUnit,
            b.BalanceStatus, b.LastManualBalanceUpdateUtc, b.UpdatedAtUtc, b.DailyGenerationCount,
            b.DailyCountDateLocal, b.BalanceMayBeOutdated, a.Id
        FROM AiCreditBalances AS b
        LEFT JOIN AiServiceAccounts AS a ON a.Id = b.AiServiceAccountId
        """;

    public SqliteAiCreditBalanceRepository(string? databasePath = null)
    {
        _database = new SqliteGoogleAccountRepository(databasePath);
    }

    public string DatabasePath => _database.DatabasePath;

    public IReadOnlyList<AiCreditBalance> Load()
    {
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = SelectBalances + " ORDER BY b.AiServiceAccountId;";
            using var reader = command.ExecuteReader();
            var balances = new List<AiCreditBalance>();
            while (reader.Read()) balances.Add(ReadBalance(reader));
            return balances;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "load");
        }
    }

    public AiCreditBalance SetBalance(Guid aiServiceAccountId, decimal? remaining, decimal? total, string unit, DateTime utcNow) =>
        Change(aiServiceAccountId, original => AiCreditBalanceCalculator.SetBalance(original, remaining, total, unit, utcNow));

    public AiCreditBalance RecordGeneration(Guid aiServiceAccountId, decimal? consumed, DateOnly localDate, DateTime utcNow) =>
        Change(aiServiceAccountId, original => AiCreditBalanceCalculator.RecordGeneration(original, consumed, localDate, utcNow));

    private AiCreditBalance Change(Guid id, Func<AiCreditBalance, AiCreditBalance> calculate)
    {
        if (id == Guid.Empty) throw MissingBalance();
        try
        {
            using var connection = _database.OpenDatabase();
            // Reserve the writer before reading, so concurrent manual marks cannot lose counts or consumption.
            using var transaction = connection.BeginTransaction(deferred: false);
            AiCreditBalance original;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = SelectBalances + " WHERE b.AiServiceAccountId = $id;";
                command.Parameters.AddWithValue("$id", id.ToString("D"));
                using var reader = command.ExecuteReader();
                if (!reader.Read()) throw MissingBalance();
                original = ReadBalance(reader);
            }

            var updated = calculate(original);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = """
                    UPDATE AiCreditBalances
                    SET RemainingAmount = $remaining, TotalAllowance = $total, BalanceUnit = $unit,
                        BalanceStatus = $status, LastManualBalanceUpdateUtc = $manualUpdated,
                        UpdatedAtUtc = $updated, DailyGenerationCount = $count, DailyCountDateLocal = $date,
                        BalanceMayBeOutdated = $outdated
                    WHERE AiServiceAccountId = $id;
                    """;
                command.Parameters.AddWithValue("$id", id.ToString("D"));
                command.Parameters.AddWithValue("$remaining", SerializeAmount(updated.RemainingAmount));
                command.Parameters.AddWithValue("$total", SerializeAmount(updated.TotalAllowance));
                command.Parameters.AddWithValue("$unit", updated.BalanceUnit);
                command.Parameters.AddWithValue("$status", updated.BalanceStatus);
                command.Parameters.AddWithValue("$manualUpdated", (object?)updated.LastManualBalanceUpdateUtc?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
                command.Parameters.AddWithValue("$updated", updated.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("$count", updated.DailyGenerationCount);
                command.Parameters.AddWithValue("$date", (object?)updated.DailyCountDateLocal?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? DBNull.Value);
                command.Parameters.AddWithValue("$outdated", updated.BalanceMayBeOutdated ? 1 : 0);
                if (command.ExecuteNonQuery() != 1) throw MissingBalance();
            }

            transaction.Commit();
            return updated;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "update");
        }
    }

    internal static void InsertUnknown(SqliteConnection connection, SqliteTransaction transaction, Guid accountId, DateTime utcNow)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO AiCreditBalances (AiServiceAccountId, RemainingAmount, TotalAllowance, BalanceUnit,
                BalanceStatus, LastManualBalanceUpdateUtc, UpdatedAtUtc, DailyGenerationCount, DailyCountDateLocal,
                BalanceMayBeOutdated)
            VALUES ($id, NULL, NULL, 'Credits', 'Unknown', NULL, $updated, 0, NULL, 0);
            """;
        command.Parameters.AddWithValue("$id", accountId.ToString("D"));
        command.Parameters.AddWithValue("$updated", utcNow.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    private static AiCreditBalance ReadBalance(SqliteDataReader reader)
    {
        var unit = ReadString(reader, 3);
        if (!Guid.TryParseExact(ReadString(reader, 0), "D", out var id) || id == Guid.Empty
            || reader.IsDBNull(10) || unit != AiCreditInputValidation.NormalizeUnit(unit)) throw InvalidStoredData();

        var remaining = ReadAmount(reader, 1, unit);
        var total = ReadAmount(reader, 2, unit);
        var status = ReadString(reader, 4);
        var manualUpdated = reader.IsDBNull(5) ? (DateTime?)null : ReadUtc(reader, 5);
        var updated = ReadUtc(reader, 6);
        DateOnly? countDate = null;
        if (!reader.IsDBNull(8))
        {
            if (!DateOnly.TryParseExact(ReadString(reader, 8), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date)) throw InvalidStoredData();
            countDate = date;
        }

        if (reader.GetValue(7) is not long count || count < 0 || count > int.MaxValue
            || (count > 0 && countDate is null)
            || reader.GetValue(9) is not long outdated || outdated is not (0 or 1)
            || (remaining is null && (status != "Unknown" || manualUpdated is not null || outdated != 0))
            || (remaining is not null && (status is not ("ManuallyEntered" or "Estimated") || manualUpdated is null)))
            throw InvalidStoredData();

        return new AiCreditBalance(id, remaining, total, unit, status, manualUpdated, updated,
            (int)count, countDate, outdated == 1);
    }

    private static decimal? ReadAmount(SqliteDataReader reader, int ordinal, string unit)
    {
        if (reader.IsDBNull(ordinal)) return null;
        var text = ReadString(reader, ordinal);
        if (!AiCreditInputValidation.TryParseAmount(text, unit, out var amount, out _) || amount is null
            || text != AiCreditInputValidation.FormatAmount(amount.Value)) throw InvalidStoredData();
        return amount;
    }

    private static DateTime ReadUtc(SqliteDataReader reader, int ordinal)
    {
        if (!DateTime.TryParseExact(ReadString(reader, ordinal), "O", CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var date) || date.Kind != DateTimeKind.Utc) throw InvalidStoredData();
        return date;
    }

    private static string ReadString(SqliteDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && reader.GetValue(ordinal) is string value ? value : throw InvalidStoredData();

    private static object SerializeAmount(decimal? value) => value is { } amount
        ? AiCreditInputValidation.FormatAmount(amount) : DBNull.Value;

    private static AccountRepositoryException MissingBalance() => new(
        "This AI service balance is no longer available. Reload your linked services and try again.");

    private static AccountRepositoryException InvalidStoredData() => new(
        "Some saved AI credit information could not be read. The database has been preserved; restore a valid backup or check the file.");

    private static bool IsStorageException(Exception exception) => exception is
        SqliteException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static AccountRepositoryException CreateStorageError(Exception exception, string action)
    {
        var message = exception is SqliteException { SqliteErrorCode: 5 or 6 }
            ? "The account database is busy. Close other instances of the application and try again."
            : $"Could not {action} local AI credit balances. Check that the account database is accessible and try again. Existing data has been preserved.";
        return new AccountRepositoryException(message, exception);
    }
}
