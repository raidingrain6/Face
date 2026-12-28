using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Face.Vision;
using Windows.Security.Credentials.UI;

namespace Face.UI;

/// <summary>The part that asks "is it you?": camera, hints and the PIN box. Used on lock cards and in front of Face's own settings.</summary>
partial class LockPanel : UserControl
{
    readonly Host _host; readonly string _what; readonly Preview _preview; FaceScan? _scan; bool _open;
    readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(500) };
    public event Action? Unlocked;
    public event Action? Dismissed;

    internal LockPanel(Host host, string heading, string what, byte[]? icon, bool canRecover)
    {
        InitializeComponent();
        _host = host; _what = what; _preview = new Preview(Camera);
        Heading.Text = heading; Icon.Source = what == "Face" ? Pictures.Own : Pictures.Of(icon);
        if (canRecover) _ = OfferRecovery();
        _wait.Tick += (_, _) => ShowWait();
        Loaded += (_, _) => ShowWait();
        Unloaded += (_, _) => { Stop(); _wait.Stop(); };
    }

    // --- face ---------------------------------------------------------
    public async void Start()
    {
        if (_scan != null || _open) return;
        PinBox.Focus();
        var saved = _host.Vault.FaceCodes;
        if (saved.Count == 0) { Say("Type your PIN to continue", "Line"); return; }
        var scan = _scan = new FaceScan(_host.Reader, _host.NewCamera);
        Again.Visibility = Visibility.Hidden; Say("Waking up the camera…", "Line");
        var judge = new FaceJudge(_host.Vault.Data.Strict); bool noted = false;
        try
        {
            bool ok = await scan.Run((reader, frame, at) =>
            {
                _preview.Show(frame);
                var hint = judge.Next(reader.Read(frame, at, saved).Look);
                Dispatcher.BeginInvoke(() =>
                {
                    if (_scan != scan) return;
                    Idle.Visibility = Visibility.Hidden; Show(hint);
                    if (judge.TurnedDown && !noted) { noted = true; _host.Vault.Note(_what, Did.Stranger); }
                });
                return judge.Unlocked;
            }, TimeSpan.FromSeconds(25));
            if (_scan != scan) return;
            if (ok) { Show(Vision.Hint.Unlocked); await Task.Delay(260); Finish(Did.OpenedWithFace); }
            else { Say(judge.TurnedDown ? "I don't know this face" : "I couldn't see you", "Line"); Again.Visibility = Visibility.Visible; }
        }
        catch (CameraException e) when (_scan == scan) { Log.Write("camera", e.InnerException ?? e); Say(e.Message, "Line"); Again.Visibility = Visibility.Visible; }
        catch (Exception e) when (_scan == scan) { Log.Write("face check", e); Say("The face check isn't working. Use your PIN.", "Line"); Again.Visibility = Visibility.Visible; }
        catch (Exception e) { Log.Write("face check, after it was stopped", e); }
        finally { if (_scan == scan) { _scan = null; Arrow.Visibility = Visibility.Collapsed; Idle.Visibility = Visibility.Visible; _preview.Clear(); } }
    }

    public void Stop()
    {
        if (_scan == null) return;
        _scan.Stop(); _scan = null; _preview.Clear();
        Idle.Visibility = Visibility.Visible; Arrow.Visibility = Visibility.Collapsed; Again.Visibility = Visibility.Visible; Say("", "Line");
    }


    void Show(Vision.Hint h)
    {
        var (text, ring) = h switch
        {
            Vision.Hint.ComeCloser => ("Come a bit closer", "Blue"),
            Vision.Hint.TooDark => ("It's too dark to see you", "Blue"),
            Vision.Hint.Checking => ("Hold still…", "Blue"),
            Vision.Hint.NotRecognised => ("I don't know this face", "Red"),
            Vision.Hint.TurnLeft => ("Turn your head to the left", "Yellow"),
            Vision.Hint.TurnRight => ("Turn your head to the right", "Yellow"),
            Vision.Hint.BackToCentre => ("Now look straight again", "Yellow"),
            Vision.Hint.Unlocked => ("It's you. Come on in", "Green"),
            _ => ("Look at the camera", "Blue"),
        };
        Say(text, ring);
        Arrow.Visibility = h is Vision.Hint.TurnLeft or Vision.Hint.TurnRight ? Visibility.Visible : Visibility.Collapsed;
        ArrowIcon.Text = h == Vision.Hint.TurnLeft ? "\uE72B" : "\uE72A";
        Arrow.HorizontalAlignment = h == Vision.Hint.TurnLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }
    void Say(string text, string ring) { Hint.Text = text; Ring.Stroke = (Brush)FindResource(ring); }
    void OnAgain(object s, RoutedEventArgs e) => Start();

    // --- PIN ----------------------------------------------------------
    void OnPinChanged(object s, RoutedEventArgs e)
    {
        PinHint.Visibility = PinBox.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        PinGo.IsEnabled = PinBox.Password.Length >= Pin.MinLength;
        if (PinBox.Password.Length > 0) PinNote.Text = "";
    }
    void OnPinKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter && PinGo.IsEnabled) OnPin(s, e); }

    async void OnPin(object s, RoutedEventArgs e)
    {
        string pin = PinBox.Password; PinBox.IsEnabled = PinGo.IsEnabled = false;
        bool ok = await Task.Run(() => _host.Vault.Data.Pin?.Try(pin, DateTime.UtcNow) ?? false);
        _host.Vault.Save();                                    // keeps the count of wrong tries, even if Face is killed now
        if (ok) { Finish(Did.OpenedWithPin); return; }
        _host.Vault.Note(_what, Did.WrongPin);
        PinBox.IsEnabled = true; PinBox.Clear(); PinBox.Focus();
        PinNote.Text = "Wrong PIN"; ShowWait();
    }

    void ShowWait()
    {
        var left = _host.Vault.Data.Pin?.Wait(DateTime.UtcNow) ?? TimeSpan.Zero;
        if (left > TimeSpan.Zero)
        {
            PinBox.IsEnabled = false; _wait.Start();
            PinNote.Text = $"Too many wrong tries. Wait {(left.TotalMinutes >= 1 ? $"{(int)left.TotalMinutes} min {left.Seconds} s" : $"{Math.Ceiling(left.TotalSeconds):0} s")}";
        }
        else if (_wait.IsEnabled) { _wait.Stop(); PinBox.IsEnabled = true; PinNote.Text = ""; PinBox.Focus(); }
    }

    // --- forgotten PIN: Windows itself can vouch for you ---------------
    async Task OfferRecovery()
    {
        try { if (await UserConsentVerifier.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available) Forgot.Visibility = Visibility.Visible; }
        catch (Exception e) { Log.Write("Windows Hello", e); }
    }
    async void OnForgot(object s, RoutedEventArgs e)
    {
        Stop();
        try
        {
            var w = new WindowInteropHelper(Window.GetWindow(this)!).Handle;
            if (await UserConsentVerifierInterop.RequestVerificationForWindowAsync(w, "Face wants to make sure it's you, so you can set a new PIN.") == UserConsentVerificationResult.Verified) Finish(Did.Recovered);
        }
        catch (Exception x) { Log.Write("Windows Hello", x); PinNote.Text = "Windows couldn't check that it's you."; }
    }

    void OnNotNow(object s, RoutedEventArgs e) { Stop(); Dismissed?.Invoke(); }

    void Finish(Did how)
    {
        if (_open) return;
        _open = true; Stop(); PinBox.Clear();
        if (how == Did.OpenedWithFace && _host.Vault.Data.Pin is { } p) { p.Wrong = 0; p.WaitUntil = default; }
        _host.Vault.Note(_what, how); Unlocked?.Invoke();
    }
}
