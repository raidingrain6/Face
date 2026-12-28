using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Face.Guard;

namespace Face.UI;

/// <summary>The lock card that stands where the app's window was. It has its own taskbar button, so a locked app never just vanishes.</summary>
sealed class CoverWindow : Window
{
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr h);

    readonly LockPanel _panel; readonly WinRect? _place; readonly bool _quiet; bool _close;
    public event Action? Unlocked;
    public event Action? PutAway;

    /// <param name="place">Where the hidden window was, in screen pixels.</param>
    /// <param name="quiet">The app locked in the background: stay behind the other windows and leave the camera off until clicked.</param>
    public CoverWindow(Host host, string title, string heading, string what, byte[]? icon, WinRect? place, bool quiet, bool own = false)
    {
        _place = place; _quiet = quiet;
        Style = (Style)Application.Current.FindResource("Win"); Title = title; Icon = own ? Pictures.Own : icon == null ? null : Pictures.Of(icon);
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanMinimize; ShowActivated = !quiet; Topmost = !quiet;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; Width = 440; Height = 600;

        _panel = new LockPanel(host, heading, what, icon, canRecover: own) { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        _panel.Unlocked += () => { _close = true; Unlocked?.Invoke(); Close(); };
        _panel.Dismissed += Away;
        var min = new Button { Content = new TextBlock { Text = "\uE921", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 11 }, Style = (Style)FindResource("Quiet"),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), ToolTip = "Put away" };
        System.Windows.Automation.AutomationProperties.SetName(min, "Put away"); min.Click += (_, _) => Away();
        Content = new Grid { Background = Brushes.Transparent, Children = { _panel, min } };
        ((Grid)Content).MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Away(); };

        SourceInitialized += (_, _) => Settle();
        ContentRendered += (_, _) => { if (!_quiet) TakeFocus(); };
        Activated += (_, _) => _panel.Start();
        Deactivated += (_, _) => { Topmost = false; _panel.Stop(); };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) _panel.Stop(); };
        Closing += (_, e) => { if (!_close) { e.Cancel = true; Away(); } };
        Closed += (_, _) => _panel.Stop();
    }

    public void TakeFocus() { Native.Focus(new WindowInteropHelper(this).Handle); Activate(); _panel.Start(); }
    public void Finish() { _close = true; Close(); }
    void Away() { _panel.Stop(); if (PutAway != null) { _close = true; PutAway(); Close(); } else WindowState = WindowState.Minimized; }

    void Settle()
    {
        var h = new WindowInteropHelper(this).Handle; int round = 2; Native.DwmSetWindowAttribute(h, 33, ref round, 4);
        if (_place is not { } r) return;
        double k = GetDpiForWindow(h) / 96.0;
        var area = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(r.Left, r.Top, r.Width, r.Height)).WorkingArea;
        int w = Math.Min(area.Width, Math.Max(r.Width, (int)(440 * k))), t = Math.Min(area.Height, Math.Max(r.Height, (int)(600 * k)));
        int x = Math.Clamp(r.Left + (r.Width - w) / 2, area.Left, area.Right - w), y = Math.Clamp(r.Top + (r.Height - t) / 2, area.Top, area.Bottom - t);
        WindowStartupLocation = WindowStartupLocation.Manual;
        SetWindowPos(h, _quiet ? 1 : 0, x, y, w, t, 0x0010);
    }
}
