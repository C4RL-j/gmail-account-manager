using GoogleAccountManager.Models;

namespace GoogleAccountManager.Services;

public interface IAiDownloadMonitoringRepository
{
    IReadOnlyList<AiDownloadMonitoring> Load();

    AiDownloadMonitoring SaveSettings(Guid aiServiceAccountId, bool enabled, string? folder, DateTime utcNow);

    AiDownloadMonitoring? IncrementDownload(Guid aiServiceAccountId, string expectedFolder, DateOnly localDate, DateTime utcNow);
}
