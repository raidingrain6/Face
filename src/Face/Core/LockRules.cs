namespace Face;

/// <summary>Remembers which apps are unlocked right now and when each has to lock again. No Windows calls, so it can be tested.</summary>
sealed class LockRules(Func<TimeSpan> now)
{
    sealed class Session { public TimeSpan? LeftAt; public TimeSpan? NoWindowSince; }
    static readonly TimeSpan SwitchGrace = TimeSpan.FromSeconds(2), ClosedAfter = TimeSpan.FromSeconds(5);

    readonly Lock _one = new();
    readonly Dictionary<string, Session> _open = [];
    string? _front; TimeSpan? _pausedUntil;

    /// <summary>How long an app may sit in the background before it locks again. Null: only once it is closed.</summary>
    public TimeSpan? LockAfter { get; set; } = TimeSpan.FromMinutes(5);

    public bool Paused { get { lock (_one) return _pausedUntil is { } t && now() < t; } }
    public void Pause(TimeSpan time) { lock (_one) _pausedUntil = now() + time; }
    public void Resume() { lock (_one) _pausedUntil = null; }

    public bool IsOpen(string exe) { lock (_one) return _pausedUntil is { } t && now() < t || _open.ContainsKey(exe); }

    public void Unlock(string exe) { lock (_one) _open[exe] = new Session { LeftAt = _front == exe ? null : now() }; }
    public void Lock(string exe) { lock (_one) _open.Remove(exe); }
    public void LockAll() { lock (_one) { _open.Clear(); _pausedUntil = null; } }

    /// <summary>Tell it which locked app is in front (null: something else).</summary>
    public void InFront(string? exe)
    {
        lock (_one)
        {
            if (exe == _front) return;
            if (_front != null && _open.TryGetValue(_front, out var was)) was.LeftAt = now();
            if (exe != null && _open.TryGetValue(exe, out var s)) s.LeftAt = null;
            _front = exe;
        }
    }

    /// <summary>Call regularly with the apps that have a window on screen. Returns the ones that just locked again.</summary>
    public List<string> Tick(IReadOnlySet<string> withWindows)
    {
        lock (_one)
        {
            var due = new List<string>();
            foreach (var (exe, s) in _open)
            {
                if (withWindows.Contains(exe)) s.NoWindowSince = null; else s.NoWindowSince ??= now();
                bool closed = s.NoWindowSince is { } t && now() - t >= ClosedAfter;
                bool away = LockAfter is { } limit && s.LeftAt is { } left && now() - left >= (limit < SwitchGrace ? SwitchGrace : limit);
                if (closed || away) due.Add(exe);
            }
            foreach (var e in due) _open.Remove(e);
            return due;
        }
    }
}
