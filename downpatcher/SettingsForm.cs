using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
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
    private readonly MainForm? _seasonOwner;
    private readonly CheckBox _rememberAccountCheckBox = new();
    private readonly Button _languageTabButton = new();
    private readonly Button _downpatchTabButton = new();
    private readonly Button _infoTabButton = new();
    private readonly ComboBox _languageComboBox = new();
    private readonly CheckBox _createBackupCheckBox = new();
    private readonly CheckBox _rememberGameFolder = new();
    public bool RememberGameFolder => _rememberGameFolder.Checked;
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();

    private readonly bool _darkMode;
    private string _currentPage = "downpatch";

    private Color _back;
    private Color _panel;
    private Color _input;
    private Color _text;
    private Color _button;
    private Color _buttonActive;
    private Color _border;
    private Color _link;

    public string SelectedLanguage { get; private set; }
    public bool CreateBackup { get; private set; }

    public bool RememberSteamAccount => _rememberAccountCheckBox.Checked;

    public SettingsForm(UserSettings settings) : this(settings, null) { }

    internal SettingsForm(UserSettings settings, MainForm? seasonOwner)
    {
        _seasonOwner = seasonOwner;
        _darkMode = settings.DarkMode;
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
        ClientSize = new Size(460, 360);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;

        SetColors();
        InitializeSocialIcons();
        BuildInterface();
        ApplyLanguage();
        ShowDownpatchPage();

        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        _seasonOwner?.AttachSettingsSnow(this);
    }

    private void SetColors()
    {
        var palette = MainForm.GetThemePalette(_darkMode);
        _back = palette.FormBack;
        _panel = _darkMode ? Color.FromArgb(30, 34, 41) : Color.FromArgb(214, 219, 222);
        _input = palette.InputBack;
        _text = palette.TextColor;
        _button = palette.ButtonBack;
        _buttonActive = _darkMode ? Color.FromArgb(55, 62, 75) : palette.ButtonDown;
        _border = palette.InputBorder;
        _link = _darkMode ? Color.FromArgb(77, 163, 255) : palette.AccentColor;
        _createBackupCheckBox.FlatAppearance.CheckedBackColor = palette.AccentColor;
        _rememberGameFolder.FlatAppearance.CheckedBackColor = palette.AccentColor;
        _rememberAccountCheckBox.FlatAppearance.CheckedBackColor = palette.AccentColor;
    }

    private void BuildInterface()
    {
        BackColor = _back;
        ForeColor = _text;

        Panel topPanel = new()
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = _back,
            Padding = new Padding(10, 8, 10, 0)
        };

        _languageTabButton.SetBounds(118, 8, 118, 28);
        _languageTabButton.Click += (_, _) => ShowLanguagePage();

        _downpatchTabButton.SetBounds(10, 8, 104, 28);
        _downpatchTabButton.Click += (_, _) => ShowDownpatchPage();
        _infoTabButton.SetBounds(240, 8, 70, 28);
        _infoTabButton.Click += (_, _) => ShowInfoPage();

        StyleButton(_languageTabButton, false);
        StyleButton(_downpatchTabButton, false);
        StyleButton(_infoTabButton, false);

        topPanel.Controls.Add(_downpatchTabButton);
        topPanel.Controls.Add(_languageTabButton);
        topPanel.Controls.Add(_infoTabButton);

        foreach (var option in new[] { _createBackupCheckBox, _rememberGameFolder, _rememberAccountCheckBox })
        {
            option.BackColor = _panel;
            option.ForeColor = _text;
            option.Font = new Font(Font, FontStyle.Bold);
            option.FlatStyle = FlatStyle.Flat;
            option.Cursor = Cursors.Hand;
            option.Paint += (_, e) => MainForm.PaintCheckBox(option, e.Graphics, prominent: true);
        }
        // Load the saved choice before listening for edits
        _createBackupCheckBox.Checked = CreateBackup;
        _createBackupCheckBox.CheckedChanged += (_, _) => CreateBackup = _createBackupCheckBox.Checked;

        Panel bottomPanel = new()
        {
            Dock = DockStyle.Bottom,
            Height = 58,
            BackColor = _back,
            Padding = new Padding(12)
        };

        FlowLayoutPanel buttonsPanel = new()
        {
            Dock = DockStyle.Right,
            Width = 190,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = _back
        };

        _cancelButton.Size = new Size(85, 30);
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _okButton.Size = new Size(85, 30);
        _okButton.Click += OkButton_Click;

        StyleButton(_okButton, false);
        StyleButton(_cancelButton, false);

        buttonsPanel.Controls.Add(_cancelButton);
        buttonsPanel.Controls.Add(_okButton);
        bottomPanel.Controls.Add(buttonsPanel);

        _contentPanel.Dock = DockStyle.Fill;
        _contentPanel.BackColor = _panel;
        _contentPanel.Padding = new Padding(20);

        Controls.Add(_contentPanel);
        Controls.Add(bottomPanel);
        Controls.Add(topPanel);
    }

    private void ShowLanguagePage()
    {
        _currentPage = "language";
        ClearContentPage();

        StyleButton(_languageTabButton, true);
        StyleButton(_downpatchTabButton, false);
        StyleButton(_infoTabButton, false);

        Label languageLabel = new()
        {
            Text = T("ApplicationLanguage"),
            AutoSize = false,
            ForeColor = _text,
            BackColor = _panel,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };

        languageLabel.SetBounds(20, 18, 250, 22);

        _languageComboBox.SetBounds(20, 50, 240, 28);
        _languageComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _languageComboBox.BackColor = _input;
        _languageComboBox.ForeColor = _text;
        _languageComboBox.FlatStyle = FlatStyle.Flat;

        if (_languageComboBox.Items.Count == 0)
        {
            _languageComboBox.Items.Add(new LanguageItem("en", "English"));
            _languageComboBox.Items.Add(new LanguageItem("ru", "Русский"));
            _languageComboBox.Items.Add(new LanguageItem("es", "Español"));
            _languageComboBox.SelectedIndexChanged += LanguageComboBox_SelectedIndexChanged;
        }

        for (int i = 0; i < _languageComboBox.Items.Count; i++)
        {
            if (_languageComboBox.Items[i] is LanguageItem item &&
                string.Equals(item.Code, SelectedLanguage, StringComparison.OrdinalIgnoreCase))
            {
                _languageComboBox.SelectedIndex = i;
                break;
            }
        }

        if (_languageComboBox.SelectedIndex < 0)
        {
            _languageComboBox.SelectedIndex = 0;
        }

        _contentPanel.Controls.Add(languageLabel);
        _contentPanel.Controls.Add(_languageComboBox);
    }

    private void ShowDownpatchPage()
    {
        _currentPage = "downpatch";
        ClearContentPage();
        StyleButton(_languageTabButton, false);
        StyleButton(_downpatchTabButton, true);
        StyleButton(_infoTabButton, false);

        Label heading = new()
        {
            Text = T("DownpatchSettings"),
            ForeColor = _text,
            BackColor = _panel,
            Font = new Font(Font, FontStyle.Bold)
        };
        heading.SetBounds(20, 18, 400, 24);
        _createBackupCheckBox.Text = T("CreateBackup");
        _createBackupCheckBox.SetBounds(20, 54, 400, 34);
        Label note = new()
        {
            Text = T("BackupSettingsNote"),
            ForeColor = _text,
            BackColor = _panel
        };
        _rememberAccountCheckBox.Text = T("RememberAccount");
        note.SetBounds(20, 92, 400, 40);
        _rememberGameFolder.Text = T("RememberGameFolder");
        _rememberGameFolder.SetBounds(20, 138, 400, 34);
        _rememberAccountCheckBox.SetBounds(20, 179, 400, 34);
        _contentPanel.Controls.Add(_rememberGameFolder);
        _contentPanel.Controls.Add(heading);
        _contentPanel.Controls.Add(_createBackupCheckBox);
        _contentPanel.Controls.Add(note);
        _contentPanel.Controls.Add(_rememberAccountCheckBox);
    }

    private void ShowInfoPage()
    {
        _currentPage = "info";
        ClearContentPage();

        StyleButton(_languageTabButton, false);
        StyleButton(_downpatchTabButton, false);
        StyleButton(_infoTabButton, true);

        Label versionLabel = new()
        {
            Text = $"EternalDownpatcher {MainForm.AppVersion}",
            AutoSize = false,
            ForeColor = _text,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };

        versionLabel.SetBounds(20, 18, 360, 24);

        Control githubLink = CreateSocialLink(
            Random.Shared.Next(1000) < 8
            ? "claim your 3000 robux here"
            : "GitHub repo",
            "https://github.com/mrshadowq5/EternalDownpatcher",
            _githubLogo,
            58);

        Label helpLabel = new()
        {
            Text = T("HelpText"),
            AutoSize = false,
            ForeColor = _text,
            BackColor = Color.Transparent
        };

        helpLabel.SetBounds(20, 98, 390, 48);

        Control mdsr = CreateSocialLink(
            "MDSR Discord",
            "https://discord.gg/dtDa9VZ",
            _discordLogo,
            154);

        Label contactLabel = new()
        {
            Text = T("Contact"),
            AutoSize = false,
            ForeColor = _text,
            BackColor = Color.Transparent
        };

        contactLabel.SetBounds(20, 194, 360, 24);

        _contentPanel.Controls.Add(versionLabel);
        _contentPanel.Controls.Add(githubLink);
        _contentPanel.Controls.Add(helpLabel);
        _contentPanel.Controls.Add(mdsr);
        _contentPanel.Controls.Add(contactLabel);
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

    private void StyleButton(Button button, bool active)
    {
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = active ? _buttonActive : _button;
        button.ForeColor = _text;
        button.FlatAppearance.BorderColor = active && !_darkMode ? _link : _border;
        button.FlatAppearance.MouseOverBackColor = _buttonActive;
        button.FlatAppearance.MouseDownBackColor = _button;
        button.Cursor = Cursors.Hand;
    }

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
        _githubLogo = TryLoadSocialIcon(_darkMode ? "github-white.png" : "github-black.png");
        _discordLogo = TryLoadSocialIcon("verify_your_age.png");
    }

    private static Image? TryLoadSocialIcon(string fileName)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "assets", fileName);
            using Image source = Image.FromFile(path);
            // Copy the image so Windows can release the original file
            return new Bitmap(source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
        {
            // The link still works without its icon
            return null;
        }
    }

    private Control CreateSocialLink(string text, string url, Image? logo, int top)
    {
        const int iconSize = 32;
        const int iconGap = 8;

        Panel row = new() { BackColor = Color.Transparent };
        row.SetBounds(20, top, 390, iconSize + 4);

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
            icon.SetBounds(0, 2, iconSize, iconSize);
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
        int textLeft = logo is null ? 0 : iconSize + iconGap;
        link.SetBounds(textLeft, 0, row.Width - textLeft, row.Height);
        link.LinkClicked += (_, _) => OpenLink();
        row.Controls.Add(link);
        return row;
    }

    private void ClearContentPage()
    {
        _seasonOwner?.DetachSeason(_contentPanel);
        while (_contentPanel.Controls.Count > 0)
        {
            Control control = _contentPanel.Controls[0];
            _contentPanel.Controls.Remove(control);
            // Reuse the input controls so switching pages keeps the current choices
            if (!ReferenceEquals(control, _languageComboBox) &&
                !ReferenceEquals(control, _rememberGameFolder) &&
                !ReferenceEquals(control, _createBackupCheckBox) && !ReferenceEquals(control, _rememberAccountCheckBox))
            {
                control.Dispose();
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _seasonOwner?.DetachSeason(_contentPanel);
        base.Dispose(disposing);
        if (disposing)
        {
            _languageComboBox.Dispose();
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
