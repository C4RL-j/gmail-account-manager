namespace GoogleAccountManager.Models;

public sealed record AiServiceAccount(
    Guid Id,
    Guid GoogleAccountId,
    string ServiceType,
    string? DisplayLabel,
    DateTime CreatedAtUtc);
