using Face;
using Face.Vision;

namespace FaceTests;

public class LockRuleTests
{
    TimeSpan _now = TimeSpan.FromHours(1);
    readonly LockRules _r;
    public LockRuleTests() => _r = new LockRules(() => _now) { LockAfter = TimeSpan.FromMinutes(5) };
    void Pass(double seconds) => _now += TimeSpan.FromSeconds(seconds);
    static readonly HashSet<string> Chat = ["chat.exe"], None = [];

    [Fact] public void Starts_locked() => Assert.False(_r.IsOpen("chat.exe"));

    [Fact] public void Stays_open_while_in_front()
    {
        _r.InFront("chat.exe"); _r.Unlock("chat.exe"); Pass(3600);
        Assert.Empty(_r.Tick(Chat)); Assert.True(_r.IsOpen("chat.exe"));
    }
    [Fact] public void Locks_after_the_time_away()
    {
        _r.InFront("chat.exe"); _r.Unlock("chat.exe"); _r.InFront(null); Pass(299); Assert.Empty(_r.Tick(Chat));
        Pass(1); Assert.Equal(["chat.exe"], _r.Tick(Chat)); Assert.False(_r.IsOpen("chat.exe"));
    }
    [Fact] public void Coming_back_restarts_the_clock()
    {
        _r.InFront("chat.exe"); _r.Unlock("chat.exe"); _r.InFront(null); Pass(290); _r.InFront("chat.exe"); Pass(50); _r.InFront(null); Pass(290);
        Assert.Empty(_r.Tick(Chat)); Assert.True(_r.IsOpen("chat.exe"));
    }
    [Fact] public void Locks_soon_after_it_is_closed()
    {
        _r.InFront("chat.exe"); _r.Unlock("chat.exe"); _r.Tick(None); Pass(4); Assert.Empty(_r.Tick(None)); Pass(1); Assert.Single(_r.Tick(None));
    }
    [Fact] public void A_short_gap_between_splash_and_main_window_is_fine()
    {
        _r.InFront("chat.exe"); _r.Unlock("chat.exe"); _r.Tick(None); Pass(4); _r.Tick(Chat); Pass(4); Assert.Empty(_r.Tick(None)); Assert.True(_r.IsOpen("chat.exe"));
    }
    [Fact] public void Only_when_closed_never_locks_in_the_background()
    {
        _r.LockAfter = null; _r.InFront("chat.exe"); _r.Unlock("chat.exe"); _r.InFront(null); Pass(1e6); Assert.Empty(_r.Tick(Chat));
    }
    [Fact] public void As_soon_as_I_leave_has_a_tiny_grace()
    {
        _r.LockAfter = TimeSpan.Zero; _r.InFront("chat.exe"); _r.Unlock("chat.exe"); _r.InFront(null); Pass(1); Assert.Empty(_r.Tick(Chat)); Pass(1); Assert.Single(_r.Tick(Chat));
    }
    [Fact] public void Unlocking_without_ever_using_it_still_times_out()
    {
        _r.Unlock("chat.exe"); Pass(300); Assert.Single(_r.Tick(Chat));
    }
    [Fact] public void Pause_opens_everything_and_ends_by_itself()
    {
        _r.Pause(TimeSpan.FromMinutes(15)); Assert.True(_r.IsOpen("chat.exe")); Pass(15 * 60); Assert.False(_r.IsOpen("chat.exe")); Assert.False(_r.Paused);
    }
    [Fact] public void Lock_all_also_ends_a_pause()
    {
        _r.Unlock("chat.exe"); _r.Pause(TimeSpan.FromMinutes(15)); _r.LockAll(); Assert.False(_r.IsOpen("chat.exe"));
    }
}

public class JudgeTests
{
    static readonly Box Here = new(200, 100, 200, 220);
    static Look L(int i, float match, float live = 1, double turn = 0, Box? box = null) => new(TimeSpan.FromMilliseconds(i * 100), true, match, live, turn, box ?? Here);
    static Hint Feed(FaceJudge j, int from, int n, float match, float live = 1, double turn = 0) { var h = Hint.Checking; for (int i = 0; i < n; i++) h = j.Next(L(from + i, match, live, turn)); return h; }

    [Fact] public void Lets_you_in_after_four_good_frames()
    {
        var j = new FaceJudge(false); Assert.NotEqual(Hint.Unlocked, Feed(j, 0, 3, .8f)); Assert.Equal(Hint.Unlocked, Feed(j, 3, 1, .8f));
    }
    [Fact] public void Never_lets_a_stranger_in()
    {
        var j = new FaceJudge(false); Assert.Equal(Hint.NotRecognised, Feed(j, 0, 500, .45f)); Assert.False(j.Unlocked); Assert.True(j.TurnedDown);
    }
    [Fact] public void One_lucky_frame_is_not_enough()
    {
        var j = new FaceJudge(false); for (int i = 0; i < 300; i++) j.Next(L(i, i % 6 == 0 ? .7f : .3f)); Assert.False(j.Unlocked);
    }
    [Fact] public void A_photo_is_asked_to_turn_and_cannot()
    {
        var j = new FaceJudge(false); var h = Feed(j, 0, 8, .8f, .05f); Assert.True(h is Hint.TurnLeft or Hint.TurnRight);
        for (int i = 8; i < 400; i++) j.Next(L(i, .8f, .05f, .06 * Math.Sin(i / 5.0)));     // wobbling the photo barely moves the nose
        Assert.False(j.Unlocked);
    }
    [Theory, InlineData(1), InlineData(2), InlineData(3)] public void A_real_head_can_turn_both_ways(int seed)
    {
        var j = new FaceJudge(true, new Random(seed)); int i = 0; double turn = 0; var h = Hint.Checking;
        for (; i < 200 && !j.Unlocked; i++)
        {
            double want = h == Hint.TurnLeft ? .5 : h == Hint.TurnRight ? -.5 : 0; turn += Math.Clamp(want - turn, -.1, .1);
            h = j.Next(L(i, .8f - (float)Math.Abs(turn) * .5f, 1, turn));
        }
        Assert.True(j.Unlocked);
    }
    [Fact] public void Turning_the_wrong_way_does_not_count()
    {
        var j = new FaceJudge(true, new Random(1)); var h = Feed(j, 0, 5, .8f); double wrong = h == Hint.TurnLeft ? -.5 : .5; Feed(j, 5, 100, .7f, 1, wrong); Assert.False(j.Unlocked);
    }
    [Fact] public void Strict_mode_always_asks_and_still_refuses_photos()
    {
        var real = new FaceJudge(true); Assert.True(Feed(real, 0, 5, .8f) is Hint.TurnLeft or Hint.TurnRight);
        var photo = new FaceJudge(true); Assert.Equal(Hint.NotRecognised, Feed(photo, 0, 50, .8f, .1f));
    }
    [Fact] public void Swapping_faces_mid_way_starts_over()
    {
        var j = new FaceJudge(false); Feed(j, 0, 3, .8f); j.Next(L(3, .8f, 1, 0, new Box(900, 100, 200, 220))); Assert.False(j.Unlocked);
    }
    [Fact] public void Frames_from_long_ago_do_not_count()
    {
        var j = new FaceJudge(false); Feed(j, 0, 3, .8f); j.Next(L(60, .8f)); Assert.False(j.Unlocked);
    }
}

public class PinTests
{
    static readonly DateTime T = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    [Theory, InlineData("123"), InlineData("12a4"), InlineData("0000"), InlineData("1234"), InlineData("987654"), InlineData("1234567890123")] public void Refuses_bad_pins(string p) => Assert.NotNull(Pin.Problem(p));
    [Theory, InlineData("4826"), InlineData("250819"), InlineData("739105862041")] public void Accepts_good_pins(string p) => Assert.Null(Pin.Problem(p));
    [Fact] public void Right_pin_opens_wrong_does_not() { var p = Pin.Create("4826", 1000); Assert.False(p.Try("4827", T)); Assert.True(p.Try("4826", T)); Assert.Equal(0, p.Wrong); }
    [Fact] public void Five_wrong_tries_make_you_wait_even_with_the_right_pin()
    {
        var p = Pin.Create("4826", 1000); for (int i = 0; i < 5; i++) p.Try("1111", T);
        Assert.Equal(30, p.Wait(T).TotalSeconds); Assert.False(p.Try("4826", T.AddSeconds(29))); Assert.True(p.Try("4826", T.AddSeconds(30)));
    }
    [Fact] public void The_wait_grows_to_an_hour()
    {
        var p = Pin.Create("4826", 1); var t = T; double last = 0;
        for (int i = 0; i < 20; i++) { p.Try("1111", t); double w = p.Wait(t).TotalSeconds; Assert.True(w >= last && w <= 3600); last = w; t = t.AddSeconds(w + 1); }
        Assert.Equal(3600, last);
    }
    [Fact] public void Same_pin_is_stored_differently_each_time() => Assert.NotEqual(Pin.Create("4826", 1).Hash, Pin.Create("4826", 1).Hash);
}

public class VaultTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "face-test-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact] public void Remembers_everything_and_the_file_is_unreadable()
    {
        var v = new Vault(_dir); v.Data.Pin = Pin.Create("4826", 1000); v.Data.Apps.Add(new LockedApp { Name = "Chat", Exe = "chat.exe" }); v.Data.Faces.Add(new SavedFace { Name = "Somebody", Codes = [[.1f, .2f]] }); v.Save();
        var raw = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(_dir, "face.dat"))); Assert.DoesNotContain("chat.exe", raw); Assert.DoesNotContain("Somebody", raw);
        var again = new Vault(_dir); Assert.True(again.TryPin("4826")); Assert.Equal("chat.exe", again.Data.Apps[0].Exe); Assert.Equal(.2f, again.FaceCodes.First()[1]);
    }
    [Fact] public void Wrong_tries_survive_a_restart()
    {
        var v = new Vault(_dir); v.Data.Pin = Pin.Create("4826", 1000); v.Save(); for (int i = 0; i < 5; i++) v.TryPin("1111"); Assert.False(new Vault(_dir).TryPin("4826"));
    }
    [Fact] public void Removing_a_face_really_removes_it()
    {
        var v = new Vault(_dir); v.Data.Faces.Add(new SavedFace { Codes = [[1f]] }); v.Save(); v.Data.Faces.Clear(); v.Save(); Assert.Empty(new Vault(_dir).FaceCodes);
    }
    [Fact] public void A_damaged_file_is_kept_aside() { Directory.CreateDirectory(_dir); File.WriteAllText(Path.Combine(_dir, "face.dat"), "junk"); Assert.False(new Vault(_dir).Ready); Assert.True(File.Exists(Path.Combine(_dir, "face.dat.broken"))); }
}

public class AppMatchTests
{
    static readonly LockedApp Chat = new() { Name = "Chat", Exe = "chat.exe", Product = "Chat", Company = "Chat Inc", Original = "chat.exe" };
    [Fact] public void Same_app_after_an_update() => Assert.True(Chat.Is(new("chat.exe", "Chat", "Chat Inc", "chat.exe")));
    [Fact] public void A_renamed_copy_is_still_the_app() => Assert.True(Chat.Is(new("homework.exe", "Chat", "Chat Inc", "chat.exe")));
    [Fact] public void Another_program_with_the_same_file_name_is_not() => Assert.False(Chat.Is(new("chat.exe", "Other thing", "Other", "chat.exe")));
    [Fact] public void Unrelated_programs_are_left_alone() => Assert.False(Chat.Is(new("notepad.exe", null, null, null)));
    [Theory, InlineData("explorer.exe"), InlineData("Explorer.EXE"), InlineData("dwm.exe"), InlineData("face.exe")] public void Windows_itself_cannot_be_locked(string exe) => Assert.False(LockedApp.CanLock(exe));
}

public class EnrolmentTests
{
    static FoundFace F(double turn, double tilt = .5) => new(new Box(200, 100, 200, 220), [new(0, 0), new(100, 0), new(50 + turn * 50, tilt * 100), new(20, 100), new(80, 100)], .9f);
    static string Add(Enrolment e, int i, FoundFace? f, int faces = 1, double light = 120, float[]? code = null) => e.Add(TimeSpan.FromMilliseconds(i * 250), faces, f, light, () => code ?? [1, 0], () => 1);

    [Fact] public void Collects_all_angles()
    {
        var e = new Enrolment(); int i = 1;
        foreach (var (turn, tilt, n) in new[] { (.05, .5, 5), (.4, .5, 3), (-.3, .5, 3), (.05, .4, 2), (.05, .5, 3) }) for (int k = 0; k < n; k++) Add(e, i++, F(turn, tilt));
        Assert.True(e.Done); Assert.Equal(16, e.Codes.Count); Assert.Equal(1, e.Progress);
    }
    [Fact] public void Skips_bad_frames()
    {
        var e = new Enrolment(); Assert.Contains("can't see", Add(e, 1, null)); Assert.Contains("more than one", Add(e, 2, F(0), 2)); Assert.Contains("dark", Add(e, 3, F(0), 1, 20)); Assert.Empty(e.Codes);
    }
    [Fact] public void Will_not_mix_two_people() { var e = new Enrolment(); Add(e, 1, F(0)); Add(e, 2, F(0), code: [0, 1]); Assert.Single(e.Codes); }
    [Fact] public void Nobody_gets_stuck_on_lifting_their_chin()
    {
        var e = new Enrolment(); int i = 1; foreach (var (turn, n) in new[] { (0.0, 5), (.4, 3), (-.4, 3), (0.0, 60) }) for (int k = 0; k < n; k++) Add(e, i++, F(turn)); Assert.True(e.Done);
    }
}
