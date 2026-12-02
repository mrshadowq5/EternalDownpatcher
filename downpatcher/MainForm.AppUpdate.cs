using System.Net.Http;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer _appUpdateTimer = new() { Interval = 500 };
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
        _appUpdateButton.Enabled = _appUpdateSupported && !_isRunning && !_appInstallRequested && !_appUpdatePromptOpen;
        SetButtonHint(_appUpdateButton, _availableAppRelease is { } release
            ? LF("AppUpdateInstallHint", release.Version)
            : L("AppUpdateCheckHint"));
        ApplyThemeToControl(_appUpdateButton, GetThemePalette(_isDarkTheme), _isDarkTheme);
    }

    private async void AppUpdateButton_Click(object? sender, EventArgs e)
    {
        if (!_appUpdateButton.Enabled) return;
        _appInstallRequested = true;
        RefreshAppUpdateButton();
        if (_availableAppRelease is not null)
        {
            _appUpdateTimer.Start();
            InstallPendingAppUpdate(sender, e);
            return;
        }
        WriteLog(L("AppUpdateChecking"));
        await CheckAppUpdateAsync();
    }

    private async Task CheckAppUpdateAsync()
    {
        if (!_appUpdateSupported || _appUpdateCheck is not null) return;
        using var cancellation = new CancellationTokenSource();
        _appUpdateCheck = cancellation;
        try
        {
            using var client = _createAppUpdateClient();
            bool rateLimited = false;
            var release = await _appUpdateRetry.CheckAsync(token => AppUpdater.CheckAsync(client, AppVersion, token),
                (until, willRetry) =>
                {
                    rateLimited = !willRetry;
                    WriteLog(LF(willRetry ? "AppUpdateRateLimited" : "AppUpdateRateLimitedAgain", until.ToLocalTime()));
                }, cancellation.Token);
            if (cancellation.IsCancellationRequested || IsDisposed || Disposing) return;
            _availableAppRelease = release;
            if (release is not null)
            {
                WriteLog(LF("AppUpdateAvailable", release.Version));
                if (_appInstallRequested) _appUpdateTimer.Start();
            }
            else if (_appInstallRequested && !rateLimited) WriteLog(L("AppUpdateCurrent"));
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
            using var progress = new DepotDownloaderProgressForm(_userSettings.Language, _isDarkTheme, async (status, token) =>
            {
                using var client = _createAppUpdateClient();
                stage = await AppUpdater.PrepareAsync(AppContext.BaseDirectory, release, client, status, token);
            }, appUpdate: true);
            var result = progress.ShowDialog(this);
            if (result == DialogResult.Abort) throw progress.Error ?? new IOException();
            if (result != DialogResult.OK || stage is null) return;
            AppUpdater.LaunchHelper(stage, recover: false);
            stage = null; // The helper now owns the staged files.
            _availableAppRelease = null;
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
