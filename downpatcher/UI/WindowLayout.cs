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

        _gameFolderStatusLabel.SetBounds(12, 39, 455, 22);
        _gameFolderStatusLabel.Text = "Doom Eternal root folder has not been selected.";
        _gameFolderStatusLabel.ForeColor = Color.Red;
        _gameFolderStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _gameFolderStatusLabel.AutoEllipsis = true;
        _selectGameFolderButton.SetBounds(472, 53, 236, 25);
        _selectGameFolderButton.Text = "Select DOOM Eternal Folder";
        _selectGameFolderButton.Click += SelectGameFolderButton_Click;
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
        _downpatchFolderTextBox.SetBounds(12, 178, 642, 21);
        _downpatchFolderTextBox.Text = GetDefaultDownloadFolder();
        _downpatchFolderTextBox.TextChanged += (_, _) => UpdateRequiredFieldsStatus();
        _selectDownpatchFolderButton.SetBounds(674, 176, 34, 26);
        _selectDownpatchFolderButton.Click += SelectDownpatchFolderButton_Click;
        _startButton.SetBounds(12, 216, 104, 34);
        _startButton.Text = "Downpatch";
        _startButton.Font = new Font(Font, FontStyle.Bold);
        _startButton.Click += StartButton_Click;
        _downloadModePanel.SetBounds(132, 216, 428, 34);
        _downloadAllFilesRadioButton.SetBounds(0, 0, 158, 34);
        _patchExistingRadioButton.SetBounds(164, 0, 137, 34);
        _upgradeRadioButton.SetBounds(307, 0, 121, 34);
        foreach (RadioButton mode in new[] { _downloadAllFilesRadioButton, _patchExistingRadioButton, _upgradeRadioButton })
        {
            mode.Font = _startButton.Font;
            mode.Cursor = Cursors.Hand;
            mode.CheckedChanged += DownloadMode_CheckedChanged;
            mode.Paint += PaintModeRadioButton;
            _downloadModePanel.Controls.Add(mode);
        }
        _validateFilesCheckBox.SetBounds(570, 221, 138, 24);
        var modeStatusFont = new Font(Font.FontFamily, 8.25F);
        _downloadAllFilesRadioButton.CheckedChanged += (_, _) =>
            _gameFolderStatusLabel.Font = _downloadAllFilesRadioButton.Checked ? modeStatusFont : Font;
        _gameFolderStatusLabel.Disposed += (_, _) => modeStatusFont.Dispose();
        _validateFilesCheckBox.Text = "Validate files";
        _validateFilesCheckBox.Font = Font;
        _validateFilesCheckBox.Cursor = Cursors.Hand;
        _validateFilesCheckBox.Checked = true;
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
            _gameFolderStatusLabel, _selectGameFolderButton,
            _versionLabel, _loginLabel, _passwordLabel, _versionComboBox,
            new InputFrame(_steamUsernameTextBox, _loginLabel),
            new InputFrame(_steamPasswordTextBox, _passwordLabel),
            _requiredFieldsLabel, _folderLabel, new InputFrame(_downpatchFolderTextBox, _folderLabel),
            _selectDownpatchFolderButton, _startButton, _downloadModePanel, _validateFilesCheckBox,
            _consoleLabel, _copyLogButton, _consoleBox, _restoreProgressBar,
            _restoreBackupButton, _openOutputFolderButton
        ]);

        foreach (var button in Controls.OfType<Button>().Where(IsToolbarIcon))
            button.Paint += PaintToolbarIcon;
        _validateFilesCheckBox.Paint += PaintModeCheckBox;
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
        _selectGameFolderButton.Text = T(language, "SelectGameFolder");
        _versionLabel.Text = T(language, "GameVersion");
        _versionComboBox.AccessibleName = _versionLabel.Text;
        _loginLabel.Text = T(language, "SteamUsername");
        _passwordLabel.Text = T(language, "SteamPassword");
        _downloadAllFilesRadioButton.Text = T(language, "DownloadAllFiles");
        _patchExistingRadioButton.Text = T(language, "PatchExistingMode");
        _upgradeRadioButton.Text = T(language, "Upgrade");
        _titleLabel.Text = _downloadAllFilesRadioButton.Checked ? _downloadAllFilesRadioButton.Text
            : _upgradeRadioButton.Checked ? _upgradeRadioButton.Text : _patchExistingRadioButton.Text;
        _validateFilesCheckBox.Text = T(language, "ValidateFiles");
        _consoleLabel.Text = T(language, "OutputLog");
        _copyLogButton.AccessibleName = T(language, "CopyLog");
        _versionToolTip.SetToolTip(_copyLogButton, _copyLogButton.AccessibleName);
        SetButtonHint(_selectDownpatchFolderButton, T(language, _downloadAllFilesRadioButton.Checked ? "ChooseFolder" : "SelectGameFolder"));
        _restoreBackupButton.Text = T(language, "RestoreBackup");
        SetButtonHint(_restoreBackupButton, T(language, "RestoreHint"));
        SetButtonHint(_openOutputFolderButton, T(language, "OpenFolder"));
        SetButtonHint(_settingsButton, T(language, "SettingsHint"));
        RefreshAppUpdateButton();
        UpdateThemeToggleHint();
        UpdateActionButton();
        UpdateSeasonControls();
        ApplyThemeToControl(_selectGameFolderButton, GetThemePalette(_isDarkTheme), _isDarkTheme);
        if (_downloadAllFilesRadioButton.Checked)
        {
            string[] sources = _userSettings.ReuseGameFiles
                ? _discoveredFolders.Append(_doomRootFolder ?? "").Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                : [];
            _gameFolderStatusLabel.Text = sources.Length switch
            {
                0 => T(language, "DownloadAllFilesStatus"),
                1 => LF("ReuseFrom", ShortSourcePath(sources[0])),
                _ => LF("AvailableSources", sources.Length)
            };
            _versionToolTip.SetToolTip(_gameFolderStatusLabel, string.Join(Environment.NewLine, sources));
        }
        else if (_doomRootFolder is not null && FindPendingVersion(_doomRootFolder) is DownpatchVersion pendingVersion)
        {
            _gameFolderStatusLabel.Text = LF("PendingDirectStatus", pendingVersion.DisplayName);
        }
        else if (_doomRootFolder is null)
        {
            _gameFolderStatusLabel.Text = _discoveredFolders.Length > 1 ? LF("ChooseInstallation", _discoveredFolders.Length) : T(language, "RootNotSelected");
        }
        else if (_upgradeRadioButton.Checked && _versionComboBox.Items.Count == 0)
        {
            _gameFolderStatusLabel.Text = L(_installedVersion is null ? "UpgradeUnknown" : "NoNewerVersion");
        }
        else if (_installedVersion is not null)
        {
            _gameFolderStatusLabel.Text = string.Format(T(language, "RootSelected"), _installedVersion.DisplayName) + "  ·  " + ShortSourcePath(_doomRootFolder);
        }
        else
        {
            _gameFolderStatusLabel.Text = T(language, "RootSelectedButVersionNotDetected");
        }

        if (!_downloadAllFilesRadioButton.Checked) _versionToolTip.SetToolTip(_gameFolderStatusLabel, _doomRootFolder);
        UpdateBackupMode();
        UpdateRequiredFieldsStatus();
    }

    private static string ShortSourcePath(string folder)
    {
        string path = Path.TrimEndingDirectorySeparator(folder);
        string? parent = Path.GetDirectoryName(path);
        string? parentName = Path.GetFileName(parent);
        if (string.IsNullOrEmpty(parentName)) return path;
        return Path.Combine("…", parentName, Path.GetFileName(path));
    }

    internal static string T(string language, string key) => UiText.Get(language, key);

    #endregion
}
