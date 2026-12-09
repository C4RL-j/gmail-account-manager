using System.Globalization;
using System.IO;
using GoogleAccountManager.Models;
using Microsoft.Data.Sqlite;

namespace GoogleAccountManager.Services;

public sealed class SqliteGoogleAccountRepository : IGoogleAccountRepository
{
    public SqliteGoogleAccountRepository(string? databasePath = null)
    {
        try
        {
            DatabasePath = Path.GetFullPath(databasePath ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GoogleAccountManager",
                "accounts.db"));
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw new AccountRepositoryException("The local account database location is unavailable.", exception);
        }
    }

    public string DatabasePath { get; }

    public IReadOnlyList<GoogleAccount> Load()
    {
        try
        {
            using var connection = OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT Id, Email, NormalizedEmail, DisplayName, Notes, CreatedAtUtc, AvatarPath,
                    BrowserType, BrowserProfileDirectory
                FROM GoogleAccounts
                ORDER BY CreatedAtUtc DESC, Email COLLATE NOCASE, Email;
                """;

            using var reader = command.ExecuteReader();
            var accounts = new List<GoogleAccount>();
            while (reader.Read())
            {
                var email = ReadRequiredString(reader, 1);
                var normalizedEmail = ReadRequiredString(reader, 2);
                var displayName = ReadOptionalString(reader, 3);
                var notes = ReadOptionalString(reader, 4);
                var avatarPath = ReadOptionalString(reader, 6);
                // Unknown or unavailable assignments remain attached to their account for display/reassignment.
                var browserType = ReadOptionalString(reader, 7);
                var browserProfileDirectory = ReadOptionalString(reader, 8);

                if (!Guid.TryParseExact(ReadRequiredString(reader, 0), "D", out var id)
                    || id == Guid.Empty
                    || AccountInputValidation.ValidateEmail(email) is not null
                    || email != email.Trim()
                    || normalizedEmail != email.ToUpperInvariant()
                    || displayName != AccountInputValidation.NormalizeOptional(displayName)
                    || notes != AccountInputValidation.NormalizeOptional(notes)
                    || avatarPath != AccountInputValidation.NormalizeOptional(avatarPath)
                    || !DateTime.TryParseExact(ReadRequiredString(reader, 5), "O", CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind, out var createdAt)
                    || createdAt.Kind != DateTimeKind.Utc)
                {
                    throw InvalidStoredData();
                }

                accounts.Add(new GoogleAccount(id, email, displayName, notes, createdAt, avatarPath,
                    browserType, browserProfileDirectory));
            }

            return accounts;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "load");
        }
    }

    public void Add(GoogleAccount account)
    {
        var normalized = NormalizeAccount(account, requireCreatedAtUtc: true);

        try
        {
            using var connection = OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO GoogleAccounts (Id, Email, NormalizedEmail, DisplayName, Notes, CreatedAtUtc, AvatarPath,
                    BrowserType, BrowserProfileDirectory)
                VALUES ($id, $email, $normalizedEmail, $displayName, $notes, $createdAtUtc, $avatarPath,
                    $browserType, $browserProfileDirectory);
                """;
            AddEditableParameters(command, normalized);
            command.Parameters.AddWithValue("$createdAtUtc", normalized.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$browserType", (object?)normalized.BrowserType ?? DBNull.Value);
            command.Parameters.AddWithValue("$browserProfileDirectory", (object?)normalized.BrowserProfileDirectory ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 2067
            && exception.Message.Contains("GoogleAccounts.NormalizedEmail", StringComparison.Ordinal))
        {
            throw new DuplicateAccountException(exception);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "save");
        }
    }

    public void Update(GoogleAccount account)
    {
        var normalized = NormalizeAccount(account, requireCreatedAtUtc: false);
        try
        {
            using var connection = OpenDatabase();
            using var command = connection.CreateCommand();
            // Identity, creation time and the separately managed browser assignment stay unchanged.
            command.CommandText = """
                UPDATE GoogleAccounts
                SET Email = $email, NormalizedEmail = $normalizedEmail, DisplayName = $displayName,
                    Notes = $notes, AvatarPath = $avatarPath
                WHERE Id = $id;
                """;
            AddEditableParameters(command, normalized);
            if (command.ExecuteNonQuery() != 1)
            {
                throw MissingAccount();
            }
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 2067
            && exception.Message.Contains("GoogleAccounts.NormalizedEmail", StringComparison.Ordinal))
        {
            throw new DuplicateAccountException(exception);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "update");
        }
    }

    public void Delete(Guid id)
    {
        if (id == Guid.Empty) throw MissingAccount();
        try
        {
            using var connection = OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM GoogleAccounts WHERE Id = $id;";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            if (command.ExecuteNonQuery() != 1)
            {
                throw MissingAccount();
            }
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode is 787 or 1811)
        {
            throw new AccountRepositoryException(
                "This Google account has linked profiles or AI services. Remove or reassign those links before deleting the account.", exception);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "delete");
        }
    }

    public void SetBrowserProfile(Guid id, string? browserType, string? profileDirectory)
    {
        if (id == Guid.Empty) throw MissingAccount();
        var assignment = NormalizeBrowserProfile(browserType, profileDirectory);
        try
        {
            using var connection = OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE GoogleAccounts
                SET BrowserType = $browserType, BrowserProfileDirectory = $profileDirectory
                WHERE Id = $id;
                """;
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.Parameters.AddWithValue("$browserType", (object?)assignment.BrowserType ?? DBNull.Value);
            command.Parameters.AddWithValue("$profileDirectory", (object?)assignment.ProfileDirectory ?? DBNull.Value);
            if (command.ExecuteNonQuery() != 1) throw MissingAccount();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "save browser assignments for");
        }
    }

    private static (string? BrowserType, string? ProfileDirectory) NormalizeBrowserProfile(
        string? browserType, string? profileDirectory)
    {
        var type = AccountInputValidation.NormalizeOptional(browserType);
        var directory = AccountInputValidation.NormalizeOptional(profileDirectory);
        if (type is null && directory is null) return (null, null);
        if (type is null || directory is null)
        {
            throw new AccountRepositoryException("Choose both a browser and a browser profile, or clear the assignment.");
        }

        var canonicalType = new[] { "Brave", "Chrome", "Edge" }
            .FirstOrDefault(supported => string.Equals(supported, type, StringComparison.OrdinalIgnoreCase));
        var validDirectory = directory == "Default"
            || (directory.StartsWith("Profile ", StringComparison.Ordinal)
                && directory.Length > 8
                && directory.Skip(8).All(character => character is >= '0' and <= '9'));
        if (canonicalType is null || !validDirectory)
        {
            throw new AccountRepositoryException("Choose a supported browser and a valid local browser profile.");
        }

        return (canonicalType, directory);
    }

    private static GoogleAccount NormalizeAccount(GoogleAccount account, bool requireCreatedAtUtc)
    {
        if (account is null)
        {
            throw new AccountRepositoryException("Enter the account details before saving.");
        }

        var email = account.Email?.Trim();
        var validationMessage = AccountInputValidation.ValidateEmail(email);
        if (validationMessage is not null) throw new AccountRepositoryException(validationMessage);
        if (account.Id == Guid.Empty || (requireCreatedAtUtc && account.CreatedAtUtc.Kind != DateTimeKind.Utc))
        {
            throw new AccountRepositoryException("This account record could not be saved. Close the dialog and try again.");
        }

        var assignment = requireCreatedAtUtc
            ? NormalizeBrowserProfile(account.BrowserType, account.BrowserProfileDirectory)
            : (account.BrowserType, account.BrowserProfileDirectory);
        return account with
        {
            Email = email!,
            DisplayName = AccountInputValidation.NormalizeOptional(account.DisplayName),
            Notes = AccountInputValidation.NormalizeOptional(account.Notes),
            AvatarPath = AccountInputValidation.NormalizeOptional(account.AvatarPath),
            BrowserType = assignment.Item1,
            BrowserProfileDirectory = assignment.Item2
        };
    }

    private static void AddEditableParameters(SqliteCommand command, GoogleAccount account)
    {
        command.Parameters.AddWithValue("$id", account.Id.ToString("D"));
        command.Parameters.AddWithValue("$email", account.Email);
        command.Parameters.AddWithValue("$normalizedEmail", account.Email.ToUpperInvariant());
        command.Parameters.AddWithValue("$displayName", (object?)account.DisplayName ?? DBNull.Value);
        command.Parameters.AddWithValue("$notes", (object?)account.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("$avatarPath", (object?)account.AvatarPath ?? DBNull.Value);
    }

    internal SqliteConnection OpenDatabase()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        var existingDatabase = File.Exists(DatabasePath) && new FileInfo(DatabasePath).Length > 0;
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true,
            DefaultTimeout = 3
        }.ToString());

        try
        {
            connection.Open();
            EnsureSchema(connection, existingDatabase);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private void EnsureSchema(SqliteConnection connection, bool existingDatabase)
    {
        var columns = ReadColumnNames(connection);
        var optionalColumns = new[] { "AvatarPath", "BrowserType", "BrowserProfileDirectory" };
        var socialColumns = ReadColumnNames(connection, tableName: "SocialProfiles");
        var aiColumns = ReadColumnNames(connection, tableName: "AiServiceAccounts");
        var aiSchemaReady = HasAiServiceAccountSchema(connection, aiColumns);
        var creditColumns = ReadColumnNames(connection, tableName: "AiCreditBalances");
        var creditSchemaReady = HasAiCreditBalanceSchema(connection, creditColumns);
        if (creditColumns.Count > 0 && aiColumns.Count == 0) throw InvalidStoredData();
        var missingCreditRows = aiSchemaReady && creditSchemaReady && HasMissingCreditBalances(connection);
        var downloadColumns = ReadColumnNames(connection, tableName: "AiDownloadMonitoring");
        var downloadSchemaReady = HasAiDownloadMonitoringSchema(connection, downloadColumns);
        if (downloadColumns.Count > 0 && aiColumns.Count == 0) throw InvalidStoredData();
        var missingDownloadRows = aiSchemaReady && downloadSchemaReady && HasMissingDownloadMonitoring(connection);
        if (HasRequiredColumns(columns) && optionalColumns.All(columns.Contains)
            && HasSocialProfileSchema(connection, socialColumns) && aiSchemaReady && creditSchemaReady && !missingCreditRows
            && downloadSchemaReady && !missingDownloadRows) return;

        // Only one process may migrate at a time. Recheck after obtaining the writer reservation.
        using var transaction = connection.BeginTransaction(deferred: false);
        columns = ReadColumnNames(connection, transaction);
        socialColumns = ReadColumnNames(connection, transaction, "SocialProfiles");
        aiColumns = ReadColumnNames(connection, transaction, "AiServiceAccounts");
        creditColumns = ReadColumnNames(connection, transaction, "AiCreditBalances");
        downloadColumns = ReadColumnNames(connection, transaction, "AiDownloadMonitoring");
        var createAccounts = columns.Count == 0;
        if (!createAccounts && !HasRequiredColumns(columns)) throw InvalidStoredData();
        var missingColumns = optionalColumns.Where(column => !columns.Contains(column)).ToArray();
        var createSocialProfiles = socialColumns.Count == 0;
        var socialSchemaReady = HasSocialProfileSchema(connection, socialColumns, transaction);
        var createAiServiceAccounts = aiColumns.Count == 0;
        aiSchemaReady = HasAiServiceAccountSchema(connection, aiColumns, transaction);
        var createCreditBalances = creditColumns.Count == 0;
        creditSchemaReady = HasAiCreditBalanceSchema(connection, creditColumns, transaction);
        if (creditColumns.Count > 0 && createAiServiceAccounts) throw InvalidStoredData();
        missingCreditRows = aiSchemaReady && creditSchemaReady && HasMissingCreditBalances(connection, transaction);
        var createDownloadMonitoring = downloadColumns.Count == 0;
        downloadSchemaReady = HasAiDownloadMonitoringSchema(connection, downloadColumns, transaction);
        if (downloadColumns.Count > 0 && createAiServiceAccounts) throw InvalidStoredData();
        missingDownloadRows = aiSchemaReady && downloadSchemaReady && HasMissingDownloadMonitoring(connection, transaction);
        if (!createAccounts && missingColumns.Length == 0 && socialSchemaReady && aiSchemaReady
            && creditSchemaReady && !missingCreditRows && downloadSchemaReady && !missingDownloadRows) return;

        // Back up once, before any schema change; concurrent initializers recheck above.
        if (existingDatabase) CreateVerifiedMigrationBackup();
        if (createAccounts)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE GoogleAccounts (
                    Id TEXT NOT NULL PRIMARY KEY,
                    Email TEXT NOT NULL,
                    NormalizedEmail TEXT NOT NULL UNIQUE,
                    DisplayName TEXT NULL,
                    Notes TEXT NULL,
                    CreatedAtUtc TEXT NOT NULL,
                    AvatarPath TEXT NULL,
                    BrowserType TEXT NULL,
                    BrowserProfileDirectory TEXT NULL
                );
                """;
            command.ExecuteNonQuery();
        }
        else
        {
            foreach (var column in missingColumns)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                // Column names come only from the fixed optionalColumns list above.
                command.CommandText = $"ALTER TABLE GoogleAccounts ADD COLUMN {column} TEXT NULL;";
                command.ExecuteNonQuery();
            }
        }

        if (createSocialProfiles)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE SocialProfiles (
                    Id TEXT NOT NULL PRIMARY KEY,
                    GoogleAccountId TEXT NOT NULL,
                    Platform TEXT NOT NULL COLLATE BINARY,
                    ProfileName TEXT NOT NULL,
                    Username TEXT NULL,
                    ProfileUrl TEXT NOT NULL COLLATE BINARY,
                    Notes TEXT NULL,
                    CreatedAtUtc TEXT NOT NULL,
                    AvatarPath TEXT NULL,
                    FOREIGN KEY (GoogleAccountId) REFERENCES GoogleAccounts(Id) ON DELETE RESTRICT
                );
                """;
            command.ExecuteNonQuery();
        }
        else if (!socialColumns.Contains("AvatarPath"))
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "ALTER TABLE SocialProfiles ADD COLUMN AvatarPath TEXT NULL;";
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                CREATE UNIQUE INDEX IF NOT EXISTS UX_SocialProfiles_Account_Platform_Url
                ON SocialProfiles (GoogleAccountId COLLATE BINARY, Platform COLLATE BINARY, ProfileUrl COLLATE BINARY);
                CREATE INDEX IF NOT EXISTS IX_SocialProfiles_Account_CreatedAtUtc
                ON SocialProfiles (GoogleAccountId, CreatedAtUtc DESC);
                """;
            command.ExecuteNonQuery();
        }

        if (createAiServiceAccounts)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE AiServiceAccounts (
                    Id TEXT NOT NULL PRIMARY KEY,
                    GoogleAccountId TEXT NOT NULL,
                    ServiceType TEXT NOT NULL COLLATE BINARY,
                    DisplayLabel TEXT NULL,
                    CreatedAtUtc TEXT NOT NULL,
                    FOREIGN KEY (GoogleAccountId) REFERENCES GoogleAccounts(Id) ON DELETE RESTRICT
                );
                CREATE UNIQUE INDEX UX_AiServiceAccounts_Account_Service
                ON AiServiceAccounts (GoogleAccountId COLLATE BINARY, ServiceType COLLATE BINARY);
                """;
            command.ExecuteNonQuery();
        }

        if (createCreditBalances)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE AiCreditBalances (
                    AiServiceAccountId TEXT NOT NULL PRIMARY KEY,
                    RemainingAmount TEXT NULL,
                    TotalAllowance TEXT NULL,
                    BalanceUnit TEXT NOT NULL,
                    BalanceStatus TEXT NOT NULL,
                    LastManualBalanceUpdateUtc TEXT NULL,
                    UpdatedAtUtc TEXT NOT NULL,
                    DailyGenerationCount INTEGER NOT NULL,
                    DailyCountDateLocal TEXT NULL,
                    BalanceMayBeOutdated INTEGER NOT NULL DEFAULT 0,
                    FOREIGN KEY (AiServiceAccountId) REFERENCES AiServiceAccounts(Id) ON DELETE CASCADE
                );
                """;
            command.ExecuteNonQuery();
        }
        else if (!creditColumns.Contains("BalanceMayBeOutdated"))
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "ALTER TABLE AiCreditBalances ADD COLUMN BalanceMayBeOutdated INTEGER NOT NULL DEFAULT 0;";
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO AiCreditBalances (AiServiceAccountId, RemainingAmount, TotalAllowance, BalanceUnit,
                    BalanceStatus, LastManualBalanceUpdateUtc, UpdatedAtUtc, DailyGenerationCount,
                    DailyCountDateLocal, BalanceMayBeOutdated)
                SELECT a.Id, NULL, NULL, 'Credits', 'Unknown', NULL, $updated, 0, NULL, 0
                FROM AiServiceAccounts AS a
                WHERE NOT EXISTS (SELECT 1 FROM AiCreditBalances AS b WHERE b.AiServiceAccountId = a.Id);
                """;
            command.Parameters.AddWithValue("$updated", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }

        if (createDownloadMonitoring)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE AiDownloadMonitoring (
                    AiServiceAccountId TEXT NOT NULL PRIMARY KEY,
                    Enabled INTEGER NOT NULL,
                    FolderPath TEXT NULL,
                    DailyDownloadCount INTEGER NOT NULL,
                    DailyCountDateLocal TEXT NULL,
                    UpdatedAtUtc TEXT NOT NULL,
                    FOREIGN KEY (AiServiceAccountId) REFERENCES AiServiceAccounts(Id) ON DELETE CASCADE
                );
                """;
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO AiDownloadMonitoring (AiServiceAccountId, Enabled, FolderPath, DailyDownloadCount,
                    DailyCountDateLocal, UpdatedAtUtc)
                SELECT a.Id, 0, NULL, 0, NULL, $updated FROM AiServiceAccounts AS a
                WHERE NOT EXISTS(SELECT 1 FROM AiDownloadMonitoring AS m WHERE m.AiServiceAccountId = a.Id);
                """;
            command.Parameters.AddWithValue("$updated", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static HashSet<string> ReadColumnNames(SqliteConnection connection,
        SqliteTransaction? transaction = null, string tableName = "GoogleAccounts")
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT name FROM pragma_table_info($tableName);";
        command.Parameters.AddWithValue("$tableName", tableName);
        using var reader = command.ExecuteReader();
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read()) columns.Add(reader.GetString(0));
        return columns;
    }

    private static bool HasRequiredColumns(HashSet<string> columns) =>
        new[] { "Id", "Email", "NormalizedEmail", "DisplayName", "Notes", "CreatedAtUtc" }.All(columns.Contains);

    private static bool HasSocialProfileSchema(SqliteConnection connection, HashSet<string> columns,
        SqliteTransaction? transaction = null)
    {
        if (columns.Count == 0) return false;
        if (!new[] { "Id", "GoogleAccountId", "Platform", "ProfileName", "Username", "ProfileUrl", "Notes", "CreatedAtUtc" }
            .All(columns.Contains)) throw InvalidStoredData();

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT COUNT(*) FROM pragma_foreign_key_list('SocialProfiles')
                WHERE "table" = 'GoogleAccounts' AND "from" = 'GoogleAccountId'
                    AND "to" = 'Id' AND on_delete = 'RESTRICT';
                """;
            if (Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
            {
                throw InvalidStoredData();
            }
        }

        return HasExpectedIndex(connection, transaction, "SocialProfiles", "UX_SocialProfiles_Account_Platform_Url", true,
                [("GoogleAccountId", false), ("Platform", false), ("ProfileUrl", false)])
            & HasExpectedIndex(connection, transaction, "SocialProfiles", "IX_SocialProfiles_Account_CreatedAtUtc", false,
                [("GoogleAccountId", false), ("CreatedAtUtc", true)])
            & columns.Contains("AvatarPath");
    }

    private static bool HasAiServiceAccountSchema(SqliteConnection connection, HashSet<string> columns,
        SqliteTransaction? transaction = null)
    {
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT type FROM sqlite_schema WHERE name = 'AiServiceAccounts';";
            var type = command.ExecuteScalar();
            if (type is null && columns.Count == 0) return false;
            if (type is not string value || value != "table") throw InvalidStoredData();
        }

        var expectedColumns = new Dictionary<string, (bool NotNull, int PrimaryKey)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Id"] = (true, 1), ["GoogleAccountId"] = (true, 0), ["ServiceType"] = (true, 0),
            ["DisplayLabel"] = (false, 0), ["CreatedAtUtc"] = (true, 0)
        };
        if (!expectedColumns.Keys.All(columns.Contains)) throw InvalidStoredData();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA table_info(AiServiceAccounts);";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(1);
                if (expectedColumns.TryGetValue(name, out var expected))
                {
                    if (!string.Equals(reader.GetString(2), "TEXT", StringComparison.OrdinalIgnoreCase)
                        || reader.GetBoolean(3) != expected.NotNull || reader.GetInt32(5) != expected.PrimaryKey)
                        throw InvalidStoredData();
                }
                else if (reader.GetInt32(5) != 0 || (reader.GetBoolean(3) && reader.IsDBNull(4)))
                {
                    // Unknown compatible columns remain intact; new required fields cannot be safely populated here.
                    throw InvalidStoredData();
                }
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT COUNT(*), SUM(CASE WHEN "table" = 'GoogleAccounts' AND "from" = 'GoogleAccountId'
                    AND "to" = 'Id' AND on_delete = 'RESTRICT' AND on_update = 'NO ACTION' THEN 1 ELSE 0 END)
                FROM pragma_foreign_key_list('AiServiceAccounts');
                """;
            using var reader = command.ExecuteReader();
            if (!reader.Read() || reader.GetInt64(0) != 1 || reader.GetInt64(1) != 1) throw InvalidStoredData();
        }

        if (!HasExpectedIndex(connection, transaction, "AiServiceAccounts", "UX_AiServiceAccounts_Account_Service", true,
            [("GoogleAccountId", false), ("ServiceType", false)])) throw InvalidStoredData();
        return true;
    }

    private static bool HasExpectedIndex(SqliteConnection connection, SqliteTransaction? transaction,
        string tableName, string indexName, bool unique, (string Name, bool Descending)[] expectedColumns)
    {
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT \"unique\", partial FROM pragma_index_list($tableName) WHERE name = $name;";
            command.Parameters.AddWithValue("$tableName", tableName);
            command.Parameters.AddWithValue("$name", indexName);
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return false;
            if (reader.GetBoolean(0) != unique || reader.GetBoolean(1)) throw InvalidStoredData();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT name, \"desc\", coll FROM pragma_index_xinfo($name) WHERE key = 1 ORDER BY seqno;";
            command.Parameters.AddWithValue("$name", indexName);
            using var reader = command.ExecuteReader();
            foreach (var column in expectedColumns)
            {
                if (!reader.Read() || reader.IsDBNull(0) || reader.GetString(0) != column.Name
                    || reader.GetBoolean(1) != column.Descending || reader.GetString(2) != "BINARY")
                {
                    throw InvalidStoredData();
                }
            }

            if (reader.Read()) throw InvalidStoredData();
        }

        return true;
    }

    private static bool HasAiCreditBalanceSchema(SqliteConnection connection, HashSet<string> columns,
        SqliteTransaction? transaction = null)
    {
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT type FROM sqlite_schema WHERE name = 'AiCreditBalances';";
            var type = command.ExecuteScalar();
            if (type is null && columns.Count == 0) return false;
            if (type is not string value || value != "table") throw InvalidStoredData();
        }

        var expectedColumns = new Dictionary<string, (string Type, bool NotNull, int PrimaryKey)>(StringComparer.OrdinalIgnoreCase)
        {
            ["AiServiceAccountId"] = ("TEXT", true, 1), ["RemainingAmount"] = ("TEXT", false, 0),
            ["TotalAllowance"] = ("TEXT", false, 0), ["BalanceUnit"] = ("TEXT", true, 0),
            ["BalanceStatus"] = ("TEXT", true, 0), ["LastManualBalanceUpdateUtc"] = ("TEXT", false, 0),
            ["UpdatedAtUtc"] = ("TEXT", true, 0), ["DailyGenerationCount"] = ("INTEGER", true, 0),
            ["DailyCountDateLocal"] = ("TEXT", false, 0), ["BalanceMayBeOutdated"] = ("INTEGER", true, 0)
        };
        if (!expectedColumns.Keys.Where(name => name != "BalanceMayBeOutdated").All(columns.Contains)) throw InvalidStoredData();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA table_info(AiCreditBalances);";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(1);
                if (expectedColumns.TryGetValue(name, out var expected))
                {
                    if (!string.Equals(reader.GetString(2), expected.Type, StringComparison.OrdinalIgnoreCase)
                        || reader.GetBoolean(3) != expected.NotNull || reader.GetInt32(5) != expected.PrimaryKey)
                        throw InvalidStoredData();
                }
                else if (reader.GetInt32(5) != 0 || (reader.GetBoolean(3) && reader.IsDBNull(4))) throw InvalidStoredData();
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT COUNT(*), SUM(CASE WHEN "table" = 'AiServiceAccounts' AND "from" = 'AiServiceAccountId'
                    AND "to" = 'Id' AND on_delete = 'CASCADE' AND on_update = 'NO ACTION' THEN 1 ELSE 0 END)
                FROM pragma_foreign_key_list('AiCreditBalances');
                """;
            using var reader = command.ExecuteReader();
            if (!reader.Read() || reader.GetInt64(0) != 1 || reader.GetInt64(1) != 1) throw InvalidStoredData();
        }

        return columns.Contains("BalanceMayBeOutdated");
    }

    private static bool HasMissingCreditBalances(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS(SELECT 1 FROM AiServiceAccounts AS a
                WHERE NOT EXISTS(SELECT 1 FROM AiCreditBalances AS b WHERE b.AiServiceAccountId = a.Id));
            """;
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 0;
    }

    private static bool HasAiDownloadMonitoringSchema(SqliteConnection connection, HashSet<string> columns,
        SqliteTransaction? transaction = null)
    {
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT type FROM sqlite_schema WHERE name = 'AiDownloadMonitoring';";
            var type = command.ExecuteScalar();
            if (type is null && columns.Count == 0) return false;
            if (type is not string value || value != "table") throw InvalidStoredData();
        }

        var expectedColumns = new Dictionary<string, (string Type, bool NotNull, int PrimaryKey)>(StringComparer.OrdinalIgnoreCase)
        {
            ["AiServiceAccountId"] = ("TEXT", true, 1), ["Enabled"] = ("INTEGER", true, 0),
            ["FolderPath"] = ("TEXT", false, 0), ["DailyDownloadCount"] = ("INTEGER", true, 0),
            ["DailyCountDateLocal"] = ("TEXT", false, 0), ["UpdatedAtUtc"] = ("TEXT", true, 0)
        };
        if (!expectedColumns.Keys.All(columns.Contains)) throw InvalidStoredData();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA table_info(AiDownloadMonitoring);";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(1);
                if (expectedColumns.TryGetValue(name, out var expected))
                {
                    if (!string.Equals(reader.GetString(2), expected.Type, StringComparison.OrdinalIgnoreCase)
                        || reader.GetBoolean(3) != expected.NotNull || reader.GetInt32(5) != expected.PrimaryKey)
                        throw InvalidStoredData();
                }
                else if (reader.GetInt32(5) != 0 || (reader.GetBoolean(3) && reader.IsDBNull(4))) throw InvalidStoredData();
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT COUNT(*), SUM(CASE WHEN "table" = 'AiServiceAccounts' AND "from" = 'AiServiceAccountId'
                    AND "to" = 'Id' AND on_delete = 'CASCADE' AND on_update = 'NO ACTION' THEN 1 ELSE 0 END)
                FROM pragma_foreign_key_list('AiDownloadMonitoring');
                """;
            using var reader = command.ExecuteReader();
            if (!reader.Read() || reader.GetInt64(0) != 1 || reader.GetInt64(1) != 1) throw InvalidStoredData();
        }
        return true;
    }

    private static bool HasMissingDownloadMonitoring(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS(SELECT 1 FROM AiServiceAccounts AS a
                WHERE NOT EXISTS(SELECT 1 FROM AiDownloadMonitoring AS m WHERE m.AiServiceAccountId = a.Id));
            """;
        var missing = Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 0;
        if (missing)
        {
            // An orphan may be a damaged existing configuration, not a newly linked account to initialize.
            using var integrity = connection.CreateCommand();
            integrity.Transaction = transaction;
            integrity.CommandText = "PRAGMA foreign_key_check(AiDownloadMonitoring);";
            using var reader = integrity.ExecuteReader();
            if (reader.Read()) throw InvalidStoredData();
        }
        return missing;
    }

    private void CreateVerifiedMigrationBackup()
    {
        var backupPath = $"{DatabasePath}.{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}.bak";
        var pendingPath = Path.ChangeExtension(backupPath, ".tmp");
        // Reserve a unique path without replacing an existing backup.
        using (new FileStream(pendingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }

        using (var source = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false, ForeignKeys = true, DefaultTimeout = 3
        }.ToString()))
        using (var backup = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = pendingPath, Mode = SqliteOpenMode.ReadWrite, Pooling = false, ForeignKeys = true, DefaultTimeout = 3
        }.ToString()))
        {
            source.Open();
            backup.Open();
            // A separate source connection can read while the migration connection holds BEGIN IMMEDIATE.
            source.BackupDatabase(backup);
            using var integrity = backup.CreateCommand();
            integrity.CommandText = "PRAGMA integrity_check;";
            using var reader = integrity.ExecuteReader();
            if (!reader.Read() || reader.GetString(0) != "ok" || reader.Read())
            {
                throw new AccountRepositoryException(
                    "The account database backup could not be verified. Your existing database has been preserved without changes.");
            }
        }

        // Only completed, verified copies receive the .bak extension.
        File.Move(pendingPath, backupPath);
    }

    private static AccountRepositoryException MissingAccount() => new(
        "This account no longer exists. Reload your saved accounts and try again.");

    private static string ReadRequiredString(SqliteDataReader reader, int ordinal)
    {
        return !reader.IsDBNull(ordinal) && reader.GetValue(ordinal) is string value
            ? value
            : throw InvalidStoredData();
    }

    private static string? ReadOptionalString(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : ReadRequiredString(reader, ordinal);
    }

    private static AccountRepositoryException InvalidStoredData() => new(
        "Some saved account information could not be read. The database has been preserved; restore a valid backup or check the file.");

    private static bool IsStorageException(Exception exception) => exception is
        SqliteException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static AccountRepositoryException CreateStorageError(Exception exception, string action)
    {
        var message = exception is SqliteException { SqliteErrorCode: 5 or 6 }
            ? "The account database is busy. Close other instances of the application and try again."
            : $"Could not {action} local Google accounts. Check that the account database is accessible and try again. Existing data has been preserved.";
        return new AccountRepositoryException(message, exception);
    }
}
