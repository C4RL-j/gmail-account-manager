using System.Collections.ObjectModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

/// <summary>Local service associations. Manual credit state is shared separately; no website monitoring.</summary>
public sealed class AiServiceAccountStore : ObservableObject
{
    private readonly IAiServiceAccountRepository _repository;
    private readonly AccountStore _accounts;
    private readonly ObservableCollection<AiServiceAccount> _items = [];
    private bool _isLoaded;
    private bool _isLoading;
    private bool _isWriting;
    private string _errorMessage = string.Empty;

    public AiServiceAccountStore(IAiServiceAccountRepository repository, AccountStore accounts)
    {
        _repository = repository;
        _accounts = accounts;
        Accounts = new ReadOnlyObservableCollection<AiServiceAccount>(_items);
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsLoading && !IsWriting);
        _items.CollectionChanged += (_, _) => NotifyState();
        accounts.PropertyChanged += (_, _) => NotifyState();
    }

    public ReadOnlyObservableCollection<AiServiceAccount> Accounts { get; }
    public AsyncRelayCommand ReloadCommand { get; }
    public int Count => Accounts.Count;
    public bool IsLoaded => _isLoaded;
    public bool IsLoading => _isLoading;
    public bool IsWriting => _isWriting;
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public bool IsEmpty => IsLoaded && !IsLoading && !HasError && Count == 0;
    public bool CanLinkAccount => IsLoaded && !IsLoading && !IsWriting && !HasError && _accounts.CanAddAccount && _accounts.HasAccounts
        && !_accounts.AiCredits.IsLoading && !_accounts.AiCredits.IsWriting && !_accounts.Downloads.IsLoading && !_accounts.Downloads.IsSaving && !_accounts.Downloads.IsShuttingDown;

    public AiServiceAccount? Find(Guid id) => Accounts.FirstOrDefault(item => item.Id == id);
    public bool HasLinkedServices(Guid accountId) => Accounts.Any(item => item.GoogleAccountId == accountId);
    public bool ContainsDuplicate(Guid accountId, string? serviceType) => Accounts.Any(item =>
        item.GoogleAccountId == accountId && item.ServiceType == AiServiceDefinitions.NormalizeType(serviceType));

    public async Task LoadAsync()
    {
        if (IsLoading || IsWriting || _accounts.AiCredits.IsLoading || _accounts.AiCredits.IsWriting || _accounts.Downloads.IsLoading || _accounts.Downloads.IsSaving || _accounts.Downloads.IsShuttingDown) return;
        _isLoading = true;
        _errorMessage = string.Empty;
        NotifyState();
        try
        {
            var loaded = await Task.Run(_repository.Load);
            _items.Clear();
            foreach (var item in loaded) _items.Add(item);
            _isLoaded = true;
            await Task.WhenAll(_accounts.AiCredits.LoadAsync(), _accounts.Downloads.LoadAsync());
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isLoading = false; NotifyState(); }
    }

    public async Task LinkAsync(Guid googleAccountId, string serviceType, string? displayLabel)
    {
        RequireReady();
        if (!_accounts.Accounts.Any(account => account.Id == googleAccountId))
            throw new AccountRepositoryException("Choose an existing Google account.");
        var canonicalType = AiServiceDefinitions.NormalizeType(serviceType)
            ?? throw new AccountRepositoryException("Choose Dola AI or Google Flow.");
        if (ContainsDuplicate(googleAccountId, canonicalType)) throw new DuplicateAiServiceAccountException();
        var item = new AiServiceAccount(Guid.NewGuid(), googleAccountId, canonicalType,
            AccountInputValidation.NormalizeOptional(displayLabel), DateTime.UtcNow);
        _isWriting = true;
        NotifyState();
        try
        {
            await Task.Run(() => _repository.Add(item));
            _accounts.AiCredits.AddLinkedAccount(item);
            _accounts.Downloads.AddLinkedAccount(item);
            _items.Insert(0, item);
        }
        finally { _isWriting = false; NotifyState(); }
    }

    public async Task UnlinkAsync(Guid id)
    {
        RequireReady();
        if (_accounts.AiCredits.IsWriting) throw new AccountRepositoryException("A balance update is in progress. Wait for it to finish before unlinking.");
        var item = Find(id) ?? throw new AccountRepositoryException("This AI service link no longer exists. Reload your linked services and try again.");
        _isWriting = true;
        NotifyState();
        try
        {
            await _accounts.Downloads.UnlinkAccountAsync(id, () => _repository.Delete(id));
            _items.Remove(item);
            _accounts.AiCredits.RemoveLinkedAccount(id);
        }
        finally { _isWriting = false; NotifyState(); }
    }

    private void RequireReady()
    {
        if (!CanLinkAccount) throw new AccountRepositoryException("AI service links are not ready yet. Reload the linked services and try again.");
    }
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(Count), nameof(IsLoaded), nameof(IsLoading), nameof(IsWriting), nameof(ErrorMessage), nameof(HasError), nameof(IsEmpty), nameof(CanLinkAccount) }) OnPropertyChanged(name);
        ReloadCommand.NotifyCanExecuteChanged();
    }
}
