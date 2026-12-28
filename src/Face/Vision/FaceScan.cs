using System.Diagnostics;

namespace Face.Vision;

/// <summary>One look at the camera, from switching it on to unlocking or giving up. Only one can run at a time.</summary>
sealed class FaceScan(Task<FaceReader> reader, Func<IFrameSource> camera)
{
    static readonly SemaphoreSlim OneCamera = new(1);
    volatile bool _stop;

    /// <summary>Runs until <paramref name="onFrame"/> says it is done, <see cref="Stop"/> is called or time is up. Callbacks come from a camera thread.</summary>
    public async Task<bool> Run(Func<FaceReader, Frame, TimeSpan, bool> onFrame, TimeSpan limit)
    {
        await OneCamera.WaitAsync();
        try
        {
            if (_stop) return false;
            var r = await reader; var clock = Stopwatch.StartNew();
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var cam = camera();
            await cam.Start(f =>
            {
                if (_stop || done.Task.IsCompleted) return;
                try { if (onFrame(r, f, clock.Elapsed)) done.TrySetResult(true); }
                catch (Exception e) { Log.Write("scan", e); done.TrySetException(new CameraException("Something went wrong while looking for your face.", e)); }
            });
            var last = Task.Delay(limit);
            while (!_stop && !done.Task.IsCompleted && !last.IsCompleted) await Task.WhenAny(done.Task, last, Task.Delay(100));
            return done.Task.IsCompleted && await done.Task;
        }
        finally { OneCamera.Release(); }
    }

    public void Stop() => _stop = true;
}
