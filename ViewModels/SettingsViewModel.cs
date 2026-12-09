using System.Reflection;

namespace GoogleAccountManager.ViewModels;

public sealed class SettingsViewModel : PageViewModel
{
    public SettingsViewModel()
        : base("Settings", "Application information and appearance.")
    {
        var informationalVersion = typeof(SettingsViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        var displayVersion = informationalVersion?.Split('+', 2)[0].Trim();
        Version = string.IsNullOrWhiteSpace(displayVersion) ? "0.1.0" : displayVersion;
    }

    public string ApplicationName => "Google Account Manager";

    public string Version { get; }
}
