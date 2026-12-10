using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EternalDownpatcher.WinForms;

internal static class AppUpdateChecks
{
    private sealed class Reply(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal Reply(byte[] data) : this(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) }) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(respond());
    }

    internal static async Task CheckReleaseArchiveAsync(string archive)
    {
        string version = MainForm.AppVersion;
        string name = $"DEDownpatcher{version}-win-x64.zip";
        if (Path.GetFileName(archive) != name) throw new InvalidDataException($"Expected release asset {name}");
        byte[] zip = await File.ReadAllBytesAsync(archive);
        string digest = Convert.ToHexString(SHA256.HashData(zip));
        var release = new AppRelease(version, new Uri("https://example.invalid/" + name), digest, "");
        using var client = new HttpClient(new Reply(zip));
        string install = AppContext.BaseDirectory;
        string stage = await AppUpdater.PrepareAsync(install, release, client, new Progress<DepotSetupProgress>(), default);
        try
        {
            string payload = Path.Combine(stage, "payload");
            MainForm.ValidateVersionDataFolder(Path.Combine(payload, "data"));
            foreach (string source in Directory.EnumerateFiles("assets", "*", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles("data", "*", SearchOption.AllDirectories)).Append("LICENSE"))
            {
                if (!File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(Path.Combine(payload, source))))
                    throw new InvalidDataException($"Release content differs from source: {source}");
            }
            Console.WriteLine($"PASS: {name} verified by the updater; SHA-256 {digest}");
        }
        finally { AppUpdater.Clean(install, stage); }
    }

    private static async Task CheckRateLimitsAsync(string scratch)
    {
        static HttpResponseMessage Forbidden(string message) => new(HttpStatusCode.Forbidden)
        {
            Content = new StringContent(message)
        };

        // A primary limit and a Retry-After can be present at the same time.
        var reset = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1800);
        using var primary = Forbidden("rate limit exceeded");
        primary.Headers.Add("X-RateLimit-Remaining", "0");
        primary.Headers.Add("X-RateLimit-Reset", reset.ToUnixTimeSeconds().ToString());
        primary.Headers.RetryAfter = new(TimeSpan.FromSeconds(90));
        var error = await ReadLimit(primary);
        if (error.RetryAt != reset) throw new Exception("Retried before the primary limit expired");

        using var secondary = Forbidden("""{"message":"You have exceeded a secondary rate limit."}""");
        var before = DateTimeOffset.UtcNow;
        if ((await ReadLimit(secondary)).RetryAt < before.AddMinutes(1))
            throw new Exception("Missing fallback for a headerless secondary limit");
        using var ordinary = Forbidden("""{"message":"Resource not accessible"}""");
        await AppUpdateRateLimitException.ThrowIfLimitedAsync(ordinary, default);
        using var retryDate = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        retryDate.Headers.RetryAfter = new(reset);
        if ((await ReadLimit(retryDate)).RetryAt != reset) throw new Exception("Ignored Retry-After date");
        using var retryDelta = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        retryDelta.Headers.RetryAfter = new(TimeSpan.FromSeconds(4));
        before = DateTimeOffset.UtcNow;
        var after = (await ReadLimit(retryDelta)).RetryAt;
        if (after < before.AddSeconds(4) || after > DateTimeOffset.UtcNow.AddSeconds(4))
            throw new Exception("Ignored Retry-After delay");

        string cache = Path.Combine(scratch, "rate-limit-restart");
        for (int launch = 0; launch < 2; launch++)
        {
            int calls = 0;
            bool reported = false;
            using var closed = new CancellationTokenSource();
            try
            {
                using var client = new HttpClient(new Reply(() =>
                {
                    calls++;
                    var denied = Forbidden("rate limit exceeded");
                    denied.Headers.Add("X-RateLimit-Remaining", "0");
                    denied.Headers.Add("X-RateLimit-Reset", reset.ToUnixTimeSeconds().ToString());
                    return denied;
                }));
                await new AppUpdateRetry(cache).CheckAsync(token => AppUpdater.CheckAsync(client, "1.3.4.1", token), (until, willRetry) =>
                {
                    if (until != reset || !willRetry) throw new Exception("Wrong deadline after launch");
                    reported = true;
                    closed.Cancel();
                }, closed.Token);
                throw new Exception("Did not cancel the pending retry on exit");
            }
            catch (OperationCanceledException) when (closed.IsCancellationRequested) { }
            if (!reported || calls != (launch == 0 ? 1 : 0)) throw new Exception("Restart spent a request during cooldown");
        }

        foreach (bool limitedAgain in new[] { false, true })
        {
            string folder = Path.Combine(scratch, "retry-once-" + limitedAgain);
            var firstDeadline = DateTimeOffset.UtcNow.AddMilliseconds(200);
            var reports = new List<bool>();
            int requests = 0;
            var expected = new AppRelease("1.3.5", new Uri("https://example.invalid/update.zip"), "", "");
            var result = await new AppUpdateRetry(folder).CheckAsync(token =>
            {
                if (++requests == 1) throw new AppUpdateRateLimitException(firstDeadline);
                if (DateTimeOffset.UtcNow < firstDeadline) throw new Exception("Retried too early");
                if (limitedAgain) throw new AppUpdateRateLimitException(reset);
                return Task.FromResult<AppRelease?>(expected);
            }, (until, willRetry) => reports.Add(willRetry), default);
            if (requests != 2 || result != (limitedAgain ? null : expected) ||
                !reports.SequenceEqual(limitedAgain ? new[] { true, false } : new[] { true }))
                throw new Exception("Incorrect single retry or release result");
        }
        Console.WriteLine("PASS: primary and secondary GitHub limits, restart cooldown, cancellation and one timed retry");

        static async Task<AppUpdateRateLimitException> ReadLimit(HttpResponseMessage response)
        {
            try { await AppUpdateRateLimitException.ThrowIfLimitedAsync(response, default); }
            catch (AppUpdateRateLimitException limit) { return limit; }
            throw new Exception("Expected GitHub rate limit");
        }
    }

    private static async Task CheckPublicReleasePageAsync(string scratch)
    {
        const string releases = "https://github.com/mrshadowq5/EternalDownpatcher/releases";
        const string name = "DEDownpatcher1.3.4-win-x64.zip";
        string checksum = new string('a', 64);
        string row = $"<li><a href=\"/mrshadowq5/EternalDownpatcher/releases/download/1.3.4/{name}\">zip</a><span>sha256:{checksum}</span></li>";
        int api = 0, pages = 0;
        using var client = new HttpClient(new Reply(() =>
        {
            bool tag = pages++ % 2 == 0;
            string path = tag ? "/tag/1.3.4" : "/expanded_assets/1.3.4";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, releases + path),
                Content = new StringContent(tag ? "" : row)
            };
        }));
        var retry = new AppUpdateRetry(Path.Combine(scratch, "release-page-fallback"));
        for (int launch = 0; launch < 2; launch++)
        {
            var result = await retry.CheckAsync(token =>
            {
                api++;
                throw new AppUpdateRateLimitException(DateTimeOffset.UtcNow.AddMinutes(30));
            }, (_, _) => throw new Exception("Waited despite a working public release page"), default,
                token => AppUpdater.CheckReleasePageAsync(client, "1.3.3", token));
            if (api != 1 || result?.Version != "1.3.4" || result.Sha256 != checksum || result.Download.AbsoluteUri != releases + "/download/1.3.4/" + name)
                throw new Exception("Public release lookup failed during fresh or cached API cooldown");
        }
        row = row.Replace($"<span>sha256:{checksum}</span>", "") + $"<li><span>sha256:{checksum}</span></li>";
        try
        {
            await AppUpdater.CheckReleasePageAsync(client, "1.3.3", default);
            throw new Exception("Used another release asset's digest");
        }
        catch (InvalidDataException) { }
        if (await AppUpdater.CheckReleasePageAsync(client, "1.3.4", default) is not null || pages != 7)
            throw new Exception("Fetched assets or showed an update for the current version");
        Console.WriteLine("PASS: verified release page fallback during new and cached API limits");
    }

    internal static async Task RunAsync(string scratch)
    {
        await CheckRateLimitsAsync(scratch);
        await CheckPublicReleasePageAsync(scratch);
        string install = Directory.CreateDirectory(Path.Combine(scratch, "app-update")).FullName;
        string number = MainForm.AppVersion;
        string name = $"DEDownpatcher{number}-win-x64.zip";
        var url = new Uri($"https://github.com/mrshadowq5/EternalDownpatcher/releases/download/{number}/{name}");
        string archive = Path.Combine(scratch, "release.zip");
        if (AppUpdater.SupportsAutomaticUpdate(install))
            throw new Exception("Offered an update to an incomplete installation");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            foreach (string extension in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
            {
                string file = "EternalDownpatcher" + extension;
                File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(install, file));
                zip.CreateEntryFromFile(Path.Combine(install, file), file);
            }
            using var data = new StreamWriter(zip.CreateEntry("data/versions.json").Open());
            data.Write("new catalog");
        }
        byte[] bytes = File.ReadAllBytes(archive);
        if (!AppUpdater.SupportsAutomaticUpdate(install))
            throw new Exception("The packaged installation cannot update itself");
        string bundledRuntime = Path.Combine(install, "coreclr.dll");
        File.WriteAllBytes(bundledRuntime, []);
        if (AppUpdater.SupportsAutomaticUpdate(install))
            throw new Exception("Offered the framework-dependent update to a self-contained installation");
        File.Delete(bundledRuntime);
        string digest = Convert.ToHexString(SHA256.HashData(bytes));
        HttpClient Metadata(bool beta) => new(new Reply(JsonSerializer.SerializeToUtf8Bytes(new
        {
            draft = false, prerelease = beta, tag_name = number, body = "Release notes",
            assets = new[] { new { name, browser_download_url = url.AbsoluteUri, digest = "sha256:" + digest } }
        })));
        using var stable = Metadata(false);
        using var beta = Metadata(true);
        if (await AppUpdater.CheckAsync(stable, number + "-beta", default) is null ||
            AppUpdater.IsNewerStable("1.4.0", "2.0-beta"))
            throw new Exception("Incorrect stable update for a prerelease installation");
        var release = await AppUpdater.CheckAsync(stable, "1.3.4.0", default) ?? throw new Exception("Missed the new stable release");
        if (await AppUpdater.CheckAsync(beta, "1.3.4.0", default) is not null ||
            await AppUpdater.CheckAsync(stable, number, default) is not null)
            throw new Exception("Offered a beta or the already installed release");
        using var download = new HttpClient(new Reply(bytes));
        var status = new Progress<DepotSetupProgress>();
        try
        {
            await AppUpdater.PrepareAsync(install, release with { Sha256 = new string('0', 64) }, download, status, default);
            throw new Exception("Accepted an archive with a wrong digest");
        }
        catch (InvalidDataException) { }
        Directory.CreateDirectory(Path.Combine(install, "data"));
        File.WriteAllText(Path.Combine(install, "data/versions.json"), "old catalog");
        string stage = await AppUpdater.PrepareAsync(install, release, download, status, default);
        using (var locked = File.Open(Path.Combine(install, "EternalDownpatcher.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { AppUpdater.Install(install, stage); throw new Exception("Replaced a locked application"); }
            catch (IOException) { }
        }
        if (File.ReadAllText(Path.Combine(install, "data/versions.json")) != "old catalog")
            throw new Exception("Failed update left a partially updated installation");
        AppUpdater.Clean(install, stage);
        stage = await AppUpdater.PrepareAsync(install, release, download, status, default);
        File.WriteAllText(Path.Combine(install, "user-data.txt"), "keep");
        AppUpdater.Install(install, stage);
        if (File.ReadAllText(Path.Combine(install, "data/versions.json")) != "new catalog" ||
            File.ReadAllText(Path.Combine(install, "user-data.txt")) != "keep")
            throw new Exception("Update did not preserve the installation correctly");
        AppUpdater.Clean(install, stage);
        Console.WriteLine("PASS: stable release selection, archive verification, update installation and rollback");
    }
}

