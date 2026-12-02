using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace EternalDownpatcher.WinForms;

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

