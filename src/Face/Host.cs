using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Face.Guard;
using Face.UI;
using Face.Vision;
using Microsoft.Win32;

namespace Face;

/// <summary>Holds the running app together: what is saved, what is locked, and the cards on screen. Lives on the UI thread.</summary>
sealed class Host
{
    readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    readonly Dictionary<string, CoverWindow> _covers = [];
    public Vault Vault { get; }
    public LockRules Rules { get; } = new(() => WindowGuard.Now);
    public WindowGuard Guard { get; }
    public Task<FaceReader> Reader { get; } = Task.Run(() => new FaceReader());
    public Func<IFrameSource> NewCamera { get; set; }
    public HashSet<string> RunsAsAdmin { get; } = [];
    public event Action? Changed;

    public Host(Vault vault)
    {
        Vault = vault; NewCamera = () => new Camera(Vault.Data.CameraId);
        Guard = new WindowGuard(Rules, vault.Folder);
        Guard.Covered += (app, place, quiet) => _ui.BeginInvoke(() => Cover(app, place, quiet));
        Guard.Gone += app => _ui.BeginInvoke(() => { if (_covers.Remove(app.Exe, out var c)) c.Finish(); });
        Guard.CannotHide += app => _ui.BeginInvoke(() => { if (RunsAsAdmin.Add(app.Exe)) Changed?.Invoke(); });
        ApplyRules();
    }

    public void Start()
    {
        Guard.Start(Vault.Data.Apps);
        SystemEvents.SessionSwitch += (_, e) => { if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect) Guard.LockNow(); };
        SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == PowerModes.Suspend) Guard.LockNow(); };
    }

    /// <summary>Call after changing the list of apps or the timing.</summary>
    public void Apply()
    {
        Vault.Save(); ApplyRules(); Guard.SetApps(Vault.Data.Apps);
        foreach (var exe in _covers.Keys.Where(k => Vault.Data.Apps.All(a => a.Exe != k)).ToArray()) { _covers.Remove(exe, out var c); c!.Finish(); }
        Changed?.Invoke();
    }
    void ApplyRules() => Rules.LockAfter = Vault.Data.LockAfterMinutes < 0 ? null : TimeSpan.FromMinutes(Vault.Data.LockAfterMinutes);

    void Cover(LockedApp app, WinRect? place, bool quiet)
    {
        if (Rules.IsOpen(app.Exe)) return;                              // unlocked in the meantime
        if (_covers.TryGetValue(app.Exe, out var old)) { if (!quiet) { old.WindowState = WindowState.Normal; old.TakeFocus(); } return; }
        var c = new CoverWindow(this, $"{app.Name} (locked)", $"{app.Name} is locked", app.Name, app.Icon, place, quiet);
        _covers[app.Exe] = c;
        c.Unlocked += () => { _covers.Remove(app.Exe); Guard.Unlock(app); Changed?.Invoke(); };
        c.Show();
    }

    public void Pause(TimeSpan time)
    {
        Rules.Pause(time); Guard.GiveAllBack();
        foreach (var c in _covers.Values.ToArray()) c.Finish();
        _covers.Clear(); Changed?.Invoke();
    }

    public void Shut() { Rules.Pause(TimeSpan.FromDays(1)); Guard.GiveAllBack(); Guard.Dispose(); foreach (var c in _covers.Values.ToArray()) c.Finish(); }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool StartsWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Face") is string s && s.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase); }
        set { using var k = Registry.CurrentUser.CreateSubKey(RunKey); if (value) k.SetValue("Face", $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue("Face", false); }
    }
}
