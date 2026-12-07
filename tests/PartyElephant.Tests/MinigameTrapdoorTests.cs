using System.Numerics;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class MinigameTrapdoorTests
{
    private readonly ITestOutputHelper _out;
    public MinigameTrapdoorTests(ITestOutputHelper output) => _out = output;

    private static float Wrap(float a)
    {
        a %= MathF.Tau;
        if (a > MathF.PI) a -= MathF.Tau; else if (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    [Theory]
    [InlineData(8, 1)]
    [InlineData(36, 2)]
    public void Spin_slows_monotonically_and_stops_exactly_at_the_freeze(int n, int seed)
    {
        var h = new MinigameSimTests.Harness("trapdoor", n, seed, practice: false);
        var g = (TrapdoorTwirl)h.Game;
        TrapdoorFrame? prev = null;
        float? predicted = null;
        int brakeTicks = 0, waves = 0;
        var startSpin = new List<float>(); var decel = new List<float>();
        h.RunToEnd(300 * 60, _ =>
        {
            var f = (TrapdoorFrame)g.Snapshot();
            if (f.Ph == "sweep" && prev?.Ph != "sweep") startSpin.Add(MathF.Abs(f.Av));
            if (f.Ph == "sweep" && prev?.Ph == "sweep") Assert.Equal(MathF.Abs(prev.Av), MathF.Abs(f.Av), 3);
            if (f.Ph == "count")
            {
                if (prev?.Ph == "count") Assert.True(MathF.Abs(f.Av) <= MathF.Abs(prev.Av) + 1e-3f, "spin sped up during the countdown");
                if (f.Aa != 0)
                {
                    Assert.True(MathF.Sign(f.Aa) == -MathF.Sign(f.Av), "deceleration opposes the spin");
                    brakeTicks++;
                    float stop = f.A + MathF.Sign(f.Av) * f.Av * f.Av / (2 * MathF.Abs(f.Aa));
                    if (predicted == null) { predicted = stop; decel.Add(MathF.Abs(f.Aa)); }
                    else Assert.True(MathF.Abs(Wrap(stop - predicted.Value)) < 0.02f, "stop estimate drifted while braking");
                }
            }
            if (f.Ph == "drop" && prev?.Ph == "count")
            {
                waves++;
                Assert.Equal(0f, f.Av);
                Assert.NotNull(predicted);
                Assert.True(MathF.Abs(Wrap(f.A - predicted!.Value)) < 0.02f, $"stopped at {f.A}, predicted {predicted}");
                // the brake lasted long enough to be fair
                Assert.True(brakeTicks / 60f + 1.5f / 60 >= g.RequiredBrakeSeconds(f.K, f.Sw) - 0.02f,
                    $"brake {brakeTicks / 60f:F2} s < required {g.RequiredBrakeSeconds(f.K, f.Sw):F2} s");
                predicted = null; brakeTicks = 0;
            }
            if (f.Ph is "drop" or "rest") Assert.Equal(0f, f.Av);
            prev = f;
        });
        _out.WriteLine($"waves={waves} start spins={string.Join(",", startSpin.Select(x => x.ToString("F2")))} " +
                       $"decels={string.Join(",", decel.Select(x => x.ToString("F2")))}");
        Assert.InRange(waves, 2, TrapdoorTwirl.WaveCap);
        for (int k = 1; k < startSpin.Count; k++) Assert.True(startSpin[k] > startSpin[k - 1], "later waves start faster");
        Assert.True(decel[^1] > decel[0], "later waves brake harder");
    }

    /// <summary>
    /// One player in a 36-player arena (35 quit) plays adversarially: it heads for the middle of where the sector
    /// will stop, stands still until 1 s after the slow-down begins, then walks to the nearest safe spot.
    /// It must never drop.
    /// </summary>
    [Fact]
    public void Stop_point_is_escapable_from_the_worst_spot_with_a_one_second_reaction()
    {
        var h = new MinigameSimTests.Harness("trapdoor", 36, 4, practice: true);
        var g = (TrapdoorTwirl)h.Game;
        for (int k = 1; k < 36; k++) g.Eliminate(h.Players[k].PlayerId);
        int me = h.Players[0].PlayerId;
        int brakeTick = -1, falls = 0, waves = 0, deep = 0;
        Vector2? goal = null;
        float rc = TrapdoorTwirl.PillarRadius + TrapdoorTwirl.PlayerRadius;
        string lastPh = "";
        for (int t = 1; t <= 16 * 15 * 60; t++)
        {
            var f = (TrapdoorFrame)g.Snapshot();
            var meP = f.Pl[0];
            var p = new Vector2(meP.X, meP.Z);
            if (f.Ph == "count" && f.Aa != 0 && brakeTick < 0) brakeTick = t;
            if (f.Ph != "count") { brakeTick = -1; goal = null; }
            Vector2 stick = Vector2.Zero;
            if (f.Ph == "count")
            {
                float stop = g.StopAngle;
                bool react = brakeTick >= 0 && t - brakeTick >= 60;
                if (!react && (brakeTick < 0 || t - brakeTick < 40))
                {
                    // walk to the worst spot: centre of the stop sector at the outer edge
                    var bad = new Vector2(MathF.Cos(stop), MathF.Sin(stop)) * (f.Ro - 0.6f);
                    stick = Steer(p, bad, rc);
                }
                else if (react)
                {
                    if (t - brakeTick == 60 && g.InSector(MathF.Atan2(p.Y, p.X), stop)) deep++;
                    goal ??= NearestSafe(g, f, p, stop, rc);   // pick once, then commit
                    stick = Steer(p, goal.Value, rc);
                }
            }
            h.Game.Tick(new Dictionary<int, PlayerInput> { [me] = new(stick.X, stick.Y, Buttons.None, 0, 0, 0, t) });
            var after = (TrapdoorFrame)g.Snapshot();
            if (after.Ph == "drop" && lastPh == "count")
            {
                waves++;
                if (after.Ev.Any(e => e.K == "fell" && e.P == me && e.T == after.T))
                {
                    falls++;
                    _out.WriteLine($"fell in go {after.W} k={after.K} sw={after.Sw:F2} at ({after.Pl[0].X},{after.Pl[0].Z}) " +
                                   $"angle {MathF.Atan2(after.Pl[0].Z, after.Pl[0].X):F2} stop {after.A:F2} goal {goal}");
                }
            }
            lastPh = after.Ph;
        }
        _out.WriteLine($"waves={waves} started in danger={deep} falls={falls}");
        Assert.True(waves >= 16);
        Assert.True(deep >= waves / 2, "the test player was not put in danger often enough");
        Assert.Equal(0, falls);
    }

    private static Vector2 NearestSafe(TrapdoorTwirl g, TrapdoorFrame f, Vector2 p, float stop, float rc)
    {
        Vector2 best = p; float bestLen = float.MaxValue;
        for (float r = rc + 0.1f; r <= f.Ro - TrapdoorTwirl.PlayerRadius; r += 0.25f)
        {
            float m = TrapdoorTwirl.SafeAngleMargin(r) + 0.04f;
            for (int s = 0; s < 360; s++)
            {
                float a = s * MathF.PI / 180;
                if (g.InSector(a, stop) || g.InSector(a + m, stop) || g.InSector(a - m, stop)) continue;
                var q = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
                float len = TrapdoorTwirl.PathLength(p, q, rc);
                if (len < bestLen) { bestLen = len; best = q; }
            }
        }
        return best;
    }

    /// <summary>Straight at the target, or along the pillar's tangent when the pillar is in the way.</summary>
    private static Vector2 Steer(Vector2 p, Vector2 target, float rc)
    {
        Vector2 d = target - p;
        if (d.Length() < 0.05f) return Vector2.Zero;
        float t = Math.Clamp(-Vector2.Dot(p, d) / d.LengthSquared(), 0, 1);
        float r = rc + 0.05f;
        if ((p + d * t).Length() < r)
        {
            // shortest way round: head for the pillar's tangent point on the target's side
            float side = MathF.Sign(Wrap(MathF.Atan2(target.Y, target.X) - MathF.Atan2(p.Y, p.X)));
            float pl = p.Length();
            if (pl <= r + 0.05f)
            {
                Vector2 radial = Vector2.Normalize(p);
                return Vector2.Normalize(new Vector2(-radial.Y, radial.X) * side + radial * 0.1f);
            }
            float a = MathF.Atan2(p.Y, p.X) + side * MathF.Acos(r / pl);
            Vector2 tp = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            Vector2 dt = tp - p;
            // past the tangent point already: slide along the pillar
            if (dt.Length() < 0.1f) { var rad = Vector2.Normalize(p); return new Vector2(-rad.Y, rad.X) * side; }
            return Vector2.Normalize(dt);
        }
        return Vector2.Normalize(d);
    }

    [Fact]
    public void Six_goes_with_growing_coverage_then_survivors_tie()
    {
        Assert.Equal(6, TrapdoorTwirl.WaveCap);
        for (int w = 0; w < 2; w++) Assert.Equal((1, MathF.PI / 2), TrapdoorTwirl.Coverage(w));       // one quarter open
        for (int w = 2; w < 4; w++) Assert.Equal((2, MathF.PI / 2), TrapdoorTwirl.Coverage(w));       // two opposite quarters
        for (int w = 4; w < 6; w++) Assert.Equal((1, 3 * MathF.PI / 2), TrapdoorTwirl.Coverage(w));   // one safe quarter
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            var h = new MinigameSimTests.Harness("trapdoor", 36, seed, practice: false);
            var g = (TrapdoorTwirl)h.Game;
            var freezeTicks = new List<int>();
            h.RunToEnd(200 * 60, _ =>
            {
                var f = (TrapdoorFrame)g.Snapshot();
                Assert.Equal(6, f.Wn);
                Assert.InRange(f.W, 1, 6);
                freezeTicks.AddRange(f.Ev.Where(e => e.K == "freeze" && e.T == f.T).Select(e => e.T));
            });
            Assert.True(g.IsFinished);
            Assert.InRange(freezeTicks.Count, 1, 6);
            MinigameSimTests.AssertValidPlacements(h.Players, g.Results);
            // everyone dropped in the same go ties; survivors share first: at most goes + 1 distinct places
            int distinct = g.Results.Select(r => r.Place).Distinct().Count();
            Assert.True(distinct <= freezeTicks.Count + 1, $"{distinct} places for {freezeTicks.Count} goes");
            _out.WriteLine($"seed {seed}: goes={freezeTicks.Count} winners={g.Results.Count(r => r.Place == 1)} " +
                           $"places={string.Join(",", g.Results.Select(r => r.Place).Distinct())} ended {g.TickNo / 60f:F1} s");
        }
    }

    /// <summary>Bots mill about while the wheel sweeps, stay on the ring, and don't all run the same way.</summary>
    [Theory]
    [InlineData(8, 1)]
    [InlineData(36, 2)]
    public void Bots_move_like_people_while_the_wheel_sweeps(int n, int seed)
    {
        var h = new MinigameSimTests.Harness("trapdoor", n, seed, practice: false);
        for (int k = 0; k < n; k++) h.Levels[h.Players[k].PlayerId] = (BotSkill)(k % 4);
        var g = (TrapdoorTwirl)h.Game;
        TrapdoorFrame? prev = null;
        double speed = 0; long samples = 0, still = 0, cw = 0, moving = 0;
        float rMin = TrapdoorTwirl.PillarRadius + TrapdoorTwirl.PlayerRadius - 0.01f, rMax = 0;
        h.RunToEnd(200 * 60, t =>
        {
            var f = (TrapdoorFrame)g.Snapshot();
            rMax = f.Ro - TrapdoorTwirl.PlayerRadius + 0.01f;
            if (prev != null && prev.Ph == "sweep" && f.Ph == "sweep")
                for (int k = 0; k < n; k++)
                {
                    var a = prev.Pl[k]; var b = f.Pl[k];
                    if (a.S > 1 || b.S > 1) continue;
                    float r = MathF.Sqrt(b.X * b.X + b.Z * b.Z);
                    Assert.InRange(r, rMin, rMax);
                    float dx = b.X - a.X, dz = b.Z - a.Z, sp = MathF.Sqrt(dx * dx + dz * dz) * 60;
                    speed += sp; samples++;
                    if (sp < 0.3f) still++;
                    if (sp > 0.5f && t % 30 == 0) { moving++; if (b.X * dz - b.Z * dx < 0) cw++; }
                }
            prev = f;
        });
        double mean = speed / samples, stillFrac = still / (double)samples, cwFrac = cw / (double)Math.Max(1, moving);
        _out.WriteLine($"n={n}: sweep speed {mean:F2} m/s, standing {stillFrac:P0}, clockwise share {cwFrac:P0}");
        Assert.True(mean > 1.0, $"bots too static: {mean:F2} m/s");
        Assert.True(stillFrac < 0.3, $"standing still {stillFrac:P0}");
        Assert.InRange(cwFrac, 0.2, 0.8);   // not everyone jogging the same way
    }

    [Fact]
    public void Lively_bots_are_deterministic()
    {
        string Run()
        {
            var h = new MinigameSimTests.Harness("trapdoor", 12, 9, practice: true);
            for (int t = 0; t < 40 * 60; t++) h.Step();
            return System.Text.Json.JsonSerializer.Serialize(h.Game.Snapshot());
        }
        Assert.Equal(Run(), Run());
    }

    // ---------- hinged flaps ----------

    /// <summary>One controllable player in a 36-player arena (35 quit), practice so it respawns.</summary>
    private sealed class FlapRig
    {
        public readonly TrapdoorTwirl G;
        public readonly int Me;
        private int _seq;
        public FlapRig(int seed = 3)
        {
            var h = new MinigameSimTests.Harness("trapdoor", 36, seed, practice: true);
            G = (TrapdoorTwirl)h.Game;
            for (int k = 1; k < 36; k++) G.Eliminate(h.Players[k].PlayerId);
            Me = h.Players[0].PlayerId;
        }
        public TrapdoorFrame Step(float sx = 0, float sy = 0)
        {
            G.Tick(new Dictionary<int, PlayerInput> { [Me] = new(sx, sy, Buttons.None, 0, 0, 0, ++_seq) });
            return (TrapdoorFrame)G.Snapshot();
        }
        public TrapdoorFrame Frame => (TrapdoorFrame)G.Snapshot();
        /// <summary>Idle until the predicate holds (parking the player on safe floor away from the sector first).</summary>
        public TrapdoorFrame Until(Func<TrapdoorFrame, bool> ok)
        {
            for (int t = 0; t < 60 * 60; t++)
            {
                var f = Step();
                if (ok(f)) return f;
            }
            throw new Xunit.Sdk.XunitException("condition never reached");
        }
        public void Place(TrapdoorFrame f, float angleFromCentre, float r, Vector2 vel = default) =>
            G.DebugSetPlayer(Me, new Vector2(MathF.Cos(f.A + angleFromCentre), MathF.Sin(f.A + angleFromCentre)) * r, vel);
        public TrapPlayer P(TrapdoorFrame f) => f.Pl[0];
        public bool Fell(TrapdoorFrame f) => f.Ev.Any(e => e.K == "fell" && e.P == Me && e.T == f.T);
    }

    [Fact]
    public void A_body_hanging_over_the_edge_of_an_open_quarter_falls()
    {
        var rig = new FlapRig();
        var f = rig.Until(x => x.Ph == "drop" && x.Fa >= MathF.PI / 2 - 1e-3f && x.K == 1);
        float r = (f.Ri + f.Ro) / 2 + 2f;
        rig.Place(f, f.Sw / 2 + 0.3f * TrapdoorTwirl.PlayerRadius / r, r);   // centre just past the edge, body overlaps
        bool fell = false;
        for (int t = 0; t < 10; t++) fell |= rig.Fell(rig.Step());
        Assert.True(fell, "a body overlapping the open quarter must fall");
    }

    [Fact]
    public void Walking_onto_an_open_flap_falls_but_the_floor_beside_it_is_safe()
    {
        var rig = new FlapRig();
        var f = rig.Until(x => x.Ph == "drop" && x.Fa >= MathF.PI / 2 - 1e-3f && x.K == 1);
        float r = (f.Ri + f.Ro) / 2 + 2f;
        rig.Place(f, f.Sw / 2 + 0.3f, r);                       // safe floor just past the open quarter's edge
        bool fell = false;
        for (int t = 0; t < 20; t++) fell |= rig.Fell(rig.Step());
        Assert.False(fell, "standing next to the open door must be safe");
        Assert.True(rig.P(rig.Frame).S <= 1);
        // walk along the ring into the open quarter
        var p = new Vector2(rig.P(rig.Frame).X, rig.P(rig.Frame).Z);
        Vector2 tan = Vector2.Normalize(new Vector2(-p.Y, p.X));
        float side = -MathF.Sign(Wrap(MathF.Atan2(p.Y, p.X) - f.A));
        for (int t = 0; t < 40 && !fell; t++) { var g = rig.Step(tan.X * side, tan.Y * side); fell |= rig.Fell(g); Assert.Equal("drop", g.Ph); }
        Assert.True(fell, "walking onto an open flap should drop you");
    }

    // Go 1 (k = 1, one quarter): the pair of doors is hinged on the quarter's radial edges (centre ± π/4) and meets
    // at the centre seam (relative angle 0). The "+" flap covers relative angles 0 … π/4.

    private static float Rel(TrapPlayer me, TrapdoorFrame f) => Wrap(MathF.Atan2(me.Z, me.X) - f.A);

    [Fact]
    public void Opening_flap_tilts_under_you_then_drops_you()
    {
        var rig = new FlapRig();
        var f = rig.Until(x => x.Ph == "drop" && x.Fa > 0 && x.Fa < 0.2f && x.K == 1);
        rig.Place(f, MathF.PI / 4 - 0.06f, (f.Ri + f.Ro) / 2);  // just inside the hinge edge
        bool sawSlide = false, fell = false; int t = 0;
        for (; t < 30 && !fell; t++) { var g = rig.Step(); sawSlide |= rig.P(g).S == 4 && rig.P(g).Y < 0; fell |= rig.Fell(g); }
        Assert.True(sawSlide, "should stand on the tilting flap first");
        Assert.True(fell, "should drop once the flap passes 70°");
        Assert.InRange(t / 60f, 0.05f, TrapdoorTwirl.FlapOpenSeconds + 0.05f);
    }

    [Fact]
    public void On_a_closing_flap_you_slide_sideways_toward_the_seam()
    {
        var rig = new FlapRig();
        var f = rig.Until(x => x.Ph == "rest" && x.Fa > 0.95f && x.Fa < 1.1f && x.K == 1);
        float rel0 = MathF.PI / 4 - 0.2f, r0 = 4f;
        rig.Place(f, rel0, r0);
        TrapdoorFrame g = f;
        for (int t = 0; t < 4; t++) g = rig.Step();
        var me = rig.P(g);
        float r1 = MathF.Sqrt(me.X * me.X + me.Z * me.Z), rel1 = Rel(me, g);
        Assert.True(me.S == 4 && me.Y < 0, $"state {me.S}, y {me.Y}");
        Assert.True(rel1 < rel0 - 0.005f, $"slides toward the seam: {rel0:F3} → {rel1:F3}");
        Assert.True(MathF.Abs(r1 - r0) < 0.1f, "the slide runs along the ring, not in or out");
    }

    [Fact]
    public void Standing_at_the_seam_of_a_tilted_flap_drops_you()
    {
        var rig = new FlapRig();
        var f = rig.Until(x => x.Ph == "rest" && x.Fa > 0.95f && x.Fa < 1.1f && x.K == 1);
        rig.Place(f, 0.03f, (f.Ri + f.Ro) / 2);                 // right by the seam: over the gap
        Assert.True(rig.Fell(rig.Step()));
    }

    [Fact]
    public void A_fast_closing_flap_flings_you_into_a_hop_and_you_land_safely()
    {
        var rig = new FlapRig();
        var f = rig.Until(x => x.Ph == "rest" && x.Fa > 0.35f && x.Fa < 0.45f && x.K == 1);
        rig.Place(f, MathF.PI / 4 - 0.4f, 6f);                   // well out from the hinge
        bool flung = false, landed = false, fell = false; float peak = 0; int air = 0;
        for (int t = 0; t < 180; t++)
        {
            var g = rig.Step();
            flung |= g.Ev.Any(e => e.K == "flung" && e.P == rig.Me && e.T == g.T);
            landed |= flung && g.Ev.Any(e => e.K == "land" && e.P == rig.Me && e.T == g.T);
            fell |= rig.Fell(g);
            if (rig.P(g).S == 5) { air++; peak = MathF.Max(peak, rig.P(g).Y); }
        }
        _out.WriteLine($"flung: peak {peak:F2} m, airtime {air / 60f:F2} s");
        Assert.True(flung);
        Assert.True(peak > 0.1f, $"peak {peak:F2} m above the floor");   // flung from a flap ~1 m below floor level
        Assert.True(landed && !fell, "lands back on the (now closed) floor");
        Assert.True(rig.P(rig.Frame).S <= 1);
    }

    [Fact]
    public void Once_the_flaps_are_shut_the_area_is_safe()
    {
        var rig = new FlapRig();
        var f = rig.Until(x => x.Ph == "rest" && x.Fa == 0 && x.K == 1);
        Assert.Equal(0f, f.Do);
        rig.Place(f, 0, (f.Ri + f.Ro) / 2);
        bool fell = false;
        for (int t = 0; t < 30; t++) { var g = rig.Step(); if (g.Ph != "rest") break; fell |= rig.Fell(g); Assert.Equal(0, rig.P(g).S <= 1 ? 0 : 1); }
        Assert.False(fell);
    }

    // ---------- shove ----------

    /// <summary>Two controllable players (A shoves, B is the target) in a 36-player arena, practice.</summary>
    private sealed class ShoveRig
    {
        public readonly TrapdoorTwirl G;
        public readonly int A, B;
        private int _seq;
        public ShoveRig()
        {
            var h = new MinigameSimTests.Harness("trapdoor", 36, 5, practice: true);
            G = (TrapdoorTwirl)h.Game;
            A = h.Players[0].PlayerId; B = h.Players[1].PlayerId;
            for (int k = 2; k < 36; k++) G.Eliminate(h.Players[k].PlayerId);
        }
        public TrapdoorFrame Step(Vector2 stickA = default, bool shove = false)
        {
            _seq++;
            G.Tick(new Dictionary<int, PlayerInput>
            {
                [A] = new(stickA.X, stickA.Y, shove ? Buttons.A : Buttons.None, 0, 0, 0, _seq),
                [B] = new(0, 0, Buttons.None, 0, 0, 0, _seq),
            });
            return (TrapdoorFrame)G.Snapshot();
        }
        public TrapdoorFrame Until(Func<TrapdoorFrame, bool> ok)
        {
            for (int t = 0; t < 60 * 60; t++) { var f = Step(); if (ok(f)) return f; }
            throw new Xunit.Sdk.XunitException("condition never reached");
        }
        public static Vector2 At(float angle, float r) => new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r;
        /// <summary>A at angle a, B one shove-reach further along the ring (counter-clockwise); returns A→B unit.</summary>
        public Vector2 Pair(float a, float r, float gap = 0.95f)
        {
            Vector2 pa = At(a, r), tan = Vector2.Normalize(new Vector2(-pa.Y, pa.X));
            G.DebugSetPlayer(A, pa, default);
            G.DebugSetPlayer(B, pa + tan * gap, default);
            return tan;
        }
        public static Vector2 Pos(TrapdoorFrame f, int k) => new(f.Pl[k].X, f.Pl[k].Z);
    }

    [Fact]
    public void A_shove_knocks_the_target_about_two_metres()
    {
        var rig = new ShoveRig();
        var f = rig.Until(x => x.Ph == "sweep");
        Vector2 dir = rig.Pair(f.A + MathF.PI, 7f);              // far from the danger sector, which is spinning
        Vector2 b0 = ShoveRig.Pos(rig.G.Snapshot() as TrapdoorFrame ?? f, 1);
        var g = rig.Step(dir, shove: true);
        Assert.Contains(g.Ev, e => e.K == "shove" && e.P == rig.A);
        bool hit = false;
        for (int t = 0; t < 90; t++) { g = rig.Step(); hit |= g.Ev.Any(e => e.K == "shoved" && e.P == rig.B); }
        float moved = Vector2.Distance(b0, ShoveRig.Pos(g, 1));
        _out.WriteLine($"shoved {moved:F2} m");
        Assert.True(hit);
        Assert.InRange(moved, 1.5f, 2.4f);
        Assert.True(rig.G.PhoneFeedback(rig.A).Progress < 1f, "cooldown ring shows the shove recharging");
    }

    [Fact]
    public void Shove_has_a_two_second_cooldown()
    {
        var rig = new ShoveRig();
        rig.Until(x => x.Ph == "sweep");
        int shoves = 0, second = -1;
        for (int t = 0; t < 200; t++)
        {
            var g = rig.Step(Vector2.UnitX, shove: t % 2 == 0);    // mash the button
            if (g.Ev.Any(e => e.K == "shove" && e.P == rig.A && e.T == g.T)) { shoves++; if (shoves == 2) second = t; }
        }
        Assert.True(shoves >= 2);
        Assert.InRange(second, TrapdoorTwirl.ShoveCooldownTicks - 1, TrapdoorTwirl.ShoveCooldownTicks + 2);
    }

    [Fact]
    public void Shoving_someone_onto_an_open_door_drops_them()
    {
        var rig = new ShoveRig();
        var f = rig.Until(x => x.Ph == "drop" && x.Fa >= MathF.PI / 2 - 1e-3f && x.K == 1);
        // B on safe floor just clockwise of the open quarter's edge, A further clockwise pushing it in
        float r = 7f, edge = f.A - f.Sw / 2 - 0.08f;
        Vector2 pb = ShoveRig.At(edge, r), tanIn = Vector2.Normalize(new Vector2(-pb.Y, pb.X));   // counter-clockwise = into the door
        rig.G.DebugSetPlayer(rig.B, pb, default);
        rig.G.DebugSetPlayer(rig.A, pb - tanIn * 0.95f, default);
        bool fell = false;
        var g = rig.Step(tanIn, shove: true);
        for (int t = 0; t < 40 && g.Ph == "drop"; t++) { g = rig.Step(); fell |= g.Ev.Any(e => e.K == "fell" && e.P == rig.B); }
        Assert.True(fell, "the victim should be knocked onto the open door and drop");
    }

    [Fact]
    public void No_shove_while_standing_on_a_tilted_flap()
    {
        var rig = new ShoveRig();
        var f = rig.Until(x => x.Ph == "rest" && x.Fa > 0.6f && x.Fa < 0.8f && x.K == 1);
        // A on the flap right by its hinge (tilted, not falling or flung)
        rig.G.DebugSetPlayer(rig.A, ShoveRig.At(f.A + f.Sw / 2 - 0.03f, 5f), default);
        var g = rig.Step(Vector2.UnitX, shove: true);
        Assert.Equal(4, g.Pl[0].S);
        Assert.DoesNotContain(g.Ev, e => e.K == "shove" && e.P == rig.A);
    }

    [Fact]
    public void Brake_never_shorter_than_required_for_any_wave_and_size()
    {
        foreach (int n in new[] { 1, 8, 36 })
        {
            var g = (TrapdoorTwirl)MinigameRegistry.Create("trapdoor");
            g.Start(MinigameSimTests.MakePlayers(n), 1, practice: false);
            for (int w = 0; w < TrapdoorTwirl.WaveCap; w++)
            {
                var (k, width) = TrapdoorTwirl.Coverage(w);
                float coast = g.CoastSeconds(w, k, width);
                float brake = TrapdoorTwirl.CountdownSeconds - coast;
                Assert.True(coast >= 0);
                Assert.True(brake >= g.RequiredBrakeSeconds(k, width) - 1e-4f, $"n={n} wave {w}");
                _out.WriteLine($"n={n} wave {w + 1}: coverage {k}x{width:F2} coast {coast:F2} s brake {brake:F2} s " +
                               $"(needs {g.RequiredBrakeSeconds(k, width):F2})");
            }
        }
    }
}
