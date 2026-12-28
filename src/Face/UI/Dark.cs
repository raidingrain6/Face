using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Face.Guard;

namespace Face.UI;

static class Dark
{
    /// <summary>Asks Windows for a dark title bar.</summary>
    public static void Title(Window w) => w.SourceInitialized += (_, _) =>
    {
        int on = 1, col = 0x001D1511; var h = new WindowInteropHelper(w).Handle;
        Native.DwmSetWindowAttribute(h, 20, ref on, 4); Native.DwmSetWindowAttribute(h, 35, ref col, 4);
    };

    /// <summary>A small window around one panel, for example "Add a face".</summary>
    public static Window Dialog(Window owner, string title, UIElement body, double width, double height, UIElement? foot = null)
    {
        var d = new DockPanel { Margin = new Thickness(28, 24, 28, 24) };
        var h = new TextBlock { Text = title, Style = (Style)owner.FindResource("H1"), FontSize = 22, Margin = new Thickness(0, 0, 0, 18) }; DockPanel.SetDock(h, Dock.Top); d.Children.Add(h);
        if (foot != null) { DockPanel.SetDock(foot, Dock.Bottom); d.Children.Add(foot); }
        d.Children.Add(body);
        var w = new Window { Style = (Style)owner.FindResource("Win"), Title = title, Icon = owner.Icon, Owner = owner, Width = width, Height = height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Content = d };
        Title(w); return w;
    }
}
