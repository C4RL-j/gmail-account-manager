using System.ComponentModel;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class DownloadMonitoringSettingsViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _id;
    private readonly IAccountDialogService? _dialogs;
    private bool _isEditing;
    private string _errorMessage = string.Empty;

    public DownloadMonitoringSettingsViewModel(AccountStore store, Guid id, IAccountDialogService? dialogs)
    {
        _store = store; _id = id; _dialogs = dialogs;
        ToggleMonitoringCommand = new AsyncRelayCommand(ToggleAsync, () => CanEdit && dialogs is not null);
        SelectFolderCommand = new AsyncRelayCommand(SelectFolderAsync, () => CanEdit && dialogs is not null);
        RestartCommand = new AsyncRelayCommand(RestartAsync, () => !_isEditing && !_store.Downloads.IsLoading && !_store.Downloads.IsSaving && !_store.Downloads.IsShuttingDown);
        store.Downloads.PropertyChanged += Changed;
        store.AiServices.PropertyChanged += Changed;
    }

    private Models.AiDownloadMonitoring? Setting => _store.Downloads.Find(_id);
    public bool Enabled => Setting?.Enabled == true;
    public bool IsEnabled => Enabled;
    public bool HasFolder => !string.IsNullOrEmpty(Setting?.FolderPath);
    public string FolderDisplay => Setting?.FolderPath ?? "No folder selected";
    public string StatusText => _store.Downloads.Status(_id);
    public bool IsMonitoring => Enabled && StatusText == "Monitoring";
    public int DownloadsToday => _store.Downloads.CountToday(_id);
    public bool CanEdit => !_isEditing && _store.Downloads.CanEdit && Setting is not null && _store.AiServices.Find(_id) is not null;
    public string ErrorMessage => _errorMessage.Length > 0 ? _errorMessage : _store.Downloads.HasError
        ? _store.Downloads.ErrorMessage : _store.Downloads.RuntimeError(_id) ?? string.Empty;
    public bool HasError => ErrorMessage.Length > 0;
    public AsyncRelayCommand ToggleMonitoringCommand { get; }
    public AsyncRelayCommand SelectFolderCommand { get; }
    public AsyncRelayCommand RestartCommand { get; }

    private async Task ToggleAsync()
    {
        _isEditing = true; _errorMessage = string.Empty; NotifyState();
        try
        {
            var folder = Setting?.FolderPath;
            if (!Enabled && folder is null)
            {
                folder = _dialogs!.SelectDownloadFolder();
                if (folder is null) return;
            }
            await _store.Downloads.SaveSettingsAsync(_id, !Enabled, folder);
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isEditing = false; NotifyState(); }
    }
    private async Task SelectFolderAsync()
    {
        _isEditing = true; _errorMessage = string.Empty; NotifyState();
        try
        {
            var folder = _dialogs!.SelectDownloadFolder(Setting?.FolderPath);
            if (folder is null) return;
            await _store.Downloads.SaveSettingsAsync(_id, Enabled, folder);
        }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isEditing = false; NotifyState(); }
    }
    private async Task RestartAsync()
    {
        _isEditing = true; _errorMessage = string.Empty; NotifyState();
        try { await _store.Downloads.RestartAsync(_id); }
        catch (AccountRepositoryException exception) { _errorMessage = exception.Message; }
        finally { _isEditing = false; NotifyState(); }
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => NotifyState();
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(Enabled), nameof(IsEnabled), nameof(HasFolder), nameof(FolderDisplay), nameof(StatusText), nameof(IsMonitoring), nameof(DownloadsToday), nameof(CanEdit), nameof(ErrorMessage), nameof(HasError) }) OnPropertyChanged(name);
        ToggleMonitoringCommand.NotifyCanExecuteChanged(); SelectFolderCommand.NotifyCanExecuteChanged(); RestartCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.Downloads.PropertyChanged -= Changed;
        _store.AiServices.PropertyChanged -= Changed;
    }
}
