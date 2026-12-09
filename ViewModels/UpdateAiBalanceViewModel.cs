using System.ComponentModel;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class UpdateAiBalanceViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _id;
    private string _remainingAmountText;
    private string _totalAllowanceText;
    private string _selectedUnit;
    private string _saveError = string.Empty;
    private bool _isSaving;

    public UpdateAiBalanceViewModel(AccountStore store, Guid aiAccountId)
    {
        _store = store;
        _id = aiAccountId;
        var balance = store.AiCredits.Find(aiAccountId);
        _remainingAmountText = balance?.RemainingAmount is { } remaining ? AiCreditPresentationViewModel.Format(remaining) : string.Empty;
        _totalAllowanceText = balance?.TotalAllowance is { } total ? AiCreditPresentationViewModel.Format(total) : string.Empty;
        _selectedUnit = balance?.BalanceUnit ?? "Credits";
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanEdit && _store.AiCredits.CanWrite && InputError() is null);
        ClearBalanceCommand = new RelayCommand(() => { RemainingAmountText = string.Empty; TotalAllowanceText = string.Empty; }, () => CanClearBalance);
        store.AiCredits.PropertyChanged += StateChanged;
        store.AiServices.PropertyChanged += StateChanged;
    }

    public event EventHandler? Saved;
    public string ServiceName => AiServiceDefinitions.Find(_store.AiServices.Find(_id)?.ServiceType)?.DisplayName ?? "AI service";
    public string AccountLabel => _store.Accounts.FirstOrDefault(account => account.Id == _store.AiServices.Find(_id)?.GoogleAccountId)
        is { } parent ? $"{parent.DisplayLabel} · {parent.Email}" : "Account unavailable";
    public IReadOnlyList<string> Units => AiCreditInputValidation.Units;
    public string RemainingAmountText { get => _remainingAmountText; set { if (SetProperty(ref _remainingAmountText, value)) Edited(); } }
    public string TotalAllowanceText { get => _totalAllowanceText; set { if (SetProperty(ref _totalAllowanceText, value)) Edited(); } }
    public string SelectedUnit { get => _selectedUnit; set { if (SetProperty(ref _selectedUnit, value)) Edited(); } }
    public bool IsSaving => _isSaving;
    public bool CanEdit => !IsSaving;
    public bool CanClose => !IsSaving;
    public bool CanClearBalance => CanEdit && (!string.IsNullOrWhiteSpace(RemainingAmountText) || !string.IsNullOrWhiteSpace(TotalAllowanceText));
    public string SaveButtonText => IsSaving ? "Saving…" : "Save Changes";
    public string ValidationMessage => _saveError.Length > 0 ? _saveError : InputError() ?? string.Empty;
    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand ClearBalanceCommand { get; }

    private string? InputError()
    {
        if (_store.AiServices.Find(_id) is null) return "This AI service account is no longer available.";
        if (AiCreditInputValidation.NormalizeUnit(SelectedUnit) is null) return "Choose Credits or Generations.";
        if (!AiCreditInputValidation.TryParseAmount(RemainingAmountText, SelectedUnit, out _, out var remainingError)) return remainingError;
        return !AiCreditInputValidation.TryParseAmount(TotalAllowanceText, SelectedUnit, out _, out var totalError) ? totalError : null;
    }
    private async Task SaveAsync()
    {
        AiCreditInputValidation.TryParseAmount(RemainingAmountText, SelectedUnit, out var remaining, out _);
        AiCreditInputValidation.TryParseAmount(TotalAllowanceText, SelectedUnit, out var total, out _);
        _isSaving = true; _saveError = string.Empty; NotifyState();
        var saved = false;
        try { await _store.AiCredits.UpdateBalanceAsync(_id, remaining, total, SelectedUnit); saved = true; }
        catch (AccountRepositoryException exception) { _saveError = exception.Message; }
        finally { _isSaving = false; NotifyState(); }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }
    private void Edited() { _saveError = string.Empty; NotifyState(); }
    private void StateChanged(object? sender, PropertyChangedEventArgs e) => NotifyState();
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(IsSaving), nameof(CanEdit), nameof(CanClose), nameof(CanClearBalance), nameof(SaveButtonText), nameof(ValidationMessage), nameof(HasValidationMessage) }) OnPropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged(); ClearBalanceCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.AiCredits.PropertyChanged -= StateChanged;
        _store.AiServices.PropertyChanged -= StateChanged;
    }
}
