using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Face.UI;

partial class PinPanel : UserControl
{
    readonly Host _host;
    public event Action? Saved;
    internal PinPanel(Host host) { InitializeComponent(); _host = host; Loaded += (_, _) => One.Focus(); }
    void OnChange(object s, RoutedEventArgs e) => Problem.Text = "";
    void OnKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter) OnSave(s, e); }
    async void OnSave(object s, RoutedEventArgs e)
    {
        string pin = One.Password;
        if (Pin.Problem(pin) is { } p) { Problem.Text = p; One.Focus(); return; }
        if (pin != Two.Password) { Problem.Text = "The two PINs are different."; Two.Clear(); Two.Focus(); return; }
        Save.IsEnabled = false; _host.Vault.Data.Pin = await Task.Run(() => Pin.Create(pin)); _host.Vault.Save();
        One.Clear(); Two.Clear(); Save.IsEnabled = true; Saved?.Invoke();
    }
}
