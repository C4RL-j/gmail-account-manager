using System.Collections.ObjectModel;
using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class AddSocialProfileViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private GoogleAccount? _selectedAccount;
    private string? _selectedPlatform;
    private string _profileName = string.Empty;
    private string _profileUrl = string.Empty;
    private string _username = string.Empty;
    private string _notes = string.Empty;
    private string _saveError = string.Empty;
    private bool _isSaving;
    private bool _hasEdited;

    public AddSocialProfileViewModel(AccountStore store, Guid? preselectedAccountId = null)
    {
        _store = store;
        _selectedAccount = preselectedAccountId is { } id ? Accounts.FirstOrDefault(account => account.Id == id)
            : Accounts.Count == 1 ? Accounts[0] : null;
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !_isSaving && _store.Socials.CanAddProfile && InputError() is null);
        _store.Socials.PropertyChanged += StateChanged;
        _store.PropertyChanged += StateChanged;
    }

    public event EventHandler? Saved;
    public ReadOnlyObservableCollection<GoogleAccount> Accounts => _store.Accounts;
    public IReadOnlyList<string> Platforms => SocialProfileInputValidation.Platforms;
    public GoogleAccount? SelectedAccount { get => _selectedAccount; set { if (SetProperty(ref _selectedAccount, value)) Edited(); } }
    public string? SelectedPlatform { get => _selectedPlatform; set { if (SetProperty(ref _selectedPlatform, value)) Edited(); } }
    public string ProfileName { get => _profileName; set { if (SetProperty(ref _profileName, value)) Edited(); } }
    public string ProfileUrl { get => _profileUrl; set { if (SetProperty(ref _profileUrl, value)) Edited(); } }
    public string Username { get => _username; set { if (SetProperty(ref _username, value)) Edited(); } }
    public string Notes { get => _notes; set { if (SetProperty(ref _notes, value)) Edited(); } }
    public bool IsSaving => _isSaving;
    public bool CanEdit => !IsSaving;
    public bool CanClose => !IsSaving;
    public string SaveButtonText => IsSaving ? "Saving…" : "Save";
    public string ValidationMessage => _saveError.Length > 0 ? _saveError : _hasEdited ? InputError() ?? string.Empty : string.Empty;
    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public AsyncRelayCommand SaveCommand { get; }

    private string? InputError()
    {
        if (SelectedAccount is null || !Accounts.Any(account => account.Id == SelectedAccount.Id)) return "Choose a Google account.";
        if (SocialProfileInputValidation.NormalizePlatform(SelectedPlatform) is null) return "Choose a platform.";
        if (string.IsNullOrWhiteSpace(ProfileName)) return "Enter a profile name.";
        var urlError = SocialProfileInputValidation.ValidateUrl(ProfileUrl);
        if (urlError is not null) return urlError;
        return _store.Socials.ContainsDuplicate(SelectedAccount.Id, SelectedPlatform!, ProfileUrl)
            ? "This platform and profile URL are already linked to the selected Google account." : null;
    }
    private void Edited() { _hasEdited = true; _saveError = string.Empty; NotifyValidation(); }
    private void StateChanged(object? sender, PropertyChangedEventArgs e) => NotifyValidation();
    private void NotifyValidation()
    {
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(HasValidationMessage));
        SaveCommand.NotifyCanExecuteChanged();
    }
    private async Task SaveAsync()
    {
        _isSaving = true;
        NotifySaving();
        var saved = false;
        try { await _store.Socials.AddAsync(SelectedAccount!.Id, SelectedPlatform!, ProfileName, ProfileUrl, Username, Notes); saved = true; }
        catch (AccountRepositoryException exception) { _saveError = exception.Message; NotifyValidation(); }
        finally { _isSaving = false; NotifySaving(); }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }
    private void NotifySaving()
    {
        foreach (var name in new[] { nameof(IsSaving), nameof(CanEdit), nameof(CanClose), nameof(SaveButtonText) }) OnPropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.Socials.PropertyChanged -= StateChanged;
        _store.PropertyChanged -= StateChanged;
    }
}
