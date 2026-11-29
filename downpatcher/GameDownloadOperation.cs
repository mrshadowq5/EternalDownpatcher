using System.Text.Json;

namespace EternalDownpatcher.WinForms;

internal sealed record GameDownloadPlan(bool Standalone, bool CreateBackup, bool ValidateFiles,
    string OutputFolder, string? GameFolder, string[] ManifestIds, string[]? FilesToApply = null)
{
    internal bool Direct => !Standalone && !CreateBackup;
    internal string DownloadFolder => Direct ? GameFolder ?? throw new InvalidOperationException("Select the game folder.") : OutputFolder;
    internal bool VerifyExistingFiles => Direct || ValidateFiles;
}

internal sealed record GameDownloadResult(string? BackupFolder, int AppliedFiles);

internal static class GameDownloadOperation
{
    private const string PendingName = ".DepotDownloader/eternaldownpatcher-pending.json";
    private sealed record PendingUpdate(int FormatVersion, string[] ManifestIds);

    internal static string[]? ReadPending(string gameFolder)
    {
        try
        {
            string path = PathSafety.Resolve(gameFolder, PendingName);
            if (!File.Exists(path) || new FileInfo(path).Length > 4096) return null;
            PendingUpdate? pending = JsonSerializer.Deserialize<PendingUpdate>(File.ReadAllText(path));
            return pending is { FormatVersion: 1, ManifestIds.Length: 8 } &&
                pending.ManifestIds.All(id => ulong.TryParse(id, out ulong number) && number != 0) ? pending.ManifestIds : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        { return null; }
    }

    internal static bool HasPending(string gameFolder) => File.Exists(PathSafety.Resolve(gameFolder, PendingName));

    internal static void ClearPending(string gameFolder)
    {
        string path = PathSafety.Resolve(gameFolder, PendingName);
        if (File.Exists(path)) File.Delete(path);
    }

    internal static async Task<GameDownloadResult> ExecuteAsync(GameDownloadPlan plan,
        Func<string, bool, CancellationToken, Task> download,
        Func<string, CancellationToken, Task> verifyDownloaded,
        Action verifySource, Action<string> log, Action<int> progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.ManifestIds.Length != 8 || plan.ManifestIds.Any(id => !ulong.TryParse(id, out ulong number) || number == 0))
            throw new ArgumentException("Eight valid target manifests are required.");
        if (!plan.Standalone && plan.FilesToApply is not { Length: > 0 })
            throw new InvalidDataException("The target manifests must select game files before an installation can be changed.");
        string folder = Path.GetFullPath(plan.DownloadFolder);
        PathSafety.RejectLinks(folder);
        if (!plan.Standalone && !plan.Direct) PathSafety.RequireSeparate(folder, plan.GameFolder!);
        if (plan.Direct && !Directory.Exists(folder)) throw new DirectoryNotFoundException("The selected game folder does not exist.");
        using IDisposable operation = await Task.Run(() => plan.Direct ? PatchBackup.BeginDirectUpdate(folder, () =>
        {
            ValidateDownloadFolder(folder, cancellationToken);
            string[]? pending = ReadPending(folder);
            if (pending is null && HasPending(folder))
                throw new InvalidDataException("The interrupted direct update has invalid recovery metadata.");
            if (pending is not null && !pending.SequenceEqual(plan.ManifestIds))
                throw new InvalidOperationException("Finish the interrupted version before selecting another target.");
        }, cancellationToken, log) : PrepareOutput(folder, plan.ManifestIds, plan.Standalone, cancellationToken), cancellationToken);
        if (plan.Direct)
        {
            string state = PathSafety.Resolve(folder, PendingName);
            Directory.CreateDirectory(Path.GetDirectoryName(state)!);
            string temporary = state + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(new PendingUpdate(1, plan.ManifestIds)));
                File.Move(temporary, state, overwrite: true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        try
        {
            await download(folder, plan.VerifyExistingFiles, cancellationToken);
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
            return new(null, 0);
        }
        cancellationToken.ThrowIfCancellationRequested();
        verifySource();
        string game = Path.GetFullPath(plan.GameFolder!);
        string backup = Path.Combine(game, "EternalDownpatcher_Backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..8]);
        log($"Backup folder: {backup}");
        log("Applying patch files...");
        int count = await Task.Run(() => PatchBackup.Apply(folder, game, backup, cancellationToken, progress, plan.FilesToApply), cancellationToken);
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

    private static IDisposable PrepareOutput(string folder, string[] manifests, bool standalone, CancellationToken token)
    {
        const string error = "Choose an empty folder, the same standalone download, or a patch folder previously prepared by this version.";
        if (!CanUseOutput(folder, manifests, standalone)) throw new IOException(error);
        IDisposable operation = PatchBackup.AcquireLock(folder);
        try
        {
            if (!CanUseOutput(folder, manifests, standalone)) throw new IOException(error);
            ValidateDownloadFolder(folder, token);
            SaveDownloadState(folder, manifests, standalone ? StandaloneState : PatchState);
            return operation;
        }
        catch { operation.Dispose(); throw; }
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
        try
        {
            string path = PathSafety.Resolve(folder, stateName);
            if (!File.Exists(path) || new FileInfo(path).Length > 4096) return false;
            PendingUpdate? state = JsonSerializer.Deserialize<PendingUpdate>(File.ReadAllText(path));
            return state is { FormatVersion: 1, ManifestIds.Length: 8 }
                && state.ManifestIds.All(id => ulong.TryParse(id, out ulong value) && value > 0)
                && (manifests is null || state.ManifestIds.SequenceEqual(manifests));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return false; }
    }

    private static void SaveDownloadState(string folder, string[] manifests, string stateName)
    {
        string path = PathSafety.Resolve(folder, stateName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new PendingUpdate(1, manifests)));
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
