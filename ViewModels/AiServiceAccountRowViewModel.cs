using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class AiServiceAccountRowViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _id;
    private bool _isOpening;
    private string _errorMessage = string.Empty;

    public AiServiceAccountRowViewModel(AccountStore store, AiServiceAccount account, IAccountDialogService? dialogs = null)
    {
        _store = store;
        _id = account.Id;
        Balance = new AiCreditPresentationViewModel(store, account.Id, dialogs);
        Monitoring = new DownloadMonitoringSettingsViewModel(store, account.Id, dialogs);
        Balance.PropertyChanged += BalanceChanged;
        OpenCommand = new AsyncRelayCommand(OpenAsync, () => !_isOpening && Item is not null && !_store.AiServices.IsWriting);
        DetailsCommand = new RelayCommand(() => dialogs?.ShowAiServiceAccountDetails(_id),
            () => dialogs is not null && Item is not null && !_isOpening && !_store.AiServices.IsWriting);
        store.PropertyChanged += StateChanged;
        store.Browsers.PropertyChanged += StateChanged;
        store.AiServices.PropertyChanged += AiChanged;
    }

    private AiServiceAccount? Item => _store.AiServices.Find(_id);
    private GoogleAccount? Parent => _store.Accounts.FirstOrDefault(account => account.Id == Item?.GoogleAccountId);
    public Guid Id => _id;
    public string ServiceName => AiServiceDefinitions.Find(Item?.ServiceType)?.DisplayName ?? "Service unavailable";
    public string DisplayLabel => Item?.DisplayLabel ?? ServiceName;
    public bool HasCustomLabel => Item?.DisplayLabel is not null;
    public string AccountDisplayName => Parent?.DisplayLabel ?? "Account unavailable";
    public string AccountEmail => Parent?.Email ?? "Account unavailable";
    public string? AvatarPath => Parent?.AvatarPath;
    public string Initials => Parent?.Initials ?? "?";
    public string BrowserCaption => FormatBrowserCaption(_store, Parent);
    public AiCreditPresentationViewModel Balance { get; }
    public DownloadMonitoringSettingsViewModel Monitoring { get; }
    public string CreditsStatus => BalanceDisplay;
    public string BalanceDisplay => Balance.BalanceDisplay;
    public string BalanceStatusDisplay => Balance.BalanceStatusDisplay;
    public string BalanceUnitDisplay => Balance.BalanceUnitDisplay;
    public string LastManualUpdateDisplay => Balance.LastManualUpdateDisplay;
    public int TodayGenerationCount => Balance.TodayGenerationCount;
    public bool HasProgress => Balance.HasProgress;
    public double ProgressValue => Balance.ProgressValue;
    public bool HasFreshnessWarning => Balance.HasFreshnessWarning;
    public string BalanceFreshnessMessage => Balance.BalanceFreshnessMessage;
    public bool CanTrack => Balance.CanTrack;
    public RelayCommand UpdateBalanceCommand => Balance.UpdateBalanceCommand;
    public RelayCommand MarkGeneratedCommand => Balance.MarkGeneratedCommand;
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public AsyncRelayCommand OpenCommand { get; }
    public RelayCommand DetailsCommand { get; }

    internal static string FormatBrowserCaption(AccountStore store, GoogleAccount? account) => account is null
        ? "Choose a Google account to see its browser profile."
        : account.BrowserType is null && account.BrowserProfileDirectory is null ? "No browser profile assigned"
        : store.Browsers.Find(account) is { } browser ? $"{browser.BrowserName} · {browser.DisplayName} ({browser.ProfileDirectory})"
        : $"{account.BrowserType} · {account.BrowserProfileDirectory} — Profile unavailable";

    private async Task OpenAsync()
    {
        _errorMessage = string.Empty;
        var item = Item;
        var definition = AiServiceDefinitions.Find(item?.ServiceType);
        var parent = _store.Accounts.FirstOrDefault(account => account.Id == item?.GoogleAccountId);
        if (item is null || definition is null)
            _errorMessage = "This AI service link is no longer available. Reload your linked services.";
        else if (parent is null)
            _errorMessage = "The associated Google account is no longer available. Reload your accounts.";
        else if (parent.BrowserType is null || parent.BrowserProfileDirectory is null)
            _errorMessage = "Assign a browser profile to this Google account in Account Details before opening the AI service.";
        if (_errorMessage.Length > 0) { NotifyError(); return; }

        _isOpening = true;
        NotifyCommands();
        NotifyError();
        try
        {
            // Only the central built-in definition supplies a URL. Records contain no website field.
            await Task.Run(() => _store.Browsers.Launcher.Launch(parent!.BrowserType!, parent.BrowserProfileDirectory!, definition!.Url));
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally
        {
            _isOpening = false;
            await _store.Browsers.RefreshAsync();
            NotifyCommands();
            NotifyError();
        }
    }

    private void NotifyError() { OnPropertyChanged(nameof(ErrorMessage)); OnPropertyChanged(nameof(HasError)); }
    private void BalanceChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(e.PropertyName);
        if (e.PropertyName == nameof(BalanceDisplay)) OnPropertyChanged(nameof(CreditsStatus));
    }
    private void NotifyCommands() { OpenCommand.NotifyCanExecuteChanged(); DetailsCommand.NotifyCanExecuteChanged(); }
    private void AiChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AiServiceAccountStore.Count)) { _errorMessage = string.Empty; NotifyError(); }
        StateChanged(sender, e);
    }
    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(ServiceName), nameof(DisplayLabel), nameof(HasCustomLabel), nameof(AccountDisplayName), nameof(AccountEmail), nameof(AvatarPath), nameof(Initials), nameof(BrowserCaption) }) OnPropertyChanged(name);
        NotifyCommands();
    }
    public void Dispose()
    {
        _store.PropertyChanged -= StateChanged;
        _store.Browsers.PropertyChanged -= StateChanged;
        _store.AiServices.PropertyChanged -= AiChanged;
        Balance.PropertyChanged -= BalanceChanged;
        Balance.Dispose();
        Monitoring.Dispose();
    }
}
