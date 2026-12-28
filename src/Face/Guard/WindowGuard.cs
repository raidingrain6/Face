using System.Diagnostics;
using System.Text.Json;
using System.Windows.Threading;

namespace Face.Guard;

/// <summary>
/// Watches every window that appears. If it belongs to a locked app it is hidden at once and <see cref="Covered"/> fires,
/// so a lock card can take its place. Runs on its own thread: a busy screen never slows the lock down.
/// </summary>
sealed class WindowGuard : IDisposable
{
    sealed class Hidden { public readonly List<IntPtr> Windows = []; public WinRect? Place; public TimeSpan EmptySince = TimeSpan.MaxValue; public bool Announced; public int Refused; public TimeSpan LastAsked; }
    sealed record Remembered(long Window, uint Pid, string Path);

    readonly LockRules _rules; readonly string _memory;
    readonly Lock _one = new();
    readonly Dictionary<string, Hidden> _hidden = [];
    readonly Dictionary<string, AppIdentity> _known = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _stubborn = [], _aged = [];
    volatile LockedApp[] _apps = [];
    readonly Native.WinEvent _callback; readonly List<IntPtr> _hooks = [];
    Dispatcher? _loop;

    public event Action<LockedApp, WinRect?, bool>? Covered; // app, where it was, locked in the background? Raised on the guard's thread
    public event Action<LockedApp>? Gone;               // the app closed while it was locked
    public event Action<LockedApp>? CannotHide;         // it runs as administrator

    public WindowGuard(LockRules rules, string folder)
    {
        _rules = rules; _memory = Path.Combine(folder, "hidden.json"); _callback = OnEvent;
    }

    public static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    public void Start(IEnumerable<LockedApp> apps)
    {
        _apps = [.. apps];
        var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            _loop = Dispatcher.CurrentDispatcher;
            foreach (var (a, b) in ((uint, uint)[])[(Native.Foreground, Native.Foreground), (Native.Shown, Native.Shown), (Native.Uncloaked, Native.Uncloaked)])
                _hooks.Add(Native.SetWinEventHook(a, b, IntPtr.Zero, _callback, 0, 0, 0x0002 /* skip our own windows */));
            var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (_, _) => Safe(Sweep); timer.Start();
            Safe(Recall); Safe(Sweep); ready.Set();
            Dispatcher.Run();
            foreach (var h in _hooks) Native.UnhookWinEvent(h);
        }) { IsBackground = true, Name = "window guard", Priority = ThreadPriority.AboveNormal };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.Wait();
    }

    static void Safe(Action a) { try { a(); } catch (Exception e) { Log.Write("guard", e); } }

    /// <summary>Use a new list of locked apps. Anything taken off the list gets its windows back.</summary>
    public void SetApps(IEnumerable<LockedApp> apps)
    {
        _apps = [.. apps];
        string[] freed; lock (_one) freed = [.. _hidden.Keys.Where(k => _apps.All(a => a.Exe != k))];
        foreach (var exe in freed) GiveBack(exe, focus: false);
        _loop?.BeginInvoke(() => Safe(Sweep));
    }

    public void Unlock(LockedApp app) { _rules.Unlock(app.Exe); GiveBack(app.Exe, focus: true); }
    public void LockNow() => _loop?.BeginInvoke(() => Safe(() =>
    {
        foreach (var a in _apps) if (_rules.IsOpen(a.Exe)) _aged.Add(a.Exe);
        _rules.LockAll(); Sweep(); _aged.Clear();
    }));
    public void GiveAllBack() { string[] all; lock (_one) all = [.. _hidden.Keys]; foreach (var e in all) GiveBack(e, focus: false); }

    void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero || obj != 0 || child != 0) return;
        Safe(() =>
        {
            if (evt == Native.Foreground) { var app = AppOf(hwnd); _rules.InFront(app?.Exe); if (app != null) AskAgain(app); }
            if (Native.GetAncestor(hwnd, 2) == hwnd && Native.IsWindowVisible(hwnd)) Check(hwnd);
        });
    }

    LockedApp? AppOf(IntPtr hwnd)
    {
        var apps = _apps; if (apps.Length == 0) return null;
        var path = Native.PathOf(Native.OwnerOf(hwnd)); if (path == null) return null;
        if (!_known.TryGetValue(path, out var id))
        {
            if (_known.Count > 500) _known.Clear();
            _known[path] = id = AppIdentity.Of(path);
        }
        return LockedApp.CanLock(id.Exe) ? apps.FirstOrDefault(a => a.Is(id)) : null;
    }

    void Check(IntPtr hwnd)
    {
        if (AppOf(hwnd) is not { } app || _rules.IsOpen(app.Exe)) return;
        Native.GetWindowRect(hwnd, out var r); bool small = Native.IsIconic(hwnd);
        bool wasInFront = Native.GetForegroundWindow() is var f && f != IntPtr.Zero && AppOf(f) == app;
        Native.ShowWindowAsync(hwnd, Native.Hide);
        bool announce = false, news = false; WinRect? place;
        lock (_one)
        {
            if (!_hidden.TryGetValue(app.Exe, out var h)) _hidden[app.Exe] = h = new Hidden();
            if (!h.Windows.Contains(hwnd)) { h.Windows.Add(hwnd); news = true; }
            if (!small && r.Width > 150 && r.Height > 100 && (h.Place is not { } p || (long)r.Width * r.Height > (long)p.Width * p.Height)) { h.Place = r; }
            // Wait for a real window before showing a card: many apps also flash up tiny helper windows.
            if (!h.Announced && (h.Place != null || small)) { h.Announced = announce = true; h.LastAsked = Now; }
            place = h.Place;
        }
        if (news) Remember();
        if (announce) { bool quiet = _aged.Remove(app.Exe) && !wasInFront; Covered?.Invoke(app, place, quiet); }
    }

    /// <summary>The app is locked and its card may be put away. Opening the app again should bring the card back, but an app that keeps pushing itself forward shouldn't.</summary>
    void AskAgain(LockedApp app)
    {
        WinRect? place;
        lock (_one)
        {
            if (!_hidden.TryGetValue(app.Exe, out var h) || !h.Announced) return;
            bool pushy = Now - h.LastAsked < TimeSpan.FromSeconds(1); h.LastAsked = Now; if (pushy) return;
            place = h.Place;
        }
        Covered?.Invoke(app, place, false);
    }

    void Sweep()
    {
        var visible = new List<IntPtr>();
        Native.EnumWindows((h, _) => { if (Native.IsWindowVisible(h) && !Native.Cloaked(h)) visible.Add(h); return true; }, IntPtr.Zero);
        var onScreen = new HashSet<string>(); var perProcess = new Dictionary<uint, LockedApp?>();
        foreach (var h in visible)
        {
            uint pid = Native.OwnerOf(h);
            if (!perProcess.TryGetValue(pid, out var app)) perProcess[pid] = app = AppOf(h);
            if (app == null) continue;
            if (_rules.IsOpen(app.Exe)) { onScreen.Add(app.Exe); continue; }
            bool refuses; lock (_one) refuses = _hidden.TryGetValue(app.Exe, out var had) && had.Windows.Contains(h) && ++had.Refused >= 5;
            Check(h);
            if (refuses && _stubborn.Add(app.Exe)) CannotHide?.Invoke(app);     // hidden again and again, and still there
        }
        _rules.InFront(Native.GetForegroundWindow() is var f && f != IntPtr.Zero ? AppOf(f)?.Exe : null);
        foreach (var exe in _rules.Tick(onScreen)) if (onScreen.Contains(exe)) _aged.Add(exe);      // the next sweep hides these

        var gone = new List<LockedApp>(); bool changed = false;
        lock (_one)
            foreach (var (exe, h) in _hidden.ToArray())
            {
                changed |= h.Windows.RemoveAll(w => !Native.IsWindow(w)) > 0;
                if (h.Windows.Count > 0) { h.EmptySince = TimeSpan.MaxValue; continue; }
                if (h.EmptySince == TimeSpan.MaxValue) h.EmptySince = Now;
                if (Now - h.EmptySince < TimeSpan.FromSeconds(2.5)) continue;       // may just be going from splash screen to main window
                _hidden.Remove(exe); if (_apps.FirstOrDefault(a => a.Exe == exe) is { } app && h.Announced) gone.Add(app);
            }
        if (changed) Remember();
        foreach (var a in gone) Gone?.Invoke(a);
    }

    void GiveBack(string exe, bool focus)
    {
        IntPtr[] windows; lock (_one) { if (!_hidden.Remove(exe, out var h)) return; windows = [.. h.Windows.Where(Native.IsWindow)]; }
        _stubborn.Remove(exe);
        foreach (var w in windows)
            if (Native.ClassOf(w) is not ("#32768" or "tooltips_class32")) Native.ShowWindowAsync(w, Native.ShowNoActivate);
        if (focus && windows.Length > 0)
        {
            var main = windows.MaxBy(w => { Native.GetWindowRect(w, out var r); return Native.IsIconic(w) ? 1L : (long)r.Width * r.Height; });
            if (windows.All(Native.IsIconic)) Native.ShowWindowAsync(main, Native.Restore);
            Native.Focus(main);
        }
        Remember();
    }

    // If Face is killed while windows are hidden, the next start has to know about them, or they'd be lost.
    void Remember()
    {
        try
        {
            Remembered[] all;
            lock (_one) all = [.. _hidden.Values.SelectMany(h => h.Windows).Where(Native.IsWindow).Select(w => { uint p = Native.OwnerOf(w); return new Remembered(w, p, Native.PathOf(p) ?? ""); })];
            if (all.Length == 0) File.Delete(_memory); else File.WriteAllText(_memory, JsonSerializer.Serialize(all));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("hidden windows list", e); }
    }

    void Recall()
    {
        if (!File.Exists(_memory)) return;
        Remembered[] old; try { old = JsonSerializer.Deserialize<Remembered[]>(File.ReadAllText(_memory)) ?? []; } catch (JsonException) { old = []; }
        foreach (var m in old)
        {
            var w = (IntPtr)m.Window;
            if (!Native.IsWindow(w) || Native.IsWindowVisible(w) || Native.OwnerOf(w) != m.Pid || Native.PathOf(m.Pid) != m.Path) continue;
            if (AppOf(w) is not { } app || _rules.IsOpen(app.Exe)) { Native.ShowWindowAsync(w, Native.ShowNoActivate); continue; }
            Native.GetWindowRect(w, out var r);
            lock (_one)
            {
                if (!_hidden.TryGetValue(app.Exe, out var h)) _hidden[app.Exe] = h = new Hidden { Announced = true };
                h.Windows.Add(w);
                if (r.Width > 150 && r.Height > 100 && (h.Place is not { } q || (long)r.Width * r.Height > (long)q.Width * q.Height)) h.Place = r;
            }
        }
        (LockedApp, WinRect?)[] back; lock (_one) back = [.. _hidden.Select(h => (_apps.First(a => a.Exe == h.Key), h.Value.Place))];
        foreach (var (app, place) in back) Covered?.Invoke(app, place, true);
        Remember();
    }

    public void Dispose() => _loop?.BeginInvokeShutdown(DispatcherPriority.Send);
}
