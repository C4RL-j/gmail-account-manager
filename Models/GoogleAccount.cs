using System.Globalization;

namespace GoogleAccountManager.Models;

public sealed record GoogleAccount(
    Guid Id,
    string Email,
    string? DisplayName,
    string? Notes,
    DateTime CreatedAtUtc,
    string? AvatarPath = null,
    string? BrowserType = null,
    string? BrowserProfileDirectory = null)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(DisplayName)
        ? Email.Split('@')[0]
        : DisplayName;

    public string Initials
    {
        get
        {
            var words = DisplayLabel.Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                return "?";
            }

            var first = StringInfo.GetNextTextElement(words[0]);
            var second = words.Length > 1 ? StringInfo.GetNextTextElement(words[^1]) : string.Empty;
            return (first + second).ToUpperInvariant();
        }
    }
}
