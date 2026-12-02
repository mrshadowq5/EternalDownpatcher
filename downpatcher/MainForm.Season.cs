using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm
{
    private readonly HolidayTreeButton _tree = new();
    private readonly System.Windows.Forms.Timer _dateTimer = new();
    private readonly System.Windows.Forms.Timer _animationTimer = new() { Interval = 15 };
    private readonly Stopwatch _frameClock = new();
    private enum Season { None, Festive, Spook }
    private Season _season;
    internal bool IsFestive => _season == Season.Festive;
    internal event Action? SeasonChanged;
    private Panel? _infoPanel;
    private Label? _infoVersion;
    private readonly SnowOverlay _mainSnow = new();
    private SnowOverlay? _settingsSnow;

    internal static bool IsFestiveDate(DateTime local) =>
        local is { Month: 12, Day: >= 15 } or { Month: 1, Day: <= 7 };

    private static bool IsSpookDate(DateTime local) =>
        local is { Month: 10, Day: >= 3 } or { Month: 11, Day: <= 7 };

    private void InitializeSeason()
    {
        DoubleBuffered = true;
        _tree.Cursor = Cursors.Hand;
        _tree.Click += (_, _) =>
        {
            if (!IsFestive || _infoPanel == null) return;
            _tree.Shake();
            UpdateAnimationTimer();
        };
        _mainSnow.AttachTo(this);
        _animationTimer.Tick += (_, _) => AdvanceSnowFrame();
        _dateTimer.Tick += RefreshSeasonFromClock;
        Activated += RefreshSeasonFromClock;
        Resize += (_, _) => UpdateAnimationTimer();
        RefreshSeason(DateTime.Now);
        _dateTimer.Start();
    }

    private void RefreshSeasonFromClock(object? sender, EventArgs e) => RefreshSeason(DateTime.Now);

    private void RefreshSeason(DateTime now)
    {
        _dateTimer.Interval = Math.Max(1000, (int)(now.Date.AddDays(1) - now).TotalMilliseconds + 100);
        Season season = IsFestiveDate(now) ? Season.Festive :
            IsSpookDate(now) ? Season.Spook : Season.None;
        if (season == _season) return;
        _season = season;
        _tree.Settle();
        UpdateSeasonControls();
        SeasonChanged?.Invoke();
    }

    private void UpdateSeasonControls()
    {
        _tree.Visible = IsFestive;
        if (_infoVersion != null) _infoVersion.Text = InfoVersionText;
        bool showSnow = IsFestive && _userSettings.ShowSeasonalSnow;
        _mainSnow.Visible = showSnow;
        if (_settingsSnow != null) _settingsSnow.Visible = showSnow;
        UpdateAnimationTimer();
    }

    internal string InfoVersionText => $"EternalDownpatcher {AppVersion}" + (_season switch
    {
        Season.Spook => " (I will eat you)",
        Season.Festive => " (festive!)",
        _ => ""
    });

    internal void AttachSettingsSnow(Form settings)
    {
        var layer = new SnowOverlay();
        layer.AttachTo(settings);
        layer.Visible = IsFestive && _userSettings.ShowSeasonalSnow;
        _settingsSnow = layer;
        layer.Disposed += (_, _) =>
        {
            if (_settingsSnow == layer) _settingsSnow = null;
        };
    }

    internal void AttachSeason(Panel panel, Label version, string language)
    {
        _infoPanel = panel;
        _infoVersion = version;
        version.Text = InfoVersionText;
        _tree.Visible = IsFestive;
        SetButtonHint(_tree, T(language, "ShakeTree"));
        _tree.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        panel.Controls.Add(_tree);
        Size size = panel.LogicalToDeviceUnits(new Size(56, 60));
        int inset = panel.LogicalToDeviceUnits(8);
        _tree.SetBounds(panel.ClientSize.Width - size.Width - inset, panel.ClientSize.Height - size.Height - inset,
            size.Width, size.Height);
        _tree.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _tree.BringToFront();
    }

    internal void DetachSeason(Panel panel)
    {
        if (_infoPanel != panel) return;
        panel.Controls.Remove(_tree);
        _tree.Settle();
        _infoPanel = null;
        _infoVersion = null;
        UpdateAnimationTimer();
        panel.Invalidate();
    }

    private void UpdateAnimationTimer()
    {
        bool animate = IsFestive && WindowState != FormWindowState.Minimized && (_userSettings.ShowSeasonalSnow || _tree.Moving);
        if (animate && !_animationTimer.Enabled) _frameClock.Restart();
        _animationTimer.Enabled = animate;
    }

    private void AdvanceSnowFrame()
    {
        double seconds = Math.Min(_frameClock.Elapsed.TotalSeconds, 0.05);
        _frameClock.Restart();
        if (_tree.Moving)
        {
            _tree.Advance(seconds);
            if (!_tree.Moving) UpdateAnimationTimer();
        }
        if (!_userSettings.ShowSeasonalSnow) return;
        _mainSnow.Advance(seconds);
        _settingsSnow?.Advance(seconds);
    }

    internal static Bitmap LoadUiBitmap(string fileName)
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("EternalDownpatcher.assets." + fileName)
            ?? throw new InvalidOperationException($"Missing UI image resource: {fileName}");
        using var source = new Bitmap(stream);
        return new Bitmap(source);
    }

    private sealed class HolidayTreeButton : Button
    {
        private readonly Bitmap _sprite = LoadUiBitmap("holiday-tree.png");
        private double _angle, _velocity;
        internal bool Moving => _angle != 0 || _velocity != 0;

        internal void Shake() => _velocity = Math.Clamp(_velocity + (_angle > 0 ? -170 : 170), -240, 240);

        internal void Advance(double seconds)
        {
            _velocity -= (180 * _angle + 9 * _velocity) * seconds;
            _angle += _velocity * seconds;
            if (Math.Abs(_angle) < 0.15 && Math.Abs(_velocity) < 1.5) Settle();
            else Invalidate();
        }

        internal void Settle()
        {
            _angle = _velocity = 0;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color surface = Parent?.BackColor ?? BackColor;
            Color ink = Parent?.ForeColor ?? ForeColor;
            ActionButton.PaintSurface(e.Graphics, this, surface, surface, Focused && ShowFocusCues ? ink : Color.Empty);
            float scale = Math.Min(ClientSize.Width / 27f, (ClientSize.Height - 4) / (float)_sprite.Height);
            var state = e.Graphics.Save();
            e.Graphics.TranslateTransform(ClientSize.Width / 2f, ClientSize.Height - 2);
            e.Graphics.RotateTransform((float)_angle);
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(_sprite, -_sprite.Width * scale / 2, -_sprite.Height * scale, _sprite.Width * scale, _sprite.Height * scale);
            e.Graphics.Restore(state);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _sprite.Dispose();
            base.Dispose(disposing);
        }
    }
}
