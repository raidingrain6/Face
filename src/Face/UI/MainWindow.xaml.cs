using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Face.UI;

/// <summary>Settings. Locked like any other app: you only get in with your face or PIN.</summary>
partial class MainWindow : Window
{
    readonly Host _host; readonly Action _quit, _watcherChanged; LockPanel? _door;
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };

    internal MainWindow(Host host, bool alreadyChecked, Action quit, Action watcherChanged)
    {
        InitializeComponent(); Dark.Title(this); _host = host; _quit = quit; _watcherChanged = watcherChanged;
        if (alreadyChecked) Enter();
        else
        {
            Door.Content = _door = new LockPanel(host, "Is that you?", "Face", null, canRecover: true);
            _door.Icon.Visibility = Visibility.Collapsed;
            _door.Unlocked += () => { Enter(); if (_host.Vault.Data.Events[0].What == Did.Recovered) ChangePin(); };
            _door.Dismissed += Close;
            Activated += (_, _) => _door?.Start(); Deactivated += (_, _) => _door?.Stop();
        }
        _host.Changed += Refresh; _tick.Tick += (_, _) => ShowState(); _tick.Start();
        Closed += (_, _) => { _door?.Stop(); _tick.Stop(); _host.Changed -= Refresh; };
    }

    void Enter() { _door = null; Door.Content = null; Inside.Visibility = Visibility.Visible; Refresh(); }
    void OnNav(object s, RoutedEventArgs e) { if (IsInitialized && Inside.Visibility == Visibility.Visible) { Scroll.ScrollToTop(); Refresh(); } }
    void ShowState()
    {
        bool paused = _host.Rules.Paused; int n = _host.Vault.Data.Apps.Count;
        State.Text = paused ? "Paused" : n == 0 ? "Nothing locked yet" : $"Guarding {n} app{(n == 1 ? "" : "s")}";
        Dot.Fill = B(paused || n == 0 ? "Yellow" : "Green");
    }

    void Refresh()
    {
        if (Inside.Visibility != Visibility.Visible) return;
        ShowState(); Page.Children.Clear();
        if (NavApps.IsChecked == true) Apps(); else if (NavFace.IsChecked == true) Faces(); else if (NavLog.IsChecked == true) Activity(); else Settings();
    }

    // --- small building blocks ----------------------------------------
    Brush B(string k) => (Brush)FindResource(k);
    TextBlock T(string text, string style = "Note", double top = 0) => new() { Text = text, Style = (Style)FindResource(style), Margin = new Thickness(0, top, 0, 0) };
    Button Btn(string text, Action go, string? style = null) { var b = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center }; if (style != null) b.Style = (Style)FindResource(style); b.Click += (_, _) => go(); return b; }
    void Head(string title, string note, Button? right = null)
    {
        var d = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); right.Margin = new Thickness(16, 0, 0, 0); d.Children.Add(right); }
        d.Children.Add(new StackPanel { Children = { T(title, "H1"), T(note, top: 6) } }); Page.Children.Add(d);
    }
    void Row(string title, string? note, UIElement? right, ImageSource? icon = null, Brush? noteColour = null)
    {
        var d = new DockPanel();
        if (right != null) { DockPanel.SetDock(right, Dock.Right); if (right is FrameworkElement f) { f.Margin = new Thickness(16, 0, 0, 0); f.VerticalAlignment = VerticalAlignment.Center; System.Windows.Automation.AutomationProperties.SetName(f, right is Button b ? $"{b.Content} {title}" : title); } d.Children.Add(right); }
        if (icon != null) { var i = new Image { Source = icon, Width = 32, Height = 32, Margin = new Thickness(0, 0, 16, 0) }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); d.Children.Add(i); }
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { T(title, "H2") } };
        if (note != null) { var n = T(note, top: 2); n.FontSize = 13; if (noteColour != null) n.Foreground = noteColour; s.Children.Add(n); }
        d.Children.Add(s); Page.Children.Add(new Border { Style = (Style)FindResource("Box"), Child = d });
    }
    CheckBox Switch(bool on, Action<bool> change) { var c = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = on }; c.Click += (_, _) => change(c.IsChecked == true); return c; }
    ComboBox Choice<V>(IEnumerable<(string Text, V Value)> options, V now, Action<V> change)
    {
        var all = options.ToList(); var c = new ComboBox { Width = 220 }; foreach (var o in all) c.Items.Add(new ComboBoxItem { Content = o.Text });
        c.SelectedIndex = Math.Max(0, all.FindIndex(o => Equals(o.Value, now))); c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) change(all[c.SelectedIndex].Value); }; return c;
    }

    // --- pages ----------------------------------------------------------
    void Apps()
    {
        var apps = _host.Vault.Data.Apps;
        Head("Locked apps", "These only open for you.", Btn("Lock an app", AddApps, "Main"));
        if (apps.Count == 0)
        {
            Page.Children.Add(new Border { Style = (Style)FindResource("Box"), Padding = new Thickness(30, 44, 30, 44), Child = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Children = {
                new Image { Source = Pictures.Own, Width = 72, Margin = new Thickness(0, 0, 0, 16) }, new TextBlock { Text = "I'm bored. Give me something to guard.", Style = (Style)FindResource("H2"), HorizontalAlignment = HorizontalAlignment.Center } } } });
            return;
        }
        foreach (var a in apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            bool admin = _host.RunsAsAdmin.Contains(a.Exe), open = _host.Rules.IsOpen(a.Exe);
            Row(a.Name, admin ? "Runs as administrator, so I can't hide its window. The lock card only sits on top." : open ? "Unlocked right now" : "Locked", Btn("Remove", () => { apps.Remove(a); _host.Apply(); }, "Quiet"), Pictures.Of(a.Icon), admin ? B("Yellow") : null);
        }
    }

    void AddApps()
    {
        var pick = new PickPanel(_host); Window? w = null;
        var go = Btn("Lock them", () => { pick.LockPicked(); w!.Close(); }, "Main"); go.IsEnabled = false; go.HorizontalAlignment = HorizontalAlignment.Right; go.Margin = new Thickness(0, 14, 0, 0);
        pick.Picked += () => { go.IsEnabled = pick.Count > 0; go.Content = pick.Count == 1 ? "Lock 1 app" : $"Lock {pick.Count} apps"; };
        w = Dark.Dialog(this, "Lock an app", pick, 560, 640, go); w.ShowDialog();
    }

    void Faces()
    {
        var faces = _host.Vault.Data.Faces;
        Head("Face and PIN", "Add your face again with glasses on, or add someone you trust.", Btn("Add a face", AddFace, "Main"));
        if (faces.Count == 0) Row("No face yet", "For now, apps open with your PIN.", null);
        foreach (var f in faces)
            Row(f.Name, $"Added {f.Added:d MMMM yyyy}", Btn("Remove", () =>
            {
                if (MessageBox.Show(this, $"Forget the face \"{f.Name}\"? It won't unlock anything any more.", "Face", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                faces.Remove(f); _host.Vault.Save(); Refresh();
            }, "Quiet"));
        Row("PIN", "Works whenever I can't see you.", Btn("Change", ChangePin));
    }

    void AddFace()
    {
        var enrol = new EnrolPanel(_host); var name = new TextBox { Tag = "Whose face is it?", Text = _host.Vault.Data.Faces.Count == 0 ? "Me" : "", MaxLength = 30, Margin = new Thickness(0, 0, 0, 20) };
        System.Windows.Automation.AutomationProperties.SetName(name, "Whose face is it?");
        var body = new StackPanel { Children = { name, enrol } }; var w = Dark.Dialog(this, "Add a face", body, 500, 660);
        enrol.Learned += (codes, alive) =>
        {
            _host.Vault.Data.Faces.Add(new SavedFace { Name = name.Text.Trim() is { Length: > 0 } n ? n : $"Face {_host.Vault.Data.Faces.Count + 1}", Codes = codes }); _host.Vault.Save(); w.Close(); Refresh();
            if (!alive) MessageBox.Show(this, "Saved. In this light the photo check isn't sure you're real, so I may ask you to turn your head when you unlock. More light on your face helps.", "Face");
        };
        w.Closed += (_, _) => enrol.Stop(); w.ShowDialog();
    }

    void ChangePin() { var p = new PinPanel(_host); var w = Dark.Dialog(this, "Choose a new PIN", p, 400, 400); p.Saved += () => { w.Close(); Refresh(); }; w.ShowDialog(); }

    void Activity()
    {
        var log = _host.Vault.Data.Events;
        var clear = Btn("Clear", () => { log.Clear(); _host.Vault.Save(); Refresh(); }, "Quiet"); clear.IsEnabled = log.Count > 0;
        Head("Activity", "Who got in, and who didn't.", clear);
        if (log.Count == 0) { Row("Quiet so far", "Unlocks and wrong tries show up here.", null); return; }
        foreach (var day in log.Take(120).GroupBy(e => e.At.Date))
        {
            Page.Children.Add(new TextBlock { Text = day.Key == DateTime.Today ? "Today" : day.Key == DateTime.Today.AddDays(-1) ? "Yesterday" : day.Key.ToString("dddd d MMMM"), Style = (Style)FindResource("Note"), Margin = new Thickness(2, 6, 0, 8) });
            foreach (var e in day)
            {
                var (icon, text, colour) = e.What switch { Did.OpenedWithFace => ("\uE77B", "opened with your face", "Green"), Did.OpenedWithPin => ("\uE72E", "opened with the PIN", "Green"), Did.WrongPin => ("\uE711", "wrong PIN", "Red"), Did.Recovered => ("\uE72E", "opened with Windows Hello", "Yellow"), _ => ("\uE7BA", "a face I don't know", "Red") };
                var at = new TextBlock { Text = e.At.ToString("t"), Foreground = B("Dim") }; DockPanel.SetDock(at, Dock.Right);
                Page.Children.Add(new Border { Style = (Style)FindResource("Box"), Padding = new Thickness(16, 11, 16, 11), Margin = new Thickness(0, 0, 0, 6), Child = new DockPanel { Children = { at,
                    new TextBlock { Style = (Style)FindResource("Ico"), Text = icon, Foreground = B(colour), Width = 30 }, new TextBlock { Inlines = { new System.Windows.Documents.Run(e.App) { FontWeight = FontWeights.SemiBold }, new System.Windows.Documents.Run("  " + text) { Foreground = B("Dim") } } } } } });
            }
        }
    }

    async void Settings()
    {
        var d = _host.Vault.Data; Head("Settings", "How strict should I be?");
        Row("Lock an app again", "Also happens when you lock Windows or it goes to sleep.", Choice([("As soon as I leave it", 0), ("After 1 minute away", 1), ("After 5 minutes away", 5), ("After 15 minutes away", 15), ("After 1 hour away", 60), ("Only when I close it", -1)], d.LockAfterMinutes, v => { d.LockAfterMinutes = v; _host.Apply(); }));
        Row("Always ask me to turn my head", "Safer against photos and videos, but slower. Otherwise I only ask when I'm not sure.", Switch(d.Strict, v => { d.Strict = v; _host.Vault.Save(); }));
        Row("Start with Windows", "Without this, your apps are open until you start Face.", Switch(Host.StartsWithWindows, v => Host.StartsWithWindows = v));
        Row("Come back if I'm force-closed", "For when someone tries Task Manager.", Switch(d.ComeBack, v => { d.ComeBack = v; _host.Vault.Save(); _watcherChanged(); }));
        int spot = Page.Children.Count;
        Row("Quit Face", "Your apps stay unlocked until you start it again.", Btn("Quit", _quit, "Risky"));
        Page.Children.Add(T($"Face {typeof(App).Assembly.GetName().Version!.ToString(3)}. Works offline. Nothing leaves this PC.", top: 10));
        var cams = await Vision.Camera.List(); if (cams.Count < 2 || NavSet.IsChecked != true || Page.Children.Count <= spot) return;
        Row("Camera", null, Choice(cams.Select(c => (c.Name, (string?)c.Id)), d.CameraId ?? cams[0].Id, v => { d.CameraId = v; _host.Vault.Save(); }));
        var row = Page.Children[^1]; Page.Children.Remove(row); Page.Children.Insert(spot, row);
    }
}
