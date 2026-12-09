using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class AiServiceAccountDetailsViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _id;
    private readonly IAccountDialogService _dialogs;
    private readonly AiServiceAccountRowViewModel _row;
    private bool _isBusy;
    private string _errorMessage = string.Empty;

    public AiServiceAccountDetailsViewModel(AccountStore store, AiServiceAccount account, IAccountDialogService dialogs)
    {
        _store = store;
        _id = account.Id;
        _dialogs = dialogs;
        _row = new AiServiceAccountRowViewModel(store, account, dialogs);
        OpenCommand = new AsyncRelayCommand(OpenAsync, CanAct);
        CheckBalanceCommand = new AsyncRelayCommand(OpenAsync, CanAct);
        UnlinkCommand = new AsyncRelayCommand(UnlinkAsync, CanAct);
        UpdateBalanceCommand = new RelayCommand(() => ShowCreditDialog(() => dialogs.ShowUpdateAiBalanceDialog(_id)), CanTrack);
        MarkGeneratedCommand = new RelayCommand(() => ShowCreditDialog(() => dialogs.ShowConfirmGenerationDialog(_id)), CanTrack);
        _row.PropertyChanged += RowChanged;
        store.AiServices.PropertyChanged += StateChanged;
        store.Downloads.PropertyChanged += StateChanged;
    }

    public event EventHandler? CloseRequested;
    public string ServiceName => _row.ServiceName;
    public string DisplayLabel => _row.DisplayLabel;
    public string AccountDisplayName => _row.AccountDisplayName;
    public string AccountEmail => _row.AccountEmail;
    public string BrowserCaption => _row.BrowserCaption;
    public string CreditsStatus => _row.CreditsStatus;
    public DownloadMonitoringSettingsViewModel Monitoring => _row.Monitoring;
    public string BalanceDisplay => _row.BalanceDisplay;
    public string BalanceStatusDisplay => _row.BalanceStatusDisplay;
    // Neither registered service has a configured, authorized credit-sync provider.
    public bool IsAutomaticSyncUnavailable => true;
    public string BalanceUnitDisplay => _row.BalanceUnitDisplay;
    public string LastManualUpdateDisplay => _row.LastManualUpdateDisplay;
    public int TodayGenerationCount => _row.TodayGenerationCount;
    public bool HasProgress => _row.HasProgress;
    public double ProgressValue => _row.ProgressValue;
    public bool HasFreshnessWarning => _row.HasFreshnessWarning;
    public string BalanceFreshnessMessage => _row.BalanceFreshnessMessage;
    public bool CanTrack() => !_isBusy && _row.CanTrack;
    public string DateAdded => _store.AiServices.Find(_id)?.CreatedAtUtc.ToLocalTime().ToString("MMMM d, yyyy") ?? string.Empty;
    public bool CanClose => !_isBusy;
    public string ErrorMessage => _errorMessage.Length > 0 ? _errorMessage : _row.ErrorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public AsyncRelayCommand OpenCommand { get; }
    public AsyncRelayCommand CheckBalanceCommand { get; }
    public AsyncRelayCommand UnlinkCommand { get; }
    public RelayCommand UpdateBalanceCommand { get; }
    public RelayCommand MarkGeneratedCommand { get; }

    private bool CanAct() => !_isBusy && _store.AiServices.CanLinkAccount && _store.AiServices.Find(_id) is not null;
    private void ShowCreditDialog(Action action)
    {
        _isBusy = true; _errorMessage = string.Empty; NotifyState();
        try { action(); }
        finally { _isBusy = false; NotifyState(); }
    }
    private async Task OpenAsync()
    {
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyState();
        try { await _row.OpenCommand.ExecuteAsync(); }
        finally { _isBusy = false; NotifyState(); }
    }
    private async Task UnlinkAsync()
    {
        var account = _store.AiServices.Find(_id);
        if (account is null) return;
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyState();
        var removed = false;
        try
        {
            if (_dialogs.ConfirmUnlinkAiAccount(account))
            {
                await _store.AiServices.UnlinkAsync(_id);
                removed = true;
            }
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isBusy = false; NotifyState(); }
        if (removed) CloseRequested?.Invoke(this, EventArgs.Empty);
    }
    private void RowChanged(object? sender, PropertyChangedEventArgs e) => NotifyState();
    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        NotifyState();
        if (!_isBusy && _store.AiServices.IsLoaded && !_store.AiServices.IsLoading && !_store.AiServices.IsWriting
            && !_store.AiServices.HasError && _store.AiServices.Find(_id) is null) CloseRequested?.Invoke(this, EventArgs.Empty);
    }
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(ServiceName), nameof(DisplayLabel), nameof(AccountDisplayName), nameof(AccountEmail), nameof(BrowserCaption), nameof(CreditsStatus), nameof(DateAdded), nameof(CanClose), nameof(ErrorMessage), nameof(HasError), nameof(BalanceDisplay), nameof(BalanceStatusDisplay), nameof(BalanceUnitDisplay), nameof(LastManualUpdateDisplay), nameof(TodayGenerationCount), nameof(HasProgress), nameof(ProgressValue), nameof(HasFreshnessWarning), nameof(BalanceFreshnessMessage) }) OnPropertyChanged(name);
        OpenCommand.NotifyCanExecuteChanged(); CheckBalanceCommand.NotifyCanExecuteChanged(); UnlinkCommand.NotifyCanExecuteChanged();
        UpdateBalanceCommand.NotifyCanExecuteChanged(); MarkGeneratedCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.AiServices.PropertyChanged -= StateChanged;
        _store.Downloads.PropertyChanged -= StateChanged;
        _row.PropertyChanged -= RowChanged;
        _row.Dispose();
    }
}
