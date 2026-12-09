using GoogleAccountManager.Models;

namespace GoogleAccountManager.Services;

internal static class AiCreditBalanceCalculator
{
    public static AiCreditBalance SetBalance(AiCreditBalance original, decimal? remaining, decimal? total,
        string unit, DateTime utcNow)
    {
        RequireUtc(utcNow);
        var normalizedUnit = AiCreditInputValidation.NormalizeUnit(unit)
            ?? throw new AccountRepositoryException("Choose Credits or Generations as the balance unit.");
        Validate(remaining, normalizedUnit, "Remaining amount");
        Validate(total, normalizedUnit, "Total allowance");
        return original with
        {
            RemainingAmount = remaining,
            TotalAllowance = total,
            BalanceUnit = normalizedUnit,
            BalanceStatus = remaining is null ? "Unknown" : "ManuallyEntered",
            LastManualBalanceUpdateUtc = remaining is null ? null : utcNow,
            UpdatedAtUtc = utcNow,
            BalanceMayBeOutdated = false
        };
    }

    public static AiCreditBalance RecordGeneration(AiCreditBalance original, decimal? consumed,
        DateOnly localDate, DateTime utcNow)
    {
        RequireUtc(utcNow);
        Validate(consumed, original.BalanceUnit, "Consumed amount");
        if (consumed is { } cost && original.RemainingAmount is { } remaining && cost > remaining)
            throw new AccountRepositoryException("The consumed amount exceeds the known remaining balance. Correct the balance before recording this generation.");

        var dailyCount = original.DailyCountDateLocal == localDate ? original.DailyGenerationCount : 0;
        if (dailyCount == int.MaxValue)
            throw new AccountRepositoryException("Today's generation count is too large to increase. The saved balance and count have been preserved.");

        var canEstimate = consumed is not null && original.RemainingAmount is not null;
        return original with
        {
            RemainingAmount = canEstimate ? original.RemainingAmount - consumed : original.RemainingAmount,
            BalanceStatus = canEstimate ? "Estimated" : original.BalanceStatus,
            UpdatedAtUtc = utcNow,
            DailyGenerationCount = dailyCount + 1,
            DailyCountDateLocal = localDate,
            BalanceMayBeOutdated = original.BalanceMayBeOutdated || (consumed is null && original.RemainingAmount is not null)
        };
    }

    private static void Validate(decimal? value, string unit, string fieldName)
    {
        if (AiCreditInputValidation.ValidateAmount(value, unit, fieldName) is { } error)
            throw new AccountRepositoryException(error);
    }

    private static void RequireUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new AccountRepositoryException("The balance update time is unavailable. Close the dialog and try again.");
    }
}
