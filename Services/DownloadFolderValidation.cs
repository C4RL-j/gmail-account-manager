using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GoogleAccountManager.Services;

/// <summary>Canonical local folder paths for explicit, non-overlapping download assignments.</summary>
public static class DownloadFolderValidation
{
    /// <summary>Normalizes a saved path without requiring the folder to remain available.</summary>
    public static string? NormalizePath(string? path)
    {
        var value = path?.Trim();
        if (string.IsNullOrEmpty(value) || !OperatingSystem.IsWindows()
            || value.StartsWith("\\\\", StringComparison.Ordinal)
            || value.StartsWith("//", StringComparison.Ordinal)
            || value.Any(character => char.IsControl(character) || character is '*' or '?' or '"' or '<' or '>' or '|'))
            return null;

        try
        {
            if (!Path.IsPathFullyQualified(value)) return null;
            foreach (var segment in value.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries).Skip(1))
            {
                if (segment is "." or "..") continue;
                if (segment.EndsWith('.') || segment.EndsWith(' ') || segment.Contains(':')) return null;
            }
            var fullPath = Path.GetFullPath(value);
            var root = Path.GetPathRoot(fullPath);
            if (root is null || root.Length != 3 || !char.IsAsciiLetter(root[0]) || root[1] != ':' || root[2] != '\\')
                return null;
            foreach (var segment in fullPath[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                // Win32 trims these suffixes and accepts alternate data streams, creating ambiguous aliases.
                if (segment.EndsWith('.') || segment.EndsWith(' ') || segment.Contains(':')) return null;
            }
            return Path.TrimEndingDirectorySeparator(fullPath);
        }
        catch (Exception exception) when (IsPathError(exception)) { return null; }
    }

    public static string NormalizeAndValidate(string path)
    {
        var normalized = NormalizePath(path)
            ?? throw new AccountRepositoryException("Choose an existing folder on a local Windows drive. Network, device, and extended paths are not supported.");
        try
        {
            RejectReparseComponents(normalized);
            if ((File.GetAttributes(normalized) & FileAttributes.Directory) == 0)
                throw new AccountRepositoryException("Choose a folder rather than a file.");
            // Query the normalized physical path so short-name and drive aliases cannot bypass overlap checks.
            using var handle = CreateFile("\\\\?\\" + normalized, 0, FileShare.ReadWrite | FileShare.Delete,
                IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            var buffer = new StringBuilder(512);
            var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
            if (length == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (length >= buffer.Capacity)
            {
                buffer = new StringBuilder(checked((int)length + 1));
                length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0 || length >= buffer.Capacity) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            var finalPath = buffer.ToString();
            if (finalPath.StartsWith("\\\\?\\", StringComparison.Ordinal)) finalPath = finalPath[4..];
            var canonical = NormalizePath(finalPath)
                ?? throw new AccountRepositoryException("Choose a folder on a local Windows drive. Network folders are not supported.");
            RejectReparseComponents(canonical);
            // Test directory-list access only. Do not inspect file contents or enumerate subdirectories.
            using var entries = Directory.EnumerateFileSystemEntries(canonical, "*", SearchOption.TopDirectoryOnly).GetEnumerator();
            _ = entries.MoveNext();
            return canonical;
        }
        catch (AccountRepositoryException) { throw; }
        catch (Exception exception) when (IsPathError(exception) || exception is Win32Exception or OverflowException)
        {
            throw new AccountRepositoryException("This download folder is unavailable or cannot be accessed. Choose an existing accessible local folder.", exception);
        }
    }

    public static bool IsOverlapping(string first, string second)
    {
        var left = NormalizePath(first);
        var right = NormalizePath(second);
        if (left is null || right is null) return false;
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
            || left.StartsWith(WithSeparator(right), StringComparison.OrdinalIgnoreCase)
            || right.StartsWith(WithSeparator(left), StringComparison.OrdinalIgnoreCase);
    }

    private static string WithSeparator(string path) => path.EndsWith(Path.DirectorySeparatorChar)
        ? path : path + Path.DirectorySeparatorChar;

    private static void RejectReparseComponents(string path)
    {
        var root = Path.GetPathRoot(path)!;
        var current = root;
        RejectReparse(current);
        foreach (var segment in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            RejectReparse(current);
        }
    }

    private static void RejectReparse(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new AccountRepositoryException("Choose the actual download folder. Symbolic links and junction folders are not supported.");
    }

    private static bool IsPathError(Exception exception) => exception is IOException or UnauthorizedAccessException
        or SecurityException or ArgumentException or NotSupportedException;

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string filename, uint desiredAccess, FileShare shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint length, uint flags);
}
