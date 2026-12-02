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
    private readonly ComboBox _versionComboBox = new();
    private readonly ToolTip _versionToolTip = new();
    private readonly TextBox _steamUsernameTextBox = new();
    private readonly TextBox _steamPasswordTextBox = new();
    private readonly TextBox _downpatchFolderTextBox = new();
    private readonly ActionButton _startButton = new();
    private readonly ActionButton _selectGameFolderButton = new();
    private readonly ActionButton _selectDownpatchFolderButton = new(ButtonGlyph.Folder);
    private readonly ActionButton _copyLogButton = new(ButtonGlyph.Copy);
    private readonly Panel _downloadModePanel = new();
    private readonly RadioButton _downloadAllFilesRadioButton = new();
    private readonly RadioButton _patchExistingRadioButton = new();
    private readonly CheckBox _validateFilesCheckBox = new();
    private string? _savedOutputFolder;
    private bool _savedValidateFiles;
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
    private int _themeTransitionFrame;
    private const int ThemeTransitionFrames = 16;
    private ThemePalette _themeTransitionFrom;
    private ThemePalette _themeTransitionTo;
    private readonly List<DownpatchVersion> _versions = [];
    private string? _versionDataFolder;
    private CancellationTokenSource? _versionDataCancellation;
    private string? _doomRootFolder;
    private DownpatchVersion? _installedVersion;
    private long? _installedExecutableSize;
    private bool _isRunning;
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
        Text = "EternalDownpatcher";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(720, 455);
        MinimumSize = new Size(736, 494);
        FormBorderStyle = FormBorderStyle.FixedSingle;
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
        _isDarkTheme = _userSettings.DarkMode;
        ApplyLanguage();
        ApplyTheme(_userSettings.DarkMode);
        LoadVersions();
        RestoreRememberedGameFolder();
        if (_userSettings.DownloadAllFiles)
            _downloadAllFilesRadioButton.Checked = true;
        else
        {
            _patchExistingRadioButton.Checked = true;
            DownloadMode_CheckedChanged(null, EventArgs.Empty);
        }
        WriteLog(L("WelcomeLog"));
        WriteLog(LF("VersionLog", AppVersion));
        WriteLog(L("SelectVersionLog"));
        if (!_downloadAllFilesRadioButton.Checked)
            WriteLog(L("SelectRootFolderLog"));
        WriteLog(LF("WorkingFolderLog", GetAppWorkingFolder()));
        WriteLog(LF("DefaultPatchFolderLog", GetDefaultPatchFilesFolder()));
        _appUpdateTimer.Tick += InstallPendingAppUpdate;
        _depotUpdateTimer.Tick += ShowPendingDepotDownloaderUpdate;
        Shown += MainForm_Shown;
    }

    private async void MainForm_Shown(object? sender, EventArgs e)
    {
        ActiveControl = _startButton;
        await Task.WhenAll(UpdateVersionDataAsync(), CheckDepotDownloaderUpdateAsync(), CheckAppUpdateAsync());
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
        MessageBox.Show(this, message, "EternalDownpatcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void ShowErrorKey(string key, params object[] args)
    {
        string message = LF(key, args);
        WriteLog($"ERROR: {message}");
        MessageBox.Show(this, message, "EternalDownpatcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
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

    #region Steam Guard requests

    private Task<string?> RequestSteamGuardCodeAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        void ShowPrompt()
        {
            if (cancellationToken.IsCancellationRequested || IsDisposed)
            {
                completion.TrySetCanceled();
                return;
            }
            try
            {
                using SteamGuardForm dialog = new(_isDarkTheme, L("SteamGuardPrompt"),
                    L("SteamGuardConfirm"), L("SteamGuardCancel"));
                void ClosePrompt()
                {
                    try
                    {
                        if (dialog.IsHandleCreated && !dialog.IsDisposed)
                            dialog.BeginInvoke(new Action(dialog.Close));
                    }
                    catch (InvalidOperationException)
                    {
                        // The user may have closed the dialog before cancellation reached it
                    }
                }
                using CancellationTokenRegistration registration = cancellationToken.Register(ClosePrompt);
                dialog.Shown += (_, _) =>
                {
                    if (cancellationToken.IsCancellationRequested)
                        dialog.Close();
                };
                DialogResult result = dialog.ShowDialog(this);
                if (cancellationToken.IsCancellationRequested)
                    completion.TrySetCanceled(cancellationToken);
                else
                    completion.TrySetResult(result == DialogResult.OK ? dialog.Code : null);
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
            }
        }

        try
        {
            if (InvokeRequired)
                BeginInvoke(new Action(ShowPrompt));
            else
                ShowPrompt();
        }
        catch (InvalidOperationException)
        {
            completion.TrySetCanceled();
        }
        return completion.Task;
    }

    #endregion
}
