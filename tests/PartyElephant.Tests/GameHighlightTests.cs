using System.Numerics;
using PartyElephant.Game.Highlights;

namespace PartyElephant.Tests;

/// <summary>The highlight layer of the TV broadcast: event director, ring buffer, replay queue, rails, camera rigs (game/src/Broadcast/Logic).</summary>
public class GameHighlightTests
{
    private static HlKart K(int id, float x, float z, int place = 5, float heading = 0, int state = 0) => new(id, new Vector3(x, 0, z), heading, 25, state, place);

    private static Dictionary<int, HlKart> Field(params HlKart[] ks) => ks.ToDictionary(k => k.Id);

    private static HlEvent E(HlKind k, double t, int actor, int place = 2, float value = 12, int other = -1) => new(k, t, actor, other, new Vector3(actor, 0, 0), value, place);

    private static void Step(HighlightDirector d, double seconds, Dictionary<int, HlKart> f)
    {
        for (double t = 0; t < seconds; t += 1 / 30.0) d.Update(1 / 30.0, f);
    }

    // ---------------------------------------------------------------- event director

    [Fact]
    public void Priority_rises_for_the_front_and_for_big_numbers_and_falls_at_the_back()
    {
        int front = HlTable.Priority(E(HlKind.Crash, 1, 1, place: 1, value: 20));
        int mid = HlTable.Priority(E(HlKind.Crash, 1, 1, place: 9, value: 12));
        int back = HlTable.Priority(E(HlKind.Crash, 1, 1, place: 30, value: 10));
        Assert.True(front > mid && mid > back);
        Assert.True(HlTable.Priority(E(HlKind.Jump, 1, 1, place: 5, value: 1.8f)) > HlTable.Priority(E(HlKind.Jump, 1, 1, place: 5, value: 0.7f)));
        Assert.True(HlTable.Priority(E(HlKind.Overtake, 1, 1, place: 2, value: 1)) > HlTable.Priority(E(HlKind.Overtake, 1, 1, place: 2, value: 6)));
    }

    [Fact]
    public void A_low_priority_event_is_not_filmed_at_all()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 25));
        Assert.False(d.Push(E(HlKind.ItemPickup, 1, 1, place: 25), f));
        Step(d, 1, f);
        Assert.Null(d.Current);
    }

    [Fact]
    public void An_event_starts_a_shot_with_its_kind_s_camera_and_it_ends_after_its_length()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 2), K(2, 0, 20, 1));
        Assert.True(d.Push(E(HlKind.Crash, 1, 1, place: 2, value: 18), f));
        d.Update(1 / 30.0, f);
        Assert.NotNull(d.Current);
        Assert.Equal(CamRig.LowTight, d.Current!.Rig);
        Assert.Equal(1, d.Current.Subject);
        Assert.True(d.Cut);
        Step(d, HlTable.Of(HlKind.Crash).ShotSeconds + 0.2, f);
        Assert.Null(d.Current);
    }

    [Fact]
    public void A_shot_on_air_is_not_cut_before_the_minimum_length_and_only_by_a_clearly_bigger_event()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 3), K(2, 0, 30, 1), K(3, 0, 60, 2));
        d.Push(E(HlKind.Overtake, 1, 1, place: 3, value: 3, other: 3), f);
        d.Update(1 / 30.0, f);
        int first = d.Current!.No;
        // a slightly bigger event: no preemption
        d.Push(E(HlKind.Crash, 1, 2, place: 4, value: 12), f);
        Step(d, 2.0, f);
        Assert.Equal(first, d.Current!.No);
        // a much bigger one, after the minimum length: cuts
        d.Push(E(HlKind.LeadChange, 2, 2, place: 1, value: 1), f);
        Step(d, 0.1, f);
        Assert.NotEqual(first, d.Current!.No);
        Assert.Equal(2, d.Current.Subject);
    }

    [Fact]
    public void A_very_big_event_waits_for_the_minimum_length_too_so_there_is_no_jarring_double_cut()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 3), K(2, 0, 30, 1));
        d.Push(E(HlKind.Overtake, 1, 1, place: 3, value: 3), f);
        d.Update(1 / 30.0, f);
        int first = d.Current!.No;
        d.Push(E(HlKind.Finish, 1, 2, place: 1), f);
        Step(d, 0.5, f);
        Assert.Equal(first, d.Current!.No);
        Step(d, 0.5, f);
        Assert.NotEqual(first, d.Current!.No);
        Assert.Equal(CamRig.Finish, d.Current.Rig);
    }

    [Fact]
    public void The_same_kart_and_kind_is_not_filmed_again_inside_the_cooldown()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 2));
        Assert.True(d.Push(E(HlKind.Crash, 1, 1, value: 15), f));
        Assert.False(d.Push(E(HlKind.Crash, 1.5, 1, value: 15), f));
        Step(d, HlTable.Of(HlKind.Crash).Cooldown + 0.1, f);
        Assert.True(d.Push(E(HlKind.Crash, 5, 1, value: 15), f));
    }

    [Fact]
    public void A_second_action_goes_to_the_inset_when_it_cannot_cut_the_main_shot()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 1), K(2, 0, 30, 2), K(3, 0, 60, 3));
        d.Push(E(HlKind.LeadChange, 1, 1, place: 1), f);
        d.Update(1 / 30.0, f);
        d.Push(E(HlKind.Crash, 1, 3, place: 3, value: 16), f);
        Step(d, 0.3, f);
        Assert.Equal(1, d.Current!.Subject);
        Assert.NotNull(d.Pip);
        Assert.Equal(3, d.Pip!.Subject);
        Step(d, HighlightDirector.PipSeconds + 0.3, f);
        Assert.Null(d.Pip);
    }

    [Fact]
    public void A_kind_rotates_through_its_cameras_and_never_uses_a_rail_twice_in_a_row()
    {
        var rails = new RailSet(600, (s, lat) => (new Vector3(lat, 0, -s), 0, -1, 6), 64);
        var d = new HighlightDirector { Rails = rails };
        var rigs = new List<CamRig>(); var railIdx = new List<int>();
        for (int i = 0; i < 6; i++)
        {
            var f = Field(K(1, 0, -100 - i * 50, 2));
            d.Push(E(HlKind.Overtake, i * 10, 1, place: 2, value: 2, other: -1), f);
            Step(d, 0.1, f);
            rigs.Add(d.Current!.Rig);
            if (d.Current.Rail is { } r) railIdx.Add(r.Index);
            Step(d, 5, f);
            Assert.Null(d.Current);
        }
        Assert.True(rigs.Distinct().Count() >= 2);
        for (int i = 1; i < rigs.Count; i++) Assert.False(rigs[i] == CamRig.Rail && rigs[i - 1] == CamRig.Rail);
    }

    [Fact]
    public void A_new_shot_keeps_the_side_of_the_last_camera_and_a_shot_on_the_same_kart_blends()
    {
        var d = new HighlightDirector { LastCamSide = -1 };
        var f = Field(K(1, 0, 0, 2));
        d.Push(E(HlKind.ItemUse, 1, 1, place: 2), f);
        d.Update(1 / 30.0, f);
        Assert.Equal(-1, d.Current!.Side);
        Assert.True(d.Cut);
        Step(d, 3.0, f);
        d.Push(E(HlKind.BoostChain, 5, 1, place: 2), f);
        d.Update(1 / 30.0, f);
        Assert.NotNull(d.Current);
        Assert.True(d.Current!.Blend);
        Assert.False(d.Cut);
    }

    [Fact]
    public void Hold_keeps_candidates_but_starts_no_shot_and_disabled_clears_everything()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 1));
        d.Hold = true;
        d.Push(E(HlKind.LeadChange, 1, 1, place: 1), f);
        Step(d, 0.5, f);
        Assert.Null(d.Current);
        d.Hold = false;
        Step(d, 0.1, f);
        Assert.NotNull(d.Current);
        d.Enabled = false;
        d.Update(0.1, f);
        Assert.Null(d.Current);
        Assert.False(d.Push(E(HlKind.Crash, 9, 1, value: 20), f));
    }

    [Fact]
    public void A_busy_stretch_raises_the_bar_so_not_every_event_gets_a_shot_but_a_big_one_always_does()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 5), K(2, 0, 20, 6), K(3, 0, 40, 4), K(4, 0, 60, 7), K(5, 0, 80, 3));
        int shots = 0;
        for (int i = 1; i <= 5; i++)
        {
            if (d.Push(E(HlKind.Overtake, i, i, place: 5, value: 5), f)) shots++;
            Step(d, 4.0, f);
        }
        Assert.InRange(shots, 2, 4);                              // the first few get through, then the bar rises
        Assert.True(d.Push(E(HlKind.Finish, 30, 5, place: 1), f)); // a very big one always does
    }

    [Fact]
    public void An_event_that_outranks_the_shot_on_air_waits_for_the_minimum_length_instead_of_going_to_the_inset()
    {
        var d = new HighlightDirector();
        var f = Field(K(1, 0, 0, 5), K(2, 0, 30, 1));
        d.Push(E(HlKind.Overtake, 1, 1, place: 5, value: 4), f);
        d.Update(1 / 30.0, f);
        d.Push(E(HlKind.LeadChange, 1, 2, place: 1), f);
        Step(d, 0.3, f);
        Assert.Null(d.Pip);
        Assert.Equal(1, d.Current!.Subject);
        Step(d, 1.5, f);
        Assert.Equal(2, d.Current!.Subject);
    }

    [Fact]
    public void A_fixed_camera_backs_off_with_a_kart_that_rolls_on_and_never_sits_inside_it()
    {
        var rigs = new CamRigs();
        var far = K(1, 0, -80);
        foreach (var rig in new[] { CamRig.LowTight, CamRig.Crane })
        {
            var p = rigs.Compute(new RigIn(rig, 1, far, null, Vector3.Zero, new Vector3(0, 0, -1), 1, null, default, default, 6, 0), 0.016);
            Assert.True(new Vector2(p.Pos.X - far.Pos.X, p.Pos.Z - far.Pos.Z).Length() <= 26.5f, rig.ToString());
        }
        var onTop = K(1, 0, -13);
        var q = rigs.Compute(new RigIn(CamRig.LowTight, 0, onTop, null, Vector3.Zero, new Vector3(0, 0, -1), 1, null, default, default, 6, 0), 0.016);
        Assert.True(new Vector2(q.Pos.X - onTop.Pos.X, q.Pos.Z - onTop.Pos.Z).Length() >= 5.9f);
    }

    [Fact]
    public void A_kart_driving_close_past_a_fixed_camera_slides_it_aside_without_a_jump_or_a_whip_pan()
    {
        // the kart drives straight through the event, 1.5 m to the camera's side of the line, at 25 m/s (0.42 m a frame)
        foreach (var rig in new[] { CamRig.LowTight, CamRig.Crane })
        {
            var rigs = new CamRigs();
            Vector3? prev = null; Vector3? prevDir = null;
            for (float z = 5; z > -40; z -= 25f / 60f)
            {
                var k = K(1, 1.5f, z);
                var p = rigs.Compute(new RigIn(rig, 0.5, k, null, Vector3.Zero, new Vector3(0, 0, -1), 1, null, default, default, 6, 0), 1 / 60.0);
                var dir = Vector3.Normalize(p.Look - p.Pos);
                if (prev is { } q) Assert.True((p.Pos - q).Length() < 1.0f, $"{rig}: the lens jumped {(p.Pos - q).Length():0.00} m at z={z:0.0}");
                if (prevDir is { } pd) Assert.True(MathF.Acos(Math.Clamp(Vector3.Dot(pd, dir), -1f, 1f)) * 180f / MathF.PI < 12f, $"{rig}: whip pan at z={z:0.0}");
                prev = p.Pos; prevDir = dir;
            }
        }
    }

    // ---------------------------------------------------------------- rails and rigs

    [Fact]
    public void Rails_are_placed_outside_a_bend_and_picked_ahead_of_the_kart()
    {
        // a circle of radius 100 driven clockwise (the road bends to the right): rails go to the left (outside)
        float R = 100f, L = 2 * MathF.PI * R;
        RailSet.TrackAt at = (s, lat) =>
        {
            float a = s / R; // clockwise seen from above with X right, Z down
            var pos = new Vector3(MathF.Sin(a) * (R - lat), 0, -MathF.Cos(a) * (R - lat));
            return (pos, MathF.Cos(a), MathF.Sin(a), 6f);
        };
        var set = new RailSet(L, at, 60);
        Assert.True(set.Rails.Count >= 8);
        foreach (var r in set.Rails) Assert.True(new Vector2(r.Pos.X, r.Pos.Z).Length() > R + 6, "outside of the circle");
        var p = at(0, 0);
        var fwd = new Vector3(p.Tx, 0, p.Tz);
        var pick = set.Pick(p.Pos, fwd, 20, 120);
        Assert.NotNull(pick);
        Assert.True(Vector3.Dot(Vector3.Normalize(pick!.Value.Pos - p.Pos), fwd) > 0.5f);
    }

    [Fact]
    public void Fixed_cameras_are_functions_of_the_anchor_so_a_replay_of_the_shot_looks_the_same()
    {
        var rigs1 = new CamRigs(); var rigs2 = new CamRigs();
        var s1 = K(1, 0, 0); var s2 = K(1, 1, -5);       // while the kart is near, a fixed camera does not move with it
        foreach (var rig in new[] { CamRig.LowTight, CamRig.LongLens, CamRig.Crane })
        {
            var a = rigs1.Compute(new RigIn(rig, 0.5, s1, null, new Vector3(0, 0, 0), new Vector3(0, 0, -1), 1, null, default, default, 6, 0), 1 / 60.0);
            var b = rigs2.Compute(new RigIn(rig, 0.5, s2, null, new Vector3(0, 0, 0), new Vector3(0, 0, -1), 1, null, default, default, 6, 0), 1 / 60.0);
            Assert.Equal(a.Pos, b.Pos);
        }
        var ll = rigs1.Compute(new RigIn(CamRig.LongLens, 0, s1, null, Vector3.Zero, new Vector3(0, 0, -1), 1, null, default, default, 6, 0), 0.016);
        Assert.InRange(ll.Fov, 14, 40);
    }

    [Fact]
    public void The_chase_camera_follows_behind_and_smooths_the_heading()
    {
        var rigs = new CamRigs();
        var k = K(1, 0, 0, heading: 0);
        var p0 = rigs.Compute(new RigIn(CamRig.Chase, 0, k, null, Vector3.Zero, new Vector3(0, 0, -1), 1, null, default, default, 6, 0), 0.016);
        Assert.True(p0.Pos.Z > 0);                // behind a kart that faces -Z
        var turned = k with { Heading = MathF.PI / 2 };
        var p1 = rigs.Compute(new RigIn(CamRig.Chase, 0.1, turned, null, Vector3.Zero, new Vector3(1, 0, 0), 1, null, default, default, 6, 0), 0.016);
        Assert.True(MathF.Abs(rigs.Yaw) < MathF.PI / 2 * 0.5f, "the camera turns slowly, not at once");
    }

    // ---------------------------------------------------------------- ring buffer

    private static HlKartState[] Frame(int n, float x, float z = 0) => Enumerable.Range(0, n).Select(i => new HlKartState { Id = i + 1, X = x + i, Z = z, Pl = i + 1 }).ToArray();

    private static void Fill(ReplayDirector r, double from, double to, int karts = 4, double hz = 30)
    {
        for (double t = from; t <= to + 1e-9; t += 1 / hz) r.Record(t, Frame(karts, (float)(t * 10)));
    }

    [Fact]
    public void The_buffer_keeps_about_twenty_seconds_and_at_most_thirty_frames_per_second()
    {
        var b = new ReplayBuffer(20);
        for (double t = 0; t <= 45; t += 1 / 60.0) b.Record(t, Frame(36, (float)t));
        Assert.InRange(b.Newest - b.Oldest, 19.9, 20.2);
        Assert.InRange(b.Count, 20 * 30 - 20, 20 * 30 + 40);
    }

    [Fact]
    public void Sampling_interpolates_and_does_not_slide_across_a_respawn()
    {
        var b = new ReplayBuffer(20);
        b.Record(0, [new HlKartState { Id = 1, X = 0, H = 6.2f }]);
        b.Record(0.1, [new HlKartState { Id = 1, X = 10, H = 0.2f }]);
        var o = new HlKartState[1];
        Assert.True(b.Sample(0.05, o));
        Assert.Equal(5f, o[0].X, 3);
        Assert.True(MathF.Abs(o[0].H) < 0.5f || MathF.Abs(o[0].H - MathF.Tau) < 0.5f, "the heading wraps the short way");
        b.Record(0.2, [new HlKartState { Id = 1, X = 200, H = 0 }]);
        b.Sample(0.17, o);
        Assert.True(o[0].X is 10f or 200f, "a jump is not interpolated");
    }

    [Fact]
    public void Recording_is_deterministic()
    {
        ReplayBuffer Make()
        {
            var b = new ReplayBuffer(20);
            for (double t = 0; t < 30; t += 1 / 60.0) b.Record(t, Frame(6, (float)(t * 3), (float)Math.Sin(t)));
            return b;
        }
        var a = Make(); var c = Make();
        var oa = new HlKartState[6]; var oc = new HlKartState[6];
        for (double t = 12; t < 29; t += 0.37) { a.Sample(t, oa); c.Sample(t, oc); Assert.Equal(oa, oc); }
    }

    // ---------------------------------------------------------------- replay queue and player

    private static ReplayDirector Race(double seconds = 30, int karts = 4)
    {
        var r = new ReplayDirector();
        Fill(r, 0, seconds, karts);
        return r;
    }

    /// <summary>Runs the replay director in real time while the "sim" keeps recording (the race is never paused).</summary>
    private static void Run(ReplayDirector r, ref double sim, double seconds, bool canStart = true, int karts = 4)
    {
        for (double t = 0; t < seconds; t += 1 / 60.0)
        {
            sim += 1 / 60.0;
            r.Record(sim, Frame(karts, (float)(sim * 10)));
            r.Update(1 / 60.0, sim, canStart);
        }
    }

    [Fact]
    public void A_replay_starts_after_the_tail_is_recorded_plays_a_crash_at_normal_speed_and_returns_to_idle()
    {
        var r = Race(20);
        double sim = 20;
        int started = 0, peaks = 0, ended = 0;
        r.Started += _ => started++; r.Peak += _ => peaks++; r.Ended += _ => ended++;
        var ev = E(HlKind.Crash, 19, 1, place: 2, value: 18);
        Assert.True(r.Offer(ev, HlTable.Priority(ev)));
        Run(r, ref sim, 0.2);
        Assert.Equal(ReplayPhase.Idle, r.Phase);       // the tail (1.6 s) is not recorded yet
        Run(r, ref sim, 2.5);
        Assert.NotEqual(ReplayPhase.Idle, r.Phase);
        Assert.Equal(1, started);
        bool sawSlow = false; bool sawShow = false;
        for (int i = 0; i < 60 * 14 && r.Busy; i++)
        {
            double before = r.ClipTime;
            Run(r, ref sim, 1 / 60.0);
            if (r.Phase == ReplayPhase.Play && r.ClipTime > before && r.ClipTime - before < 1 / 60.0 * 0.5) sawSlow = true;
            if (r.ShowingReplay) sawShow = true;
        }
        Assert.True(sawShow);
        Assert.False(sawSlow, "a crash is not a close call: no slow motion");
        Assert.Equal(ReplayPhase.Idle, r.Phase);
        Assert.Equal(1, peaks);
        Assert.Equal(1, ended);
    }

    /// <summary>Plays one replay of <paramref name="ev"/> over karts <paramref name="gap"/> metres apart; true if any frame ran slow.</summary>
    private static bool PlaysSlow(HlEvent ev, float gap)
    {
        HlKartState[] F(double t) => Enumerable.Range(0, 4).Select(i => new HlKartState { Id = i + 1, X = (float)(t * 10) + i * gap, Pl = i + 1 }).ToArray();
        var r = new ReplayDirector();
        for (double t = 0; t <= 20 + 1e-9; t += 1 / 30.0) r.Record(t, F(t));
        double sim = 20;
        r.Offer(ev, HlTable.Priority(ev) + 20);
        bool slow = false;
        for (int i = 0; i < 60 * 20 && (i < 60 * 3 || r.Busy); i++)
        {
            double before = r.ClipTime;
            sim += 1 / 60.0; r.Record(sim, F(sim)); r.Update(1 / 60.0, sim, true);
            if (r.Phase == ReplayPhase.Play && r.ClipTime > before && r.ClipTime - before < 1 / 60.0 * 0.5) slow = true;
        }
        return slow;
    }

    [Fact]
    public void Slow_motion_is_kept_for_close_calls_a_wheel_to_wheel_pass_or_a_photo_finish()
    {
        Assert.True(PlaysSlow(E(HlKind.Overtake, 19, 1, place: 3, value: 4, other: 2), gap: 1.5f));
        Assert.False(PlaysSlow(E(HlKind.Overtake, 19, 1, place: 3, value: 4, other: 2), gap: 25f), "a clean pass plays at normal speed");
        Assert.False(PlaysSlow(E(HlKind.Overtake, 19, 1, place: 3, value: 4), gap: 1.5f), "a pass with no rival named is not a close call");
        Assert.True(PlaysSlow(E(HlKind.PhotoFinish, 19, 1, place: 1, value: 1), gap: 25f));
        Assert.False(PlaysSlow(E(HlKind.Jump, 19, 1, place: 1, value: 8), gap: 1.5f));
    }

    [Fact]
    public void The_replay_never_stops_the_recording_and_the_wipe_peaks_when_the_picture_switches()
    {
        var r = Race(20);
        double sim = 20;
        var ev = E(HlKind.Crash, 19, 1, place: 2, value: 18);
        r.Offer(ev, HlTable.Priority(ev));
        double newest0 = r.Buffer.Newest;
        float maxCover = 0; bool switchedAtFull = true; bool prevShowing = r.ShowingReplay;
        for (int i = 0; i < 60 * 6; i++)
        {
            Run(r, ref sim, 1 / 60.0);
            maxCover = Math.Max(maxCover, r.Coverage);
            if (r.ShowingReplay != prevShowing) { if (r.Coverage < 0.9f) switchedAtFull = false; prevShowing = r.ShowingReplay; }
        }
        Assert.True(r.Buffer.Newest >= newest0 + 5.9);
        Assert.True(maxCover > 0.95f);
        Assert.True(switchedAtFull);
    }

    [Fact]
    public void The_biggest_moments_get_a_second_angle_that_replays_the_peak_alone()
    {
        var r = Race(20);
        double sim = 20;
        var big = E(HlKind.LeadChange, 19, 1, place: 1, value: 1);
        r.Offer(big, HlTable.Priority(big));
        Run(r, ref sim, 3.5);
        Assert.True(r.Busy);
        Assert.Equal(2, r.SegmentCount);
        var seen = new HashSet<int>();
        for (int i = 0; i < 60 * 16 && r.Busy; i++) { Run(r, ref sim, 1 / 60.0); if (r.Phase == ReplayPhase.Play) seen.Add(r.SegmentIndex); }
        Assert.Contains(0, seen); Assert.Contains(1, seen);
    }

    [Fact]
    public void Duplicates_merge_and_a_full_queue_drops_the_weakest()
    {
        var r = Race(20);
        var a = E(HlKind.Crash, 18, 1, place: 5, value: 18);
        Assert.True(r.Offer(a, HlTable.Priority(a)));
        Assert.True(r.Offer(a with { Time = 18.5 }, HlTable.Priority(a)));            // the same kart and kind: one replay
        var kinds = new[] { (HlKind.Overtake, 2), (HlKind.Jump, 3), (HlKind.Fall, 4), (HlKind.BigHit, 5) };
        foreach (var (k, id) in kinds)
        {
            var e = E(k, 18.2, id, place: 3, value: k == HlKind.Jump ? 1.8f : 15, other: -1);
            r.Offer(e, 80);                                              // all worth a replay
        }
        double sim = 20;
        int played = 0; r.Started += _ => played++;
        for (int i = 0; i < 60 * 60 && played < 10; i++) { Run(r, ref sim, 1 / 60.0); if (!r.Busy && played >= ReplayDirector.MaxQueued) break; }
        Run(r, ref sim, 40);
        Assert.InRange(played, 1, ReplayDirector.MaxQueued);
        Assert.True(r.Dropped >= 1);
    }

    [Fact]
    public void A_more_important_event_skips_the_replay_in_progress_but_a_small_one_waits()
    {
        var r = Race(20);
        double sim = 20;
        var a = E(HlKind.Overtake, 19, 1, place: 4, value: 4, other: 2);   // wheel to wheel (1 m apart): slow motion
        r.Offer(a, HlTable.Priority(a) + 20);                          // enough for a replay
        Run(r, ref sim, 3.5);
        Assert.True(r.Busy);
        var small = E(HlKind.Jump, sim - 1, 2, place: 6, value: 1.5f);
        r.Offer(small, 62);
        Run(r, ref sim, 1.5);
        Assert.Equal(0, r.Skipped);                                   // not outranking by enough
        Assert.Equal(ReplayPhase.Play, r.Phase);
        var big = E(HlKind.Finish, sim - 0.2, 3, place: 1);
        r.Offer(big, 100);
        Run(r, ref sim, 1.7);                                         // its tail is recorded: it outranks the one playing
        Assert.Equal(1, r.Skipped);
        Run(r, ref sim, 0.9);
        Assert.NotEqual(ReplayPhase.Play, r.Phase);
    }

    [Fact]
    public void A_clip_that_waited_too_long_is_not_replayed()
    {
        var r = Race(20);
        double sim = 20;
        var e = E(HlKind.Crash, 19, 1, place: 3, value: 18);
        r.Offer(e, HlTable.Priority(e));
        Run(r, ref sim, 30, canStart: false);                          // never allowed to start
        int started = 0; r.Started += _ => started++;
        Run(r, ref sim, 5, canStart: true);
        Assert.Equal(0, started);
        Assert.Equal(ReplayPhase.Idle, r.Phase);
    }

    [Fact]
    public void An_event_older_than_the_buffer_cannot_be_offered()
    {
        var r = new ReplayDirector(5);
        Fill(r, 0, 20);
        Assert.False(r.Offer(E(HlKind.Crash, 3, 1, value: 20), 90));
        Assert.True(r.Offer(E(HlKind.Crash, 19, 1, value: 20), 90));
    }

    [Fact]
    public void The_reel_picks_the_best_three_apart_from_each_other_best_last_and_plays_them_slowly()
    {
        var r = Race(10);
        double sim = 10;
        var evs = new[]
        {
            (E(HlKind.Crash, 9, 1, place: 1, value: 20), 90), (E(HlKind.Crash, 9.5, 1, place: 1, value: 20), 91),     // same kind and kart: one
            (E(HlKind.Jump, 6, 2, place: 3, value: 1.9f), 70), (E(HlKind.Overtake, 3, 3, place: 2, value: 1), 80),
            (E(HlKind.Fall, 1, 4, place: 6, value: 0), 60),
        };
        foreach (var (e, p) in evs) r.Offer(e, p);
        Run(r, ref sim, 12, canStart: false);
        var reel = r.PickReel(3);
        Assert.Equal(3, reel.Count);
        Assert.Equal(HlKind.Crash, reel[^1].Event.Kind);              // the best is shown last
        Assert.Equal(reel.Select(c => c.Event.Actor).Distinct().Count(), 3);
        Assert.True(r.PlayReel(reel, 3.0));
        int segs = r.SegmentCount;
        Assert.Equal(3, segs);
        int guard = 0; var visited = new HashSet<int>();
        while (r.Busy && guard++ < 60 * 40) { Run(r, ref sim, 1 / 60.0, canStart: false); if (r.Phase == ReplayPhase.Play) visited.Add(r.SegmentIndex); }
        Assert.Equal(3, visited.Count);
        Assert.Equal(ReplayPhase.Idle, r.Phase);
        double total = 0; foreach (var s in Enumerable.Range(0, segs)) total += 0;     // length checked below
        Assert.InRange(guard / 60.0, 6, 14);
    }

    [Fact]
    public void Identical_runs_give_identical_replays()
    {
        (double, int, ReplayPhase)[] Go()
        {
            var r = Race(20);
            double sim = 20;
            var e = E(HlKind.Crash, 19, 1, place: 2, value: 18);
            r.Offer(e, 80);
            var list = new List<(double, int, ReplayPhase)>();
            for (int i = 0; i < 60 * 12; i++) { Run(r, ref sim, 1 / 60.0); list.Add((r.ClipTime, r.SegmentIndex, r.Phase)); }
            return list.ToArray();
        }
        Assert.Equal(Go(), Go());
    }

    [Fact]
    public void Speed_model_is_slow_at_the_peak_and_normal_away_from_it()
    {
        var m = new SpeedModel(0.35, 0.55, 0.35, false);
        Assert.Equal(0.35, m.At(10, 10), 3);
        Assert.Equal(1.0, m.At(13, 10), 3);
        Assert.InRange(m.At(10.7, 10), 0.35, 1.0);
        Assert.Equal(0.5, new SpeedModel(0.5, 0, 0, true).At(99, 10), 3);
    }

    [Theory]
    [InlineData(0.9f)]
    [InlineData(1.3f)]
    [InlineData(2.0f)]
    public void A_jump_replay_is_slow_over_the_flight_and_lands_at_full_speed(float airTime)
    {
        // the jump event comes on landing (t = 20) with the time in the air as its value
        var c = new ReplayClip(E(HlKind.Jump, 20, 1, value: airTime), 70, Array.Empty<ReplayFrame>());
        double slow = ReplayDirector.SlowAt(c);
        var m = ReplayDirector.SpeedFor(c, ReplayDirector.SlowFactor);
        Assert.InRange(slow, 20 - airTime, 20 - airTime * 0.4);          // over the flight, past take-off
        Assert.Equal(ReplayDirector.SlowFactor, m.At(slow, slow), 3);
        Assert.Equal(1.0, m.At(20, slow), 3);                               // the landing itself at normal speed
        Assert.Equal(1.0, m.At(20 - 0.05, slow), 3);
        // other moments keep their slow motion centred on the event
        var crash = new ReplayClip(E(HlKind.Crash, 20, 1), 70, Array.Empty<ReplayFrame>());
        Assert.Equal(20, ReplayDirector.SlowAt(crash), 6);
        Assert.Equal(ReplayDirector.SlowFactor, ReplayDirector.SpeedFor(crash, ReplayDirector.SlowFactor).At(20, 20), 3);
    }

    [Fact]
    public void A_camera_holds_near_the_take_off_height_while_its_kart_flies_and_never_jumps()
    {
        var h = new AirHold();
        const double dt = 1 / 60.0;
        float prev = h.Step(1, 0, false, 0, dt), y = 0, vy = 12, maxRef = 0, maxStep = 0;
        // take-off at 12 m/s up, 22 m/s^2 gravity, over a gap (the ground drops 3 m halfway), landing on the lower ground
        bool air = true; int frames = 0;
        while (air && frames++ < 600)
        {
            float y0 = y; vy -= 22f * (float)dt; y += vy * (float)dt;
            float ground = frames < 30 ? 0 : -3f;
            if (y <= ground) { y = ground; air = false; }
            float r = h.Step(1, y, air, ground, dt);
            maxStep = Math.Max(maxStep, Math.Abs(r - prev) - Math.Abs(y - y0)); prev = r;       // how much faster than the kart itself the reference moved
            if (air && y > 0) Assert.True(r > -0.05f, $"the lens dove toward the floor of the gap: {r}");     // holds the take-off height over the gap
            maxRef = Math.Max(maxRef, r);
        }
        Assert.False(air);
        Assert.InRange(maxRef, 0f, 3.3f * 0.45f);           // the kart rose 3.3 m; the reference far less
        Assert.True(maxStep < 0.12f, $"step {maxStep}");     // never a jump (at most an easing step beyond the kart's own motion), even where the ground dropped away
        Assert.True(prev - y <= h.MaxAbove + 0.01f, $"{prev - y}");   // dropping below the take-off height, the lens stayed close over the kart
        for (int i = 0; i < 120; i++) prev = h.Step(1, y, false, y, dt);
        Assert.Equal(y, prev, 2);                            // back on the kart once landed
        // a new kart starts afresh
        Assert.Equal(5f, h.Step(2, 5, false, 5, dt), 3);
    }
}
