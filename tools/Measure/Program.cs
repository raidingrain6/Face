// Measures how well the face recognition works on the public LFW photo set.
//   dotnet run -c Release --project tools/Measure -- <folder with one sub-folder per person> [encoder]
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Face.Vision;

static Frame Load(string path)
{
    var b = new FormatConvertedBitmap(BitmapFrame.Create(new Uri(Path.GetFullPath(path))), PixelFormats.Bgr32, null, 0);
    var px = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(px, b.PixelWidth * 4, 0);
    return new Frame(px, b.PixelWidth, b.PixelHeight);
}

if (args[0] == "photo")
{
    using var d = new FaceDetector(); using var c = new PhotoCheck();
    foreach (var p in args.Skip(1)) { var f = Load(p); foreach (var x in d.Find(f, .3f)) Console.WriteLine($"{Path.GetFileName(p)} {f.Width}x{f.Height} face {x.Box.W:0}px score {x.Score:0.00} turn {x.Turn:0.00} live {string.Join(" / ", c.Scores(f, x).Select(s => s.ToString("0.000")))}"); }
    return;
}

var people = Directory.GetDirectories(args[0]).Select(d => (Name: Path.GetFileName(d), Files: Directory.GetFiles(d, "*.jpg").Order().Take(6).ToArray())).ToList();
var many = people.Where(p => p.Files.Length >= 4).ToList();
var one = people.Where(p => p.Files.Length < 4).Take(1500).Select(p => (p.Name, Files: p.Files.Take(1).ToArray())).ToList();
var jobs = many.Concat(one).SelectMany(p => p.Files.Select(f => (p.Name, File: f))).ToList();
var enc = new ConcurrentBag<(string Name, string File, float[] V)>(); int missed = 0; var sw = Stopwatch.StartNew();
Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
    () => (D: new FaceDetector(), E: new FaceEncoder(args.Length > 1 ? args[1] : "sface.onnx")),
    (j, _, m) =>
    {
        var f = Load(j.File); var face = m.D.Find(f).MinBy(x => Math.Abs(x.Box.X + x.Box.W / 2 - f.Width / 2.0) + Math.Abs(x.Box.Y + x.Box.H / 2 - f.Height / 2.0));
        if (face == null) Interlocked.Increment(ref missed); else enc.Add((j.Name, j.File, m.E.Encode(f, face)));
        return m;
    }, m => { m.D.Dispose(); m.E.Dispose(); });
Console.WriteLine($"{jobs.Count} photos, {missed} with no face found, {sw.Elapsed.TotalSeconds:0}s");

// Same decision as the app: enrol a person with their first 3 photos, compare a new photo with the closest of them.
var by = enc.GroupBy(e => e.Name).ToDictionary(g => g.Key, g => g.OrderBy(x => x.File).Select(x => x.V).ToArray());
var enrolled = by.Where(p => p.Value.Length >= 4).ToList();
var same = enrolled.SelectMany(p => p.Value.Skip(3).Select(v => p.Value.Take(3).Max(t => FaceEncoder.Similarity(t, v)))).ToArray();
var other = enrolled.AsParallel().SelectMany(p => by.Where(o => o.Key != p.Key).Select(o => p.Value.Take(3).Max(t => FaceEncoder.Similarity(t, o.Value[^1])))).ToArray();
Console.WriteLine($"{enrolled.Count} people enrolled, {same.Length} genuine tries, {other.Length} stranger tries");
foreach (var t in new[] { .30, .363, .40, .42, .45, .48, .50, .55, .60 })
    Console.WriteLine($"  threshold {t:0.000}: owner let in {100.0 * same.Count(s => s >= t) / same.Length:0.00}%   strangers let in {other.Count(s => s >= t)} of {other.Length} ({100.0 * other.Count(s => s >= t) / other.Length:0.0000}%)");
