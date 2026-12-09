using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace GoogleAccountManager.ViewModels;

public sealed class GoogleAccountsViewModel : AccountPageViewModel
{
    public GoogleAccountsViewModel(AccountStore store, Services.IAccountDialogService dialogService)
        : base("Google Accounts", "A dedicated space for your Google accounts.", store)
    {
        AddAccountCommand = new RelayCommand(dialogService.ShowAddAccountDialog, () => CanAddAccount);
        OpenDetailsCommand = new RelayCommand<Models.GoogleAccount>(account => dialogService.ShowAccountDetails(account.Id));
        foreach (var account in Accounts) AccountRows.Add(new GoogleAccountRowViewModel(account, store, dialogService));
        ((INotifyCollectionChanged)Accounts).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var row in AccountRows) row.Dispose();
                AccountRows.Clear();
                foreach (var account in Accounts) AccountRows.Add(new GoogleAccountRowViewModel(account, store, dialogService));
                return;
            }
            if (e.OldItems is not null)
                foreach (Models.GoogleAccount account in e.OldItems)
                {
                    var row = AccountRows.First(item => item.Account.Id == account.Id);
                    row.Dispose();
                    AccountRows.Remove(row);
                }
            if (e.NewItems is not null)
                for (var index = 0; index < e.NewItems.Count; index++)
                    AccountRows.Insert(e.NewStartingIndex + index, new GoogleAccountRowViewModel((Models.GoogleAccount)e.NewItems[index]!, store, dialogService));
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CanAddAccount)) AddAccountCommand.NotifyCanExecuteChanged();
        };
    }

    public RelayCommand AddAccountCommand { get; }
    public RelayCommand<Models.GoogleAccount> OpenDetailsCommand { get; }
    public ObservableCollection<GoogleAccountRowViewModel> AccountRows { get; } = [];
}
