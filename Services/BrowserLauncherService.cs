using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;

namespace GoogleAccountManager.Services;

/// <summary>Launches a currently installed browser into one verified existing profile, on explicit user action.</summary>
public sealed class BrowserLauncherService
{
    private readonly BrowserProfileService _profiles;
    private readonly Action<ProcessStartInfo> _startProcess;

    public BrowserLauncherService(BrowserProfileService profiles, Action<ProcessStartInfo>? startProcess = null)
    {
        _profiles = profiles;
        _startProcess = startProcess ?? StartProcess;
    }

    public void Launch(string browserType, string profileDirectory) => Launch(browserType, profileDirectory, null);

    public void Launch(string browserType, string profileDirectory, string? profileUrl)
    {
        if (profileUrl is not null && SocialProfileInputValidation.ValidateUrl(profileUrl) is { } validationError)
            throw new BrowserProfileException(validationError);

        var profile = _profiles.Resolve(browserType, profileDirectory);
        if (profile is null)
            throw new BrowserProfileException("The assigned browser or profile is no longer available. Choose an installed browser profile and try again.");

        var startInfo = new ProcessStartInfo
        {
            FileName = profile.ExecutablePath,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add("--profile-directory=" + profile.ProfileDirectory);
        startInfo.ArgumentList.Add("--new-window");
        if (profileUrl is not null)
            startInfo.ArgumentList.Add(profileUrl.Trim());

        try { _startProcess(startInfo); }
        catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException
            or SecurityException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            throw new BrowserProfileException("Could not open the assigned browser profile. Check that the browser is available and try again.", exception);
        }
    }

    private static void StartProcess(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo);
        if (process is null)
            throw new BrowserProfileException("The assigned browser could not be started. Try opening it manually and then try again.");
    }
}
