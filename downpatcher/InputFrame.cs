namespace EternalDownpatcher.WinForms;

internal sealed class InputFrame : Panel
{
    private readonly TextBox _editor;
    private readonly Label _label;
    private MainForm.ThemePalette _palette;
    private bool _hovered;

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
        editor.GotFocus += Repaint;
        editor.LostFocus += Repaint;
        editor.EnabledChanged += UpdateColors;
        editor.ReadOnlyChanged += UpdateColors;
        MouseEnter += EnterField;
        editor.MouseEnter += EnterField;
        MouseLeave += LeaveField;
        editor.MouseLeave += LeaveField;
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
    private void Repaint(object? sender, EventArgs e) => Invalidate();
    private void EnterField(object? sender, EventArgs e) { _hovered = true; Invalidate(); }
    private void LeaveField(object? sender, EventArgs e) { _hovered = false; Invalidate(); }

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
        if (_editor.Focused) border = _palette.AccentColor;
        else if (_hovered && _editor.Enabled) border = MainForm.LerpColor(border, _palette.AccentColor, 0.5);
        ActionButton.PaintSurface(e.Graphics, this, fill, border, Color.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _label.TextChanged -= UpdateAccessibleName;
        base.Dispose(disposing);
    }
}
