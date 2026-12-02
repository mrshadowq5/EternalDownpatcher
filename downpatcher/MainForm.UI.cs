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

    #region Theme

    private void PaintVersionItem(object? sender, DrawItemEventArgs e)
    {
        bool closedField = (e.State & DrawItemState.ComboBoxEdit) != 0;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color background = !closedField && selected ? SystemColors.Highlight : _versionComboBox.BackColor;
        Color foreground = !_versionComboBox.Enabled ? SystemColors.GrayText :
            !closedField && selected ? SystemColors.HighlightText : _versionComboBox.ForeColor;
        using var fill = new SolidBrush(background);
        e.Graphics.FillRectangle(fill, e.Bounds);

        if (e.Index >= 0 && e.Index < _versionComboBox.Items.Count)
        {
            string text = _versionComboBox.GetItemText(_versionComboBox.Items[e.Index]) ?? string.Empty;
            TextRenderer.DrawText(e.Graphics, text, _versionComboBox.Font, e.Bounds, foreground,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        if (closedField && _versionComboBox.Focused && ShowFocusCues)
        {
            using var focus = new Pen(foreground);
            e.Graphics.DrawLine(focus, e.Bounds.Left + 2, e.Bounds.Bottom - 1,
                e.Bounds.Right - 3, e.Bounds.Bottom - 1);
        }
        else if (!closedField)
            e.DrawFocusRectangle();
    }

    private static void PaintModeCheckBox(object? sender, PaintEventArgs e)
    {
        if (sender is CheckBox checkBox)
            PaintCheckBox(checkBox, e.Graphics, drawFocus: false);
    }

    private void PaintModeRadioButton(object? sender, PaintEventArgs e)
    {
        if (sender is not RadioButton radioButton)
            return;
        Color accent = radioButton.FlatAppearance.CheckedBackColor;
        Color backgroundColor = LerpColor(radioButton.BackColor, radioButton.ForeColor, 0.055);
        if (radioButton.Enabled && radioButton.Checked)
            backgroundColor = LerpColor(backgroundColor, accent, 0.24);
        if (radioButton.Enabled && radioButton.ClientRectangle.Contains(radioButton.PointToClient(MousePosition)))
            backgroundColor = LerpColor(backgroundColor, radioButton.ForeColor,
                radioButton.Capture && MouseButtons.HasFlag(MouseButtons.Left) ? 0.15 : 0.08);
        Color textColor = radioButton.Enabled ? radioButton.ForeColor : LerpColor(backgroundColor, radioButton.ForeColor, 0.65);
        Color outline = radioButton.Enabled && radioButton.Checked ? accent :
            LerpColor(backgroundColor, radioButton.ForeColor, radioButton.Enabled ? 0.35 : 0.2);
        ActionButton.PaintSurface(e.Graphics, radioButton, backgroundColor, LerpColor(backgroundColor, outline, 0.65),
            radioButton.Focused && ShowFocusCues ? textColor : Color.Empty);

        float scale = radioButton.DeviceDpi / 96F;
        int size = (int)Math.Round(14 * scale);
        int inset = (int)Math.Round(8 * scale);
        Rectangle glyph = new(inset, (radioButton.Height - size) / 2, size - 1, size - 1);
        Color glyphColor = radioButton.Enabled && radioButton.Checked ? accent : LerpColor(backgroundColor, radioButton.ForeColor, 0.08);
        using SolidBrush fill = new(glyphColor);
        using Pen border = new(radioButton.Enabled && radioButton.Checked ? accent : LerpColor(backgroundColor, radioButton.ForeColor, 0.5));
        var state = e.Graphics.Save();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillEllipse(fill, glyph);
        e.Graphics.DrawEllipse(border, glyph);
        if (radioButton.Checked)
        {
            int innerInset = (int)Math.Round(4 * scale);
            using SolidBrush dot = new(radioButton.Enabled ? Color.White : textColor);
            e.Graphics.FillEllipse(dot, Rectangle.Inflate(glyph, -innerInset, -innerInset));
        }
        e.Graphics.Restore(state);
        Rectangle text = Rectangle.FromLTRB(glyph.Right + inset, 0, radioButton.Width - inset, radioButton.Height);
        TextRenderer.DrawText(e.Graphics, radioButton.Text, radioButton.Font, text, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    internal static void PaintCheckBox(CheckBox checkBox, Graphics graphics, bool drawFocus)
    {
        Color accent = checkBox.FlatAppearance.CheckedBackColor;
        Color backgroundColor = checkBox.BackColor;
        Color textColor = checkBox.Enabled ? checkBox.ForeColor : LerpColor(backgroundColor, checkBox.ForeColor, 0.65);
        using SolidBrush background = new(backgroundColor);
        graphics.FillRectangle(background, checkBox.ClientRectangle);

        float scale = checkBox.DeviceDpi / 96F;
        int size = (int)Math.Round(13 * scale);
        int inset = (int)Math.Round(scale);
        Rectangle glyph = new(inset, (checkBox.Height - size) / 2, size - 1, size - 1);
        Color glyphColor = checkBox.Enabled && checkBox.Checked ? accent : LerpColor(backgroundColor, checkBox.ForeColor, 0.08);
        using SolidBrush fill = new(glyphColor);
        using Pen border = new(checkBox.Enabled && checkBox.Checked ? accent : LerpColor(backgroundColor, checkBox.ForeColor, 0.5));
        graphics.FillRectangle(fill, glyph);
        graphics.DrawRectangle(border, glyph);
        if (checkBox.CheckState != CheckState.Unchecked)
        {
            using Pen mark = new(checkBox.Enabled ? Color.White : textColor, Math.Max(1, 2 * scale));
            if (checkBox.CheckState == CheckState.Indeterminate)
                graphics.DrawLine(mark, glyph.Left + glyph.Width * 0.2F, glyph.Top + glyph.Height * 0.5F,
                    glyph.Left + glyph.Width * 0.8F, glyph.Top + glyph.Height * 0.5F);
            else
                graphics.DrawLines(mark, [
                    new PointF(glyph.Left + glyph.Width * 0.2F, glyph.Top + glyph.Height * 0.5F),
                    new PointF(glyph.Left + glyph.Width * 0.45F, glyph.Top + glyph.Height * 0.75F),
                    new PointF(glyph.Left + glyph.Width * 0.8F, glyph.Top + glyph.Height * 0.2F)]);
        }
        Rectangle text = Rectangle.FromLTRB(glyph.Right + (int)Math.Round(5 * scale), 0, checkBox.Width, checkBox.Height);
        TextRenderer.DrawText(graphics, checkBox.Text, checkBox.Font, text, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        if (drawFocus && checkBox.Enabled && checkBox.Focused)
        {
            using Pen focus = new(textColor, Math.Max(1, scale));
            int y = glyph.Bottom + (int)Math.Round(2 * scale);
            graphics.DrawLine(focus, glyph.Left, y, glyph.Right, y);
        }
    }

    internal readonly record struct ThemePalette(Color FormBack, Color TextColor, Color MutedTextColor, Color InputBack, Color InputFore, Color InputBorder, Color ButtonBack, Color ButtonFore, Color ButtonHover, Color ButtonDown, Color ErrorColor, Color SuccessColor, Color LogBack, Color LogFore, Color AccentColor);
    private void ConfigureThemeTransition()
    {
        _themeTransitionTimer.Interval = 15;
        _themeTransitionTimer.Tick += ThemeTransitionTimer_Tick;
    }

    private void StartThemeTransition(bool dark)
    {
        _themeTransitionTimer.Stop();
        _targetDarkTheme = dark;
        _themeTransitionFrame = 0;
        _themeTransitionFrom = CaptureCurrentThemePalette();
        _themeTransitionTo = GetThemePalette(dark);
        UpdateThemeToggleHint();
        _themeToggleButton.Invalidate();
        _themeTransitionTimer.Start();
    }

    private void ThemeTransitionTimer_Tick(object? sender, EventArgs e)
    {
        _themeTransitionFrame++;
        double progress = Math.Min(1.0, (double)_themeTransitionFrame / ThemeTransitionFrames);
        progress = progress * progress * (3.0 - 2.0 * progress);
        ThemePalette palette = LerpThemePalette(_themeTransitionFrom, _themeTransitionTo, progress);
        ApplyThemePalette(palette, _targetDarkTheme);
        if (_themeTransitionFrame < ThemeTransitionFrames)
        {
            return;
        }

        _themeTransitionTimer.Stop();
        _isDarkTheme = _targetDarkTheme;
        ApplyTheme(_isDarkTheme);
    }

    private ThemePalette CaptureCurrentThemePalette()
    {
        ThemePalette fallback = GetThemePalette(_isDarkTheme);
        return new ThemePalette(BackColor, ForeColor, fallback.MutedTextColor, _steamUsernameTextBox.BackColor, _steamUsernameTextBox.ForeColor, fallback.InputBorder, _restoreBackupButton.BackColor, _restoreBackupButton.ForeColor, fallback.ButtonHover, fallback.ButtonDown, fallback.ErrorColor, fallback.SuccessColor, _consoleBox.BackColor, _consoleBox.ForeColor, _downloadAllFilesRadioButton.FlatAppearance.CheckedBackColor);
    }

    internal static ThemePalette GetThemePalette(bool dark)
    {
        if (dark)
        {
            return new ThemePalette(Color.FromArgb(21, 23, 28), Color.FromArgb(235, 238, 245), Color.FromArgb(170, 176, 188), Color.FromArgb(32, 36, 43), Color.FromArgb(240, 243, 250), Color.FromArgb(74, 82, 97), Color.FromArgb(42, 47, 56), Color.FromArgb(240, 243, 250), Color.FromArgb(52, 59, 70), Color.FromArgb(35, 40, 48), Color.FromArgb(255, 107, 107), Color.FromArgb(123, 216, 143), Color.Black, Color.FromArgb(235, 235, 235), Color.FromArgb(0, 120, 215));
        }

        Color ink = Color.FromArgb(39, 49, 57);
        return new ThemePalette(
            FormBack: Color.FromArgb(202, 207, 211),
            TextColor: ink,
            MutedTextColor: Color.FromArgb(69, 79, 88),
            InputBack: Color.FromArgb(226, 230, 232),
            InputFore: ink,
            InputBorder: Color.FromArgb(89, 103, 114),
            ButtonBack: Color.FromArgb(188, 197, 204),
            ButtonFore: ink,
            ButtonHover: Color.FromArgb(177, 190, 199),
            ButtonDown: Color.FromArgb(164, 180, 192),
            ErrorColor: Color.FromArgb(143, 52, 55),
            SuccessColor: Color.FromArgb(43, 93, 71),
            LogBack: Color.FromArgb(52, 61, 68),
            LogFore: Color.FromArgb(222, 228, 232),
            AccentColor: Color.FromArgb(48, 92, 124));
    }

    private static ThemePalette LerpThemePalette(ThemePalette from, ThemePalette to, double amount)
    {
        return new ThemePalette(LerpColor(from.FormBack, to.FormBack, amount), LerpColor(from.TextColor, to.TextColor, amount), LerpColor(from.MutedTextColor, to.MutedTextColor, amount), LerpColor(from.InputBack, to.InputBack, amount), LerpColor(from.InputFore, to.InputFore, amount), LerpColor(from.InputBorder, to.InputBorder, amount), LerpColor(from.ButtonBack, to.ButtonBack, amount), LerpColor(from.ButtonFore, to.ButtonFore, amount), LerpColor(from.ButtonHover, to.ButtonHover, amount), LerpColor(from.ButtonDown, to.ButtonDown, amount), LerpColor(from.ErrorColor, to.ErrorColor, amount), LerpColor(from.SuccessColor, to.SuccessColor, amount), LerpColor(from.LogBack, to.LogBack, amount), LerpColor(from.LogFore, to.LogFore, amount), LerpColor(from.AccentColor, to.AccentColor, amount));
    }

    internal static Color LerpColor(Color from, Color to, double amount)
    {
        int red = LerpByte(from.R, to.R, amount);
        int green = LerpByte(from.G, to.G, amount);
        int blue = LerpByte(from.B, to.B, amount);
        return Color.FromArgb(red, green, blue);
    }

    private static int LerpByte(int from, int to, double amount)
    {
        return (int)Math.Round(from + ((to - from) * amount));
    }

    private void ApplyTheme(bool dark)
    {
        _targetDarkTheme = _isDarkTheme = dark;
        ApplyThemePalette(GetThemePalette(dark), dark);
        UpdateThemeToggleHint();
    }

    private void ApplyThemePalette(ThemePalette palette, bool dark)
    {
        SuspendLayout();
        BackColor = palette.FormBack;
        ForeColor = palette.TextColor;
        foreach (Control control in Controls)
        {
            ApplyThemeToControl(control, palette, dark);
        }

        _consoleBox.BackColor = palette.LogBack;
        _consoleBox.ForeColor = palette.LogFore;
        ApplyStatusLabelColors(palette);
        ResumeLayout();
        Invalidate(true);
    }

    private void ApplyThemeToControl(Control control, ThemePalette palette, bool dark)
    {
        if (control is InputFrame field)
        {
            field.SetTheme(palette);
            return;
        }
        if (control is TextBox textBox)
        {
            bool isLog = ReferenceEquals(textBox, _consoleBox);
            textBox.BackColor = isLog ? palette.LogBack : palette.InputBack;
            textBox.ForeColor = isLog ? palette.LogFore : palette.InputFore;
            textBox.BorderStyle = BorderStyle.FixedSingle;
        }
        else if (control is ComboBox comboBox)
        {
            comboBox.BackColor = palette.InputBack;
            comboBox.ForeColor = palette.InputFore;
            comboBox.FlatStyle = FlatStyle.Flat;
        }
        else if (control is ActionButton action)
        {
            ButtonTone tone = ButtonTone.Secondary;
            if (action == _startButton)
                tone = _isRunning && !_isRestoringBackup ? ButtonTone.Danger : ButtonTone.Primary;
            else if (action == _copyLogButton || action == _openOutputFolderButton || action == _selectDownpatchFolderButton)
                tone = ButtonTone.Quiet;
            action.SetTheme(palette, tone);
        }
        else if (control is Button button && IsToolbarIcon(button))
        {
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Cursor = Cursors.Hand;
            button.BackColor = palette.FormBack;
            button.ForeColor = button == _appUpdateButton ? palette.SuccessColor : palette.TextColor;
            button.FlatAppearance.MouseOverBackColor = LerpColor(palette.FormBack, button.ForeColor, 0.10);
            button.FlatAppearance.MouseDownBackColor = LerpColor(palette.FormBack, button.ForeColor, 0.19);
        }
        else if (control is RadioButton radioButton)
        {
            radioButton.BackColor = palette.FormBack;
            radioButton.ForeColor = palette.TextColor;
            radioButton.FlatStyle = FlatStyle.Flat;
            radioButton.FlatAppearance.CheckedBackColor = palette.AccentColor;
        }
        else if (control is CheckBox checkBox)
        {
            checkBox.BackColor = palette.FormBack;
            checkBox.ForeColor = palette.TextColor;
            checkBox.FlatStyle = FlatStyle.Flat;
            checkBox.FlatAppearance.BorderColor = palette.InputBorder;
            checkBox.FlatAppearance.CheckedBackColor = palette.AccentColor;
            checkBox.FlatAppearance.MouseOverBackColor = palette.ButtonHover;
        }
        else if (control is Label label)
        {
            label.BackColor = palette.FormBack;
            if (label == _gameFolderStatusLabel || label == _requiredFieldsLabel)
            {
                ApplyStatusLabelColors(palette);
            }
            else if (label == _titleLabel)
            {
                label.ForeColor = dark ? Color.FromArgb(245, 247, 255) : Color.FromArgb(20, 24, 31);
            }
            else if (string.IsNullOrWhiteSpace(label.Text))
            {
                label.ForeColor = palette.MutedTextColor;
            }
            else
            {
                label.ForeColor = palette.TextColor;
            }
        }
        else
        {
            control.BackColor = palette.FormBack;
            control.ForeColor = palette.TextColor;
        }

        foreach (Control child in control.Controls)
        {
            ApplyThemeToControl(child, palette, dark);
        }
    }

    private void ApplyStatusLabelColors(ThemePalette palette)
    {
        _gameFolderStatusLabel.ForeColor = _isRestoringBackup ? palette.TextColor :
            IsPositiveStatus(_gameFolderStatusLabel.Text) ? palette.SuccessColor : palette.ErrorColor;
        _requiredFieldsLabel.ForeColor = IsPositiveStatus(_requiredFieldsLabel.Text) ? palette.SuccessColor : palette.ErrorColor;
    }

    private static bool IsPositiveStatus(string text)
    {
        string value = text.ToLowerInvariant();
        return value.Contains("ready") || value.Contains("готово") || value.Contains("listo") || value.Contains("root selected") || value.Contains("папка выбрана") || value.Contains("carpeta seleccionada") || value.Contains("download all files mode") || value.Contains("режим download all files") || value.Contains("modo download all files") || value.Contains("installed version") || value.Contains("установленная версия") || value.Contains("versión instalada");
    }

    private void ThemeToggleButton_Click(object? sender, EventArgs e)
    {
        bool newDarkMode = !_targetDarkTheme;
        _userSettings.DarkMode = newDarkMode;
        if (!_saveSettings(_userSettings)) WriteLog(L("SettingsSaveFailed"));
        StartThemeTransition(newDarkMode);
    }

    #endregion

    #region Icons

    private bool IsToolbarIcon(Control control) =>
        control == _appUpdateButton || control == _themeToggleButton || control == _settingsButton;

    private static readonly PointF[] SettingsOutline = CreateSettingsOutline();

    private static PointF[] CreateSettingsOutline()
    {
        const int teeth = 6;
        ReadOnlySpan<(float Angle, float Radius)> tooth = [(-21, 5.8f), (-12, 8.3f), (12, 8.3f), (21, 5.8f)];
        var outline = new PointF[teeth * tooth.Length];
        int index = 0;
        for (int i = 0; i < teeth; i++)
        {
            foreach (var (offset, radius) in tooth)
            {
                float angle = (i * 60 - 90 + offset) * MathF.PI / 180;
                var (y, x) = MathF.SinCos(angle);
                outline[index++] = new PointF(radius * x, radius * y);
            }
        }
        return outline;
    }

    private void PaintToolbarIcon(object? sender, PaintEventArgs e)
    {
        if (sender is not Button button) return;
        Color ink = button.Enabled ? button.ForeColor : LerpColor(button.BackColor, button.ForeColor, 0.55);
        var g = e.Graphics;
        bool hovered = button.ClientRectangle.Contains(button.PointToClient(Cursor.Position));
        bool pressed = hovered && button.Capture && MouseButtons.HasFlag(MouseButtons.Left);
        Color surface = button.Enabled && hovered
            ? (pressed ? button.FlatAppearance.MouseDownBackColor : button.FlatAppearance.MouseOverBackColor)
            : button.BackColor;
        ActionButton.PaintSurface(g, button, surface, surface,
            button.Focused && ShowFocusCues ? ink : Color.Empty, inset: 2);
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = button.DeviceDpi / 96f;
        g.TranslateTransform((button.ClientSize.Width - 1) / 2f, (button.ClientSize.Height - 1) / 2f);
        g.ScaleTransform(scale, scale);

        using var stroke = new Pen(ink, button == _appUpdateButton ? 2.2f : 1.6f)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
        };
        if (button == _appUpdateButton)
        {
            g.DrawLine(stroke, 0, -8, 0, 2.6f);
            PointF[] arrow = [new(-5, -1.5f), new(0, 3.5f), new(5, -1.5f)];
            g.DrawLines(stroke, arrow);
            g.DrawLine(stroke, -6, 8, 6, 8);
        }
        else if (button == _settingsButton)
        {
            g.DrawPolygon(stroke, SettingsOutline);
            g.DrawEllipse(stroke, -2.6f, -2.6f, 5.2f, 5.2f);
        }
        else if (_targetDarkTheme)
        {
            g.DrawEllipse(stroke, -3.6f, -3.6f, 7.2f, 7.2f);
            for (int i = 0; i < 8; i++)
            {
                g.DrawLine(stroke, 0, -6.3f, 0, -8.2f);
                g.RotateTransform(45);
            }
        }
        else
        {
            using var crescent = new GraphicsPath();
            crescent.AddArc(-8, -8, 16, 16, 20, 250);
            crescent.AddBezier(0f, -8f, -3.6f, -2.3f, 1f, 4.7f, 7.52f, 2.74f);
            crescent.CloseFigure();
            g.DrawPath(stroke, crescent);
        }
        g.Restore(state);
    }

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
        string action = _downloadAllFilesRadioButton.Checked ? "Download" : "Downpatch";
        _startButton.Text = L(cancel ? (stopping ? "CancellingAction" : "CancelAction") : action);
        _startButton.Enabled = _isRunning ? cancel && _operationCancellation != null && !stopping : _versions.Count > 0;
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

    internal static string T(string language, string key)
    {
        Dictionary<string, string> en = new()
        {
            ["RememberGameFolder"] = "Remember game folder",
            ["AppUpdateTitle"] = "EternalDownpatcher update",
            ["AppUpdateAvailable"] = "Version {0} is available",
            ["AppUpdateChanges"] = "What’s new",
            ["AppUpdateNoNotes"] = "No release notes were published for this version.",
            ["AppUpdateInstalled"] = "Installed version: {0}",
            ["AppUpdateNow"] = "Update now",
            ["AppUpdateCheckHint"] = "Check for and install an EternalDownpatcher update",
            ["AppUpdateInstallHint"] = "Install EternalDownpatcher {0}",
            ["AppUpdateChecking"] = "Checking for an EternalDownpatcher update…",
            ["AppUpdateCurrent"] = "No EternalDownpatcher update is available.",
            ["AppUpdateLater"] = "Later",
            ["AppUpdateDownload"] = "Downloading EternalDownpatcher…",
            ["AppUpdateVerify"] = "Verifying the new version…",
            ["AppUpdateFailed"] = "Could not update EternalDownpatcher: {0}",
            ["AppUpdateCheckFailed"] = "Could not check for EternalDownpatcher updates: {0}",
            ["AppUpdateRateLimited"] = "GitHub temporarily limited update checks. Retrying after {0:G} (local time).",
            ["AppUpdateRateLimitedAgain"] = "GitHub is still limiting update checks. Reopen the app after {0:G} (local time) to check again.",
            ["AppUpdateRestart"] = "The app will restart after installing the update.",
            ["SelectGameFolder"] = "Select game folder",
            ["GameVersion"] = "Game Version *",
            ["SteamUsername"] = "Steam Account Name *",
            ["SteamPassword"] = "Steam Password *",
            ["SettingsSaveFailed"] = "Could not save the application settings.",
            ["SteamGuardPrompt"] = "Enter the Steam Guard code from your email or authenticator app. The code will not be saved.",
            ["SteamGuardConfirm"] = "Continue",
            ["SteamGuardCancel"] = "Cancel",
            ["DownloadAllFiles"] = "Download All Files",
            ["PatchExistingMode"] = "Downpatch",
            ["ValidateFiles"] = "Validate files",
            ["CreateBackup"] = "Create backup",
            ["ManifestPlanning"] = "Preparing the download file list...",
            ["VerifyingDownload"] = "Verifying downloaded files against target manifests...",
            ["VerifyDownloadFile"] = "Verifying file {0}/{1}: {2}",
            ["ManifestSourceFallback"] = "Could not compare the source version: {0}. The full target file set will be checked.",
            ["ManifestTargetFallback"] = "Could not prepare the manifest comparison: {0}. Using the full target file set.",
            ["ManifestSelectionLog"] = "Selected {0} of {1} files: {2:F2} GB instead of {3:F2} GB of target data.",
            ["ManifestPreparationNotice"] = "Matching files are kept. If the source version cannot be compared, the full target file set is used.",
            ["BackupPatchConfirmation"] = "This will download the required files, back up replaced originals, then apply the selected version. Continue?",
            ["VerifiedRollbackFiles"] = "Verified rollback: download/apply {0} changed files; matching files are kept.",
            ["ReuseVerifiedDownload"] = "Keeping the download folder. Existing selected files will be verified and reused; unrelated files will not be applied.",
            ["DirectReuseHint"] = "Backup off: check and update the game in place.",
            ["DirectGameFolder"] = "Game folder (updated directly)",
            ["NoBackupConfirmation"] = "Update this installation directly to version {0}?\n\n{1}\n\nBackup is OFF. Game files may be changed or removed during downloading. Earlier partial backups cannot safely undo this direct update. If interrupted, select the same version and start again to finish.\n\nExisting files will be checked and matching chunks reused. Continue?",
            ["DirectTargetCheck"] = "All target files will be checked; missing or different data will be downloaded. The maximum download is a full game copy.",
            ["DirectUpdateLog"] = "Backup is off. Updating the game directly and reusing existing data.",
            ["DirectInterrupted"] = "The direct update did not finish. Select the same target version and start again with backup off to finish it.",
            ["PendingDirectStatus"] = "Unfinished update to {0}. Resume with backup off.",
            ["PendingDirectError"] = "Finish the interrupted update to {0} with backup off before choosing another target.",
            ["DirectExecutableMissing"] = "The target executable is missing after the direct update. Run the same target again to finish.",
            ["DirectExecutableMismatch"] = "The executable does not match the target version. Run the same target again to finish the direct update.",
            ["BackupOptionSaveFailed"] = "Could not save the backup preference. It applies for this session.",
            ["OutputLog"] = "Output Log",
            ["CopyLog"] = "Copy Log",
            ["Browse"] = "Browse",
            ["RestoreBackup"] = "Restore Backup",
            ["OpenFolder"] = "Open Folder",
            ["Download"] = "Download",
            ["Downpatch"] = "Downpatch",
            ["DownloadFolder"] = "Download Folder",
            ["PatchFilesFolder"] = "Patch Files Folder",
            ["RootNotSelected"] = "DOOM Eternal root folder has not been selected.",
            ["DownloadAllFilesStatus"] = "Download All Files mode",
            ["RootSelected"] = "Root selected. Installed version: {0}",
            ["RequiredFieldsMissing"] = "* Required fields missing",
            ["Ready"] = "Ready",
            ["ChooseFolder"] = "Choose folder",
            ["RestoreHint"] = "Restores the backed-up game files from before the downpatch",
            ["SettingsHint"] = "Settings",
            ["SwitchToLightTheme"] = "Switch to light theme",
            ["SwitchToDarkTheme"] = "Switch to dark theme",
            ["ShakeTree"] = "Shake the tree",
            ["CancelAction"] = "Cancel",
            ["CancellingAction"] = "Cancelling…",
            ["InvalidDoomRootFolderShort"] = "Invalid DOOM Eternal root folder.",
            ["RootSelectedButVersionNotDetected"] = "Root selected, but version was not detected.",
            ["OutputFolderDoesNotExist"] = "Output folder does not exist.",
            ["InvalidDoomRootFolder"] = "Selected DOOM Eternal root folder is invalid. It must contain DOOMEternalx64vk.exe.",
            ["SelectedTargetFolderInvalid"] = "Selected target folder is not a valid DOOM Eternal root folder.",
            ["BackupFolderInvalid"] = "Selected backup folder is empty or invalid.",
            ["RestoreBackupFailed"] = "Failed to restore backup: {0}",
            ["VersionsJsonNotFound"] = "data\\versions.json was not found.",
            ["LoadVersionsFailed"] = "Failed to load versions.json: {0}",
            ["SelectedVersionInvalid"] = "Selected version is invalid.",
            ["InvalidManifestData"] = "Selected version has invalid manifest data.",
            ["InstalledVersionNotDetected"] = "Installed DOOM Eternal version was not detected.",
            ["UnableCompareVersions"] = "Unable to compare selected and installed versions.",
            ["TargetMustBeOlder"] = "Selected downpatch version must be older than the installed version.",
            ["GenerateFilelistFailed"] = "Failed to generate filelist: {0}",
            ["PatchFolderSameAsGame"] = "Patch files folder and DOOM Eternal folder cannot be the same folder.",
            ["DoomFolderInsidePatchFolder"] = "DOOM Eternal folder cannot be inside the patch files folder.",
            ["DownloadFolderIsDoomRoot"] = "Use an empty folder, the original folder for this standalone version, or a patch folder already prepared by this release.",
            ["DownloadFolderSameAsRoot"] = "Download folder cannot be the selected DOOM Eternal root folder.",
            ["DepotDownloaderPrepareFailed"] = "Failed to prepare DepotDownloader: {0}",
            ["MissingGameVersion"] = "game version",
            ["MissingSteamLogin"] = "Steam account name",
            ["MissingSteamPassword"] = "Steam password",
            ["MissingDoomRoot"] = "DOOM Eternal root folder",
            ["MissingDownloadFolder"] = "download folder",
            ["MissingPatchFolder"] = "patch files folder",
            ["MissingPrefix"] = "* Missing: {0}",
            ["InvalidFolderNoExe"] = "Selected folder does not contain DOOMEternalx64vk.exe.",
            ["DetectVersionFailed"] = "Unable to detect installed DOOM Eternal version from DOOMEternalx64vk.exe size.",
            ["UnknownVersionRecovery"] = "This installation is not recognized. EXE size: {0} bytes. Latest supported source version: {1}.\n\nSelective downpatching cannot continue with this installation. You can download a complete older version to a separate folder. Your installed game will stay unchanged.\n\nSwitch to Download All Files?",
            ["BackupRestored"] = "Backup restored successfully.",
            ["RestorePreparing"] = "Preparing backup restoration...",
            ["RestoreProgress"] = "Restoring backup: {0}/{1} files",
            ["RestoreCurrentFile"] = "Restoring: {0}",
            ["RestoreCheckingVersion"] = "Files restored; checking the installed version...",
            ["WaitForRestore"] = "Backup restoration is still running. Wait for it to finish before closing the application.",
            ["WaitBeforeClosing"] = "Please wait for preparation or cancellation and restoration to finish, then close the application.",
            ["LegacyBackupWarning"] = "This older backup has no file-integrity or restore-order information. Use it only for the installation immediately after that downpatch. Backups without a manifest may also leave added files behind.",
            ["DepotFailed"] = "DepotDownloader failed. Exit code: {0}",
            ["OutputFolderEmptyAfterDownload"] = "DepotDownloader finished, but output folder is empty.",
            ["DownloadedExecutableMissing"] = "The selected game executable was not downloaded. The installation was not changed.",
            ["DownloadedExecutableMismatch"] = "The downloaded executable does not match the selected version. The installation was not changed.",
            ["SourceVersionChanged"] = "The installed version changed during the download. The patch was not applied. Select the game folder again before retrying.",
            ["DepotDownloaderMissing"] = "DepotDownloader.exe is missing. Restart EternalDownpatcher to install it before opening the main window.",
            ["DepotSetupTitle"] = "Preparing DepotDownloader",
            ["DepotDownloading"] = "Downloading DepotDownloader from GitHub...",
            ["DepotInstalling"] = "Installing DepotDownloader...",
            ["DepotCancelling"] = "Cancelling. Please wait...",
            ["DepotCheckingUpdates"] = "Checking DepotDownloader updates on GitHub...",
            ["DepotUpdateCheckFailed"] = "Could not check DepotDownloader updates: {0}. Keeping the installed version.",
            ["DepotAlreadyUpdated"] = "DepotDownloader is up to date.",
            ["DepotCheckTimeout"] = "the check timed out",
            ["DepotUpdateTitle"] = "DepotDownloader update available",
            ["DepotUpdateDetails"] = "Installed: {0}\nAvailable: {1}\nPublished: {2}",
            ["DepotUnknownVersion"] = "Unknown",
            ["DepotUpdateNoNotes"] = "Release notes are unavailable here. Open the GitHub release for full details.",
            ["DepotUpdateRelease"] = "View release on GitHub",
            ["DepotUpdateAction"] = "OK downloads and installs this update. If you ignore it, you will be reminded at the next launch.",
            ["DepotUpdateIgnore"] = "Ignore",
            ["DepotUpdateSuccess"] = "DepotDownloader was updated successfully.",
            ["WelcomeLog"] = "Welcome to EternalDownpatcher.",
            ["SelectVersionLog"] = "Select a version manually.",
            ["SelectRootFolderLog"] = "Select DOOM Eternal root folder.",
            ["WorkingFolderLog"] = "Working folder: {0}",
            ["DefaultPatchFolderLog"] = "Default patch files folder: {0}",
            ["LoadedVersionsLog"] = "Loaded versions: {0}",
            ["VersionsSourceLog"] = "Versions source: {0}",
            ["CheckingVersionData"] = "Checking game versions on GitHub...",
            ["VersionDataReady"] = "Game versions and filelists are up to date.",
            ["VersionDataOlder"] = "The cached or downloaded catalog is older than the bundled catalog. Keeping the current version list.",
            ["AmbiguousBuild"] = "Several Steam builds share this EXE. The launcher and install metadata do not identify one build. Use Download All Files for a separate copy.",
            ["CompleteTargetDownloadWarning"] = "This source build requires every file of the target version. The download may be as large as a complete game copy.",
            ["VersionDataCancelled"] = "Cancelled or timed out.",
            ["VersionDataFallback"] = "Could not update game data; keeping the local data. {0}",
            ["VersionLog"] = "EternalDownpatcher version: {0}",
            ["DownloadFolderDoesNotExistCreate"] = "Download folder does not exist.\n\nCreate it now?",
            ["PatchFolderDoesNotExistCreate"] = "Patch files folder does not exist.\n\nCreate it now?",
            ["CreateDownloadFolder"] = "Create download folder",
            ["CreatePatchFolder"] = "Create patch files folder"
        };
        Dictionary<string, string> ru = new()
        {
            ["RememberGameFolder"] = "Запоминать папку игры",
            ["AppUpdateTitle"] = "Обновление EternalDownpatcher",
            ["AppUpdateAvailable"] = "Доступна версия {0}",
            ["AppUpdateChanges"] = "Что нового",
            ["AppUpdateNoNotes"] = "У этой версии нет описания изменений.",
            ["AppUpdateInstalled"] = "Установленная версия: {0}",
            ["AppUpdateNow"] = "Обновить сейчас",
            ["AppUpdateCheckHint"] = "Проверить и установить обновление EternalDownpatcher",
            ["AppUpdateInstallHint"] = "Установить EternalDownpatcher {0}",
            ["AppUpdateChecking"] = "Проверяем обновления EternalDownpatcher…",
            ["AppUpdateCurrent"] = "Доступных обновлений EternalDownpatcher нет.",
            ["AppUpdateLater"] = "Позже",
            ["AppUpdateDownload"] = "Скачивание EternalDownpatcher…",
            ["AppUpdateVerify"] = "Проверка новой версии…",
            ["AppUpdateFailed"] = "Не удалось обновить EternalDownpatcher: {0}",
            ["AppUpdateCheckFailed"] = "Не удалось проверить обновления EternalDownpatcher: {0}",
            ["AppUpdateRateLimited"] = "GitHub временно ограничил проверку обновлений. Повторим после {0:G} по местному времени.",
            ["AppUpdateRateLimitedAgain"] = "GitHub всё ещё ограничивает проверку обновлений. Откройте программу после {0:G} по местному времени, чтобы проверить снова.",
            ["AppUpdateRestart"] = "После установки программа перезапустится.",
            ["SelectGameFolder"] = "Выбрать папку DOOM Eternal",
            ["GameVersion"] = "Версия игры *",
            ["SteamUsername"] = "Логин Steam *",
            ["SteamPassword"] = "Пароль Steam *",
            ["SettingsSaveFailed"] = "Не удалось сохранить настройки приложения.",
            ["SteamGuardPrompt"] = "Введите код Steam Guard из письма или приложения-аутентификатора. Код не будет сохранён.",
            ["SteamGuardConfirm"] = "Продолжить",
            ["SteamGuardCancel"] = "Отмена",
            ["DownloadAllFiles"] = "Скачать все файлы",
            ["PatchExistingMode"] = "Даунпатч игры",
            ["ValidateFiles"] = "Проверять файлы",
            ["CreateBackup"] = "Создавать резервную копию",
            ["ManifestPlanning"] = "Подготовка списка файлов для загрузки...",
            ["VerifyingDownload"] = "Проверка скачанных файлов по целевым манифестам...",
            ["VerifyDownloadFile"] = "Проверка файла {0}/{1}: {2}",
            ["ManifestSourceFallback"] = "Не удалось сравнить исходную версию: {0}. Будет проверен полный набор файлов выбранной версии.",
            ["ManifestTargetFallback"] = "Не удалось подготовить сравнение манифестов: {0}. Используется полный набор файлов выбранной версии.",
            ["ManifestSelectionLog"] = "Выбрано {0} из {1} файлов: {2:F2} ГБ вместо {3:F2} ГБ данных выбранной версии.",
            ["ManifestPreparationNotice"] = "Совпадающие файлы сохраняются. Если сравнить исходную версию не удастся, используется полный набор файлов выбранной версии.",
            ["BackupPatchConfirmation"] = "Будут загружены нужные файлы, сохранены заменяемые оригиналы и применена выбранная версия. Продолжить?",
            ["VerifiedRollbackFiles"] = "Проверенный даунпатч: загрузить и применить {0} изменённых файлов; совпадающие файлы сохраняются.",
            ["ReuseVerifiedDownload"] = "Папка загрузки сохраняется. Нужные файлы будут проверены и использованы повторно; остальные файлы не будут применены.",
            ["DirectReuseHint"] = "Без бэкапа: проверка и обновление в папке игры.",
            ["DirectGameFolder"] = "Папка игры (обновление напрямую)",
            ["NoBackupConfirmation"] = "Обновить эту установленную игру до версии {0} напрямую?\n\n{1}\n\nБэкап ВЫКЛЮЧЕН. Файлы игры могут меняться и удаляться уже во время загрузки. Ранее созданные частичные бэкапы не позволяют безопасно отменить такое обновление. При прерывании выберите ту же версию и запустите снова для завершения.\n\nИмеющиеся файлы будут проверены, совпадающие части использованы повторно. Продолжить?",
            ["DirectTargetCheck"] = "Будут проверены все файлы целевой версии и скачаны недостающие или отличающиеся данные. Максимальный объём — полная копия игры.",
            ["DirectUpdateLog"] = "Бэкап отключён. Обновление идёт прямо в папке игры с повторным использованием имеющихся данных.",
            ["DirectInterrupted"] = "Обновление напрямую не завершено. Выберите ту же версию и запустите снова с отключённым бэкапом для завершения.",
            ["PendingDirectStatus"] = "Прервано обновление до {0}. Продолжите без бэкапа.",
            ["PendingDirectError"] = "Сначала завершите прерванное обновление до {0} с отключённым бэкапом.",
            ["DirectExecutableMissing"] = "После обновления отсутствует EXE целевой версии. Запустите ту же версию снова для завершения.",
            ["DirectExecutableMismatch"] = "EXE не соответствует целевой версии. Запустите ту же версию снова для завершения обновления.",
            ["BackupOptionSaveFailed"] = "Не удалось сохранить выбор бэкапа. Он действует в текущем сеансе.",
            ["OutputLog"] = "Лог",
            ["CopyLog"] = "Копировать лог",
            ["Browse"] = "Обзор",
            ["RestoreBackup"] = "Восстановить бэкап",
            ["OpenFolder"] = "Открыть папку",
            ["Download"] = "Скачать",
            ["Downpatch"] = "Даунпатч",
            ["DownloadFolder"] = "Папка загрузки",
            ["PatchFilesFolder"] = "Папка патч-файлов",
            ["RootNotSelected"] = "Папка DOOM Eternal не выбрана.",
            ["DownloadAllFilesStatus"] = "Режим Download All Files: папка DOOM Eternal не нужна.",
            ["RootSelected"] = "Папка выбрана. Установленная версия: {0}",
            ["RequiredFieldsMissing"] = "* Не заполнены обязательные поля",
            ["Ready"] = "Готово",
            ["ChooseFolder"] = "Выбрать папку",
            ["RestoreHint"] = "Восстановить файлы игры из резервной копии, созданной перед даунпатчем",
            ["SettingsHint"] = "Настройки",
            ["SwitchToLightTheme"] = "Переключить на светлую тему",
            ["SwitchToDarkTheme"] = "Переключить на тёмную тему",
            ["ShakeTree"] = "Потрясти ёлочку",
            ["CancelAction"] = "Отмена",
            ["CancellingAction"] = "Отменяется…",
            ["InvalidDoomRootFolderShort"] = "Неверная папка DOOM Eternal.",
            ["RootSelectedButVersionNotDetected"] = "Папка выбрана, но версия не была определена.",
            ["OutputFolderDoesNotExist"] = "Папка вывода не существует.",
            ["InvalidDoomRootFolder"] = "Выбранная папка DOOM Eternal неверная. В ней должен быть DOOMEternalx64vk.exe.",
            ["SelectedTargetFolderInvalid"] = "Выбранная целевая папка не является корректной папкой DOOM Eternal.",
            ["BackupFolderInvalid"] = "Выбранная папка бэкапа пустая или неверная.",
            ["RestoreBackupFailed"] = "Не удалось восстановить бэкап: {0}",
            ["VersionsJsonNotFound"] = "Файл data\\versions.json не найден.",
            ["LoadVersionsFailed"] = "Не удалось загрузить versions.json: {0}",
            ["SelectedVersionInvalid"] = "Выбранная версия неверная.",
            ["InvalidManifestData"] = "У выбранной версии неверные manifest-данные.",
            ["InstalledVersionNotDetected"] = "Установленная версия DOOM Eternal не была определена.",
            ["UnableCompareVersions"] = "Не удалось сравнить выбранную и установленную версии.",
            ["TargetMustBeOlder"] = "Выбранная версия для даунпатча должна быть старее установленной версии.",
            ["GenerateFilelistFailed"] = "Не удалось создать filelist: {0}",
            ["PatchFolderSameAsGame"] = "Папка патч-файлов и папка DOOM Eternal не могут быть одной и той же папкой.",
            ["DoomFolderInsidePatchFolder"] = "Папка DOOM Eternal не может находиться внутри папки патч-файлов.",
            ["DownloadFolderIsDoomRoot"] = "Выберите пустую папку, прежнюю папку полной загрузки этой версии или папку патчей, уже подготовленную этим выпуском.",
            ["DownloadFolderSameAsRoot"] = "Папка загрузки не может совпадать с выбранной папкой DOOM Eternal.",
            ["DepotDownloaderPrepareFailed"] = "Не удалось подготовить DepotDownloader: {0}",
            ["MissingGameVersion"] = "версия игры",
            ["MissingSteamLogin"] = "логин Steam",
            ["MissingSteamPassword"] = "пароль Steam",
            ["MissingDoomRoot"] = "папка DOOM Eternal",
            ["MissingDownloadFolder"] = "папка загрузки",
            ["MissingPatchFolder"] = "папка патч-файлов",
            ["MissingPrefix"] = "* Не заполнено: {0}",
            ["InvalidFolderNoExe"] = "В выбранной папке нет DOOMEternalx64vk.exe.",
            ["DetectVersionFailed"] = "Не удалось определить установленную версию DOOM Eternal по размеру DOOMEternalx64vk.exe.",
            ["UnknownVersionRecovery"] = "Установленная версия не распознана. Размер EXE: {0} байт. Последняя поддерживаемая исходная версия: {1}.\n\nВыборочный даунпатч этой установки недоступен. Можно скачать полную старую версию в отдельную папку. Установленная игра останется без изменений.\n\nПереключиться в режим «Скачать все файлы»?",
            ["BackupRestored"] = "Бэкап успешно восстановлен.",
            ["RestorePreparing"] = "Подготовка восстановления бэкапа...",
            ["RestoreProgress"] = "Восстановление бэкапа: {0}/{1} файлов",
            ["RestoreCurrentFile"] = "Восстанавливается: {0}",
            ["RestoreCheckingVersion"] = "Файлы восстановлены, проверяется версия игры...",
            ["WaitForRestore"] = "Восстановление бэкапа ещё идёт. Дождитесь его завершения перед закрытием программы.",
            ["WaitBeforeClosing"] = "Дождитесь завершения подготовки или отмены и восстановления файлов, затем закройте приложение.",
            ["LegacyBackupWarning"] = "В этом старом бэкапе нет данных для проверки целостности и порядка восстановления. Используйте его только для установки сразу после соответствующего даунпатча. Бэкапы без манифеста также могут оставлять добавленные файлы.",
            ["DepotFailed"] = "DepotDownloader завершился с ошибкой. Код выхода: {0}",
            ["OutputFolderEmptyAfterDownload"] = "DepotDownloader завершился, но папка вывода пустая.",
            ["DownloadedExecutableMissing"] = "Исполняемый файл выбранной версии не был скачан. Установленная игра не изменена.",
            ["DownloadedExecutableMismatch"] = "Скачанный EXE не соответствует выбранной версии. Установленная игра не изменена.",
            ["SourceVersionChanged"] = "Установленная версия изменилась во время загрузки. Патч не применён. Перед повтором заново выберите папку игры.",
            ["DownloadFolderDoesNotExistCreate"] = "Папка загрузки не существует.\n\nСоздать её сейчас?",
            ["PatchFolderDoesNotExistCreate"] = "Папка патч-файлов не существует.\n\nСоздать её сейчас?",
            ["CreateDownloadFolder"] = "Создать папку загрузки",
            ["CreatePatchFolder"] = "Создать папку патч-файлов",
            ["DepotDownloaderMissing"] = "DepotDownloader.exe отсутствует. Перезапустите EternalDownpatcher: загрузчик будет установлен до открытия главного окна.",
            ["DepotSetupTitle"] = "Подготовка DepotDownloader",
            ["DepotDownloading"] = "Скачивание DepotDownloader с GitHub...",
            ["DepotInstalling"] = "Установка DepotDownloader...",
            ["DepotCancelling"] = "Отмена. Подождите...",
            ["DepotCheckingUpdates"] = "Проверка обновлений DepotDownloader на GitHub...",
            ["DepotUpdateCheckFailed"] = "Не удалось проверить обновления DepotDownloader: {0}. Используется установленная версия.",
            ["DepotAlreadyUpdated"] = "DepotDownloader обновлён до актуальной версии.",
            ["DepotCheckTimeout"] = "время ожидания истекло",
            ["DepotUpdateTitle"] = "Доступно обновление DepotDownloader",
            ["DepotUpdateDetails"] = "Установлено: {0}\nДоступно: {1}\nДата выпуска: {2}",
            ["DepotUnknownVersion"] = "Неизвестно",
            ["DepotUpdateNoNotes"] = "Не удалось получить описание изменений. Полная информация доступна на странице релиза GitHub.",
            ["DepotUpdateRelease"] = "Открыть релиз на GitHub",
            ["DepotUpdateAction"] = "OK скачает и установит обновление. При отказе напоминание появится при следующем запуске.",
            ["DepotUpdateIgnore"] = "Пропустить",
            ["DepotUpdateSuccess"] = "DepotDownloader успешно обновлён.",
            ["WelcomeLog"] = "Добро пожаловать в EternalDownpatcher.",
            ["SelectVersionLog"] = "Выберите версию вручную.",
            ["SelectRootFolderLog"] = "Выберите папку DOOM Eternal.",
            ["WorkingFolderLog"] = "Рабочая папка: {0}",
            ["DefaultPatchFolderLog"] = "Папка патч-файлов по умолчанию: {0}",
            ["LoadedVersionsLog"] = "Загружено версий: {0}",
            ["VersionsSourceLog"] = "Источник версий: {0}",
            ["CheckingVersionData"] = "Фоновая проверка версий игры на GitHub...",
            ["VersionDataReady"] = "Версии игры и списки файлов актуальны.",
            ["VersionDataOlder"] = "В кэше или на GitHub найден более старый каталог. Используется текущий список версий.",
            ["AmbiguousBuild"] = "Несколько сборок Steam используют этот EXE. По лаунчеру и данным установки нельзя однозначно определить сборку. Для отдельной копии выберите Download All Files.",
            ["CompleteTargetDownloadWarning"] = "Для даунпатча с этой сборки нужны все файлы целевой версии. Объём загрузки может соответствовать полной копии игры.",
            ["VersionDataCancelled"] = "Отмена или истекло время ожидания.",
            ["VersionDataFallback"] = "Не удалось обновить данные игры; остаются локальные данные. {0}",
            ["VersionLog"] = "Версия EternalDownpatcher: {0}"
        };
        Dictionary<string, string> es = new()
        {
            ["RememberGameFolder"] = "Recordar la carpeta del juego",
            ["AppUpdateTitle"] = "Actualización de EternalDownpatcher",
            ["AppUpdateAvailable"] = "Versión {0} disponible",
            ["AppUpdateChanges"] = "Novedades",
            ["AppUpdateNoNotes"] = "No se publicaron notas para esta versión.",
            ["AppUpdateInstalled"] = "Versión instalada: {0}",
            ["AppUpdateNow"] = "Actualizar ahora",
            ["AppUpdateCheckHint"] = "Buscar e instalar una actualización de EternalDownpatcher",
            ["AppUpdateInstallHint"] = "Instalar EternalDownpatcher {0}",
            ["AppUpdateChecking"] = "Buscando una actualización de EternalDownpatcher…",
            ["AppUpdateCurrent"] = "No hay actualizaciones disponibles para EternalDownpatcher.",
            ["AppUpdateLater"] = "Más tarde",
            ["AppUpdateDownload"] = "Descargando EternalDownpatcher…",
            ["AppUpdateVerify"] = "Verificando la nueva versión…",
            ["AppUpdateFailed"] = "No se pudo actualizar EternalDownpatcher: {0}",
            ["AppUpdateCheckFailed"] = "No se pudieron comprobar las actualizaciones de EternalDownpatcher: {0}",
            ["AppUpdateRateLimited"] = "GitHub ha limitado temporalmente la comprobación de actualizaciones. Se reintentará después de {0:G} (hora local).",
            ["AppUpdateRateLimitedAgain"] = "GitHub sigue limitando la comprobación. Vuelve a abrir la aplicación después de {0:G} (hora local).",
            ["AppUpdateRestart"] = "La aplicación se reiniciará después de instalar la actualización.",
            ["SelectGameFolder"] = "Seleccionar carpeta de DOOM Eternal",
            ["GameVersion"] = "Versión del juego *",
            ["SteamUsername"] = "Nombre de cuenta Steam *",
            ["SteamPassword"] = "Contraseña de Steam *",
            ["SettingsSaveFailed"] = "No se pudo guardar la configuración de la aplicación.",
            ["SteamGuardPrompt"] = "Introduzca el código de Steam Guard del correo o de la aplicación de autenticación. El código no se guardará.",
            ["SteamGuardConfirm"] = "Continuar",
            ["SteamGuardCancel"] = "Cancelar",
            ["DownloadAllFiles"] = "Descargar todo",
            ["PatchExistingMode"] = "Aplicar parche",
            ["ValidateFiles"] = "Validar archivos",
            ["CreateBackup"] = "Crear copia de seguridad",
            ["ManifestPlanning"] = "Preparando la lista de archivos...",
            ["VerifyingDownload"] = "Verificando los archivos con los manifiestos de destino...",
            ["VerifyDownloadFile"] = "Verificando archivo {0}/{1}: {2}",
            ["ManifestSourceFallback"] = "No se pudo comparar la versión de origen: {0}. Se comprobarán todos los archivos de destino.",
            ["ManifestTargetFallback"] = "No se pudo preparar la comparación: {0}. Se usarán todos los archivos de destino.",
            ["ManifestSelectionLog"] = "Seleccionados {0} de {1} archivos: {2:F2} GB en lugar de {3:F2} GB de datos de destino.",
            ["ManifestPreparationNotice"] = "Se conservan los archivos idénticos. Si no se puede comparar el origen, se usa el conjunto completo de destino.",
            ["BackupPatchConfirmation"] = "Se descargarán los archivos necesarios, se guardarán los originales reemplazados y se aplicará la versión elegida. ¿Continuar?",
            ["VerifiedRollbackFiles"] = "Reversión verificada: descargar y aplicar {0} archivos modificados; se conservan los idénticos.",
            ["ReuseVerifiedDownload"] = "Se conserva la carpeta de descarga. Los archivos seleccionados se verificarán y reutilizarán; los demás no se aplicarán.",
            ["DirectReuseHint"] = "Sin copia: comprobar y actualizar el juego directamente.",
            ["DirectGameFolder"] = "Carpeta del juego (actualización directa)",
            ["NoBackupConfirmation"] = "¿Actualizar esta instalación directamente a la versión {0}?\n\n{1}\n\nLa copia de seguridad está DESACTIVADA. Los archivos pueden cambiar o eliminarse durante la descarga. Las copias parciales anteriores no permiten deshacer esta actualización de forma segura. Si se interrumpe, elige la misma versión y vuelve a iniciar para terminar.\n\nSe comprobarán los archivos existentes y se reutilizarán las partes coincidentes. ¿Continuar?",
            ["DirectTargetCheck"] = "Se comprobarán todos los archivos de destino y se descargarán los datos que falten o difieran. El máximo es una copia completa del juego.",
            ["DirectUpdateLog"] = "Sin copia de seguridad. Actualizando el juego directamente y reutilizando datos existentes.",
            ["DirectInterrupted"] = "La actualización directa no terminó. Elige la misma versión y vuelve a iniciar sin copia para terminar.",
            ["PendingDirectStatus"] = "Actualización a {0} incompleta. Continúa sin copia.",
            ["PendingDirectError"] = "Termina la actualización interrumpida a {0} sin copia antes de elegir otro destino.",
            ["DirectExecutableMissing"] = "Falta el ejecutable de destino. Vuelve a iniciar la misma versión para terminar.",
            ["DirectExecutableMismatch"] = "El ejecutable no coincide con el destino. Vuelve a iniciar la misma versión para terminar la actualización.",
            ["BackupOptionSaveFailed"] = "No se pudo guardar la opción de copia. Se aplica durante esta sesión.",
            ["OutputLog"] = "Registro",
            ["CopyLog"] = "Copiar registro",
            ["Browse"] = "Examinar",
            ["RestoreBackup"] = "Restaurar copia",
            ["OpenFolder"] = "Abrir carpeta",
            ["Download"] = "Descargar",
            ["Downpatch"] = "Aplicar downgrade",
            ["DownloadFolder"] = "Carpeta de descarga",
            ["PatchFilesFolder"] = "Carpeta de archivos",
            ["RootNotSelected"] = "No se ha seleccionado la carpeta raíz de DOOM Eternal.",
            ["DownloadAllFilesStatus"] = "Modo Download All Files: no se necesita la carpeta raíz de DOOM Eternal.",
            ["RootSelected"] = "Carpeta seleccionada. Versión instalada: {0}",
            ["RequiredFieldsMissing"] = "* Faltan campos obligatorios",
            ["Ready"] = "Listo",
            ["ChooseFolder"] = "Elegir carpeta",
            ["RestoreHint"] = "Restaura los archivos del juego guardados antes de la reversión",
            ["SettingsHint"] = "Ajustes",
            ["SwitchToLightTheme"] = "Cambiar al tema claro",
            ["SwitchToDarkTheme"] = "Cambiar al tema oscuro",
            ["ShakeTree"] = "Agitar el árbol",
            ["CancelAction"] = "Cancelar",
            ["CancellingAction"] = "Cancelando…",
            ["InvalidDoomRootFolderShort"] = "Carpeta de DOOM Eternal no válida.",
            ["RootSelectedButVersionNotDetected"] = "Carpeta seleccionada, pero no se detectó la versión.",
            ["OutputFolderDoesNotExist"] = "La carpeta de salida no existe.",
            ["InvalidDoomRootFolder"] = "La carpeta seleccionada de DOOM Eternal no es válida. Debe contener DOOMEternalx64vk.exe.",
            ["SelectedTargetFolderInvalid"] = "La carpeta de destino seleccionada no es una carpeta válida de DOOM Eternal.",
            ["BackupFolderInvalid"] = "La carpeta de copia de seguridad seleccionada está vacía o no es válida.",
            ["RestoreBackupFailed"] = "No se pudo restaurar la copia de seguridad: {0}",
            ["VersionsJsonNotFound"] = "No se encontró data\\versions.json.",
            ["LoadVersionsFailed"] = "No se pudo cargar versions.json: {0}",
            ["SelectedVersionInvalid"] = "La versión seleccionada no es válida.",
            ["InvalidManifestData"] = "La versión seleccionada tiene datos de manifest no válidos.",
            ["InstalledVersionNotDetected"] = "No se detectó la versión instalada de DOOM Eternal.",
            ["UnableCompareVersions"] = "No se pudo comparar la versión seleccionada con la versión instalada.",
            ["TargetMustBeOlder"] = "La versión seleccionada para el downpatch debe ser más antigua que la versión instalada.",
            ["GenerateFilelistFailed"] = "No se pudo generar el filelist: {0}",
            ["PatchFolderSameAsGame"] = "La carpeta de archivos del parche y la carpeta de DOOM Eternal no pueden ser la misma.",
            ["DoomFolderInsidePatchFolder"] = "La carpeta de DOOM Eternal no puede estar dentro de la carpeta de archivos del parche.",
            ["DownloadFolderIsDoomRoot"] = "Elige una carpeta vacía, la carpeta original de esta descarga completa o una carpeta de parches ya preparada por esta versión.",
            ["DownloadFolderSameAsRoot"] = "La carpeta de descarga no puede ser la carpeta seleccionada de DOOM Eternal.",
            ["DepotDownloaderPrepareFailed"] = "No se pudo preparar DepotDownloader: {0}",
            ["MissingGameVersion"] = "versión del juego",
            ["MissingSteamLogin"] = "nombre de la cuenta de Steam",
            ["MissingSteamPassword"] = "contraseña de Steam",
            ["MissingDoomRoot"] = "carpeta de DOOM Eternal",
            ["MissingDownloadFolder"] = "carpeta de descarga",
            ["MissingPatchFolder"] = "carpeta de archivos del parche",
            ["MissingPrefix"] = "* Faltan: {0}",
            ["InvalidFolderNoExe"] = "La carpeta seleccionada no contiene DOOMEternalx64vk.exe.",
            ["DetectVersionFailed"] = "No se pudo detectar la versión instalada de DOOM Eternal por el tamaño de DOOMEternalx64vk.exe.",
            ["UnknownVersionRecovery"] = "No se reconoce esta instalación. Tamaño del EXE: {0} bytes. Última versión de origen compatible: {1}.\n\nNo se puede aplicar un parche selectivo. Puede descargar una versión antigua completa en otra carpeta. La instalación actual no cambiará.\n\n¿Activar Descargar todos los archivos?",
            ["BackupRestored"] = "Copia de seguridad restaurada correctamente.",
            ["RestorePreparing"] = "Preparando la restauración...",
            ["RestoreProgress"] = "Restaurando copia: {0}/{1} archivos",
            ["RestoreCurrentFile"] = "Restaurando: {0}",
            ["RestoreCheckingVersion"] = "Archivos restaurados; comprobando la versión...",
            ["WaitForRestore"] = "La restauración sigue en curso. Espere a que termine antes de cerrar la aplicación.",
            ["WaitBeforeClosing"] = "Espere a que termine la preparación o la cancelación y restauración antes de cerrar la aplicación.",
            ["LegacyBackupWarning"] = "Esta copia antigua no permite verificar la integridad ni el orden de restauración. Úsala solo sobre la instalación inmediatamente posterior a ese cambio de versión. Las copias sin manifiesto también pueden dejar archivos añadidos.",
            ["DepotFailed"] = "DepotDownloader falló. Código de salida: {0}",
            ["OutputFolderEmptyAfterDownload"] = "DepotDownloader terminó, pero la carpeta de salida está vacía.",
            ["DownloadedExecutableMissing"] = "No se descargó el ejecutable seleccionado. La instalación no cambió.",
            ["DownloadedExecutableMismatch"] = "El ejecutable descargado no coincide con la versión seleccionada. La instalación no cambió.",
            ["SourceVersionChanged"] = "La versión instalada cambió durante la descarga. No se aplicó el parche. Seleccione de nuevo la carpeta del juego antes de reintentar.",
            ["DownloadFolderDoesNotExistCreate"] = "La carpeta de descarga no existe.\n\n¿Crearla ahora?",
            ["PatchFolderDoesNotExistCreate"] = "La carpeta de archivos del parche no existe.\n\n¿Crearla ahora?",
            ["CreateDownloadFolder"] = "Crear carpeta de descarga",
            ["CreatePatchFolder"] = "Crear carpeta de archivos del parche",
            ["DepotDownloaderMissing"] = "Falta DepotDownloader.exe. Reinicia EternalDownpatcher para instalarlo antes de abrir la ventana principal.",
            ["DepotSetupTitle"] = "Preparando DepotDownloader",
            ["DepotDownloading"] = "Descargando DepotDownloader de GitHub...",
            ["DepotInstalling"] = "Instalando DepotDownloader...",
            ["DepotCancelling"] = "Cancelando. Espera...",
            ["DepotCheckingUpdates"] = "Buscando actualizaciones de DepotDownloader en GitHub...",
            ["DepotUpdateCheckFailed"] = "No se pudieron buscar actualizaciones de DepotDownloader: {0}. Se mantiene la versión instalada.",
            ["DepotAlreadyUpdated"] = "DepotDownloader está actualizado.",
            ["DepotCheckTimeout"] = "se agotó el tiempo de espera",
            ["DepotUpdateTitle"] = "Actualización de DepotDownloader disponible",
            ["DepotUpdateDetails"] = "Instalada: {0}\nDisponible: {1}\nPublicación: {2}",
            ["DepotUnknownVersion"] = "Desconocida",
            ["DepotUpdateNoNotes"] = "Las notas no están disponibles aquí. Abre la versión en GitHub para ver todos los detalles.",
            ["DepotUpdateRelease"] = "Ver versión en GitHub",
            ["DepotUpdateAction"] = "OK descarga e instala la actualización. Si la omites, se recordará en el próximo inicio.",
            ["DepotUpdateIgnore"] = "Omitir",
            ["DepotUpdateSuccess"] = "DepotDownloader se actualizó correctamente.",
            ["WelcomeLog"] = "Bienvenido a EternalDownpatcher.",
            ["SelectVersionLog"] = "Selecciona una versión manualmente.",
            ["SelectRootFolderLog"] = "Selecciona la carpeta de DOOM Eternal.",
            ["WorkingFolderLog"] = "Carpeta de trabajo: {0}",
            ["DefaultPatchFolderLog"] = "Carpeta predeterminada de archivos del parche: {0}",
            ["LoadedVersionsLog"] = "Versiones cargadas: {0}",
            ["VersionsSourceLog"] = "Fuente de versiones: {0}",
            ["CheckingVersionData"] = "Comprobando versiones del juego en GitHub en segundo plano...",
            ["VersionDataReady"] = "Las versiones del juego y las listas de archivos están actualizadas.",
            ["VersionDataOlder"] = "El catálogo en caché o descargado es anterior al incluido. Se mantiene la lista actual.",
            ["AmbiguousBuild"] = "Varias compilaciones de Steam comparten este EXE. El lanzador y los metadatos no identifican una compilación. Usa Download All Files para una copia separada.",
            ["CompleteTargetDownloadWarning"] = "Esta compilación requiere todos los archivos de la versión de destino. La descarga puede ocupar tanto como el juego completo.",
            ["VersionDataCancelled"] = "Cancelado o se agotó el tiempo de espera.",
            ["VersionDataFallback"] = "No se pudieron actualizar los datos del juego; se conservan los datos locales. {0}",
            ["VersionLog"] = "Versión de EternalDownpatcher: {0}"
        };
        Dictionary<string, string> selected = language.ToLowerInvariant() switch
        {
            "ru" => ru,
            "es" => es,
            _ => en
        };
        if (selected.TryGetValue(key, out string? value))
        {
            return value;
        }

        if (en.TryGetValue(key, out string? fallbackValue))
        {
            return fallbackValue;
        }

        return key;
    }

    #endregion
}
