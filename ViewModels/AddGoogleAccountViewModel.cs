using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public class AddGoogleAccountViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid? _editingId;
    protected AccountStore Store => _store;
    private string _email = string.Empty;
    private string _displayName = string.Empty;
    private string _notes = string.Empty;
    private string _saveError = string.Empty;
    private bool _isSaving;

    public AddGoogleAccountViewModel(AccountStore store) : this(store, null) { }

    protected AddGoogleAccountViewModel(AccountStore store, Models.GoogleAccount? existing)
    {
        _store = store;
        _editingId = existing?.Id;
        _email = existing?.Email ?? string.Empty;
        _displayName = existing?.DisplayName ?? string.Empty;
        _notes = existing?.Notes ?? string.Empty;
        SaveCommand = new AsyncRelayCommand(SaveAsync, CanSave);
        _store.PropertyChanged += StorePropertyChanged;
    }

    public event EventHandler? Saved;
    public AsyncRelayCommand SaveCommand { get; }
    public string Email
    {
        get => _email;
        set { if (SetProperty(ref _email, value)) ValidateChanges(); }
    }
    public string DisplayName
    {
        get => _displayName;
        set { if (SetProperty(ref _displayName, value)) ValidateChanges(); }
    }
    public string Notes
    {
        get => _notes;
        set { if (SetProperty(ref _notes, value)) ValidateChanges(); }
    }
    public bool IsSaving => _isSaving;
    public bool CanClose => !IsSaving;
    public bool CanEdit => !IsSaving;
    public string SaveButtonText => IsSaving ? "Saving…" : "Save";
    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public string ValidationMessage => _saveError.Length > 0 ? _saveError : Email.Length == 0
        ? string.Empty : EmailValidationMessage() ?? string.Empty;

    private string? EmailValidationMessage() => AccountInputValidation.ValidateEmail(Email)
        ?? (_store.ContainsEmail(Email, _editingId) ? "This email address has already been added." : null);

    private bool CanSave() => !IsSaving && _store.CanAddAccount && EmailValidationMessage() is null;

    private void ValidateChanges()
    {
        _saveError = string.Empty;
        NotifyValidation();
        EditorChanged();
    }

    protected virtual void EditorChanged() { }
    protected virtual void EditorStateChanged() { }
    protected virtual Task PersistAsync() => _store.AddAsync(Email, DisplayName, Notes);

    protected void SetEditorError(string message)
    {
        _saveError = message;
        NotifyValidation();
    }

    private void StorePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => NotifyValidation();

    private void NotifyValidation()
    {
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(HasValidationMessage));
        SaveCommand.NotifyCanExecuteChanged();
    }

    private async Task SaveAsync()
    {
        _isSaving = true;
        NotifySaving();
        var saved = false;
        try
        {
            await PersistAsync();
            saved = true;
        }
        catch (AccountRepositoryException exception)
        {
            _saveError = exception.Message;
            NotifyValidation();
        }
        finally
        {
            _isSaving = false;
            NotifySaving();
        }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }

    private void NotifySaving()
    {
        OnPropertyChanged(nameof(IsSaving));
        OnPropertyChanged(nameof(CanClose));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(SaveButtonText));
        SaveCommand.NotifyCanExecuteChanged();
        EditorStateChanged();
    }

    public void Dispose() => _store.PropertyChanged -= StorePropertyChanged;
}
