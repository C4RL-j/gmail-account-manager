using System.Collections.ObjectModel;
using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class SocialProfileGroupViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _accountId;
    public SocialProfileGroupViewModel(AccountStore store, Guid accountId, IEnumerable<SocialProfile> profiles, IAccountDialogService? dialogs = null)
    {
        _store = store;
        _accountId = accountId;
        foreach (var profile in profiles) Profiles.Add(new SocialProfileRowViewModel(store, profile, dialogs));
        store.PropertyChanged += ParentChanged;
        store.Browsers.PropertyChanged += ParentChanged;
    }
    private GoogleAccount? Account => _store.Accounts.FirstOrDefault(account => account.Id == _accountId);
    public string AccountDisplayName => Account?.DisplayLabel ?? "Account unavailable";
    public string AccountEmail => Account?.Email ?? string.Empty;
    public string? AvatarPath => Account?.AvatarPath;
    public string Initials => Account?.Initials ?? "?";
    public string BrowserCaption => Account is not { } account || (account.BrowserType is null && account.BrowserProfileDirectory is null)
        ? "No browser profile assigned"
        : _store.Browsers.Find(account) is { } profile ? $"{profile.BrowserName} • {profile.DisplayName} ({profile.ProfileDirectory})"
        : $"{account.BrowserType} • {account.BrowserProfileDirectory} — Profile unavailable";
    public ObservableCollection<SocialProfileRowViewModel> Profiles { get; } = [];
    private void ParentChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(AccountDisplayName), nameof(AccountEmail), nameof(AvatarPath), nameof(Initials), nameof(BrowserCaption) }) OnPropertyChanged(name);
    }
    public void Dispose()
    {
        _store.PropertyChanged -= ParentChanged;
        _store.Browsers.PropertyChanged -= ParentChanged;
        foreach (var profile in Profiles) profile.Dispose();
    }
}
