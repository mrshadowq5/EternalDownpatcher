using System.Text.Json;
using System.IO.Enumeration;
using System.Security.Cryptography;

namespace EternalDownpatcher.WinForms;

internal sealed record GameDownloadPlan(bool Standalone, bool CreateBackup,
    string? OutputFolder, string? GameFolder, string[] ManifestIds, IReadOnlyList<string>? FilesToApply = null,
    bool AutoCleanBackups = false, ManifestSelection? StandaloneSelection = null)
{
    internal bool Direct => !Standalone && !CreateBackup;
}

internal sealed record GameDownloadResult(string? BackupFolder, int AppliedFiles);

internal static class GameDownloadOperation
{
    internal const string VersionReceiptName = "eternaldownpatcher-version.json";
    private const string PendingName = ".DepotDownloader/eternaldownpatcher-pending.json";
    private sealed record DownloadState(int FormatVersion, string[] ManifestIds, bool? Completed = null);

    internal static string[]? ReadPending(string gameFolder) => ReadDownloadState(gameFolder, PendingName)?.ManifestIds;

    internal static bool HasPending(string gameFolder) => File.Exists(PathSafety.Resolve(gameFolder, PendingName));

    internal static void ClearPending(string gameFolder)
    {
        string path = PathSafety.Resolve(gameFolder, PendingName);
        if (File.Exists(path)) File.Delete(path);
    }

    // A private sibling keeps large temporary files on the game drive. Never reuse a user folder.
    private static string CreatePatchWorkspace(string game)
    {
        PathSafety.RejectLinks(game);
        if (!Directory.Exists(game)) throw new DirectoryNotFoundException(game);
        var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(game))
            ?? throw new InvalidOperationException("Select a game folder below the drive root.");
        string folder = Path.Combine(parent.FullName, ".EternalDownpatcher-patch-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (Path.Exists(folder)) throw new IOException("Patch workspace already exists.");
            return Directory.CreateDirectory(folder).FullName;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            PathSafety.RequireSeparate(Path.GetTempPath(), game);
            PathSafety.RejectLinks(Path.GetTempPath());
            return Directory.CreateTempSubdirectory("EternalDownpatcher-patch-").FullName;
        }
    }

    internal static async Task<GameDownloadResult> ExecuteAsync(GameDownloadPlan plan,
        Func<string, bool, CancellationToken, Task> download,
        Func<string, CancellationToken, Task> verifyDownloaded,
        Action verifySource, Action<string> log, Action<int> progress, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, PatchBackup.FileStamp>? verifiedStamps = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.ManifestIds.Length != 8 || plan.ManifestIds.Any(id => !ulong.TryParse(id, out ulong number) || number == 0))
            throw new ArgumentException("Eight valid target manifests are required.");
        if (!plan.Standalone && plan.FilesToApply is not { Count: > 0 })
            throw new InvalidDataException("The target manifests must select game files before an installation can be changed.");
        string? workspace = !plan.Standalone && !plan.Direct && plan.OutputFolder is null
            ? CreatePatchWorkspace(plan.GameFolder!) : null;
        try
        {
            string folder = Path.GetFullPath(plan.Direct ? plan.GameFolder! : workspace ?? plan.OutputFolder!);
            return await ExecuteInFolderAsync(plan, folder, download, verifyDownloaded, verifySource, log,
                progress, cancellationToken, verifiedStamps);
        }
        finally
        {
            if (workspace is not null)
            {
                try
                {
                    await Task.Run(() =>
                    {
                        PathSafety.RejectLinks(workspace);
                        Directory.Delete(workspace, recursive: true);
                    });
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
                { log($"Could not remove temporary patch folder {workspace}: {error.Message}"); }
            }
        }
    }

    private static async Task<GameDownloadResult> ExecuteInFolderAsync(GameDownloadPlan plan, string folder,
        Func<string, bool, CancellationToken, Task> download,
        Func<string, CancellationToken, Task> verifyDownloaded,
        Action verifySource, Action<string> log, Action<int> progress, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, PatchBackup.FileStamp>? verifiedStamps)
    {
        PathSafety.RejectLinks(folder);
        if (!plan.Standalone && !plan.Direct) PathSafety.RequireSeparate(folder, plan.GameFolder!);
        if (plan.Direct && !Directory.Exists(folder)) throw new DirectoryNotFoundException("The selected game folder does not exist.");
        bool verifyExisting = plan.Direct;
        using IDisposable operation = await Task.Run(() => plan.Direct ? PatchBackup.BeginDirectUpdate(folder, () =>
        {
            ValidateDownloadFolder(folder, cancellationToken);
            string[]? pending = ReadPending(folder);
            if (pending is null && HasPending(folder))
                throw new InvalidDataException("The interrupted direct update has invalid recovery metadata.");
            if (pending is not null && !pending.SequenceEqual(plan.ManifestIds))
                throw new InvalidOperationException("Finish the interrupted version before selecting another target.");
        }, cancellationToken, log) : PrepareOutput(folder, plan, cancellationToken, out verifyExisting), cancellationToken);
        try
        {
            if (plan.Direct) SaveDownloadState(folder, plan.ManifestIds, PendingName);
            await download(folder, verifyExisting, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await verifyDownloaded(folder, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch when (plan.Direct)
        {
            try { await Task.Run(() => PatchBackup.TryRecoverUnchangedDirectUpdate(folder)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or InvalidDataException)
            { log("Could not verify the previous installation. Recovery state was preserved. " + error.Message); }
            throw;
        }
        if (plan.Direct)
        {
            PatchBackup.CompleteDirectUpdate(folder);
            ClearPending(folder);
            return new(null, 0);
        }
        if (plan.Standalone)
        {
            File.WriteAllText(PathSafety.Resolve(folder, "steam_appid.txt"), "782330");
            SaveDownloadState(folder, plan.ManifestIds, StandaloneState, completed: true);
            return new(null, 0);
        }
        cancellationToken.ThrowIfCancellationRequested();
        verifySource();
        string game = Path.GetFullPath(plan.GameFolder!);
        string backup = Path.Combine(game, "EternalDownpatcher_Backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..8]);
        log($"Backup folder: {backup}");
        log("Applying patch files...");
        int count = await Task.Run(() => PatchBackup.Apply(folder, game, backup, cancellationToken, progress, plan.FilesToApply, verifiedStamps, log, plan.AutoCleanBackups), cancellationToken);
        return new(backup, count);
    }

    private const string StandaloneState = ".DepotDownloader/eternaldownpatcher-download.json";

    private const string PatchState = ".DepotDownloader/eternaldownpatcher-patch.json";

    internal static bool CanUseOutput(string folder, string[] manifests, bool standalone)
    {
        if (!Directory.Exists(folder)) return true;
        if (HasPending(folder) || File.Exists(PathSafety.Resolve(folder, PatchBackup.ChainName))) return false;
        if (MatchesDownloadState(folder, standalone ? manifests : null, standalone ? StandaloneState : PatchState)) return true;
        // An earlier run might have stopped after creating the lock but before saving its receipt
        string lockPath = PathSafety.Resolve(folder, PatchBackup.LockName);
        string metadata = Path.GetDirectoryName(lockPath)!;
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
        {
            if (!string.Equals(entry, metadata, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(metadata))
                return false;
            if (Directory.EnumerateFileSystemEntries(metadata).Any(file => !string.Equals(file, lockPath, StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        return true;
    }

    private static IDisposable PrepareOutput(string folder, GameDownloadPlan plan,
        CancellationToken token, out bool verifyExisting)
    {
        bool standalone = plan.Standalone;
        string[] manifests = plan.ManifestIds;
        string error = standalone ? "Choose an empty folder or the original download folder for this version."
            : "Cannot use the temporary patch folder.";
        if (!CanUseOutput(folder, manifests, standalone)) throw new IOException(error);
        IDisposable operation = PatchBackup.AcquireLock(folder);
        try
        {
            if (!CanUseOutput(folder, manifests, standalone)) throw new IOException(error);
            ValidateDownloadFolder(folder, token);
            // Reject unrelated files under the lock before invalidating a completed copy.
            if (standalone && plan.StandaloneSelection is { } selection)
                VerifyStandaloneContents(folder, selection, VersionReceiptName, token);
            token.ThrowIfCancellationRequested();
            // Check for a previous download under the lock, before writing this run's receipt.
            string stateName = standalone ? StandaloneState : PatchState;
            verifyExisting = File.Exists(PathSafety.Resolve(folder, stateName));
            SaveDownloadState(folder, manifests, stateName, completed: standalone ? false : null);
            return operation;
        }
        catch { operation.Dispose(); throw; }
    }

    internal static async Task VerifyExistingCopyAsync(string folder, string[] ids, SteamManifestCache cache,
        CancellationToken token, Action<int, int, string>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        if (HasPending(folder) || HasIncompleteStandaloneDownload(folder))
            throw new InvalidDataException("The selected installation has an unfinished download.");
        var target = await cache.SnapshotAsync(ids, token);
        var selection = ManifestRollbackPlanner.Compare(null, target, null, ["DOOMEternalx64vk.exe"], token);
        await DownloadedPayload.VerifyInstallationAsync(folder, selection, token, progress);
        token.ThrowIfCancellationRequested();
    }

    internal static void VerifyStandaloneContents(string folder, ManifestSelection selection, string receiptName, CancellationToken token)
    {
        var expected = selection.TargetFiles.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        expected.Add("steam_appid.txt");
        expected.Add(receiptName);
        foreach (string path in PathSafety.InstallationFiles(folder, skipBackups: false, token))
            if (!expected.Contains(path))
                throw new InvalidDataException($"Unexpected file in the standalone download: {path}. Keep this file elsewhere or use an empty folder.");
    }

    private static bool MatchesDownloadState(string folder, string[]? manifests, string stateName)
    {
        DownloadState? state = ReadDownloadState(folder, stateName);
        return state is not null && (manifests is null || state.ManifestIds.SequenceEqual(manifests));
    }

    internal static bool HasIncompleteStandaloneDownload(string folder)
    {
        if (!File.Exists(PathSafety.Resolve(folder, StandaloneState))) return false;
        DownloadState? state = ReadDownloadState(folder, StandaloneState);
        if (state is null || state.Completed is false) return true;
        // Both legacy and current standalone copies need their Steam app ID, even after a completed download.
        var marker = new FileInfo(PathSafety.Resolve(folder, "steam_appid.txt"));
        return !marker.Exists || marker.Length > 16 || File.ReadAllText(marker.FullName).Trim() != "782330";
    }

    private static DownloadState? ReadDownloadState(string folder, string stateName)
    {
        try
        {
            string path = PathSafety.Resolve(folder, stateName);
            if (!File.Exists(path) || new FileInfo(path).Length > 4096) return null;
            DownloadState? state = JsonSerializer.Deserialize<DownloadState>(File.ReadAllText(path));
            return state is { FormatVersion: 1, ManifestIds.Length: 8 }
                && state.ManifestIds.All(id => ulong.TryParse(id, out ulong value) && value > 0) ? state : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return null; }
    }

    private static void SaveDownloadState(string folder, string[] manifests, string stateName, bool? completed = null)
    {
        string path = PathSafety.Resolve(folder, stateName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new DownloadState(1, manifests, completed)));
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void ValidateDownloadFolder(string folder, CancellationToken token)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("The selected download folder does not exist.");
        // Reject links that could send DepotDownloader outside the download folder
        Stack<string> directories = new(); directories.Push(folder);
        while (directories.Count > 0)
            foreach (string path in Directory.EnumerateFileSystemEntries(directories.Pop()))
            {
                token.ThrowIfCancellationRequested();
                PathSafety.RejectLinks(path);
                if (Directory.Exists(path)) directories.Push(path);
            }
    }
}

#region DownloadedPayload


internal readonly record struct LocalFileProgress(string Path, bool Copying, long Bytes, long Size);

internal sealed record LocalSourceOptions(
    string? PreferredFolder = null,
    Func<string, IReadOnlyDictionary<string, ManifestFile>?>? LookupFiles = null,
    Action<string, long>? Checking = null,
    Action<string, int, long>? Copied = null,
    Action<int, long>? Kept = null);

internal static class DownloadedPayload
{
    internal static async Task<(HashSet<string> Paths, long Bytes)> ReuseFromInstallationAsync(string source, string output,
        IEnumerable<ManifestFile> targetFiles, CancellationToken token, Action<LocalFileProgress>? progress = null, bool replaceMismatches = false,
        bool matchingVersion = false)
    {
        PathSafety.RequireSeparate(source, output);
        var reused = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        byte[] buffer = new byte[256 * 1024];
        foreach (ManifestFile file in targetFiles)
        {
            token.ThrowIfCancellationRequested();
            string destination = PathSafety.Resolve(output, file.Path);
            if (!replaceMismatches && File.Exists(destination)) continue;
            string original;
            try { original = PathSafety.Resolve(source, file.Path); }
            catch (Exception error) when (IsSourceError(error)) { continue; }
            using var input = OpenCandidate(original, file.Size, buffer.Length);
            if (input is null) continue;
            if (!matchingVersion)
            {
                string? hash = await HashCandidateAsync(input, buffer, token, progress, file.Path).ConfigureAwait(false);
                if (!string.Equals(file.Sha1, hash, StringComparison.OrdinalIgnoreCase)) continue;
            }
            if (await CopyVerifiedAsync(input, output, file, buffer, token, progress, replaceMismatches, matchingVersion).ConfigureAwait(false))
            {
                reused.Add(file.Path);
                bytes += file.Size;
            }
        }
        return (reused, bytes);
    }

    private static bool IsSourceError(Exception error) => error is IOException or UnauthorizedAccessException or InvalidOperationException;

    private static FileStream? OpenCandidate(string path, long size, int bufferSize)
    {
        FileStream? stream = null;
        try
        {
            if (!File.Exists(path) || (File.GetAttributes(path) & (FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0) return null;
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length == size) return stream;
        }
        catch (Exception error) when (IsSourceError(error)) { }
        stream?.Dispose();
        return null;
    }

    private static async Task<string?> HashCandidateAsync(FileStream input, byte[] buffer, CancellationToken token,
        Action<LocalFileProgress>? progress, string path)
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            long size = input.Length;
            progress?.Invoke(new(path, false, 0, size));
            int count;
            while ((count = await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, count);
                progress?.Invoke(new(path, false, input.Position, size));
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch (Exception error) when (IsSourceError(error)) { return null; }
    }

    private static async Task<bool> CopyVerifiedAsync(FileStream input, string output, ManifestFile file, byte[] buffer,
        CancellationToken token, Action<LocalFileProgress>? progress, bool overwrite, bool hashDuringCopy = false)
    {
        token.ThrowIfCancellationRequested();
        string destination = PathSafety.Resolve(output, file.Path);
        if (!overwrite && File.Exists(destination)) return false;
        string temporary = PathSafety.Resolve(output, ".DepotDownloader/reuse.tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(temporary)!);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        try
        {
            try { input.Position = 0; }
            catch (Exception error) when (IsSourceError(error)) { return false; }
            // The operation holds the output lock. A retry may replace an interrupted temporary copy.
            if (File.Exists(temporary)) File.Delete(temporary);
            using var hash = hashDuringCopy ? IncrementalHash.CreateHash(HashAlgorithmName.SHA1) : null;
            using (var copy = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                progress?.Invoke(new(file.Path, true, 0, file.Size));
                long written = 0;
                while (written < file.Size)
                {
                    int count;
                    try { count = await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false); }
                    catch (Exception error) when (IsSourceError(error)) { return false; }
                    if (count == 0) return false;
                    await copy.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    hash?.AppendData(buffer, 0, count);
                    written += count;
                    progress?.Invoke(new(file.Path, true, written, file.Size));
                }
            }
            token.ThrowIfCancellationRequested();
            if (hash is not null && !Convert.ToHexString(hash.GetHashAndReset()).Equals(file.Sha1, StringComparison.OrdinalIgnoreCase)) return false;
            File.Move(temporary, destination, overwrite);
            return true;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private sealed record SourceFiles(string Folder, ManifestFile[] Files, bool Fallback, bool Known);

    private static List<SourceFiles> InspectSources(IEnumerable<string> sources, ManifestFile[] missing,
        IReadOnlySet<string>? matchingSources, LocalSourceOptions? options, CancellationToken token)
    {
        var candidates = new List<SourceFiles>();
        if (missing.Length == 0) return candidates;
        foreach (string folder in sources.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder)) continue;
            bool preferred = string.Equals(folder, options?.PreferredFolder, StringComparison.OrdinalIgnoreCase);
            bool exact = matchingSources?.Contains(folder) == true;
            var known = preferred || exact ? null : options?.LookupFiles?.Invoke(folder);
            List<ManifestFile> likely = [], fallback = [];
            foreach (var file in missing)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var local = new FileInfo(PathSafety.Resolve(folder, file.Path));
                    if (!local.Exists || local.Length != file.Size ||
                        (local.Attributes & (FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0) continue;
                }
                catch (Exception error) when (IsSourceError(error)) { continue; }

                // A different build can have a file of exactly the same size. Try it last,
                // without ruling out a repaired or mixed installation. Always verify the actual bytes.
                if (known is not null && (!known.TryGetValue(file.Path, out var original) ||
                    original.Size != file.Size || !file.Sha1.Equals(original.Sha1, StringComparison.OrdinalIgnoreCase)))
                    fallback.Add(file);
                else
                    likely.Add(file);
            }
            if (likely.Count > 0) candidates.Add(new(folder, [.. likely], false, exact || known is not null));
            if (fallback.Count > 0) candidates.Add(new(folder, [.. fallback], true, false));
        }
        return candidates;
    }

    internal static async Task<(HashSet<string> Paths, long Bytes)> ReuseFromCopiesAsync(IEnumerable<string> sources,
        string output, ManifestFile[] targets, CancellationToken token, Action<LocalFileProgress>? progress = null, bool reuseDestination = false,
        IEnumerable<string>? searchRoots = null, Action<string>? scanningDrive = null, bool inPlace = false,
        IReadOnlySet<string>? matchingSources = null, IEnumerable<string>? rememberedFolders = null,
        Action<string>? foundFolder = null, LocalSourceOptions? options = null)
    {
        var reused = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        if (reuseDestination)
        {
            foreach (var file in targets)
            {
                if (!Matches(PathSafety.Resolve(output, file.Path), file, token, progress)) continue;
                reused.Add(file.Path);
                bytes += file.Size;
            }
        }
        if (reused.Count > 0) options?.Kept?.Invoke(reused.Count, bytes);
        var missing = targets.Where(file => !reused.Contains(file.Path)).ToArray();
        var candidates = InspectSources(sources, missing, matchingSources, options, token);
        while (candidates.Count > 0 && reused.Count < targets.Length)
        {
            token.ThrowIfCancellationRequested();
            // After each copy, rank only the bytes the remaining folders can still contribute.
            var next = candidates.Select(source => (Source: source, Files: source.Files.Where(file => !reused.Contains(file.Path)).ToArray()))
                .Where(item => item.Files.Length > 0)
                .OrderByDescending(item => string.Equals(item.Source.Folder, options?.PreferredFolder, StringComparison.OrdinalIgnoreCase))
                .ThenBy(item => item.Source.Fallback)
                .ThenByDescending(item => item.Files.Sum(file => file.Size))
                .ThenByDescending(item => matchingSources?.Contains(item.Source.Folder) == true)
                .ThenByDescending(item => item.Source.Known)
                .FirstOrDefault();
            if (next.Source is null) break;
            candidates.Remove(next.Source);
            string source = next.Source.Folder;
            options?.Checking?.Invoke(source, next.Files.Sum(file => file.Size));
            var result = await ReuseFromInstallationAsync(source, output, next.Files, token, progress,
                replaceMismatches: reuseDestination, matchingVersion: matchingSources?.Contains(source) == true).ConfigureAwait(false);
            reused.UnionWith(result.Paths);
            bytes += result.Bytes;
            options?.Copied?.Invoke(source, result.Paths.Count, result.Bytes);
        }
        if (searchRoots is not null && reused.Count < targets.Length)
        {
            // In-place patches can read loose files and old backups inside the game directory.
            string excludedFolder = inPlace ? Path.Combine(output, ".DepotDownloader") : output;
            bytes += await SearchDrivesAsync(searchRoots, excludedFolder, output, targets, reused, reuseDestination,
                progress, scanningDrive, token, rememberedFolders, foundFolder).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        return (reused, bytes);
    }

    private static async Task<long> SearchDrivesAsync(IEnumerable<string> roots, string excludedFolder, string output,
        ManifestFile[] targets, HashSet<string> reused, bool reuseDestination, Action<LocalFileProgress>? progress,
        Action<string>? scanningDrive, CancellationToken token, IEnumerable<string>? rememberedFolders, Action<string>? foundFolder)
    {
        long bytes = 0;
        // Different target paths can have identical content. Hash each candidate only once.
        var pending = targets.Where(file => !reused.Contains(file.Path))
            .GroupBy(file => file.Size).ToDictionary(group => group.Key, group => group.GroupBy(file => file.Sha1, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(matches => matches.Key, matches => matches.ToArray(), StringComparer.OrdinalIgnoreCase));
        byte[] buffer = new byte[256 * 1024];
        var allowedRoots = roots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var preferred = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in rememberedFolders ?? [])
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) continue;
            try
            {
                string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
                if (allowedRoots.Any(root => PathSafety.Contains(root, full)) && !PathSafety.Contains(excludedFolder, full))
                    preferred.Add(full);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException) { }
        }
        // Only the immediate directory of a successful donor is cached. A fallback still visits its children.
        var passes = preferred.Select(path => (Root: path, Recursive: false))
            .Concat(allowedRoots.Select(path => (Root: path, Recursive: true)));
        foreach (var (root, recursive) in passes)
        {
            token.ThrowIfCancellationRequested();
            if (PathSafety.Contains(excludedFolder, root)) continue;
            DriveCandidates candidates;
            try
            {
                PathSafety.RejectLinks(root);
                candidates = new DriveCandidates(root, excludedFolder, pending.Keys, token, recursive);
            }
            catch (Exception error) when (IsSourceError(error)) { continue; }
            using (candidates)
            {
                scanningDrive?.Invoke(root);
                while (candidates.MoveNext())
                {
                    var (path, size) = candidates.Current;
                    try { PathSafety.RejectLinks(path); }
                    catch (Exception error) when (IsSourceError(error)) { continue; }
                    using var input = OpenCandidate(path, size, buffer.Length);
                    if (input is null) continue;
                    string? hash = await HashCandidateAsync(input, buffer, token, null, "").ConfigureAwait(false);
                    if (hash is null) continue;
                    var bucket = pending[size];
                    if (!bucket.TryGetValue(hash, out var matches)) continue;
                    foreach (var file in matches)
                    {
                        if (reused.Contains(file.Path)) continue;
                        if (!await CopyVerifiedAsync(input, output, file, buffer, token, progress, reuseDestination).ConfigureAwait(false)) continue;
                        reused.Add(file.Path);
                        bytes += file.Size;
                        foundFolder?.Invoke(Path.GetDirectoryName(path)!);
                    }
                    if (matches.All(file => reused.Contains(file.Path))) bucket.Remove(hash);
                    if (reused.Count == targets.Length) return bytes;
                    if (bucket.Count == 0) pending.Remove(size);
                }
            }
        }
        return bytes;
    }

internal static IEnumerable<string> LocalDriveRoots(IEnumerable<string>? excludedDrives = null)
{
    var excluded = (excludedDrives ?? [])
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    return DriveInfo.GetDrives()
        .Where(drive => (drive.DriveType is DriveType.Fixed or DriveType.Removable) && drive.IsReady)
        .Select(drive => drive.RootDirectory.FullName)
        .Where(root => !excluded.Contains(root));
}

    private sealed class DriveCandidates(string root, string excludedFolder, ICollection<long> sizes, CancellationToken token, bool recursive)
        : FileSystemEnumerator<(string Path, long Size)>(root, new EnumerationOptions
            { RecurseSubdirectories = recursive, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Offline })
    {
        private readonly string _excluded = Path.TrimEndingDirectorySeparator(Path.GetFullPath(excludedFolder));
        protected override bool ShouldRecurseIntoEntry(ref FileSystemEntry entry)
        {
            token.ThrowIfCancellationRequested();
            return !entry.FileName.Equals(Path.GetFileName(_excluded), StringComparison.OrdinalIgnoreCase) ||
                !entry.ToFullPath().Equals(_excluded, StringComparison.OrdinalIgnoreCase);
        }
        protected override bool ShouldIncludeEntry(ref FileSystemEntry entry)
        {
            token.ThrowIfCancellationRequested();
            return !entry.IsDirectory && sizes.Contains(entry.Length);
        }
        protected override (string, long) TransformEntry(ref FileSystemEntry entry) => (entry.ToFullPath(), entry.Length);
        protected override bool ContinueOnError(int error) => true; // An inaccessible or disconnected source is optional.
    }

    internal static bool Matches(string path, ManifestFile expected, CancellationToken token, Action<LocalFileProgress>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(path)) return false;
        using FileStream input = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 128 * 1024, FileOptions.SequentialScan);
        if (input.Length != expected.Size) return false;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        byte[] buffer = new byte[128 * 1024];
        int count;
        progress?.Invoke(new(expected.Path, false, 0, expected.Size));
        while ((count = input.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, count);
            progress?.Invoke(new(expected.Path, false, input.Position, expected.Size));
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash.GetHashAndReset()).Equals(expected.Sha1, StringComparison.OrdinalIgnoreCase);
    }

    internal static Task VerifyInstallationAsync(string folder, ManifestSelection selection, CancellationToken token,
        Action<int, int, string>? progress = null, Action<string>? log = null) => VerifyFilesAsync(folder, selection.TargetFiles, token, progress, log: log);

    internal static Task VerifyRetainedAsync(string folder, ManifestSelection selection, CancellationToken token)
    {
        HashSet<string> replaced = selection.Files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return VerifyFilesAsync(folder, selection.TargetFiles.Where(file => !replaced.Contains(file.Path)).ToArray(), token, null);
    }

    internal static async Task<string[]> VerifyStagedRollbackAsync(string game, string folder, ManifestSelection selection,
        Func<string[], Task> fetchRepairs, CancellationToken token, Action<int, int, string>? progress = null,
        Dictionary<string, PatchBackup.FileStamp>? stamps = null, Action<string>? log = null)
    {
        await Task.Run(() => VerifyAsync(folder, selection, token, progress, stamps, log), token);
        var repairs = await Task.Run(() =>
        {
            var staged = selection.Files.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return selection.TargetFiles.Where(file => !staged.Contains(file.Path) &&
                !Matches(PathSafety.Resolve(game, file.Path), file, token)).ToArray();
        }, token);
        token.ThrowIfCancellationRequested();
        if (repairs.Length == 0) return [];

        var paths = repairs.Select(file => file.Path).ToArray();
        await fetchRepairs(paths);
        var repaired = selection with
        {
            Files = [.. selection.Files, .. paths],
            SelectedBytes = selection.SelectedBytes + repairs.Sum(file => file.Size)
        };
        // A repair download opens another window for game or staged files to change.
        await Task.Run(async () =>
        {
            await VerifyAsync(folder, repaired, token, progress, stamps, log);
            await VerifyRetainedAsync(game, repaired, token);
        }, token);
        return paths;
    }

    internal static async Task VerifyAsync(string folder, ManifestSelection selection, CancellationToken token,
        Action<int, int, string>? progress = null, Dictionary<string, PatchBackup.FileStamp>? stamps = null, Action<string>? log = null)
    {
        token.ThrowIfCancellationRequested();
        if (selection.Files.Length == 0) throw new InvalidDataException("No target files were selected for verification.");
        var target = selection.TargetFiles.ToDictionary(file => file.Path, StringComparer.OrdinalIgnoreCase);
        // Check all the paths before opening the first downloaded file
        var files = selection.Files.Select(relative =>
        {
            if (!target.TryGetValue(relative, out ManifestFile? file))
                throw new InvalidDataException($"Selected file missing from target manifests: {relative}");
            return file;
        }).ToArray();
        await VerifyFilesAsync(folder, files, token, progress, stamps, log).ConfigureAwait(false);
    }

    private static async Task VerifyFilesAsync(string folder, ManifestFile[] expectedFiles, CancellationToken token,
        Action<int, int, string>? progress, Dictionary<string, PatchBackup.FileStamp>? stamps = null, Action<string>? log = null)
    {
        token.ThrowIfCancellationRequested();
        var transfer = log is null ? null : new TransferProgress("Verify downloaded files", expectedFiles.Sum(file => file.Size), log);
        byte[] buffer = stamps is null && transfer is null ? [] : new byte[256 * 1024];
        var files = expectedFiles.Select(file => (File: file, FullPath: PathSafety.Resolve(folder, file.Path))).ToArray();
        for (int index = 0; index < files.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            (ManifestFile file, string path) = files[index];
            progress?.Invoke(index + 1, files.Length, file.Path);
            token.ThrowIfCancellationRequested();
            await using FileStream input = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (input.Length != file.Size)
                throw new InvalidDataException($"Downloaded file size does not match the target manifest: {file.Path}");
            string sha1;
            using var backupHash = stamps is null ? null : IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            if (backupHash is null && transfer is null)
                sha1 = Convert.ToHexString(await SHA1.HashDataAsync(input, token).ConfigureAwait(false));
            else
            {
                using var manifestHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
                {
                    manifestHash.AppendData(buffer, 0, read);
                    backupHash?.AppendData(buffer, 0, read);
                    transfer?.Add(read);
                }
                sha1 = Convert.ToHexString(manifestHash.GetHashAndReset());
            }
            if (!sha1.Equals(file.Sha1, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Downloaded file hash does not match the target manifest: {file.Path}");
            if (backupHash is not null) stamps![path] = new(file.Size, Convert.ToHexString(backupHash.GetHashAndReset()));
        }
        token.ThrowIfCancellationRequested();
        transfer?.Finish();
    }
}

#endregion

#region PatchBackup


#region Backup apply and restore

internal sealed class TransferProgress(string stage, long total, Action<string>? log)
{
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private long bytes;
    private long nextReport;

    internal void Add(int count)
    {
        bytes += count;
        if (log is null || clock.ElapsedMilliseconds < nextReport) return;
        Report();
        nextReport = clock.ElapsedMilliseconds + 3000;
    }

    internal void Finish() => Report();

    private void Report() => log?.Invoke($"{stage}: {bytes:N0} / {total:N0} bytes ({clock.Elapsed:g})");
}

internal static class PatchBackup
{
    internal const string ManifestName = "eternaldownpatcher-backup.json";
    internal const string ChainName = ".DepotDownloader/eternaldownpatcher-backups.json";
    internal const string LockName = ".DepotDownloader/eternaldownpatcher-operation.lock";
    internal sealed record RestoreProgress(int CompletedFiles, int TotalFiles, string? CurrentFile);
    internal sealed record FileStamp(long Size, string Sha256);
    internal sealed record Entry(string Path, bool Existed, FileStamp? Original = null, FileStamp? Patched = null);
    internal sealed record Manifest(int FormatVersion, Entry[] Files, string[] CreatedDirectories,
        string? InstallationId = null, string? BackupId = null, string? ParentBackupId = null, bool Ready = false);
    private sealed record Chain(int FormatVersion, string InstallationId, string? CurrentBackupId, bool Pending = false,
        string? BeforeDirectUpdate = null, bool CreatedForDirectUpdate = false);

    public static int Apply(string source, string target, string backup, CancellationToken cancellationToken,
        Action<int>? progress = null, IReadOnlyCollection<string>? includedFiles = null,
        IReadOnlyDictionary<string, FileStamp>? verifiedStamps = null, Action<string>? log = null,
        bool autoCleanBackups = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PathSafety.RequireSeparate(source, target);
        PathSafety.RejectLinks(source);
        PathSafety.RejectLinks(target);
        PathSafety.RejectLinks(backup);
        if (!Directory.Exists(target) || !PathSafety.Contains(target, backup) ||
            string.Equals(Path.GetFullPath(target), Path.GetFullPath(backup), StringComparison.OrdinalIgnoreCase) ||
            Path.Exists(backup))
            throw new InvalidOperationException("A new backup folder inside the game folder is required.");

        using IDisposable operation = AcquireLock(target);
        RequireRecoverableInstallation(target);
        if (GameDownloadOperation.HasPending(target))
            throw new InvalidOperationException("Finish the interrupted direct update before applying another patch.");
        Chain previous = ReadChain(target) ?? new(1, Guid.NewGuid().ToString("N"), null);
        if (previous.Pending)
            throw new InvalidOperationException("An earlier patch or restoration was interrupted. Restore its backup before patching again.");
        IEnumerable<string> payload = includedFiles is null ? EnumeratePayload(source) : includedFiles.Select(path =>
        {
            string full = PathSafety.Resolve(source, path);
            if (!File.Exists(full)) throw new FileNotFoundException($"Missing downloaded file: {path}");
            return Path.GetRelativePath(source, full);
        }).Distinct(StringComparer.OrdinalIgnoreCase);
        Entry[] files = payload.Select(path =>
        {
            RejectMetadataPath(path);
            string destination = PathSafety.Resolve(target, path);
            if (PathSafety.Contains(backup, destination) || PathSafety.Contains(destination, backup))
                throw new IOException("A patch file overlaps the backup folder.");
            if (Directory.Exists(destination)) throw new IOException($"A folder blocks the destination file: {destination}");
            string staged = PathSafety.Resolve(source, path);
            var expected = verifiedStamps is not null && verifiedStamps.TryGetValue(staged, out var stamp)
                ? stamp : Stamp(staged, cancellationToken);
            return new Entry(path, File.Exists(destination), Patched: expected);
        }).ToArray();
        if (files.Length == 0) throw new InvalidOperationException("No game files were downloaded. The installation was not changed.");
        HashSet<string> newDirectories = new(StringComparer.OrdinalIgnoreCase);
        foreach (Entry file in files)
            for (string? parent = Path.GetDirectoryName(PathSafety.Resolve(target, file.Path));
                 parent is not null && !Directory.Exists(parent); parent = Path.GetDirectoryName(parent))
                newDirectories.Add(Path.GetRelativePath(target, parent));

        string originals = Path.Combine(backup, "files");
        if (Path.Exists(backup)) throw new IOException("The backup folder already exists.");
        Manifest manifest = new(2, files, newDirectories.OrderByDescending(path => path.Length).ToArray(),
            previous.InstallationId, Guid.NewGuid().ToString("N"), previous.CurrentBackupId);
        Chain active = previous with { CurrentBackupId = manifest.BackupId, Pending = true };
        try
        {
            Directory.CreateDirectory(originals);
            SaveManifest(backup, manifest);
            var backupProgress = new TransferProgress("Backup", log is null ? 0 : files.Where(f => f.Existed)
                .Sum(f => new FileInfo(PathSafety.Resolve(target, f.Path)).Length), log);
            for (int index = 0; index < files.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Entry file = files[index];
                if (file.Existed)
                    files[index] = file with { Original = CopyFile(PathSafety.Resolve(target, file.Path),
                        PathSafety.Resolve(originals, file.Path), token: cancellationToken, copied: backupProgress.Add) };
            }
            backupProgress.Finish();
            manifest = manifest with { Ready = true };
            SaveManifest(backup, manifest);
            cancellationToken.ThrowIfCancellationRequested();
            // Save the recovery record before touching the first game file.
            SaveChain(target, active);
        }
        catch
        {
            try
            {
                if (ReadChain(target)?.CurrentBackupId != manifest.BackupId)
                    DiscardUnregisteredBackup(backup, originals, files);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or InvalidDataException)
            { log?.Invoke($"Could not remove the incomplete backup at {backup}: {error.Message}"); }
            throw;
        }
        int completed = 0;
        try
        {
            var applyProgress = new TransferProgress("Apply", files.Sum(f => f.Patched!.Size), log);
            foreach (Entry file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequireCurrentFile(target, file, allowPatched: false, cancellationToken);
                CopyFile(PathSafety.Resolve(source, file.Path), PathSafety.Resolve(target, file.Path), file.Patched, cancellationToken, applyProgress.Add);
                completed++;
                progress?.Invoke(completed);
            }
            cancellationToken.ThrowIfCancellationRequested();
            SaveChain(target, active with { Pending = false });
            applyProgress.Finish();
        }
        catch (Exception applyError)
        {
            try { RestoreVerified(backup, target, manifest, null); }
            catch (Exception restoreError)
            {
                throw new IOException($"Patch failed and automatic restoration could not finish. Keep the backup at {backup}. " +
                    $"Patch: {applyError.Message}; restore: {restoreError.Message}", applyError);
            }
            throw;
        }

        // Still under the installation lock. Cleanup must never roll back a successful patch.
        if (autoCleanBackups && manifest.ParentBackupId is not null)
        {
            try { PruneOldBackups(target, backup, manifest, log); }
            catch (Exception error) { log?.Invoke($"Backup cleanup skipped or incomplete: {error.Message}"); }
        }
        return completed;
    }

    private static void DiscardUnregisteredBackup(string backup, string originals, IEnumerable<Entry> files)
    {
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { backup, originals };
        foreach (Entry file in files.Where(file => file.Existed))
        {
            string path = PathSafety.Resolve(originals, file.Path);
            if (file.Original is not null && File.Exists(path)) File.Delete(path);
            for (string? parent = Path.GetDirectoryName(path); parent is not null && directories.Add(parent);
                 parent = Path.GetDirectoryName(parent)) { }
        }
        string metadata = PathSafety.Resolve(backup, ManifestName);
        if (File.Exists(metadata)) File.Delete(metadata);
        foreach (string directory in directories.OrderByDescending(path => path.Length))
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
    }

    private static void PruneOldBackups(string target, string newest, Manifest current, Action<string>? log)
    {
        // Follow IDs, not folder dates. Ignore legacy, interrupted, restored and unrelated backups.
        var byId = new Dictionary<string, (string Folder, Manifest Data)>();
        foreach (string folder in Directory.EnumerateDirectories(target, "EternalDownpatcher_Backup_*"))
        {
            if (folder.Equals(newest, StringComparison.OrdinalIgnoreCase) ||
                !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder),
                    @"\AEternalDownpatcher_Backup_[0-9]{8}_[0-9]{6}_[0-9a-f]{8}\z") ||
                File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)) continue;
            string path = PathSafety.Resolve(folder, ManifestName);
            if (!File.Exists(path)) continue;
            Manifest data;
            try { data = ReadManifest(path); }
            catch (Exception error) when (error is JsonException or InvalidDataException) { continue; }
            if (data is { FormatVersion: 2, Ready: true } && data.InstallationId == current.InstallationId &&
                ValidId(data.BackupId) && !byId.TryAdd(data.BackupId!, (folder, data)))
                throw new InvalidDataException("Duplicate backup ID.");
        }

        var chain = new List<(string Folder, Manifest Data)> { (newest, current) };
        while (chain[^1].Data.ParentBackupId is string id)
        {
            if (id == current.BackupId || !byId.Remove(id, out var parent))
                throw new InvalidDataException("Incomplete backup chain.");
            chain.Add(parent);
        }
        if (chain.Count < 3) return;

        // Validate both folders before breaking the chain. Never recursively delete a backup.
        var removals = chain.TakeLast(2).Reverse().Select(item =>
        {
            var (folder, data) = item;
            ValidatePlan(folder, target, data);
            string originals = PathSafety.Resolve(folder, "files");
            var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var expectedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { originals };
            foreach (Entry file in data.Files.Where(file => file.Existed))
            {
                string path = PathSafety.Resolve(originals, file.Path);
                if (!ValidStamp(file.Original) || new FileInfo(path).Length != file.Original!.Size)
                    throw new InvalidDataException($"Invalid backup file: {path}");
                expected.Add(path);
                for (string? dir = Path.GetDirectoryName(path); dir is not null && expectedDirs.Add(dir);)
                    dir = Path.GetDirectoryName(dir);
            }
            string metadata = PathSafety.Resolve(folder, ManifestName);
            var directories = new List<string> { folder };
            for (int i = 0; i < directories.Count; i++)
                foreach (string entry in Directory.EnumerateFileSystemEntries(directories[i]))
                {
                    var attributes = File.GetAttributes(entry);
                    if (attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.ReadOnly))
                        throw new IOException($"Protected backup entry: {entry}");
                    if (attributes.HasFlag(FileAttributes.Directory))
                    {
                        if (!expectedDirs.Contains(entry)) throw new IOException($"Unexpected backup directory: {entry}");
                        directories.Add(entry);
                    }
                    else if (entry != metadata && !expected.Contains(entry))
                        throw new IOException($"Unexpected backup file: {entry}");
                }
            return (folder, expected, metadata, directories);
        }).ToArray();

        var oldestKept = chain[^3];
        SaveManifest(oldestKept.Folder, oldestKept.Data with { ParentBackupId = null });
        foreach (var (folder, files, metadata, directories) in removals)
        {
            foreach (string file in files) { PathSafety.RejectLinks(file); File.Delete(file); }
            PathSafety.RejectLinks(metadata);
            File.Delete(metadata);
            foreach (string directory in directories.AsEnumerable().Reverse())
            {
                PathSafety.RejectLinks(directory);
                Directory.Delete(directory);
            }
            log?.Invoke($"Removed old backup: {folder}");
        }
    }

    internal static Task<bool> RestoreAsync(string backup, string target, IProgress<RestoreProgress>? progress = null,
        bool allowLegacy = false) => Task.Run(() => Restore(backup, target, progress is null ? null : progress.Report, allowLegacy));

    public static bool Restore(string backup, string target, Action<RestoreProgress>? progress = null, bool allowLegacy = false)
    {
        PathSafety.RejectLinks(backup);
        PathSafety.RejectLinks(target);
        if (PathSafety.Contains(backup, target))
            throw new InvalidOperationException("The restore target cannot be inside the backup folder.");
        if (!Directory.Exists(target)) throw new DirectoryNotFoundException("The game folder does not exist.");
        using IDisposable operation = AcquireLock(target);
        RequireRecoverableInstallation(target);
        string path = PathSafety.Resolve(backup, ManifestName);
        Manifest? manifest = File.Exists(path) ? ReadManifest(path) : null;
        if (manifest?.FormatVersion == 2)
        {
            RestoreVerified(backup, target, manifest, progress);
            GameDownloadOperation.ClearPending(target);
            return true;
        }
        if (manifest is not null && manifest.FormatVersion != 1)
            throw new InvalidDataException("Unsupported backup format.");
        if (!allowLegacy)
            throw new InvalidOperationException("This old backup has no integrity or restore-order information. Explicit confirmation is required.");
        if (ReadChain(target) is { CurrentBackupId: not null })
            throw new InvalidOperationException("Restore the current verified backup chain before using an older backup format.");
        RestoreLegacy(backup, target, manifest, progress);
        SaveChain(target, new(1, Guid.NewGuid().ToString("N"), null));
        GameDownloadOperation.ClearPending(target);
        return false;
    }

    internal static bool IsRestoreTarget(string target, string? backup = null)
    {
        const string exe = "DOOMEternalx64vk.exe";
        if (!Directory.Exists(target)) return false;
        if (File.Exists(PathSafety.Resolve(target, exe))) return true;
        // A missing executable can be recovered only from this installation's active backup.
        Chain? chain = ReadChain(target);
        if (chain?.CurrentBackupId is null) return false;
        if (backup is null) return true;
        string path = PathSafety.Resolve(backup, ManifestName);
        if (!File.Exists(path)) return false;
        Manifest saved = ReadManifest(path);
        return saved is { FormatVersion: 2, Ready: true, Files.Length: > 0 } &&
            saved.InstallationId == chain.InstallationId && saved.BackupId == chain.CurrentBackupId &&
            saved.Files.Any(file => file is { Existed: true } && string.Equals(file.Path, exe, StringComparison.OrdinalIgnoreCase)) &&
            File.Exists(PathSafety.Resolve(backup, "files/" + exe));
    }

    internal static bool RequiresLegacyConfirmation(string backup)
    {
        try
        {
            string path = PathSafety.Resolve(backup, ManifestName);
            return !File.Exists(path) || ReadManifest(path).FormatVersion == 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or InvalidDataException)
        { return false; }
    }

    internal static IDisposable BeginDirectUpdate(string target, Action? validate = null, CancellationToken token = default, Action<string>? log = null)
    {
        IDisposable operation = AcquireLock(target);
        try
        {
            Chain? chain = ReadChain(target);
            if (chain?.Pending == true)
                throw new InvalidOperationException("Restore the interrupted backup operation before updating the game directly.");
            validate?.Invoke();
            if (!GameDownloadOperation.HasPending(target))
            {
                chain ??= new(1, Guid.NewGuid().ToString("N"), null, CreatedForDirectUpdate: true);
                log?.Invoke("Recording the current game files before the direct update.");
                SaveChain(target, chain with { BeforeDirectUpdate = InstallationHash(target, token) });
            }
            else if (chain is { CurrentBackupId: not null, BeforeDirectUpdate: null })
                CompleteDirectUpdate(target); // An interrupted older update has no record of the original files.
            return operation;
        }
        catch { operation.Dispose(); throw; }
    }

    // Call this under the installation lock after verification and before clearing the pending marker
    internal static void CompleteDirectUpdate(string target)
    {
        Chain? chain = ReadChain(target);
        if (chain is not null && (chain.CurrentBackupId is not null || chain.BeforeDirectUpdate is not null))
            SaveChain(target, new(1, Guid.NewGuid().ToString("N"), null));
    }

    internal static bool TryRecoverUnchangedDirectUpdate(string target)
    {
        Chain? chain = ReadChain(target);
        if (chain?.BeforeDirectUpdate is null) return true;
        if (InstallationHash(target, default) != chain.BeforeDirectUpdate) return false;
        // If the app stops between these writes, the next run can repeat the check
        GameDownloadOperation.ClearPending(target);
        // A chain created solely for this attempt would block resuming the original standalone download.
        if (chain.CreatedForDirectUpdate && chain.CurrentBackupId is null && !chain.Pending)
            File.Delete(PathSafety.Resolve(target, ChainName));
        else
            SaveChain(target, chain with { BeforeDirectUpdate = null });
        return true;
    }

    private static void RequireRecoverableInstallation(string target)
    {
        if (!TryRecoverUnchangedDirectUpdate(target))
            throw new InvalidOperationException("The installation differs from its state before the direct update. Finish that update before applying or restoring a backup.");
    }

    private static string InstallationHash(string target, CancellationToken token)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string path in PathSafety.InstallationFiles(target, skipBackups: true, token).Order(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(path));
            hash.AppendData([0]); // A zero byte separates the file name from its fixed length hash
            hash.AppendData(Convert.FromHexString(Stamp(PathSafety.Resolve(target, path), token).Sha256));
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void RestoreVerified(string backup, string target, Manifest manifest, Action<RestoreProgress>? progress)
    {
        ValidatePlan(backup, target, manifest);
        if (!manifest.Ready || !ValidId(manifest.InstallationId) || !ValidId(manifest.BackupId) ||
            (manifest.ParentBackupId is not null && !ValidId(manifest.ParentBackupId)))
            throw new InvalidDataException("The backup is incomplete or its recovery metadata is invalid.");
        Chain? chain = ReadChain(target);
        if (chain is null || chain.InstallationId != manifest.InstallationId || chain.CurrentBackupId != manifest.BackupId)
            throw new InvalidOperationException("This backup is not the current step for this installation. Restore backups in reverse order.");
        string originals = Path.Combine(backup, "files");
        // Check every backup file and its destination before copying anything back
        foreach (Entry file in manifest.Files)
        {
            if (!ValidStamp(file.Patched) || (file.Existed ? !ValidStamp(file.Original) : file.Original is not null))
                throw new InvalidDataException($"Missing or invalid backup hashes: {file.Path}");
            if (file.Existed && !Same(Stamp(PathSafety.Resolve(originals, file.Path)), file.Original))
                throw new InvalidDataException($"Backup file integrity check failed: {file.Path}");
            RequireCurrentFile(target, file, allowPatched: true);
        }
        SaveChain(target, chain with { Pending = true });
        int completed = 0;
        progress?.Invoke(new(0, manifest.Files.Length, null));
        foreach (Entry file in manifest.Files.Reverse())
        {
            progress?.Invoke(new(completed, manifest.Files.Length, file.Path));
            FileStamp? current = RequireCurrentFile(target, file, allowPatched: true);
            string destination = PathSafety.Resolve(target, file.Path);
            if (file.Existed)
            {
                if (!Same(current, file.Original)) CopyFile(PathSafety.Resolve(originals, file.Path), destination, file.Original);
            }
            else if (File.Exists(destination)) File.Delete(destination);
            completed++;
            progress?.Invoke(new(completed, manifest.Files.Length, null));
        }
        RemoveEmptyCreatedDirectories(target, manifest);
        SaveChain(target, chain with { CurrentBackupId = manifest.ParentBackupId, Pending = false });
    }

    private static FileStamp? RequireCurrentFile(string target, Entry file, bool allowPatched, CancellationToken token = default)
    {
        string path = PathSafety.Resolve(target, file.Path);
        if (Directory.Exists(path)) throw new IOException($"A folder blocks the destination file: {file.Path}");
        FileStamp? actual = File.Exists(path) ? Stamp(path, token) : null;
        if (allowPatched && actual is null) return null;
        if ((file.Existed ? Same(actual, file.Original) : actual is null) || (allowPatched && Same(actual, file.Patched))) return actual;
        throw new InvalidOperationException($"The game file changed outside this backup operation: {file.Path}");
    }

    private static void ValidatePlan(string backup, string target, Manifest manifest)
    {
        if (manifest.Files is null || manifest.Files.Length == 0 || manifest.CreatedDirectories is null)
            throw new InvalidDataException("Unsupported or incomplete backup manifest.");
        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        foreach (Entry file in manifest.Files)
        {
            if (file is null) throw new InvalidDataException("Invalid backup entry.");
            RejectMetadataPath(file.Path);
            string destination = PathSafety.Resolve(target, file.Path);
            if (!paths.Add(destination) || Directory.Exists(destination) || PathSafety.Contains(backup, destination))
                throw new InvalidDataException($"Invalid restore destination: {file.Path}");
            if (file.Existed && !File.Exists(PathSafety.Resolve(Path.Combine(backup, "files"), file.Path)))
                throw new FileNotFoundException($"Missing backup file: {file.Path}");
        }
        foreach (string directory in manifest.CreatedDirectories)
        {
            RejectMetadataPath(directory);
            string destination = PathSafety.Resolve(target, directory);
            if (PathSafety.Contains(backup, destination)) throw new InvalidDataException("The backup cannot be a restore destination.");
        }
    }

    private static void RestoreLegacy(string backup, string target, Manifest? manifest, Action<RestoreProgress>? progress)
    {
        if (manifest is not null)
        {
            ValidatePlan(backup, target, manifest);
            int completed = 0;
            progress?.Invoke(new(0, manifest.Files.Length, null));
            foreach (Entry file in manifest.Files.Reverse())
            {
                progress?.Invoke(new(completed, manifest.Files.Length, file.Path));
                string destination = PathSafety.Resolve(target, file.Path);
                if (file.Existed) CopyFile(PathSafety.Resolve(Path.Combine(backup, "files"), file.Path), destination);
                else if (File.Exists(destination)) File.Delete(destination);
                completed++;
                progress?.Invoke(new(completed, manifest.Files.Length, null));
            }
            RemoveEmptyCreatedDirectories(target, manifest);
            return;
        }
        string[] files = EnumeratePayload(backup).ToArray();
        if (files.Length == 0) throw new InvalidDataException("The backup contains no files.");
        foreach (string file in files) PathSafety.Resolve(target, file);
        progress?.Invoke(new(0, files.Length, null));
        for (int index = 0; index < files.Length; index++)
        {
            string file = files[index];
            progress?.Invoke(new(index, files.Length, file));
            CopyFile(PathSafety.Resolve(backup, file), PathSafety.Resolve(target, file));
            progress?.Invoke(new(index + 1, files.Length, null));
        }
    }

    private static void RemoveEmptyCreatedDirectories(string target, Manifest manifest)
    {
        foreach (string directory in manifest.CreatedDirectories.OrderByDescending(path => path.Length))
        {
            string path = PathSafety.Resolve(target, directory);
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
        }
    }

    private static Manifest ReadManifest(string path)
    {
        if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new InvalidDataException("The backup manifest is too large.");
        return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid backup manifest.");
    }

    private static Chain? ReadChain(string target)
    {
        string path = PathSafety.Resolve(target, ChainName);
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Invalid backup recovery state.");
        Chain? chain = JsonSerializer.Deserialize<Chain>(File.ReadAllText(path));
        if (chain is not { FormatVersion: 1 } || !ValidId(chain.InstallationId) ||
            (chain.CurrentBackupId is not null && !ValidId(chain.CurrentBackupId)) || (chain.Pending && chain.CurrentBackupId is null))
            throw new InvalidDataException("Invalid backup recovery state. Keep the backups and do not patch this folder.");
        return chain;
    }

    private static bool ValidId(string? id) => Guid.TryParseExact(id, "N", out _);
    private static bool ValidStamp(FileStamp? stamp) => stamp is { Size: >= 0, Sha256.Length: 64 } && stamp.Sha256.All(Uri.IsHexDigit);
    private static bool Same(FileStamp? first, FileStamp? second) => first is not null && second is not null &&
        first.Size == second.Size && first.Sha256.Equals(second.Sha256, StringComparison.OrdinalIgnoreCase);
    private static void SaveManifest(string backup, Manifest manifest) => SaveJson(PathSafety.Resolve(backup, ManifestName), manifest);
    private static void SaveChain(string target, Chain chain) => SaveJson(PathSafety.Resolve(target, ChainName), chain);

    private static void SaveJson<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (FileStream output = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, value, new JsonSerializerOptions { WriteIndented = true });
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal static IDisposable AcquireLock(string target)
    {
        string path = PathSafety.Resolve(target, LockName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) { throw new IOException("Could not lock the game folder. Another patch or restore operation may already be using it.", error); }
    }

    private static void RejectMetadataPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("A backup path is missing.");
        if (path.Split(['/', '\\'])[0].Equals(".DepotDownloader", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A game payload cannot replace downloader recovery metadata.");
    }

    private static FileStamp Stamp(string path, CancellationToken token = default)
    {
        using FileStream input = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
        return HashAndCopy(input, null, token);
    }

    private static FileStamp CopyFile(string source, string target, FileStamp? expected = null, CancellationToken token = default, Action<int>? copied = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temporary = target + ".eternaldownpatcher-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            FileStamp actual;
            using (FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
            using (FileStream output = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024))
            {
                actual = HashAndCopy(input, output, token, copied);
                output.Flush(flushToDisk: true);
            }
            if (expected is not null && !Same(actual, expected)) throw new InvalidDataException($"File integrity check failed while copying: {source}");
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target, true);
            return actual;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static FileStamp HashAndCopy(Stream input, Stream? output, CancellationToken token, Action<int>? copied = null)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        long size = 0;
        int count;
        while ((count = input.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, count);
            output?.Write(buffer, 0, count);
            size += count;
            copied?.Invoke(count);
        }
        token.ThrowIfCancellationRequested();
        return new(size, Convert.ToHexString(hash.GetHashAndReset()));
    }

    private static IEnumerable<string> EnumeratePayload(string root)
    {
        foreach (string path in Directory.EnumerateFileSystemEntries(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(Path.GetFileName(path), ".DepotDownloader", StringComparison.OrdinalIgnoreCase)) continue;
            PathSafety.RejectLinks(path);
            if (Directory.Exists(path))
                foreach (string file in EnumeratePayload(path)) yield return Path.GetRelativePath(root, Path.Combine(path, file));
            else yield return Path.GetRelativePath(root, path);
        }
    }
}

#endregion


#region Path checks

internal static class PathSafety
{
    internal static IEnumerable<string> InstallationFiles(string root, bool skipBackups, CancellationToken token)
    {
        Stack<string> folders = new();
        folders.Push(root);
        while (folders.TryPop(out string? folder))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            {
                token.ThrowIfCancellationRequested();
                RejectLinks(entry);
                string name = Path.GetFileName(entry);
                if (Directory.Exists(entry))
                {
                    if (folder == root && (name.Equals(".DepotDownloader", StringComparison.OrdinalIgnoreCase) ||
                        (skipBackups && name.StartsWith("EternalDownpatcher_Backup_", StringComparison.OrdinalIgnoreCase) &&
                         File.Exists(Path.Combine(entry, PatchBackup.ManifestName))))) continue;
                    folders.Push(entry);
                }
                else yield return Path.GetRelativePath(root, entry).Replace('\\', '/');
            }
        }
    }

    public static bool Contains(string parent, string path)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        string candidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return string.Equals(root, candidate, StringComparison.OrdinalIgnoreCase) ||
            candidate.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }

    public static void RequireSeparate(string first, string second)
    {
        if (Contains(first, second) || Contains(second, first))
            throw new InvalidOperationException("Choose separate folders that are not inside each other.");
    }

    public static void RejectLinks(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null;
             current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException($"Linked files and folders are not supported: {current}");
        }
    }

    public static string Resolve(string root, string relativePath)
    {
        string[] parts = relativePath.Split(['/', '\\']);
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) ||
            parts.Any(part => part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new InvalidOperationException($"Invalid backup path: {relativePath}");

        string path = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!Contains(root, path))
            throw new InvalidOperationException($"Path is outside its folder: {relativePath}");
        RejectLinks(path);
        return path;
    }

    public static void ValidateOutput(string output, string appFolder, string? gameFolder)
    {
        string full = Path.GetFullPath(output);
        if (string.Equals(Path.TrimEndingDirectorySeparator(full),
                Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full)!), StringComparison.OrdinalIgnoreCase) ||
            Contains(full, appFolder))
            throw new InvalidOperationException("Choose an output folder separate from the application folder and drive root.");
        RejectLinks(full);
        if (File.Exists(full)) throw new IOException("The output path points to a file. Choose a folder.");
        if (gameFolder is not null)
            RequireSeparate(full, gameFolder);
    }

    internal static bool TryPrepareOutput(string output, Func<bool> confirmCreation, out bool reuseExisting, out string? error)
    {
        reuseExisting = false;
        error = null;
        try
        {
            RejectLinks(output);
            if (File.Exists(output)) throw new IOException("The output path points to a file. Choose a folder.");
            if (!Directory.Exists(output))
            {
                if (!confirmCreation()) return false;
                Directory.CreateDirectory(output);
            }
            reuseExisting = Directory.EnumerateFileSystemEntries(output).Any();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            error = exception.Message;
            return false;
        }
    }
}

#endregion

#endregion
