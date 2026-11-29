using System.Security.Cryptography;

namespace EternalDownpatcher.WinForms;

internal static class DownloadedPayload
{
    internal static bool Matches(string path, ManifestFile expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(path)) return false;
        using FileStream input = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 128 * 1024, FileOptions.SequentialScan);
        if (input.Length != expected.Size) return false;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        byte[] buffer = new byte[128 * 1024];
        int count;
        while ((count = input.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, count);
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash.GetHashAndReset()).Equals(expected.Sha1, StringComparison.OrdinalIgnoreCase);
    }

    internal static Task VerifyInstallationAsync(string folder, ManifestSelection selection, CancellationToken token,
        Action<int, int, string>? progress = null) => VerifyFilesAsync(folder, selection.TargetFiles, token, progress);

    internal static Task VerifyRetainedAsync(string folder, ManifestSelection selection, CancellationToken token)
    {
        HashSet<string> replaced = selection.Files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return VerifyFilesAsync(folder, selection.TargetFiles.Where(file => !replaced.Contains(file.Path)).ToArray(), token, null);
    }

    internal static async Task VerifyAsync(string folder, ManifestSelection selection, CancellationToken token,
        Action<int, int, string>? progress = null)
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
        await VerifyFilesAsync(folder, files, token, progress).ConfigureAwait(false);
    }

    private static async Task VerifyFilesAsync(string folder, ManifestFile[] expectedFiles, CancellationToken token,
        Action<int, int, string>? progress)
    {
        token.ThrowIfCancellationRequested();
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
            string sha1 = Convert.ToHexString(await SHA1.HashDataAsync(input, token).ConfigureAwait(false));
            if (!sha1.Equals(file.Sha1, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Downloaded file hash does not match the target manifest: {file.Path}");
        }
        token.ThrowIfCancellationRequested();
    }
}
