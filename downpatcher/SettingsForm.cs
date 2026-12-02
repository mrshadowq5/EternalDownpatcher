using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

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
