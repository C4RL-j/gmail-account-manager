using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class SocialProfileRowViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _profileId;
    private bool _isOpening;
    private string _errorMessage = string.Empty;

    public SocialProfileRowViewModel(AccountStore store, SocialProfile profile, IAccountDialogService? dialogs = null)
    {
        _store = store;
        _profileId = profile.Id;
        OpenCommand = new AsyncRelayCommand(OpenAsync, () => !_isOpening && Profile is not null && !_store.Socials.IsWriting);
        DetailsCommand = new RelayCommand(() => dialogs?.ShowSocialProfileDetails(Id), () => dialogs is not null && Profile is not null && !_isOpening && !_store.Socials.IsWriting);
        _store.PropertyChanged += AccountChanged;
        _store.Socials.PropertyChanged += ProfileChanged;
    }
    private SocialProfile? Profile => _store.Socials.Find(_profileId);
    public Guid Id => _profileId;
    public string ProfileName => Profile?.ProfileName ?? "Profile unavailable";
    public string Platform => Profile?.Platform ?? "Other";
    public string? Username => Profile?.Username;
    public bool HasUsername => !string.IsNullOrEmpty(Username);
    public string ProfileUrl => Profile?.ProfileUrl ?? string.Empty;
    public string? AvatarPath => Profile?.AvatarPath;
    public string AccountEmail => _store.Accounts.FirstOrDefault(account => account.Id == Profile?.GoogleAccountId)?.Email ?? "Account unavailable";
    public string IconKey => SocialProfilePresentation.IconKey(Platform);
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public AsyncRelayCommand OpenCommand { get; }
    public RelayCommand DetailsCommand { get; }

    private async Task OpenAsync()
    {
        _errorMessage = string.Empty;
        var profile = Profile;
        if (profile is null) { _errorMessage = "This local social profile is no longer available. Reload your profile records."; NotifyError(); return; }
        var parent = _store.Accounts.FirstOrDefault(account => account.Id == profile.GoogleAccountId);
        if (parent is null) { _errorMessage = "This Google account is no longer available. Reload your account records."; NotifyError(); return; }
        if (parent.BrowserType is null || parent.BrowserProfileDirectory is null)
        {
            _errorMessage = "Assign a browser profile to this Google account in Account Details before opening this social profile.";
            NotifyError();
            return;
        }
        _isOpening = true;
        OpenCommand.NotifyCanExecuteChanged();
        DetailsCommand.NotifyCanExecuteChanged();
        NotifyError();
        try { await Task.Run(() => _store.Browsers.Launcher.Launch(parent.BrowserType, parent.BrowserProfileDirectory, profile.ProfileUrl)); }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isOpening = false; await _store.Browsers.RefreshAsync(); OpenCommand.NotifyCanExecuteChanged(); DetailsCommand.NotifyCanExecuteChanged(); NotifyError(); }
    }
    private void NotifyError() { OnPropertyChanged(nameof(ErrorMessage)); OnPropertyChanged(nameof(HasError)); }
    private void AccountChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(AccountEmail));
    private void ProfileChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(ProfileName), nameof(Platform), nameof(Username), nameof(HasUsername), nameof(ProfileUrl), nameof(AvatarPath), nameof(AccountEmail), nameof(IconKey) }) OnPropertyChanged(name);
        // Previous launch errors refer to the old assignment or URL.
        if (e.PropertyName == nameof(SocialProfileStore.Count)) { _errorMessage = string.Empty; NotifyError(); }
        OpenCommand.NotifyCanExecuteChanged();
        DetailsCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.PropertyChanged -= AccountChanged;
        _store.Socials.PropertyChanged -= ProfileChanged;
    }
}
