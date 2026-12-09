using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

/// <summary>Coordinates selected-folder watchers and aggregate persistence, independent of credit math.</summary>
public sealed class DownloadMonitoringStore : ObservableObject, IDisposable
{
    private readonly IAiDownloadMonitoringRepository _repository;
    private readonly AccountStore _accounts;
    private readonly DownloadMonitoringService _service;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<DateOnly> _localDate;
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _operations = new(1, 1);
    private readonly ObservableCollection<AiDownloadMonitoring> _settings = [];
    private readonly ConcurrentDictionary<Guid, Guid> _sessions = new();
    private readonly ConcurrentDictionary<Guid, (string Status, string? Error)> _runtime = new();
    private readonly object _pendingLock = new();
    private readonly HashSet<Task> _pending = [];
    private bool _isLoaded;
    private bool _isLoading;
    private bool _isSaving;
    private bool _isShuttingDown;
    private bool _disposed;
    private string _errorMessage = string.Empty;
    private DateOnly _currentLocalDate;
    private Task? _shutdownTask;

    public DownloadMonitoringStore(IAiDownloadMonitoringRepository repository, AccountStore accounts,
        DownloadMonitoringService? service = null, Func<DateTime>? utcNow = null, Func<DateOnly>? localDate = null)
    {
        _repository = repository;
        _accounts = accounts;
        _service = service ?? new DownloadMonitoringService();
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _localDate = localDate ?? (() => DateOnly.FromDateTime(DateTime.Now));
        _currentLocalDate = _localDate();
        _dispatcher = Dispatcher.CurrentDispatcher;
        Settings = new ReadOnlyObservableCollection<AiDownloadMonitoring>(_settings);
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsLoading && !IsSaving && !_isShuttingDown);
        _service.Completed += DownloadCompleted;
        _service.StatusChanged += WatcherStatusChanged;
        accounts.PropertyChanged += ParentChanged;
        accounts.AiServices.PropertyChanged += ParentChanged;
        accounts.AiCredits.PropertyChanged += CalendarChanged;
    }

    public ReadOnlyObservableCollection<AiDownloadMonitoring> Settings { get; }
    public AsyncRelayCommand ReloadCommand { get; }
    public bool IsLoaded => _isLoaded;
    public bool IsLoading => _isLoading;
    public bool IsSaving => _isSaving;
    public bool IsShuttingDown => _isShuttingDown;
    public string ErrorMessage => _errorMessage;
    public bool HasError => ErrorMessage.Length > 0;
    public bool CanEdit => IsLoaded && !IsLoading && !IsSaving && !HasError && !_isShuttingDown
        && _accounts.CanAddAccount && _accounts.AiServices.IsLoaded && !_accounts.AiServices.IsLoading && !_accounts.AiServices.IsWriting;
    public AiDownloadMonitoring? Find(Guid id) => Settings.FirstOrDefault(setting => setting.AiServiceAccountId == id);
    public int CountToday(Guid id) => Find(id) is { } setting && setting.DailyCountDateLocal == _localDate() ? setting.DailyDownloadCount : 0;
    public string Status(Guid id) => HasError ? "Unavailable" : _runtime.TryGetValue(id, out var state) ? state.Status
        : Find(id) is { Enabled: false, FolderPath: not null } ? "Paused" : "Disabled";
    public string? RuntimeError(Guid id) => _runtime.TryGetValue(id, out var state) ? state.Error : null;

    public async Task LoadAsync()
    {
        if (IsLoading || IsSaving || _isShuttingDown || _accounts.AiServices.IsWriting) return;
        _isLoading = true; _errorMessage = string.Empty; NotifyState();
        await _operations.WaitAsync();
        try
        {
            var loaded = await Task.Run(_repository.Load);
            StopAllWatchers();
            _settings.Clear();
            foreach (var setting in loaded) _settings.Add(setting);
            _isLoaded = true;
            foreach (var setting in loaded) StartWatching(setting);
        }
        catch (AccountRepositoryException exception)
        {
            StopAllWatchers();
            _errorMessage = exception.Message;
        }
        finally { _operations.Release(); _isLoading = false; RefreshLocalDate(); NotifyState(); }
    }

    public async Task SaveSettingsAsync(Guid id, bool enabled, string? folder)
    {
        if (!CanEdit || _accounts.AiServices.Find(id) is null)
            throw new AccountRepositoryException("Download monitoring settings are not ready. Reload the linked services and try again.");
        _isSaving = true; NotifyState();
        await _operations.WaitAsync();
        try
        {
            var updated = await Task.Run(() => _repository.SaveSettings(id, enabled, folder, _utcNow()));
            StopWatching(id);
            Replace(updated);
            StartWatching(updated);
        }
        finally { _operations.Release(); _isSaving = false; NotifyState(); }
    }

    public async Task RestartAsync(Guid id)
    {
        if (HasError) { await LoadAsync(); return; }
        if (!CanEdit) return;
        await _operations.WaitAsync();
        try { if (Find(id) is { } setting) { StopWatching(id); StartWatching(setting); NotifyState(); } }
        finally { _operations.Release(); }
    }

    internal void AddLinkedAccount(AiServiceAccount account)
    {
        if (Find(account.Id) is null)
            _settings.Add(new AiDownloadMonitoring(account.Id, false, null, 0, null, account.CreatedAtUtc));
        NotifyState();
    }

    internal async Task UnlinkAccountAsync(Guid id, Action deleteAssociation)
    {
        if (_isShuttingDown) throw new AccountRepositoryException("The application is closing. Try again after reopening.");
        await _operations.WaitAsync();
        try
        {
            await Task.Run(deleteAssociation);
            StopWatching(id);
            if (Find(id) is { } setting) _settings.Remove(setting);
            _runtime.TryRemove(id, out _);
            NotifyState();
        }
        catch
        {
            NotifyState();
            throw;
        }
        finally { _operations.Release(); }
    }

    private void StartWatching(AiDownloadMonitoring setting)
    {
        if (_isShuttingDown || _disposed) return;
        var id = setting.AiServiceAccountId;
        if (!setting.Enabled || setting.FolderPath is null)
        {
            _runtime[id] = (setting.FolderPath is null ? "Disabled" : "Paused", null);
            return;
        }
        _runtime[id] = ("Starting", null);
        try { _sessions[id] = _service.Start(id, setting.FolderPath); }
        catch (AccountRepositoryException exception) { _runtime[id] = ("Error", exception.Message); }
    }
    private void StopWatching(Guid id)
    {
        _sessions.TryRemove(id, out _);
        _service.Stop(id);
    }
    private void StopAllWatchers()
    {
        _sessions.Clear();
        _service.StopAll();
        _runtime.Clear();
    }

    private void DownloadCompleted(Guid id, string folder, Guid session)
    {
        lock (_pendingLock)
        {
            if (_isShuttingDown || _disposed) return;
            var task = PersistDownloadAsync(id, folder, session, _localDate(), _utcNow());
            _pending.Add(task);
            _ = task.ContinueWith(completed => { lock (_pendingLock) _pending.Remove(completed); }, TaskScheduler.Default);
        }
    }
    private async Task PersistDownloadAsync(Guid id, string folder, Guid session, DateOnly localDate, DateTime utcNow)
    {
        await _operations.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_sessions.TryGetValue(id, out var current) || current != session) return;
            var updated = await Task.Run(() => _repository.IncrementDownload(id, folder, localDate, utcNow)).ConfigureAwait(false);
            if (updated is not null) await PublishAsync(() => { Replace(updated); NotifyState(); }).ConfigureAwait(false);
        }
        catch (AccountRepositoryException exception)
        {
            _sessions.TryRemove(id, out _);
            _service.Stop(id);
            await PublishAsync(() =>
            {
                _runtime[id] = ("Error", $"{exception.Message} Monitoring has stopped. Restart monitoring after resolving the problem; existing files will not be counted again.");
                NotifyState();
            }).ConfigureAwait(false);
        }
        finally { _operations.Release(); }
    }
    private void WatcherStatusChanged(Guid id, Guid session, string status, string? error)
    {
        _ = PublishAsync(() =>
        {
            if (_isShuttingDown || !_sessions.TryGetValue(id, out var current) || current != session) return;
            _runtime[id] = (status, error);
            NotifyState();
        });
    }
    private Task PublishAsync(Action action)
    {
        if (_disposed || _dispatcher.HasShutdownStarted) return Task.CompletedTask;
        if (_dispatcher.CheckAccess()) { action(); return Task.CompletedTask; }
        return _dispatcher.InvokeAsync(() => { if (!_disposed) action(); }).Task;
    }
    private void Replace(AiDownloadMonitoring setting)
    {
        var previous = Find(setting.AiServiceAccountId);
        if (previous is null) _settings.Add(setting);
        else _settings[_settings.IndexOf(previous)] = setting;
    }
    public void RefreshLocalDate()
    {
        var date = _localDate();
        if (_currentLocalDate == date) return;
        _currentLocalDate = date;
        NotifyState();
    }
    private void CalendarChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AiCreditBalanceStore.CurrentLocalDate)) RefreshLocalDate();
    }
    private void ParentChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(CanEdit));
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(Settings), nameof(IsLoaded), nameof(IsLoading), nameof(IsSaving), nameof(IsShuttingDown), nameof(ErrorMessage), nameof(HasError), nameof(CanEdit) }) OnPropertyChanged(name);
        ReloadCommand.NotifyCanExecuteChanged();
    }

    public Task ShutdownAsync() => _shutdownTask ??= ShutdownCoreAsync();
    private async Task ShutdownCoreAsync()
    {
        Task[] pending;
        lock (_pendingLock)
        {
            _isShuttingDown = true;
            _service.Completed -= DownloadCompleted;
            _service.StatusChanged -= WatcherStatusChanged;
            pending = _pending.ToArray();
        }
        _service.StopAll();
        NotifyState();
        await Task.WhenAll(pending);
        await _operations.WaitAsync();
        try { Dispose(); }
        finally { _operations.Release(); }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _isShuttingDown = true;
        _disposed = true;
        _service.Completed -= DownloadCompleted;
        _service.StatusChanged -= WatcherStatusChanged;
        _service.Dispose();
        _sessions.Clear();
        _accounts.PropertyChanged -= ParentChanged;
        _accounts.AiServices.PropertyChanged -= ParentChanged;
        _accounts.AiCredits.PropertyChanged -= CalendarChanged;
    }
}
