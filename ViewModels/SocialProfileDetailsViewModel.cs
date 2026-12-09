using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class SocialProfileDetailsViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly SocialProfile _original;
    private readonly IAccountDialogService _dialogs;
    private readonly SocialProfileRowViewModel _row;
    private bool _isBusy;
    private string _errorMessage = string.Empty;

    public SocialProfileDetailsViewModel(AccountStore store, SocialProfile profile, IAccountDialogService dialogs)
    {
        _store = store;
        _original = profile;
        _dialogs = dialogs;
        _row = new SocialProfileRowViewModel(store, profile);
        OpenCommand = new AsyncRelayCommand(OpenAsync, CanAct);
        EditCommand = new RelayCommand(() => ShowEditor(() => dialogs.ShowEditSocialProfileDialog(profile.Id)), CanAct);
        ReassignCommand = new RelayCommand(() => ShowEditor(() => dialogs.ShowReassignSocialProfileDialog(profile.Id)), CanAct);
        RemoveCommand = new AsyncRelayCommand(RemoveAsync, CanAct);
        store.PropertyChanged += StateChanged;
        store.Socials.PropertyChanged += StateChanged;
        store.Browsers.PropertyChanged += StateChanged;
        _row.PropertyChanged += RowChanged;
    }

    public event EventHandler? CloseRequested;
    private SocialProfile Profile => _store.Socials.Find(_original.Id) ?? _original;
    private GoogleAccount? Account => _store.Accounts.FirstOrDefault(account => account.Id == Profile.GoogleAccountId);
    public string ProfileName => Profile.ProfileName;
    public string Platform => Profile.Platform;
    public string? Username => Profile.Username;
    public bool HasUsername => !string.IsNullOrEmpty(Username);
    public string ProfileUrl => Profile.ProfileUrl;
    public string AccountDisplayName => Account?.DisplayLabel ?? "Account unavailable";
    public string AccountEmail => Account?.Email ?? "Account unavailable";
    public string BrowserCaption => Account is not { } account || (account.BrowserType is null && account.BrowserProfileDirectory is null)
        ? "No browser profile assigned"
        : _store.Browsers.Find(account) is { } browser ? $"{browser.BrowserName} · {browser.DisplayName} ({browser.ProfileDirectory})"
        : $"{account.BrowserType} · {account.BrowserProfileDirectory} — Profile unavailable";
    public string NotesDisplay => Profile.Notes ?? "No notes added.";
    public string DateAdded => Profile.CreatedAtUtc.ToLocalTime().ToString("MMMM d, yyyy");
    public string? AvatarPath => Profile.AvatarPath;
    public string IconKey => SocialProfilePresentation.IconKey(Platform);
    public string ErrorMessage => _errorMessage.Length > 0 ? _errorMessage : _row.ErrorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public string WarningMessage => _store.Socials.WarningMessage;
    public bool HasWarning => _store.Socials.HasWarning;
    public bool IsBusy => _isBusy;
    public bool CanClose => !IsBusy;
    public AsyncRelayCommand OpenCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand ReassignCommand { get; }
    public AsyncRelayCommand RemoveCommand { get; }

    private bool CanAct() => !IsBusy && _store.Socials.CanAddProfile && _store.Socials.Find(_original.Id) is not null;

    private void ShowEditor(Action openDialog)
    {
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyBusy();
        try { openDialog(); }
        finally { _isBusy = false; NotifyBusy(); }
    }

    private async Task OpenAsync()
    {
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyBusy();
        try { await _row.OpenCommand.ExecuteAsync(); }
        finally { _isBusy = false; NotifyBusy(); }
    }

    private async Task RemoveAsync()
    {
        var profile = _store.Socials.Find(_original.Id);
        if (profile is null) return;
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyBusy();
        var removed = false;
        try
        {
            if (_dialogs.ConfirmRemoveSocialProfile(profile))
            {
                await _store.Socials.RemoveAsync(profile.Id);
                removed = true;
            }
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isBusy = false; NotifyBusy(); }
        if (removed) CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SocialProfileRowViewModel.ErrorMessage) or nameof(SocialProfileRowViewModel.HasError))
        {
            OnPropertyChanged(nameof(ErrorMessage));
            OnPropertyChanged(nameof(HasError));
        }
    }

    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(ProfileName), nameof(Platform), nameof(Username), nameof(HasUsername), nameof(ProfileUrl), nameof(AccountDisplayName), nameof(AccountEmail), nameof(BrowserCaption), nameof(NotesDisplay), nameof(DateAdded), nameof(AvatarPath), nameof(IconKey), nameof(WarningMessage), nameof(HasWarning) }) OnPropertyChanged(name);
        NotifyBusy();
        if (!IsBusy && _store.Socials.IsLoaded && !_store.Socials.IsLoading && !_store.Socials.IsWriting
            && !_store.Socials.HasError && _store.Socials.Find(_original.Id) is null)
            CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyBusy()
    {
        foreach (var name in new[] { nameof(IsBusy), nameof(CanClose), nameof(ErrorMessage), nameof(HasError) }) OnPropertyChanged(name);
        OpenCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        ReassignCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.PropertyChanged -= StateChanged;
        _store.Socials.PropertyChanged -= StateChanged;
        _store.Browsers.PropertyChanged -= StateChanged;
        _row.PropertyChanged -= RowChanged;
        _row.Dispose();
    }
}
