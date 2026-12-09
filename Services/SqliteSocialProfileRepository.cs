using System.Globalization;
using System.IO;
using GoogleAccountManager.Models;
using Microsoft.Data.Sqlite;

namespace GoogleAccountManager.Services;

public sealed class SqliteSocialProfileRepository : ISocialProfileRepository
{
    private readonly SqliteGoogleAccountRepository _database;

    public SqliteSocialProfileRepository(string? databasePath = null)
    {
        _database = new SqliteGoogleAccountRepository(databasePath);
    }

    public string DatabasePath => _database.DatabasePath;

    public IReadOnlyList<SocialProfile> Load()
    {
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT s.Id, s.GoogleAccountId, s.Platform, s.ProfileName, s.Username,
                    s.ProfileUrl, s.Notes, s.CreatedAtUtc, s.AvatarPath, g.Id
                FROM SocialProfiles AS s
                LEFT JOIN GoogleAccounts AS g ON g.Id = s.GoogleAccountId
                ORDER BY s.CreatedAtUtc DESC, s.ProfileName COLLATE NOCASE, s.Id;
                """;
            using var reader = command.ExecuteReader();
            var profiles = new List<SocialProfile>();
            while (reader.Read())
            {
                var platform = ReadRequiredString(reader, 2);
                var name = ReadRequiredString(reader, 3);
                var username = ReadOptionalString(reader, 4);
                var url = ReadRequiredString(reader, 5);
                var notes = ReadOptionalString(reader, 6);
                var avatarPath = ReadOptionalString(reader, 8);
                if (!Guid.TryParseExact(ReadRequiredString(reader, 0), "D", out var id)
                    || id == Guid.Empty
                    || !Guid.TryParseExact(ReadRequiredString(reader, 1), "D", out var accountId)
                    || accountId == Guid.Empty
                    || reader.IsDBNull(9)
                    || platform != SocialProfileInputValidation.NormalizePlatform(platform)
                    || string.IsNullOrWhiteSpace(name)
                    || name != name.Trim()
                    || username != AccountInputValidation.NormalizeOptional(username)
                    || url != url.Trim()
                    || SocialProfileInputValidation.ValidateUrl(url) is not null
                    || notes != AccountInputValidation.NormalizeOptional(notes)
                    || avatarPath != AccountInputValidation.NormalizeOptional(avatarPath)
                    || !DateTime.TryParseExact(ReadRequiredString(reader, 7), "O", CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind, out var createdAt)
                    || createdAt.Kind != DateTimeKind.Utc)
                {
                    throw InvalidStoredData();
                }

                profiles.Add(new SocialProfile(id, accountId, platform, name, username, url, notes, createdAt, avatarPath));
            }

            return profiles;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "load");
        }
    }

    public void Add(SocialProfile profile)
    {
        var normalized = NormalizeProfile(profile);
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO SocialProfiles (Id, GoogleAccountId, Platform, ProfileName, Username,
                    ProfileUrl, Notes, CreatedAtUtc, AvatarPath)
                VALUES ($id, $accountId, $platform, $name, $username, $url, $notes, $createdAtUtc, $avatarPath);
                """;
            AddEditableParameters(command, normalized);
            command.Parameters.AddWithValue("$accountId", normalized.GoogleAccountId.ToString("D"));
            command.Parameters.AddWithValue("$createdAtUtc", normalized.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }
        catch (SqliteException exception) when (IsDuplicate(exception))
        {
            throw new DuplicateSocialProfileException(exception);
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 787)
        {
            throw MissingParent(exception);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "save");
        }
    }

    public void Update(SocialProfile profile)
    {
        var normalized = NormalizeProfile(profile, forInsert: false);
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            // The parent, identity and original creation timestamp have separate ownership.
            command.CommandText = """
                UPDATE SocialProfiles
                SET Platform = $platform, ProfileName = $name, Username = $username,
                    ProfileUrl = $url, Notes = $notes, AvatarPath = $avatarPath
                WHERE Id = $id;
                """;
            AddEditableParameters(command, normalized);
            if (command.ExecuteNonQuery() != 1) throw MissingProfile();
        }
        catch (SqliteException exception) when (IsDuplicate(exception))
        {
            throw new DuplicateSocialProfileException(exception);
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 787)
        {
            throw MissingParent(exception);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "update");
        }
    }

    public void Delete(Guid id)
    {
        if (id == Guid.Empty) throw MissingProfile();
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM SocialProfiles WHERE Id = $id;";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            if (command.ExecuteNonQuery() != 1) throw MissingProfile();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "delete");
        }
    }

    public void Reassign(Guid id, Guid googleAccountId)
    {
        if (id == Guid.Empty) throw MissingProfile();
        if (googleAccountId == Guid.Empty) throw new AccountRepositoryException("Choose a Google account for this social profile.");
        try
        {
            using var connection = _database.OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE SocialProfiles SET GoogleAccountId = $accountId WHERE Id = $id;";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.Parameters.AddWithValue("$accountId", googleAccountId.ToString("D"));
            if (command.ExecuteNonQuery() != 1) throw MissingProfile();
        }
        catch (SqliteException exception) when (IsDuplicate(exception))
        {
            throw new DuplicateSocialProfileException(exception);
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 787)
        {
            throw MissingParent(exception);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            throw CreateStorageError(exception, "reassign");
        }
    }

    private static void AddEditableParameters(SqliteCommand command, SocialProfile profile)
    {
        command.Parameters.AddWithValue("$id", profile.Id.ToString("D"));
        command.Parameters.AddWithValue("$platform", profile.Platform);
        command.Parameters.AddWithValue("$name", profile.ProfileName);
        command.Parameters.AddWithValue("$username", (object?)profile.Username ?? DBNull.Value);
        command.Parameters.AddWithValue("$url", profile.ProfileUrl);
        command.Parameters.AddWithValue("$notes", (object?)profile.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("$avatarPath", (object?)profile.AvatarPath ?? DBNull.Value);
    }

    private static bool IsDuplicate(SqliteException exception) => exception.SqliteExtendedErrorCode == 2067
        && exception.Message.Contains("SocialProfiles.GoogleAccountId", StringComparison.Ordinal);

    private static AccountRepositoryException MissingProfile() => new(
        "This social profile no longer exists. Reload your saved profiles and try again.");

    private static AccountRepositoryException MissingParent(Exception exception) => new(
        "The selected Google account no longer exists. Reload your accounts and choose another account.", exception);

    private static SocialProfile NormalizeProfile(SocialProfile profile, bool forInsert = true)
    {
        if (profile is null)
        {
            throw new AccountRepositoryException("Enter the social profile details before saving.");
        }

        if (forInsert && profile.GoogleAccountId == Guid.Empty)
        {
            throw new AccountRepositoryException("Choose a Google account for this social profile.");
        }

        var platform = SocialProfileInputValidation.NormalizePlatform(profile.Platform);
        if (platform is null) throw new AccountRepositoryException("Choose a supported platform.");
        var name = profile.ProfileName?.Trim();
        if (string.IsNullOrEmpty(name)) throw new AccountRepositoryException("Enter a profile name.");
        var url = profile.ProfileUrl?.Trim();
        var validationMessage = SocialProfileInputValidation.ValidateUrl(url);
        if (validationMessage is not null) throw new AccountRepositoryException(validationMessage);
        if (profile.Id == Guid.Empty || (forInsert && profile.CreatedAtUtc.Kind != DateTimeKind.Utc))
        {
            throw new AccountRepositoryException("This social profile could not be saved. Close the dialog and try again.");
        }

        return profile with
        {
            Platform = platform,
            ProfileName = name,
            ProfileUrl = url!,
            Username = AccountInputValidation.NormalizeOptional(profile.Username),
            Notes = AccountInputValidation.NormalizeOptional(profile.Notes),
            AvatarPath = AccountInputValidation.NormalizeOptional(profile.AvatarPath)
        };
    }

    private static string ReadRequiredString(SqliteDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && reader.GetValue(ordinal) is string value ? value : throw InvalidStoredData();

    private static string? ReadOptionalString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ReadRequiredString(reader, ordinal);

    private static AccountRepositoryException InvalidStoredData() => new(
        "Some saved social profile information could not be read. The database has been preserved; restore a valid backup or check the file.");

    private static bool IsStorageException(Exception exception) => exception is
        SqliteException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static AccountRepositoryException CreateStorageError(Exception exception, string action)
    {
        var message = exception is SqliteException { SqliteErrorCode: 5 or 6 }
            ? "The account database is busy. Close other instances of the application and try again."
            : $"Could not {action} local social profiles. Check that the account database is accessible and try again. Existing data has been preserved.";
        return new AccountRepositoryException(message, exception);
    }
}
