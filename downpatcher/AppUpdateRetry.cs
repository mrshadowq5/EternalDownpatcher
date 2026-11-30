using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;

namespace EternalDownpatcher.WinForms;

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
        Action<DateTimeOffset, bool> reportLimit, CancellationToken token)
    {
        var until = ReadDeadline();
        bool isRetry = until > DateTimeOffset.UtcNow;
        if (isRetry) reportLimit(until, true);

        while (true)
        {
            token.ThrowIfCancellationRequested();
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
                reportLimit(until, !isRetry);
                if (isRetry) return null;
                isRetry = true;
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
