using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm : Form
{
    #region Layout

    private void BuildInterface()
    {
        _titleLabel.Text = "EternalDownpatcher";
        _titleLabel.AutoSize = false;
        _titleLabel.Font = new Font("Bahnschrift", 14F, FontStyle.Bold);
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.SetBounds(12, 29, 300, 24);
        _themeToggleButton.SetBounds(626, 10, 34, 28);
        _themeToggleButton.Click += ThemeToggleButton_Click;
        _settingsButton.SetBounds(672, 10, 34, 28);
        _settingsButton.Click += SettingsButton_Click;
        _settingsButton.Font = new Font("Segoe MDL2 Assets", 12F);
        _appUpdateButton.Name = "appUpdate";
        _appUpdateButton.SetBounds(580, 10, 34, 28);
        _appUpdateButton.Click += AppUpdateButton_Click;
        _appUpdateButton.Visible = _appUpdateSupported;

        _gameFolderStatusLabel.SetBounds(12, 55, 455, 22);
        _gameFolderStatusLabel.Text = "DOOM Eternal root folder has not been selected.";
        _gameFolderStatusLabel.ForeColor = Color.Red;
        _gameFolderStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _selectGameFolderButton.SetBounds(472, 53, 236, 25);
        _selectGameFolderButton.Text = "Select DOOM Eternal Folder";
        _selectGameFolderButton.Click += SelectGameFolderButton_Click;
        _versionLabel.Text = "Game Version *";
        _versionLabel.AutoSize = false;
        _versionLabel.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _versionLabel.SetBounds(12, 92, 140, 20);
        _loginLabel.Text = "Steam Account Name *";
        _loginLabel.AutoSize = false;
        _loginLabel.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _loginLabel.SetBounds(160, 92, 160, 20);
        _passwordLabel.Text = "Steam Password *";
        _passwordLabel.AutoSize = false;
        _passwordLabel.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _passwordLabel.SetBounds(330, 92, 160, 20);
        _versionComboBox.SetBounds(12, 114, 140, 25);
        _versionComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _versionComboBox.DrawMode = DrawMode.OwnerDrawFixed;
        _versionComboBox.DrawItem += PaintVersionItem;
        _versionComboBox.IntegralHeight = false;
        _versionComboBox.DropDown += (_, _) =>
        {
            int longest = _versionComboBox.Items.Cast<DownpatchVersion>()
                .Select(item => TextRenderer.MeasureText(item.DisplayName, _versionComboBox.Font).Width)
                .DefaultIfEmpty(0).Max();
            _versionComboBox.DropDownWidth = Math.Max(_versionComboBox.Width,
                longest + SystemInformation.VerticalScrollBarWidth + LogicalToDeviceUnits(6));
            _versionComboBox.DropDownHeight = _versionComboBox.ItemHeight * Math.Clamp(_versionComboBox.Items.Count, 1, 7) + 2;
        };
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
        _downpatchFolderTextBox.Text = GetDefaultPatchFilesFolder();
        _downpatchFolderTextBox.TextChanged += (_, _) => UpdateRequiredFieldsStatus();
        _selectDownpatchFolderButton.SetBounds(674, 176, 34, 26);
        _selectDownpatchFolderButton.Click += SelectDownpatchFolderButton_Click;
        _startButton.SetBounds(12, 216, 112, 34);
        _startButton.Text = "Downpatch";
        _startButton.Font = new Font(Font, FontStyle.Bold);
        _startButton.Click += StartButton_Click;
        _downloadModePanel.SetBounds(150, 216, 318, 34);
        _downloadAllFilesRadioButton.SetBounds(0, 0, 165, 34);
        _downloadAllFilesRadioButton.Text = "Download All Files";
        _downloadAllFilesRadioButton.Font = new Font(Font, FontStyle.Bold);
        _downloadAllFilesRadioButton.Cursor = Cursors.Hand;
        _downloadAllFilesRadioButton.Checked = false;
        _downloadAllFilesRadioButton.Enabled = true;
        _downloadAllFilesRadioButton.CheckedChanged += DownloadMode_CheckedChanged;
        var modeStatusFont = new Font(Font.FontFamily, 8.25F);
        _downloadAllFilesRadioButton.CheckedChanged += (_, _) =>
            _gameFolderStatusLabel.Font = _downloadAllFilesRadioButton.Checked ? modeStatusFont : Font;
        _gameFolderStatusLabel.Disposed += (_, _) => modeStatusFont.Dispose();
        _downloadAllFilesRadioButton.Paint += PaintModeRadioButton;
        _patchExistingRadioButton.SetBounds(173, 2, 145, 30);
        _patchExistingRadioButton.Text = "Downpatch";
        _patchExistingRadioButton.Font = new Font(Font, FontStyle.Bold);
        _patchExistingRadioButton.Cursor = Cursors.Hand;
        _patchExistingRadioButton.Paint += PaintModeRadioButton;
        // Put both buttons in one panel so choosing one clears the other
        _downloadModePanel.Controls.Add(_downloadAllFilesRadioButton);
        _downloadModePanel.Controls.Add(_patchExistingRadioButton);
        _validateFilesCheckBox.SetBounds(488, 221, 152, 24);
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
        Controls.Add(_titleLabel);
        Controls.Add(_appUpdateButton);
        Controls.Add(_themeToggleButton);
        Controls.Add(_settingsButton);
        Controls.Add(_gameFolderStatusLabel);
        Controls.Add(_selectGameFolderButton);
        Controls.Add(_versionLabel);
        Controls.Add(_loginLabel);
        Controls.Add(_passwordLabel);
        Controls.Add(_versionComboBox);
        Controls.Add(new InputFrame(_steamUsernameTextBox, _loginLabel));
        Controls.Add(new InputFrame(_steamPasswordTextBox, _passwordLabel));
        Controls.Add(_requiredFieldsLabel);
        Controls.Add(_folderLabel);
        Controls.Add(new InputFrame(_downpatchFolderTextBox, _folderLabel));
        Controls.Add(_selectDownpatchFolderButton);
        Controls.Add(_startButton);
        Controls.Add(_downloadModePanel);
        Controls.Add(_validateFilesCheckBox);
        Controls.Add(_consoleLabel);
        Controls.Add(_copyLogButton);
        Controls.Add(_consoleBox);
        Controls.Add(_restoreProgressBar);
        Controls.Add(_restoreBackupButton);
        Controls.Add(_openOutputFolderButton);

        foreach (Control control in Controls)
        {
            if (IsToolbarIcon(control))
                control.Paint += PaintToolbarIcon;
            else if (control == _validateFilesCheckBox)
                control.Paint += PaintModeCheckBox;
        }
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

    private void SettingsButton_Click(object? sender, EventArgs e)
    {
        using SettingsForm settingsForm = new(_userSettings, this);
        if (settingsForm.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        ApplySettings(settingsForm);
    }

    private void ApplySettings(SettingsForm settingsForm)
    {
        _userSettings.Language = settingsForm.SelectedLanguage;
        _userSettings.CreateBackup = settingsForm.CreateBackup;
        _userSettings.ShowSeasonalSnow = settingsForm.ShowSeasonalSnow;
        _userSettings.RememberGameFolder = settingsForm.RememberGameFolder;
        _userSettings.GameFolder = settingsForm.RememberGameFolder ? _doomRootFolder ?? _userSettings.GameFolder : "";
        _userSettings.RememberSteamAccount = settingsForm.RememberSteamAccount;
        _userSettings.SteamAccountName = settingsForm.RememberSteamAccount ? _steamUsernameTextBox.Text.Trim() : "";
        if (!_saveSettings(_userSettings))
            MessageBox.Show(this, L("SettingsSaveFailed"), "EternalDownpatcher",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        RefreshDownpatchVersions();
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        string language = string.IsNullOrWhiteSpace(_userSettings.Language) ? "en" : _userSettings.Language;
        _selectGameFolderButton.Text = T(language, "SelectGameFolder");
        _versionLabel.Text = T(language, "GameVersion");
        _loginLabel.Text = T(language, "SteamUsername");
        _passwordLabel.Text = T(language, "SteamPassword");
        _downloadAllFilesRadioButton.Text = T(language, "DownloadAllFiles");
        _patchExistingRadioButton.Text = T(language, "PatchExistingMode");
        _validateFilesCheckBox.Text = T(language, "ValidateFiles");
        _consoleLabel.Text = T(language, "OutputLog");
        _copyLogButton.AccessibleName = T(language, "CopyLog");
        _versionToolTip.SetToolTip(_copyLogButton, _copyLogButton.AccessibleName);
        SetButtonHint(_selectDownpatchFolderButton, T(language, "ChooseFolder"));
        _restoreBackupButton.Text = T(language, "RestoreBackup");
        SetButtonHint(_restoreBackupButton, T(language, "RestoreHint"));
        SetButtonHint(_openOutputFolderButton, T(language, "OpenFolder"));
        SetButtonHint(_settingsButton, T(language, "SettingsHint"));
        RefreshAppUpdateButton();
        UpdateThemeToggleHint();
        UpdateActionButton();
        UpdateSeasonControls();
        ApplyThemeToControl(_selectGameFolderButton, GetThemePalette(_isDarkTheme), _isDarkTheme);
        _folderLabel.Text = _downloadAllFilesRadioButton.Checked ? T(language, "DownloadFolder") : T(language, "PatchFilesFolder");
        if (_downloadAllFilesRadioButton.Checked)
        {
            _gameFolderStatusLabel.Text = T(language, "DownloadAllFilesStatus");
        }
        else if (_doomRootFolder is not null && FindPendingVersion(_doomRootFolder) is DownpatchVersion pendingVersion)
        {
            _gameFolderStatusLabel.Text = LF("PendingDirectStatus", pendingVersion.DisplayName);
        }
        else if (_doomRootFolder is null)
        {
            _gameFolderStatusLabel.Text = T(language, "RootNotSelected");
        }
        else if (_installedVersion is not null)
        {
            _gameFolderStatusLabel.Text = string.Format(T(language, "RootSelected"), _installedVersion.DisplayName);
        }
        else
        {
            _gameFolderStatusLabel.Text = T(language, "RootSelectedButVersionNotDetected");
        }

        UpdateBackupMode();
        UpdateRequiredFieldsStatus();
    }

    internal static string T(string language, string key) => UiText.Get(language, key);
    #endregion
}
