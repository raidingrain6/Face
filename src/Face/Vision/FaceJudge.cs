namespace Face.Vision;

/// <summary>What one camera frame told us. <see cref="Match"/> is the similarity to the closest saved face.</summary>
readonly record struct Look(TimeSpan At, bool HasFace, float Match, float Live, double Turn, Box Box, double Brightness = 128);

enum Hint { LookAtCamera, ComeCloser, TooDark, Checking, NotRecognised, TurnLeft, TurnRight, BackToCentre, Unlocked }

/// <summary>
/// Decides, frame by frame, whether to unlock. One lucky frame is never enough:
/// several frames in a row must match a saved face, and the face has to look alive.
/// If that second part is unclear (or always, in strict mode) you are asked to turn your head,
/// which a photo can't do.
/// </summary>
sealed class FaceJudge(bool strict, Random? random = null)
{
    public const float SamePerson = .50f, SamePersonTurned = .36f, Alive = .60f;
    const int Needed = 4, Window = 8;
    const double TurnNeeded = .38, Centre = .20;
    static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(.7), StepTime = TimeSpan.FromSeconds(6);

    readonly Random _random = random ?? Random.Shared;
    readonly List<Look> _recent = [];
    readonly Queue<int> _steps = new();     // +1 = your left, -1 = your right
    double _straight; bool _returning, _turning; TimeSpan _stepStart;
    public bool Unlocked { get; private set; }
    public bool TurnedDown { get; private set; }      // someone else's face was clearly there

    public Hint Next(Look l)
    {
        if (Unlocked) return Hint.Unlocked;
        if (!l.HasFace)
        {
            if (_recent.Count > 0 && l.At - _recent[^1].At > MaxGap) Reset();
            return l.Brightness < 35 ? Hint.TooDark : Hint.LookAtCamera;
        }
        if (_recent.Count > 0 && (l.At - _recent[^1].At > MaxGap || Jumped(_recent[^1].Box, l.Box))) Reset();   // a different face slid in
        _recent.Add(l); if (_recent.Count > Window) _recent.RemoveAt(0);
        if (_turning) return Challenge(l);

        if (l.Box.W < 70) return Hint.ComeCloser;
        if (l.Brightness < 35) return Hint.TooDark;
        var good = _recent.Where(x => x.Match >= SamePerson).ToList();
        if (good.Count < Needed)
        {
            if (_recent.Count == Window && good.Count == 0) { TurnedDown = true; return Hint.NotRecognised; }
            return Hint.Checking;
        }
        bool alive = good.Average(x => x.Live) >= Alive;
        if (alive && !strict) return Open();
        if (good.Count < Needed + 2 && !strict) return Hint.Checking;       // a couple more frames may settle it
        if (strict && !alive) return _recent.Count == Window ? Hint.NotRecognised : Hint.Checking;

        _straight = good.Select(x => x.Turn).Order().ElementAt(good.Count / 2);
        int first = _random.Next(2) == 0 ? 1 : -1;
        _steps.Clear(); _steps.Enqueue(first); _steps.Enqueue(-first);
        _turning = true; _returning = false; _stepStart = l.At;
        return Ask();
    }

    Hint Challenge(Look l)
    {
        if (l.At - _stepStart > StepTime || l.Match < SamePersonTurned && ++_strikes > 3) { Reset(); return Hint.LookAtCamera; }
        if (l.Match >= SamePersonTurned) _strikes = 0;
        double moved = l.Turn - _straight;
        if (_returning)
        {
            if (Math.Abs(moved) > Centre || l.Match < SamePerson) return Hint.BackToCentre;
            if (_steps.Count == 0) return Open();
            _returning = false; _stepStart = l.At;
        }
        else if (moved * _steps.Peek() > TurnNeeded) { _steps.Dequeue(); _returning = true; _stepStart = l.At; return Hint.BackToCentre; }
        return Ask();
    }
    int _strikes;

    Hint Ask() => _steps.Peek() > 0 ? Hint.TurnLeft : Hint.TurnRight;
    Hint Open() { Unlocked = true; return Hint.Unlocked; }
    void Reset() { _recent.Clear(); _steps.Clear(); _turning = _returning = false; _strikes = 0; }
    static bool Jumped(Box a, Box b)
    {
        double dx = a.X + a.W / 2 - b.X - b.W / 2, dy = a.Y + a.H / 2 - b.Y - b.H / 2;
        return Math.Sqrt(dx * dx + dy * dy) > .8 * Math.Max(a.W, b.W) || b.W > a.W * 1.8 || a.W > b.W * 1.8;
    }
}
