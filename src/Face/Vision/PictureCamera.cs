#if DEBUG
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Face.Vision;

/// <summary>For testing without a webcam: plays a folder of pictures, in order, ten a second, over and over.</summary>
sealed class PictureCamera(string folder) : IFrameSource
{
    readonly CancellationTokenSource _stop = new();
    public Task Start(Action<Frame> onFrame)
    {
        var frames = Directory.GetFiles(folder).Where(f => f.EndsWith(".png") || f.EndsWith(".jpg")).Order().Select(Load).ToArray();
        if (frames.Length == 0) throw new CameraException("No camera found.");
        _ = Task.Run(async () => { for (int i = 0; !_stop.IsCancellationRequested; i++) { onFrame(frames[i % frames.Length]); await Task.Delay(100); } });
        return Task.CompletedTask;
    }
    public static Frame Load(string file)
    {
        var b = new FormatConvertedBitmap(BitmapFrame.Create(new Uri(Path.GetFullPath(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Bgr32, null, 0);
        var px = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(px, b.PixelWidth * 4, 0); return new Frame(px, b.PixelWidth, b.PixelHeight);
    }
    public ValueTask DisposeAsync() { _stop.Cancel(); return ValueTask.CompletedTask; }
}
#endif
