using System.Collections.ObjectModel;
using System.ComponentModel;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

/// <summary>Manual balances and aggregate counters; local-day refresh never writes or restores credits.</summary>
public sealed class AiCreditBalanceStore : ObservableObject
{
    private readonly IAiCreditBalanceRepository _repository;
    private readonly AccountStore _accounts;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<DateOnly> _localDate;
    private readonly ObservableCollection<AiCreditBalance> _balances = [];
    private bool _isLoaded;
    private bool _isLoading;
    private bool _isWriting;
    private string _errorMessage = string.Empty;
    private DateOnly _currentLocalDate;

    public AiCreditBalanceStore(IAiCreditBalanceRepository repository, AccountStore accounts,
        Func<DateTime>? utcNow = null, Func<DateOnly>? localDate = null)
    {
        _repository = repository;
        _accounts = accounts;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _localDate = localDate ?? (() => DateOnly.FromDateTime(DateTime.Now));
        _currentLocalDate = _localDate();
        Balances = new ReadOnlyObservableCollection<AiCreditBalance>(_balances);
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsLoading && !IsWriting && !_accounts.AiServices.IsWriting);
        accounts.PropertyChanged += ParentChanged;
        accounts.AiServices.PropertyChanged += ParentChanged;
    }

    public ReadOnlyObservableCollection<AiCreditBalance> Balances { get; }
    public AsyncRelayCommand ReloadCommand { get; }
    public bool IsLoaded => _isLoaded;
    public bool IsLoading => _isLoading;
    public bool IsWriting => _isWriting;
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public DateOnly CurrentLocalDate => _currentLocalDate;
    public bool CanWrite => IsLoaded && !IsLoading && !IsWriting && !HasError && _accounts.CanAddAccount
        && _accounts.AiServices.IsLoaded && !_accounts.AiServices.IsLoading && !_accounts.AiServices.IsWriting && !_accounts.AiServices.HasError;
    public AiCreditBalance? Find(Guid id) => Balances.FirstOrDefault(balance => balance.AiServiceAccountId == id);

    public async Task LoadAsync()
    {
        if (IsLoading || IsWriting || _accounts.AiServices.IsWriting) return;
        _isLoading = true;
        _errorMessage = string.Empty;
        NotifyState();
        try
        {
            var loaded = await Task.Run(_repository.Load);
            _balances.Clear();
            foreach (var balance in loaded) _balances.Add(balance);
            _isLoaded = true;
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isLoading = false; RefreshLocalDate(); NotifyState(); }
    }

    public void RefreshLocalDate()
    {
        var today = _localDate();
        if (_currentLocalDate == today) return;
        _currentLocalDate = today;
        OnPropertyChanged(nameof(CurrentLocalDate));
    }
    public int CountToday(Guid id)
    {
        var balance = Find(id);
        return balance is not null && balance.DailyCountDateLocal == _localDate() ? balance.DailyGenerationCount : 0;
    }

    public async Task UpdateBalanceAsync(Guid id, decimal? remaining, decimal? total, string unit)
    {
        RequireReady(id);
        _isWriting = true;
        NotifyState();
        try
        {
            var updated = await Task.Run(() => _repository.SetBalance(id, remaining, total, unit, _utcNow()));
            Replace(updated);
        }
        finally { _isWriting = false; RefreshLocalDate(); NotifyState(); }
    }
    public async Task RecordGenerationAsync(Guid id, decimal? consumed)
    {
        RequireReady(id);
        var date = _localDate();
        var utcNow = _utcNow();
        _isWriting = true;
        NotifyState();
        try
        {
            var updated = await Task.Run(() => _repository.RecordGeneration(id, consumed, date, utcNow));
            Replace(updated);
        }
        finally { _isWriting = false; RefreshLocalDate(); NotifyState(); }
    }

    internal void AddLinkedAccount(AiServiceAccount account)
    {
        if (Find(account.Id) is null)
            _balances.Add(new AiCreditBalance(account.Id, null, null, "Credits", "Unknown", null, account.CreatedAtUtc, 0, null));
        NotifyState();
    }
    internal void RemoveLinkedAccount(Guid id)
    {
        if (Find(id) is { } balance) _balances.Remove(balance);
        NotifyState();
    }
    private void RequireReady(Guid id)
    {
        if (!CanWrite) throw new AccountRepositoryException("Credit balances are not ready. Reload the balances and try again.");
        if (_accounts.AiServices.Find(id) is null || Find(id) is null)
            throw new AccountRepositoryException("This AI service account is no longer available. Reload the linked services.");
    }
    private void Replace(AiCreditBalance balance)
    {
        var existing = Find(balance.AiServiceAccountId);
        if (existing is null) _balances.Add(balance);
        else _balances[_balances.IndexOf(existing)] = balance;
    }
    private void ParentChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(CanWrite));
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(Balances), nameof(IsLoaded), nameof(IsLoading), nameof(IsWriting), nameof(ErrorMessage), nameof(HasError), nameof(CanWrite) }) OnPropertyChanged(name);
        ReloadCommand.NotifyCanExecuteChanged();
    }
}
