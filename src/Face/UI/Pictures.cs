using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Shapes;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Face.Guard;
using Face.Vision;
using Frame = Face.Vision.Frame;

namespace Face.UI;

static class Pictures
{
    public static byte[]? IconPng(string exe)
    {
        var h = new IntPtr[1];
        if (Native.PrivateExtractIconsW(exe, 0, 64, 64, h, new uint[1], 1, 0) is 0 or uint.MaxValue || h[0] == IntPtr.Zero) return null;
        try { return Png(Imaging.CreateBitmapSourceFromHIcon(h[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())); }
        catch (COMException) { return null; }
        finally { Native.DestroyIcon(h[0]); }
    }

    static byte[] Png(BitmapSource b) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var m = new MemoryStream(); e.Save(m); return m.ToArray(); }

    public static ImageSource Own { get; } = Freeze(new BitmapImage(new Uri("pack://application:,,,/Face;component/Assets/face.png")));

    /// <summary>For apps that have no icon of their own: a plain little window.</summary>
    static readonly ImageSource Blank = Drawn();
    static ImageSource Drawn()
    {
        Brush B(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));
        var d = new DrawingImage(new DrawingGroup { Children = {
            new GeometryDrawing(B(0x3A, 0x45, 0x5A), null, new RectangleGeometry(new System.Windows.Rect(2, 5, 28, 22), 4, 4)),
            new GeometryDrawing(B(0x9A, 0xA7, 0xBD), null, new RectangleGeometry(new System.Windows.Rect(2, 5, 28, 7), 3, 3)),
            new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new System.Windows.Rect(0, 0, 32, 32))) } });
        d.Freeze(); return d;
    }

    public static ImageSource Of(byte[]? png)
    {
        if (png == null) return Blank;
        try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(png); b.EndInit(); return Freeze(b); }
        catch (Exception e) when (e is NotSupportedException or FileFormatException) { return Blank; }
    }
    static ImageSource Freeze(BitmapSource b) { b.Freeze(); return b; }
}

/// <summary>Shows camera frames in a round, mirrored picture. Frames that arrive while the last one is still being drawn are dropped.</summary>
sealed class Preview(Shape target)
{
    WriteableBitmap? _bmp; int _busy;
    public void Show(Frame f)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        target.Dispatcher.BeginInvoke(() =>
        {
            if (_bmp == null || _bmp.PixelWidth != f.Width || _bmp.PixelHeight != f.Height) target.Fill = new ImageBrush(_bmp = new WriteableBitmap(f.Width, f.Height, 96, 96, PixelFormats.Bgr32, null)) { Stretch = Stretch.UniformToFill };
            _bmp.WritePixels(new Int32Rect(0, 0, f.Width, f.Height), f.Pixels, f.Stride, 0);
            Volatile.Write(ref _busy, 0);
        });
    }
    public void Clear() => target.Dispatcher.BeginInvoke(() => { target.Fill = null; _bmp = null; });
}
