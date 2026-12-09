using System.Collections.ObjectModel;
using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class ReassignSocialProfileViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _profileId;
    private readonly IAccountDialogService _dialogs;
    private GoogleAccount? _selectedAccount;
    private bool _isSaving;
    private bool _hasEdited;
    private string _saveError = string.Empty;

    public ReassignSocialProfileViewModel(AccountStore store, SocialProfile profile, IAccountDialogService dialogs)
    {
        _store = store;
        _profileId = profile.Id;
        _dialogs = dialogs;
        _selectedAccount = Accounts.FirstOrDefault(account => account.Id == profile.GoogleAccountId);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanEdit && _store.Socials.CanAddProfile && InputError() is null);
        store.PropertyChanged += StateChanged;
        store.Socials.PropertyChanged += StateChanged;
    }

    public event EventHandler? Saved;
    public ReadOnlyObservableCollection<GoogleAccount> Accounts => _store.Accounts;
    public string CurrentAccountLabel => _store.Accounts.FirstOrDefault(account => account.Id == _store.Socials.Find(_profileId)?.GoogleAccountId)
        is { } account ? $"{account.DisplayLabel} · {account.Email}" : "Account unavailable";
    public GoogleAccount? SelectedAccount
    {
        get => _selectedAccount;
        set { if (SetProperty(ref _selectedAccount, value)) { _hasEdited = true; _saveError = string.Empty; NotifyValidation(); } }
    }
    public bool IsSaving => _isSaving;
    public bool CanEdit => !IsSaving;
    public bool CanClose => !IsSaving;
    public string SaveButtonText => IsSaving ? "Saving…" : "Change Account";
    public string ValidationMessage => _saveError.Length > 0 ? _saveError : _hasEdited ? InputError() ?? string.Empty : string.Empty;
    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public AsyncRelayCommand SaveCommand { get; }

    private string? InputError()
    {
        var profile = _store.Socials.Find(_profileId);
        if (profile is null) return "This local social profile is no longer available.";
        if (SelectedAccount is null || !Accounts.Any(account => account.Id == SelectedAccount.Id)) return "Choose a Google account.";
        if (SelectedAccount.Id == profile.GoogleAccountId) return "Choose a different Google account.";
        return _store.Socials.ContainsDuplicate(SelectedAccount.Id, profile.Platform, profile.ProfileUrl, _profileId)
            ? "The destination account already contains this platform and profile URL." : null;
    }

    private async Task SaveAsync()
    {
        var profile = _store.Socials.Find(_profileId)!;
        var destination = Accounts.First(account => account.Id == SelectedAccount!.Id);
        _isSaving = true;
        _saveError = string.Empty;
        NotifySaving();
        var saved = false;
        try
        {
            if (_dialogs.ConfirmReassignSocialProfile(profile, destination))
            {
                await _store.Socials.ReassignAsync(_profileId, destination.Id);
                saved = true;
            }
        }
        catch (AccountRepositoryException exception) { _saveError = exception.Message; }
        finally { _isSaving = false; NotifySaving(); NotifyValidation(); }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }

    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CurrentAccountLabel));
        NotifyValidation();
    }
    private void NotifyValidation()
    {
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(HasValidationMessage));
        SaveCommand.NotifyCanExecuteChanged();
    }
    private void NotifySaving()
    {
        foreach (var name in new[] { nameof(IsSaving), nameof(CanEdit), nameof(CanClose), nameof(SaveButtonText) }) OnPropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.PropertyChanged -= StateChanged;
        _store.Socials.PropertyChanged -= StateChanged;
    }
}
