using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Face.Vision;

/// <summary>Loads a neural network that ships inside the app, so nothing on disk can be swapped out.</summary>
sealed class Net : IDisposable
{
    readonly InferenceSession _session;
    readonly string _input;

    public Net(string resource)
    {
        using var s = typeof(Net).Assembly.GetManifestResourceStream(resource) ?? throw new FileNotFoundException(resource);
        var bytes = new byte[s.Length]; s.ReadExactly(bytes);
        using var opt = new SessionOptions { IntraOpNumThreads = Math.Min(4, Environment.ProcessorCount), LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
        opt.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");   // don't burn CPU between frames
        _session = new InferenceSession(bytes, opt);
        _input = _session.InputMetadata.Keys.First();
    }

    public Dictionary<string, float[]> Run(float[] data, int height, int width)
    {
        using var r = _session.Run([NamedOnnxValue.CreateFromTensor(_input, new DenseTensor<float>(data, [1, 3, height, width]))]);
        return r.ToDictionary(v => v.Name, v => v.AsTensor<float>().ToArray());
    }

    public void Dispose() => _session.Dispose();
}

/// <summary>Finds faces (YuNet).</summary>
sealed class FaceDetector : IDisposable
{
    const int Size = 640;
    readonly Net _net = new("yunet.onnx");

    public List<FoundFace> Find(Frame f, float minScore = .7f)
    {
        double k = Math.Max(f.Width, f.Height) / (double)Size;
        var o = _net.Run(f.Sample(Size, Size, k, 0, 0, 0, k, 0, rgb: false), Size, Size);
        var found = new List<FoundFace>();
        foreach (int s in (int[])[8, 16, 32])
        {
            float[] cls = o[$"cls_{s}"], obj = o[$"obj_{s}"], box = o[$"bbox_{s}"], kps = o[$"kps_{s}"];
            int cols = Size / s;
            for (int i = 0; i < cls.Length; i++)
            {
                float score = MathF.Sqrt(Math.Clamp(cls[i], 0, 1) * Math.Clamp(obj[i], 0, 1));
                if (score < minScore) continue;
                int c = i % cols, r = i / cols;
                double cx = (c + box[i * 4]) * s, cy = (r + box[i * 4 + 1]) * s, w = Math.Exp(box[i * 4 + 2]) * s, h = Math.Exp(box[i * 4 + 3]) * s;
                var pts = Enumerable.Range(0, 5).Select(n => new Pt((kps[i * 10 + 2 * n] + c) * s * k, (kps[i * 10 + 2 * n + 1] + r) * s * k)).ToArray();
                found.Add(new FoundFace(new Box((cx - w / 2) * k, (cy - h / 2) * k, w * k, h * k), pts, score));
            }
        }
        var kept = new List<FoundFace>();                       // drop overlapping duplicates, best first
        foreach (var a in found.OrderByDescending(x => x.Score))
            if (kept.All(b => Overlap(a.Box, b.Box) < .3)) kept.Add(a);
        return kept.OrderByDescending(x => x.Box.W * x.Box.H).ToList();
    }

    static double Overlap(Box a, Box b)
    {
        double w = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X), h = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y);
        if (w <= 0 || h <= 0) return 0;
        return w * h / (a.W * a.H + b.W * b.H - w * h);
    }

    public void Dispose() => _net.Dispose();
}

/// <summary>Turns a face into 128 numbers that are close together for the same person (SFace).</summary>
sealed class FaceEncoder(string model = "sface.onnx") : IDisposable
{
    static readonly Pt[] Target = [new(38.2946, 51.6963), new(73.5318, 51.5014), new(56.0252, 71.7366), new(41.5493, 92.3655), new(70.7299, 92.2041)];
    readonly Net _net = new(model);

    public float[] Encode(Frame f, FoundFace face)
    {
        // Rotate, scale and shift so the eyes, nose and mouth always land on the same spots:
        // least-squares fit of source = [a -b; b a]·target + shift.
        double tx = Target.Average(p => p.X), ty = Target.Average(p => p.Y), sx = face.Points.Average(p => p.X), sy = face.Points.Average(p => p.Y);
        // Fit target from source first (as the model was trained), then invert.
        double p = 0, q = 0, n = 0;
        for (int i = 0; i < 5; i++)
        {
            double ux = face.Points[i].X - sx, uy = face.Points[i].Y - sy, vx = Target[i].X - tx, vy = Target[i].Y - ty;
            p += ux * vx + uy * vy; q += ux * vy - uy * vx; n += ux * ux + uy * uy;
        }
        p /= n; q /= n;
        double det = p * p + q * q, a = p / det, b = q / det;
        var v = _net.Run(f.Sample(112, 112, a, b, sx - a * tx - b * ty, -b, a, sy + b * tx - a * ty, rgb: true), 112, 112).Values.First();
        return Normalise(v);
    }

    public static float[] Normalise(float[] v)
    {
        float len = MathF.Sqrt(v.Sum(x => x * x));
        return len < 1e-6f ? v : [.. v.Select(x => x / len)];
    }

    /// <summary>1 = identical, around 0 = different people.</summary>
    public static float Similarity(float[] a, float[] b)
    {
        float s = 0; for (int i = 0; i < a.Length; i++) s += a[i] * b[i]; return s;
    }

    public void Dispose() => _net.Dispose();
}

/// <summary>Tells a live face from a photo or a screen (two MiniFASNet models that look at different crops).</summary>
sealed class PhotoCheck : IDisposable
{
    readonly (Net Net, double Scale)[] _nets = [(new Net("fasv2.onnx"), 2.7), (new Net("fasv1se.onnx"), 4.0)];

    /// <summary>0 = surely a picture, 1 = surely a live face.</summary>
    public float LiveScore(Frame f, FoundFace face) => Scores(f, face).Average();

    public float[] Scores(Frame f, FoundFace face) => [.. _nets.Select(n =>
    {
        var b = face.Box;
        double k = Math.Min(Math.Min((f.Height - 1) / b.H, (f.Width - 1) / b.W), n.Scale), w = b.W * k, h = b.H * k;
        double cx = b.X + b.W / 2, cy = b.Y + b.H / 2;
        int x1 = Math.Max(0, (int)(cx - w / 2)), y1 = Math.Max(0, (int)(cy - h / 2));
        int x2 = Math.Min(f.Width - 1, (int)(cx + w / 2)), y2 = Math.Min(f.Height - 1, (int)(cy + h / 2));
        double ax = (x2 - x1 + 1) / 80.0, ay = (y2 - y1 + 1) / 80.0;
        var o = n.Net.Run(f.Sample(80, 80, ax, 0, x1 + ax / 2 - .5, 0, ay, y1 + ay / 2 - .5, rgb: false), 80, 80).Values.First();
        float max = o.Max(); var e = o.Select(x => MathF.Exp(x - max)).ToArray();
        return e[1] / e.Sum();
    })];

    public void Dispose() { foreach (var n in _nets) n.Net.Dispose(); }
}
