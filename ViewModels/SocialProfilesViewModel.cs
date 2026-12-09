using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class SocialProfilesViewModel : PageViewModel
{
    private readonly AccountStore _store;
    private readonly IAccountDialogService _dialogs;
    public SocialProfilesViewModel(AccountStore store, IAccountDialogService dialogs, Action goToGoogleAccounts)
        : base("Social Profiles", "Organize profile links under your Google accounts.")
    {
        _store = store;
        _dialogs = dialogs;
        AddSocialProfileCommand = new RelayCommand(() => dialogs.ShowAddSocialProfileDialog(), () => CanAddProfile);
        GoToGoogleAccountsCommand = new RelayCommand(goToGoogleAccounts);
        store.PropertyChanged += StateChanged;
        store.Socials.PropertyChanged += StateChanged;
        ((INotifyCollectionChanged)store.Socials.Profiles).CollectionChanged += (_, _) => RebuildGroups();
        RebuildGroups();
    }
    public ObservableCollection<SocialProfileGroupViewModel> Groups { get; } = [];
    public RelayCommand AddSocialProfileCommand { get; }
    public RelayCommand GoToGoogleAccountsCommand { get; }
    public AsyncRelayCommand RetryLoadCommand => _store.HasError ? _store.ReloadCommand : _store.Socials.ReloadCommand;
    public bool CanAddProfile => _store.Socials.CanAddProfile;
    public bool IsLoading => _store.IsLoading || _store.Socials.IsLoading;
    public bool HasError => _store.HasError || _store.Socials.HasError;
    public string ErrorMessage => _store.HasError ? _store.ErrorMessage : _store.Socials.ErrorMessage;
    public bool HasNoAccounts => !IsLoading && !HasError && !_store.HasAccounts;
    public bool IsEmpty => !HasNoAccounts && !IsLoading && !HasError && !_store.Socials.HasProfiles;
    public bool HasGroups => Groups.Count > 0;
    public string WarningMessage => _store.Socials.WarningMessage;
    public bool HasWarning => _store.Socials.HasWarning;
    private void RebuildGroups()
    {
        foreach (var group in Groups) group.Dispose();
        Groups.Clear();
        foreach (var group in _store.Socials.Profiles.GroupBy(profile => profile.GoogleAccountId))
            Groups.Add(new SocialProfileGroupViewModel(_store, group.Key, group, _dialogs));
        StateChanged(this, new PropertyChangedEventArgs(null));
    }
    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(CanAddProfile), nameof(IsLoading), nameof(HasError), nameof(ErrorMessage), nameof(HasNoAccounts), nameof(IsEmpty), nameof(HasGroups), nameof(RetryLoadCommand), nameof(WarningMessage), nameof(HasWarning) }) OnPropertyChanged(name);
        AddSocialProfileCommand.NotifyCanExecuteChanged();
    }
}
