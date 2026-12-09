using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class GoogleAccountRowViewModel : IDisposable
{
    public GoogleAccountRowViewModel(GoogleAccount account, AccountStore store, IAccountDialogService dialogs)
    {
        Account = account;
        Browser = new BrowserAssignmentViewModel(store, account.Id, dialogs);
    }
    public GoogleAccount Account { get; }
    public BrowserAssignmentViewModel Browser { get; }
    public string DisplayLabel => Account.DisplayLabel;
    public string Email => Account.Email;
    public string? AvatarPath => Account.AvatarPath;
    public string Initials => Account.Initials;
    public void Dispose() => Browser.Dispose();
}
