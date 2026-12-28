namespace Face.Vision;

/// <summary>The three networks behind one door. Loading takes a moment, so one copy is shared by the whole app.</summary>
sealed class FaceReader : IDisposable
{
    readonly FaceDetector _find = new();
    readonly FaceEncoder _encode = new();
    readonly PhotoCheck _alive = new();
    readonly Lock _one = new();

    public List<FoundFace> All(Frame f) { lock (_one) return _find.Find(f); }
    public float Live(Frame f, FoundFace face) { lock (_one) return _alive.LiveScore(f, face); }
    public float[] Encode(Frame f, FoundFace face) { lock (_one) return _encode.Encode(f, face); }

    /// <summary>Looks at a frame and compares the biggest face with the saved ones.</summary>
    public (Look Look, FoundFace? Face) Read(Frame f, TimeSpan at, IReadOnlyCollection<float[]> saved)
    {
        lock (_one)
        {
            var face = _find.Find(f).FirstOrDefault();
            if (face == null) return (new Look(at, false, 0, 0, 0, default, f.Brightness(new Box(0, 0, f.Width, f.Height))), null);
            var code = _encode.Encode(f, face);
            float match = saved.Count == 0 ? 0 : saved.Max(s => FaceEncoder.Similarity(s, code));
            float live = match >= FaceJudge.SamePersonTurned ? _alive.LiveScore(f, face) : 0;      // no need to ask about strangers
            return (new Look(at, true, match, live, face.Turn, face.Box, f.Brightness(face.Box)), face);
        }
    }

    public void Dispose() { _find.Dispose(); _encode.Dispose(); _alive.Dispose(); }
}
