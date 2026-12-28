using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Face.UI;
using WF = System.Windows.Forms;

namespace Face;

partial class App : Application
{
    Mutex? _single; EventWaitHandle? _open, _quit; WF.NotifyIcon? _tray; Host? _host; MainWindow? _main; Process? _watcher;
    string _folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Face"), _tag = "", _extra = "";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var a = e.Args.ToList();
        string? After(string name) => a.IndexOf(name) is >= 0 and var i && i + 1 < a.Count ? a[i + 1] : null;
#if DEBUG
        if (After("--data") is { } d) { _folder = Path.GetFullPath(d); _tag = "-" + Math.Abs(_folder.ToLowerInvariant().Aggregate(7, (h, c) => h * 31 + c)); _extra = $" --data \"{_folder}\""; }
#endif
#if DEBUG
        if (After("--pictures") is { } pics) _extra += $" --pictures \"{pics}\"";
#else
        if (!Installer.RunningInstalled && a.Count == 0) { OfferInstall(); return; }
#endif

        _single = new Mutex(true, @"Local\raidingrain6.Face" + _tag, out bool first);
        _open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\raidingrain6.Face.open" + _tag);
        _quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\raidingrain6.Face.quit" + _tag);
        if (a.Contains("--quit"))                              // used by the uninstaller: the running Face asks who's there first
        {
            if (first) { Shutdown(0); return; }
            _quit.Set();
            bool left; try { left = _single.WaitOne(TimeSpan.FromMinutes(2)); } catch (AbandonedMutexException) { left = true; }
            Shutdown(left ? 0 : 1); return;
        }
        if (a.Contains("--uninstall")) { OfferRemove(first); return; }
        if (!first) { _open.Set(); Shutdown(0); return; }

        Directory.CreateDirectory(_folder); Log.File = Path.Combine(_folder, "face.log");
        DispatcherUnhandledException += (_, x) => { Log.Write("unexpected", x.Exception); x.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => Log.Write("crash", x.ExceptionObject as Exception);
        SessionEnding += (_, _) => Leave();                    // Windows is shutting down

        _host = new Host(new Vault(_folder));
#if DEBUG
        if (After("--pictures") is { } p) _host.NewCamera = () => new Vision.PictureCamera(p);
#endif
        _host.Start(); MakeTray();
        Listen(_open, ShowMain); Listen(_quit, () => AskThen("Quit Face?", Leave));
        if (_host.Vault.Data.ComeBack) StartWatcher(int.TryParse(After("--tries"), out int t) ? t : 0);
        if (!_host.Vault.Ready) Setup(); else if (!a.Contains("--tray")) ShowMain();
    }

    void OfferInstall()
    {
        bool update = Installer.Exists;
        var w = new InstallWindow(update ? "Update Face?" : "Install Face?", update ? "Your face, PIN and apps stay as they are. If Face is running, it will check that it's you first." : "Just for you on this PC. No administrator rights needed, and you can remove it like any other app.",
            update ? "Update" : "Install", false, async _ => { if (!await Installer.CloseRunning()) return "Face is still running, because nobody confirmed it's you. Try again."; await Installer.Install(); return null; });
        w.Closed += (_, _) => Shutdown(0); w.Show();
    }

    void OfferRemove(bool nothingRunning)
    {
        var vault = new Vault(_folder);
        var w = new InstallWindow("Remove Face?", "Your locked apps will open for anyone again.", "Remove", true, async me =>
        {
            if (!nothingRunning) { if (!await Installer.CloseRunning()) return "Face is still running, because nobody confirmed it's you. Try again."; }
            else if (vault.Ready)                              // not running, but still ask who's removing it
            {
                var ok = new TaskCompletionSource<bool>(); var c = new CoverWindow(new Host(vault), "Remove Face?", "Remove Face?", "Face", null, null, quiet: false, own: true);
                c.PutAway += () => ok.TrySetResult(false); c.Unlocked += () => ok.TrySetResult(true); c.Show(); if (!await ok.Task) return "Nothing was removed.";
            }
            Installer.Remove(me.Forget ? _folder : null); return null;
        });
        w.Closed += (_, _) => Shutdown(0); w.Show();
    }

    void Listen(EventWaitHandle h, Action then) => ThreadPool.RegisterWaitForSingleObject(h, (_, _) => Dispatcher.BeginInvoke(then), null, -1, false);

    void Setup()
    {
        var w = new SetupWindow(_host!);
        w.Closed += (_, _) => { if (!_host!.Vault.Ready) Leave(); else if (w.Finished) ShowMain(true); };
        w.Show(); w.Activate();
    }

    void ShowMain() => ShowMain(false);
    void ShowMain(bool alreadyChecked)
    {
        if (!_host!.Vault.Ready) { Windows.OfType<SetupWindow>().FirstOrDefault()?.Activate(); return; }
        if (_main == null)
        {
            _main = new MainWindow(_host, alreadyChecked, Leave, StartOrStopWatcher);
            _main.Closed += (_, _) => _main = null; _main.Show();
        }
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        Face.Guard.Native.Focus(new System.Windows.Interop.WindowInteropHelper(_main).Handle); _main.Activate();
    }

    /// <summary>Pausing and quitting switch the lock off, so they need your face or PIN too.</summary>
    void AskThen(string question, Action then)
    {
        if (!_host!.Vault.Ready) { then(); return; }
        if (Windows.OfType<CoverWindow>().FirstOrDefault(w => w.Title == question) is { } open) { open.TakeFocus(); return; }
        var w = new CoverWindow(_host, question, question, "Face", null, null, quiet: false, own: true);
        w.PutAway += () => { }; w.Unlocked += then; w.Show();
    }

    void MakeTray()
    {
        using var ico = GetResourceStream(new Uri("pack://application:,,,/Face;component/Assets/face.ico")).Stream;
        var menu = new WF.ContextMenuStrip();
        menu.Items.Add("Open Face", null, (_, _) => ShowMain()).Font = new System.Drawing.Font(menu.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add("Lock everything now", null, (_, _) => { _host!.Guard.LockNow(); Tip(); });
        var pause = menu.Items.Add("Pause for 15 minutes", null, (_, _) =>
        {
            if (_host!.Rules.Paused) { _host.Rules.Resume(); Tip(); } else AskThen("Pause Face for 15 minutes?", () => { _host.Pause(TimeSpan.FromMinutes(15)); Tip(); });
        });
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => AskThen("Quit Face?", Leave));
        menu.Opening += (_, _) => { pause.Text = _host!.Rules.Paused ? "Stop the pause" : "Pause for 15 minutes"; Tip(); };
        _tray = new WF.NotifyIcon { Icon = new System.Drawing.Icon(ico, WF.SystemInformation.SmallIconSize), Text = "Face", Visible = true, ContextMenuStrip = menu };
        _tray.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) ShowMain(); };
    }
    void Tip() => _tray!.Text = _host!.Rules.Paused ? "Face is paused" : "Face is on";

    // --- coming back after a force-close --------------------------------
    void StartOrStopWatcher() { if (_host!.Vault.Data.ComeBack) StartWatcher(0); else { var w = _watcher; _watcher = null; try { w?.Kill(); } catch (InvalidOperationException) { } } }
    void StartWatcher(int tries)
    {
        if (_watcher is { HasExited: false }) return;
        _watcher = Watcher.Launch($"--watch {Environment.ProcessId} --tries {tries}{_extra}"); if (_watcher == null) return;
        _watcher.EnableRaisingEvents = true; var mine = _watcher;
        _watcher.Exited += (_, _) => Dispatcher.BeginInvoke(async () => { await Task.Delay(500); if (_watcher == mine && _host!.Vault.Data.ComeBack) StartWatcher(0); });
    }

    void Leave()
    {
        _watcher = null; if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
        _host?.Shut(); Shutdown(0);
    }
}

/// <summary>A second, tiny copy of Face that only waits. If the first one is force-closed, it starts it again.</summary>
static class Watcher
{
    public static Process? Launch(string args)
    {
        try { return Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception e) { Log.Write("watcher", e); return null; }
    }

    public static void Run(int pid, int tries, string extra)
    {
        var clock = Stopwatch.StartNew(); int code;
        try { using var p = Process.GetProcessById(pid); _ = p.Handle; p.WaitForExit(); code = p.ExitCode; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
        if (code == 0) return;                                 // closed the normal way, by its owner
        tries = clock.Elapsed < TimeSpan.FromSeconds(20) ? tries + 1 : 0;
        if (tries < 4) Launch($"--tray --tries {tries}{extra}");   // but don't fight a Face that keeps crashing
    }
}
