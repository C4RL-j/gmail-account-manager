using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32.SafeHandles;

namespace GoogleAccountManager.Services;

/// <summary>Opt-in direct-folder filesystem events. Reads filesystem attributes only, never media contents.</summary>
public sealed class DownloadMonitoringService : IDisposable
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".mov", ".webm", ".mkv" };
    private static readonly HashSet<string> TemporaryParts = new(StringComparer.OrdinalIgnoreCase)
        { "crdownload", "part", "partial", "download", "tmp", "temp" };
    private readonly object _sync = new();
    private readonly Dictionary<Guid, WatchSession> _sessions = [];
    private readonly TimeSpan _stabilityInterval;
    private readonly int _stableChecks;
    private bool _disposed;

    public DownloadMonitoringService(TimeSpan? stabilityInterval = null, int stableChecks = 4)
    {
        _stabilityInterval = stabilityInterval ?? TimeSpan.FromMilliseconds(750);
        if (_stabilityInterval <= TimeSpan.Zero || _stabilityInterval > TimeSpan.FromMinutes(1))
            throw new ArgumentOutOfRangeException(nameof(stabilityInterval));
        if (stableChecks < 2) throw new ArgumentOutOfRangeException(nameof(stableChecks));
        _stableChecks = stableChecks;
    }

    // Events run on worker threads. Consumers correlate the session again before committing a count.
    public event Action<Guid, string, Guid>? Completed;
    public event Action<Guid, Guid, string, string?>? StatusChanged;

    public Guid Start(Guid accountId, string folder)
    {
        if (accountId == Guid.Empty) throw new AccountRepositoryException("Choose an AI service account before enabling monitoring.");
        var normalized = DownloadFolderValidation.NormalizePath(folder)
            ?? throw new AccountRepositoryException("Choose an existing folder on a local Windows drive.");
        WatchSession? previous;
        WatchSession session;
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_sessions.TryGetValue(accountId, out previous)
                && string.Equals(previous.Folder, normalized, StringComparison.OrdinalIgnoreCase))
            {
                var existing = previous;
                _ = Task.Run(() => PublishStatus(existing, existing.Ready ? "Monitoring" : "Starting", null));
                return existing.Id;
            }
            if (_sessions.Values.Any(other => other.AccountId != accountId
                && DownloadFolderValidation.IsOverlapping(other.Folder, normalized)))
                throw new AccountRepositoryException("Choose a separate, non-overlapping download folder for each AI service account.");
            session = new WatchSession(accountId, normalized);
            _sessions[accountId] = session;
        }
        if (previous is not null) StopSession(previous);
        PublishStatus(session, "Starting", null);
        _ = Task.Run(() => Initialize(session));
        return session.Id;
    }

    public void Stop(Guid accountId)
    {
        WatchSession? session;
        lock (_sync) _sessions.Remove(accountId, out session);
        if (session is null) return;
        StopSession(session);
        PublishStoppedStatus(session);
    }

    public void StopAll()
    {
        WatchSession[] sessions;
        lock (_sync) { sessions = _sessions.Values.ToArray(); _sessions.Clear(); }
        foreach (var session in sessions) { StopSession(session); PublishStoppedStatus(session); }
    }

    public void Dispose()
    {
        lock (_sync) { if (_disposed) return; _disposed = true; }
        StopAll();
    }

    private void Initialize(WatchSession session)
    {
        try
        {
            session.Token.ThrowIfCancellationRequested();
            var canonical = DownloadFolderValidation.NormalizeAndValidate(session.Folder);
            if (!string.Equals(canonical, session.Folder, StringComparison.OrdinalIgnoreCase))
                throw new AccountRepositoryException("Select the actual download folder again before monitoring it.");
            session.FolderIdentity = NativeMetadata.ReadDirectory(session.Folder).Identity;
            var watcher = new FileSystemWatcher(session.Folder)
            {
                IncludeSubdirectories = false,
                Filter = "*",
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
            };
            watcher.Created += (_, args) => QueueCandidate(session, args.FullPath);
            watcher.Renamed += (_, args) => Renamed(session, args.OldFullPath, args.FullPath);
            watcher.Error += (_, args) => Fail(session, args.GetException() is InternalBufferOverflowException
                ? "Too many folder changes arrived to count reliably. Monitoring has stopped. Restart monitoring; existing files will not be counted."
                : "The download folder is no longer available or accessible. Monitoring has stopped. Choose a folder and restart.");
            lock (session.Sync)
            {
                if (session.Token.IsCancellationRequested) { watcher.Dispose(); return; }
                session.Watcher = watcher;
                watcher.EnableRaisingEvents = true;
            }

            // Establish a direct-file baseline before declaring this session active. Events during startup
            // are queued, but files already present at the activation boundary are never retro-counted.
            foreach (var path in Directory.EnumerateFiles(session.Folder, "*", SearchOption.TopDirectoryOnly))
            {
                session.Token.ThrowIfCancellationRequested();
                FileSnapshot? snapshot = null;
                try { snapshot = NativeMetadata.ReadShared(path); }
                catch (Exception exception) when (IsFileError(exception)) { }
                lock (session.Sync)
                {
                    session.BaselinePaths[path] = snapshot;
                    if (snapshot is { } value) session.BaselineIdentities.Add(value.Identity);
                }
            }
            Candidate[] pending;
            lock (session.Sync)
            {
                session.Token.ThrowIfCancellationRequested();
                session.StartedAtUtc = DateTime.UtcNow;
                session.Ready = true;
                pending = session.Candidates.Values.Distinct().ToArray();
            }
            ValidateFolder(session);
            PublishStatus(session, "Monitoring", null);
            foreach (var candidate in pending) BeginCandidate(session, candidate);
            _ = Task.Run(() => CheckFolderHealthAsync(session));
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) when (IsFileError(exception) || exception is AccountRepositoryException or ObjectDisposedException)
        {
            if (!session.Token.IsCancellationRequested)
                Fail(session, "This download folder is unavailable or cannot be monitored. Choose an accessible local folder and restart monitoring.");
        }
    }

    private void Renamed(WatchSession session, string previousPath, string path)
    {
        lock (session.Sync)
        {
            if (session.Token.IsCancellationRequested) return;
            if (session.BaselinePaths.TryGetValue(previousPath, out var baseline)) session.BaselinePaths[path] = baseline;
            if (session.SeenPaths.TryGetValue(previousPath, out var seen)) session.SeenPaths[path] = seen;
            if (session.Candidates.Remove(previousPath, out var candidate))
            {
                candidate.Path = path;
                if (!session.Candidates.ContainsKey(path)) session.Candidates[path] = candidate;
                else candidate.Obsolete = true;
            }
        }
        QueueCandidate(session, path);
    }

    private void QueueCandidate(WatchSession session, string path)
    {
        if (!IsDirectVideo(session, path)) return;
        Candidate candidate;
        bool ready;
        lock (session.Sync)
        {
            if (session.Token.IsCancellationRequested) return;
            if (!session.Candidates.TryGetValue(path, out candidate!))
            {
                candidate = new Candidate(path);
                session.Candidates[path] = candidate;
            }
            ready = session.Ready;
        }
        if (ready) BeginCandidate(session, candidate);
    }

    private void BeginCandidate(WatchSession session, Candidate candidate)
    {
        lock (session.Sync)
        {
            if (candidate.Running || candidate.Obsolete || session.Token.IsCancellationRequested) return;
            candidate.Running = true;
        }
        _ = Task.Run(() => WaitForCompletionAsync(session, candidate));
    }

    private async Task WaitForCompletionAsync(WatchSession session, Candidate candidate)
    {
        FileSnapshot? previous = null;
        var stable = 0;
        string? attemptedPath = null;
        try
        {
            while (!session.Token.IsCancellationRequested)
            {
                await Task.Delay(_stabilityInterval, session.Token).ConfigureAwait(false);
                string path;
                lock (session.Sync) { if (candidate.Obsolete) return; path = candidate.Path; attemptedPath = path; }
                if (!IsDirectVideo(session, path))
                {
                    if (HasMoved(session, candidate, path)) { previous = null; stable = 0; continue; }
                    return;
                }
                try
                {
                    if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return;
                    // Exclusive read access is an accessibility probe only; no bytes are read.
                    using var handle = NativeMetadata.OpenExclusive(path);
                    var snapshot = NativeMetadata.Read(handle);
                    if ((snapshot.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return;
                    lock (session.Sync)
                    {
                        if (IsExcluded(session, path, snapshot)) return;
                        if (snapshot.CreatedAtUtc < session.StartedAtUtc)
                        {
                            session.BaselineIdentities.Add(snapshot.Identity);
                            session.BaselinePaths[path] = snapshot;
                            return;
                        }
                    }
                    if (snapshot.Length <= 0) { previous = null; stable = 0; continue; }
                    stable = previous is { } last && snapshot.Identity == last.Identity
                        && snapshot.Length == last.Length && snapshot.LastWriteUtc == last.LastWriteUtc ? stable + 1 : 1;
                    previous = snapshot;
                    if (stable < _stableChecks) continue;
                    ValidateFolder(session);
                    lock (session.Sync)
                    {
                        if (session.Token.IsCancellationRequested || candidate.Obsolete) return;
                        if (candidate.Path != path) { previous = null; stable = 0; continue; }
                        if (IsExcluded(session, path, snapshot)) return;
                        // Mark before notifying: callback/database failures must not silently retry this file.
                        session.SeenIdentities.Add(snapshot.Identity);
                        session.SeenPaths[path] = snapshot;
                    }
                    PublishCompleted(session);
                    return;
                }
                catch (Win32Exception exception) when (exception.NativeErrorCode is 2 or 3)
                {
                    if (HasMoved(session, candidate, path)) { previous = null; stable = 0; continue; }
                    return;
                }
                catch (Win32Exception exception) when (exception.NativeErrorCode is 5 or 32 or 33)
                {
                    previous = null; stable = 0; // The writer or access permissions may change later.
                    ValidateFolder(session);
                }
                catch (FileNotFoundException)
                {
                    if (HasMoved(session, candidate, path)) { previous = null; stable = 0; continue; }
                    return;
                }
                catch (DirectoryNotFoundException)
                {
                    if (HasMoved(session, candidate, path)) { previous = null; stable = 0; continue; }
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) when (IsFileError(exception) || exception is AccountRepositoryException or ObjectDisposedException)
        {
            if (!session.Token.IsCancellationRequested)
                Fail(session, "The download folder can no longer be checked safely. Monitoring has stopped. Check access and restart monitoring.");
        }
        finally
        {
            var restart = false;
            lock (session.Sync)
            {
                if (session.Candidates.TryGetValue(candidate.Path, out var current) && ReferenceEquals(current, candidate))
                {
                    // A rename may arrive between the final missing-path check and this cleanup.
                    restart = !candidate.Obsolete && !session.Token.IsCancellationRequested
                        && attemptedPath is not null && candidate.Path != attemptedPath;
                    if (restart) candidate.Running = false;
                    else session.Candidates.Remove(candidate.Path);
                }
            }
            if (restart) BeginCandidate(session, candidate);
        }
    }

    private static bool HasMoved(WatchSession session, Candidate candidate, string previousPath)
    {
        lock (session.Sync) return !candidate.Obsolete && !session.Token.IsCancellationRequested
            && !string.Equals(candidate.Path, previousPath, StringComparison.Ordinal);
    }

    private async Task CheckFolderHealthAsync(WatchSession session)
    {
        try
        {
            while (!session.Token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), session.Token).ConfigureAwait(false);
                ValidateFolder(session);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) when (IsFileError(exception) || exception is AccountRepositoryException or ObjectDisposedException)
        {
            if (!session.Token.IsCancellationRequested)
                Fail(session, "The download folder is no longer available or accessible. Monitoring has stopped. Choose a folder and restart.");
        }
    }

    private static void ValidateFolder(WatchSession session)
    {
        session.Token.ThrowIfCancellationRequested();
        var canonical = DownloadFolderValidation.NormalizeAndValidate(session.Folder);
        if (!string.Equals(canonical, session.Folder, StringComparison.OrdinalIgnoreCase)
            || NativeMetadata.ReadDirectory(session.Folder).Identity != session.FolderIdentity)
            throw new AccountRepositoryException("The monitored folder has changed. Select it again before restarting.");
    }

    private static bool IsExcluded(WatchSession session, string path, FileSnapshot snapshot) =>
        session.BaselineIdentities.Contains(snapshot.Identity) || session.SeenIdentities.Contains(snapshot.Identity)
        || (session.BaselinePaths.TryGetValue(path, out var baseline)
            && (baseline is null || baseline.Value.Identity == snapshot.Identity))
        || (session.SeenPaths.TryGetValue(path, out var seen) && seen.Identity == snapshot.Identity);

    private static bool IsDirectVideo(WatchSession session, string path)
    {
        try
        {
            var nameParts = Path.GetFileName(path).Split('.');
            return string.Equals(Path.GetDirectoryName(path), session.Folder, StringComparison.OrdinalIgnoreCase)
                && VideoExtensions.Contains(Path.GetExtension(path))
                && !nameParts.Skip(1).Take(Math.Max(0, nameParts.Length - 2)).Any(TemporaryParts.Contains);
        }
        catch (ArgumentException) { return false; }
    }

    private bool IsCurrent(WatchSession session)
    {
        lock (_sync) return !_disposed && !session.Token.IsCancellationRequested
            && _sessions.TryGetValue(session.AccountId, out var current) && ReferenceEquals(current, session);
    }
    private void PublishCompleted(WatchSession session)
    {
        if (!IsCurrent(session)) return;
        // Never hold service locks while calling UI/persistence consumers. They recheck this session token.
        try { Completed?.Invoke(session.AccountId, session.Folder, session.Id); }
        catch (Exception)
        {
            Fail(session, "A detected download could not be recorded. Monitoring has stopped. Check the application and restart monitoring.");
        }
    }
    private void PublishStatus(WatchSession session, string status, string? error)
    {
        if (IsCurrent(session)) NotifyStatus(session, status, error);
    }
    private void PublishStoppedStatus(WatchSession session) => NotifyStatus(session, "Paused", null);
    private void NotifyStatus(WatchSession session, string status, string? error)
    {
        try { StatusChanged?.Invoke(session.AccountId, session.Id, status, error); }
        catch (Exception) { /* A UI consumer may already be shutting down. No filesystem work follows it. */ }
    }
    private void Fail(WatchSession session, string error)
    {
        lock (_sync)
        {
            if (!_sessions.TryGetValue(session.AccountId, out var current) || !ReferenceEquals(current, session)) return;
            _sessions.Remove(session.AccountId);
        }
        StopSession(session);
        NotifyStatus(session, "Error", error);
    }
    private static void StopSession(WatchSession session)
    {
        if (Interlocked.Exchange(ref session.Stopped, 1) != 0) return;
        session.Cancellation.Cancel();
        FileSystemWatcher? watcher;
        lock (session.Sync) { watcher = session.Watcher; session.Watcher = null; session.Ready = false; session.Candidates.Clear(); }
        watcher?.Dispose();
        session.Cancellation.Dispose();
    }
    private static bool IsFileError(Exception exception) => exception is IOException or UnauthorizedAccessException
        or SecurityException or ArgumentException or NotSupportedException or Win32Exception or OverflowException;

    private sealed class WatchSession
    {
        public WatchSession(Guid accountId, string folder)
        {
            AccountId = accountId;
            Folder = folder;
            Token = Cancellation.Token;
        }
        public Guid Id { get; } = Guid.NewGuid();
        public Guid AccountId { get; }
        public string Folder { get; }
        public object Sync { get; } = new();
        public CancellationTokenSource Cancellation { get; } = new();
        public CancellationToken Token { get; }
        public FileSystemWatcher? Watcher;
        public DateTime StartedAtUtc;
        public FileIdentity FolderIdentity;
        public bool Ready;
        public int Stopped;
        public HashSet<FileIdentity> BaselineIdentities { get; } = [];
        public Dictionary<string, FileSnapshot?> BaselinePaths { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<FileIdentity> SeenIdentities { get; } = [];
        public Dictionary<string, FileSnapshot> SeenPaths { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Candidate> Candidates { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
    private sealed class Candidate(string path)
    {
        public string Path = path;
        public bool Running;
        public bool Obsolete;
    }
    private readonly record struct FileIdentity(ulong Volume, ulong Low, ulong High);
    private readonly record struct FileSnapshot(FileIdentity Identity, long Length, DateTime CreatedAtUtc,
        DateTime LastWriteUtc, FileAttributes Attributes);

    private static class NativeMetadata
    {
        public static SafeFileHandle OpenExclusive(string path) => Open(path, 0x80000000, 0, 0x00200000);
        public static FileSnapshot ReadShared(string path)
        {
            using var handle = Open(path, 0, FileShare.ReadWrite | FileShare.Delete, 0x00200000);
            return Read(handle);
        }
        public static FileSnapshot ReadDirectory(string path)
        {
            using var handle = Open(path, 0, FileShare.ReadWrite | FileShare.Delete, 0x02000000 | 0x00200000);
            var snapshot = Read(handle);
            if ((snapshot.Attributes & FileAttributes.Directory) == 0 || (snapshot.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new AccountRepositoryException("Choose an actual local folder before monitoring.");
            return snapshot;
        }
        private static SafeFileHandle Open(string path, uint access, FileShare sharing, uint flags)
        {
            var handle = CreateFile("\\\\?\\" + path, access, sharing, IntPtr.Zero, 3, flags, IntPtr.Zero);
            if (!handle.IsInvalid) return handle;
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error);
        }
        public static FileSnapshot Read(SafeFileHandle handle)
        {
            if (!GetFileInformationByHandle(handle, out var info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            FileIdentity identity;
            if (GetFileInformationByHandleEx(handle, 18, out var idInfo, (uint)Marshal.SizeOf<FileIdInformation>()))
                identity = new FileIdentity(idInfo.Volume, idInfo.Low, idInfo.High);
            else identity = new FileIdentity(info.VolumeSerial, ((ulong)info.IndexHigh << 32) | info.IndexLow, 0);
            if (identity.Low == 0 && identity.High == 0)
                throw new AccountRepositoryException("This folder does not support reliable file identification. Choose another local folder.");
            return new FileSnapshot(identity, checked((long)(((ulong)info.SizeHigh << 32) | info.SizeLow)),
                FromFileTime(info.CreationHigh, info.CreationLow), FromFileTime(info.WriteHigh, info.WriteLow), (FileAttributes)info.Attributes);
        }
        private static DateTime FromFileTime(uint high, uint low) => DateTime.FromFileTimeUtc((long)(((ulong)high << 32) | low));

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            public uint Attributes;
            public uint CreationLow; public uint CreationHigh;
            public uint AccessLow; public uint AccessHigh;
            public uint WriteLow; public uint WriteHigh;
            public uint VolumeSerial;
            public uint SizeHigh; public uint SizeLow;
            public uint Links; public uint IndexHigh; public uint IndexLow;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct FileIdInformation { public ulong Volume; public ulong Low; public ulong High; }
        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string filename, uint desiredAccess, FileShare sharing,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int informationClass,
            out FileIdInformation information, uint size);
    }
}
