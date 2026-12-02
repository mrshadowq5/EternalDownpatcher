using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace EternalDownpatcher.WinForms;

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
        int count = Math.Clamp((int)(width * height / 2625), 1, _flakes.Length);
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

