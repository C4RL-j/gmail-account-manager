using System.Collections.ObjectModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed record BrowserOption(BrowserKind Kind, string Name)
{
    public override string ToString() => Name;
}

public sealed class BrowserProfileSelectionViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _accountId;
    private BrowserOption _selectedBrowser;
    private BrowserProfileInfo? _selectedProfile;
    private bool _isBusy;
    private bool _clearRequested;
    private string _errorMessage = string.Empty;
    private string? _preferredDirectory;

    public BrowserProfileSelectionViewModel(AccountStore store, Guid accountId)
    {
        _store = store;
        _accountId = accountId;
        BrowserOptions = Array.AsReadOnly(Enum.GetValues<BrowserKind>()
            .Select(kind => new BrowserOption(kind, BrowserCatalog.BrowserName(kind.ToString()))).ToArray());
        var current = Account;
        _selectedBrowser = BrowserOptions.FirstOrDefault(option => string.Equals(option.Kind.ToString(), current?.BrowserType, StringComparison.OrdinalIgnoreCase))
                           ?? BrowserOptions.FirstOrDefault(option => store.Browsers.Profiles.Any(profile => profile.BrowserType == option.Kind)) ?? BrowserOptions[0];
        _preferredDirectory = string.Equals(current?.BrowserType, _selectedBrowser.Kind.ToString(), StringComparison.OrdinalIgnoreCase)
            ? current?.BrowserProfileDirectory : null;
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy && (_clearRequested || SelectedProfile is not null));
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
        RemoveAssignmentCommand = new RelayCommand(RemoveAssignment, () => CanRemoveAssignment);
        PopulateProfiles();
    }

    private GoogleAccount? Account => _store.Accounts.FirstOrDefault(account => account.Id == _accountId);
    public event EventHandler? Saved;
    public IReadOnlyList<BrowserOption> BrowserOptions { get; }
    public ObservableCollection<BrowserProfileInfo> Profiles { get; } = [];
    public BrowserOption SelectedBrowser
    {
        get => _selectedBrowser;
        set
        {
            if (value is not null && SetProperty(ref _selectedBrowser, value))
            {
                _clearRequested = false;
                _preferredDirectory = string.Equals(Account?.BrowserType, value.Kind.ToString(), StringComparison.OrdinalIgnoreCase) ? Account?.BrowserProfileDirectory : null;
                PopulateProfiles();
            }
        }
    }
    public BrowserProfileInfo? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (SetProperty(ref _selectedProfile, value))
            {
                if (value is not null) _clearRequested = false;
                NotifyState();
            }
        }
    }
    public bool IsBusy => _isBusy;
    public bool CanEdit => !IsBusy;
    public bool CanClose => !IsBusy;
    public bool HasProfiles => Profiles.Count > 0;
    public bool HasNoProfiles => !HasProfiles && !IsBusy;
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public bool CanRemoveAssignment => !IsBusy && !_clearRequested && Account is { } account && (account.BrowserType is not null || account.BrowserProfileDirectory is not null);
    public string StatusMessage => _clearRequested ? "The assignment will be removed when you save."
        : SelectedProfile is not null ? $"Selected folder: {SelectedProfile.ProfileDirectory}"
        : Account is { BrowserType: not null } ? "Choose an existing profile, or remove the current assignment." : "Select a profile to assign to this local account.";
    public bool HasStatus => StatusMessage.Length > 0;
    public string SaveButtonText => IsBusy ? "Please wait…" : "Save";
    public AsyncRelayCommand SaveCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public RelayCommand RemoveAssignmentCommand { get; }
    public Task InitializeAsync() => RefreshAsync();

    private void PopulateProfiles()
    {
        _selectedProfile = null;
        Profiles.Clear();
        foreach (var profile in _store.Browsers.Profiles.Where(profile => profile.BrowserType == SelectedBrowser.Kind)) Profiles.Add(profile);
        _selectedProfile = Profiles.FirstOrDefault(profile => string.Equals(profile.ProfileDirectory, _preferredDirectory, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(SelectedProfile));
        NotifyState();
    }

    private async Task RefreshAsync()
    {
        if (IsBusy) return;
        _preferredDirectory = SelectedProfile?.ProfileDirectory ?? _preferredDirectory;
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyState();
        try
        {
            await _store.Browsers.RefreshAsync();
            _errorMessage = _store.Browsers.ErrorMessage;
            PopulateProfiles();
            if (_clearRequested) { _selectedProfile = null; OnPropertyChanged(nameof(SelectedProfile)); }
        }
        finally { _isBusy = false; NotifyState(); }
    }
    private void RemoveAssignment()
    {
        _clearRequested = true;
        _selectedProfile = null;
        _preferredDirectory = null;
        _errorMessage = string.Empty;
        OnPropertyChanged(nameof(SelectedProfile));
        NotifyState();
    }
    private async Task SaveAsync()
    {
        _preferredDirectory = SelectedProfile?.ProfileDirectory;
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyState();
        var saved = false;
        try
        {
            await _store.AssignBrowserAsync(_accountId, _clearRequested ? null : SelectedProfile!.BrowserType.ToString(), _clearRequested ? null : SelectedProfile!.ProfileDirectory);
            saved = true;
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; await _store.Browsers.RefreshAsync(); PopulateProfiles(); }
        finally { _isBusy = false; NotifyState(); }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(IsBusy), nameof(CanEdit), nameof(CanClose), nameof(HasProfiles), nameof(HasNoProfiles),
                     nameof(ErrorMessage), nameof(HasError), nameof(CanRemoveAssignment), nameof(StatusMessage), nameof(HasStatus), nameof(SaveButtonText) })
            OnPropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
        RemoveAssignmentCommand.NotifyCanExecuteChanged();
    }
    public void Dispose() { }
}
