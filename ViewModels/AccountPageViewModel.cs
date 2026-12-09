using System.Collections.ObjectModel;
using GoogleAccountManager.Models;

namespace GoogleAccountManager.ViewModels;

public abstract class AccountPageViewModel : PageViewModel
{
    protected AccountPageViewModel(string title, string subtitle, AccountStore store) : base(title, subtitle)
    {
        Store = store;
        // These pages and the shared store have the same lifetime as the main window.
        Store.PropertyChanged += (_, e) => OnPropertyChanged(e.PropertyName);
    }

    protected AccountStore Store { get; }
    public ReadOnlyObservableCollection<GoogleAccount> Accounts => Store.Accounts;
    public int AccountCount => Store.AccountCount;
    public bool HasAccounts => Store.HasAccounts;
    public bool IsEmpty => Store.IsEmpty;
    public bool IsLoading => Store.IsLoading;
    public bool HasError => Store.HasError;
    public string ErrorMessage => Store.ErrorMessage;
    public bool CanAddAccount => Store.CanAddAccount;
    public bool HasWarning => Store.HasWarning;
    public string WarningMessage => Store.WarningMessage;
    public AsyncRelayCommand RetryLoadCommand => Store.ReloadCommand;
}
