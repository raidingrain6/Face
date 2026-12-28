using System.Windows;
using System.Windows.Controls;

namespace Face.UI;

/// <summary>Choose which apps to lock. Open apps come first, then everything installed.</summary>
partial class PickPanel : UserControl
{
    readonly Host _host; List<LockedApp> _open = [], _all = []; readonly Dictionary<string, LockedApp> _picked = [];
    public event Action? Picked;
    public int Count => _picked.Count;

    internal PickPanel(Host host) { InitializeComponent(); _host = host; Loaded += async (_, _) => { if (_all.Count == 0) await Load(); }; }

    async Task Load()
    {
        bool New(LockedApp a) => _host.Vault.Data.Apps.All(x => x.Exe != a.Exe);
        // Reading shortcuts uses an old Windows component that wants its own kind of thread.
        Task<List<LockedApp>> On(Func<List<LockedApp>> f)
        {
            var t = new TaskCompletionSource<List<LockedApp>>(); var th = new Thread(() => { try { t.SetResult(f()); } catch (Exception e) { Log.Write("looking for apps", e); t.SetResult([]); } }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start(); return t.Task;
        }
        _open = [.. (await On(AppFinder.Running)).Where(New)]; Draw();
        _all = [.. (await On(AppFinder.Installed)).Where(a => New(a) && _open.All(o => o.Exe != a.Exe))]; Draw();
        Empty.Text = "Nothing found. Use Browse to pick a program yourself.";
    }

    void Draw()
    {
        string q = Search.Text.Trim(); List.Items.Clear();
        void Group(string title, IEnumerable<LockedApp> apps)
        {
            var hit = apps.Where(a => a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || a.Exe.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList(); if (hit.Count == 0) return;
            List.Items.Add(new TextBlock { Text = title, Style = (Style)FindResource("Note"), Margin = new Thickness(4, 8, 0, 6) });
            foreach (var a in hit) List.Items.Add(Row(a));
        }
        Group("Open right now", _open); Group("Installed", _all);
        Empty.Visibility = List.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    UIElement Row(LockedApp a)
    {
        var tick = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = _picked.ContainsKey(a.Exe), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(tick, a.Name);
        tick.Checked += (_, _) => { _picked[a.Exe] = a; Picked?.Invoke(); }; tick.Unchecked += (_, _) => { _picked.Remove(a.Exe); Picked?.Invoke(); };
        DockPanel.SetDock(tick, Dock.Right);
        var row = new DockPanel { Children = { tick, new Image { Source = Pictures.Of(a.Icon), Width = 28, Height = 28, Margin = new Thickness(0, 0, 14, 0) }, new TextBlock { Text = a.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(row.Children[1], System.Windows.Media.BitmapScalingMode.HighQuality);
        return new Border { Child = row, Style = (Style)FindResource("Box"), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 6, 6) };
    }

    void OnSearch(object s, TextChangedEventArgs e) { if (IsLoaded) Draw(); }

    void OnBrowse(object s, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "Programs (*.exe)|*.exe", Title = "Pick a program to lock" };
        if (d.ShowDialog(Window.GetWindow(this)) != true) return;
        if (!LockedApp.CanLock(Path.GetFileName(d.FileName))) { MessageBox.Show(Window.GetWindow(this)!, "Windows needs that one to work, so it can't be locked.", "Face"); return; }
        var a = LockedApp.From(d.FileName, null, Pictures.IconPng(d.FileName));
        _open.RemoveAll(x => x.Exe == a.Exe); _all.RemoveAll(x => x.Exe == a.Exe); _open.Insert(0, a); _picked[a.Exe] = a; Search.Text = ""; Draw(); Picked?.Invoke();
    }

    public void LockPicked() { _host.Vault.Data.Apps.AddRange(_picked.Values.Where(p => _host.Vault.Data.Apps.All(a => a.Exe != p.Exe))); _picked.Clear(); _host.Apply(); }
}
