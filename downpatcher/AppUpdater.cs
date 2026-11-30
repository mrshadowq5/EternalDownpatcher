using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EternalDownpatcher.WinForms;

internal sealed record AppRelease(string Version, Uri Download, string Sha256, string Notes);

internal static class AppUpdater
{
    private const string Repo = "mrshadowq5/EternalDownpatcher";
    private const string StagePrefix = ".eternal-update-";
    private const string Journal = "pending.json";
    private const long ArchiveLimit = 96L * 1024 * 1024;
    private static readonly string[] RuntimeFiles = ["EternalDownpatcher.exe", "EternalDownpatcher.dll",
        "EternalDownpatcher.runtimeconfig.json", "EternalDownpatcher.deps.json"];
    private sealed record Entry(string Path, bool Existed);

    internal static bool SupportsAutomaticUpdate(string install) =>
        !File.Exists(Path.Combine(install, "coreclr.dll")) &&
        RuntimeFiles.All(name => File.Exists(Path.Combine(install, name)));

    internal static async Task<AppRelease?> CheckAsync(HttpClient client, string installed, CancellationToken token)
    {
        using var response = await client.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest",
            HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        await AppUpdateRateLimitException.ThrowIfLimitedAsync(response, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using MemoryStream body = new();
        await DepotDownloaderSetup.CopyResponseAsync(response, body, 2 * 1024 * 1024, null, token).ConfigureAwait(false);
        using var json = JsonDocument.Parse(body.ToArray());
        var release = json.RootElement;
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        string tag = release.GetProperty("tag_name").GetString() ?? "";
        string number = tag.TrimStart('v', 'V');
        if (!Version.TryParse(number, out var next) || !Version.TryParse(installed.Split('+')[0], out var current)
            || Normalized(next) <= Normalized(current)) return null;
        string name = $"DEDownpatcher{number}-win-x64.zip";
        string url = $"https://github.com/{Repo}/releases/download/{tag}/{name}";
        foreach (JsonElement asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name || asset.GetProperty("browser_download_url").GetString() != url) continue;
            string? digest = asset.TryGetProperty("digest", out var value) ? value.GetString() : null;
            if (digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ||
                digest.Length != 71 || !digest[7..].All(Uri.IsHexDigit))
                throw new InvalidDataException("Missing release archive SHA-256.");
            return new(number, new Uri(url), digest[7..], release.GetProperty("body").GetString() ?? "");
        }
        return null;
    }

    private static Version Normalized(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    internal static async Task<string> PrepareAsync(string install, AppRelease release, HttpClient client,
        IProgress<DepotSetupProgress> progress, CancellationToken token)
    {
        string stage = PathSafety.Resolve(install, StagePrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            string zipPath = Path.Combine(stage, "release.zip");
            using var response = await client.GetAsync(release.Download, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using (var zip = new FileStream(zipPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                await DepotDownloaderSetup.CopyResponseAsync(response, zip, ArchiveLimit, progress, token, "AppUpdateDownload").ConfigureAwait(false);
                progress.Report(new("AppUpdateVerify"));
                zip.Position = 0;
                var hash = await SHA256.HashDataAsync(zip, token).ConfigureAwait(false);
                if (!Convert.ToHexString(hash).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Release archive SHA-256 does not match GitHub.");
            }

            string payload = Path.Combine(stage, "payload");
            Directory.CreateDirectory(payload);
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                long total = 0;
                if (archive.Entries.Count > 4096) throw new InvalidDataException("Too many files in the update.");
                foreach (var entry in archive.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith('/')) continue;
                    if (!Allowed(name) || entry.Length > 256L * 1024 * 1024 - total)
                        throw new InvalidDataException($"Unexpected file in update: {name}");
                    total += entry.Length;
                    string path = PathSafety.Resolve(payload, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var input = entry.Open();
                    await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await input.CopyToAsync(output, token).ConfigureAwait(false);
                }
            }
            foreach (string name in RuntimeFiles.Append("data/versions.json"))
                if (!File.Exists(PathSafety.Resolve(payload, name))) throw new InvalidDataException($"Missing update file: {name}");
            foreach (string name in RuntimeFiles.Take(2))
                if (FileVersionInfo.GetVersionInfo(Path.Combine(payload, name)).ProductVersion?.Split('+')[0] != release.Version)
                    throw new InvalidDataException("The package version does not match the release.");
            var runner = Directory.CreateDirectory(Path.Combine(stage, "runner"));
            foreach (string name in RuntimeFiles)
                File.Copy(PathSafety.Resolve(install, name), Path.Combine(runner.FullName, name));
            token.ThrowIfCancellationRequested();
            File.Delete(zipPath);
            return stage;
        }
        catch { Clean(install, stage); throw; }
    }

    private static bool Allowed(string path) => RuntimeFiles.Contains(path, StringComparer.OrdinalIgnoreCase) ||
        path.Equals("LICENSE", StringComparison.OrdinalIgnoreCase) || path.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("data/", StringComparison.OrdinalIgnoreCase);

    private static bool IsStage(string install, string stage)
    {
        var dir = new DirectoryInfo(stage);
        return string.Equals(dir.Parent?.FullName, Path.TrimEndingDirectorySeparator(Path.GetFullPath(install)), StringComparison.OrdinalIgnoreCase) &&
            dir.Name.StartsWith(StagePrefix, StringComparison.Ordinal) && Guid.TryParseExact(dir.Name[StagePrefix.Length..], "N", out _);
    }

    internal static void Clean(string install, string stage)
    {
        if (!IsStage(install, stage) || !Directory.Exists(stage)) return;
        try
        {
            PathSafety.RejectLinks(stage);
            if (!File.Exists(Path.Combine(stage, Journal))) Directory.Delete(stage, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    internal static void LaunchHelper(string stage, bool recover)
    {
        string runner = PathSafety.Resolve(stage, "runner/EternalDownpatcher.exe");
        var info = new ProcessStartInfo(runner) { WorkingDirectory = Path.GetDirectoryName(runner)!, UseShellExecute = false };
        info.ArgumentList.Add(recover ? "--recover-app-update" : "--apply-app-update");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        using var child = Process.Start(info) ?? throw new IOException("Could not start the update helper.");
    }

    internal static bool RecoverAtStartup(string install)
    {
        foreach (string stage in Directory.EnumerateDirectories(install, StagePrefix + "*"))
        {
            if (!IsStage(install, stage)) continue;
            PathSafety.RejectLinks(stage);
            if (File.Exists(Path.Combine(stage, Journal)))
            {
                LaunchHelper(stage, recover: true);
                return true;
            }
            if (File.Exists(Path.Combine(stage, "complete"))) Clean(install, stage);
        }
        return false;
    }

    internal static void RunHelper(int parentId, bool recover)
    {
        var runner = new DirectoryInfo(AppContext.BaseDirectory);
        var stage = runner.Parent ?? throw new InvalidDataException();
        var install = stage.Parent ?? throw new InvalidDataException();
        if (runner.Name != "runner" || !IsStage(install.FullName, stage.FullName)) throw new InvalidDataException("Invalid updater folder.");
        PathSafety.RejectLinks(runner.FullName);
        Process? parent = null;
        try { parent = Process.GetProcessById(parentId); }
        catch (ArgumentException) { }
        using (parent)
            if (parent is not null && !parent.WaitForExit(30000)) throw new IOException("Close EternalDownpatcher and retry.");
        string lockId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(install.FullName.ToUpperInvariant())));
        using var mutex = new Mutex(false, @"Local\EternalDownpatcher-Update-" + lockId);
        bool entered;
        try { entered = mutex.WaitOne(0); } catch (AbandonedMutexException) { entered = true; }
        if (!entered) return;
        try
        {
            if (recover)
            {
                if (File.Exists(Path.Combine(stage.FullName, Journal))) Rollback(install.FullName, stage.FullName);
            }
            else
            {
                var incoming = FileVersionInfo.GetVersionInfo(Path.Combine(stage.FullName, "payload", RuntimeFiles[1]));
                var existing = FileVersionInfo.GetVersionInfo(Path.Combine(install.FullName, RuntimeFiles[1]));
                if (Version.Parse(incoming.FileVersion!) > Version.Parse(existing.FileVersion!))
                {
                    try { Install(install.FullName, stage.FullName); }
                    catch (Exception error) when (!File.Exists(Path.Combine(stage.FullName, Journal)))
                    {
                        string language = UserSettingsStore.Load().Language;
                        MessageBox.Show(string.Format(MainForm.T(language, "AppUpdateFailed"), error.Message),
                            MainForm.T(language, "AppUpdateTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
            File.WriteAllText(Path.Combine(stage.FullName, "complete"), "");
            var info = new ProcessStartInfo(Path.Combine(install.FullName, RuntimeFiles[0])) { WorkingDirectory = install.FullName, UseShellExecute = false };
            info.ArgumentList.Add("--after-app-update");
            info.ArgumentList.Add(Environment.ProcessId.ToString());
            using var restarted = Process.Start(info);
        }
        finally { mutex.ReleaseMutex(); }
    }

    internal static void Install(string install, string stage)
    {
        string payload = Path.Combine(stage, "payload");
        var entries = Directory.GetFiles(payload, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(payload, p).Replace('\\', '/'))
            .OrderBy(p => RuntimeFiles.Contains(p) ? 1 : 0)
            .Select(p => new Entry(p, File.Exists(PathSafety.Resolve(install, p)))).ToArray();
        if (entries.Length == 0 || entries.Any(e => !Allowed(e.Path))) throw new InvalidDataException("Unexpected update layout.");
        string journal = Path.Combine(stage, Journal);
        using (var file = new FileStream(journal + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, entries);
            file.Flush(true);
        }
        File.Move(journal + ".tmp", journal);
        try
        {
            foreach (var entry in entries)
            {
                string dest = PathSafety.Resolve(install, entry.Path);
                string src = PathSafety.Resolve(payload, entry.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (entry.Existed)
                {
                    string backup = PathSafety.Resolve(stage, "backup/" + entry.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Replace(src, dest, backup);
                }
                else File.Move(src, dest);
            }
            File.Delete(journal);
        }
        catch
        {
            Rollback(install, stage);
            throw;
        }
    }

    private static void Rollback(string install, string stage)
    {
        string journal = Path.Combine(stage, Journal);
        var entries = JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(journal)) ?? throw new InvalidDataException();
        foreach (var entry in entries.Reverse())
        {
            if (!Allowed(entry.Path)) throw new InvalidDataException();
            string dest = PathSafety.Resolve(install, entry.Path);
            string backup = PathSafety.Resolve(stage, "backup/" + entry.Path);
            if (entry.Existed && File.Exists(backup)) File.Move(backup, dest, true);
            else if (!entry.Existed && !File.Exists(PathSafety.Resolve(stage, "payload/" + entry.Path))) File.Delete(dest);
        }
        File.Delete(journal);
    }
}

