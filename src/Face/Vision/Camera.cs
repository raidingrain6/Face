using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;

namespace Face.Vision;

interface IFrameSource : IAsyncDisposable
{
    /// <summary>Starts sending frames. Throws <see cref="CameraException"/> with a message fit for the screen.</summary>
    Task Start(Action<Frame> onFrame);
}

sealed class CameraException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The webcam, through Windows' own camera API.</summary>
sealed class Camera(string? deviceId = null) : IFrameSource
{
    MediaCapture? _capture; MediaFrameReader? _reader; int _busy; volatile bool _stopped;

    public static async Task<List<(string Id, string Name)>> List()
    {
        try
        {
            var d = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Enumeration.DeviceClass.VideoCapture);
            return [.. d.Where(x => x.IsEnabled).Select(x => (x.Id, x.Name))];
        }
        catch (Exception) { return []; }
    }

    public async Task Start(Action<Frame> onFrame)
    {
        try
        {
            var groups = await MediaFrameSourceGroup.FindAllAsync();
            // Skip infrared cameras: they are for Windows Hello and the picture is useless here.
            var usable = groups.Select(g => (Group: g, Info: g.SourceInfos.Where(i => i.SourceKind == MediaFrameSourceKind.Color)
                               .OrderBy(i => i.MediaStreamType == MediaStreamType.VideoPreview ? 0 : i.MediaStreamType == MediaStreamType.VideoRecord ? 1 : 2).FirstOrDefault()))
                               .Where(x => x.Info != null).ToList();
            if (usable.Count == 0) throw new CameraException("No camera found.");
            var pick = usable.FirstOrDefault(x => deviceId != null && x.Info!.DeviceInformation?.Id == deviceId);
            if (pick.Group == null) pick = usable[0];

            _capture = new MediaCapture();
            async Task Open(MediaCaptureSharingMode mode) => await _capture!.InitializeAsync(new MediaCaptureInitializationSettings
            {
                SourceGroup = pick.Group, SharingMode = mode, StreamingCaptureMode = StreamingCaptureMode.Video, MemoryPreference = MediaCaptureMemoryPreference.Cpu
            });
            try { await Open(MediaCaptureSharingMode.ExclusiveControl); }
            catch (Exception e) when (e is not UnauthorizedAccessException)       // another app has the camera: share it
            {
                _capture.Dispose(); _capture = new MediaCapture();
                await Open(MediaCaptureSharingMode.SharedReadOnly);
            }
            var source = _capture.FrameSources[pick.Info!.Id];
            var format = source.SupportedFormats.Where(f => f.VideoFormat.Width is >= 480 and <= 1280)
                .OrderBy(f => Math.Abs((int)f.VideoFormat.Width - 640)).ThenByDescending(f => Fps(f) is >= 24 and <= 31).FirstOrDefault();
            if (format != null) try { await source.SetFormatAsync(format); } catch (Exception) { /* shared mode: take what is there */ }

            _reader = await _capture.CreateFrameReaderAsync(source, Windows.Media.MediaProperties.MediaEncodingSubtypes.Bgra8);
            _reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
            _reader.FrameArrived += (r, _) =>
            {
                if (_stopped || Interlocked.Exchange(ref _busy, 1) == 1) return;       // still on the last frame: skip this one
                try
                {
                    using var latest = r.TryAcquireLatestFrame();
                    using var bmp = latest?.VideoMediaFrame?.SoftwareBitmap;
                    if (bmp != null) onFrame(ToFrame(bmp));
                }
                catch (Exception e) { Log.Write("camera frame", e); }
                finally { Volatile.Write(ref _busy, 0); }
            };
            var status = await _reader.StartAsync();
            if (status != MediaFrameReaderStartStatus.Success) throw new CameraException("The camera is busy in another app.");
        }
        catch (CameraException) { throw; }
        catch (UnauthorizedAccessException e) { throw new CameraException("Windows is blocking the camera. Turn on camera access for desktop apps in Settings › Privacy.", e); }
        catch (Exception e) { throw new CameraException("The camera didn't start.", e); }
    }

    static double Fps(MediaFrameFormat f) => f.FrameRate.Denominator == 0 ? 0 : (double)f.FrameRate.Numerator / f.FrameRate.Denominator;

    static Frame ToFrame(SoftwareBitmap source)
    {
        using var copy = source.BitmapPixelFormat == BitmapPixelFormat.Bgra8 ? null : SoftwareBitmap.Convert(source, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
        var bmp = copy ?? source;
        var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
        bmp.CopyToBuffer(px.AsBuffer());
        return new Frame(px, bmp.PixelWidth, bmp.PixelHeight);
    }

    public async ValueTask DisposeAsync()
    {
        _stopped = true;
        try { if (_reader != null) { await _reader.StopAsync(); _reader.Dispose(); } } catch (Exception e) { Log.Write("camera stop", e); }
        _capture?.Dispose(); _capture = null; _reader = null;
    }
}
