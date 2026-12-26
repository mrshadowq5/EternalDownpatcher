using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace EternalDownpatcher.WinForms;

internal sealed class FolderMenuRenderer(MainForm.ThemePalette palette) : ToolStripRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) =>
        e.Graphics.Clear(palette.InputBack);

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(palette.InputBorder);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed) return;
        using var brush = new SolidBrush(e.Item.Pressed ? palette.ButtonDown : palette.ButtonHover);
        e.Graphics.FillRectangle(brush, 2, 0, e.Item.Width - 4, e.Item.Height);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? palette.InputFore : palette.MutedTextColor;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(palette.InputBorder);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(pen, 6, y, e.Item.Width - 6, y);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        float scale = r.Width / 16f;
        using var pen = new Pen(palette.InputFore, Math.Max(1.5f, 1.8f * scale));
        var state = e.Graphics.Save();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawLines(pen, new PointF[] {
            new(r.Left + 3 * scale, r.Top + 8 * scale), new(r.Left + 7 * scale, r.Top + 12 * scale),
            new(r.Left + 14 * scale, r.Top + 4 * scale)
        });
        e.Graphics.Restore(state);
    }
}

internal sealed class ModePanel : Panel
{
    internal ModePanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        WindowGradient.Paint(e.Graphics, this, BackColor);
}

internal sealed class WindowGradient
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, WindowGradient> Cache = new();
    private const int TileHeight = 8;
    // Bayer thresholds distribute the fractional part of each shade over neighbouring pixels.
    private static readonly byte[] Thresholds =
    [
         0, 48, 12, 60,  3, 51, 15, 63,
        32, 16, 44, 28, 35, 19, 47, 31,
         8, 56,  4, 52, 11, 59,  7, 55,
        40, 24, 36, 20, 43, 27, 39, 23,
         2, 50, 14, 62,  1, 49, 13, 61,
        34, 18, 46, 30, 33, 17, 45, 29,
        10, 58,  6, 54,  9, 57,  5, 53,
        42, 26, 38, 22, 41, 25, 37, 21
    ];

    private Bitmap? _tile;
    private Color _left, _right;
    private static readonly Color DarkBase = MainForm.GetThemePalette(true).FormBack;
    private static readonly Color LightBase = MainForm.GetThemePalette(false).FormBack;
    private static readonly Color DarkLeft = MainForm.LerpColor(DarkBase, Color.Black, 0.09);
    private static readonly Color DarkRight = Color.FromArgb(DarkBase.R + 10, DarkBase.G + 10, DarkBase.B + 10);
    private static readonly Color LightShade = MainForm.LerpColor(LightBase, Color.Black, 0.045);
    private static readonly Color LightTint = MainForm.LerpColor(LightBase, Color.White, 0.55);

    private WindowGradient(Form window) => window.Disposed += (_, _) => _tile?.Dispose();

    internal static void Paint(Graphics graphics, Control control, Color fallback)
    {
        var window = control.FindForm();
        if (window is not (MainForm or SettingsForm))
        {
            using var solid = new SolidBrush(fallback);
            graphics.FillRectangle(solid, control.ClientRectangle);
            return;
        }

        Point offset = Point.Empty;
        for (Control? child = control; child != null && child != window; child = child.Parent)
            offset.Offset(child.Left, child.Top);

        var cache = Cache.GetValue(window, static owner => new WindowGradient(owner));
        Color left, right;
        if (window is MainForm main)
        {
            left = MainForm.LerpColor(DarkLeft, LightTint, main.LightThemeMix);
            right = MainForm.LerpColor(DarkRight, LightShade, main.LightThemeMix);
        }
        else
        {
            Color basis = window.BackColor;
            bool light = basis.GetBrightness() > 0.5f;
            left = MainForm.LerpColor(basis, Color.Black, light ? 0.04 : 0.035);
            int lift = light ? 17 : 9;
            right = Color.FromArgb(Math.Min(255, basis.R + lift), Math.Min(255, basis.G + lift), Math.Min(255, basis.B + lift));
        }
        using var brush = new TextureBrush(cache.GetTile(Math.Max(1, window.ClientSize.Width), left, right));
        brush.TranslateTransform(-offset.X, -offset.Y);
        graphics.FillRectangle(brush, control.ClientRectangle);
    }

    private Bitmap GetTile(int width, Color start, Color end)
    {
        if (_tile?.Width == width && _left == start && _right == end) return _tile;
        int[] pixels = new int[width * TileHeight];
        for (int x = 0; x < width; x++)
        {
            double t = (double)x / Math.Max(1, width - 1);
            double red = start.R + t * (end.R - start.R);
            double green = start.G + t * (end.G - start.G);
            double blue = start.B + t * (end.B - start.B);
            for (int y = 0; y < TileHeight; y++)
            {
                double threshold = (Thresholds[y * TileHeight + x % TileHeight] + 0.5) / Thresholds.Length;
                pixels[y * width + x] = Color.FromArgb((int)(red + threshold), (int)(green + threshold),
                    (int)(blue + threshold)).ToArgb();
            }
        }

        var tile = new Bitmap(width, TileHeight, PixelFormat.Format32bppPArgb);
        var data = tile.LockBits(new Rectangle(0, 0, width, TileHeight), ImageLockMode.WriteOnly, tile.PixelFormat);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { tile.UnlockBits(data); }
        _tile?.Dispose();
        _tile = tile;
        _left = start;
        _right = end;
        return tile;
    }
}

internal static class WindowMotion
{
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool ReadSystemParameter(uint action, uint parameter, out int value, uint flags);

    internal static bool Enabled => !SystemInformation.HighContrast &&
        ReadSystemParameter(0x1042, 0, out int enabled, 0) && enabled != 0; // SPI_GETCLIENTAREAANIMATION

    internal static double OpenProgress(long start)
    {
        double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 190);
        return 1 - Math.Pow(1 - t, 3);
    }
}

internal static class WindowCaption
{
    internal const int Height = 30;

    internal static void HitTest(Form form, ref Message m, int right, bool showIcon)
    {
        if (m.Msg != 0x0084 || m.Result != 1 || form.FormBorderStyle != FormBorderStyle.None) return; // WM_NCHITTEST, HTCLIENT
        long coordinates = m.LParam.ToInt64();
        var point = form.PointToClient(new Point((short)coordinates, (short)(coordinates >> 16)));
        if (point.Y >= 0 && point.Y < form.LogicalToDeviceUnits(Height) && point.X < right)
            m.Result = showIcon && point.X < form.LogicalToDeviceUnits(30) ? 3 : 2; // HTSYSMENU or HTCAPTION
    }

    internal static void Paint(Form form, Graphics graphics, int right, bool showIcon)
    {
        if (form.FormBorderStyle != FormBorderStyle.None) return;
        int height = form.LogicalToDeviceUnits(Height);
        int iconSize = form.LogicalToDeviceUnits(16);
        if (showIcon && form.Icon is not null)
        {
            var bounds = new Rectangle(form.LogicalToDeviceUnits(8), (height - iconSize) / 2, iconSize, iconSize);
            if (form is SettingsForm) MainForm.PaintSettingsIcon(graphics, form.ForeColor, bounds);
            else graphics.DrawIcon(form.Icon, bounds);
        }
        var title = Rectangle.FromLTRB(form.LogicalToDeviceUnits(showIcon ? 30 : 12), 0, right, height);
        TextRenderer.DrawText(graphics, form.Text, form.Font, title, form.ForeColor, TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }
}

public sealed partial class MainForm
{
    #region Theme

    private const int CaptionHeight = WindowCaption.Height;
    private readonly ActionButton _minimizeButton = new(ButtonGlyph.Minimize);
    private readonly ActionButton _closeButton = new(ButtonGlyph.Close);
    private bool UsesThemedCaption => FormBorderStyle == FormBorderStyle.None;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            if (UsesThemedCaption)
                parameters.Style |= 0x00080000 | 0x00020000; // WS_SYSMENU | WS_MINIMIZEBOX
            return parameters;
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        WindowCaption.HitTest(this, ref m, _minimizeButton.Left, showIcon: true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        WindowCaption.Paint(this, e.Graphics, _minimizeButton.Left, showIcon: true);
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        WindowGradient.Paint(e.Graphics, this, BackColor);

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
        WindowGradient.Paint(graphics, checkBox, backgroundColor);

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
        _themeTransitionStartMix = LightThemeMix;
        _themeTransitionStarted = Stopwatch.GetTimestamp();
        UpdateThemeToggleHint();
        _themeToggleButton.Invalidate();
        _themeTransitionTimer.Start();
    }

    private void ThemeTransitionTimer_Tick(object? sender, EventArgs e)
    {
        double target = _targetDarkTheme ? 0 : 1;
        double durationMs = Math.Max(1, 300 * Math.Abs(target - _themeTransitionStartMix));
        double progress = Stopwatch.GetElapsedTime(_themeTransitionStarted).TotalMilliseconds / durationMs;
        if (progress >= 1)
        {
            _themeTransitionTimer.Stop();
            ApplyTheme(_targetDarkTheme);
            return;
        }

        double eased = progress * progress * (3 - 2 * progress);
        LightThemeMix = _themeTransitionStartMix + (target - _themeTransitionStartMix) * eased;
        ApplyThemePalette(LerpThemePalette(GetThemePalette(true), GetThemePalette(false), LightThemeMix), _targetDarkTheme);
    }

    internal static ThemePalette GetThemePalette(bool dark)
    {
        if (dark)
        {
            return new ThemePalette(Color.FromArgb(21, 23, 28), Color.FromArgb(235, 238, 245), Color.FromArgb(170, 176, 188), Color.FromArgb(32, 36, 43), Color.FromArgb(240, 243, 250), Color.FromArgb(74, 82, 97), Color.FromArgb(42, 47, 56), Color.FromArgb(240, 243, 250), Color.FromArgb(52, 59, 70), Color.FromArgb(35, 40, 48), Color.FromArgb(255, 107, 107), Color.FromArgb(123, 216, 143), Color.Black, Color.FromArgb(235, 235, 235), Color.FromArgb(0, 120, 215));
        }

        Color ink = Color.FromArgb(39, 49, 57);
        return new ThemePalette(
            FormBack: Color.FromArgb(229, 234, 238),
            TextColor: ink,
            MutedTextColor: Color.FromArgb(69, 79, 88),
            InputBack: Color.FromArgb(249, 251, 253),
            InputFore: ink,
            InputBorder: Color.FromArgb(167, 181, 194),
            ButtonBack: Color.FromArgb(215, 224, 232),
            ButtonFore: ink,
            ButtonHover: Color.FromArgb(203, 215, 225),
            ButtonDown: Color.FromArgb(190, 205, 217),
            ErrorColor: Color.FromArgb(143, 52, 55),
            SuccessColor: Color.FromArgb(43, 93, 71),
            LogBack: Color.FromArgb(68, 78, 87),
            LogFore: Color.FromArgb(241, 245, 248),
            AccentColor: Color.FromArgb(48, 92, 124));
    }

    private static ThemePalette LerpThemePalette(ThemePalette from, ThemePalette to, double amount)
    {
        Color Mix(Color a, Color b) => LerpColor(a, b, amount);
        return new ThemePalette(
            Mix(from.FormBack, to.FormBack), Mix(from.TextColor, to.TextColor),
            Mix(from.MutedTextColor, to.MutedTextColor), Mix(from.InputBack, to.InputBack),
            Mix(from.InputFore, to.InputFore), Mix(from.InputBorder, to.InputBorder),
            Mix(from.ButtonBack, to.ButtonBack), Mix(from.ButtonFore, to.ButtonFore),
            Mix(from.ButtonHover, to.ButtonHover), Mix(from.ButtonDown, to.ButtonDown),
            Mix(from.ErrorColor, to.ErrorColor), Mix(from.SuccessColor, to.SuccessColor),
            Mix(from.LogBack, to.LogBack), Mix(from.LogFore, to.LogFore),
            Mix(from.AccentColor, to.AccentColor));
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
        LightThemeMix = dark ? 0 : 1;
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

        ApplyVersionPickerColors(palette);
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
            else if (action == _minimizeButton || action == _closeButton || action == _copyLogButton || action == _openOutputFolderButton)
                tone = ButtonTone.Quiet;
            action.SetTheme(palette, tone, action == _startButton ? LightThemeMix : 0);
        }
        else if (control is Button button && IsToolbarIcon(button))
        {
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Cursor = Cursors.Hand;
            button.BackColor = palette.FormBack;
            button.ForeColor = palette.TextColor;
            if (button == _appUpdateButton)
                button.ForeColor = _availableAppRelease is null
                    ? LerpColor(Color.FromArgb(112, 112, 112), palette.FormBack, 0.10)
                    : palette.SuccessColor;
            button.FlatAppearance.MouseOverBackColor = LerpColor(palette.FormBack, button.ForeColor, 0.10);
            button.FlatAppearance.MouseDownBackColor = LerpColor(palette.FormBack, button.ForeColor, 0.19);
        }
        else if (control is RadioButton radioButton)
        {
            radioButton.Font = LightThemeMix < 0.5 ? _startButton.Font : Font;
            radioButton.BackColor = palette.FormBack;
            radioButton.ForeColor = palette.TextColor;
            radioButton.FlatStyle = FlatStyle.Flat;
            radioButton.FlatAppearance.CheckedBackColor = palette.AccentColor;
        }
        else if (control is Label label)
        {
            label.BackColor = Color.Transparent;
            if (label == _gameFolderStatusLabel || label == _requiredFieldsLabel)
            {
                ApplyStatusLabelColors(palette);
            }
            else if (label == _titleLabel)
            {
                label.ForeColor = LerpColor(Color.FromArgb(245, 247, 255), Color.FromArgb(20, 24, 31), LightThemeMix);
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

    private void ApplyVersionPickerColors(ThemePalette palette)
    {
        bool enabled = _versionComboBox.Enabled;
        Color muted = LerpColor(palette.FormBack, palette.TextColor, 0.65);
        _versionLabel.ForeColor = enabled ? palette.TextColor : muted;
        _versionComboBox.EdgeColor = LerpColor(palette.InputBack, palette.InputBorder, enabled ? 0.78 : 0.42);
        _versionComboBox.SelectionAccent = palette.AccentColor;
        _versionComboBox.Invalidate();
        _versionComboBox.ForeColor = enabled ? palette.InputFore : muted;
        _versionComboBox.BackColor = enabled ? palette.InputBack : LerpColor(palette.FormBack, palette.InputBack, 0.5);
    }

    private void ApplyStatusLabelColors(ThemePalette palette)
    {
        if (_isRunning && !_isRestoringBackup)
        {
            _gameFolderStatusLabel.ForeColor = palette.TextColor;
            _requiredFieldsLabel.ForeColor = _steamAccessConfirmed ? palette.SuccessColor : palette.TextColor;
            return;
        }
        _gameFolderStatusLabel.ForeColor = _isRestoringBackup ? palette.TextColor :
            (_downloadAllFilesRadioButton.Checked || IsPositiveStatus(_gameFolderStatusLabel.Text)) ? palette.SuccessColor : palette.ErrorColor;
        _requiredFieldsLabel.ForeColor = IsPositiveStatus(_requiredFieldsLabel.Text) ? palette.SuccessColor : palette.ErrorColor;
    }

    private static bool IsPositiveStatus(string text)
    {
        string value = text.ToLowerInvariant();
        return value.Contains("ready") || value.Contains("готово") || value.Contains("listo") || value.Contains("root selected") || value.Contains("папка выбрана") || value.Contains("carpeta seleccionada") || value.Contains("installed version") || value.Contains("установленная версия") || value.Contains("versión instalada");
    }

    private void ThemeToggleButton_Click(object? sender, EventArgs e)
    {
        bool newDarkMode = !_targetDarkTheme;
        _userSettings.DarkMode = newDarkMode;
        DiscardPreparedSettings();
        QueueSettingsPreparation();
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

    private static void DrawSettingsGear(Graphics g, Pen stroke)
    {
        g.DrawPolygon(stroke, SettingsOutline);
        g.DrawEllipse(stroke, -2.6f, -2.6f, 5.2f, 5.2f);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    internal static void PaintSettingsIcon(Graphics g, Color ink, Rectangle bounds)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(bounds.X + (bounds.Width - 1) / 2f, bounds.Y + (bounds.Height - 1) / 2f);
        g.ScaleTransform(bounds.Width / 19f, bounds.Height / 19f);
        using var stroke = new Pen(ink, 1.7f) { LineJoin = LineJoin.Round };
        DrawSettingsGear(g, stroke);
        g.Restore(state);
    }

    internal static Icon CreateSettingsIcon(Color ink)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
            PaintSettingsIcon(g, ink, new Rectangle(Point.Empty, bitmap.Size));
        nint handle = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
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
            button.Focused && ShowFocusCues ? ink : Color.Empty, inset: 2, backgroundOnly: !button.Enabled || !hovered);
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
            DrawSettingsGear(g, stroke);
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

    #endregion

    #region Seasonal decorations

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
            ActionButton.PaintSurface(e.Graphics, this, surface, surface, Focused && ShowFocusCues ? ink : Color.Empty, backgroundOnly: true);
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
    #endregion

}

internal sealed class SnowOverlay : Control
{
    private const int Layered = 0x80000, MouseTransparent = 0x20, NoActivate = 0x08000000;
    private readonly record struct Flake(double X, double Y, float Speed, float Diameter, int Layer);
    private Flake[]? _flakes;
    private Bitmap[]? _sprites;
    private bool _lightBackground;
    private LayeredSnowSurface? _surface;
    private double _time;

    internal SnowOverlay()
    {
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        TabStop = false;
        Visible = false;
        AccessibleRole = AccessibleRole.None;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= Layered | MouseTransparent | NoActivate;
            return parameters;
        }
    }

    internal void AttachTo(Form window)
    {
        Bounds = window.ClientRectangle;
        Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        window.Controls.Add(this);
        BringToFront();
    }

    internal void Advance(double seconds)
    {
        if (!Visible) return;
        _time += seconds;
        RenderFrame();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // Windows retains the per-pixel layer between animation frames.
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) RenderFrame();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Visible) RenderFrame();
    }

    private void RenderFrame()
    {
        if (!IsHandleCreated || !Visible || Disposing || IsDisposed || Parent is null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        if (_surface?.Size != ClientSize)
        {
            _surface?.Dispose();
            _surface = LayeredSnowSurface.TryCreate(ClientSize);
        }
        if (_surface is null) return;

        var g = _surface.Graphics;
        g.Clear(Color.Transparent);
        DrawSnow(g, ClientSize, DeviceDpi / 96f, Parent.BackColor.GetBrightness() >= .5f);
        _surface.Present(Handle);
    }

    private void DrawSnow(Graphics g, Size size, float scale, bool lightBackground)
    {
        if (_sprites is null || _lightBackground != lightBackground)
        {
            DisposeSprites();
            _lightBackground = lightBackground;
            _sprites = [DrawSprite(0, lightBackground), DrawSprite(1, lightBackground), DrawSprite(2, lightBackground)];
        }
        _flakes ??= Enumerable.Range(0, 240).Select(_ => CreateFlake(Random.Shared)).ToArray();
        float width = size.Width / scale, height = size.Height / scale;
        int count = Math.Clamp((int)(width * height / 3500), 1, _flakes.Length);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        for (int i = 0; i < count; i++)
        {
            var flake = _flakes[i];
            float diameter = flake.Diameter;
            double x = flake.X * width - diameter / 2;
            double y = Wrap(flake.Y * (height + diameter) + _time * flake.Speed, height + diameter) - diameter;
            g.DrawImage(_sprites[flake.Layer], new RectangleF((float)x * scale, (float)y * scale, diameter * scale, diameter * scale));
        }
    }

    private static double Wrap(double position, double span) => position - Math.Floor(position / span) * span;

    private static Flake CreateFlake(Random random)
    {
        int roll = random.Next(100);
        int layer = roll < 52 ? 0 : roll < 87 ? 1 : 2;
        float diameter = (layer switch { 0 => 3.8f, 1 => 6.4f, _ => 14f }) * (.8f + .45f * random.NextSingle());
        float speed = (4.5f + 2.75f * layer + 2f * random.NextSingle()) * 1.1f;
        return new(random.NextDouble(), random.NextDouble(), speed, diameter, layer);
    }

    private static Bitmap DrawSprite(int layer, bool light)
    {
        const int size = 32;
        var sprite = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        Color tint = light ? Color.FromArgb(102, 139, 173) : layer == 0 ? Color.FromArgb(179, 205, 231) : Color.FromArgb(231, 240, 249);
        int opacity = layer switch { 0 => 115, 1 => 157, _ => 119 };
        for (int y = 0; y < size; y++)
        {
            double v = (y + .5) * 2 / size - 1;
            for (int x = 0; x < size; x++)
            {
                double u = (x + .5) * 2 / size - 1;
                double radius = u * u * 1.3 + v * v;
                double falloff = Math.Max(0, 1 - radius);
                // A faint outer edge and a denser centre stay soft over both text and empty space.
                int alpha = (int)Math.Round(opacity * falloff * falloff * (.65 + .35 * falloff));
                sprite.SetPixel(x, y, Color.FromArgb(alpha, tint));
            }
        }
        return sprite;
    }

    private void DisposeSprites()
    {
        if (_sprites is null) return;
        foreach (var sprite in _sprites) sprite.Dispose();
        _sprites = null;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _surface?.Dispose();
        _surface = null;
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeSprites();
        base.Dispose(disposing);
    }
}

//GDI+ draws directly into the same premultiplied brga pixels that Windows composites
internal sealed class LayeredSnowSurface : IDisposable
{
    private readonly IntPtr _dc;
    private readonly IntPtr _dib;
    private readonly IntPtr _previousBitmap;
    private readonly Bitmap _pixels;
    internal Graphics Graphics { get; }
    internal Size Size { get; }

    private LayeredSnowSurface(Size size, IntPtr dc, IntPtr dib, IntPtr previousBitmap, IntPtr bits)
    {
        Size = size;
        _dc = dc;
        _dib = dib;
        _previousBitmap = previousBitmap;
        _pixels = new Bitmap(size.Width, size.Height, checked(size.Width * 4), PixelFormat.Format32bppPArgb, bits);
        try { Graphics = Graphics.FromImage(_pixels); }
        catch { _pixels.Dispose(); throw; }
        Graphics.PageUnit = GraphicsUnit.Pixel;
    }

    internal static LayeredSnowSurface? TryCreate(Size size)
    {
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        var header = new BitmapHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapHeader>(), Width = size.Width, Height = -size.Height,
            Planes = 1, BitCount = 32
        };
        IntPtr dib = CreateDIBSection(dc, ref header, 0, out var bits, IntPtr.Zero, 0);
        IntPtr previous = dib == IntPtr.Zero ? IntPtr.Zero : SelectObject(dc, dib);
        if (previous != IntPtr.Zero && previous != new IntPtr(-1))
        {
            try { return new LayeredSnowSurface(size, dc, dib, previous, bits); }
            catch
            {
                SelectObject(dc, previous);
                DeleteObject(dib);
                DeleteDC(dc);
                throw;
            }
        }
        if (dib != IntPtr.Zero) DeleteObject(dib);
        DeleteDC(dc);
        return null;
    }

    internal bool Present(IntPtr window)
    {
        var size = Size;
        var origin = Point.Empty;
        var blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
        Graphics.Flush(FlushIntention.Sync);
        return UpdateLayeredWindow(window, IntPtr.Zero, IntPtr.Zero, ref size, _dc, ref origin, 0, ref blend, 2);
    }

    public void Dispose()
    {
        Graphics.Dispose();
        _pixels.Dispose();
        SelectObject(_dc, _previousBitmap);
        DeleteObject(_dib);
        DeleteDC(_dc);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ColorsUsed, ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDC, IntPtr destination, ref Size size,
        IntPtr sourceDC, ref Point source, uint colorKey, ref BlendFunction blend, uint flags);
}

#region Buttons and input controls

internal enum ButtonTone { Secondary, Primary, Selected, Quiet, Danger }
internal enum ButtonGlyph { None, Copy, OpenFolder, Minimize, Close }

internal sealed class ActionButton : Button
{
    private ButtonTone _tone;
    private bool _spaceDown;
    private bool _hovered;
    private readonly System.Windows.Forms.Timer _feedbackTimer = new() { Interval = 15 };
    private double _feedback, _feedbackFrom, _feedbackTarget;
    private long _feedbackStarted;
    private readonly ButtonGlyph _glyph;

    internal ActionButton(ButtonGlyph glyph = ButtonGlyph.None)
    {
        _glyph = glyph;
        _feedbackTimer.Tick += (_, _) => Invalidate();
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
    }

    internal void SetTheme(MainForm.ThemePalette palette, ButtonTone tone = ButtonTone.Secondary, double neutralMix = 0)
    {
        _tone = tone;
        Color blue = MainForm.LerpColor(palette.AccentColor, Color.FromArgb(51, 96, 168), 0.55);
        Color fill = tone switch
        {
            ButtonTone.Primary => blue,
            ButtonTone.Danger => Color.FromArgb(167, 55, 66),
            ButtonTone.Selected => MainForm.LerpColor(palette.ButtonBack, palette.AccentColor, 0.24),
            ButtonTone.Quiet => palette.FormBack,
            _ => palette.ButtonBack
        };
        Color ink = tone is ButtonTone.Primary or ButtonTone.Danger ? Color.White : palette.ButtonFore;
        BackColor = neutralMix == 0 ? fill : MainForm.LerpColor(fill, palette.ButtonBack, neutralMix);
        ForeColor = neutralMix == 0 ? ink : MainForm.LerpColor(ink, palette.ButtonFore, neutralMix);
        FlatAppearance.BorderColor = tone switch
        {
            ButtonTone.Quiet => BackColor,
            ButtonTone.Selected => MainForm.LerpColor(BackColor, palette.AccentColor, 0.67),
            _ => MainForm.LerpColor(BackColor, ForeColor, 0.16)
        };
        FlatAppearance.MouseOverBackColor = MainForm.LerpColor(BackColor, ForeColor, 0.10);
        FlatAppearance.MouseDownBackColor = MainForm.LerpColor(BackColor, ForeColor, 0.18);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        base.OnMouseEnter(e);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        base.OnMouseLeave(e);
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) _spaceDown = true;
        base.OnKeyDown(e);
        Invalidate();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _spaceDown = false;
        base.OnKeyUp(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _spaceDown = false;
        base.OnLostFocus(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _feedbackTimer.Dispose();
        base.Dispose(disposing);
    }

    private double InteractionAmount(double target)
    {
        if (!Enabled || SystemInformation.HighContrast || !SystemInformation.IsMenuAnimationEnabled)
        {
            _feedbackTimer.Stop();
            return _feedback = _feedbackTarget = target;
        }
        if (_feedbackTimer.Enabled)
        {
            double t = Math.Min(1, Stopwatch.GetElapsedTime(_feedbackStarted).TotalMilliseconds / 120);
            _feedback = _feedbackFrom + (_feedbackTarget - _feedbackFrom) * t * t * (3 - 2 * t);
            if (t >= 1) _feedbackTimer.Stop();
        }
        if (target != _feedbackTarget)
        {
            _feedbackFrom = _feedback;
            _feedbackTarget = target;
            _feedbackStarted = Stopwatch.GetTimestamp();
            _feedbackTimer.Start();
        }
        return _feedback;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            _feedbackTimer.Stop();
            _feedback = _feedbackTarget = 0;
            _hovered = _spaceDown = false;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        bool pressed = _spaceDown || (_hovered && Capture && MouseButtons.HasFlag(MouseButtons.Left));
        double feedback = InteractionAmount(!Enabled ? 0 : pressed ? 2 : _hovered ? 1 : 0);
        Color surface = Parent?.BackColor ?? BackColor;
        Color fill = BackColor;
        Color ink = ForeColor;
        Color border = FlatAppearance.BorderColor;
        if (!Enabled)
        {
            fill = MainForm.LerpColor(surface, fill, 0.48);
            border = MainForm.LerpColor(surface, border, 0.45);
            ink = MainForm.LerpColor(surface, ink, 0.55);
        }
        else
        {
            fill = feedback <= 1
                ? MainForm.LerpColor(fill, FlatAppearance.MouseOverBackColor, feedback)
                : MainForm.LerpColor(FlatAppearance.MouseOverBackColor, FlatAppearance.MouseDownBackColor, feedback - 1);
            if (_tone == ButtonTone.Quiet && feedback < 1)
            {
                int alpha = (int)Math.Round(255 * feedback);
                fill = Color.FromArgb(alpha, fill);
                border = Color.FromArgb(alpha, border);
            }
        }

        PaintSurface(e.Graphics, this, fill, border, Focused && ShowFocusCues ? ink : Color.Empty,
            backgroundOnly: _tone == ButtonTone.Quiet && feedback == 0);
        if (_glyph != ButtonGlyph.None)
        {
            PaintGlyph(e.Graphics, ink);
            return;
        }
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        if (!UseMnemonic) flags |= TextFormatFlags.NoPrefix;
        else if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ink, flags);
    }

    private void PaintGlyph(Graphics graphics, Color ink)
    {
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        float stroke = 1.4f * scale;
        float offset = (int)MathF.Round(stroke) % 2 == 0 ? 0f : 0.5f;
        // Align the straight strokes to device pixels while keeping diagonals antialiased.
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.TranslateTransform(Width / 2 + offset, Height / 2 + offset);
        PointF At(int x, int y) => new(MathF.Round(x * scale), MathF.Round(y * scale));
        using var pen = new Pen(ink, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (_glyph == ButtonGlyph.Minimize)
            graphics.DrawLine(pen, At(-5, 0), At(5, 0));
        else if (_glyph == ButtonGlyph.Close)
        {
            graphics.DrawLine(pen, At(-4, -4), At(4, 4));
            graphics.DrawLine(pen, At(-4, 4), At(4, -4));
        }
        else if (_glyph == ButtonGlyph.Copy)
        {
            graphics.DrawLines(pen, new[] { At(-6, 3), At(-6, -7), At(2, -7) });
            graphics.DrawPolygon(pen, new[] { At(-2, -3), At(6, -3), At(6, 7), At(-2, 7) });
        }
        else
        {
            PointF[] folder = [At(7, -3), At(-1, -3), At(-3, -5), At(-7, -5), At(-7, 6), At(7, 6)];
            graphics.DrawLines(pen, folder);
            graphics.DrawLine(pen, At(0, 1), At(8, 1));
            graphics.DrawLines(pen, new[] { At(5, -2), At(8, 1), At(5, 4) });
        }
        graphics.Restore(state);
    }

    internal static void PaintSurface(Graphics graphics, Control control, Color fill, Color border, Color focus, int inset = 0, bool backgroundOnly = false)
    {
        WindowGradient.Paint(graphics, control, control.Parent?.BackColor ?? control.BackColor);
        if (backgroundOnly && focus.IsEmpty) return;
        float scale = control.DeviceDpi / 96f;
        RectangleF bounds = new(scale / 2, scale / 2, control.Width - scale, control.Height - scale);
        bounds.Inflate(-inset * scale, -inset * scale);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        SizeF radius = new(10 * scale, 10 * scale);
        path.AddRoundedRectangle(bounds, radius);
        using var brush = new SolidBrush(fill);
        using var edge = new Pen(border, scale);
        if (!backgroundOnly)
        {
            graphics.FillPath(brush, path);
            graphics.DrawPath(edge, path);
        }
        if (!focus.IsEmpty && Math.Min(bounds.Width, bounds.Height) > 6 * scale)
        {
            bounds.Inflate(-2 * scale, -2 * scale);
            path.Reset();
            path.AddRoundedRectangle(bounds, new SizeF(6 * scale, 6 * scale));
            using var ring = new Pen(focus, scale);
            graphics.DrawPath(ring, path);
        }
        graphics.Restore(state);
    }
}

internal sealed class InputFrame : Panel
{
    private readonly TextBox _editor;
    private readonly Label _label;
    private MainForm.ThemePalette _palette;

    internal InputFrame(TextBox editor, Label label)
    {
        _editor = editor;
        _label = label;
        Bounds = editor.Bounds;
        TabStop = false;
        DoubleBuffered = true;
        Cursor = Cursors.IBeam;

        editor.BorderStyle = BorderStyle.None;
        editor.AutoSize = false;
        editor.AccessibleName = label.Text;
        label.TextChanged += UpdateAccessibleName;
        editor.EnabledChanged += UpdateColors;
        editor.ReadOnlyChanged += UpdateColors;
        Controls.Add(editor);
    }

    internal void SetTheme(MainForm.ThemePalette palette)
    {
        _palette = palette;
        UpdateColors(this, EventArgs.Empty);
    }

    private void UpdateColors(object? sender, EventArgs e)
    {
        _editor.BackColor = _editor.Enabled && !_editor.ReadOnly ? _palette.InputBack :
            MainForm.LerpColor(_palette.InputBack, _palette.FormBack, 0.5);
        _editor.ForeColor = _editor.Enabled ? _palette.InputFore : _palette.MutedTextColor;
        Invalidate();
    }

    private void UpdateAccessibleName(object? sender, EventArgs e) => _editor.AccessibleName = _label.Text;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Controls.Count == 0) return;
        int inset = LogicalToDeviceUnits(6);
        int height = Math.Min(_editor.PreferredHeight, ClientSize.Height);
        _editor.SetBounds(inset, (ClientSize.Height - height) / 2, Math.Max(0, ClientSize.Width - 2 * inset), height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && _editor.CanFocus) _editor.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Color fill = _editor.BackColor;
        Color border = MainForm.LerpColor(fill, _palette.InputBorder, _editor.Enabled ? 0.78 : 0.42);
        ActionButton.PaintSurface(e.Graphics, this, fill, border, Color.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _label.TextChanged -= UpdateAccessibleName;
        base.Dispose(disposing);
    }
}

// Wheel timing follows Firefox's cubic Bezier model. Positions are in pixels, time in milliseconds.
internal sealed class WheelScrollAnimation
{
    private double _start, _previous, _oldest, _from, _to, _x1, _y1;
    internal double Duration { get; private set; }

    internal void MoveTo(double now, int from, int to, bool continuing)
    {
        double velocity = 0;
        if (continuing && now < _start + Duration)
            _from = Sample(now, out velocity);
        else
        {
            _from = from;
            (_start, _previous, _oldest) = (now - 100, now - 200, now - 300);
        }

        // Twice the mean of the three most recent wheel intervals.
        Duration = Math.Clamp((now - _oldest) * (2.0 / 3), 50, 200);
        (_start, _previous, _oldest) = (now, _start, _previous);
        _to = to;

        // Carry the current speed into the next segment, but never coast in the wrong direction.
        double slope = _to == _from ? 0 : Math.Max(0, velocity * Duration / (_to - _from));
        _x1 = 0.25 / Math.Sqrt(1 + slope * slope);
        _y1 = slope * _x1;
    }

    internal double Sample(double now, out double velocity)
    {
        velocity = 0;
        if (now >= _start + Duration) return _to;
        double time = Math.Clamp((now - _start) / Duration, 0, 1);
        // Invert the time axis of the curve with control points (x1, y1) and (0.6, 1).
        double u = time, dx = 0;
        for (int i = 0; i < 6; i++)
        {
            double v = 1 - u;
            double x = u * (3 * v * v * _x1 + 1.8 * v * u + u * u);
            dx = 3 * (v * v * _x1 + 2 * v * u * (0.6 - _x1) + 0.4 * u * u);
            if (Math.Abs(x - time) < 0.000001) break;
            u = Math.Clamp(u + (time - x) / dx, 0, 1);
        }
        double remaining = 1 - u;
        double y = u * (3 * remaining * remaining * _y1 + u * (3 - 2 * u));
        double dy = 3 * remaining * (remaining * _y1 + 2 * u * (1 - _y1));
        velocity = (_to - _from) * dy / (Duration * dx);
        return _from + (_to - _from) * y;
    }
}

internal sealed class VersionComboBox : ComboBox
{
    internal Color EdgeColor;
    internal Color SelectionAccent;

    internal VersionComboBox() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
        ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SetWindowTheme(nint window, string? theme, string? classes);

    private sealed class ChoiceList : ListBox
    {
        internal Color SelectionColor;
        private string? _theme;

        internal void RefreshScrollBar()
        {
            string? theme = SystemInformation.HighContrast ? null :
                BackColor.GetBrightness() < 0.5f ? "DarkMode_Explorer" : "Explorer";
            if (_theme != theme && SetWindowTheme(Handle, theme, null) == 0) _theme = theme;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _theme = null;
            RefreshScrollBar();
        }

        protected override bool IsInputKey(Keys keyData) =>
            (keyData & Keys.KeyCode) is Keys.Enter or Keys.Escape or Keys.F4 or Keys.Tab || base.IsInputKey(keyData);

        private readonly System.Windows.Forms.Timer _scroll = new() { Interval = 15 };
        private readonly WheelScrollAnimation _wheel = new();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private int _displayY;

        internal ChoiceList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            _scroll.Tick += (_, _) => AdvanceScroll();
        }

        internal void StopScroll() => _scroll.Stop();

        private void AdvanceScroll()
        {
            _displayY = (int)Math.Round(_wheel.Sample(_clock.Elapsed.TotalMilliseconds, out _));
            if (_displayY == TopIndex * ItemHeight) _scroll.Stop();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            const int wheel = 0x020A, verticalScroll = 0x0115, keyDown = 0x0100, leftDown = 0x0201;
            bool navigation = m.Msg == keyDown && (Keys)m.WParam is
                Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown;
            if (m.Msg is wheel or verticalScroll || navigation)
            {
                // Let Windows handle wheel deltas and scrollbar input without its synchronous per-row animation.
                int before = TopIndex;
                BeginUpdate();
                try
                {
                    base.WndProc(ref m);
                    if (m.Msg == wheel && _scroll.Enabled && TopIndex != before)
                    {
                        // A quick reversal should start from the visible row, not a queued destination.
                        int step = TopIndex - before;
                        if ((TopIndex * ItemHeight - _displayY) * step < 0)
                            TopIndex = Math.Max(0, (int)Math.Round((double)_displayY / ItemHeight) + step);
                    }
                }
                finally { EndUpdate(); }
                if (m.Msg != wheel || !WindowMotion.Enabled) _scroll.Stop();
                else if (TopIndex != before)
                {
                    _wheel.MoveTo(_clock.Elapsed.TotalMilliseconds, before * ItemHeight, TopIndex * ItemHeight, _scroll.Enabled);
                    _scroll.Start();
                    AdvanceScroll();
                }
                Invalidate();
                return;
            }
            if (_scroll.Enabled && m.Msg == leftDown)
            {
                // Keep the row under the pointer selected even during a fast scroll.
                _scroll.Stop();
                int y = (short)(m.LParam.ToInt64() >> 16);
                int index = (_displayY + y) / ItemHeight;
                BeginUpdate();
                try { TopIndex = Math.Max(0, index - y / ItemHeight); }
                finally { EndUpdate(); }
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            bool contrast = SystemInformation.HighContrast;
            g.Clear(contrast ? SystemColors.Window : BackColor);
            int height = ItemHeight;
            int selectedIndex = SelectedIndex;
            int offset = _scroll.Enabled ? _displayY : Math.Max(0, TopIndex) * height;
            int inset = LogicalToDeviceUnits(5);
            using var highlight = new SolidBrush(contrast ? SystemColors.Highlight : SelectionColor);
            for (int i = offset / height, y = i * height - offset; i < Items.Count && y < ClientSize.Height; i++, y += height)
            {
                bool selected = i == selectedIndex;
                if (selected) g.FillRectangle(highlight, 0, y, ClientSize.Width, height);
                Color ink = contrast ? (selected ? SystemColors.HighlightText : SystemColors.WindowText) : ForeColor;
                var bounds = new Rectangle(inset, y, ClientSize.Width - 2 * inset, height);
                TextRenderer.DrawText(g, GetItemText(Items[i]), Font, bounds, ink, TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _scroll.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class ChoicePopup : ToolStripDropDown
    {
        private readonly System.Windows.Forms.Timer _motion = new() { Interval = 15 };
        private long _started;
        private int _targetY, _travel;

        internal ChoicePopup()
        {
            AutoSize = false;
            Padding = new Padding(1);
            DropShadowEnabled = false;
            _motion.Tick += (_, _) =>
            {
                double progress = WindowMotion.OpenProgress(_started);
                Top = _targetY + (int)Math.Round(_travel * (1 - progress));
                Opacity = 0.08 + 0.92 * progress;
                if (progress >= 1) _motion.Stop();
            };
        }

        internal void Open(Control field)
        {
            var anchor = field.RectangleToScreen(field.ClientRectangle);
            var area = Screen.FromControl(field).WorkingArea;
            bool above = anchor.Bottom + Height > area.Bottom && anchor.Top - Height >= area.Top;
            int targetY = above ? anchor.Top - Height : anchor.Bottom;
            int space = above ? targetY - area.Top : area.Bottom - targetY - Height;
            _travel = Math.Clamp(space, 0, field.LogicalToDeviceUnits(6)) * (above ? -1 : 1);
            bool animate = WindowMotion.Enabled && SystemInformation.IsComboBoxAnimationEnabled;
            Opacity = animate ? 0.08 : 1;
            Show(field, new Point(0, targetY - anchor.Top + (animate ? _travel : 0)));
            if (!animate || !Visible) return;
            _targetY = Top - _travel;
            _started = Stopwatch.GetTimestamp();
            _motion.Start();
        }

        protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
        {
            _motion.Stop();
            base.OnClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _motion.Dispose();
            base.Dispose(disposing);
        }
    }

    private ChoicePopup? _popup;
    private ChoiceList? _choices;
    private bool _dismissedByField;

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0201: // WM_LBUTTONDOWN
            case 0x0203: // WM_LBUTTONDBLCLK
                Focus();
                if (!_dismissedByField) ShowChoices(_popup?.Visible != true);
                _dismissedByField = false;
                return;
            case 0x014F: // CB_SHOWDROPDOWN
                ShowChoices(m.WParam != 0);
                m.Result = 1;
                return;
            case 0x0157: // CB_GETDROPPEDSTATE
                m.Result = _popup?.Visible == true ? 1 : 0;
                return;
        }
        base.WndProc(ref m);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.F4 or (Keys.Alt | Keys.Down))
        {
            ShowChoices(_popup?.Visible != true);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_popup is null) Application.Idle += PrepareOnIdle;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Application.Idle -= PrepareOnIdle;
        _popup?.Close();
        base.OnHandleDestroyed(e);
    }

    private void PrepareOnIdle(object? sender, EventArgs e)
    {
        Application.Idle -= PrepareOnIdle;
        if (IsHandleCreated && !Disposing && !IsDisposed) PreparePopup();
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_choices), nameof(_popup))]
    private void PreparePopup()
    {
        if (_choices != null && _popup != null) return;
        _choices = new ChoiceList
        {
            BorderStyle = BorderStyle.None, IntegralHeight = false, Margin = Padding.Empty,
            DrawMode = DrawMode.OwnerDrawFixed
        };
        _choices.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _choices.IndexFromPoint(e.Location) >= 0)
                CommitChoice();
        };
        _choices.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Enter or Keys.Escape or Keys.F4 or Keys.Tab) &&
                !(e.Alt && e.KeyCode == Keys.Up)) return;
            e.SuppressKeyPress = true;
            if (e.KeyCode != Keys.Escape) CommitChoice();
            else CloseAndFocus();
            if (e.KeyCode == Keys.Tab)
                Parent?.SelectNextControl(this, !e.Shift, true, true, true);
        };
        var host = new ToolStripControlHost(_choices) { AutoSize = false, Padding = Padding.Empty, Margin = Padding.Empty };
        _popup = new ChoicePopup();
        _popup.Items.Add(host);
        _popup.Closing += (_, e) =>
            _dismissedByField = e.CloseReason == ToolStripDropDownCloseReason.AppClicked &&
                ClientRectangle.Contains(PointToClient(Cursor.Position));
        _popup.Closed += (_, _) =>
        {
            _choices.StopScroll();
            OnDropDownClosed(EventArgs.Empty);
        };
        _choices.Font = Font;
        _choices.BackColor = BackColor;
        _popup.AllowTransparency = true;
        _ = _popup.Handle;
        _ = _choices.Handle;
    }

    private void ShowChoices(bool show)
    {
        if (!show || !Enabled || Items.Count == 0)
        {
            _popup?.Close();
            return;
        }
        if (_popup?.Visible == true) return;
        PreparePopup();
        OnDropDown(EventArgs.Empty);
        _choices.BeginUpdate();
        try
        {
            _choices.Font = Font;
            _choices.ItemHeight = Font.Height + LogicalToDeviceUnits(3);
            _choices.SelectionColor = MainForm.LerpColor(BackColor, SelectionAccent, 0.32);
            _choices.BackColor = BackColor;
            _choices.ForeColor = ForeColor;
            _choices.AccessibleName = AccessibleName ?? "Game Version";
            _choices.Items.Clear();
            _choices.Items.AddRange(Items.Cast<object>().ToArray());
            _choices.SelectedIndex = SelectedIndex;
            _choices.TopIndex = Math.Max(0, SelectedIndex - 3);
        }
        finally { _choices.EndUpdate(); }
        _popup.BackColor = EdgeColor;
        _popup.Size = new Size(DropDownWidth, Math.Min(7, Items.Count) * _choices.ItemHeight + 2);
        _popup.Items[0].Size = new Size(_popup.Width - 2, _popup.Height - 2);
        _choices.RefreshScrollBar();
        _popup.Open(this);
        if (_popup.Visible) _choices.Focus();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) _popup?.Close();
        base.OnVisibleChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled) _popup?.Close();
        base.OnEnabledChanged(e);
    }

    private void CommitChoice()
    {
        if (_choices!.SelectedItem is { } item && Items.Contains(item))
        {
            SelectedItem = item;
            OnSelectionChangeCommitted(EventArgs.Empty);
        }
        CloseAndFocus();
    }

    private void CloseAndFocus()
    {
        _popup?.Close();
        if (CanFocus) Focus();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _popup?.Dispose();
            _popup = null;
        }
        base.Dispose(disposing);
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ActionButton.PaintSurface(e.Graphics, this, BackColor, EdgeColor, Color.Empty);
        int inset = LogicalToDeviceUnits(6);
        int center = Width - LogicalToDeviceUnits(11);
        var textBounds = Rectangle.FromLTRB(inset, 0, center - inset, Height);
        TextRenderer.DrawText(e.Graphics, GetItemText(SelectedItem), Font, textBounds, ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        float scale = DeviceDpi / 96f;
        float y = Height / 2f - scale;
        using var pen = new Pen(MainForm.LerpColor(BackColor, ForeColor, 0.72), 1.4f * scale)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawLines(pen, new PointF[] { new(center - 3 * scale, y),
            new(center, y + 3 * scale), new(center + 3 * scale, y) });
    }
}

internal sealed class FlatCheckedListBox : CheckedListBox
{
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var state = e.State & ~DrawItemState.Selected;

        base.OnDrawItem(new DrawItemEventArgs(
            e.Graphics, e.Font, e.Bounds, e.Index,
            state, ForeColor, BackColor));
    }
}

#endregion
