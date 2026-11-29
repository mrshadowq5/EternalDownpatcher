using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm
{
    private readonly Button _snowButton = new();
    private readonly HolidayTreeButton _tree = new();
    private readonly System.Windows.Forms.Timer _dateTimer = new();
    private readonly System.Windows.Forms.Timer _animationTimer = new();
    private readonly Stopwatch _frameClock = new();
    private enum Season { None, Festive, Spook }
    private Season _season;
    private bool IsFestive => _season == Season.Festive;
    private Panel? _infoPanel;
    private Label? _infoVersion;
    private readonly SnowOverlay _mainSnow = new();
    private SnowOverlay? _settingsSnow;

    private static bool IsFestiveDate(DateTime local) =>
        local is { Month: 12, Day: >= 15 } or { Month: 1, Day: <= 7 };

    private static bool IsSpookDate(DateTime local) =>
        local is { Month: 10, Day: >= 3 } or { Month: 11, Day: <= 7 };

    private void InitializeSeason()
    {
        DoubleBuffered = true;
        _snowButton.SetBounds(580, 10, 34, 28);
        _snowButton.Paint += PaintSnowflakeIcon;
        _snowButton.Visible = false;
        _snowButton.Click += (_, _) =>
        {
            if (!IsFestive) return;
            _userSettings.ShowSeasonalSnow = !_userSettings.ShowSeasonalSnow;
            if (!_saveSettings(_userSettings)) WriteLog(L("SettingsSaveFailed"));
            UpdateSeasonControls();
        };
        Controls.Add(_snowButton);
        _tree.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _tree.Cursor = Cursors.Hand;
        _tree.Click += (_, _) =>
        {
            if (!IsFestive || _infoPanel == null) return;
            _tree.Shake();
            UpdateAnimationTimer();
        };
        _mainSnow.AttachTo(this);
        _animationTimer.Tick += (_, _) => AdvanceSnowFrame();
        _dateTimer.Tick += (_, _) => RefreshSeason(DateTime.Now);
        Activated += (_, _) => RefreshSeason(DateTime.Now);
        Resize += (_, _) => UpdateAnimationTimer();
        RefreshSeason(DateTime.Now);
        _dateTimer.Start();
    }

    private static void PaintSnowflakeIcon(object? sender, PaintEventArgs e)
    {
        if (sender is not Button button) return;
        var g = e.Graphics;
        var state = g.Save();
        float scale = button.DeviceDpi / 96f;
        g.TranslateTransform((button.ClientSize.Width - 1) / 2f, (button.ClientSize.Height - 1) / 2f);
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(button.ForeColor, 1.5f)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
        };
        PointF[] fork = [new(-2.7f, -6.5f), new(0, -4), new(2.7f, -6.5f)];
        for (int arm = 0; arm < 6; arm++)
        {
            g.DrawLine(pen, 0, 0, 0, -8.5f);
            g.DrawLines(pen, fork);
            g.RotateTransform(60);
        }
        g.Restore(state);
    }

    private void RefreshSeason(DateTime now)
    {
        _dateTimer.Interval = Math.Max(1000, (int)(now.Date.AddDays(1) - now).TotalMilliseconds + 100);
        Season season = IsFestiveDate(now) ? Season.Festive :
            IsSpookDate(now) ? Season.Spook : Season.None;
        if (season == _season) return;
        _season = season;
        _tree.Settle();
        UpdateSeasonControls();
    }

    private void UpdateSeasonControls()
    {
        _snowButton.Visible = IsFestive;
        SetButtonHint(_snowButton, L(_userSettings.ShowSeasonalSnow ? "SnowOff" : "SnowOn"));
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
        panel.Controls.Add(_tree);
        Size size = panel.LogicalToDeviceUnits(new Size(56, 60));
        int inset = panel.LogicalToDeviceUnits(8);
        _tree.SetBounds(panel.ClientSize.Width - size.Width - inset, panel.ClientSize.Height - size.Height - inset,
            size.Width, size.Height);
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
        _animationTimer.Interval = _tree.Moving ? 16 : 32;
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

    private sealed class HolidayTreeButton : Button
    {
        private readonly Bitmap _sprite = DrawTree();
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

        private static Bitmap DrawTree()
        {
            string[] rows = [
                "y", "yYy", "yyYYYyy", "yYYyY", "y...y",
                "g", "gmg", "glmg", "gsmhgg", "glmrrmgg", "ddmgdddg",
                "gmlgm", "gslgYmgg", "gmlYgmbgd", "gmlYgmmbbgdg", "ddggmmdgggddd",
                "gmmmlgmg", "gssmYgmhmgd", "gmlYgmmrrgmgd", "gllgYygggmYmgmg",
                "gsmbbmYYmmggYgmgg", "gmlbbgmgghmgmYgmgd", "ddggmgddgrrggmgggddd",
                "dddgggd", "tTt", "tTt", "ooooooo", "opppppo", "oppppo", "ooooo"
            ];
            Dictionary<char, Color> colors = new()
            {
                ['d'] = Color.FromArgb(20, 60, 50), ['g'] = Color.FromArgb(28, 100, 71),
                ['m'] = Color.FromArgb(47, 143, 91), ['l'] = Color.FromArgb(100, 181, 115),
                ['s'] = Color.FromArgb(191, 223, 187), ['y'] = Color.FromArgb(225, 158, 48),
                ['Y'] = Color.FromArgb(255, 229, 132), ['r'] = Color.FromArgb(218, 60, 61),
                ['h'] = Color.FromArgb(255, 162, 135),
                ['b'] = Color.FromArgb(111, 202, 229), ['t'] = Color.FromArgb(95, 61, 44),
                ['T'] = Color.FromArgb(159, 109, 60), ['o'] = Color.FromArgb(125, 58, 44),
                ['p'] = Color.FromArgb(198, 99, 64)
            };
            var sprite = new Bitmap(rows.Max(row => row.Length), rows.Length);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] != '.') sprite.SetPixel((sprite.Width - rows[y].Length) / 2 + x, y, colors[rows[y][x]]);
            return sprite;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? BackColor);
            float scale = Math.Min(ClientSize.Width / 27f, (ClientSize.Height - 4) / (float)_sprite.Height);
            var state = e.Graphics.Save();
            e.Graphics.TranslateTransform(ClientSize.Width / 2f, ClientSize.Height - 2);
            e.Graphics.RotateTransform((float)_angle);
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(_sprite, -_sprite.Width * scale / 2, -_sprite.Height * scale, _sprite.Width * scale, _sprite.Height * scale);
            e.Graphics.Restore(state);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _sprite.Dispose();
            base.Dispose(disposing);
        }
    }
}
