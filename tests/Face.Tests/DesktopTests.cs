using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using Face;
using Face.Vision;

namespace FaceTests;

/// <summary>
/// Runs the real Face.exe against a harmless demo window, on its own data folder, with pictures instead of a webcam.
/// These open windows on your desktop for a minute: dotnet test --filter Category=Desktop
/// </summary>
[Trait("Category", "Desktop")]
public sealed class DesktopTests : IDisposable
{
    delegate bool Each(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(Each f, IntPtr l);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int max);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int how);

    const string PinCode = "4826";
    static readonly string Root = Find();
    static readonly string FaceExe = Directory.GetFiles(Path.Combine(Root, "src", "Face", "bin", "Debug"), "Face.exe", SearchOption.AllDirectories).MaxBy(File.GetLastWriteTimeUtc)!;
    static readonly string DemoExe = Directory.GetFiles(Path.Combine(Root, "tests", "DemoApp", "bin", "Debug"), "FaceDemoApp.exe", SearchOption.AllDirectories).MaxBy(File.GetLastWriteTimeUtc)!;
    static string Find() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (!Directory.Exists(Path.Combine(d!.FullName, "src", "Face"))) d = d.Parent; return d.FullName; }

    readonly string _data = Path.Combine(Path.GetTempPath(), "face-desktop-" + Guid.NewGuid().ToString("N")), _cam;
    readonly List<Process> _mine = [];

    public DesktopTests()
    {
        _cam = Path.Combine(_data, "camera"); Directory.CreateDirectory(_cam);
        using var reader = new FaceReader(); var owner = Crop(reader, "jemison-1987");
        var v = new Vault(_data); v.Data.Pin = Pin.Create(PinCode, 1000); v.Data.Apps.Add(LockedApp.From(DemoExe, "Demo", null));
        v.Data.Faces.Add(new SavedFace { Codes = [reader.Encode(owner, reader.All(owner)[0])] }); v.Save();
        Show(reader, "collins-1999");
    }

    // --- helpers --------------------------------------------------------
    static Frame Crop(FaceReader r, string name)
    {
        var all = PictureCamera.Load(Path.Combine(AppContext.BaseDirectory, "Photos", name + ".jpg")); var b = r.All(all)[0].Box;
        int h = (int)(b.H * 2.2), w = h * 4 / 3, x0 = (int)(b.X + b.W / 2 - w / 2.0), y0 = (int)(b.Y + b.H / 2 - h / 2.0); var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) Array.Copy(all.Pixels, (Math.Clamp(y0 + y, 0, all.Height - 1) * all.Width + Math.Clamp(x0 + x, 0, all.Width - 1)) * 4, px, (y * w + x) * 4, 4);
        return new Frame(px, w, h);
    }
    void Show(FaceReader r, string name)
    {
        var f = Crop(r, name); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(f.Width, f.Height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, f.Pixels, f.Width * 4)));
        using var s = File.Create(Path.Combine(_cam, "1.png")); e.Save(s);
    }
    Process Run(string exe, string args) { var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false })!; _mine.Add(p); return p; }
    Process StartFace(string args = "--tray")
    {
        var p = Run(FaceExe, $"{args} --data \"{_data}\" --pictures \"{_cam}\""); Wait("Face to start", () => Faces().Count >= 2, 15); Thread.Sleep(900); return p;
    }
    static List<Process> Faces() => [.. Process.GetProcessesByName("Face").Where(p => { try { return p.MainModule?.FileName == FaceExe; } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } })];

    static List<(IntPtr H, string Title, bool Small)> Seen(Func<uint, bool> whose)
    {
        var l = new List<(IntPtr, string, bool)>();
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out uint p); if (IsWindowVisible(h) && whose(p)) { var s = new StringBuilder(200); GetWindowTextW(h, s, 200); if (s.Length > 0) l.Add((h, s.ToString(), IsIconic(h))); } return true; }, 0);
        return l;
    }
    static List<string> DemoWindows(Process demo) => [.. Seen(p => p == demo.Id).Select(w => w.Title)];
    static (IntPtr H, string Title, bool Small)? Card(string title) { var ids = Faces().Select(p => (uint)p.Id).ToHashSet(); return Seen(ids.Contains).Where(w => w.Title == title).Select(w => ((IntPtr, string, bool)?)w).FirstOrDefault(); }
    static void Wait(string what, Func<bool> ok, double seconds = 6) { var c = Stopwatch.StartNew(); while (!ok()) { if (c.Elapsed.TotalSeconds > seconds) Assert.Fail($"Waited {seconds} s for {what}"); Thread.Sleep(40); } }

    static AutomationElement El(IntPtr card, string id) { AutomationElement? e = null; Wait(id, () => (e = AutomationElement.FromHandle(card).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id))) != null); return e!; }
    static void Click(IntPtr card, string id) => ((InvokePattern)El(card, id).GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    static string Text(IntPtr card, string id) => El(card, id).Current.Name;
    static void TypePin(IntPtr card, string pin) { ((ValuePattern)El(card, "PinBox").GetCurrentPattern(ValuePattern.Pattern)).SetValue(pin); Click(card, "PinGo"); }
    const string Locked = "Demo (locked)";
    static IntPtr WaitForCard(string title = Locked) { Wait($"the card '{title}'", () => Card(title) != null); return Card(title)!.Value.H; }

    public void Dispose()
    {
        for (int i = 0; i < 3; i++) { foreach (var p in Faces()) try { p.Kill(); } catch (InvalidOperationException) { } Thread.Sleep(150); }
        foreach (var p in _mine) try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) { }
        Thread.Sleep(200);
        if (Environment.GetEnvironmentVariable("FACE_KEEP") == null) try { Directory.Delete(_data, true); } catch (IOException) { }
    }

    // --- tests ----------------------------------------------------------
    [Fact] public void A_stranger_is_kept_out_and_the_pin_opens()
    {
        StartFace(); var demo = Run(DemoExe, "second"); var card = WaitForCard();
        Wait("the demo to be hidden", () => DemoWindows(demo).Count == 0);
        Wait("the stranger to be turned down", () => Text(card, "Hint").Contains("don't know"), 12);
        Assert.Empty(DemoWindows(demo));
        TypePin(card, "1111"); Wait("the wrong PIN message", () => Text(card, "PinNote") == "Wrong PIN"); Assert.Empty(DemoWindows(demo));
        TypePin(card, PinCode); Wait("both demo windows to come back", () => DemoWindows(demo).Count == 2); Wait("the card to go", () => Card(Locked) == null);
        Thread.Sleep(1500); Assert.Equal(2, DemoWindows(demo).Count);                                     // and it stays open
        var did = new Vault(_data).Data.Events.Select(e => e.What).ToList(); Assert.Equal([Did.OpenedWithPin, Did.WrongPin, Did.Stranger], did);
    }

    [Fact] public void The_owner_gets_in_by_face()
    {
        using (var r = new FaceReader()) Show(r, "jemison-1992");
        StartFace(); var demo = Run(DemoExe, ""); WaitForCard();
        Wait("the face to open it", () => DemoWindows(demo).Count == 1 && Card(Locked) == null, 10);
        Assert.Equal(Did.OpenedWithFace, new Vault(_data).Data.Events[0].What);
    }

    [Fact] public void An_app_that_is_already_open_gets_locked_too()
    {
        var demo = Run(DemoExe, ""); Wait("the demo", () => DemoWindows(demo).Count == 1); StartFace(); WaitForCard(); Wait("the demo to be hidden", () => DemoWindows(demo).Count == 0);
    }

    [Fact] public void A_pushy_app_cannot_push_through()
    {
        StartFace(); var demo = Run(DemoExe, "noisy"); WaitForCard(); int seen = 0, looks = 0;
        for (var c = Stopwatch.StartNew(); c.Elapsed.TotalSeconds < 5; Thread.Sleep(5)) { looks++; if (DemoWindows(demo).Count > 0) seen++; }
        Assert.True(seen < looks * .25, $"visible in {seen} of {looks} looks"); Assert.NotNull(Card(Locked));
    }

    [Fact] public void Put_away_card_comes_back_when_the_app_is_opened_again()
    {
        StartFace(); var demo = Run(DemoExe, ""); Wait("the demo's window", () => DemoWindows(demo).Count == 1 || Card(Locked) != null); var card = WaitForCard(); Wait("hidden", () => DemoWindows(demo).Count == 0);
        Click(card, "NotNow"); Wait("the card to be put away", () => Card(Locked)!.Value.Small); Thread.Sleep(1300);
        var again = Run(DemoExe, ""); Wait("the card to return", () => !Card(Locked)!.Value.Small); Assert.Empty(DemoWindows(again)); Assert.Empty(DemoWindows(demo));
    }

    [Fact] public void Closing_a_locked_app_removes_its_card()
    {
        StartFace(); var demo = Run(DemoExe, ""); WaitForCard(); demo.Kill(); Wait("the card to go", () => Card(Locked) == null, 8);
    }

    [Fact] public void Force_closing_Face_does_not_open_anything()
    {
        var face = StartFace(); var demo = Run(DemoExe, ""); WaitForCard(); Wait("hidden", () => DemoWindows(demo).Count == 0);
        face.Kill(); face.WaitForExit(); Wait("Face to come back with its card", () => Card(Locked) != null, 10); Assert.Empty(DemoWindows(demo));
        TypePin(Card(Locked)!.Value.H, PinCode); Wait("the demo to come back", () => DemoWindows(demo).Count == 1);
    }

    [Fact] public void Killing_the_watcher_only_makes_a_new_one()
    {
        var face = StartFace(); var watcher = Faces().Single(p => p.Id != face.Id); watcher.Kill(); watcher.WaitForExit(); Wait("a new watcher", () => Faces().Count == 2, 8); Assert.False(face.HasExited);
    }

    [Fact] public void Quitting_needs_the_pin_and_gives_windows_back()
    {
        var face = StartFace(); var demo = Run(DemoExe, ""); WaitForCard(); Wait("hidden", () => DemoWindows(demo).Count == 0);
        var ask = Run(FaceExe, $"--quit --data \"{_data}\""); var card = WaitForCard("Quit Face?"); Thread.Sleep(500); Assert.False(face.HasExited);
        TypePin(card, PinCode); Assert.True(face.WaitForExit(8000)); Assert.Equal(0, face.ExitCode); Assert.True(ask.WaitForExit(5000));
        Wait("the demo to come back", () => DemoWindows(demo).Count == 1); Wait("no Face left behind", () => Faces().Count == 0);
    }

    [Fact] public void Leaving_an_app_locks_it_again()
    {
        var v = new Vault(_data); v.Data.LockAfterMinutes = 0; v.Save(); StartFace(); var demo = Run(DemoExe, ""); TypePin(WaitForCard(), PinCode); Wait("the demo to come back", () => DemoWindows(demo).Count == 1);
        Thread.Sleep(2500); Assert.Single(DemoWindows(demo));                                             // still in front, so still open
        Run(FaceExe, $"--data \"{_data}\""); WaitForCard("Face"); Wait("the demo to be locked again", () => DemoWindows(demo).Count == 0 && Card(Locked) != null);
    }

    [Fact] public void Settings_are_behind_the_lock_too()
    {
        StartFace(""); var w = WaitForCard("Face"); Thread.Sleep(400);
        Assert.Null(AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "NavApps")));
        TypePin(w, PinCode); El(w, "NavApps");
    }

    // --- pictures of the screens, for the README --------------------------
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r);
    struct R { public int L, T, Rt, B; }
    static void Shoot(IntPtr h, string name)
    {
        Thread.Sleep(350); GetWindowRect(h, out var r); using var b = new System.Drawing.Bitmap(r.Rt - r.L, r.B - r.T); using (var g = System.Drawing.Graphics.FromImage(b)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
        b.Save(Path.Combine(Environment.GetEnvironmentVariable("FACE_SHOTS")!, name + ".png"));
    }
    static void Select(IntPtr w, string id) => ((SelectionItemPattern)El(w, id).GetCurrentPattern(SelectionItemPattern.Pattern)).Select();

    [Fact, Trait("Category", "Pictures")] public void Take_pictures()
    {
        if (Environment.GetEnvironmentVariable("FACE_SHOTS") == null) return;
        var v = new Vault(_data); var now = DateTime.Now; string pics = Path.Combine(AppContext.BaseDirectory, "Drawings"); byte[] Icon(string n) => File.ReadAllBytes(Path.Combine(pics, n + ".png"));
        void Camera(string? drawing) { foreach (var f in Directory.GetFiles(_cam)) File.Delete(f); if (drawing != null) File.Copy(Path.Combine(pics, drawing), Path.Combine(_cam, "1.png")); }
        v.Data.Apps.Clear(); v.Data.Apps.Add(LockedApp.From(DemoExe, "Diary", Icon("diary")));
        v.Data.Apps.AddRange([new LockedApp { Name = "Chat", Exe = "chat-demo.exe", Icon = Icon("chat") }, new LockedApp { Name = "Photos", Exe = "photos-demo.exe", Icon = Icon("photos") }]);
        Camera("camera.png"); v.Data.Events.AddRange([new(now.AddMinutes(-4), "Chat", Did.OpenedWithFace), new(now.AddMinutes(-31), "Photos", Did.Stranger), new(now.AddMinutes(-32), "Photos", Did.WrongPin), new(now.AddDays(-1), "Chat", Did.OpenedWithPin)]); v.Save();
        StartFace(""); var w = WaitForCard("Face"); Shoot(w, "door"); TypePin(w, PinCode); El(w, "NavApps");
        foreach (var (id, name) in new[] { ("NavApps", "apps"), ("NavFace", "face"), ("NavLog", "activity"), ("NavSet", "settings") }) { Select(w, id); Shoot(w, name); }
        ((WindowPattern)AutomationElement.FromHandle(w).GetCurrentPattern(WindowPattern.Pattern)).Close();
        Run(DemoExe, ""); var card = WaitForCard("Diary (locked)"); Wait("the camera", () => Text(card, "Hint").Contains("Look at"), 12); Shoot(card, "card");
        Click(card, "NotNow"); foreach (var p in Faces()) p.Kill(); Thread.Sleep(400); foreach (var p in Faces()) p.Kill();
        Camera(null); v.Data.Pin = null; v.Data.Faces.Clear(); v.Data.Apps.Clear(); v.Save();
        StartFace(""); var set = WaitForCard("Set up Face"); Shoot(set, "setup-0"); Click(set, "Next"); Shoot(set, "setup-1");
        foreach (var id in new[] { "One", "Two" }) ((ValuePattern)El(set, id).GetCurrentPattern(ValuePattern.Pattern)).SetValue(PinCode); Click(set, "Save"); El(set, "Go"); Shoot(set, "setup-2");
        Click(set, "Go"); Wait("the no-camera message", () => Text(set, "Ask").Contains("camera", StringComparison.OrdinalIgnoreCase)); Shoot(set, "setup-2-nocamera"); Click(set, "Skip"); Thread.Sleep(2500); Shoot(set, "setup-3");
    }
}
