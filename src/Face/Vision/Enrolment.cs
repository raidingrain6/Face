namespace Face.Vision;

/// <summary>Collects a new face from a few angles. Bad frames (dark, far away, two people) are skipped with a reason.</summary>
sealed class Enrolment
{
    readonly record struct Step(string Ask, int Count, Func<double, double, bool> Fits);
    const double T = .14;
    static readonly Step[] Steps =
    [
        new("Look straight at the camera", 5, (turn, _) => Math.Abs(turn) < .12),
        new("Turn your head a little to the left", 3, (turn, _) => turn is > T and < .7),
        new("Now a little to the right", 3, (turn, _) => turn is < -T and > -.7),
        new("Lift your chin a little", 2, (turn, tilt) => Math.Abs(turn) < .3 && tilt < -.05),
        new("And look straight once more", 3, (turn, _) => Math.Abs(turn) < .14),
    ];
    readonly List<float> _live = []; readonly List<(double Turn, double Tilt)> _first = [];
    int _step, _got; TimeSpan _last = TimeSpan.FromDays(-1), _stepAt; double _turn0, _tilt0;

    public List<float[]> Codes { get; } = [];
    public bool Done => _step >= Steps.Length;
    public double Progress => Codes.Count / (double)Steps.Sum(s => s.Count);
    public string Ask => Done ? "Got it" : Steps[_step].Ask;
    /// <summary>False when the photo check doubted this face, so unlocking will often ask for a head turn.</summary>
    public bool LooksAlive => _live.Count == 0 || _live.Average() >= FaceJudge.Alive;

    /// <summary>Returns what to show on screen.</summary>
    public string Add(TimeSpan at, int faces, FoundFace? face, double brightness, Func<float[]> encode, Func<float> live)
    {
        if (Done) return Ask;
        if (_stepAt == default) _stepAt = at;
        if (face == null) return "I can't see a face yet";
        if (faces > 1) return "Just you, please. I see more than one face";
        if (brightness < 45) return "It's too dark. Try facing a light";
        if (face.Box.W < 100) return "Come a bit closer";
        double turn = face.Turn - _turn0, tilt = face.Tilt - _tilt0;
        // A camera is rarely dead centre, so the first frames decide what "straight" means for you.
        bool fits = _step == 0 ? Math.Abs(face.Turn) < .45 : Steps[_step].Fits(turn, tilt);
        // Nobody should get stuck on an awkward angle: after a while, a smaller movement will do.
        if (!fits && at - _stepAt > TimeSpan.FromSeconds(8) && _step == 3) { _step++; _got = 0; _stepAt = at; return Ask; }
        if (!fits || at - _last < TimeSpan.FromSeconds(.22)) return Ask;

        var code = encode();
        if (Codes.Count > 0 && Codes.Max(c => FaceEncoder.Similarity(c, code)) < .45f) return "Keep the same face in view";
        _last = at; Codes.Add(code); _got++;
        if (_step == 0) _first.Add((face.Turn, face.Tilt));
        if (_step is 0 or 4) _live.Add(live());
        if (_got >= Steps[_step].Count)
        {
            if (_step == 0) { _turn0 = _first.Average(f => f.Turn); _tilt0 = _first.Average(f => f.Tilt); }
            _step++; _got = 0; _stepAt = at;
        }
        return Ask;
    }
}
