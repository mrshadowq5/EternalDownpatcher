using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace EternalDownpatcher.WinForms;

#region Messages and update prompts

internal static class Dialogs
{
    internal static void ShowError(IWin32Window? owner, string message) =>
        MessageBox.Show(owner, message, "EternalDownpatcher", MessageBoxButtons.OK, MessageBoxIcon.Error);

    internal static void ShowInformation(IWin32Window owner, string message) =>
        MessageBox.Show(owner, message, "EternalDownpatcher", MessageBoxButtons.OK, MessageBoxIcon.Information);

    internal static void ShowSettingsSaveWarning(IWin32Window owner, string message) =>
        MessageBox.Show(owner, message, "EternalDownpatcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    internal static void ShowUpdateError(string language, string message) =>
        MessageBox.Show(string.Format(MainForm.T(language, "AppUpdateFailed"), message),
            MainForm.T(language, "AppUpdateTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);

    internal static bool RetryDepotSetup(string language, Exception? error) =>
        MessageBox.Show(string.Format(MainForm.T(language, "DepotDownloaderPrepareFailed"), error?.Message),
            MainForm.T(language, "DepotSetupTitle"), MessageBoxButtons.RetryCancel, MessageBoxIcon.Error) == DialogResult.Retry;

    internal static bool ConfirmDepotUpdate(IWin32Window owner, string language, bool dark, string? installed, DepotDownloaderRelease release)
    {
        using var dialog = new DepotDownloaderUpdateForm(language, dark, installed, release);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    internal static DialogResult ShowProgress(IWin32Window? owner, string language, bool dark,
        Func<IProgress<DepotSetupProgress>, CancellationToken, Task> operation, out Exception? error, bool appUpdate = false,
        string? operationKey = null)
    {
        using var dialog = new DepotDownloaderProgressForm(language, dark, operation, appUpdate, operationKey);
        var result = dialog.ShowDialog(owner);
        error = dialog.Error;
        return result;
    }
}

#endregion

#region Main window dialogs

public sealed partial class MainForm
{
    private SettingsForm? _preparedSettings;

    private void QueueSettingsPreparation()
    {
        Application.Idle -= PrepareSettingsOnIdle;
        if (Visible && Enabled && !Disposing && !IsDisposed)
            Application.Idle += PrepareSettingsOnIdle;
    }

    private void PrepareSettingsOnIdle(object? sender, EventArgs e)
    {
        Application.Idle -= PrepareSettingsOnIdle;
        if (!Visible || Disposing || IsDisposed || _preparedSettings != null) return;
        _preparedSettings = new SettingsForm(_userSettings, this);
        _ = _preparedSettings.Handle;
    }

    private void DiscardPreparedSettings()
    {
        Application.Idle -= PrepareSettingsOnIdle;
        _preparedSettings?.Dispose();
        _preparedSettings = null;
    }

    private void SettingsButton_Click(object? sender, EventArgs e)
    {
        Application.Idle -= PrepareSettingsOnIdle;
        if (_preparedSettings != null &&
            (_preparedSettings.FormBorderStyle == FormBorderStyle.FixedDialog) != SystemInformation.HighContrast)
            DiscardPreparedSettings();

        using SettingsForm settingsForm = _preparedSettings ?? new SettingsForm(_userSettings, this);
        _preparedSettings = null;
        if (settingsForm.ShowDialog(this) == DialogResult.OK)
            ApplySettings(settingsForm);
        QueueSettingsPreparation();
    }

    private string? SelectFolder(string description, string? initialDirectory = null)
    {
        using var dialog = new FolderBrowserDialog { Description = description, UseDescriptionForTitle = true };
        if (initialDirectory is not null) dialog.InitialDirectory = initialDirectory;
        return dialog.ShowDialog(this) == DialogResult.OK ? Path.GetFullPath(dialog.SelectedPath) : null;
    }

    private async Task ChooseGameFolderAsync(string? folder, bool forReuse)
    {
        if (IsDisposed || Disposing || _isRunning) return;
        if (forReuse)
        {
            if (!_userSettings.ReuseGameFiles) return;
            try { SelectReuseSource(folder); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            {
                ShowError(error.Message);
            }
        }
        else if (folder is not null && !_downloadAllFilesRadioButton.Checked)
            await SelectInstallationAsync(folder, manual: true);
    }

    private void SelectDestinationButton_Click(object? sender, EventArgs e)
    {
        if (!_downloadAllFilesRadioButton.Checked)
        {
            ShowGameFolders(_selectDestinationButton, forReuse: false);
            return;
        }
        var initial = Directory.Exists(_downpatchFolderTextBox.Text) ? _downpatchFolderTextBox.Text : GetAppWorkingFolder();
        var path = SelectFolder(L("DownloadFolder"), initial);
        if (path is null) return;
        _downpatchFolderTextBox.Text = path;
        WriteLog($"Download folder: {_downpatchFolderTextBox.Text}");
    }

    // Menu previews are short lived and never used for download or installation checks.
    private Task<LocalCopy[]>? _folderMenuLookup;
    private long _folderMenuLookupStarted;

    private async void ShowGameFolders(Button picker, bool forReuse)
    {
        if (_readingFolders || _isRunning || !picker.Enabled) return;
        var menu = CreateFolderMenu(forReuse);
        menu.Closed += (_, _) => { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(menu.Dispose)); else menu.Dispose(); };
        menu.Show(picker, new Point(picker.Width, picker.Height), ToolStripDropDownDirection.BelowLeft);

        // Paint paths before starting any Steam discovery or executable hashing.
        if (!menu.Visible) return;
        var lookup = _folderMenuLookup;
        if (lookup is null || lookup.IsCompleted && Environment.TickCount64 - _folderMenuLookupStarted >= 30_000)
        {
            _folderMenuLookupStarted = Environment.TickCount64;
            lookup = _folderMenuLookup = ReadCopiesAsync();
        }
        try
        {
            var copies = await lookup;
            if (IsDisposed || Disposing || _isRunning || _readingFolders || lookup != _folderMenuLookup) return;
            _discoveredFolders = copies.Select(c => c.Folder).ToArray();
            UpdateReuseSource();
            if (!menu.IsDisposed && menu.Visible) UpdateFolderItems(menu, forReuse, copies);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            if (lookup == _folderMenuLookup) _folderMenuLookup = null;
            if (!IsDisposed && !Disposing) WriteLog(error.Message);
        }
    }

    private ContextMenuStrip CreateFolderMenu(bool forReuse)
    {
        string? selected = forReuse ? _reuseSourceFolder : _doomRootFolder;
        var menu = new ContextMenuStrip { Font = Font, ShowImageMargin = false, ShowCheckMargin = true };
        if (!SystemInformation.HighContrast)
        {
            var palette = GetThemePalette(_targetDarkTheme);
            menu.BackColor = palette.InputBack;
            menu.ForeColor = palette.InputFore;
            menu.Renderer = new FolderMenuRenderer(palette);
        }
        if (forReuse)
        {
            var automatic = new ToolStripMenuItem(L("AutoReuse")) { Checked = selected is null };
            automatic.Click += async (_, _) => await ChooseGameFolderAsync(null, forReuse: true);
            menu.Items.Add(automatic);
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Items.Add(L("BrowseGameFolder"), null, async (_, _) =>
        {
            var path = SelectFolder(L(forReuse ? "ReuseFilesFrom" : "SelectGameFolder"), selected ?? "");
            if (path is not null) await ChooseGameFolderAsync(path, forReuse);
        });
        var snapshot = _folderMenuLookup is { IsCompletedSuccessfully: true } cached ? cached.Result : [];
        var paths = _discoveredFolders.Concat(_sessionFolders).Append(selected ?? "")
            .Where(p => p.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase);
        UpdateFolderItems(menu, forReuse, paths.Select(path => new LocalCopy(path,
            snapshot.FirstOrDefault(c => string.Equals(c.Folder, path, StringComparison.OrdinalIgnoreCase))?.Version ??
            (string.Equals(path, _doomRootFolder, StringComparison.OrdinalIgnoreCase) ? _installedVersion : null))), pending: true);
        return menu;
    }

    private void UpdateFolderItems(ContextMenuStrip menu, bool forReuse, IEnumerable<LocalCopy> copies, bool pending = false)
    {
        string? selected = forReuse ? _reuseSourceFolder : _doomRootFolder;
        var entries = menu.Items.OfType<ToolStripMenuItem>().Where(i => i.Tag is string)
            .ToDictionary(i => (string)i.Tag!, StringComparer.OrdinalIgnoreCase);
        menu.SuspendLayout();
        try
        {
            foreach (var copy in copies)
            {
                if (!entries.TryGetValue(copy.Folder, out var item))
                {
                    if (entries.Count == 0) menu.Items.Add(new ToolStripSeparator());
                    item = new ToolStripMenuItem(copy.Folder.Replace("&", "&&")) { Tag = copy.Folder };
                    item.Click += async (_, _) => await ChooseGameFolderAsync(copy.Folder, forReuse);
                    menu.Items.Add(item);
                    entries.Add(copy.Folder, item);
                }
                item.Checked = string.Equals(selected, copy.Folder, StringComparison.OrdinalIgnoreCase);
                item.ShortcutKeyDisplayString = copy.Version?.DisplayName ?? (pending ? "…" : L("UnknownVersion"));
            }
        }
        finally { menu.ResumeLayout(); }
    }

    // Returns true when the user has opened an installation or cancelled the operation.
    private bool OfferExistingCopies(IEnumerable<LocalCopy> copies, DownpatchVersion target)
    {
        var candidates = copies.Where(c => c.Version?.ManifestIds.SequenceEqual(target.ManifestIds) == true)
            .Select(c => c.Folder).ToList();
        while (BuildExistingCopyPage(target.DisplayName, candidates) is { } page)
        {
            var chosen = TaskDialog.ShowDialog(this, page);
            if (chosen.Tag is not string path) return chosen.Tag is not true;
            // Only hash the copy the user wants to open. Never sign in or modify files here.
            var result = Dialogs.ShowProgress(this, _userSettings.Language, _isDarkTheme,
                (progress, token) => Task.Run(async () =>
                {
                    var cache = new SteamManifestCache(SteamManifestCache.DefaultRoot,
                        SteamManifestCache.FindExistingFolders(path, path), null);
                    await GameDownloadOperation.VerifyExistingCopyAsync(path, target.ManifestIds, cache, token,
                        (index, total, _) => progress.Report(new("CheckingCopy", (index - 1) * 100 / total)));
                }, token), out var error, operationKey: "CheckingCopy");
            if (result == DialogResult.Cancel) return true;
            if (result == DialogResult.OK)
            {
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true })?.Dispose();
                return true;
            }
            WriteLog($"Could not verify {path}: {error?.Message}");
            Dialogs.ShowError(this, L("CopyVerificationFailed") + Environment.NewLine + error?.Message);
            candidates.Remove(path);
            if (candidates.Count == 0) return true;
        }
        return false;
    }

    private TaskDialogPage? BuildExistingCopyPage(string version, IEnumerable<string> folders)
    {
        var page = new TaskDialogPage
        {
            Caption = "EternalDownpatcher",
            Heading = LF("FoundTarget", version),
            AllowCancel = true,
            SizeToContent = true
        };
        foreach (var folder in folders)
            page.Buttons.Add(new TaskDialogCommandLinkButton(L("OpenExisting"), folder) { Tag = folder });
        if (page.Buttons.Count == 0) return null;
        page.Buttons.Add(new TaskDialogCommandLinkButton(L("CreateSeparate")) { Tag = true });
        page.Buttons.Add(TaskDialogButton.Cancel);
        return page;
    }

    private bool ConfirmRestore(string backupFolder, string targetFolder, bool legacy)
    {
        string message = $"Restore this backup into DOOM Eternal folder?\n\nBackup:\n{backupFolder}\n\nTarget:\n{targetFolder}";
        if (legacy) message += "\n\n" + L("LegacyBackupWarning");
        return MessageBox.Show(this, message, "Restore backup", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    private void ShowCompletion(string message, string? warning = null)
    {
        if (warning is not null) WriteLog(warning);
        WriteLog(message);
        Dialogs.ShowInformation(this, warning is null ? message : message + "\n\n" + warning);
    }

    private bool ConfirmCreateFolder() =>
        MessageBox.Show(this, L("DownloadFolderDoesNotExistCreate"), L("CreateDownloadFolder"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    private bool ConfirmDownload(DownpatchVersion version, bool standalone, bool createBackup, bool upgrade) =>
        MessageBox.Show(this, GetDownloadConfirmation(version, standalone, createBackup),
            standalone ? L("DownloadAllFiles") : upgrade ? L("Upgrade") : "Start downpatch",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    private string GetDownloadConfirmation(DownpatchVersion version, bool standalone, bool createBackup)
    {
        string source = _userSettings.ReuseGameFiles && _reuseSourceFolder is not null
            ? LF("ReuseFrom", _reuseSourceFolder) + "\n" : "";
        if (standalone)
            return source + L("DownloadFolder") + "\n" + _downpatchFolderTextBox.Text.Trim() + "\n\n" + L("StandaloneDownloadConfirmation");
        string notice = L("ManifestPreparationNotice");
        if (_installedVersion is not null)
            notice = LF("VersionChange", _installedVersion.DisplayName, version.DisplayName) + "\n\n" + notice;
        notice += "\n\n" + source + L(_upgradeRadioButton.Checked ? "UpgradeFolder" : "DownpatchFolder") + "\n" + _doomRootFolder;
        if (!createBackup)
        {
            return notice + "\n\n" + LF("NoBackupConfirmation", version.DisplayName);
        }
        return notice + "\n\n" + L("BackupPatchConfirmation");
    }

    private void OfferFullDownloadForUnknownVersion()
    {
        string message = LF("UnknownVersionRecovery", _installedExecutableSize?.ToString() ?? "?", _versions.LastOrDefault()?.DisplayName ?? "?");
        WriteLog(message.Replace("\n", " "));
        if (MessageBox.Show(this, message, "EternalDownpatcher", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            _downloadAllFilesRadioButton.Checked = true;
    }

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
}

#endregion

#region Settings

public sealed class SettingsForm : Form
{
    #region Window


    private sealed class ContentPanel : Panel
    {
        internal ContentPanel() => DoubleBuffered = true;
    }

    private readonly FlatCheckedListBox _excludedDrivesList = new()
    {
        CheckOnClick = true,
        IntegralHeight = false,
        Height = 80,
        Anchor = AnchorStyles.Left | AnchorStyles.Right
    };

    public string[] ExcludedDrives =>
        _excludedDrivesList.CheckedItems.Cast<string>().ToArray();

    private static bool AnimateSettings => SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast;
    private readonly System.Windows.Forms.Timer _motionTimer = new() { Interval = 15 };
    private readonly PageBlend _pageBlend = new();
    private long _windowMotionStarted, _pageStarted;
    private double _fadeFrom;
    private int _motionOffset, _offsetFrom, _travel;
    private DialogResult _pendingResult;
    private bool _finishClose;

    private sealed class PageBlend : Control
    {
        internal Bitmap? Previous, Current;
        internal float Progress;

        internal PageBlend()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = false;
            Visible = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) { m.Result = -1; return; } // Pass mouse hits through to the page.
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Previous == null) return;
            e.Graphics.DrawImageUnscaled(Previous, Point.Empty);
            if (Current == null || Progress <= 0) return;
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = Progress });
            e.Graphics.DrawImage(Current, ClientRectangle, 0, 0, Current.Width, Current.Height, GraphicsUnit.Pixel, attributes);
        }

        internal void Hold(Bitmap frame)
        {
            Previous?.Dispose();
            Current?.Dispose();
            Previous = frame;
            Current = null;
            Progress = 0;
            BringToFront();
            Visible = true;
            Refresh();
        }

        internal void Clear()
        {
            Visible = false;
            Previous?.Dispose();
            Current?.Dispose();
            Previous = Current = null;
        }
    }

    private bool _animateOpening;

    protected override void OnLoad(EventArgs e)
    {
        _animateOpening = Opacity == 1 && WindowMotion.Enabled;
        if (_animateOpening) Opacity = 0;
        base.OnLoad(e);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_animateOpening || IsDisposed || !Visible || _pendingResult != DialogResult.None) return;
        _windowMotionStarted = Stopwatch.GetTimestamp();
        _travel = Math.Clamp(Screen.FromControl(this).WorkingArea.Bottom - Bottom, 0, LogicalToDeviceUnits(8));
        _offsetFrom = _travel;
        SetMotionOffset(_offsetFrom);
        Opacity = _fadeFrom = 0.08;
        _motionTimer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_animateOpening && !_finishClose && Visible &&
            e.CloseReason is CloseReason.UserClosing or CloseReason.None)
        {
            if (_pendingResult == DialogResult.None)
            {
                _pendingResult = DialogResult == DialogResult.None ? DialogResult.Cancel : DialogResult;
                _fadeFrom = Opacity;
                _offsetFrom = _motionOffset;
                _windowMotionStarted = Stopwatch.GetTimestamp();
                _motionTimer.Start();
            }
            DialogResult = DialogResult.None;
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
        if (e.Cancel && _finishClose)
        {
            _finishClose = false;
            SetMotionOffset(0);
            Opacity = 1;
        }
    }

    private void SetMotionOffset(int offset)
    {
        if (offset == _motionOffset) return;
        Top += offset - _motionOffset;
        _motionOffset = offset;
    }

    private static float MotionProgress(long start)
    {
        double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 145);
        return (float)(1 - Math.Pow(1 - t, 3));
    }

    private void AdvanceMotion(object? sender, EventArgs e)
    {
        if (_windowMotionStarted != 0)
        {
            bool closing = _pendingResult != DialogResult.None;
            double progress = closing
                ? Math.Pow(Math.Min(1, Stopwatch.GetElapsedTime(_windowMotionStarted).TotalMilliseconds / 120), 2)
                : WindowMotion.OpenProgress(_windowMotionStarted);
            int targetOffset = closing ? _travel / 2 : 0;
            SetMotionOffset(_offsetFrom + (int)Math.Round((targetOffset - _offsetFrom) * progress));
            Opacity = _fadeFrom + ((closing ? 0 : 1) - _fadeFrom) * progress;
            if (progress >= 1)
            {
                _windowMotionStarted = 0;
                if (_pendingResult != DialogResult.None)
                {
                    _motionTimer.Stop();
                    _finishClose = true;
                    DialogResult = _pendingResult;
                    _pendingResult = DialogResult.None;
                    Close();
                    return;
                }
            }
        }
        if (_pageBlend.Visible)
        {
            _pageBlend.Progress = MotionProgress(_pageStarted);
            if (_pageBlend.Progress >= 1) _pageBlend.Clear();
            else _pageBlend.Invalidate();
        }
        if (_windowMotionStarted == 0 && !_pageBlend.Visible) _motionTimer.Stop();
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint PrintSettingsControl(nint window, uint message, nint dc, nint flags);

    private static Bitmap CapturePage(Control surface)
    {
        var frame = new Bitmap(surface.Width, surface.Height);
        using var graphics = Graphics.FromImage(frame);
        nint dc = graphics.GetHdc();
        // WM_PRINT with PRF_CHECKVISIBLE: hidden tabs and conditional rows must not enter the frame.
        try { PrintSettingsControl(surface.Handle, 0x0317, dc, 0x1F); }
        finally { graphics.ReleaseHdc(dc); }
        return frame;
    }

    private readonly Panel _contentPanel = new ContentPanel();
    private sealed class SettingsPage : TableLayoutPanel
    {
        internal SettingsPage()
        {
            DoubleBuffered = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;
            ColumnCount = 1;
            BackColor = Color.Transparent;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Visible = false;
        }

        internal void AddRow(Control control, int gap = 0, int indent = 0)
        {
            control.Margin = new Padding(LogicalToDeviceUnits(indent), 0, 0, LogicalToDeviceUnits(gap));
            if (control is CheckBox) control.Height = LogicalToDeviceUnits(23);
            Controls.Add(control, 0, Controls.Count);
        }
    }

    private readonly SettingsPage _gamePage = new(), _generalPage = new(), _infoPage = new();
    private readonly Label _versionLabel = new();
    private readonly Dictionary<Control, string> _localized = new();
    private readonly Control[] _pageInputs;
    private readonly MainForm? _seasonOwner;
    private readonly CheckBox _rememberAccountCheckBox = new();
    private readonly ActionButton _generalTabButton = new();
    private readonly ActionButton _downpatchTabButton = new();
    private readonly ActionButton _infoTabButton = new();
    private readonly VersionComboBox _languageComboBox = new();
    private readonly ActionButton _captionClose = new(ButtonGlyph.Close);
    private readonly Icon _settingsIcon;
    private readonly CheckBox _createBackupCheckBox = new();
    private readonly CheckBox _autoCleanBackups = new();
    public bool AutoCleanBackups => _autoCleanBackups.Checked;
    private readonly CheckBox _reuseGameFiles = new();
    private readonly CheckBox _rememberGameFolder = new();
    private readonly CheckBox _searchAllLocalDrives = new();
    private readonly CheckBox _festiveSnow = new() { Name = "festiveSnow" };
    internal bool ShowSeasonalSnow => _festiveSnow.Checked;
    public bool ReuseGameFiles => _reuseGameFiles.Checked;
    public bool RememberGameFolder => _rememberGameFolder.Checked;
    public bool SearchAllLocalDrives => _searchAllLocalDrives.Checked;
    private readonly ActionButton _okButton = new();
    private readonly ActionButton _cancelButton = new();

    private readonly bool _darkMode;
    private readonly Font _headingFont;
    private string _currentPage = "";

    private MainForm.ThemePalette _palette;
    private Color _text;
    private Color _link;

    public string SelectedLanguage { get; private set; }
    public bool CreateBackup => _createBackupCheckBox.Checked;

    public bool RememberSteamAccount => _rememberAccountCheckBox.Checked;

    public SettingsForm(UserSettings settings) : this(settings, null) { }

    internal SettingsForm(UserSettings settings, MainForm? seasonOwner)
    {
        DoubleBuffered = true;
        _pageInputs = [_languageComboBox, _createBackupCheckBox, _autoCleanBackups, _reuseGameFiles, _searchAllLocalDrives,
            _rememberGameFolder, _rememberAccountCheckBox, _festiveSnow, _excludedDrivesList];
        _seasonOwner = seasonOwner;
        _darkMode = settings.DarkMode;
        _festiveSnow.Checked = settings.ShowSeasonalSnow;
        _rememberAccountCheckBox.Checked = settings.RememberSteamAccount;
        _rememberAccountCheckBox.AutoCheck = false;
        _rememberAccountCheckBox.Click += (_, _) =>
        {
            if (RememberSteamAccount)
                _rememberAccountCheckBox.Checked = false;
            else
                _rememberAccountCheckBox.Checked = MessageBox.Show(this, T("RememberAccountOnWarning"), T("RememberAccount"),
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK;
        };
        _createBackupCheckBox.Checked = settings.CreateBackup;
        _autoCleanBackups.Checked = settings.AutoCleanBackups;
        _reuseGameFiles.Checked = settings.ReuseGameFiles;
        _rememberGameFolder.Checked = settings.RememberGameFolder;
        _searchAllLocalDrives.Checked = settings.SearchAllLocalDrives;
        var excluded = (settings.ExcludedDrives ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string drive in DownloadedPayload.LocalDriveRoots().Concat(excluded).Distinct(StringComparer.OrdinalIgnoreCase))
            _excludedDrivesList.Items.Add(drive, excluded.Contains(drive));
        SelectedLanguage = string.IsNullOrWhiteSpace(settings.Language)
            ? "en"
            : settings.Language;

        StartPosition = FormStartPosition.CenterParent;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = SystemInformation.HighContrast ? FormBorderStyle.FixedDialog : FormBorderStyle.None;
        int captionHeight = FormBorderStyle == FormBorderStyle.None ? WindowCaption.Height : 0;
        ClientSize = new Size(400, 390 + captionHeight);
        Padding = new Padding(0, captionHeight, 0, 0);
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9F);
        _headingFont = new Font(Font, FontStyle.Bold);

        SetColors();
        Icon = _settingsIcon = MainForm.CreateSettingsIcon(SystemInformation.HighContrast ? SystemColors.WindowText : _text);
        BuildInterface();
        if (captionHeight > 0)
        {
            _captionClose.SetBounds(ClientSize.Width - 46, 0, 46, captionHeight);
            _captionClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _captionClose.TabStop = false;
            _captionClose.DialogResult = DialogResult.Cancel;
            _captionClose.Click += (_, _) => Close();
            StyleButton(_captionClose, false);
            Controls.Add(_captionClose);
        }
        Controls.Add(_pageBlend);
        _motionTimer.Tick += AdvanceMotion;
        BuildGamePage();
        BuildGeneralPage();
        ApplyLanguage();
        ShowDownpatchPage();

        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        _seasonOwner?.AttachSettingsSnow(this);
        if (_seasonOwner != null) _seasonOwner.SeasonChanged += UpdateSnowOption;
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        WindowCaption.HitTest(this, ref m, _captionClose.Left, showIcon: true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        WindowCaption.Paint(this, e.Graphics, _captionClose.Left, showIcon: true);
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        WindowGradient.Paint(e.Graphics, this, BackColor);

    private void SetColors()
    {
        var theme = MainForm.GetThemePalette(_darkMode);
        Color Shade(Color color) => MainForm.LerpColor(color, Color.Black, _darkMode ? 0.26 : 0.04);
        _palette = theme with
        {
            FormBack = Shade(theme.FormBack),
            InputBack = Shade(theme.InputBack),
            ButtonBack = Shade(theme.ButtonBack),
            AccentColor = Shade(theme.AccentColor),
            MutedTextColor = _darkMode ? theme.MutedTextColor : Shade(theme.MutedTextColor)
        };
        _text = _palette.TextColor;
        _link = _darkMode ? Color.FromArgb(77, 163, 255) : _palette.AccentColor;
    }

    private void BuildInterface()
    {
        _excludedDrivesList.BackColor = _palette.InputBack;
        _excludedDrivesList.ForeColor = _text;
        _excludedDrivesList.BorderStyle = BorderStyle.FixedSingle;

        BackColor = _palette.FormBack;
        ForeColor = _text;

        TableLayoutPanel topPanel = new()
        {
            Dock = DockStyle.Top,
            Height = 38,
            BackColor = Color.Transparent,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(12, 6, 12, 7)
        };

        _generalTabButton.Click += (_, _) => ShowGeneralPage();
        _downpatchTabButton.Click += (_, _) => ShowDownpatchPage();
        _infoTabButton.Click += (_, _) => ShowInfoPage();

        foreach (var tab in new[] { _downpatchTabButton, _generalTabButton, _infoTabButton })
        {
            topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / topPanel.ColumnCount));
            tab.Dock = DockStyle.Fill;
            tab.Margin = new Padding(2, 0, 2, 0);
            StyleButton(tab, false);
            topPanel.Controls.Add(tab);
        }

        foreach (var option in _pageInputs.OfType<CheckBox>())
        {
            option.FlatAppearance.CheckedBackColor = _palette.AccentColor;
            option.BackColor = _palette.InputBack;
            option.ForeColor = _text;
            option.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            option.FlatStyle = FlatStyle.Flat;
            option.Cursor = Cursors.Hand;
            option.Paint += (_, e) => MainForm.PaintCheckBox(option, e.Graphics, drawFocus: ShowFocusCues);
        }
        _festiveSnow.Paint += PaintFestiveSnowflake;

        Panel bottomPanel = new()
        {
            Dock = DockStyle.Bottom,
            Height = 40,
            BackColor = Color.Transparent,
            Padding = new Padding(10, 7, 10, 7)
        };

        FlowLayoutPanel buttonsPanel = new()
        {
            Dock = DockStyle.Right,
            Width = 160,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent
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

        _okButton.SetTheme(_palette, ButtonTone.Primary);
        _cancelButton.SetTheme(_palette);

        buttonsPanel.Controls.Add(_cancelButton);
        buttonsPanel.Controls.Add(_okButton);
        bottomPanel.Controls.Add(buttonsPanel);

        _contentPanel.Dock = DockStyle.Fill;
        _contentPanel.AutoScroll = true;
        _contentPanel.BackColor = Color.Transparent;
        _contentPanel.Padding = new Padding(16, 12, 16, 8);
        _contentPanel.Controls.AddRange([_gamePage, _generalPage, _infoPage]);

        Controls.Add(_contentPanel);
        Controls.Add(bottomPanel);
        Controls.Add(topPanel);
    }

    private Label PageLabel(string text, bool heading = false)
    {
        var label = new Label { AutoSize = true, BackColor = Color.Transparent, Dock = DockStyle.Fill, Text = text, ForeColor = _text, UseMnemonic = false };
        if (heading) label.Font = _headingFont;
        return label;
    }

    private Label LocalizedLabel(string key, bool heading = false)
    {
        var label = PageLabel(T(key), heading);
        _localized.Add(label, key);
        return label;
    }

    private void SelectPage(string name, SettingsPage page)
    {
        if (_currentPage == name) return;
        bool animate = Visible && IsHandleCreated && AnimateSettings && _contentPanel.Width > 0 && _contentPanel.Height > 0;
        if (animate)
        {
            _pageBlend.Bounds = _contentPanel.Bounds;
            _pageBlend.Hold(CapturePage(_pageBlend.Visible ? _pageBlend : _contentPanel));
        }
        else _pageBlend.Clear();
        _contentPanel.SuspendLayout();
        try
        {
            if (_currentPage == "info") _seasonOwner?.DetachSeason(_contentPanel);
            _currentPage = name;
            _contentPanel.AutoScrollPosition = Point.Empty;
            _gamePage.Visible = page == _gamePage;
            _generalPage.Visible = page == _generalPage;
            _infoPage.Visible = page == _infoPage;
            StyleButton(_downpatchTabButton, page == _gamePage);
            StyleButton(_generalTabButton, page == _generalPage);
            StyleButton(_infoTabButton, page == _infoPage);
        }
        finally { _contentPanel.ResumeLayout(true); }
        if (page == _infoPage) _seasonOwner?.AttachSeason(_contentPanel, _versionLabel, SelectedLanguage);
        if (animate)
        {
            _pageBlend.Current = CapturePage(_contentPanel);
            _pageStarted = Stopwatch.GetTimestamp();
            _motionTimer.Start();
        }
    }

    private void ShowDownpatchPage() => SelectPage("downpatch", _gamePage);
    private void ShowGeneralPage() => SelectPage("general", _generalPage);
    private void ShowInfoPage()
    {
        if (_infoPage.Controls.Count == 0)
        {
            InitializeSocialIcons();
            BuildInfoPage();
        }
        SelectPage("info", _infoPage);
    }

    private void BuildGeneralPage()
    {
        _localized.Add(_rememberGameFolder, "RememberGameFolder");
        _localized.Add(_rememberAccountCheckBox, "RememberAccount");
        _generalPage.AddRow(LocalizedLabel("OnStartup", heading: true), gap: 4);
        _generalPage.AddRow(_rememberGameFolder);
        _generalPage.AddRow(_rememberAccountCheckBox, gap: 14);

        _languageComboBox.Width = LogicalToDeviceUnits(175);
        _languageComboBox.Anchor = AnchorStyles.Left;
        _languageComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _languageComboBox.Font = Font;
        _languageComboBox.DrawMode = DrawMode.OwnerDrawFixed;
        _languageComboBox.ItemHeight = Font.Height + LogicalToDeviceUnits(3);
        _languageComboBox.BackColor = _palette.InputBack;
        _languageComboBox.ForeColor = _text;
        _languageComboBox.FlatStyle = FlatStyle.Flat;
        _languageComboBox.EdgeColor = MainForm.LerpColor(_palette.InputBack, _palette.InputBorder, 0.78);
        _languageComboBox.SelectionAccent = _palette.AccentColor;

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

        _generalPage.AddRow(LocalizedLabel("ApplicationLanguage", heading: true), gap: 5);
        _generalPage.AddRow(_languageComboBox, gap: 8);
        UpdateSnowOption();
    }

    private void UpdateSnowOption()
    {
        bool inSeason = _seasonOwner?.IsFestive ?? MainForm.IsFestiveDate(DateTime.Today);
        if (!inSeason) _generalPage.Controls.Remove(_festiveSnow);
        else if (_festiveSnow.Parent is null) _generalPage.AddRow(_festiveSnow);
    }

    private void PaintFestiveSnowflake(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        var state = g.Save();
        float dpi = _festiveSnow.DeviceDpi / 96f;
        g.TranslateTransform(35 * dpi, (_festiveSnow.ClientSize.Height - 1) / 2f);
        g.ScaleTransform(0.78f * dpi, 0.78f * dpi);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(_palette.MutedTextColor, 1.6f)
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

    private void BuildGamePage()
    {
        _localized.Add(_createBackupCheckBox, "BackupGameFiles");
        _localized.Add(_autoCleanBackups, "AutoCleanBackups");
        _localized.Add(_reuseGameFiles, "ReuseGameFiles");
        _localized.Add(_searchAllLocalDrives, "SearchAllLocalDrives");

        _gamePage.AddRow(LocalizedLabel("GameFiles", heading: true), gap: 4);
        _gamePage.AddRow(_createBackupCheckBox);
        AddOptionNote(_createBackupCheckBox, "BackupSettingsNote");
        _gamePage.AddRow(_autoCleanBackups, indent: 20);
        AddOptionNote(_autoCleanBackups, "AutoCleanBackupsNote", _createBackupCheckBox);
        _gamePage.AddRow(_reuseGameFiles);
        AddOptionNote(_reuseGameFiles, "ReuseNote");
        _gamePage.AddRow(_searchAllLocalDrives, indent: 20);
        var drivesLabel = LocalizedLabel("ExcludedDrives");
        drivesLabel.ForeColor = _palette.MutedTextColor;
        _gamePage.AddRow(drivesLabel, gap: 3, indent: 40);
        _excludedDrivesList.Height = Math.Clamp(_excludedDrivesList.Items.Count, 1, 4)
            * _excludedDrivesList.ItemHeight + 2 * SystemInformation.BorderSize.Height + 2;
        _gamePage.AddRow(_excludedDrivesList, gap: 7, indent: 40);

        void UpdateDriveOptions(object? sender, EventArgs e)
        {
            _gamePage.SuspendLayout();
            _searchAllLocalDrives.Enabled = _reuseGameFiles.Checked;
            bool showDrives = _reuseGameFiles.Checked && _searchAllLocalDrives.Checked;
            drivesLabel.Visible = showDrives;
            _excludedDrivesList.Visible = showDrives;
            _excludedDrivesList.Enabled = showDrives;
            _gamePage.ResumeLayout(true);
        }
        _reuseGameFiles.CheckedChanged += UpdateDriveOptions;
        _searchAllLocalDrives.CheckedChanged += UpdateDriveOptions;
        UpdateDriveOptions(null, EventArgs.Empty);
    }

    private void AddOptionNote(CheckBox option, string key, CheckBox? parentOption = null)
    {
        var note = LocalizedLabel(key);
        note.ForeColor = _palette.MutedTextColor;
        void ToggleNote(object? sender, EventArgs e)
        {
            bool available = parentOption?.Checked ?? true;
            if (parentOption is not null) option.Visible = available;
            note.Visible = available && option.Checked;
        }
        ToggleNote(null, EventArgs.Empty);
        option.CheckedChanged += ToggleNote;
        if (parentOption is not null) parentOption.CheckedChanged += ToggleNote;
        note.Disposed += (_, _) =>
        {
            option.CheckedChanged -= ToggleNote;
            if (parentOption is not null) parentOption.CheckedChanged -= ToggleNote;
        };
        _gamePage.AddRow(note, gap: 4, indent: parentOption is null ? 20 : 40);
    }

    private void BuildInfoPage()
    {
        _versionLabel.AutoSize = true;
        _versionLabel.BackColor = Color.Transparent;
        _versionLabel.Font = _headingFont;
        _versionLabel.Text = $"EternalDownpatcher {MainForm.AppVersion}";
        _infoPage.AddRow(_versionLabel, gap: 6);
        Control githubLink = CreateSocialLink("GitHub",
            "https://github.com/mrshadowq5/EternalDownpatcher",
            _githubLogo);
        _infoPage.AddRow(githubLink, gap: 4);
        _infoPage.AddRow(LocalizedLabel("HelpText"), gap: 6);

        Control mdsr = CreateSocialLink(
            "MDSR Discord",
            "https://discord.gg/dtDa9VZ",
            _discordLogo);
        _infoPage.AddRow(mdsr, gap: 3);
        // Keep the seasonal tree's corner free when the contact text wraps.
        var contact = LocalizedLabel("Contact");
        contact.MaximumSize = new Size(LogicalToDeviceUnits(305), 0);
        _infoPage.AddRow(contact);
    }

    private void LanguageComboBox_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_languageComboBox.SelectedItem is not LanguageItem item)
        {
            return;
        }

        SelectedLanguage = item.Code;
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        foreach (var (control, key) in _localized) control.Text = T(key);
        _languageComboBox.AccessibleName = T("ApplicationLanguage");
        _festiveSnow.AccessibleName = T("SeasonalSnow");
        _festiveSnow.AccessibleDescription = T("FestiveSnowDescription");
        Text = T("Settings");
        _captionClose.AccessibleName = SelectedLanguage switch { "ru" => "Закрыть", "es" => "Cerrar", _ => "Close" };
        Invalidate();
        _generalTabButton.Text = T("General");
        _downpatchTabButton.Text = T("GameFiles");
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
        button.SetTheme(_palette, active ? ButtonTone.Selected : ButtonTone.Quiet);

    private string T(string key) => UiText.Get(SelectedLanguage, key);

    private sealed record LanguageItem(string Code, string Name)
    {
        public override string ToString() => Name;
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
            Panel icon = new ContentPanel
            {
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            icon.SetBounds(0, (row.Height - iconSize) / 2, iconSize, iconSize);
            icon.Paint += (_, e) =>
            {
                var bounds = icon.ClientSize;
                float scale = Math.Min((float)bounds.Width / logo.Width, (float)bounds.Height / logo.Height);
                if (scale <= 0) return;
                int width = Math.Max(1, (int)Math.Round(logo.Width * scale));
                int height = Math.Max(1, (int)Math.Round(logo.Height * scale));
                var target = new Rectangle((bounds.Width - width) / 2, (bounds.Height - height) / 2, width, height);
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
                using var attributes = new System.Drawing.Imaging.ImageAttributes();
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                e.Graphics.DrawImage(logo, target, 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, attributes);
            };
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
        link.SetBounds(logo is null ? 0 : iconSize + LogicalToDeviceUnits(5), 0, textWidth, row.Height);
        link.LinkClicked += (_, _) => OpenLink();
        row.Controls.Add(link);
        return row;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _motionTimer.Dispose();
            _pageBlend.Clear();
        }
        if (disposing && _seasonOwner != null)
        {
            _seasonOwner.SeasonChanged -= UpdateSnowOption;
            _seasonOwner.DetachSeason(_contentPanel);
        }
        base.Dispose(disposing);
        if (disposing)
        {
            foreach (var input in _pageInputs) input.Dispose();
            _headingFont.Dispose();
            _settingsIcon.Dispose();
            _githubLogo?.Dispose();
            _discordLogo?.Dispose();
            _githubLogo = null;
            _discordLogo = null;
        }
    }

    #endregion
}

#endregion

#region Steam Guard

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

#endregion

#region Downloader updates and progress

internal sealed class DepotDownloaderProgressForm : Form
{
    private readonly CancellationTokenSource _cancellation = new();
    private bool _finished;
    internal Exception? Error { get; private set; }

    internal DepotDownloaderProgressForm(string language, bool dark,
        Func<IProgress<DepotSetupProgress>, CancellationToken, Task> operation, bool appUpdate = false, string? operationKey = null)
    {
        string T(string key) => MainForm.T(language, key);
        Text = T(operationKey ?? (appUpdate ? "AppUpdateTitle" : "DepotSetupTitle"));
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(460, 145);
        Font = new Font("Segoe UI", 9F);
        var palette = MainForm.GetThemePalette(dark);
        BackColor = dark ? Color.FromArgb(31, 34, 40) : palette.FormBack;
        ForeColor = dark ? Color.WhiteSmoke : palette.TextColor;
        Label status = new() { Text = T(operationKey ?? (appUpdate ? "AppUpdateDownload" : "DepotDownloading")), ForeColor = ForeColor };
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
            try
            {
                await operation(progress, _cancellation.Token);
                // App updates are only staged here. Cancel can still prevent the installer from starting.
                result = (appUpdate || operationKey != null) && _cancellation.IsCancellationRequested ? DialogResult.Cancel : DialogResult.OK;
            }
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
        Text = T(release.Pinned ? "DepotPinnedTitle" : "DepotUpdateTitle");
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(570, 460);
        MinimumSize = new Size(586, 499);
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9F);
        var palette = MainForm.GetThemePalette(dark);
        BackColor = dark ? Color.FromArgb(31, 34, 40) : palette.FormBack;
        ForeColor = dark ? Color.WhiteSmoke : palette.TextColor;
        Label title = new()
        {
            Text = release.Name,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = ForeColor,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        title.SetBounds(16, 16, 538, 27);
        Label details = new()
        {
            Text = string.Format(T("DepotUpdateDetails"), installed ?? T("DepotUnknownVersion"),
            release.Tag, release.Published?.ToLocalTime().ToString("g") ?? T("DepotUnknownVersion")),
            ForeColor = ForeColor,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        details.SetBounds(16, 50, 538, 67);
        TextBox notes = new()
        {
            Text = string.IsNullOrWhiteSpace(release.Notes) ? T("DepotUpdateNoNotes") :
                release.Notes.Replace("\n", Environment.NewLine),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = dark ? Color.FromArgb(21, 23, 28) : palette.InputBack,
            ForeColor = ForeColor,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
        };
        notes.SetBounds(16, 125, 538, 240);
        Label action = new()
        {
            Text = T(release.Pinned ? "DepotPinnedAction" : "DepotUpdateAction"),
            ForeColor = ForeColor,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        action.SetBounds(16, 375, 538, 34);
        LinkLabel link = new()
        {
            Text = T("DepotUpdateRelease"),
            AutoSize = true,
            LinkColor = dark ? Color.FromArgb(100, 190, 255) : palette.AccentColor,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left
        };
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

#endregion
