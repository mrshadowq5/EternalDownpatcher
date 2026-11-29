using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace EternalDownpatcher.WinForms;

internal sealed class SnowOverlay : Control
{
    private const int Layered = 0x80000, MouseTransparent = 0x20, NoActivate = 0x08000000;
    private const uint ColorKey = 1, Alpha = 2;
    private static readonly Color ClearColor = Color.Magenta;
    private readonly record struct Flake(double X, double Y, double Phase, double Speed, int Sprite);
    private Flake[]? _flakes;
    private Bitmap[]? _sprites;
    private double _time;

    internal SnowOverlay()
    {
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer, true);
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

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte opacity, uint flags);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        uint key = (uint)ColorTranslator.ToWin32(ClearColor);
        // If the host cannot composite this layer, keep the controls underneath visible
        Region = SetLayeredWindowAttributes(Handle, key, 200, ColorKey | Alpha) ? null : new Region(Rectangle.Empty);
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
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(ClearColor);
        _sprites ??= [
            DrawSprite(["hi", " s"]),
            DrawSprite([" h ", "hwi", " is"]),
            DrawSprite(["  hh ", " hwwi", "hwwwi", " iwh ", "  s  "]),
            DrawSprite(["    h    ", "   hwh   ", " h  w  h ", "  whwhw  ", "   www   ",
                        "  iwiwi  ", " i  w  i ", "   iwi   ", "    i    "])
        ];
        _flakes ??= Enumerable.Range(0, 140).Select(_ =>
        {
            var random = Random.Shared;
            int roll = random.Next(100);
            int sprite = roll < 35 ? 0 : roll < 66 ? 1 : roll < 88 ? 2 : 3;
            return new Flake(random.NextDouble(), random.NextDouble(), random.NextDouble() * Math.Tau,
                16 + 7 * sprite + 9 * random.NextDouble(), sprite);
        }).ToArray();

        float scale = DeviceDpi / 96f;
        float width = ClientSize.Width / scale, height = ClientSize.Height / scale;
        if (width <= 0 || height <= 0) return;
        int count = Math.Clamp((int)(width * height / 4500), 1, _flakes.Length);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        for (int i = 0; i < count; i++)
        {
            var flake = _flakes[i];
            var sprite = _sprites[flake.Sprite];
            double sway = Math.Sin(_time * 0.75 + flake.Phase) * (4 + flake.Sprite * 2);
            double span = width + sprite.Width;
            double x = (flake.X * span + _time * (4 + flake.Sprite) + sway + span) % span - sprite.Width;
            double y = (flake.Y * (height + sprite.Height) + _time * flake.Speed) % (height + sprite.Height) - sprite.Height;
            var bounds = new Rectangle((int)Math.Round(x * scale), (int)Math.Round(y * scale),
                (int)Math.Round(sprite.Width * scale), (int)Math.Round(sprite.Height * scale));
            g.DrawImage(sprite, bounds, 0, 0, sprite.Width, sprite.Height, GraphicsUnit.Pixel);
        }
    }

    private static Bitmap DrawSprite(string[] rows)
    {
        var sprite = new Bitmap(rows[0].Length, rows.Length);
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
                sprite.SetPixel(x, y, rows[y][x] switch
                {
                    'w' => Color.White,
                    'h' => Color.FromArgb(231, 243, 250),
                    'i' => Color.FromArgb(187, 212, 230),
                    's' => Color.FromArgb(150, 182, 207),
                    _ => Color.Transparent
                });
        }
        return sprite;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _sprites != null)
        {
            foreach (var sprite in _sprites) sprite.Dispose();
            _sprites = null;
        }
        base.Dispose(disposing);
    }
}
