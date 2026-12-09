using System.Net.Mail;

namespace GoogleAccountManager.Services;

public static class AccountInputValidation
{
    public static string? ValidateEmail(string? email)
    {
        var value = email?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return "Enter an email address.";
        }

        if (value.Any(char.IsWhiteSpace)
            || !MailAddress.TryCreate(value, out var parsed)
            || !string.Equals(parsed.Address, value, StringComparison.Ordinal)
            || parsed.DisplayName.Length > 0
            || !parsed.Host.Contains('.', StringComparison.Ordinal)
            || parsed.Host.StartsWith('.')
            || parsed.Host.EndsWith('.')
            || parsed.Host.Contains("..", StringComparison.Ordinal))
        {
            return "Enter a valid email address, such as name@gmail.com.";
        }

        return null;
    }

    public static string? NormalizeOptional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
