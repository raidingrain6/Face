using System.Windows;
using System.Windows.Controls;

namespace Face.UI;

/// <summary>First start: PIN, face, apps. The PIN comes first, so there is always a way in.</summary>
partial class SetupWindow : Window
{
    readonly Host _host; int _step; PickPanel? _pick;
    public bool Finished { get; private set; }

    internal SetupWindow(Host host) { InitializeComponent(); _host = host; Dark.Title(this); Go(0); }

    void Go(int step)
    {
        _step = step; Skip.Visibility = Next.Visibility = Visibility.Collapsed; Count.Text = step == 0 ? "" : $"Step {step} of 3";
        switch (step)
        {
            case 0:
                Head_("Hi, I'm Face.", "I'm a bouncer for your apps. Pick the ones you want locked, and I'll only open them for you.");
                Body.Content = Points(("\uE72E", "A PIN, just in case", "For when the camera is off or the room is dark."), ("\uE77B", "Your face", "Learned in about ten seconds. No pictures are kept."), ("\uE71D", "Your apps", "Chats, photos, browsers. Your call."), ("\uE83D", "Everything stays here", "Face never goes online."));
                Next.Content = "Let's go"; Next.IsEnabled = true; Next.Visibility = Visibility.Visible; break;
            case 1:
                Head_("Choose a PIN", "4 to 12 digits. You'll need it when I can't see you, so pick one you'll remember.");
                var pin = new PinPanel(_host) { VerticalAlignment = VerticalAlignment.Center }; pin.Saved += () => Go(2); Body.Content = pin; break;
            case 2:
                Head_("Show me your face", "Sit the way you normally do, with some light on your face.");
                var enrol = new EnrolPanel(_host); enrol.Learned += (codes, _) => { _host.Vault.Data.Faces.Add(new SavedFace { Codes = codes }); _host.Vault.Save(); Go(3); };
                Body.Content = enrol; Skip.Visibility = Visibility.Visible; break;
            default:
                Head_("Which apps should I lock?", "You can change this any time.");
                Body.Content = _pick = new PickPanel(_host); _pick.Picked += ShowCount; Next.Visibility = Visibility.Visible; ShowCount(); break;
        }
    }

    void ShowCount() { Next.IsEnabled = true; Next.Content = _pick!.Count switch { 0 => "Finish without apps", 1 => "Lock 1 app", var n => $"Lock {n} apps" }; }
    void Head_(string title, string lead) { Title_.Text = title; Lead.Text = lead; }

    StackPanel Points(params (string Icon, string Title, string Text)[] all)
    {
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var (icon, title, text) in all)
            s.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 26), Children = {
                new TextBlock { Style = (Style)FindResource("Ico"), Text = icon, FontSize = 24, Width = 52, Foreground = (System.Windows.Media.Brush)FindResource("Yellow") },
                new StackPanel { Children = { new TextBlock { Text = title, Style = (Style)FindResource("H2") }, new TextBlock { Text = text, Style = (Style)FindResource("Note") } } } } });
        return s;
    }

    void OnNext(object s, RoutedEventArgs e)
    {
        if (_step == 0) { Go(1); return; }
        _pick!.LockPicked(); Host.StartsWithWindows = true; Finished = true; Close();
    }
    void OnSkip(object s, RoutedEventArgs e) => Go(3);
}
