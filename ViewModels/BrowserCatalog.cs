using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

/// <summary>A snapshot refreshed at startup, on activation, and on explicit detection requests. No polling.</summary>
public sealed class BrowserCatalog : ObservableObject
{
    private Task? _refreshTask;
    private IReadOnlyList<BrowserProfileInfo> _profiles = Array.Empty<BrowserProfileInfo>();
    private bool _isRefreshing;
    private string _errorMessage = string.Empty;

    public BrowserCatalog(BrowserProfileService? detection = null, BrowserLauncherService? launcher = null)
    {
        Detection = detection ?? new BrowserProfileService();
        Launcher = launcher ?? new BrowserLauncherService(Detection);
    }

    public BrowserProfileService Detection { get; }
    public BrowserLauncherService Launcher { get; }
    public IReadOnlyList<BrowserProfileInfo> Profiles => _profiles;
    public bool IsRefreshing => _isRefreshing;
    public string ErrorMessage => _errorMessage;

    public Task RefreshAsync() => _refreshTask is { IsCompleted: false } ? _refreshTask : _refreshTask = RefreshCoreAsync();

    private async Task RefreshCoreAsync()
    {
        _isRefreshing = true;
        OnPropertyChanged(nameof(IsRefreshing));
        _errorMessage = string.Empty;
        try { _profiles = await Task.Run(Detection.DetectProfiles); }
        catch (AccountRepositoryException exception) { _profiles = Array.Empty<BrowserProfileInfo>(); _errorMessage = exception.Message; }
        finally
        {
            _isRefreshing = false;
            OnPropertyChanged(nameof(Profiles));
            OnPropertyChanged(nameof(ErrorMessage));
            OnPropertyChanged(nameof(IsRefreshing));
        }
    }

    public BrowserProfileInfo? Find(GoogleAccount account) => Profiles.FirstOrDefault(profile =>
        string.Equals(profile.BrowserType.ToString(), account.BrowserType, StringComparison.OrdinalIgnoreCase)
        && string.Equals(profile.ProfileDirectory, account.BrowserProfileDirectory, StringComparison.OrdinalIgnoreCase));

    public static string BrowserName(string? type) => type?.ToUpperInvariant() switch
    {
        "BRAVE" => "Brave Browser", "CHROME" => "Google Chrome", "EDGE" => "Microsoft Edge", _ => "Unknown browser"
    };
}
