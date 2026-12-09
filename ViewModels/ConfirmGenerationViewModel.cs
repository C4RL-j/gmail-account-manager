using System.ComponentModel;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class ConfirmGenerationViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _id;
    private readonly AiCreditPresentationViewModel _presentation;
    private string _consumptionText = string.Empty;
    private string _saveError = string.Empty;
    private bool _isSaving;

    public ConfirmGenerationViewModel(AccountStore store, Guid aiAccountId)
    {
        _store = store; _id = aiAccountId;
        _presentation = new AiCreditPresentationViewModel(store, aiAccountId, null);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanEdit && _store.AiCredits.CanWrite && InputError() is null);
        store.AiCredits.PropertyChanged += StateChanged;
        store.AiServices.PropertyChanged += StateChanged;
    }

    public event EventHandler? Saved;
    public string ServiceName => AiServiceDefinitions.Find(_store.AiServices.Find(_id)?.ServiceType)?.DisplayName ?? "AI service";
    public string AccountLabel => _store.Accounts.FirstOrDefault(account => account.Id == _store.AiServices.Find(_id)?.GoogleAccountId)
        is { } account ? $"{account.DisplayLabel} · {account.Email}" : "Account unavailable";
    public string ConsumptionText { get => _consumptionText; set { if (SetProperty(ref _consumptionText, value)) { _saveError = string.Empty; NotifyState(); } } }
    public string ConsumptionUnitDisplay => _store.AiCredits.Find(_id)?.BalanceUnit ?? "Credits";
    public string BalanceDisplay => _presentation.BalanceDisplay;
    public string WarningMessage => _store.AiCredits.Find(_id)?.RemainingAmount is null
        ? "The remaining balance is unknown and will stay unknown. Confirming only records a successful video in today's counter."
        : string.IsNullOrWhiteSpace(ConsumptionText)
            ? "No cost entered. Only today's counter will change; the remaining balance may be outdated."
            : "The entered cost will be subtracted from the saved balance. The result is an estimate, not a website-verified balance.";
    public bool IsSaving => _isSaving;
    public bool CanEdit => !IsSaving;
    public bool CanClose => !IsSaving;
    public string SaveButtonText => IsSaving ? "Saving…" : "Confirm Successful Generation";
    public string ValidationMessage => _saveError.Length > 0 ? _saveError : InputError() ?? string.Empty;
    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public AsyncRelayCommand SaveCommand { get; }

    private string? InputError()
    {
        if (_store.AiServices.Find(_id) is null) return "This AI service account is no longer available.";
        if (!AiCreditInputValidation.TryParseAmount(ConsumptionText, ConsumptionUnitDisplay, out var consumed, out var error)) return error;
        return consumed is { } amount && _store.AiCredits.Find(_id)?.RemainingAmount is { } remaining && amount > remaining
            ? "The consumed amount exceeds the remaining balance. Correct the balance before marking this video." : null;
    }
    private async Task SaveAsync()
    {
        AiCreditInputValidation.TryParseAmount(ConsumptionText, ConsumptionUnitDisplay, out var consumed, out _);
        _isSaving = true; _saveError = string.Empty; NotifyState();
        var saved = false;
        try { await _store.AiCredits.RecordGenerationAsync(_id, consumed); saved = true; }
        catch (AccountRepositoryException exception) { _saveError = exception.Message; }
        finally { _isSaving = false; NotifyState(); }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }
    private void StateChanged(object? sender, PropertyChangedEventArgs e) => NotifyState();
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(IsSaving), nameof(CanEdit), nameof(CanClose), nameof(SaveButtonText), nameof(BalanceDisplay), nameof(ConsumptionUnitDisplay), nameof(WarningMessage), nameof(ValidationMessage), nameof(HasValidationMessage) }) OnPropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.AiCredits.PropertyChanged -= StateChanged;
        _store.AiServices.PropertyChanged -= StateChanged;
        _presentation.Dispose();
    }
}
