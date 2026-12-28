using System.Windows;
using System.Windows.Controls;

namespace Face.UI;

/// <summary>One small window for installing, updating and removing.</summary>
sealed class InstallWindow : Window
{
    readonly TextBlock _note; readonly Button _go; readonly CheckBox? _forget;
    public bool Forget => _forget?.IsChecked == true;

    public InstallWindow(string title, string text, string button, bool remove, Func<InstallWindow, Task<string?>> work)
    {
        Style = (Style)Application.Current.FindResource("Win"); Title = "Face"; Icon = Pictures.Own; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.CanMinimize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Dark.Title(this);
        Style S(string k) => (Style)FindResource(k);
        _note = new TextBlock { Text = text, Style = S("Note"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 22) };
        _go = new Button { Content = button, Style = S(remove ? "Risky" : "Main"), MinWidth = 130, IsDefault = !remove };
        var no = new Button { Content = "Cancel", Style = S("Quiet"), Margin = new Thickness(0, 0, 8, 0), IsCancel = true }; no.Click += (_, _) => Close();
        var p = new StackPanel { Margin = new Thickness(36, 28, 36, 28), Children = { new Image { Source = Pictures.Own, Width = 72, Margin = new Thickness(0, 0, 0, 16) }, new TextBlock { Text = title, Style = S("H1"), TextAlignment = TextAlignment.Center }, _note } };
        if (remove)
        {
            _forget = new CheckBox { Style = S("Switch"), IsChecked = true }; DockPanel.SetDock(_forget, Dock.Right); System.Windows.Automation.AutomationProperties.SetName(_forget, "Also forget my face, PIN and settings");
            p.Children.Add(new Border { Style = S("Box"), Margin = new Thickness(0, 0, 0, 22), Child = new DockPanel { Children = { _forget, new TextBlock { Text = "Also forget my face, PIN and settings", VerticalAlignment = VerticalAlignment.Center } } } });
        }
        p.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { no, _go } }); Content = p;
        System.Windows.Automation.AutomationProperties.SetAutomationId(_go, "Go"); System.Windows.Automation.AutomationProperties.SetAutomationId(_note, "Note");
        _go.Click += async (_, _) =>
        {
            _go.IsEnabled = no.IsEnabled = false; string? problem;
            try { problem = await work(this); } catch (Exception e) { Log.Write("installing", e); problem = "That didn't work: " + e.Message; }
            if (problem == null) { Close(); return; }
            _note.Text = problem; _go.IsEnabled = no.IsEnabled = true;
        };
    }
}
