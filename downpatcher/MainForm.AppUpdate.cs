using System.Net.Http;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer _appUpdateTimer = new() { Interval = 500 };
    private CancellationTokenSource? _appUpdateCheck;
    private AppRelease? _availableAppRelease;
    private bool _appUpdatePromptOpen;

    private async Task CheckAppUpdateAsync()
    {
        if (!AppUpdater.SupportsAutomaticUpdate(AppContext.BaseDirectory)) return;
        if (_appUpdateCheck is not null) return;
        using var cancellation = new CancellationTokenSource();
        _appUpdateCheck = cancellation;
        try
        {
            using var client = DepotDownloaderSetup.CreateClient();
            var retry = new AppUpdateRetry(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EternalDownpatcher", "app-update"));
            var release = await retry.CheckAsync(token => AppUpdater.CheckAsync(client, AppVersion, token),
                (until, willRetry) => WriteLog(LF(willRetry ? "AppUpdateRateLimited" : "AppUpdateRateLimitedAgain",
                    until.ToLocalTime())), cancellation.Token);
            if (release is null || cancellation.IsCancellationRequested || IsDisposed || Disposing) return;
            _availableAppRelease = release;
            _appUpdateTimer.Start();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or
            System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or OperationCanceledException)
        {
            if (!IsDisposed && !Disposing && !cancellation.IsCancellationRequested)
                WriteLog(LF("AppUpdateCheckFailed", error.Message));
        }
        finally { _appUpdateCheck = null; }
    }

    private void ShowPendingAppUpdate(object? sender, EventArgs e)
    {
        if (_availableAppRelease is not { } release || _isRunning || _depotUpdatePromptOpen ||
            !Visible || !Enabled || IsDisposed || Disposing || OwnedForms.Length > 0) return;
        _appUpdateTimer.Stop();
        _availableAppRelease = null;
        _appUpdatePromptOpen = true;
        string? stage = null;
        try
        {
            using var prompt = new AppUpdateForm(_userSettings.Language, _isDarkTheme, release, AppVersion);
            if (prompt.ShowDialog(this) != DialogResult.OK) return;
            using var progress = new DepotDownloaderProgressForm(_userSettings.Language, _isDarkTheme, async (status, token) =>
            {
                using var client = DepotDownloaderSetup.CreateClient();
                stage = await AppUpdater.PrepareAsync(AppContext.BaseDirectory, release, client, status, token);
            }, appUpdate: true);
            var result = progress.ShowDialog(this);
            if (result == DialogResult.Abort) throw progress.Error ?? new IOException();
            if (result != DialogResult.OK || stage is null) return;
            AppUpdater.LaunchHelper(stage, recover: false);
            stage = null; // The helper now owns the staged files.
            Close();
        }
        catch (Exception error) { ShowErrorKey("AppUpdateFailed", error.Message); }
        finally
        {
            _appUpdatePromptOpen = false;
            if (stage is not null) AppUpdater.Clean(AppContext.BaseDirectory, stage);
        }
    }
}
