using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EternalDownpatcher.WinForms;

#region Release discovery, installation and retries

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
        if (!IsNewerStable(number, installed)) return null;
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

    internal static async Task<AppRelease?> CheckReleasePageAsync(HttpClient client, string installed, CancellationToken token)
    {
        string releases = $"https://github.com/{Repo}/releases";
        using var latest = await client.GetAsync(releases + "/latest", HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (latest.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        latest.EnsureSuccessStatusCode();
        string prefix = releases + "/tag/";
        string? address = latest.RequestMessage?.RequestUri?.AbsoluteUri;
        if (address is null || !address.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException("GitHub did not return the latest release tag.");
        string tag = address[prefix.Length..];
        if (!Regex.IsMatch(tag, @"\A[vV]?[0-9]+(?:\.[0-9]+){1,3}\z")) return null;
        string number = tag.TrimStart('v', 'V');
        if (!IsNewerStable(number, installed)) return null;

        var assetsUri = new Uri($"{releases}/expanded_assets/{tag}");
        using var assets = await client.GetAsync(assetsUri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        assets.EnsureSuccessStatusCode();
        if (assets.RequestMessage?.RequestUri != assetsUri) throw new InvalidDataException("Unexpected release asset page.");
        using var body = new MemoryStream();
        await DepotDownloaderSetup.CopyResponseAsync(assets, body, 2 * 1024 * 1024, null, token).ConfigureAwait(false);
        string name = $"DEDownpatcher{number}-win-x64.zip";
        var download = new Uri($"{releases}/download/{tag}/{name}");
        // Each list item describes one asset. Never borrow a checksum from a neighbouring download.
        foreach (string row in Encoding.UTF8.GetString(body.ToArray()).Split("</li>"))
        {
            if (!row.Contains($"href=\"{download.AbsolutePath}\"", StringComparison.Ordinal)) continue;
            var digest = Regex.Match(row, @">sha256:([a-fA-F0-9]{64})<");
            if (!digest.Success) throw new InvalidDataException("Missing release archive SHA-256.");
            return new(number, download, digest.Groups[1].Value, "");
        }
        return null;
    }

    private static FileVersionInfo ReadVersionInfo(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.Length >= 260 && !full.StartsWith(@"\\?\", StringComparison.Ordinal))
            full = full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
        return FileVersionInfo.GetVersionInfo(full);
    }

    internal static bool IsNewerStable(string number, string installed)
    {
        string[] current = installed.Split('+')[0].Split('-', 2);
        if (!Version.TryParse(number, out var next) || !Version.TryParse(current[0], out var previous)) return false;
        int order = Normalized(next).CompareTo(Normalized(previous));
        return order > 0 || (order == 0 && current.Length == 2);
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
                if (ReadVersionInfo(Path.Combine(payload, name)).ProductVersion?.Split('+')[0] != release.Version)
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
                var incoming = ReadVersionInfo(Path.Combine(stage.FullName, "payload", RuntimeFiles[1]));
                var existing = ReadVersionInfo(Path.Combine(install.FullName, RuntimeFiles[1]));
                if (IsNewerStable(incoming.ProductVersion!.Split('+')[0], existing.ProductVersion!))
                {
                    try { Install(install.FullName, stage.FullName); }
                    catch (Exception error) when (!File.Exists(Path.Combine(stage.FullName, Journal)))
                    {
                        string language = UserSettingsStore.Load().Language;
                        Dialogs.ShowUpdateError(language, error.Message);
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

internal sealed class AppUpdateRateLimitException(DateTimeOffset retryAt) : HttpRequestException("GitHub rate limit exceeded")
{
    internal DateTimeOffset RetryAt { get; } = retryAt;

    internal static async Task ThrowIfLimitedAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)) return;

        var headers = response.Headers;
        var retry = headers.RetryAfter;
        bool exhausted = headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.Contains("0");
        if (response.StatusCode == HttpStatusCode.Forbidden && !exhausted && retry is null &&
            !MentionsRateLimit(response.ReasonPhrase))
        {
            using var body = new MemoryStream();
            await DepotDownloaderSetup.CopyResponseAsync(response, body, 64 * 1024, null, token).ConfigureAwait(false);
            if (!MentionsRateLimit(Encoding.UTF8.GetString(body.ToArray()))) return;
        }

        var now = DateTimeOffset.UtcNow;
        var until = retry?.Date ?? DateTimeOffset.MinValue;
        if (retry?.Delta is { } delay) until = now + delay;
        if (exhausted && headers.TryGetValues("X-RateLimit-Reset", out var reset) &&
            long.TryParse(reset.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds) &&
            seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            var resetTime = DateTimeOffset.FromUnixTimeSeconds(seconds);
            if (resetTime > until) until = resetTime;
        }
        throw new AppUpdateRateLimitException(until > now ? until : now.AddMinutes(1));
    }

    private static bool MentionsRateLimit(string? text) =>
        text?.Contains("rate limit", StringComparison.OrdinalIgnoreCase) == true ||
        text?.Contains("rate-limit", StringComparison.OrdinalIgnoreCase) == true;
}

internal sealed class AppUpdateRetry(string cacheFolder)
{
    internal async Task<AppRelease?> CheckAsync(Func<CancellationToken, Task<AppRelease?>> check,
        Action<DateTimeOffset, bool> reportLimit, CancellationToken token,
        Func<CancellationToken, Task<AppRelease?>>? checkReleasePage = null)
    {
        var until = ReadDeadline();
        bool isRetry = until > DateTimeOffset.UtcNow;
        bool enteringCooldown = isRetry;

        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (enteringCooldown)
            {
                enteringCooldown = false;
                if (checkReleasePage is not null)
                {
                    try
                    {
                        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
                        request.CancelAfter(TimeSpan.FromSeconds(20));
                        return await checkReleasePage(request.Token);
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested &&
                        ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
                    {
                        // Keep the scheduled API retry if GitHub's release page is unavailable too.
                    }
                }
                reportLimit(until, true);
            }
            var delay = until - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.Zero)
            {
                // A later deadline from another running copy takes precedence.
                await Task.Delay(delay < TimeSpan.FromDays(1) ? delay : TimeSpan.FromDays(1), token);
                var sharedDeadline = ReadDeadline();
                if (sharedDeadline > until)
                {
                    until = sharedDeadline;
                    reportLimit(until, true);
                }
                continue;
            }

            try
            {
                using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
                request.CancelAfter(TimeSpan.FromSeconds(15));
                return await check(request.Token);
            }
            catch (AppUpdateRateLimitException limit)
            {
                until = limit.RetryAt;
                Remember(until);
                token.ThrowIfCancellationRequested();
                if (isRetry)
                {
                    reportLimit(until, false);
                    return null;
                }
                isRetry = true;
                enteringCooldown = true;
            }
        }
    }

    // Independent deadlines let concurrent app instances extend the wait without overwriting each other.
    private void Remember(DateTimeOffset until)
    {
        try
        {
            Directory.CreateDirectory(cacheFolder);
            string file = until.UtcTicks.ToString(CultureInfo.InvariantCulture) + ".until";
            using var marker = File.Open(Path.Combine(cacheFolder, file), FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private DateTimeOffset ReadDeadline()
    {
        long latest = 0;
        long now = DateTimeOffset.UtcNow.UtcTicks;
        try
        {
            if (!Directory.Exists(cacheFolder)) return DateTimeOffset.MinValue;
            foreach (string file in Directory.EnumerateFiles(cacheFolder, "*.until"))
            {
                if (!long.TryParse(Path.GetFileNameWithoutExtension(file), NumberStyles.None, CultureInfo.InvariantCulture,
                        out long ticks) || ticks > DateTimeOffset.MaxValue.UtcTicks) continue;
                if (ticks > now) latest = Math.Max(latest, ticks);
                else
                {
                    try { File.Delete(file); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return new DateTimeOffset(latest, TimeSpan.Zero);
    }
}

#endregion

#region Update button

public sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer _appUpdateTimer = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer _appCheckCooldown = new() { Interval = 5000 };
    private readonly Button _appUpdateButton = new();
    private readonly bool _appUpdateSupported = AppUpdater.SupportsAutomaticUpdate(AppContext.BaseDirectory);
    private readonly Func<HttpClient> _createAppUpdateClient;
    private readonly AppUpdateRetry _appUpdateRetry;
    private CancellationTokenSource? _appUpdateCheck;
    private AppRelease? _availableAppRelease;
    private bool _appInstallRequested;
    private bool _appUpdatePromptOpen;

    private void RefreshAppUpdateButton()
    {
        var release = _availableAppRelease;
        _appUpdateButton.Visible = _appUpdateSupported;
        _appUpdateButton.Enabled = _appUpdateSupported && _appUpdateCheck is null && (release is not null || !_appCheckCooldown.Enabled)
            && !_isRunning && !_appInstallRequested && !_appUpdatePromptOpen;
        string hint = release is not null ? LF("AppUpdateInstallHint", release.Version)
            : _appUpdateCheck is not null ? L("AppUpdateChecking")
            : _appCheckCooldown.Enabled ? L("AppUpdateCooldown")
            : L("AppUpdateCheckHint");
        SetButtonHint(_appUpdateButton, hint);
        ApplyThemeToControl(_appUpdateButton, GetThemePalette(_isDarkTheme), _isDarkTheme);
    }

    private async void AppUpdateButton_Click(object? sender, EventArgs e)
    {
        if (!_appUpdateButton.Enabled) return;
        if (_availableAppRelease is null)
        {
            await CheckAppUpdateAsync(manual: true);
            return;
        }
        _appInstallRequested = true;
        RefreshAppUpdateButton();
        _appUpdateTimer.Start();
        InstallPendingAppUpdate(sender, e);
    }

    private async Task CheckAppUpdateAsync(bool manual = false)
    {
        if (!_appUpdateSupported || _appUpdateCheck is not null || _appCheckCooldown.Enabled) return;
        using var cancellation = new CancellationTokenSource();
        _appUpdateCheck = cancellation;
        _appCheckCooldown.Start();
        RefreshAppUpdateButton();
        if (manual) WriteLog(L("AppUpdateChecking"));
        try
        {
            using var client = _createAppUpdateClient();
            bool limited = false;
            var release = await _appUpdateRetry.CheckAsync(token => AppUpdater.CheckAsync(client, AppVersion, token),
                (until, willRetry) =>
                {
                    limited = !willRetry;
                    WriteLog(LF(willRetry ? "AppUpdateRateLimited" : "AppUpdateRateLimitedAgain", until.ToLocalTime()));
                },
                cancellation.Token, token => AppUpdater.CheckReleasePageAsync(client, AppVersion, token));
            if (cancellation.IsCancellationRequested || IsDisposed || Disposing) return;
            _availableAppRelease = release;
            if (release is not null)
                WriteLog(LF("AppUpdateAvailable", release.Version));
            else
            {
                _appUpdateTimer.Stop();
                if (manual && !limited) WriteLog(L("AppUpdateNone"));
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or
            System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or OperationCanceledException)
        {
            if (!IsDisposed && !Disposing && !cancellation.IsCancellationRequested)
                WriteLog(LF("AppUpdateCheckFailed", error.Message));
        }
        finally
        {
            _appUpdateCheck = null;
            if (_availableAppRelease is null) _appInstallRequested = false;
            if (!IsDisposed && !Disposing) RefreshAppUpdateButton();
        }
    }

    private void InstallPendingAppUpdate(object? sender, EventArgs e)
    {
        if (!_appInstallRequested || _availableAppRelease is not { } release || _isRunning || _depotUpdatePromptOpen || _appUpdatePromptOpen ||
            !Visible || !Enabled || IsDisposed || Disposing || OwnedForms.Length > 0) return;
        _appUpdateTimer.Stop();
        _appUpdatePromptOpen = true;
        string? stage = null;
        try
        {
            var result = Dialogs.ShowProgress(this, _userSettings.Language, _isDarkTheme, async (status, token) =>
            {
                using var client = _createAppUpdateClient();
                stage = await AppUpdater.PrepareAsync(AppContext.BaseDirectory, release, client, status, token);
            }, out var error, appUpdate: true);
            if (result == DialogResult.Abort) throw error ?? new IOException();
            if (result != DialogResult.OK || stage is null) return;
            AppUpdater.LaunchHelper(stage, recover: false);
            stage = null; // The helper now owns the staged files.
            _availableAppRelease = null;
            RefreshAppUpdateButton();
            Close();
        }
        catch (Exception error) { ShowErrorKey("AppUpdateFailed", error.Message); }
        finally
        {
            _appUpdatePromptOpen = false;
            _appInstallRequested = false;
            if (stage is not null) AppUpdater.Clean(AppContext.BaseDirectory, stage);
            if (!IsDisposed && !Disposing) RefreshAppUpdateButton();
        }
    }
}

#endregion
