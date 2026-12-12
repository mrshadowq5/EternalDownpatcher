using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm : Form
{
    #region State and lifecycle

    internal static readonly string AppVersion = typeof(MainForm).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    private readonly UserSettings _userSettings;
    private readonly Button _themeToggleButton = new();
    private readonly Button _settingsButton = new();
    private readonly Label _titleLabel = new();
    private readonly Label _versionLabel = new();
    private readonly Label _loginLabel = new();
    private readonly Label _passwordLabel = new();
    private readonly Label _consoleLabel = new();
    private readonly VersionComboBox _versionComboBox = new();
    private readonly ToolTip _versionToolTip = new();
    private readonly TextBox _steamUsernameTextBox = new();
    private readonly TextBox _steamPasswordTextBox = new();
    private readonly TextBox _downpatchFolderTextBox = new();
    private readonly ActionButton _startButton = new();
    private readonly ActionButton _selectGameFolderButton = new();
    private readonly ActionButton _selectDownpatchFolderButton = new(ButtonGlyph.Folder);
    private readonly ActionButton _copyLogButton = new(ButtonGlyph.Copy);
    private readonly ModePanel _downloadModePanel = new();
    private readonly RadioButton _downloadAllFilesRadioButton = new();
    private readonly RadioButton _upgradeRadioButton = new();
    private readonly RadioButton _patchExistingRadioButton = new();
    private readonly CheckBox _validateFilesCheckBox = new();
    private string? _savedOutputFolder;
    private bool? _savedValidateFiles;
    private readonly Func<UserSettings, bool> _saveSettings;
    private readonly Label _gameFolderStatusLabel = new();
    private readonly Label _requiredFieldsLabel = new();
    private readonly TextBox _consoleBox = new();
    private readonly Label _folderLabel = new();
    private readonly ActionButton _openOutputFolderButton = new(ButtonGlyph.OpenFolder);
    private readonly ActionButton _restoreBackupButton = new();
    private readonly ProgressBar _restoreProgressBar = new();
    private bool _isRestoringBackup;
    private readonly System.Windows.Forms.Timer _themeTransitionTimer = new();
    private bool _isDarkTheme;
    private bool _targetDarkTheme;
    private long _themeTransitionStarted;
    private double _themeTransitionStartMix;
    internal double LightThemeMix { get; private set; }
    private readonly List<DownpatchVersion> _versions = [];
    private string? _versionDataFolder;
    private CancellationTokenSource? _versionDataCancellation;
    private string? _doomRootFolder;
    private DownpatchVersion? _installedVersion;
    private long? _installedExecutableSize;
    private bool _isRunning;
    private bool _steamAccessConfirmed;
    private CancellationTokenSource? _operationCancellation;
    private static readonly int[] DepotIds = [782332, 782333, 782334, 782335, 782336, 782337, 782338, 782339];
    public MainForm() : this(UserSettingsStore.Load(), UserSettingsStore.Save)
    {
    }

    internal MainForm(UserSettings userSettings, Func<UserSettings, bool> saveSettings)
        : this(userSettings, saveSettings, DepotDownloaderSetup.CreateClient,
            new AppUpdateRetry(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EternalDownpatcher", "app-update"))) { }

    internal MainForm(UserSettings userSettings, Func<UserSettings, bool> saveSettings,
        Func<HttpClient> createAppUpdateClient, AppUpdateRetry appUpdateRetry)
    {
        _createAppUpdateClient = createAppUpdateClient;
        _appUpdateRetry = appUpdateRetry;
        _userSettings = userSettings;
        _saveSettings = saveSettings;
        _isDarkTheme = userSettings.DarkMode;
        var palette = GetThemePalette(_isDarkTheme);
        BackColor = palette.FormBack;
        ForeColor = palette.TextColor;
        SuspendLayout();
        Text = "Eternal Downpatcher";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = SystemInformation.HighContrast ? FormBorderStyle.FixedSingle : FormBorderStyle.None;
        ClientSize = new Size(720, 455 + (UsesThemedCaption ? CaptionHeight : 0));
        MinimumSize = Size;
        MaximizeBox = false;
        Font = new Font("Segoe UI", 9F);
        Icon? appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        if (appIcon is not null)
        {
            Icon = appIcon;
        }

        BuildInterface();
        InitializeSeason();
        if (_userSettings.RememberSteamAccount)
            _steamUsernameTextBox.Text = _userSettings.SteamAccountName;
        _steamUsernameTextBox.Leave += (_, _) => SaveAccountName();
        ConfigureThemeTransition();
        ApplyLanguage();
        ApplyTheme(_userSettings.DarkMode);
        LoadVersions();
        _downloadAllFilesRadioButton.Checked = true;
        WriteLog(L("WelcomeLog"));
        WriteLog(LF("VersionLog", AppVersion));
        WriteLog(L("SelectVersionLog"));
        if (!_downloadAllFilesRadioButton.Checked)
            WriteLog(L("SelectRootFolderLog"));
        WriteLog(LF("WorkingFolderLog", GetAppWorkingFolder()));
        WriteLog(LF("DefaultDownloadFolderLog", GetDefaultDownloadFolder()));
        _appUpdateTimer.Tick += InstallPendingAppUpdate;
        _appCheckCooldown.Tick += (_, _) =>
        {
            _appCheckCooldown.Stop();
            RefreshAppUpdateButton();
        };
        _depotUpdateTimer.Tick += ShowPendingDepotDownloaderUpdate;
        ResumeLayout(performLayout: true);
        Shown += MainForm_Shown;
    }

    private async void MainForm_Shown(object? sender, EventArgs e)
    {
        ActiveControl = _startButton;
        Refresh();
        _startupDiscovery = DiscoverAtStartupAsync();
        await Task.WhenAll(_startupDiscovery, RefreshCatalogAndDownloaderAsync(), CheckAppUpdateAsync());
    }

    private async Task RefreshCatalogAndDownloaderAsync()
    {
        // First-time setup already refreshed the catalog and installed its selected release.
        if (DepotDownloaderStartup.InstalledDuringStartup && _versions.Count > 0) return;
        await UpdateVersionDataAsync();
        if (!_isRunning && !IsDisposed && !Disposing)
            await CheckDepotDownloaderUpdateAsync();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveAccountName();
        _versionDataCancellation?.Cancel();
        CancelDepotDownloaderUpdateCheck();
        if (_isRunning)
        {
            e.Cancel = true;
            if (_isRestoringBackup)
                WriteLog(L("WaitForRestore"));
            else
            {
                _operationCancellation?.Cancel();
                UpdateActionButton();
                WriteLog(L("WaitBeforeClosing"));
            }
        }

        base.OnFormClosing(e);
        if (!e.Cancel) _appUpdateCheck?.Cancel();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelDepotDownloaderUpdateCheck();
            _appUpdateCheck?.Cancel();
            _appUpdateTimer.Dispose();
            _appCheckCooldown.Dispose();
            _depotUpdateTimer.Dispose();
            if (_infoPanel != null) DetachSeason(_infoPanel);
            _dateTimer.Dispose();
            _animationTimer.Dispose();
            _tree.Dispose();
            _versionToolTip.Dispose();
            CancellationTokenSource? versionCancellation = _versionDataCancellation;
            _versionDataCancellation = null;
            // The updater disposes its cancellation source when the request finishes
            versionCancellation?.Cancel();
            CancellationTokenSource? cancellation = _operationCancellation;
            _operationCancellation = null;
            cancellation?.Cancel();
            cancellation?.Dispose();
        }

        base.Dispose(disposing);
    }

    #endregion

    #region Log and errors

    private void SaveAccountName()
    {
        if (!_userSettings.RememberSteamAccount) return;
        string name = _steamUsernameTextBox.Text.Trim();
        if (name == _userSettings.SteamAccountName) return;
        string previous = _userSettings.SteamAccountName;
        _userSettings.SteamAccountName = name;
        if (!_saveSettings(_userSettings))
        {
            _userSettings.SteamAccountName = previous;
            WriteLog(L("SettingsSaveFailed"));
        }
    }

    private void CopyLogButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_consoleBox.Text))
        {
            return;
        }

        Clipboard.SetText(_consoleBox.Text);
        WriteLog("Console log copied to clipboard.");
    }

    private void ShowError(string message)
    {
        WriteLog($"ERROR: {message}");
        Dialogs.ShowError(this, message);
    }

    private void ShowErrorKey(string key, params object[] args)
    {
        string message = LF(key, args);
        WriteLog($"ERROR: {message}");
        Dialogs.ShowError(this, message);
    }

    private void WriteLogThreadSafe(string message)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => WriteLog(message)));
            return;
        }

        WriteLog(message);
    }

    private void WriteLog(string message)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss");
        _consoleBox.AppendText($"[{timestamp}] > {message}{Environment.NewLine}");
        _consoleBox.SelectionStart = _consoleBox.TextLength;
        _consoleBox.ScrollToCaret();
    }

    #endregion
}
