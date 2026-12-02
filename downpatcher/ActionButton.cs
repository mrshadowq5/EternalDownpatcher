using System.Drawing.Drawing2D;

namespace EternalDownpatcher.WinForms;

internal enum ButtonTone { Secondary, Primary, Selected, Quiet, Danger }
internal enum ButtonGlyph { None, Copy, Folder, OpenFolder }

internal sealed class ActionButton : Button
{
    private bool _spaceDown;
    private bool _hovered;
    private readonly ButtonGlyph _glyph;

    internal ActionButton(ButtonGlyph glyph = ButtonGlyph.None)
    {
        _glyph = glyph;
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
    }

    internal void SetTheme(MainForm.ThemePalette palette, ButtonTone tone = ButtonTone.Secondary)
    {
        Color blue = MainForm.LerpColor(palette.AccentColor, Color.FromArgb(51, 96, 168), 0.55);
        BackColor = tone switch
        {
            ButtonTone.Primary => blue,
            ButtonTone.Danger => Color.FromArgb(167, 55, 66),
            ButtonTone.Selected => MainForm.LerpColor(palette.ButtonBack, palette.AccentColor, 0.24),
            ButtonTone.Quiet => palette.FormBack,
            _ => palette.ButtonBack
        };
        ForeColor = tone is ButtonTone.Primary or ButtonTone.Danger ? Color.White : palette.ButtonFore;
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

    protected override void OnPaint(PaintEventArgs e)
    {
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
        else if (_spaceDown || (_hovered && Capture && MouseButtons.HasFlag(MouseButtons.Left)))
            fill = FlatAppearance.MouseDownBackColor;
        else if (_hovered)
            fill = FlatAppearance.MouseOverBackColor;

        PaintSurface(e.Graphics, this, fill, border, Focused && ShowFocusCues ? ink : Color.Empty);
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
        graphics.TranslateTransform((Width - 1) / 2f, (Height - 1) / 2f);
        float scale = DeviceDpi / 96f;
        graphics.ScaleTransform(scale, scale);
        using var pen = new Pen(ink, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (_glyph == ButtonGlyph.Copy)
        {
            graphics.DrawRoundedRectangle(pen, new RectangleF(-2.5f, -2.5f, 9, 10), new SizeF(2, 2));
            graphics.DrawLines(pen, new PointF[] { new(-5, 4), new(-6, 4), new(-6, -6), new(2.5f, -6), new(2.5f, -5) });
        }
        else
        {
            PointF[] folder = [new(7, -1), new(7, -3.5f), new(-0.5f, -3.5f), new(-2.5f, -5.5f),
                new(-7, -5.5f), new(-7, 5.5f), new(7, 5.5f)];
            graphics.DrawLines(pen, folder);
            if (_glyph == ButtonGlyph.Folder)
                graphics.DrawLine(pen, 7, 5.5f, 7, -1);
            else
            {
                graphics.DrawLine(pen, 0, 0.75f, 8, 0.75f);
                graphics.DrawLines(pen, new PointF[] { new(5.5f, -1.75f), new(8, 0.75f), new(5.5f, 3.25f) });
            }
        }
        graphics.Restore(state);
    }

    internal static void PaintSurface(Graphics graphics, Control control, Color fill, Color border, Color focus, int inset = 0)
    {
        graphics.Clear(control.Parent?.BackColor ?? control.BackColor);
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
        graphics.FillPath(brush, path);
        graphics.DrawPath(edge, path);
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
