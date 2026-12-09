namespace GoogleAccountManager.Models;

public sealed record SocialProfile(
    Guid Id,
    Guid GoogleAccountId,
    string Platform,
    string ProfileName,
    string? Username,
    string ProfileUrl,
    string? Notes,
    DateTime CreatedAtUtc,
    string? AvatarPath = null);
