using GoogleAccountManager.Models;

namespace GoogleAccountManager.Services;

public interface IAiCreditBalanceRepository
{
    IReadOnlyList<AiCreditBalance> Load();

    AiCreditBalance SetBalance(Guid aiServiceAccountId, decimal? remaining, decimal? total, string unit, DateTime utcNow);

    AiCreditBalance RecordGeneration(Guid aiServiceAccountId, decimal? consumed, DateOnly localDate, DateTime utcNow);
}
