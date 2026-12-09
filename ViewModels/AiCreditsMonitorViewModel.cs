using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class AiCreditsMonitorViewModel : PageViewModel
{
    private readonly AccountStore _store;
    private readonly IAccountDialogService _dialogs;

    public AiCreditsMonitorViewModel(AccountStore store, IAccountDialogService dialogs, Action goToGoogleAccounts)
        : base("AI Credits Monitor", "Manage your AI generation accounts and monitor available credits.")
    {
        _store = store;
        _dialogs = dialogs;
        LinkAccountCommand = new RelayCommand(() => dialogs.ShowLinkAiAccountDialog(), () => CanLinkAccount);
        GoToGoogleAccountsCommand = new RelayCommand(goToGoogleAccounts);
        store.PropertyChanged += StateChanged;
        store.AiServices.PropertyChanged += StateChanged;
        store.AiCredits.PropertyChanged += StateChanged;
        store.Downloads.PropertyChanged += StateChanged;
        ((INotifyCollectionChanged)store.AiServices.Accounts).CollectionChanged += (_, _) => RebuildRows();
        RebuildRows();
    }

    public ObservableCollection<AiServiceAccountRowViewModel> Accounts { get; } = [];
    public RelayCommand LinkAccountCommand { get; }
    public RelayCommand GoToGoogleAccountsCommand { get; }
    public bool CanLinkAccount => _store.AiServices.CanLinkAccount;
    public bool HasAccounts => Accounts.Count > 0;
    public bool IsLoading => _store.IsLoading || _store.AiServices.IsLoading || _store.AiCredits.IsLoading || _store.Downloads.IsLoading;
    public bool HasError => _store.HasError || _store.AiServices.HasError || _store.AiCredits.HasError || _store.Downloads.HasError;
    public string ErrorMessage => _store.HasError ? _store.ErrorMessage : _store.AiServices.HasError ? _store.AiServices.ErrorMessage
        : _store.AiCredits.HasError ? _store.AiCredits.ErrorMessage : _store.Downloads.ErrorMessage;
    public bool HasNoAccounts => !IsLoading && !HasError && !_store.HasAccounts;
    public bool IsEmpty => !IsLoading && !HasError && !HasNoAccounts && Accounts.Count == 0;
    public AsyncRelayCommand RetryLoadCommand => _store.HasError ? _store.ReloadCommand : _store.AiServices.HasError ? _store.AiServices.ReloadCommand
        : _store.Downloads.HasError ? _store.Downloads.ReloadCommand : _store.AiCredits.ReloadCommand;

    private void RebuildRows()
    {
        foreach (var row in Accounts) row.Dispose();
        Accounts.Clear();
        foreach (var item in _store.AiServices.Accounts) Accounts.Add(new AiServiceAccountRowViewModel(_store, item, _dialogs));
        StateChanged(this, new PropertyChangedEventArgs(null));
    }
    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(CanLinkAccount), nameof(HasAccounts), nameof(IsLoading), nameof(HasError), nameof(ErrorMessage), nameof(HasNoAccounts), nameof(IsEmpty), nameof(RetryLoadCommand) }) OnPropertyChanged(name);
        LinkAccountCommand.NotifyCanExecuteChanged();
    }
}
