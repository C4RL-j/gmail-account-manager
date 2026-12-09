namespace GoogleAccountManager.Models;

public sealed record AiCreditBalance(
    Guid AiServiceAccountId,
    decimal? RemainingAmount,
    decimal? TotalAllowance,
    string BalanceUnit,
    string BalanceStatus,
    DateTime? LastManualBalanceUpdateUtc,
    DateTime UpdatedAtUtc,
    int DailyGenerationCount,
    DateOnly? DailyCountDateLocal,
    bool BalanceMayBeOutdated = false);
