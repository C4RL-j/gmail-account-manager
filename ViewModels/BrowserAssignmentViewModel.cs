using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class BrowserAssignmentViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _accountId;
    private bool _isOpening;
    private string _errorMessage = string.Empty;

    public BrowserAssignmentViewModel(AccountStore store, Guid accountId, IAccountDialogService dialogs)
    {
        _store = store;
        _accountId = accountId;
        ChangeProfileCommand = new RelayCommand(() => dialogs.ShowBrowserProfileDialog(accountId), () => !_isOpening);
        OpenBrowserCommand = new AsyncRelayCommand(OpenBrowserAsync, () => CanLaunch);
        _store.PropertyChanged += StateChanged;
        _store.Browsers.PropertyChanged += StateChanged;
    }

    private GoogleAccount? Account => _store.Accounts.FirstOrDefault(account => account.Id == _accountId);
    private BrowserProfileInfo? Profile => Account is { } account ? _store.Browsers.Find(account) : null;
    public bool HasAssignment => Account is { } account && (account.BrowserType is not null || account.BrowserProfileDirectory is not null);
    public bool HasNoAssignment => !HasAssignment;
    public bool IsUnavailable => HasAssignment && Profile is null && !_store.Browsers.IsRefreshing;
    public bool CanLaunch => HasAssignment && Profile is not null && !_store.Browsers.IsRefreshing && !_isOpening;
    public string BrowserName => BrowserCatalog.BrowserName(Account?.BrowserType);
    public string ProfileName => Profile?.DisplayName ?? Account?.BrowserProfileDirectory ?? "Unknown profile";
    public string ProfileDirectory => Account?.BrowserProfileDirectory ?? string.Empty;
    public string ProfileCaption => string.Equals(ProfileName, ProfileDirectory, StringComparison.OrdinalIgnoreCase) ? ProfileName : $"{ProfileName} • {ProfileDirectory}";
    public string IndicatorText => $"{Profile?.BrowserName ?? Account?.BrowserType ?? "Unknown browser"} • {ProfileName}";
    public string StatusText => !HasAssignment ? "Not assigned" : _store.Browsers.IsRefreshing ? "Checking profile…" : IsUnavailable ? "Profile unavailable" : "Assigned";
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public RelayCommand ChangeProfileCommand { get; }
    public AsyncRelayCommand OpenBrowserCommand { get; }

    private async Task OpenBrowserAsync()
    {
        var account = Account;
        if (account is null) return;
        _isOpening = true;
        _errorMessage = string.Empty;
        NotifyState();
        try
        {
            // The launcher independently resolves the current executable and folder before each launch.
            await Task.Run(() => _store.Browsers.Launcher.Launch(account.BrowserType!, account.BrowserProfileDirectory!));
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally
        {
            await _store.Browsers.RefreshAsync();
            _isOpening = false;
            NotifyState();
        }
    }

    private void StateChanged(object? sender, PropertyChangedEventArgs e) => NotifyState();
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(HasAssignment), nameof(HasNoAssignment), nameof(IsUnavailable), nameof(CanLaunch),
                     nameof(BrowserName), nameof(ProfileName), nameof(ProfileDirectory), nameof(ProfileCaption), nameof(IndicatorText), nameof(StatusText), nameof(ErrorMessage), nameof(HasError) })
            OnPropertyChanged(name);
        ChangeProfileCommand.NotifyCanExecuteChanged();
        OpenBrowserCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.PropertyChanged -= StateChanged;
        _store.Browsers.PropertyChanged -= StateChanged;
    }
}
