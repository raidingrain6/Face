using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Face.Vision;

namespace Face.UI;

/// <summary>Learns a face: shows the camera, asks for a few angles and fills the ring as it goes.</summary>
partial class EnrolPanel : UserControl
{
    readonly Host _host; readonly Preview _preview; FaceScan? _scan;
    public event Action<List<float[]>, bool>? Learned;        // the codes, and whether the photo check was happy

    internal EnrolPanel(Host host)
    {
        InitializeComponent(); _host = host; _preview = new Preview(Camera);
        Ask.Text = "Ready? It takes about ten seconds."; Unloaded += (_, _) => Stop();
    }

    async void OnGo(object s, RoutedEventArgs e)
    {
        if (_scan != null) return;
        var scan = _scan = new FaceScan(_host.Reader, _host.NewCamera); var learn = new Enrolment();
        Go.Visibility = Visibility.Hidden; Ask.Text = "Waking up the camera…";
        try
        {
            bool ok = await scan.Run((reader, f, at) =>
            {
                _preview.Show(f);
                var faces = reader.All(f); var face = faces.FirstOrDefault();
                string say = learn.Add(at, faces.Count(x => x.Box.W > (face?.Box.W ?? 0) * .5), face, face == null ? 0 : f.Brightness(face.Box), () => reader.Encode(f, face!), () => reader.Live(f, face!));
                double p = learn.Progress;
                Dispatcher.BeginInvoke(() => { if (_scan != scan) return; Idle.Visibility = Visibility.Hidden; Ask.Text = say; DrawRing(p); });
                return learn.Done;
            }, TimeSpan.FromSeconds(90));
            if (_scan != scan) return;
            if (ok) { DrawRing(1); Ask.Text = "Got it"; await Task.Delay(500); Stop(); Learned?.Invoke(learn.Codes, learn.LooksAlive); return; }
            Ask.Text = "That took too long. Try again with more light on your face.";
        }
        catch (Exception x)
        {
            Log.Write("learning a face", x); if (_scan != scan) return;
            Ask.Text = x is CameraException ? x.Message : "Something went wrong. Try again.";
        }
        Stop(); Go.Content = "Try again"; Go.Visibility = Visibility.Visible;
    }

    public void Stop() { _scan?.Stop(); _scan = null; _preview.Clear(); Idle.Visibility = Visibility.Visible; DrawRing(0); }

    void DrawRing(double p)
    {
        if (p <= 0) { Arc.Data = null; return; }
        const double r = 121.5, c = 125; double a = Math.Min(p, .9999) * 2 * Math.PI;
        Arc.Data = new PathGeometry([new PathFigure(new Point(c, c - r), [new ArcSegment(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, p > .5, SweepDirection.Clockwise, true)], false)]);
    }
}
