using System.Collections.ObjectModel;
using System.IO;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

/// <summary>Shared, local social-profile records. No platform connections or network requests.</summary>
public sealed class SocialProfileStore : ObservableObject
{
    private readonly ISocialProfileRepository _repository;
    private readonly AccountStore _accounts;
    private readonly ObservableCollection<SocialProfile> _profiles = [];
    private bool _isLoading;
    private bool _isLoaded;
    private bool _isWriting;
    private string _errorMessage = string.Empty;
    private string _warningMessage = string.Empty;

    public SocialProfileStore(ISocialProfileRepository repository, AccountStore accounts, AvatarService? avatars = null)
    {
        _repository = repository;
        _accounts = accounts;
        Avatars = avatars ?? new AvatarService(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GoogleAccountManager", "SocialAvatars"));
        Profiles = new ReadOnlyObservableCollection<SocialProfile>(_profiles);
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsLoading && !IsWriting);
        _profiles.CollectionChanged += (_, _) => NotifyState();
        accounts.PropertyChanged += (_, _) => NotifyState();
    }

    public ReadOnlyObservableCollection<SocialProfile> Profiles { get; }
    public AsyncRelayCommand ReloadCommand { get; }
    public AvatarService Avatars { get; }
    public int Count => Profiles.Count;
    public bool HasProfiles => Count > 0;
    public bool IsLoaded => _isLoaded;
    public bool IsLoading => _isLoading;
    public bool IsWriting => _isWriting;
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public string WarningMessage => _warningMessage;
    public bool HasWarning => WarningMessage.Length > 0;
    public bool IsEmpty => IsLoaded && !IsLoading && !HasError && !HasProfiles;
    public bool CanAddProfile => IsLoaded && !IsLoading && !IsWriting && !HasError && _accounts.CanAddAccount && _accounts.HasAccounts;

    public async Task LoadAsync()
    {
        if (IsLoading || IsWriting) return;
        _isLoading = true;
        _errorMessage = string.Empty;
        NotifyState();
        try
        {
            var loaded = await Task.Run(_repository.Load);
            _profiles.Clear();
            foreach (var profile in loaded) _profiles.Add(profile);
            _isLoaded = true;
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isLoading = false; NotifyState(); }
    }

    public bool HasLinkedProfiles(Guid accountId) => Profiles.Any(profile => profile.GoogleAccountId == accountId);
    public SocialProfile? Find(Guid id) => Profiles.FirstOrDefault(profile => profile.Id == id);
    public bool ContainsDuplicate(Guid accountId, string platform, string url, Guid? excludedId = null) => Profiles.Any(profile =>
        profile.Id != excludedId && profile.GoogleAccountId == accountId && profile.Platform == SocialProfileInputValidation.NormalizePlatform(platform)
        && string.Equals(profile.ProfileUrl, url.Trim(), StringComparison.Ordinal));

    public async Task AddAsync(Guid accountId, string platform, string profileName, string url, string? username, string? notes)
    {
        if (!CanAddProfile) throw new AccountRepositoryException("Social profiles are not ready yet. Reload the profile list and try again.");
        if (!_accounts.Accounts.Any(account => account.Id == accountId)) throw new AccountRepositoryException("Choose an existing Google account.");
        var normalizedPlatform = SocialProfileInputValidation.NormalizePlatform(platform)
            ?? throw new AccountRepositoryException("Choose a supported platform.");
        var name = profileName.Trim();
        if (name.Length == 0) throw new AccountRepositoryException("Enter a profile name.");
        var urlError = SocialProfileInputValidation.ValidateUrl(url);
        if (urlError is not null) throw new AccountRepositoryException(urlError);
        var trimmedUrl = url.Trim();
        if (ContainsDuplicate(accountId, normalizedPlatform, trimmedUrl)) throw new DuplicateSocialProfileException();
        var profile = new SocialProfile(Guid.NewGuid(), accountId, normalizedPlatform, name,
            AccountInputValidation.NormalizeOptional(username), trimmedUrl, AccountInputValidation.NormalizeOptional(notes), DateTime.UtcNow);
        BeginWrite();
        try
        {
            await Task.Run(() => _repository.Add(profile));
            _profiles.Insert(0, profile);
        }
        finally { EndWrite(); }
    }

    public async Task UpdateAsync(Guid id, string platform, string profileName, string url,
        string? username, string? notes, string? sourcePicture = null, bool removePicture = false)
    {
        var original = RequireProfile(id);
        var normalizedPlatform = SocialProfileInputValidation.NormalizePlatform(platform)
            ?? throw new AccountRepositoryException("Choose a supported platform.");
        var name = profileName.Trim();
        if (name.Length == 0) throw new AccountRepositoryException("Enter a profile name.");
        var urlError = SocialProfileInputValidation.ValidateUrl(url);
        if (urlError is not null) throw new AccountRepositoryException(urlError);
        var trimmedUrl = url.Trim();
        if (ContainsDuplicate(original.GoogleAccountId, normalizedPlatform, trimmedUrl, id)) throw new DuplicateSocialProfileException();
        BeginWrite();
        string? createdPicture = null;
        try
        {
            var targetPicture = removePicture ? null : original.AvatarPath;
            if (sourcePicture is not null)
                targetPicture = createdPicture = await Task.Run(() => Avatars.CreateManagedCopy(id, sourcePicture));
            var updated = original with
            {
                Platform = normalizedPlatform, ProfileName = name, ProfileUrl = trimmedUrl,
                Username = AccountInputValidation.NormalizeOptional(username),
                Notes = AccountInputValidation.NormalizeOptional(notes), AvatarPath = targetPicture
            };
            await Task.Run(() => _repository.Update(updated));
            _profiles[_profiles.IndexOf(original)] = updated;
            if (!string.Equals(original.AvatarPath, targetPicture, StringComparison.OrdinalIgnoreCase))
                await CleanupPictureAsync(id, original.AvatarPath);
        }
        catch (AccountRepositoryException)
        {
            if (createdPicture is not null) await CleanupPictureAsync(id, createdPicture);
            throw;
        }
        finally { EndWrite(); }
    }

    public async Task RemoveAsync(Guid id)
    {
        var original = RequireProfile(id);
        BeginWrite();
        try
        {
            await Task.Run(() => _repository.Delete(id));
            _profiles.Remove(original);
            await CleanupPictureAsync(id, original.AvatarPath);
        }
        finally { EndWrite(); }
    }

    public async Task ReassignAsync(Guid id, Guid destinationAccountId)
    {
        var original = RequireProfile(id);
        if (!_accounts.Accounts.Any(account => account.Id == destinationAccountId))
            throw new AccountRepositoryException("Choose an existing Google account.");
        if (original.GoogleAccountId == destinationAccountId)
            throw new AccountRepositoryException("Choose a different Google account.");
        if (ContainsDuplicate(destinationAccountId, original.Platform, original.ProfileUrl, id))
            throw new DuplicateSocialProfileException();
        BeginWrite();
        try
        {
            await Task.Run(() => _repository.Reassign(id, destinationAccountId));
            _profiles[_profiles.IndexOf(original)] = original with { GoogleAccountId = destinationAccountId };
        }
        finally { EndWrite(); }
    }

    private SocialProfile RequireProfile(Guid id)
    {
        if (!CanAddProfile) throw new AccountRepositoryException("Social profiles are not ready yet. Reload the profile list and try again.");
        return Find(id) ?? throw new AccountRepositoryException("This local social profile is no longer available. Reload the profile list and try again.");
    }

    private void BeginWrite()
    {
        if (!CanAddProfile) throw new AccountRepositoryException("Another profile change is in progress. Try again when it finishes.");
        _isWriting = true;
        _warningMessage = string.Empty;
        NotifyState();
    }

    private void EndWrite() { _isWriting = false; NotifyState(); }

    private async Task CleanupPictureAsync(Guid id, string? path)
    {
        if (path is null) return;
        try { await Task.Run(() => Avatars.DeleteManagedCopy(id, path)); }
        catch (AccountRepositoryException)
        {
            _warningMessage = "A previous social profile picture could not be removed. The saved record is up to date; check access to the SocialAvatars folder.";
        }
    }

    private void NotifyState()
    {
        foreach (var name in new[] { nameof(Count), nameof(HasProfiles), nameof(IsLoaded), nameof(IsLoading), nameof(IsWriting), nameof(ErrorMessage), nameof(HasError), nameof(WarningMessage), nameof(HasWarning), nameof(IsEmpty), nameof(CanAddProfile) })
            OnPropertyChanged(name);
        ReloadCommand.NotifyCanExecuteChanged();
    }
}
