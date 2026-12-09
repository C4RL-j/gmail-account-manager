using System.Collections.ObjectModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

/// <summary>Session state shared by account pages; writes finish before the visible collection changes.</summary>
public sealed class AccountStore : ObservableObject
{
    private readonly IGoogleAccountRepository _repository;
    private readonly ObservableCollection<GoogleAccount> _accounts = [];
    private bool _isLoading;
    private bool _isLoaded;
    private string _errorMessage = string.Empty;
    private string _warningMessage = string.Empty;

    public AccountStore(IGoogleAccountRepository repository, AvatarService? avatars = null, BrowserCatalog? browsers = null, ISocialProfileRepository? socialRepository = null, AvatarService? socialAvatars = null, IAiServiceAccountRepository? aiServiceRepository = null, IAiCreditBalanceRepository? aiCreditRepository = null, Func<DateTime>? utcNow = null, Func<DateOnly>? localDate = null, IAiDownloadMonitoringRepository? downloadRepository = null, DownloadMonitoringService? downloadService = null)
    {
        _repository = repository;
        Avatars = avatars ?? new AvatarService();
        Browsers = browsers ?? new BrowserCatalog();
        Accounts = new ReadOnlyObservableCollection<GoogleAccount>(_accounts);
        Socials = new SocialProfileStore(socialRepository ?? (repository is SqliteGoogleAccountRepository database
            ? new SqliteSocialProfileRepository(database.DatabasePath)
            : throw new ArgumentException("Provide a social profile repository when using a custom account repository.", nameof(socialRepository))), this, socialAvatars);
        AiServices = new AiServiceAccountStore(aiServiceRepository ?? (repository is SqliteGoogleAccountRepository aiDatabase
            ? new SqliteAiServiceAccountRepository(aiDatabase.DatabasePath)
            : throw new ArgumentException("Provide an AI service repository when using a custom account repository.", nameof(aiServiceRepository))), this);
        AiCredits = new AiCreditBalanceStore(aiCreditRepository ?? (repository is SqliteGoogleAccountRepository creditDatabase
            ? new SqliteAiCreditBalanceRepository(creditDatabase.DatabasePath)
            : throw new ArgumentException("Provide an AI credit repository when using a custom account repository.", nameof(aiCreditRepository))), this, utcNow, localDate);
        Downloads = new DownloadMonitoringStore(downloadRepository ?? (repository is SqliteGoogleAccountRepository downloadDatabase
            ? new SqliteAiDownloadMonitoringRepository(downloadDatabase.DatabasePath)
            : throw new ArgumentException("Provide a download monitoring repository when using a custom account repository.", nameof(downloadRepository))), this, downloadService, utcNow, localDate);
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsLoading);
        _accounts.CollectionChanged += (_, _) => NotifyState();
    }

    public ReadOnlyObservableCollection<GoogleAccount> Accounts { get; }
    public AvatarService Avatars { get; }
    public BrowserCatalog Browsers { get; }
    public SocialProfileStore Socials { get; }
    public AiServiceAccountStore AiServices { get; }
    public AiCreditBalanceStore AiCredits { get; }
    public DownloadMonitoringStore Downloads { get; }
    public string WarningMessage => _warningMessage;
    public bool HasWarning => WarningMessage.Length > 0;
    public AsyncRelayCommand ReloadCommand { get; }
    public int AccountCount => Accounts.Count;
    public bool HasAccounts => AccountCount > 0;
    public bool IsLoading => _isLoading;
    public bool HasError => ErrorMessage.Length > 0;
    public string ErrorMessage => _errorMessage;
    public bool IsEmpty => _isLoaded && !IsLoading && !HasError && !HasAccounts;
    public bool CanAddAccount => _isLoaded && !IsLoading && !HasError;

    public async Task LoadAsync()
    {
        if (IsLoading) return;
        _isLoading = true;
        _errorMessage = string.Empty;
        NotifyState();
        try
        {
            // Microsoft.Data.Sqlite performs synchronous I/O. Keep that work off the dispatcher.
            var loaded = await Task.Run(_repository.Load);
            _accounts.Clear();
            foreach (var account in loaded) _accounts.Add(account);
            _isLoaded = true;
            await Task.WhenAll(Socials.LoadAsync(), AiServices.LoadAsync());
        }
        catch (AccountRepositoryException exception)
        {
            _errorMessage = exception.Message;
        }
        finally
        {
            _isLoading = false;
            NotifyState();
        }
    }

    public async Task AddAsync(string email, string? displayName, string? notes)
    {
        if (!CanAddAccount)
            throw new AccountRepositoryException("Accounts are not ready yet. Try loading them again.");

        var trimmedEmail = email.Trim();
        var validation = AccountInputValidation.ValidateEmail(trimmedEmail);
        if (validation is not null) throw new AccountRepositoryException(validation);
        if (ContainsEmail(trimmedEmail)) throw new DuplicateAccountException();

        var account = new GoogleAccount(Guid.NewGuid(), trimmedEmail,
            AccountInputValidation.NormalizeOptional(displayName),
            AccountInputValidation.NormalizeOptional(notes), DateTime.UtcNow);
        await Task.Run(() => _repository.Add(account));
        _accounts.Insert(0, account);
    }

    public bool ContainsEmail(string email, Guid? excludedId = null)
    {
        var key = email.Trim().ToUpperInvariant();
        return Accounts.Any(account => account.Id != excludedId && string.Equals(account.Email.ToUpperInvariant(), key, StringComparison.Ordinal));
    }

    public async Task UpdateAsync(Guid id, string email, string? displayName, string? notes, string? sourcePicture = null, bool removePicture = false)
    {
        var original = RequireAccount(id);
        var trimmedEmail = email.Trim();
        var validation = AccountInputValidation.ValidateEmail(trimmedEmail);
        if (validation is not null) throw new AccountRepositoryException(validation);
        if (ContainsEmail(trimmedEmail, id)) throw new DuplicateAccountException();
        _warningMessage = string.Empty;

        string? createdPicture = null;
        var targetPicture = removePicture ? null : original.AvatarPath;
        try
        {
            if (sourcePicture is not null)
                targetPicture = createdPicture = await Task.Run(() => Avatars.CreateManagedCopy(id, sourcePicture));
            var updated = original with
            {
                Email = trimmedEmail,
                DisplayName = AccountInputValidation.NormalizeOptional(displayName),
                Notes = AccountInputValidation.NormalizeOptional(notes),
                AvatarPath = targetPicture
            };
            await Task.Run(() => _repository.Update(updated));
            if (!string.Equals(original.AvatarPath, targetPicture, StringComparison.OrdinalIgnoreCase))
                await CleanupPictureAsync(id, original.AvatarPath);
            var index = _accounts.ToList().FindIndex(account => account.Id == id);
            // Ordinary edits never change an independently assigned browser profile.
            updated = updated with { BrowserType = _accounts[index].BrowserType, BrowserProfileDirectory = _accounts[index].BrowserProfileDirectory };
            _accounts[index] = updated;
        }
        catch (AccountRepositoryException)
        {
            if (createdPicture is not null) await CleanupPictureAsync(id, createdPicture);
            NotifyState();
            throw;
        }
    }

    public async Task RemoveAsync(Guid id)
    {
        var original = RequireAccount(id);
        var blocked = DeletionBlockReason(id);
        if (blocked is not null) throw new AccountRepositoryException(blocked);
        _warningMessage = string.Empty;
        await Task.Run(() => _repository.Delete(id));
        await CleanupPictureAsync(id, original.AvatarPath);
        _accounts.Remove(original);
    }

    public string? DeletionBlockReason(Guid id)
    {
        if (!Socials.IsLoaded || Socials.IsLoading || Socials.IsWriting || Socials.HasError)
            return "Linked social profiles could not be checked. Reload Social Profiles and try again.";
        if (Socials.HasLinkedProfiles(id))
            return "This Google account has linked social profiles. Remove or reassign those profiles before deleting the account.";
        if (!AiServices.IsLoaded || AiServices.IsLoading || AiServices.IsWriting || AiServices.HasError)
            return "Linked AI services could not be checked. Reload AI Credits Monitor and try again.";
        return AiServices.HasLinkedServices(id)
            ? "This Google account has linked AI services. Unlink those services before deleting the account." : null;
    }

    public async Task AssignBrowserAsync(Guid id, string? browserType, string? profileDirectory)
    {
        _ = RequireAccount(id);
        if (browserType is not null || profileDirectory is not null)
        {
            var resolved = await Task.Run(() => Browsers.Detection.Resolve(browserType, profileDirectory));
            if (resolved is null) throw new BrowserProfileException("The selected browser profile is no longer available. Refresh detection and choose an existing profile.");
            browserType = resolved.BrowserType.ToString();
            profileDirectory = resolved.ProfileDirectory;
        }
        await Task.Run(() => _repository.SetBrowserProfile(id, browserType, profileDirectory));
        var current = RequireAccount(id);
        var index = _accounts.IndexOf(current);
        _accounts[index] = current with { BrowserType = browserType, BrowserProfileDirectory = profileDirectory };
        await Browsers.RefreshAsync();
    }

    private GoogleAccount RequireAccount(Guid id)
    {
        if (!CanAddAccount) throw new AccountRepositoryException("Accounts are not ready yet. Try loading them again.");
        return Accounts.FirstOrDefault(account => account.Id == id)
            ?? throw new AccountRepositoryException("This local account is no longer available. Reload the account list and try again.");
    }

    private async Task CleanupPictureAsync(Guid id, string? path)
    {
        if (path is null) return;
        try { await Task.Run(() => Avatars.DeleteManagedCopy(id, path)); }
        catch (AccountRepositoryException)
        {
            _warningMessage = "A local profile picture could not be removed. Check access to the Avatars folder.";
        }
    }

    private void NotifyState()
    {
        foreach (var property in new[] { nameof(AccountCount), nameof(HasAccounts), nameof(IsLoading),
                     nameof(HasError), nameof(ErrorMessage), nameof(IsEmpty), nameof(CanAddAccount), nameof(WarningMessage), nameof(HasWarning) })
            OnPropertyChanged(property);
        ReloadCommand.NotifyCanExecuteChanged();
    }
}
