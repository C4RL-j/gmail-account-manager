using System.IO;
using System.Security;
using System.Text.Json;
using System.Text.RegularExpressions;
using GoogleAccountManager.Models;

namespace GoogleAccountManager.Services;

/// <summary>Discovers existing Chromium profile folders using installation paths and Local State names only.</summary>
public sealed class BrowserProfileService
{
    private const int MaximumMetadataBytes = 16 * 1024 * 1024;
    private static readonly Regex ProfileFolderPattern = new(@"\A(?:Default|Profile [0-9]+)\z", RegexOptions.CultureInvariant);
    private readonly string? _localAppData;
    private readonly string?[] _installationRoots;

    public BrowserProfileService(string? localAppData = null, string? programFiles = null, string? programFilesX86 = null)
    {
        _localAppData = NormalizeRoot(localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        _installationRoots = new[]
        {
            _localAppData,
            NormalizeRoot(programFiles ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
            NormalizeRoot(programFilesX86 ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86))
        };
    }

    public IReadOnlyList<BrowserProfileInfo> DetectProfiles()
    {
        var profiles = new List<BrowserProfileInfo>();
        foreach (var kind in Enum.GetValues<BrowserKind>())
            profiles.AddRange(DetectProfiles(kind));
        return profiles.AsReadOnly();
    }

    public BrowserProfileInfo? Resolve(string? browserType, string? profileDirectory)
    {
        if (!TryGetBrowserKind(browserType, out var kind) || !IsProfileFolder(profileDirectory)) return null;
        return DetectProfiles(kind).FirstOrDefault(profile =>
            string.Equals(profile.ProfileDirectory, profileDirectory, StringComparison.OrdinalIgnoreCase));
    }

    public string? ResolveExecutable(BrowserKind kind)
    {
        var definition = GetDefinition(kind);
        if (definition is null) return null;

        foreach (var root in _installationRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (root is null) continue;
            var path = Path.Combine(root, definition.Value.VendorDirectory, definition.Value.BrowserDirectory,
                "Application", definition.Value.ExecutableName);
            if (File.Exists(path) && IsSafeExistingPath(root, path)) return path;
        }

        return null;
    }

    private IReadOnlyList<BrowserProfileInfo> DetectProfiles(BrowserKind kind)
    {
        var definition = GetDefinition(kind);
        var executable = ResolveExecutable(kind);
        if (definition is null || executable is null || _localAppData is null) return [];

        var userDataDirectory = Path.Combine(_localAppData, definition.Value.VendorDirectory,
            definition.Value.BrowserDirectory, "User Data");
        if (!Directory.Exists(userDataDirectory) || !IsSafeExistingPath(_localAppData, userDataDirectory)) return [];

        var names = ReadProfileNames(userDataDirectory);
        string[] directories;
        try { directories = Directory.GetDirectories(userDataDirectory, "*", SearchOption.TopDirectoryOnly); }
        catch (Exception exception) when (IsMetadataError(exception)) { return []; }

        var results = new List<BrowserProfileInfo>();
        foreach (var directory in directories)
        {
            var folder = Path.GetFileName(directory);
            if (!IsProfileFolder(folder) || !IsSafeExistingPath(userDataDirectory, directory)) continue;

            var hasCachedName = names.TryGetValue(folder, out var displayName);
            var preferencesPath = Path.Combine(directory, "Preferences");
            // Preferences is an existence check only; its contents are never read.
            if (!hasCachedName && !(File.Exists(preferencesPath) && IsSafeExistingPath(directory, preferencesPath))) continue;

            results.Add(new BrowserProfileInfo(kind, definition.Value.Name, folder,
                displayName ?? folder, userDataDirectory, executable));
        }

        return results.OrderBy(profile => profile.ProfileDirectory == "Default" ? 0 : 1)
            .ThenBy(profile => profile.ProfileDirectory, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static Dictionary<string, string> ReadProfileNames(string userDataDirectory)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(userDataDirectory, "Local State");
        if (!File.Exists(path) || !IsSafeExistingPath(userDataDirectory, path)) return names;

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaximumMetadataBytes) return names;
            using var bounded = new MemoryStream();
            var buffer = new byte[8192];
            int bytesRead;
            while ((bytesRead = stream.Read(buffer)) > 0)
            {
                if (bounded.Length + bytesRead > MaximumMetadataBytes) return names;
                bounded.Write(buffer, 0, bytesRead);
            }

            bounded.Position = 0;
            using var document = JsonDocument.Parse(bounded, new JsonDocumentOptions { MaxDepth = 32 });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("profile", out var profile)
                || profile.ValueKind != JsonValueKind.Object
                || !profile.TryGetProperty("info_cache", out var cache)
                || cache.ValueKind != JsonValueKind.Object)
                return names;

            foreach (var entry in cache.EnumerateObject())
            {
                if (!IsProfileFolder(entry.Name) || entry.Value.ValueKind != JsonValueKind.Object) continue;
                var name = entry.Value.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
                    ? nameElement.GetString()?.Trim() : null;
                names[entry.Name] = string.IsNullOrEmpty(name) || name.Length > 256 ? entry.Name : name;
            }
        }
        catch (Exception exception) when (IsMetadataError(exception) || exception is JsonException)
        {
            // Browsers may replace this metadata while running; valid folders remain discoverable below.
            names.Clear();
        }

        return names;
    }

    private static bool IsProfileFolder(string? folder) => folder is not null && ProfileFolderPattern.IsMatch(folder);

    private static bool IsSafeExistingPath(string root, string candidate)
    {
        try
        {
            var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            var fullPath = Path.GetFullPath(candidate);
            var relative = Path.GetRelativePath(fullRoot, fullPath);
            if (Path.IsPathRooted(relative) || relative == ".."
                || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return false;
            if ((File.GetAttributes(fullRoot) & FileAttributes.ReparsePoint) != 0) return false;

            var current = fullRoot;
            foreach (var segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                if (segment == ".") continue;
                current = Path.Combine(current, segment);
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
            }
            return true;
        }
        catch (Exception exception) when (IsMetadataError(exception)) { return false; }
    }

    private static string? NormalizeRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root)) return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)); }
        catch (Exception exception) when (IsMetadataError(exception)) { return null; }
    }

    private static bool TryGetBrowserKind(string? value, out BrowserKind kind)
    {
        foreach (var candidate in Enum.GetValues<BrowserKind>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                kind = candidate;
                return true;
            }
        }
        kind = default;
        return false;
    }

    private static (string Name, string VendorDirectory, string BrowserDirectory, string ExecutableName)? GetDefinition(BrowserKind kind) => kind switch
    {
        BrowserKind.Brave => ("Brave", "BraveSoftware", "Brave-Browser", "brave.exe"),
        BrowserKind.Chrome => ("Chrome", "Google", "Chrome", "chrome.exe"),
        BrowserKind.Edge => ("Edge", "Microsoft", "Edge", "msedge.exe"),
        _ => null
    };

    private static bool IsMetadataError(Exception exception) => exception is IOException
        or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;
}
