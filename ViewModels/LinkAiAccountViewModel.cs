using System.Collections.ObjectModel;
using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class LinkAiAccountViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private AiServiceDefinition? _selectedService;
    private GoogleAccount? _selectedAccount;
    private string _displayLabel = string.Empty;
    private bool _hasEdited;
    private bool _isSaving;
    private string _saveError = string.Empty;

    public LinkAiAccountViewModel(AccountStore store, Guid? preselectedAccountId = null)
    {
        _store = store;
        _selectedAccount = preselectedAccountId is { } id ? Accounts.FirstOrDefault(account => account.Id == id)
            : Accounts.Count == 1 ? Accounts[0] : null;
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanEdit && _store.AiServices.CanLinkAccount && InputError() is null);
        store.PropertyChanged += StateChanged;
        store.AiServices.PropertyChanged += StateChanged;
        store.AiCredits.PropertyChanged += StateChanged;
        store.Downloads.PropertyChanged += StateChanged;
        store.Browsers.PropertyChanged += StateChanged;
    }

    public event EventHandler? Saved;
    public IReadOnlyList<AiServiceDefinition> Services => AiServiceDefinitions.All;
    public ReadOnlyObservableCollection<GoogleAccount> Accounts => _store.Accounts;
    public AiServiceDefinition? SelectedService { get => _selectedService; set { if (SetProperty(ref _selectedService, value)) Edited(); } }
    public GoogleAccount? SelectedAccount
    {
        get => _selectedAccount;
        set { if (SetProperty(ref _selectedAccount, value)) { Edited(); NotifyBrowser(); } }
    }
    public string DisplayLabel { get => _displayLabel; set { if (SetProperty(ref _displayLabel, value)) Edited(); } }
    private GoogleAccount? CurrentSelectedAccount => Accounts.FirstOrDefault(account => account.Id == SelectedAccount?.Id);
    public string BrowserCaption => AiServiceAccountRowViewModel.FormatBrowserCaption(_store, CurrentSelectedAccount);
    public bool HasBrowserWarning => CurrentSelectedAccount is { } account && _store.Browsers.Find(account) is null;
    public string BrowserWarning => CurrentSelectedAccount is not { } account ? string.Empty
        : account.BrowserType is null || account.BrowserProfileDirectory is null
            ? "You can link this service now. Assign a browser profile in Account Details before launching it."
            : "The assigned browser profile is unavailable. Choose an available profile in Account Details before launching.";
    public bool IsSaving => _isSaving;
    public bool CanEdit => !IsSaving;
    public bool CanClose => !IsSaving;
    public string SaveButtonText => IsSaving ? "Linking…" : "Link Account";
    public string ValidationMessage => _saveError.Length > 0 ? _saveError : _hasEdited ? InputError() ?? string.Empty : string.Empty;
    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public AsyncRelayCommand SaveCommand { get; }

    private string? InputError()
    {
        if (AiServiceDefinitions.Find(SelectedService?.ServiceType) is null) return "Choose Dola AI or Google Flow.";
        if (CurrentSelectedAccount is null) return "Choose an existing Google account.";
        return _store.AiServices.ContainsDuplicate(CurrentSelectedAccount.Id, SelectedService!.ServiceType)
            ? "This AI service is already linked to the selected Google account." : null;
    }
    private async Task SaveAsync()
    {
        _isSaving = true;
        _saveError = string.Empty;
        NotifySaving();
        var saved = false;
        try
        {
            await _store.AiServices.LinkAsync(CurrentSelectedAccount!.Id, SelectedService!.ServiceType, DisplayLabel);
            saved = true;
        }
        catch (AccountRepositoryException exception) { _saveError = exception.Message; }
        finally { _isSaving = false; NotifySaving(); NotifyValidation(); }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }
    private void Edited() { _hasEdited = true; _saveError = string.Empty; NotifyValidation(); }
    private void NotifyBrowser()
    {
        OnPropertyChanged(nameof(BrowserCaption)); OnPropertyChanged(nameof(HasBrowserWarning)); OnPropertyChanged(nameof(BrowserWarning));
    }
    private void StateChanged(object? sender, PropertyChangedEventArgs e) { NotifyBrowser(); NotifyValidation(); }
    private void NotifyValidation()
    {
        OnPropertyChanged(nameof(ValidationMessage)); OnPropertyChanged(nameof(HasValidationMessage)); SaveCommand.NotifyCanExecuteChanged();
    }
    private void NotifySaving()
    {
        foreach (var name in new[] { nameof(IsSaving), nameof(CanEdit), nameof(CanClose), nameof(SaveButtonText) }) OnPropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.PropertyChanged -= StateChanged;
        _store.AiServices.PropertyChanged -= StateChanged;
        _store.AiCredits.PropertyChanged -= StateChanged;
        _store.Downloads.PropertyChanged -= StateChanged;
        _store.Browsers.PropertyChanged -= StateChanged;
    }
}
