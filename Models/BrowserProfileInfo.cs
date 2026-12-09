namespace GoogleAccountManager.Models;

public sealed record BrowserProfileInfo(
    BrowserKind BrowserType,
    string BrowserName,
    string ProfileDirectory,
    string DisplayName,
    string UserDataDirectory,
    string ExecutablePath);
