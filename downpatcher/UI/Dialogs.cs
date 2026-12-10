using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace EternalDownpatcher.WinForms;

public sealed class SettingsForm : Form
{
    #region Window

    private sealed class ContentPanel : Panel
    {
        internal ContentPanel() => DoubleBuffered = true;
    }

    private readonly Panel _contentPanel = new ContentPanel();
    private readonly TableLayoutPanel _rows = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, ColumnCount = 1 };
    private readonly MainForm? _seasonOwner;
    private readonly CheckBox _rememberAccountCheckBox = new();
    private readonly ActionButton _languageTabButton = new();
    private readonly ActionButton _downpatchTabButton = new();
    private readonly ActionButton _infoTabButton = new();
    private readonly ComboBox _languageComboBox = new();
    private readonly CheckBox _createBackupCheckBox = new();
    private readonly CheckBox _rememberGameFolder = new();
    private readonly CheckBox _festiveSnow = new() { Name = "festiveSnow" };
    internal bool ShowSeasonalSnow => _festiveSnow.Checked;
    public bool RememberGameFolder => _rememberGameFolder.Checked;
    private readonly ActionButton _okButton = new();
    private readonly ActionButton _cancelButton = new();

    private readonly bool _darkMode;
    private readonly Font _headingFont;
    private string _currentPage = "downpatch";

    private Color _back;
    private Color _panel;
    private Color _input;
    private Color _text;
    private Color _link;

    public string SelectedLanguage { get; private set; }
    public bool CreateBackup { get; private set; }

    public bool RememberSteamAccount => _rememberAccountCheckBox.Checked;

    public SettingsForm(UserSettings settings) : this(settings, null) { }

    internal SettingsForm(UserSettings settings, MainForm? seasonOwner)
    {
        _seasonOwner = seasonOwner;
        _darkMode = settings.DarkMode;
        _festiveSnow.Checked = settings.ShowSeasonalSnow;
        _rememberAccountCheckBox.Checked = settings.RememberSteamAccount;
        _rememberAccountCheckBox.Click += (_, _) =>
        {
            if (RememberSteamAccount)
                MessageBox.Show(this, T("RememberAccountOnWarning"), T("RememberAccountWarningTitle"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
        CreateBackup = settings.CreateBackup;
        _rememberGameFolder.Checked = settings.RememberGameFolder;
        SelectedLanguage = string.IsNullOrWhiteSpace(settings.Language)
            ? "en"
            : settings.Language;

        StartPosition = FormStartPosition.CenterParent;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(400, 266);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9F);
        _headingFont = new Font(Font, FontStyle.Bold);

        SetColors();
        InitializeSocialIcons();
        BuildInterface();
        ApplyLanguage();
        ShowDownpatchPage();

        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        _seasonOwner?.AttachSettingsSnow(this);
        if (_seasonOwner != null) _seasonOwner.SeasonChanged += UpdateSnowOption;
    }

    private void SetColors()
    {
        var palette = MainForm.GetThemePalette(_darkMode);
        _back = palette.FormBack;
        _panel = _darkMode ? Color.FromArgb(30, 34, 41) : Color.FromArgb(214, 219, 222);
        _input = palette.InputBack;
        _text = palette.TextColor;
        _link = _darkMode ? Color.FromArgb(77, 163, 255) : palette.AccentColor;
        _createBackupCheckBox.FlatAppearance.CheckedBackColor = palette.AccentColor;
        _rememberGameFolder.FlatAppearance.CheckedBackColor = palette.AccentColor;
        _rememberAccountCheckBox.FlatAppearance.CheckedBackColor = palette.AccentColor;
        _festiveSnow.FlatAppearance.CheckedBackColor = palette.AccentColor;
    }

    private void BuildInterface()
    {
        BackColor = _back;
        ForeColor = _text;

        FlowLayoutPanel topPanel = new()
        {
            Dock = DockStyle.Top,
            Height = 35,
            BackColor = _back,
            WrapContents = false,
            Padding = new Padding(10, 5, 10, 0)
        };

        _languageTabButton.Click += (_, _) => ShowLanguagePage();
        _downpatchTabButton.Click += (_, _) => ShowDownpatchPage();
        _infoTabButton.Click += (_, _) => ShowInfoPage();

        foreach (var tab in new[] { _downpatchTabButton, _languageTabButton, _infoTabButton })
        {
            tab.AutoSize = true;
            tab.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tab.MinimumSize = new Size(0, 25);
            tab.Margin = new Padding(0, 0, 3, 0);
            tab.Padding = new Padding(7, 0, 7, 0);
            StyleButton(tab, false);
            topPanel.Controls.Add(tab);
        }

        foreach (var option in new[] { _createBackupCheckBox, _rememberGameFolder, _rememberAccountCheckBox, _festiveSnow })
        {
            option.BackColor = _panel;
            option.ForeColor = _text;
            option.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            option.FlatStyle = FlatStyle.Flat;
            option.Cursor = Cursors.Hand;
            option.Paint += (_, e) => MainForm.PaintCheckBox(option, e.Graphics, drawFocus: ShowFocusCues);
        }
        _festiveSnow.Paint += PaintFestiveSnowflake;
        // Load the saved choice before listening for edits
        _createBackupCheckBox.Checked = CreateBackup;
        _createBackupCheckBox.CheckedChanged += (_, _) => CreateBackup = _createBackupCheckBox.Checked;

        Panel bottomPanel = new()
        {
            Dock = DockStyle.Bottom,
            Height = 40,
            BackColor = _back,
            Padding = new Padding(10, 7, 10, 7)
        };

        FlowLayoutPanel buttonsPanel = new()
        {
            Dock = DockStyle.Right,
            Width = 160,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = _back
        };

        _cancelButton.Size = new Size(72, 25);
        _cancelButton.Margin = new Padding(4, 0, 0, 0);
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _okButton.Size = _cancelButton.Size;
        _okButton.Margin = _cancelButton.Margin;
        _okButton.Click += OkButton_Click;

        _okButton.SetTheme(MainForm.GetThemePalette(_darkMode), ButtonTone.Primary);
        _cancelButton.SetTheme(MainForm.GetThemePalette(_darkMode));

        buttonsPanel.Controls.Add(_cancelButton);
        buttonsPanel.Controls.Add(_okButton);
        bottomPanel.Controls.Add(buttonsPanel);

        _contentPanel.Dock = DockStyle.Fill;
        _contentPanel.BackColor = _panel;
        _contentPanel.Padding = new Padding(14, 9, 14, 6);
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _contentPanel.Controls.Add(_rows);

        Controls.Add(_contentPanel);
        Controls.Add(bottomPanel);
        Controls.Add(topPanel);
    }

    private void AddRow(Control control, int gap = 0, int indent = 0)
    {
        control.Margin = new Padding(LogicalToDeviceUnits(indent), 0, 0, LogicalToDeviceUnits(gap));
        if (control is CheckBox) control.Height = LogicalToDeviceUnits(24);
        _rows.Controls.Add(control, 0, _rows.Controls.Count);
    }

    private Label PageLabel(string text, bool heading = false)
    {
        var label = new Label { AutoSize = true, Dock = DockStyle.Fill, Text = text, ForeColor = _text, UseMnemonic = false };
        if (heading) label.Font = _headingFont;
        return label;
    }

    private void ShowLanguagePage()
    {
        _currentPage = "language";
        ClearContentPage();

        StyleButton(_languageTabButton, true);
        StyleButton(_downpatchTabButton, false);
        StyleButton(_infoTabButton, false);

        _languageComboBox.Width = LogicalToDeviceUnits(175);
        _languageComboBox.Anchor = AnchorStyles.Left;
        _languageComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _languageComboBox.BackColor = _input;
        _languageComboBox.ForeColor = _text;
        _languageComboBox.FlatStyle = FlatStyle.Flat;

        if (_languageComboBox.Items.Count == 0)
        {
            var english = new LanguageItem("en", "English");
            _languageComboBox.Items.Add(english);
            _languageComboBox.Items.Add(new LanguageItem("ru", "Русский"));
            _languageComboBox.Items.Add(new LanguageItem("es", "Español"));
            var language = _languageComboBox.Items.Cast<LanguageItem>().FirstOrDefault(item =>
                string.Equals(item.Code, SelectedLanguage, StringComparison.OrdinalIgnoreCase)) ?? english;
            _languageComboBox.SelectedItem = language;
            SelectedLanguage = language.Code;
            _languageComboBox.SelectedIndexChanged += LanguageComboBox_SelectedIndexChanged;
        }

        AddRow(PageLabel(T("ApplicationLanguage"), heading: true), gap: 3);
        AddRow(_languageComboBox, gap: 8);
        _festiveSnow.AccessibleName = T("SeasonalSnow");
        _festiveSnow.AccessibleDescription = T("FestiveSnowDescription");
        UpdateSnowOption();
    }

    private void UpdateSnowOption()
    {
        if (_currentPage != "language") return;
        bool inSeason = _seasonOwner?.IsFestive ?? MainForm.IsFestiveDate(DateTime.Today);
        if (!inSeason) _rows.Controls.Remove(_festiveSnow);
        else if (_festiveSnow.Parent is null) AddRow(_festiveSnow);
    }

    private void PaintFestiveSnowflake(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        var state = g.Save();
        float dpi = _festiveSnow.DeviceDpi / 96f;
        g.TranslateTransform(35 * dpi, (_festiveSnow.ClientSize.Height - 1) / 2f);
        g.ScaleTransform(0.78f * dpi, 0.78f * dpi);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(MainForm.GetThemePalette(_darkMode).MutedTextColor, 1.6f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        PointF[] fork = [new(-2.7f, -6.5f), new(0, -4), new(2.7f, -6.5f)];
        for (int arm = 0; arm < 6; arm++)
        {
            g.DrawLine(pen, 0, 0, 0, -8.5f);
            g.DrawLines(pen, fork);
            g.RotateTransform(60);
        }
        g.Restore(state);
    }

    private void ShowDownpatchPage()
    {
        _currentPage = "downpatch";
        ClearContentPage();
        StyleButton(_languageTabButton, false);
        StyleButton(_downpatchTabButton, true);
        StyleButton(_infoTabButton, false);

        _createBackupCheckBox.Text = T("CreateBackup");
        _rememberAccountCheckBox.Text = T("RememberAccount");
        _rememberGameFolder.Text = T("RememberGameFolder");
        AddRow(PageLabel(T("DownpatchSettings"), heading: true), gap: 3);
        AddRow(_createBackupCheckBox);
        var note = PageLabel(T("BackupSettingsNote"));
        note.ForeColor = MainForm.GetThemePalette(_darkMode).MutedTextColor;
        AddRow(note, gap: 4, indent: 20);
        AddRow(_rememberGameFolder);
        AddRow(_rememberAccountCheckBox);
    }

    private void ShowInfoPage()
    {
        _currentPage = "info";
        ClearContentPage();

        StyleButton(_languageTabButton, false);
        StyleButton(_downpatchTabButton, false);
        StyleButton(_infoTabButton, true);

        var versionLabel = PageLabel($"EternalDownpatcher {MainForm.AppVersion}", heading: true);
        AddRow(versionLabel, gap: 4);

        Control githubLink = CreateSocialLink(
            Random.Shared.Next(1000) < 8
            ? "claim your 3000 robux here"
            : "GitHub repo",
            "https://github.com/mrshadowq5/EternalDownpatcher",
            _githubLogo);
        AddRow(githubLink, gap: 4);
        AddRow(PageLabel(T("HelpText")), gap: 4);

        Control mdsr = CreateSocialLink(
            "MDSR Discord",
            "https://discord.gg/dtDa9VZ",
            _discordLogo);
        AddRow(mdsr, gap: 3);
        // Keep the seasonal tree's corner free when the contact text wraps.
        var contact = PageLabel(T("Contact"));
        contact.MaximumSize = new Size(LogicalToDeviceUnits(305), 0);
        AddRow(contact);
        _seasonOwner?.AttachSeason(_contentPanel, versionLabel, SelectedLanguage);
    }

    private void LanguageComboBox_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_languageComboBox.SelectedItem is not LanguageItem item)
        {
            return;
        }

        SelectedLanguage = item.Code;
        ApplyLanguage();

        if (_currentPage == "language")
        {
            ShowLanguagePage();
        }
        else if (_currentPage == "downpatch")
        {
            ShowDownpatchPage();
        }
        else
        {
            ShowInfoPage();
        }
    }

    private void ApplyLanguage()
    {
        Text = T("Settings");
        _languageTabButton.Text = T("Appearance");
        _downpatchTabButton.Text = T("Downpatcher");
        _infoTabButton.Text = T("Info");
        _okButton.Text = "OK";
        _cancelButton.Text = T("Cancel");
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        if (_languageComboBox.SelectedItem is LanguageItem item)
        {
            SelectedLanguage = item.Code;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private void StyleButton(ActionButton button, bool active) =>
        button.SetTheme(MainForm.GetThemePalette(_darkMode), active ? ButtonTone.Selected : ButtonTone.Quiet);

    private string T(string key)
    {
        Dictionary<string, string> en = new()
        {
            ["Settings"] = "Settings",
            ["Downpatcher"] = "Downpatcher",
            ["DownpatchSettings"] = "Installed game downpatching",
            ["BackupSettingsNote"] = "Applies to Downpatch mode.\nAn interrupted download must be resumed to the same version.",
            ["Appearance"] = "Appearance",
            ["Info"] = "Info",
            ["Cancel"] = "Cancel",
            ["ApplicationLanguage"] = "Application language",
            ["SeasonalSnow"] = "Seasonal snow",
            ["FestiveSnowDescription"] = "Show falling snow from December 15 through January 7.",
            ["RememberAccount"] = "Remember Steam account name",
            ["RememberAccountWarningTitle"] = "Before applying settings",
            ["RememberAccountOnWarning"] = "If you share the app along with your settings.json file, the recipient can read your Steam account name.",
            ["DepotDownloaderVersion"] = "DepotDownloader version 1.2",
            ["HelpText"] = "If you run into a problem or a bug using Downpatcher, request help on MDSR Discord or ping/DM me if needed.",
            ["Contact"] = "mr.shadowq5 on discord if you need me."
        };

        Dictionary<string, string> ru = new()
        {
            ["Settings"] = "Настройки",
            ["Downpatcher"] = "Даунпатчер",
            ["DownpatchSettings"] = "Даунпатч установленной игры",
            ["BackupSettingsNote"] = "Для режима Даунпатч.\nПрерванную загрузку нужно продолжить до той же версии",
            ["Appearance"] = "Оформление",
            ["Info"] = "Инфо",
            ["Cancel"] = "Отмена",
            ["ApplicationLanguage"] = "Язык приложения",
            ["SeasonalSnow"] = "Сезонный снег",
            ["FestiveSnowDescription"] = "Показывать падающий снег с 15 декабря по 7 января.",
            ["RememberAccount"] = "Запоминать логин Steam",
            ["RememberAccountWarningTitle"] = "на свой страх и риск",
            ["RememberAccountOnWarning"] = "Если отправить программу вместе со своим файлом settings.json, получатель сможет прочитать ваш логин Steam.",
            ["DepotDownloaderVersion"] = "Версия DepotDownloader: 1.2",
            ["HelpText"] = "Если у вас возникла проблема или вы столкнулись с багом, напишите в Modern DOOM Speedrunning Discord или пинганите/напишите мне в лс.",
            ["Contact"] = "Связаться со мной: mr.shadowq5 в Дискорде. Меня нет в МАКС."
        };

        Dictionary<string, string> es = new()
        {
            ["Settings"] = "Configuración",
            ["Downpatcher"] = "Downpatcher",
            ["DownpatchSettings"] = "Revertir el juego instalado",
            ["BackupSettingsNote"] = "Se aplica al modo de reversión. Si se interrumpe la descarga, reanúdala con la misma versión.",
            ["Appearance"] = "Apariencia",
            ["Info"] = "Info",
            ["Cancel"] = "Cancelar",
            ["ApplicationLanguage"] = "Idioma de la aplicación",
            ["SeasonalSnow"] = "Nieve de temporada",
            ["FestiveSnowDescription"] = "Mostrar nieve del 15 de diciembre al 7 de enero.",
            ["RememberAccount"] = "Recordar el nombre de la cuenta de Steam",
            ["RememberAccountWarningTitle"] = "WARNINGGG",
            ["RememberAccountOnWarning"] = "Si envías el programa junto con tu archivo settings.json, quien lo reciba podrá ver tu nombre de cuenta de Steam.",
            ["DepotDownloaderVersion"] = "Versión de DepotDownloader: 1.2",
            ["HelpText"] = "Si tienes un problema con EternalDownpatcher, pide ayuda en el Discord de Modern DOOM Speedrunning)",
            ["Contact"] = "Contacto: mr.shadowq5 en Discord"
        };

        Dictionary<string, string> selected = SelectedLanguage.ToLowerInvariant() switch
        {
            "ru" => ru,
            "es" => es,
            _ => en
        };

        if (selected.TryGetValue(key, out string? value))
        {
            return value;
        }

        return en.TryGetValue(key, out string? fallback) ? fallback : MainForm.T(SelectedLanguage, key);
    }

    private sealed class LanguageItem
    {
        public string Code { get; }
        public string Name { get; }

        public LanguageItem(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public override string ToString()
        {
            return Name;
        }
    }

    #endregion

    #region Links and logos

    private Image? _githubLogo;
    private Image? _discordLogo;

    private void InitializeSocialIcons()
    {
        _githubLogo = MainForm.LoadUiBitmap(_darkMode ? "github-mark-white.png" : "github-mark.png");
        _discordLogo = MainForm.LoadUiBitmap("discord-clyde.png");
    }

    private Control CreateSocialLink(string text, string url, Image? logo)
    {
        int textWidth = TextRenderer.MeasureText(text, Font).Width;
        int iconSize = LogicalToDeviceUnits(20);
        Panel row = new() { BackColor = Color.Transparent, Size = LogicalToDeviceUnits(new Size(265, 24)), Anchor = AnchorStyles.Left };

        void OpenLink() => Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });

        if (logo is not null)
        {
            PictureBox icon = new()
            {
                Image = logo,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            icon.SetBounds(textWidth + LogicalToDeviceUnits(5), (row.Height - iconSize) / 2, iconSize, iconSize);
            icon.Click += (_, _) => OpenLink();
            row.Controls.Add(icon);
        }

        LinkLabel link = new()
        {
            Text = text,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent,
            LinkColor = _link,
            ActiveLinkColor = _darkMode ? Color.FromArgb(120, 190, 255) : _text,
            VisitedLinkColor = _link
        };
        link.SetBounds(0, 0, textWidth, row.Height);
        link.LinkClicked += (_, _) => OpenLink();
        row.Controls.Add(link);
        return row;
    }

    private void ClearContentPage()
    {
        _seasonOwner?.DetachSeason(_contentPanel);
        while (_rows.Controls.Count > 0)
        {
            Control control = _rows.Controls[0];
            _rows.Controls.Remove(control);
            // Reuse the input controls so switching pages keeps the current choices
            if (!ReferenceEquals(control, _languageComboBox) && !ReferenceEquals(control, _festiveSnow) &&
                !ReferenceEquals(control, _rememberGameFolder) &&
                !ReferenceEquals(control, _createBackupCheckBox) && !ReferenceEquals(control, _rememberAccountCheckBox))
            {
                control.Dispose();
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _seasonOwner != null)
        {
            _seasonOwner.SeasonChanged -= UpdateSnowOption;
            _seasonOwner.DetachSeason(_contentPanel);
        }
        base.Dispose(disposing);
        if (disposing)
        {
            _languageComboBox.Dispose();
            _festiveSnow.Dispose();
            _headingFont.Dispose();
            _rememberGameFolder.Dispose();
            _createBackupCheckBox.Dispose();
            _rememberAccountCheckBox.Dispose();
            _githubLogo?.Dispose();
            _discordLogo?.Dispose();
            _githubLogo = null;
            _discordLogo = null;
        }
    }

    #endregion
}

internal sealed class SteamGuardForm : Form
{
    private readonly TextBox _codeTextBox = new();

    public string Code => _codeTextBox.Text.Trim();

    public SteamGuardForm(bool dark, string prompt, string confirmText, string cancelText)
    {
        Text = "Steam Guard";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(420, 164);
        Font = new Font("Segoe UI", 9F);
        var palette = MainForm.GetThemePalette(dark);
        BackColor = palette.FormBack;
        ForeColor = palette.TextColor;

        Label message = new() { Text = prompt, ForeColor = ForeColor };
        message.SetBounds(12, 12, 396, 58);
        _codeTextBox.SetBounds(12, 76, 396, 25);
        _codeTextBox.UseSystemPasswordChar = true;
        var codeField = new InputFrame(_codeTextBox, message);
        codeField.SetTheme(palette);
        ActionButton confirm = new() { Text = confirmText };
        confirm.SetBounds(202, 120, 100, 28);
        confirm.Click += (_, _) =>
        {
            if (Code.Length > 0)
                DialogResult = DialogResult.OK;
        };
        ActionButton cancel = new() { Text = cancelText, DialogResult = DialogResult.Cancel };
        cancel.SetBounds(308, 120, 100, 28);
        confirm.SetTheme(palette, ButtonTone.Primary);
        cancel.SetTheme(palette);
        AcceptButton = confirm;
        CancelButton = cancel;
        Controls.AddRange([message, codeField, confirm, cancel]);
        Shown += (_, _) => _codeTextBox.Focus();
    }
}

internal sealed class DepotDownloaderProgressForm : Form
{
    private readonly CancellationTokenSource _cancellation = new();
    private bool _finished;
    internal Exception? Error { get; private set; }

    internal DepotDownloaderProgressForm(string language, bool dark,
        Func<IProgress<DepotSetupProgress>, CancellationToken, Task> operation, bool appUpdate = false)
    {
        string T(string key) => MainForm.T(language, key);
        Text = T(appUpdate ? "AppUpdateTitle" : "DepotSetupTitle");
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(460, 145);
        Font = new Font("Segoe UI", 9F);
        var palette = MainForm.GetThemePalette(dark);
        BackColor = dark ? Color.FromArgb(31, 34, 40) : palette.FormBack;
        ForeColor = dark ? Color.WhiteSmoke : palette.TextColor;
        Label status = new() { Text = T(appUpdate ? "AppUpdateDownload" : "DepotDownloading"), ForeColor = ForeColor };
        status.SetBounds(16, 16, 428, 35);
        ProgressBar bar = new() { Style = ProgressBarStyle.Marquee };
        bar.SetBounds(16, 57, 428, 20);
        ActionButton cancel = new() { Text = T("SteamGuardCancel") };
        cancel.SetTheme(palette);
        cancel.SetBounds(344, 96, 100, 30);
        void Cancel()
        {
            _cancellation.Cancel();
            cancel.Enabled = false;
            status.Text = T("DepotCancelling");
        }
        cancel.Click += (_, _) => Cancel();
        FormClosing += (_, e) => { if (!_finished) { e.Cancel = true; Cancel(); } };
        Controls.AddRange([status, bar, cancel]);
        Shown += async (_, _) =>
        {
            DialogResult result;
            Progress<DepotSetupProgress> progress = new(value =>
            {
                if (IsDisposed || _cancellation.IsCancellationRequested) return;
                status.Text = T(value.Stage) + (value.Percent is int percent ? $" {percent}%" : "");
                bar.Style = value.Percent is null ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
                if (value.Percent is int number) bar.Value = Math.Clamp(number, 0, 100);
            });
            try { await operation(progress, _cancellation.Token); result = DialogResult.OK; }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested) { result = DialogResult.Cancel; }
            catch (Exception error) { Error = error; result = DialogResult.Abort; }
            _finished = true;
            if (!IsDisposed) DialogResult = result;
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _cancellation.Cancel(); _cancellation.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class DepotDownloaderUpdateForm : Form
{
    internal DepotDownloaderUpdateForm(string language, bool dark, string? installed, DepotDownloaderRelease release)
    {
        string T(string key) => MainForm.T(language, key);
        Text = T("DepotUpdateTitle");
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(570, 460);
        MinimumSize = new Size(586, 499);
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9F);
        var palette = MainForm.GetThemePalette(dark);
        BackColor = dark ? Color.FromArgb(31, 34, 40) : palette.FormBack;
        ForeColor = dark ? Color.WhiteSmoke : palette.TextColor;
        Label title = new() { Text = release.Name, Font = new Font(Font, FontStyle.Bold), ForeColor = ForeColor,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        title.SetBounds(16, 16, 538, 27);
        Label details = new() { Text = string.Format(T("DepotUpdateDetails"), installed ?? T("DepotUnknownVersion"),
            release.Tag, release.Published?.ToLocalTime().ToString("g") ?? T("DepotUnknownVersion")), ForeColor = ForeColor,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        details.SetBounds(16, 50, 538, 67);
        TextBox notes = new() { Text = string.IsNullOrWhiteSpace(release.Notes) ? T("DepotUpdateNoNotes") :
                release.Notes.Replace("\n", Environment.NewLine), Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Vertical, BackColor = dark ? Color.FromArgb(21, 23, 28) : palette.InputBack,
            ForeColor = ForeColor, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
        notes.SetBounds(16, 125, 538, 240);
        Label action = new() { Text = T("DepotUpdateAction"), ForeColor = ForeColor,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        action.SetBounds(16, 375, 538, 34);
        LinkLabel link = new() { Text = T("DepotUpdateRelease"), AutoSize = true,
            LinkColor = dark ? Color.FromArgb(100, 190, 255) : palette.AccentColor,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        link.SetBounds(16, 420, 260, 24);
        link.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(release.ReleaseUrl) { UseShellExecute = true });
        ActionButton ok = new() { Text = "OK", DialogResult = DialogResult.OK };
        ok.SetBounds(344, 413, 100, 30);
        ActionButton ignore = new() { Text = T("DepotUpdateIgnore"), DialogResult = DialogResult.Cancel };
        ignore.SetBounds(454, 413, 100, 30);
        ok.SetTheme(palette, ButtonTone.Primary);
        ignore.SetTheme(palette);
        ok.Anchor = ignore.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        AcceptButton = ok;
        CancelButton = ignore;
        Controls.AddRange([title, details, notes, action, link, ok, ignore]);
        Shown += (_, _) => { notes.Select(0, 0); ActiveControl = ignore; };
    }
}

internal sealed class AppUpdateForm : Form
{
    private readonly Font _body = new("Segoe UI", 10F);
    private readonly Font _heading = new("Segoe UI", 15F, FontStyle.Italic);
    private readonly Font _section = new("Segoe UI", 10F, FontStyle.Bold);
    private readonly Icon _appIcon;
    private readonly CancellationTokenSource _previewLifetime = new();

    internal AppUpdateForm(string language, bool dark, AppRelease release, string installed,
        Func<HttpClient>? createPreviewClient = null)
    {
        string T(string key) => MainForm.T(language, key);
        var palette = MainForm.GetThemePalette(dark);
        Text = T("AppUpdateTitle");
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = _body;
        ForeColor = palette.TextColor;
        BackColor = palette.FormBack;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;
        MaximizeBox = true;
        using var resource = typeof(AppUpdateForm).Assembly.GetManifestResourceStream("EternalDownpatcher.ico")!;
        using var icon = new Icon(resource);
        Icon = _appIcon = (Icon)icon.Clone();
        string notes = release.Notes.Trim();
        string[] images = notes.ReplaceLineEndings("\n").Split('\n').Select(line => ImageLine.Match(line))
            .Where(match => match.Success).Select(match => match.Groups["url"].Value).Distinct().ToArray();
        MinimumSize = SizeFromClientSize(new Size(480, 300));
        ClientSize = new Size(880, 620);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(22, 16, 22, 0), ColumnCount = 1, RowCount = 5
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            AutoSize = true, Dock = DockStyle.Fill, UseMnemonic = false, Margin = Padding.Empty,
            Text = string.Format(T("AppUpdateAvailable"), release.Version), Font = _heading
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 2, 0, 14),
            Text = string.Format(T("AppUpdateInstalled"), installed), ForeColor = palette.MutedTextColor
        }, 0, 1);

        string changes = T("AppUpdateChanges");
        layout.Controls.Add(new Label
        {
            AutoSize = true, Text = changes, Font = _section, Margin = new Padding(0, 0, 0, 6)
        }, 0, 2);
        var paper = palette.InputBack;
        var notesPanel = new Panel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(14, 10, 10, 10),
            BorderStyle = BorderStyle.FixedSingle, BackColor = paper
        };
        var reader = new RichTextBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ReadOnly = true, DetectUrls = false,
            BackColor = paper, ForeColor = palette.InputFore, ScrollBars = RichTextBoxScrollBars.Vertical,
            AccessibleName = changes, Name = "releaseNotes"
        };
        notesPanel.Controls.Add(reader);
        layout.Controls.Add(notesPanel, 0, 3);
        reader.Rtf = FormatNotes(notes.Length == 0 ? T("AppUpdateNoNotes") : notes,
            notes.Length == 0 ? palette.MutedTextColor : palette.InputFore);
        if (images.Length > 0)
        {
            // Load pictures after the native RichEdit window has been created.
            Shown += async (_, _) => await ShowPreviewsAsync(reader, notes, palette.InputFore, images, release,
                createPreviewClient ?? DepotDownloaderSetup.CreateClient);
        }

        var footer = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 12, 0, 14),
            ColumnCount = 3, RowCount = 1
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(new Label
        {
            AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, ForeColor = palette.MutedTextColor,
            Text = T("AppUpdateRestart"), Margin = new Padding(0, 0, 8, 0)
        }, 0, 0);
        Button AddButton(string key, DialogResult result, int column)
        {
            var button = new ActionButton
            {
                Text = T(key), DialogResult = result, AutoSize = true,
                Anchor = AnchorStyles.Right,
                MinimumSize = new Size(88, 34), Margin = new Padding(8, 0, 0, 0), Padding = new Padding(10, 0, 10, 0)
            };
            button.SetTheme(palette, result == DialogResult.OK ? ButtonTone.Primary : ButtonTone.Secondary);
            if (result == DialogResult.OK) button.Font = _section;
            footer.Controls.Add(button, column, 0);
            return button;
        }
        var later = AddButton("AppUpdateLater", DialogResult.Cancel, 1);
        var update = AddButton("AppUpdateNow", DialogResult.OK, 2);
        layout.Controls.Add(footer, 0, 4);
        AcceptButton = update;
        CancelButton = later;
        Shown += (_, _) => later.Focus();
    }

    protected override void OnLoad(EventArgs e)
    {
        var screen = Screen.FromControl(Owner ?? this);
        var area = screen.WorkingArea;
        int gap = LogicalToDeviceUnits(8);
        area.Inflate(-gap, -gap);
        MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
        var anchor = Owner?.Bounds ?? area;
        Bounds = FitToWorkArea(Size, anchor, area);
        base.OnLoad(e);
    }

    private static Rectangle FitToWorkArea(Size desired, Rectangle anchor, Rectangle area)
    {
        int width = Math.Min(desired.Width, area.Width);
        int height = Math.Min(desired.Height, area.Height);
        int x = Math.Clamp(anchor.Left + (anchor.Width - width) / 2, area.Left, area.Right - width);
        int y = Math.Clamp(anchor.Top + (anchor.Height - height) / 2, area.Top, area.Bottom - height);
        return new Rectangle(x, y, width, height);
    }

    // Only these Markdown constructs receive formatting. All release text is escaped as RTF text.
    private static readonly Regex InlineStyle = new(@"\*\*(?<bold>[^*\n]+)\*\*|`(?<code>[^`\n]+)`", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private static readonly Regex ImageLine = new(@"^\s*!\[(?<alt>[^\]\r\n]*)\]\((?<url>\S+)\)\s*$",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private sealed record PreviewPicture(int Width, int Height, string Png);

    private static string FormatNotes(string notes, Color color, Dictionary<string, PreviewPicture>? pictures = null, int pictureWidth = 0)
    {
        var rtf = new StringBuilder(@"{\rtf1\ansi\deff0\uc1{\fonttbl{\f0 Segoe UI;}{\f1 Consolas;}}");
        rtf.Append($@"{{\colortbl;\red{color.R}\green{color.G}\blue{color.B};}}\f0\cf1\fs20 ");
        foreach (string original in notes.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = original;
            string trimmed = line.TrimStart();
            Match image = ImageLine.Match(line);
            if (image.Success)
            {
                rtf.Append(@"\pard\qc\sa75 ");
                if (pictures is not null && pictures.TryGetValue(image.Groups["url"].Value, out var picture))
                {
                    int width = Math.Min(picture.Width, pictureWidth);
                    int height = Math.Max(1, (int)Math.Round((double)width * picture.Height / picture.Width));
                    rtf.Append($@"{{\pict\pngblip\picw{picture.Width}\pich{picture.Height}\picwgoal{width * 15}\pichgoal{height * 15} ");
                    rtf.Append(picture.Png).Append('}');
                }
                else
                    EscapeText(rtf, image.Groups["alt"].Value);
                rtf.Append(@"\par ");
                continue;
            }
            int hashes = trimmed.Length - trimmed.TrimStart('#').Length;
            bool heading = hashes is >= 1 and <= 6 && trimmed.Length > hashes && trimmed[hashes] == ' ';
            bool bullet = trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("+ ");
            rtf.Append(@"\pard\sa45 ");
            if (heading) { rtf.Append(@"{\b "); line = trimmed[(hashes + 1)..]; }
            if (bullet) { rtf.Append(@"\li270\fi-270\tx270 \u8226?\tab "); line = trimmed[2..]; }
            int offset = 0;
            foreach (Match match in InlineStyle.Matches(line))
            {
                EscapeText(rtf, line.AsSpan(offset, match.Index - offset));
                var bold = match.Groups["bold"];
                rtf.Append(bold.Success ? @"{\b " : @"{\f1 ");
                EscapeText(rtf, (bold.Success ? bold : match.Groups["code"]).ValueSpan);
                rtf.Append('}');
                offset = match.Index + match.Length;
            }
            EscapeText(rtf, line.AsSpan(offset));
            if (heading) rtf.Append('}');
            rtf.Append(@"\par ");
        }
        return rtf.Append('}').ToString();
    }

    private const string RawRepo = "https://raw.githubusercontent.com/mrshadowq5/EternalDownpatcher/";
    private const int MaxPreviewBytes = 4 * 1024 * 1024;

    private async Task ShowPreviewsAsync(RichTextBox reader, string notes, Color color, string[] images,
        AppRelease release, Func<HttpClient> createClient)
    {
        var pictures = new Dictionary<string, PreviewPicture>();
        var panel = reader.Parent!;
        int lastPictureWidth = 0;
        void RefreshPictures(bool contentChanged)
        {
            if (pictures.Count == 0 || reader.IsDisposed || !reader.IsHandleCreated) return;
            // RTF uses twips; reserve space for the scrollbar before converting to logical pixels.
            int available = Math.Max(1, (int)(panel.DisplayRectangle.Width * 96d / reader.DeviceDpi) - 24);
            int width = Math.Min(available, pictures.Values.Max(picture => picture.Width));
            if (!contentChanged && width == lastPictureWidth) return;
            lastPictureWidth = width;
            DisplayPictures(reader, notes, color, pictures, width);
        }
        bool dragging = false;
        ResizeBegin += (_, _) => dragging = true;
        ResizeEnd += (_, _) => { dragging = false; RefreshPictures(false); };
        panel.SizeChanged += (_, _) => { if (!dragging) RefreshPictures(false); };
        var pending = new List<(string Source, Uri Url)>();
        CancellationToken token = _previewLifetime.Token;
        foreach (string source in images)
        {
            Uri? url = PreviewUrl(source, release);
            if (url is null) continue;
            // The release ZIP already includes the project's screenshots, also available offline.
            if (url.AbsoluteUri.StartsWith(RawRepo, StringComparison.OrdinalIgnoreCase) &&
                url.AbsolutePath.Split('/') is ["", _, _, var revision, "assets", var file] &&
                (revision == "main" || revision == release.Version || revision == "v" + release.Version) &&
                Regex.IsMatch(file, @"\A[\w-][\w.-]*\.(png|jpe?g)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                string path = Path.Combine(AppContext.BaseDirectory, "assets", file);
                try
                {
                    using var local = File.OpenRead(path);
                    if (local.Length <= MaxPreviewBytes) pictures[source] = ReadPicture(local);
                }
                catch (Exception ex) when (PreviewUnavailable(ex)) { }
            }
            pending.Add((source, url));
        }
        RefreshPictures(true);
        if (pending.Count == 0) return;
        using var client = createClient();
        foreach (var (source, url) in pending)
        {
            if (token.IsCancellationRequested) return;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                using var buffer = new MemoryStream();
                await DepotDownloaderSetup.CopyResponseAsync(response, buffer, MaxPreviewBytes, null, timeout.Token);
                if (token.IsCancellationRequested) return;
                buffer.Position = 0;
                PreviewPicture picture = ReadPicture(buffer);
                if (pictures.TryGetValue(source, out var previous) && previous == picture) continue;
                pictures[source] = picture;
                RefreshPictures(true);
            }
            catch (Exception ex) when (PreviewUnavailable(ex)) { }
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendScrollMessage(nint handle, int message, nint wParam, ref Point point);

    private static void DisplayPictures(RichTextBox reader, string notes, Color color, Dictionary<string, PreviewPicture> pictures, int width)
    {
        const int GetScrollPosition = 0x0400 + 221, SetScrollPosition = 0x0400 + 222;
        var scroll = Point.Empty;
        SendScrollMessage(reader.Handle, GetScrollPosition, 0, ref scroll);
        int start = reader.SelectionStart, length = reader.SelectionLength;
        // Native RichEdit drops picture objects when streaming RTF into a read-only control.
        reader.ReadOnly = false;
        try { reader.Rtf = FormatNotes(notes, color, pictures, width); }
        finally { reader.ReadOnly = true; }
        start = Math.Min(start, reader.TextLength);
        reader.Select(start, Math.Min(length, reader.TextLength - start));
        SendScrollMessage(reader.Handle, SetScrollPosition, 0, ref scroll);
    }

    private static Uri? PreviewUrl(string source, AppRelease release)
    {
        if (source.StartsWith("assets/", StringComparison.Ordinal))
        {
            string tag = release.Download.AbsolutePath.Split('/') is [.., "download", var releaseTag, _]
                ? releaseTag : Uri.EscapeDataString(release.Version);
            source = RawRepo + tag + "/" + source;
        }
        if (!Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        if (uri.Host == "github.com" && uri.AbsolutePath.TrimStart('/').Split('/', 4) is [var owner, var repo, "blob", var path])
            return new Uri($"https://raw.githubusercontent.com/{owner}/{repo}/{path}");
        return uri;
    }

    private static bool PreviewUnavailable(Exception ex) => ex is IOException or InvalidDataException or HttpRequestException or
        OperationCanceledException or UnauthorizedAccessException or ArgumentException or ExternalException or OutOfMemoryException;

    private static PreviewPicture ReadPicture(Stream data)
    {
        using var image = Image.FromStream(data);
        if ((long)image.Width * image.Height > 24_000_000) throw new InvalidDataException("Preview is too large.");
        double scale = Math.Min(1, Math.Min(1024d / image.Width, 580d / image.Height));
        int width = Math.Max(1, (int)Math.Round(image.Width * scale));
        int height = Math.Max(1, (int)Math.Round(image.Height * scale));
        using var thumbnail = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(thumbnail))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(image, new Rectangle(0, 0, width, height));
        }
        using var png = new MemoryStream();
        thumbnail.Save(png, ImageFormat.Png);
        return new PreviewPicture(width, height, Convert.ToHexString(png.ToArray()));
    }

    private static void EscapeText(StringBuilder rtf, ReadOnlySpan<char> value)
    {
        foreach (char c in value)
        {
            if (c == '\t') rtf.Append(@"\tab ");
            else if (c > 126) rtf.Append(@"\u").Append((short)c).Append('?');
            else if (c >= ' ')
            {
                if (c is '\\' or '{' or '}') rtf.Append('\\');
                rtf.Append(c);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _previewLifetime.Cancel();
            _previewLifetime.Dispose();
        }
        base.Dispose(disposing);
        if (disposing)
        {
            _appIcon?.Dispose();
            _body.Dispose();
            _heading.Dispose();
            _section.Dispose();
        }
    }
}
