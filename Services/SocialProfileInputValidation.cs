namespace GoogleAccountManager.Services;

public static class SocialProfileInputValidation
{
    public static IReadOnlyList<string> Platforms { get; } =
        Array.AsReadOnly(new[] { "YouTube", "Facebook", "Instagram", "TikTok", "Other" });

    public static string? NormalizePlatform(string? platform)
    {
        var value = platform?.Trim();
        return Platforms.FirstOrDefault(candidate => string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase));
    }

    public static string? ValidateUrl(string? profileUrl)
    {
        var value = profileUrl?.Trim();
        if (string.IsNullOrEmpty(value))
            return "Enter a profile URL.";

        if (value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character == '\\')
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host)
            || !uri.IsWellFormedOriginalString())
        {
            return "Enter a valid HTTP or HTTPS profile URL, such as https://www.youtube.com/@yourchannel.";
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return "Profile URLs cannot contain a username or password.";

        return null;
    }
}
