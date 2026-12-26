using System;
using System.Drawing;
using System.Windows.Forms;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm : Form
{
    #region Layout

    private void BuildInterface()
    {
        _titleLabel.AutoSize = false;
        _titleLabel.Font = new Font("Bahnschrift", 12F, FontStyle.Bold);
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.SetBounds(12, 13, 300, 24);
        _themeToggleButton.SetBounds(626, 10, 34, 28);
        _themeToggleButton.Click += ThemeToggleButton_Click;
        _settingsButton.SetBounds(672, 10, 34, 28);
        _settingsButton.Click += SettingsButton_Click;
        Shown += (_, _) => QueueSettingsPreparation();
        Disposed += (_, _) => DiscardPreparedSettings();
        _settingsButton.Font = new Font("Segoe MDL2 Assets", 12F);
        _appUpdateButton.Name = "appUpdate";
        _appUpdateButton.SetBounds(580, 10, 34, 28);
        _appUpdateButton.Click += AppUpdateButton_Click;
        _appUpdateButton.Visible = false;

        _gameFolderStatusLabel.SetBounds(12, 37, 696, 22);
        _gameFolderStatusLabel.Text = "Doom Eternal root folder has not been selected.";
        _gameFolderStatusLabel.ForeColor = Color.Red;
        _gameFolderStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _gameFolderStatusLabel.AutoEllipsis = true;
        _reuseSourceLabel.SetBounds(12, 61, 510, 25);
        var sourceFont = new Font(Font.FontFamily, 8F);
        _reuseSourceLabel.Font = sourceFont;
        _reuseSourceLabel.Disposed += (_, _) => sourceFont.Dispose();
        _reuseSourceLabel.TextAlign = ContentAlignment.MiddleLeft;
        _reuseSourceLabel.AutoEllipsis = true;
        _reuseSourceLabel.UseMnemonic = false;
        _reuseFilesButton.SetBounds(532, 61, 176, 25);
        _gameFolderStatusLabel.TextChanged += (_, _) =>
        {
            bool hasStatus = _gameFolderStatusLabel.Text.Length != 0;
            _gameFolderStatusLabel.Visible = hasStatus;
            _reuseSourceLabel.Top = _reuseFilesButton.Top - (hasStatus ? 0 : LogicalToDeviceUnits(8));
        };
        _reuseFilesButton.Click += (_, _) => ShowGameFolders(_reuseFilesButton, forReuse: true);
        SetFieldLabel(_versionLabel, "Game Version *", 12, 140);
        SetFieldLabel(_loginLabel, "Steam Account Name *", 160, 160);
        SetFieldLabel(_passwordLabel, "Steam Password *", 330, 160);
        _versionComboBox.SetBounds(12, 114, 140, 25);
        _versionComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _versionComboBox.IntegralHeight = false;
        _versionComboBox.DrawMode = DrawMode.OwnerDrawFixed;
        _versionComboBox.FontChanged += (_, _) => PrepareVersionList();
        _versionComboBox.DpiChangedAfterParent += (_, _) => PrepareVersionList();
        _versionComboBox.SelectedIndexChanged += (_, _) =>
        {
            _versionToolTip.SetToolTip(_versionComboBox, GetSelectedVersion()?.DisplayName ?? "");
            if (!_isRunning && !_downloadAllFilesRadioButton.Checked) UpdateFolderStatus();
            UpdateRequiredFieldsStatus();
        };
        _steamUsernameTextBox.AutoSize = false;
        _steamUsernameTextBox.SetBounds(160, 115, 152, 21);
        _steamUsernameTextBox.TextChanged += (_, _) => UpdateRequiredFieldsStatus();
        _steamPasswordTextBox.AutoSize = false;
        _steamPasswordTextBox.SetBounds(330, 115, 152, 21);
        _steamPasswordTextBox.UseSystemPasswordChar = true;
        _steamPasswordTextBox.TextChanged += (_, _) => UpdateRequiredFieldsStatus();
        _requiredFieldsLabel.SetBounds(500, 117, 208, 37);
        _requiredFieldsLabel.AutoEllipsis = true;
        _folderLabel.Text = "Patch Files Folder";
        _folderLabel.Font = new Font(Font, FontStyle.Bold);
        _folderLabel.SetBounds(12, 155, 590, 20);
        _downpatchFolderTextBox.AutoSize = false;
        _downpatchFolderTextBox.SetBounds(12, 178, 536, 21);
        _downpatchFolderTextBox.Text = GetDefaultDownloadFolder();
        _downpatchFolderTextBox.TextChanged += (_, _) => UpdateRequiredFieldsStatus();
        _selectDestinationButton.SetBounds(560, 176, 148, 26);
        _selectDestinationButton.Click += SelectDestinationButton_Click;
        _startButton.SetBounds(12, 216, 104, 34);
        _startButton.Text = "Downpatch";
        _startButton.Font = new Font(Font, FontStyle.Bold);
        _startButton.Click += StartButton_Click;
        _downloadModePanel.SetBounds(132, 216, 576, 34);
        RadioButton[] modes = [_downloadAllFilesRadioButton, _patchExistingRadioButton, _upgradeRadioButton];
        const int gap = 6;
        int modeWidth = (_downloadModePanel.Width - gap * (modes.Length - 1)) / modes.Length;
        for (int i = 0; i < modes.Length; i++)
        {
            RadioButton mode = modes[i];
            mode.SetBounds(i * (modeWidth + gap), 0, modeWidth, _downloadModePanel.Height);
            mode.Font = _startButton.Font;
            mode.Cursor = Cursors.Hand;
            mode.CheckedChanged += DownloadMode_CheckedChanged;
            mode.Paint += PaintModeRadioButton;
            _downloadModePanel.Controls.Add(mode);
        }
        var modeStatusFont = new Font(Font.FontFamily, 8.25F);
        _downloadAllFilesRadioButton.CheckedChanged += (_, _) =>
            _gameFolderStatusLabel.Font = _downloadAllFilesRadioButton.Checked ? modeStatusFont : Font;
        _gameFolderStatusLabel.Disposed += (_, _) => modeStatusFont.Dispose();
        _consoleLabel.Text = "Output Log";
        _consoleLabel.Font = new Font(Font, FontStyle.Bold);
        _consoleLabel.SetBounds(12, 261, 120, 20);
        _copyLogButton.SetBounds(680, 256, 28, 27);
        _copyLogButton.Click += CopyLogButton_Click;
        _consoleBox.SetBounds(12, 287, 696, 125);
        _consoleBox.Multiline = true;
        _consoleBox.ReadOnly = true;
        _consoleBox.WordWrap = true;
        _consoleBox.MaxLength = int.MaxValue;
        _consoleBox.BackColor = Color.Black;
        _consoleBox.ForeColor = Color.White;
        _consoleBox.Font = new Font("Consolas", 9.5F);
        _consoleBox.BorderStyle = BorderStyle.FixedSingle;
        _consoleBox.ScrollBars = ScrollBars.Vertical;
        _restoreProgressBar.SetBounds(170, 423, 330, 20);
        _restoreProgressBar.Style = ProgressBarStyle.Marquee;
        _restoreProgressBar.MarqueeAnimationSpeed = 30;
        _restoreProgressBar.Visible = false;
        _restoreBackupButton.SetBounds(12, 418, 145, 28);
        _restoreBackupButton.Text = "Restore Backup";
        _restoreBackupButton.Click += RestoreBackupButton_Click;
        _openOutputFolderButton.SetBounds(670, 418, 38, 28);
        _openOutputFolderButton.Click += OpenOutputFolderButton_Click;
        Controls.AddRange([
            _titleLabel, _appUpdateButton, _themeToggleButton, _settingsButton,
            _gameFolderStatusLabel, _reuseSourceLabel, _reuseFilesButton,
            _versionLabel, _loginLabel, _passwordLabel, _versionComboBox,
            new InputFrame(_steamUsernameTextBox, _loginLabel),
            new InputFrame(_steamPasswordTextBox, _passwordLabel),
            _requiredFieldsLabel, _folderLabel, new InputFrame(_downpatchFolderTextBox, _folderLabel),
            _selectDestinationButton, _startButton, _downloadModePanel,
            _consoleLabel, _copyLogButton, _consoleBox, _restoreProgressBar,
            _restoreBackupButton, _openOutputFolderButton
        ]);

        foreach (var button in Controls.OfType<Button>().Where(IsToolbarIcon))
            button.Paint += PaintToolbarIcon;
        if (UsesThemedCaption)
        {
            foreach (Control control in Controls) control.Top += CaptionHeight;
            _minimizeButton.SetBounds(ClientSize.Width - 92, 0, 46, CaptionHeight);
            _closeButton.SetBounds(ClientSize.Width - 46, 0, 46, CaptionHeight);
            _minimizeButton.Anchor = _closeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _minimizeButton.TabStop = _closeButton.TabStop = false;
            _minimizeButton.Click += (_, _) => WindowState = FormWindowState.Minimized;
            _closeButton.Click += (_, _) => Close();
            Controls.AddRange([_minimizeButton, _closeButton]);
        }
    }

    private void PrepareVersionList()
    {
        int longest = _versionComboBox.Items.Cast<DownpatchVersion>()
            .Select(item => TextRenderer.MeasureText(item.DisplayName, _versionComboBox.Font).Width)
            .DefaultIfEmpty(0).Max();
        _versionComboBox.DropDownWidth = Math.Max(_versionComboBox.Width,
            longest + SystemInformation.VerticalScrollBarWidth + LogicalToDeviceUnits(6));
        _versionComboBox.DropDownHeight = _versionComboBox.ItemHeight * Math.Clamp(_versionComboBox.Items.Count, 1, 7) + 2;
    }

    private static void SetFieldLabel(Label label, string text, int left, int width)
    {
        label.Text = text;
        label.AutoSize = false;
        label.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        label.SetBounds(left, 92, width, 20);
    }

    #endregion

    #region Actions

    private void UpdateThemeToggleHint() =>
        SetButtonHint(_themeToggleButton, L(_targetDarkTheme ? "SwitchToLightTheme" : "SwitchToDarkTheme"));

    private void SetButtonHint(Button button, string text)
    {
        button.AccessibleName = text;
        _versionToolTip.SetToolTip(button, text);
    }

    private void UpdateActionButton()
    {
        bool cancel = _isRunning && !_isRestoringBackup;
        bool stopping = _operationCancellation?.IsCancellationRequested == true;
        string action = _downloadAllFilesRadioButton.Checked ? "Download" : _upgradeRadioButton.Checked ? "Upgrade" : "Downpatch";
        _startButton.Text = L(cancel ? (stopping ? "CancellingAction" : "CancelAction") : action);
        _startButton.Enabled = _isRunning ? cancel && _operationCancellation != null && !stopping : _versions.Count > 0 && (!_upgradeRadioButton.Checked || GetSelectedVersion() is not null);
        ApplyThemeToControl(_startButton, GetThemePalette(_isDarkTheme), _isDarkTheme);
    }

    #endregion

    #region Language

    private string L(string key)
    {
        string language = string.IsNullOrWhiteSpace(_userSettings.Language) ? "en" : _userSettings.Language;
        return T(language, key);
    }

    private string LF(string key, params object[] args)
    {
        return string.Format(L(key), args);
    }

    private void ApplySettings(SettingsForm settingsForm)
    {
        _userSettings.Language = settingsForm.SelectedLanguage;
        _userSettings.CreateBackup = settingsForm.CreateBackup;
        _userSettings.AutoCleanBackups = settingsForm.AutoCleanBackups;
        _userSettings.ShowSeasonalSnow = settingsForm.ShowSeasonalSnow;
        _userSettings.ReuseGameFiles = settingsForm.ReuseGameFiles;
        _userSettings.SearchAllLocalDrives = settingsForm.SearchAllLocalDrives;
        _userSettings.ExcludedDrives = settingsForm.ExcludedDrives;
        _userSettings.RememberGameFolder = settingsForm.RememberGameFolder;
        _userSettings.GameFolder = settingsForm.RememberGameFolder ? _doomRootFolder ?? _userSettings.GameFolder : "";
        _userSettings.KnownGameFolders = settingsForm.RememberGameFolder ? KnownFolders() : [];
        _userSettings.RememberSteamAccount = settingsForm.RememberSteamAccount;
        _userSettings.SteamAccountName = settingsForm.RememberSteamAccount ? _steamUsernameTextBox.Text.Trim() : "";
        if (!_saveSettings(_userSettings))
            Dialogs.ShowSettingsSaveWarning(this, L("SettingsSaveFailed"));
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        string language = string.IsNullOrWhiteSpace(_userSettings.Language) ? "en" : _userSettings.Language;
        _minimizeButton.AccessibleName = language switch { "ru" => "Свернуть", "es" => "Minimizar", _ => "Minimize" };
        _closeButton.AccessibleName = language switch { "ru" => "Закрыть", "es" => "Cerrar", _ => "Close" };
        bool standalone = _downloadAllFilesRadioButton.Checked;
        _reuseFilesButton.Text = T(language, "ReuseFilesFrom");
        _versionLabel.Text = T(language, standalone ? "GameVersion" : "TargetVersion");
        _versionComboBox.AccessibleName = _versionLabel.Text;
        _loginLabel.Text = T(language, "SteamUsername");
        _passwordLabel.Text = T(language, "SteamPassword");
        _downloadAllFilesRadioButton.Text = T(language, "DownloadAllFiles");
        _versionToolTip.SetToolTip(_downloadAllFilesRadioButton, L("DownloadAllFilesStatus"));
        _downloadAllFilesRadioButton.AccessibleDescription = L("DownloadAllFilesStatus");
        _patchExistingRadioButton.Text = T(language, "PatchExistingMode");
        _upgradeRadioButton.Text = T(language, "Upgrade");
        _titleLabel.Text = _downloadAllFilesRadioButton.Checked ? _downloadAllFilesRadioButton.Text
            : _upgradeRadioButton.Checked ? _upgradeRadioButton.Text : _patchExistingRadioButton.Text;
        _consoleLabel.Text = T(language, "OutputLog");
        _copyLogButton.AccessibleName = T(language, "CopyLog");
        _versionToolTip.SetToolTip(_copyLogButton, _copyLogButton.AccessibleName);
        _selectDestinationButton.Text = L(!standalone && _doomRootFolder is not null ? "ChangeFolder" : "ChooseFolder");
        _versionToolTip.SetToolTip(_selectDestinationButton, L(standalone ? "DownloadFolder" : "SelectGameFolder"));
        _restoreBackupButton.Text = T(language, "RestoreBackup");
        SetButtonHint(_restoreBackupButton, T(language, "RestoreHint"));
        SetButtonHint(_openOutputFolderButton, T(language, "OpenFolder"));
        SetButtonHint(_settingsButton, T(language, "SettingsHint"));
        RefreshAppUpdateButton();
        UpdateThemeToggleHint();
        UpdateActionButton();
        UpdateSeasonControls();
        UpdateBackupMode();
        UpdateReuseSource();
        UpdateFolderStatus();
        UpdateRequiredFieldsStatus();
    }

    private void ShowActiveSource(string folder, string version)
    {
        _reuseSourceLabel.Text = LF("ActiveSource", version, ShortSourcePath(folder));
        _versionToolTip.SetToolTip(_reuseSourceLabel, folder);
    }

    private void UpdateReuseSource()
    {
        string hint = L("ReuseFilesFromHint");
        string? selected = _userSettings.ReuseGameFiles ? _reuseSourceFolder : null;
        if (!_userSettings.ReuseGameFiles)
        {
            _reuseSourceLabel.Text = hint = L("ReuseDisabled");
        }
        else if (selected is not null)
        {
            _reuseSourceLabel.Text = LF("LocalSource", ShortSourcePath(selected));
            hint = LF("LocalSource", selected) + Environment.NewLine + hint;
        }
        else
        {
            _reuseSourceLabel.Text = L("AutoSource");
            string[] sources = _discoveredFolders.Concat(_sessionFolders).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (sources.Length == 1)
            {
                if (_downloadAllFilesRadioButton.Checked)
                    _reuseSourceLabel.Text += "  ·  " + ShortSourcePath(sources[0]);
                hint = LF("AvailableSource", sources[0]) + Environment.NewLine + hint;
            }
            else if (sources.Length > 1)
                hint = LF("AvailableSources", sources.Length) + Environment.NewLine + hint;
        }
        _versionToolTip.SetToolTip(_reuseSourceLabel, selected ?? hint);
        _versionToolTip.SetToolTip(_reuseFilesButton, hint);
        _reuseFilesButton.AccessibleDescription = hint;
    }

    private static string ShortSourcePath(string folder)
    {
        string path = Path.TrimEndingDirectorySeparator(folder);
        string? parent = Path.GetDirectoryName(path);
        string? parentName = Path.GetFileName(parent);
        if (string.IsNullOrEmpty(parentName)) return path;
        return Path.Combine("…", parentName, Path.GetFileName(path));
    }

    private void UpdateFolderStatus()
    {
        if (_downloadAllFilesRadioButton.Checked)
        {
            _gameFolderStatusLabel.Text = "";
            _versionToolTip.SetToolTip(_gameFolderStatusLabel, null);
        }
        else if (_doomRootFolder is not null && FindPendingVersion(_doomRootFolder) is DownpatchVersion pendingVersion)
        {
            _gameFolderStatusLabel.Text = LF("PendingDirectStatus", pendingVersion.DisplayName);
        }
        else if (_doomRootFolder is null)
        {
            _gameFolderStatusLabel.Text = _discoveredFolders.Length > 1 ? LF("ChooseInstallation", _discoveredFolders.Length) : L("RootNotSelected");
        }
        else if (_upgradeRadioButton.Checked && _versionComboBox.Items.Count == 0)
        {
            _gameFolderStatusLabel.Text = L(_installedVersion is null ? "UpgradeUnknown" : "NoNewerVersion");
        }
        else if (_installedVersion is not null)
        {
            _gameFolderStatusLabel.Text = GetSelectedVersion() is { } target
                ? LF("VersionChange", _installedVersion.DisplayName, target.DisplayName)
                : LF("RootSelected", _installedVersion.DisplayName);
        }
        else
        {
            _gameFolderStatusLabel.Text = L("RootSelectedButVersionNotDetected");
        }

        if (!_downloadAllFilesRadioButton.Checked) _versionToolTip.SetToolTip(_gameFolderStatusLabel, _doomRootFolder);
    }

    internal static string T(string language, string key) => UiText.Get(language, key);

    #endregion
}
