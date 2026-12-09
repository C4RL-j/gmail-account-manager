using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class AccountDetailsViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly GoogleAccount _original;
    private readonly IAccountDialogService _dialogs;
    private bool _isBusy;
    private string _errorMessage = string.Empty;

    public AccountDetailsViewModel(AccountStore store, GoogleAccount account, IAccountDialogService dialogs)
    {
        _store = store;
        _original = account;
        _dialogs = dialogs;
        Browser = new BrowserAssignmentViewModel(store, account.Id, dialogs);
        EditCommand = new RelayCommand(() => dialogs.ShowEditAccountDialog(account.Id), () => !IsBusy);
        RemoveCommand = new AsyncRelayCommand(RemoveAsync, () => !IsBusy);
        AddSocialProfileCommand = new RelayCommand(() => dialogs.ShowAddSocialProfileDialog(account.Id), () => _store.Socials.CanAddProfile && !IsBusy);
        LinkAiServiceCommand = new RelayCommand(() => dialogs.ShowLinkAiAccountDialog(account.Id), () => _store.AiServices.CanLinkAccount && !IsBusy);
        store.PropertyChanged += StoreChanged;
        store.Socials.PropertyChanged += SocialStateChanged;
        ((INotifyCollectionChanged)store.Socials.Profiles).CollectionChanged += SocialCollectionChanged;
        store.AiServices.PropertyChanged += AiStateChanged;
        store.AiCredits.PropertyChanged += AiStateChanged;
        store.Downloads.PropertyChanged += AiStateChanged;
        ((INotifyCollectionChanged)store.AiServices.Accounts).CollectionChanged += AiCollectionChanged;
        RebuildSocialProfiles();
        RebuildAiServices();
    }

    public event EventHandler? CloseRequested;
    private GoogleAccount Account => _store.Accounts.FirstOrDefault(account => account.Id == _original.Id) ?? _original;
    public string DisplayLabel => Account.DisplayLabel;
    public string Email => Account.Email;
    public string? AvatarPath => Account.AvatarPath;
    public string Initials => Account.Initials;
    public string NotesDisplay => Account.Notes ?? "No notes added.";
    public string DateAdded => Account.CreatedAtUtc.ToLocalTime().ToString("MMMM d, yyyy");
    public bool IsBusy => _isBusy;
    public bool CanClose => !IsBusy;
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public string WarningMessage => string.Join(Environment.NewLine, new[] { _store.WarningMessage, _store.Socials.WarningMessage }.Where(message => message.Length > 0));
    public bool HasWarning => WarningMessage.Length > 0;
    public RelayCommand EditCommand { get; }
    public AsyncRelayCommand RemoveCommand { get; }
    public BrowserAssignmentViewModel Browser { get; }
    public ObservableCollection<SocialProfileRowViewModel> LinkedSocialProfiles { get; } = [];
    public RelayCommand AddSocialProfileCommand { get; }
    public AsyncRelayCommand ReloadSocialProfilesCommand => _store.Socials.ReloadCommand;
    public bool HasNoLinkedProfiles => _store.Socials.IsLoaded && !_store.Socials.IsLoading && !_store.Socials.HasError && LinkedSocialProfiles.Count == 0;
    public bool HasLinkedProfiles => LinkedSocialProfiles.Count > 0;
    public bool SocialsLoading => _store.Socials.IsLoading;
    public bool HasSocialError => _store.Socials.HasError;
    public string SocialErrorMessage => _store.Socials.ErrorMessage;
    public ObservableCollection<AiServiceAccountRowViewModel> LinkedAiServices { get; } = [];
    public RelayCommand LinkAiServiceCommand { get; }
    public AsyncRelayCommand ReloadAiServicesCommand => _store.AiServices.HasError ? _store.AiServices.ReloadCommand
        : _store.Downloads.HasError ? _store.Downloads.ReloadCommand : _store.AiCredits.ReloadCommand;
    public bool HasLinkedAiServices => LinkedAiServices.Count > 0;
    public bool HasNoLinkedAiServices => _store.AiServices.IsLoaded && !AiServicesLoading && !HasAiError && !HasLinkedAiServices;
    public bool AiServicesLoading => _store.AiServices.IsLoading || _store.AiCredits.IsLoading || _store.Downloads.IsLoading;
    public bool HasAiError => _store.AiServices.HasError || _store.AiCredits.HasError || _store.Downloads.HasError;
    public string AiErrorMessage => _store.AiServices.HasError ? _store.AiServices.ErrorMessage
        : _store.AiCredits.HasError ? _store.AiCredits.ErrorMessage : _store.Downloads.ErrorMessage;

    private async Task RemoveAsync()
    {
        var blocked = _store.DeletionBlockReason(Account.Id);
        if (blocked is not null) { _errorMessage = blocked; NotifyBusy(); return; }
        if (!_dialogs.ConfirmRemoveAccount(Account)) return;
        _isBusy = true;
        _errorMessage = string.Empty;
        NotifyBusy();
        var removed = false;
        try { await _store.RemoveAsync(Account.Id); removed = true; }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isBusy = false; NotifyBusy(); }
        if (removed) CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyBusy()
    {
        foreach (var name in new[] { nameof(IsBusy), nameof(CanClose), nameof(ErrorMessage), nameof(HasError) }) OnPropertyChanged(name);
        EditCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        AddSocialProfileCommand.NotifyCanExecuteChanged();
        LinkAiServiceCommand.NotifyCanExecuteChanged();
    }
    private void StoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(DisplayLabel), nameof(Email), nameof(AvatarPath), nameof(Initials), nameof(NotesDisplay), nameof(DateAdded), nameof(WarningMessage), nameof(HasWarning) })
            OnPropertyChanged(name);
    }
    private void SocialCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildSocialProfiles();
    private void RebuildSocialProfiles()
    {
        _errorMessage = string.Empty;
        OnPropertyChanged(nameof(ErrorMessage));
        OnPropertyChanged(nameof(HasError));
        foreach (var profile in LinkedSocialProfiles) profile.Dispose();
        LinkedSocialProfiles.Clear();
        foreach (var profile in _store.Socials.Profiles.Where(profile => profile.GoogleAccountId == _original.Id))
            LinkedSocialProfiles.Add(new SocialProfileRowViewModel(_store, profile, _dialogs));
        SocialStateChanged(this, new PropertyChangedEventArgs(null));
    }
    private void SocialStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(HasNoLinkedProfiles), nameof(HasLinkedProfiles), nameof(SocialsLoading), nameof(HasSocialError), nameof(SocialErrorMessage), nameof(WarningMessage), nameof(HasWarning) }) OnPropertyChanged(name);
        AddSocialProfileCommand.NotifyCanExecuteChanged();
    }
    private void AiCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildAiServices();
    private void RebuildAiServices()
    {
        _errorMessage = string.Empty;
        OnPropertyChanged(nameof(ErrorMessage)); OnPropertyChanged(nameof(HasError));
        foreach (var row in LinkedAiServices) row.Dispose();
        LinkedAiServices.Clear();
        foreach (var account in _store.AiServices.Accounts.Where(item => item.GoogleAccountId == _original.Id))
            LinkedAiServices.Add(new AiServiceAccountRowViewModel(_store, account, _dialogs));
        AiStateChanged(this, new PropertyChangedEventArgs(null));
    }
    private void AiStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(HasLinkedAiServices), nameof(HasNoLinkedAiServices), nameof(AiServicesLoading), nameof(HasAiError), nameof(AiErrorMessage), nameof(ReloadAiServicesCommand) }) OnPropertyChanged(name);
        LinkAiServiceCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.PropertyChanged -= StoreChanged;
        _store.Socials.PropertyChanged -= SocialStateChanged;
        ((INotifyCollectionChanged)_store.Socials.Profiles).CollectionChanged -= SocialCollectionChanged;
        _store.AiServices.PropertyChanged -= AiStateChanged;
        _store.AiCredits.PropertyChanged -= AiStateChanged;
        _store.Downloads.PropertyChanged -= AiStateChanged;
        ((INotifyCollectionChanged)_store.AiServices.Accounts).CollectionChanged -= AiCollectionChanged;
        foreach (var row in LinkedAiServices) row.Dispose();
        foreach (var profile in LinkedSocialProfiles) profile.Dispose();
        Browser.Dispose();
    }
}
