using System.ComponentModel;
using System.Globalization;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

/// <summary>One presentation of shared manual balance state, reused by rows and details.</summary>
public sealed class AiCreditPresentationViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly Guid _id;
    public AiCreditPresentationViewModel(AccountStore store, Guid id, IAccountDialogService? dialogs)
    {
        _store = store;
        _id = id;
        UpdateBalanceCommand = new RelayCommand(() => dialogs?.ShowUpdateAiBalanceDialog(id), () => dialogs is not null && CanTrack);
        MarkGeneratedCommand = new RelayCommand(() => dialogs?.ShowConfirmGenerationDialog(id), () => dialogs is not null && CanTrack);
        store.AiCredits.PropertyChanged += Changed;
        store.AiServices.PropertyChanged += Changed;
    }
    private Models.AiCreditBalance? Balance => _store.AiCredits.Find(_id);
    public bool CanTrack => _store.AiCredits.CanWrite && _store.AiServices.Find(_id) is not null && Balance is not null;
    public string BalanceUnitDisplay => Balance?.BalanceUnit ?? "Credits";
    public string BalanceDisplay => Balance is null && _store.AiCredits.HasError ? "Balance unavailable — Try again"
        : Balance is null && (!_store.AiCredits.IsLoaded || _store.AiCredits.IsLoading) ? "Loading balance…"
        : Balance?.RemainingAmount is not { } amount
        ? "Unknown — Balance not configured"
        : $"{Format(amount)}{(Balance.TotalAllowance is { } total ? $" / {Format(total)}" : string.Empty)} {BalanceUnitDisplay.ToLowerInvariant()}";
    public string BalanceStatusDisplay => Balance?.BalanceStatus switch
    {
        "ManuallyEntered" => "Manually Entered", "Estimated" => "Estimated", _ => "Unknown"
    };
    public string LastManualUpdateDisplay => Balance?.LastManualBalanceUpdateUtc is { } date
        ? $"Last manual update: {date.ToLocalTime():g}" : "No manual balance update";
    public int TodayGenerationCount => _store.AiCredits.CountToday(_id);
    public bool HasProgress => Balance is { RemainingAmount: not null, TotalAllowance: > 0 };
    public double ProgressValue => !HasProgress ? 0 : Balance!.RemainingAmount!.Value >= Balance.TotalAllowance!.Value
        ? 100 : (double)(Balance.RemainingAmount.Value / Balance.TotalAllowance.Value * 100);
    public bool HasFreshnessWarning => _store.AiCredits.HasError || Balance?.BalanceMayBeOutdated == true;
    public string BalanceFreshnessMessage => _store.AiCredits.HasError ? _store.AiCredits.ErrorMessage
        : Balance?.BalanceMayBeOutdated == true ? "Balance may be outdated. A video was marked without a known cost; check and update the balance." : string.Empty;
    public RelayCommand UpdateBalanceCommand { get; }
    public RelayCommand MarkGeneratedCommand { get; }
    internal static string Format(decimal amount) => amount.ToString("0.##", CultureInfo.InvariantCulture);

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var name in new[] { nameof(CanTrack), nameof(BalanceUnitDisplay), nameof(BalanceDisplay), nameof(BalanceStatusDisplay), nameof(LastManualUpdateDisplay), nameof(TodayGenerationCount), nameof(HasProgress), nameof(ProgressValue), nameof(HasFreshnessWarning), nameof(BalanceFreshnessMessage) }) OnPropertyChanged(name);
        UpdateBalanceCommand.NotifyCanExecuteChanged(); MarkGeneratedCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        _store.AiCredits.PropertyChanged -= Changed;
        _store.AiServices.PropertyChanged -= Changed;
    }
}
