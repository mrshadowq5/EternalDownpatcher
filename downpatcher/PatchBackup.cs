using System.Security.Cryptography;
using System.Text.Json;

namespace EternalDownpatcher.WinForms;

#region Backup apply and restore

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
        string? BeforeDirectUpdate = null);

    public static int Apply(string source, string target, string backup, CancellationToken cancellationToken,
        Action<int>? progress = null, IReadOnlyCollection<string>? includedFiles = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PathSafety.RequireSeparate(source, target);
        PathSafety.RejectLinks(source);
        PathSafety.RejectLinks(target);
        PathSafety.RejectLinks(backup);
        if (!Directory.Exists(target) || !PathSafety.Contains(target, backup) ||
            string.Equals(Path.GetFullPath(target), Path.GetFullPath(backup), StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(backup))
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
            return new Entry(path, File.Exists(destination), Patched: Stamp(PathSafety.Resolve(source, path), cancellationToken));
        }).ToArray();
        if (files.Length == 0) throw new InvalidOperationException("No game files were downloaded. The installation was not changed.");
        HashSet<string> newDirectories = new(StringComparer.OrdinalIgnoreCase);
        foreach (Entry file in files)
            for (string? parent = Path.GetDirectoryName(PathSafety.Resolve(target, file.Path));
                 parent is not null && !Directory.Exists(parent); parent = Path.GetDirectoryName(parent))
                newDirectories.Add(Path.GetRelativePath(target, parent));

        string originals = Path.Combine(backup, "files");
        Directory.CreateDirectory(originals);
        Manifest manifest = new(2, files, newDirectories.OrderByDescending(path => path.Length).ToArray(),
            previous.InstallationId, Guid.NewGuid().ToString("N"), previous.CurrentBackupId);
        SaveManifest(backup, manifest);
        for (int index = 0; index < files.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Entry file = files[index];
            if (file.Existed)
                files[index] = file with { Original = CopyFile(PathSafety.Resolve(target, file.Path),
                    PathSafety.Resolve(originals, file.Path), token: cancellationToken) };
        }
        manifest = manifest with { Ready = true };
        SaveManifest(backup, manifest);
        cancellationToken.ThrowIfCancellationRequested();
        // Save the recovery record before touching the first game file
        Chain active = previous with { CurrentBackupId = manifest.BackupId, Pending = true };
        SaveChain(target, active);
        try
        {
            int completed = 0;
            foreach (Entry file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequireCurrentFile(target, file, allowPatched: false, cancellationToken);
                CopyFile(PathSafety.Resolve(source, file.Path), PathSafety.Resolve(target, file.Path), file.Patched, cancellationToken);
                completed++;
                progress?.Invoke(completed);
            }
            cancellationToken.ThrowIfCancellationRequested();
            SaveChain(target, active with { Pending = false });
            return completed;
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

    internal static bool RequiresLegacyConfirmation(string backup)
    {
        try
        {
            string path = PathSafety.Resolve(backup, ManifestName);
            return !File.Exists(path) || ReadManifest(path).FormatVersion == 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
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
            if (chain is { CurrentBackupId: not null, BeforeDirectUpdate: null })
            {
                if (GameDownloadOperation.HasPending(target))
                    CompleteDirectUpdate(target); // An interrupted older update left no record of the original files
                else
                {
                    log?.Invoke("Checking existing game files before the direct update to preserve backup recovery.");
                    SaveChain(target, chain with { BeforeDirectUpdate = InstallationHash(target, token) });
                }
            }
            return operation;
        }
        catch { operation.Dispose(); throw; }
    }

    // Call this under the installation lock after verification and before clearing the pending marker
    internal static void CompleteDirectUpdate(string target)
    {
        if (ReadChain(target) is { CurrentBackupId: not null })
            SaveChain(target, new(1, Guid.NewGuid().ToString("N"), null));
    }

    internal static bool TryRecoverUnchangedDirectUpdate(string target)
    {
        Chain? chain = ReadChain(target);
        if (chain?.BeforeDirectUpdate is null) return true;
        if (InstallationHash(target, default) != chain.BeforeDirectUpdate) return false;
        // If the app stops between these writes, the next run can repeat the check
        GameDownloadOperation.ClearPending(target);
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

    private static FileStamp CopyFile(string source, string target, FileStamp? expected = null, CancellationToken token = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temporary = target + ".eternaldownpatcher-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            FileStamp actual;
            using (FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
            using (FileStream output = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024))
            {
                actual = HashAndCopy(input, output, token);
                output.Flush(flushToDisk: true);
            }
            if (expected is not null && !Same(actual, expected)) throw new InvalidDataException($"File integrity check failed while copying: {source}");
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target, true);
            return actual;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static FileStamp HashAndCopy(Stream input, Stream? output, CancellationToken token)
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
