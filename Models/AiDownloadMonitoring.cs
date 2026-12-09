namespace GoogleAccountManager.Models;

public sealed record AiDownloadMonitoring(
    Guid AiServiceAccountId,
    bool Enabled,
    string? FolderPath,
    int DailyDownloadCount,
    DateOnly? DailyCountDateLocal,
    DateTime UpdatedAtUtc);
