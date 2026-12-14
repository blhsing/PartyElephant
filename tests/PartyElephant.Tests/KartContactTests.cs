using System.Text.Json;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Kart against kart (and train) contact, roll-overs and the body pose (KartContact, KartBody) in Jingle Rally and Jingle Pop.</summary>
public class KartContactTests
{
    private readonly ITestOutputHelper _out;
    public KartContactTests(ITestOutputHelper o) => _out = o;

    private static KartShape Car(string id) => KartShapes.For(KartPackMeasure.ShapeIndex(id));
    private static float Mass(string id) => RallyCars.Get(id).Weight_;

    private static (KartContact.Body[] B, List<KartContact.Contact> C) Hit(params KartContact.Body[] bodies)
    {
        var pairs = new List<(int, int)>();
        for (int a = 0; a < bodies.Length; a++) for (int b = a + 1; b < bodies.Length; b++) pairs.Add((a, b));
        var cs = new List<KartContact.Contact>();
        KartContact.Solve(bodies, pairs, cs);
        for (int it = 0; it < KartContact.PositionIterations; it++) if (KartContact.Project(bodies, pairs) < KartContact.PositionTarget) break;
        return (bodies, cs);
    }

    // ---------------- the solver ----------------

    [Fact]
    public void A_two_body_hit_keeps_momentum_and_angular_momentum_and_loses_energy()
    {
        // a light kart into the rear corner of a heavy one, 0.5 m off centre
        string ca = "gingersnap", cb = "snowplow";
        var a = KartContact.Body.Kart(Car(ca), Mass(ca), 0f, 2.3f, 0f, 0f, -18f, 0f);
        var b = KartContact.Body.Kart(Car(cb), Mass(cb), 0.5f, 0f, 0.1f, 0f, -2f, 0f);
        static float Px(KartContact.Body[] s) => s.Sum(q => q.Vx / q.InvM);
        static float Pz(KartContact.Body[] s) => s.Sum(q => q.Vz / q.InvM);
        // angular momentum about the origin with the clockwise-positive yaw rate: spin I w plus (z px - x pz)... in this frame r x p = x vz - z vx
        static float L(KartContact.Body[] s) => s.Sum(q => q.W / q.InvI + (q.X * q.Vz - q.Z * q.Vx) / q.InvM);
        static float E(KartContact.Body[] s) => s.Sum(q => 0.5f * (q.Vx * q.Vx + q.Vz * q.Vz) / q.InvM + 0.5f * q.W * q.W / q.InvI);
        var before = new[] { a, b };
        float px0 = Px(before), pz0 = Pz(before), l0 = L(before), e0 = E(before);
        var (after, cs) = Hit(a, b);
        Assert.Single(cs);
        Assert.Equal(1f, cs[0].Spin);
        Assert.InRange(Px(after) - px0, -1e-3f, 1e-3f);
        Assert.InRange(Pz(after) - pz0, -1e-3f, 1e-3f);
        // impulses keep the angular momentum about a fixed point (the projection moves positions afterwards: take the positions before it)
        var mid = new[] { before[0], before[1] };
        for (int i = 0; i < 2; i++) { mid[i].Vx = after[i].Vx; mid[i].Vz = after[i].Vz; mid[i].W = after[i].W; }
        Assert.InRange(L(mid) - l0, -2e-3f * MathF.Abs(l0) - 1e-3f, 2e-3f * MathF.Abs(l0) + 1e-3f);
        Assert.True(E(after) < e0, $"energy {E(after)} < {e0}");
        Assert.True(MathF.Abs(after[0].W) > 0.3f && MathF.Abs(after[1].W) > 0.3f, "an off-centre hit turns both");
        _out.WriteLine($"v a ({after[0].Vx:F2},{after[0].Vz:F2}) w {after[0].W:F2}; b ({after[1].Vx:F2},{after[1].Vz:F2}) w {after[1].W:F2}; energy kept {E(after) / e0:P0}");
    }

    [Fact]
    public void A_head_on_hit_of_equal_karts_bounces_both_back_with_the_restitution_and_no_spin()
    {
        var a = KartContact.Body.Kart(Car("dasher"), 1f, 0f, -2.4f, 0f, 0f, 10f, 0f);          // heading north, moving south (reversing into it)
        var b = KartContact.Body.Kart(Car("dasher"), 1f, 0f, 0f, MathF.PI, 0f, -10f, 0f);      // facing south, moving north
        var (r, cs) = Hit(a, b);
        Assert.Single(cs);
        Assert.InRange(r[0].Vz, -10f * KartContact.Restitution - 0.01f, -10f * KartContact.Restitution + 0.01f);
        Assert.InRange(r[1].Vz, 10f * KartContact.Restitution - 0.01f, 10f * KartContact.Restitution + 0.01f);
        Assert.InRange(r[0].W, -1e-3f, 1e-3f); Assert.InRange(r[1].W, -1e-3f, 1e-3f);
        Assert.InRange(MathF.Abs(r[0].Vx) + MathF.Abs(r[1].Vx), 0f, 1e-3f);
    }

    [Fact]
    public void A_heavy_kart_pushes_a_light_one_further_than_the_other_way_round()
    {
        float Push(string striker, string struck)
        {
            var a = KartContact.Body.Kart(Car(striker), Mass(striker), 0f, 2.45f, 0f, 0f, -15f, 0f);
            var b = KartContact.Body.Kart(Car(struck), Mass(struck), 0f, 0f, 0f, 0f, 0f, 0f);
            return -Hit(a, b).B[1].Vz;
        }
        float heavyIntoLight = Push("snowplow", "gingersnap"), lightIntoHeavy = Push("gingersnap", "snowplow");
        _out.WriteLine($"snowplow into gingersnap: {heavyIntoLight:F2} m/s; gingersnap into snowplow: {lightIntoHeavy:F2} m/s");
        Assert.True(heavyIntoLight > 1.8f * lightIntoHeavy);
        // (the struck kart takes (1 + e) m1 / (m1 + m2) of the closing speed)
        Assert.InRange(heavyIntoLight, 12f, 15f * (1f + KartContact.Restitution));
    }

    [Fact]
    public void An_off_centre_hit_turns_both_karts_and_a_square_one_does_not()
    {
        (float Wa, float Wb) Run(float offset)
        {
            var a = KartContact.Body.Kart(Car("dasher"), 1f, offset, 2.4f, 0f, 0f, -16f, 0f);
            var b = KartContact.Body.Kart(Car("dasher"), 1f, 0f, 0f, 0f, 0f, -4f, 0f);
            var r = Hit(a, b).B;
            return (r[0].W, r[1].W);
        }
        var (sa, sb) = Run(0f);
        Assert.InRange(sa, -1e-3f, 1e-3f); Assert.InRange(sb, -1e-3f, 1e-3f);
        var (oa, ob) = Run(0.6f);
        _out.WriteLine($"0.6 m off centre: striker {oa:F2} rad/s, struck {ob:F2} rad/s");
        Assert.True(MathF.Abs(oa) > 0.5f && MathF.Abs(ob) > 0.5f && MathF.Sign(oa) == MathF.Sign(ob), $"{oa} {ob}");   // the struck kart turns away from the hit, the striker the same way about its nose
    }

    [Fact]
    public void A_side_swipe_drags_the_slower_kart_along_and_slows_the_faster_one_within_the_friction_limit()
    {
        // side by side, A on the left (west) closing sideways at 4 m/s, A faster along the road (north)
        var a = KartContact.Body.Kart(Car("dasher"), 1f, -1.55f, 0f, 0f, 4f, -22f, 0f);
        var b = KartContact.Body.Kart(Car("dasher"), 1f, 0f, 0f, 0f, 0f, -12f, 0f);
        var (r, cs) = Hit(a, b);
        Assert.Single(cs);
        float fa = -r[0].Vz, fb = -r[1].Vz;
        Assert.True(fa < 22f && fb > 12f, $"{fa} {fb}");
        Assert.True(MathF.Abs(cs[0].Jt) <= KartContact.Friction * cs[0].Jn + 1e-4f, "Coulomb: |jt| <= mu jn");
        Assert.True(r[1].Vx > 0f && r[1].Vx - r[0].Vx >= 4f * KartContact.Restitution - 0.05f, $"pushed apart sideways: {r[0].Vx} {r[1].Vx}");
        _out.WriteLine($"forward speeds {fa:F2} / {fb:F2}, jn {cs[0].Jn:F2} jt {cs[0].Jt:F2}");
    }

    [Fact]
    public void A_train_car_is_not_pushed_and_carries_a_kart_away()
    {
        // the train car moves east at 9 m/s; a kart at rest in its path, 0.8 m off its middle line
        var train = KartContact.Body.Kinematic(3.5f, 2.1f, -4.25f, 0f, MathF.PI * 0.5f, 9f, 0f, 0f);
        var kart = KartContact.Body.Kart(Car("dasher"), 1f, 0f, 0.8f, 0f, 0f, 0f, 0f);
        var (r, cs) = Hit(train, kart);
        Assert.Single(cs);
        Assert.Equal(9f, r[0].Vx); Assert.Equal(-4.25f, r[0].X);
        Assert.InRange(r[1].Vx, 9f, 9f * (1f + KartContact.Restitution) + 0.01f);
        Assert.True(MathF.Abs(r[1].W) > 0.3f, $"off-centre: spin {r[1].W}");
    }

    // ---------------- the body pose (KartBody) on a made-up ground ----------------

    private sealed class Ground(Func<float, float, float?> f) : IKartGround
    {
        public bool KartGround(int kart, float x, float z, float yRef, out float y)
        {
            var g = f(x, z);
            // as in Jingle Pop: ground more than a step above the reference is not ground under this wheel
            if (g is null || g.Value > yRef + 0.55f) { y = 0f; return false; }
            y = g.Value; return true;
        }
    }

    /// <summary>A kart driving straight at <paramref name="speed"/> over <paramref name="ground"/> in the sims' order (move, centre height, ground
    /// step or flight, landing).</summary>
    private static (bool Tumbled, float MaxRoll, float MaxPitch, float EndRoll, float EndPitch, int Hops) Drive(Func<float, float, float?> ground, float x, float z, float psi,
        float speed, float seconds, string car = "dasher")
    {
        var g = new Ground(ground);
        var b = new KartBody { Shape = Car(car) };
        float y = ground(x, z) ?? 0f, vy = 0f, dt = 1f / 120f, maxR = 0f, maxP = 0f;
        bool grounded = true; int hops = 0;
        float fx = MathF.Sin(psi), fz = -MathF.Cos(psi);
        for (int t = 0; t < seconds * 120; t++)
        {
            x += fx * speed * dt; z += fz * speed * dt;
            float gy = ground(x, z) ?? -100f;
            if (grounded)
            {
                if (gy < y - 0.35f) { grounded = false; vy = 0f; b.TakeOff(); }
                else
                {
                    y = gy;
                    int r = b.GroundStep(g, 0, x, y, z, psi, speed, 0f, 0f, dt, out float hop);
                    if (r == 2) return (true, maxR, maxP, b.Roll, b.Pitch, hops);
                    if (r == 1) { grounded = false; vy = hop; hops++; b.TakeOff(); }
                }
            }
            if (!grounded)
            {
                vy -= KartBody.Gravity * dt; y += vy * dt;
                b.AirStep(g, 0, x, y, z, psi, speed, vy, dt, true);
                if (y <= gy && vy <= 0.5f)
                {
                    y = gy; vy = 0f; grounded = true;
                    if (b.Land(g, 0, x, y, z, psi)) return (true, maxR, maxP, b.Roll, b.Pitch, hops);
                }
            }
            maxR = MathF.Max(maxR, MathF.Abs(b.Roll)); maxP = MathF.Max(maxP, MathF.Abs(b.Pitch));
        }
        return (false, maxR, maxP, b.Roll, b.Pitch, hops);
    }

    private static Func<float, float, float?> Step(float h) => (x, _) => x > 0f ? h : 0f;

    [Fact]
    public void Mounting_a_platform_at_an_angle_climbs_one_wheel_at_a_time_rolling_and_pitching_then_settles()
    {
        // a 0.3 m step along x = 0, crossed at 45 degrees, slowly
        var r = Drive(Step(0.3f), -3f, 3f, MathF.PI * 0.25f, 3f, 4f);
        _out.WriteLine($"slow 45 deg mount: max roll {r.MaxRoll:F3} pitch {r.MaxPitch:F3}, end {r.EndRoll:F3} {r.EndPitch:F3}, hops {r.Hops}");
        Assert.False(r.Tumbled);
        Assert.True(r.MaxRoll > 0.06f && r.MaxPitch > 0.06f);
        Assert.InRange(r.EndRoll, -0.01f, 0.01f); Assert.InRange(r.EndPitch, -0.01f, 0.01f);
    }

    [Fact]
    public void A_slow_mount_never_rolls_over_and_a_fast_angled_hit_on_a_high_lip_can()
    {
        foreach (float ang in new[] { 0.2f, 0.5f, 0.8f, 1.1f })
            Assert.False(Drive(Step(0.5f), -3f, 3f, ang, 4f, 3f).Tumbled, $"slow at {ang}");
        int flips = 0;
        foreach (float ang in new[] { 0.5f, 0.7f, 0.9f })
        {
            var r = Drive(Step(0.5f), -6f, 6f, ang, 30f, 3f, "gingersnap");
            _out.WriteLine($"30 m/s at {ang:F1} rad onto a 0.5 m lip: tumbled {r.Tumbled}, max roll {r.MaxRoll:F2} pitch {r.MaxPitch:F2}, hops {r.Hops}");
            if (r.Tumbled) flips++;
            Assert.True(r.Hops > 0 || r.Tumbled, "a lip at speed throws the kart up");
        }
        Assert.True(flips >= 1);
    }

    [Fact]
    public void Gentle_slopes_and_cornering_are_smooth_and_never_tip()
    {
        // a 9 % ramp: the pitch follows it without a hop
        var ramp = Drive((x, _) => x <= 0f ? 0f : 0.09f * MathF.Min(x, 20f), -5f, 0f, MathF.PI * 0.5f, 20f, 1.5f);
        Assert.False(ramp.Tumbled); Assert.Equal(0, ramp.Hops);
        Assert.InRange(ramp.MaxPitch, 0.05f, 0.12f);
        // the hardest cornering the tyres allow (26 m/s^2 with a bank, 30 here) only leans the kart
        var b = new KartBody { Shape = Car("snowplow") };
        var g = new Ground((_, _) => 0f);
        for (int t = 0; t < 600; t++) Assert.NotEqual(2, b.GroundStep(g, 0, 0f, 0f, 0f, 0f, 20f, 30f, 0f, 1f / 120f, out _));
        Assert.InRange(MathF.Abs(b.Roll), 0.05f, 0.09f);
    }

    // ---------------- in the sims ----------------

    [Fact]
    public void Thirty_six_rally_karts_from_the_grid_do_not_overlap()
    {
        var (start, race, _) = KartPackMeasure.Run(36, 3, 40);
        _out.WriteLine($"start {start}"); _out.WriteLine($"race  {race}");
        Assert.True(start.N > 200, "the grid is packed");
        Assert.True(start.Max < 0.02f, start.ToString());
        Assert.True(race.P99 < 0.01f && race.Max < 0.03f, race.ToString());
    }

    private static List<MinigamePlayer> People(int n) => MinigameSimTests.MakePlayers(n).Select(p => p with { IsBot = false }).ToList();

    private static JinglePop Pop(int n, Dictionary<int, string>? cars = null)
    {
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0f, Cars = cars } };
        g.Start(People(n), 5, false);
        return g;
    }

    private static Dictionary<int, PlayerInput> Inputs(IEnumerable<int> ids, int seq, Func<int, PlayerInput>? f = null)
        => ids.ToDictionary(id => id, id => f?.Invoke(id) ?? new PlayerInput(0, 0, Buttons.None, 0, 0, 0, seq));

    /// <summary>The middle of an open level patch of the arena (no solids, no elements within <paramref name="clear"/> m).</summary>
    private static (float X, float Z, float Y) FlatSpot(JinglePop g, float clear)
    {
        var m = g.Model;
        for (float r = 0f; r < m.Radius - clear; r += 4f)
            for (float a = 0f; a < MathF.Tau; a += 0.25f)
            {
                float cx = MathF.Sin(a) * r, cz = -MathF.Cos(a) * r;
                var g0 = m.GroundAt(cx, cz, 50f, null);
                if (!g0.Has) continue;
                bool ok = true;
                for (float dx = -clear; dx <= clear && ok; dx += 2f)
                    for (float dz = -clear; dz <= clear && ok; dz += 2f)
                    {
                        var gg = m.GroundAt(cx + dx, cz + dz, g0.Y + 2f, null);
                        if (!gg.Has || MathF.Abs(gg.Y - g0.Y) > 0.03f) ok = false;
                    }
                foreach (var s in m.Solids) if (ok && MathF.Abs(s.X - cx) < clear + 2f && MathF.Abs(s.Z - cz) < clear + 2f) ok = false;
                foreach (var e in m.Elements) if (ok && MathF.Abs(e.X - cx) < clear + 3f && MathF.Abs(e.Z - cz) < clear + 3f) ok = false;
                if (ok) return (cx, cz, g0.Y);
            }
        throw new InvalidOperationException("no flat spot");
    }

    [Fact]
    public void A_fast_t_bone_rolls_the_light_kart_which_then_rights_itself_and_drives_on()
    {
        var g = Pop(12, new Dictionary<int, string> { [100] = "snowplow", [103] = "gingersnap" });
        var (cx, cz, cy) = FlatSpot(g, 8f);
        g.DebugPlace(103, cx, cz, MathF.PI * 0.5f, 0f, cy);                 // facing east, at rest
        g.DebugPlace(100, cx, cz + 5f, 0f, 27f, cy);                        // from the south at 27 m/s, into its side
        bool flipped = false, rolledOver = false; int uprightAt = -1, flipAt = -1;
        for (int t = 1; t <= 8 * 60; t++)
        {
            g.Tick(Inputs([100, 103], t, id => new PlayerInput(0, 0, id == 100 && t < 20 || id == 103 && t > 360 ? Buttons.A : Buttons.None, 0, 0, 0, t)));
            var body = g.DebugBody(103);
            if (body.Tumbling && !flipped) { flipped = true; flipAt = t; }
            if (body.Tumbling && MathF.Cos(body.Pitch) * MathF.Cos(body.Roll) < 0.3f) rolledOver = true;
            if (flipped && !body.Tumbling && uprightAt < 0) uprightAt = t;
        }
        _out.WriteLine($"flip at tick {flipAt}, rolled past 73 deg {rolledOver}, upright at tick {uprightAt}; heavy kart body {g.DebugBody(100)}");
        Assert.True(flipped && rolledOver, "the light kart rolls over");
        Assert.False(g.DebugBody(100).Tumbling, "the heavy one does not");
        Assert.True(uprightAt > flipAt && uprightAt - flipAt < 6 * 60, "it rights itself");
        var k = g.GetKart(103);
        Assert.Equal("drive", k.State);
        Assert.Equal(3, k.Balloons);          // no damage
        Assert.True(k.Speed > 3f, "it drives on");
    }

    [Fact]
    public void A_nose_to_tail_tap_or_a_firm_rear_end_never_rolls_a_kart()
    {
        foreach (float sp in new[] { 6f, 14f, 22f })
            foreach (var (a, b) in new[] { ("snowplow", "gingersnap"), ("gingersnap", "snowplow"), ("dasher", "dasher") })
            {
                var g = Pop(12, new Dictionary<int, string> { [100] = a, [103] = b });
                var (cx, cz, cy) = FlatSpot(g, 8f);
                g.DebugPlace(103, cx, cz, 0f, 0f, cy);
                g.DebugPlace(100, cx + 0.3f, cz + 6f, 0f, sp, cy);
                for (int t = 1; t <= 120; t++)
                {
                    g.Tick(Inputs([100, 103], t, id => new PlayerInput(0, 0, id == 100 ? Buttons.A : Buttons.None, 0, 0, 0, t)));
                    Assert.False(g.DebugBody(100).Tumbling || g.DebugBody(103).Tumbling, $"{a} into {b} at {sp}");
                    float lim = sp < 10f ? 0.15f : 0.6f;   // a tap barely moves it; a firm hit (and the spin from 0.3 m off centre) leans it, far from the tip angle (about 1 rad)
                    Assert.True(MathF.Abs(g.DebugBody(103).Roll) < lim && MathF.Abs(g.DebugBody(103).Pitch) < lim, $"{a} into {b} at {sp}: {g.DebugBody(103)}");
                }
                Assert.True(g.GetKart(103).Speed > 1f, "it was hit");
            }
    }

    [Fact]
    public void Pop_karts_packed_together_are_pushed_apart_without_overlap()
    {
        var g = Pop(24);
        var (cx, cz, cy) = FlatSpot(g, 8f);
        var ids = People(24).Select(p => p.PlayerId).ToList();
        // a 4 x 6 block with 2 m between centres (they overlap), all driving toward the middle
        for (int i = 0; i < ids.Count; i++)
        {
            float x = cx + (i % 4 - 1.5f) * 2f, z = cz + (i / 4 - 2.5f) * 2f;
            g.DebugPlace(ids[i], x, z, MathF.Atan2(cx - x, -(cz - z)), 3f, cy);
        }
        var rng = new Random(9);
        float worst = 0f;
        for (int t = 1; t <= 300; t++)
        {
            g.Tick(Inputs(ids, t, _ => new PlayerInput(0, 0, Buttons.A, (float)(rng.NextDouble() * 2 - 1), 0, 0, t)));
            if (t < 3) continue;        // the first ticks take the made-up overlap out
            var f = (PopFrame)g.Snapshot();
            var ks = ids.Select(id => (K: g.GetKart(id), C: f.K.First(x => x.Id == id).Car)).ToArray();
            for (int a = 0; a < ks.Length; a++)
                for (int b = a + 1; b < ks.Length; b++)
                {
                    if (MathF.Abs(ks[a].K.Y - ks[b].K.Y) > 1.5f || ks[a].K.State is not ("drive" or "drift" or "air") || ks[b].K.State is not ("drive" or "drift" or "air")) continue;
                    var ba = KartContact.Body.Kart(KartShapes.For(ks[a].C), 1f, ks[a].K.X, ks[a].K.Z, ks[a].K.Heading, 0, 0, 0);
                    var bb = KartContact.Body.Kart(KartShapes.For(ks[b].C), 1f, ks[b].K.X, ks[b].K.Z, ks[b].K.Heading, 0, 0, 0);
                    if (KartContact.Manifold(ba, bb, out _, out _, out float d, out _, out _)) worst = MathF.Max(worst, d);
                }
        }
        _out.WriteLine($"worst overlap {worst * 100:F2} cm");
        Assert.True(worst < 0.02f, $"{worst}");
    }

    // ---------------- the train ----------------

    private static PopElementRt Train(JinglePop g) => g.Model.Elements.First(e => e.Kind == "train");

    [Fact]
    public void The_train_never_overlaps_karts_parked_on_its_rails_over_a_whole_loop_and_pops_no_balloon()
    {
        var g = Pop(10);
        var tr = Train(g);
        float R = tr.Data.V("radius", 50f), omega = tr.Data.V("omega", 0.16f);
        var ids = People(10).Select(p => p.PlayerId).ToList();
        // parked on the rails every 0.6 rad ahead of the train, along and across the track
        for (int i = 0; i < ids.Count; i++)
        {
            float a = (0.4f + i * 0.6f) * MathF.Sign(omega), x = MathF.Sin(a) * R, z = -MathF.Cos(a) * R;
            var gg = g.Model.GroundAt(x, z, 2f, null);
            g.DebugPlace(ids[i], x, z, i % 2 == 0 ? a : a + MathF.PI * 0.5f, 0f, gg.Has ? gg.Y : 0f);
        }
        var cars = new KartContact.Body[10];
        float worst = 0f; int shoves = 0, pops = 0;
        var seen = new HashSet<(int, string, int)>();
        int loop = (int)(MathF.Tau / MathF.Abs(omega) * 60f) + 60;
        for (int t = 1; t <= loop; t++)
        {
            g.Tick(Inputs(ids, t));
            var f = (PopFrame)g.Snapshot();
            foreach (var e in f.Ev) if (seen.Add((e.T, e.K, e.P))) { if (e.K == "train") shoves++; if (e.K == "pop" && (int)(e.V ?? 0) == PopCause.Hazard) pops++; }
            int nc = JinglePop.TrainCars(tr.Data, g.ClockSeconds, cars);
            foreach (var id in ids)
            {
                var k = g.GetKart(id);
                if (k.State is not ("drive" or "drift" or "air") || k.Y - tr.Y >= JinglePop.TrainClear) continue;
                var kb = KartContact.Body.Kart(KartShapes.For(f.K.First(x => x.Id == id).Car), 1f, k.X, k.Z, k.Heading, 0, 0, 0);
                for (int c = 0; c < nc; c++) if (KartContact.Manifold(kb, cars[c], out _, out _, out float d, out _, out _)) worst = MathF.Max(worst, d);
            }
        }
        _out.WriteLine($"one loop ({loop} ticks): {shoves} shoves, worst overlap with the train {worst * 100:F2} cm, hazard pops {pops}; balloons {string.Join(",", ids.Select(id => g.GetKart(id).Balloons))}");
        Assert.True(shoves >= 5, "the train met the parked karts");
        Assert.True(worst < 0.02f, $"{worst}");
        Assert.Equal(0, pops);
    }

    [Fact]
    public void A_train_hitting_a_kart_side_on_shoves_it_along_and_spins_it()
    {
        var g = Pop(10);
        var tr = Train(g);
        float R = tr.Data.V("radius", 50f), omega = tr.Data.V("omega", 0.16f), vTrain = MathF.Abs(omega) * R;
        var ids = People(10).Select(p => p.PlayerId).ToList();
        int me = ids[0];
        float a0 = 0.5f * MathF.Sign(omega), x = MathF.Sin(a0) * R, z = -MathF.Cos(a0) * R;
        var gg = g.Model.GroundAt(x, z, 2f, null);
        g.DebugPlace(me, x + MathF.Sin(a0) * 0.5f, z - MathF.Cos(a0) * 0.5f, a0, 0f, gg.Has ? gg.Y : 0f);   // across the rails (pointing out), 0.5 m outside the middle line
        float bestSpeed = 0f, bestSpin = 0f, bestTilt = 0f;
        for (int t = 1; t <= 6 * 60; t++)
        {
            g.Tick(Inputs(ids, t));
            var (vx, vz, w) = g.DebugMotion(me);
            var body = g.DebugBody(me);
            bestSpeed = MathF.Max(bestSpeed, MathF.Sqrt(vx * vx + vz * vz)); bestSpin = MathF.Max(bestSpin, MathF.Abs(w));
            bestTilt = MathF.Max(bestTilt, MathF.Abs(body.Roll) + MathF.Abs(body.Pitch));
        }
        _out.WriteLine($"train {vTrain:F1} m/s: kart up to {bestSpeed:F1} m/s, spin {bestSpin:F2} rad/s, tilt {bestTilt:F2} rad; balloons {g.GetKart(me).Balloons}");
        Assert.True(bestSpeed > 0.8f * vTrain, "shoved along");
        Assert.True(bestSpin > 0.3f || bestTilt > 0.1f, "turned or tipped");
        Assert.Equal(3, g.GetKart(me).Balloons);
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(-0.3f)]
    [InlineData(1.2f)]
    public void The_locomotives_cowcatcher_throws_a_kart_on_the_rails_aside_instead_of_pushing_it_along(float off)
    {
        var g = Pop(10);
        var tr = Train(g);
        float R = tr.Data.V("radius", 50f), omega = tr.Data.V("omega", 0.16f), hw = (tr.Data.V("width", 5f) - 0.8f) * 0.5f;     // the cars' half width
        var ids = People(10).Select(p => p.PlayerId).ToList();
        int me = ids[0];
        // parked along the rails just ahead of the locomotive, `off` m outside the middle line
        float a0 = TrainHead(tr, g.ClockSeconds) + 0.25f * MathF.Sign(omega), x = MathF.Sin(a0) * (R + off), z = -MathF.Cos(a0) * (R + off);
        var gg = g.Model.GroundAt(x, z, 2f, null);
        g.DebugPlace(me, x, z, a0 + MathF.PI * 0.5f * MathF.Sign(omega), 0f, gg.Has ? gg.Y : 0f);
        int metAt = -1, clearAt = -1; float carried = 0f;
        for (int t = 1; t <= 8 * 60 && clearAt < 0; t++)
        {
            g.Tick(Inputs(ids, t));
            var k = g.GetKart(me);
            float rad = MathF.Sqrt(k.X * k.X + k.Z * k.Z) - R, ang = MathF.Atan2(k.X, -k.Z);
            if (metAt < 0 && MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz) > 1f) metAt = t;
            if (metAt >= 0) carried = MathF.Max(carried, MathF.Abs(MathF.IEEERemainder(ang - a0, MathF.Tau)) * R);
            if (metAt >= 0 && MathF.Abs(rad) > hw + 0.85f) clearAt = t;     // beside the train, out of its way
        }
        _out.WriteLine($"offset {off} m: met at {metAt / 60f:F2} s, off the track after {(clearAt - metAt) / 60f:F2} s, carried {carried:F1} m; balloons {g.GetKart(me).Balloons}");
        Assert.True(metAt > 0, "the train met the kart");
        Assert.True(clearAt > 0 && clearAt - metAt < 90, "thrown out of the train's way within 1.5 s");
        Assert.True(carried < 12f, $"carried {carried} m along");
        Assert.Equal(3, g.GetKart(me).Balloons);
    }

    private static float TrainHead(PopElementRt tr, float t) => JinglePop.TrainCarAngles(tr.Data, t)[0];

    // ---------------- scenery: solids, raised ground, landmarks ----------------

    /// <summary>Deepest overlap of a kart with the scenery items that stop it (gates and breakables left out: their state is the sim's).</summary>
    private static float SceneryOverlap(JinglePop g, int id, int car)
    {
        var k = g.GetKart(id); var m = g.Model; float worst = 0f;
        var kb = k.State is "gremlin" or "wound" ? KartContact.Body.Circle(JinglePop.GremlinRadius, 1f, k.X, k.Z, 0, 0)
                                                 : KartContact.Body.Kart(KartShapes.For(car), 1f, k.X, k.Z, k.Heading, 0, 0, 0);
        foreach (var it in m.Scenery.Items)
        {
            float x = it.X, z = it.Z, psi = it.Psi;
            if (it.Solid >= 0) { var s = m.Solids[it.Solid]; if (s.Gate != "" || s.Breakable) continue; (x, z, psi) = m.SolidPose(s, g.ClockSeconds); }
            var b = PopScenery.Body(it, x, z, psi, 0f);
            // raised ground stops a kart as the sim judges it: a kart on a ramp has its nose higher toward the top (SceneryStepY)
            if (KartContact.Manifold(kb, b, out _, out _, out float d, out float px, out float pz) && m.Scenery.Stops(it, (it.Ground ? g.SceneryStepY(id, px, pz) : k.Y) + 0.05f, px, pz, k.X, k.Z)) worst = MathF.Max(worst, d);
        }
        return worst;
    }

    [Fact]
    public void A_kart_driven_into_the_side_of_a_hill_bounces_off_it_and_one_on_the_ramp_drives_up()
    {
        var g = Pop(12, new Dictionary<int, string> { [100] = "dasher", [103] = "dasher" });
        int car = KartPackMeasure.ShapeIndex("dasher");
        // the east face of Gingerbread Hill (plateau x -12..12, z -50..-32, 4.5 m up) north of the sled run (under the log bridge), from the east at 25 m/s; and the east sled run up to it
        g.DebugPlace(100, 26f, -35f, -MathF.PI * 0.5f, 25f, 0f);
        g.DebugPlace(103, 40f, -44f, -MathF.PI * 0.5f, 12f, 0f);
        float worst = 0f, minX = 99f, bounce = 0f, topY = 0f;
        for (int t = 1; t <= 4 * 60; t++)
        {
            g.Tick(Inputs([100, 103], t, id => new PlayerInput(0, 0, id == 103 || t < 30 ? Buttons.A : Buttons.None, 0, 0, 0, t)));
            var k = g.GetKart(100);
            worst = MathF.Max(worst, SceneryOverlap(g, 100, car)); minX = MathF.Min(minX, k.X);
            var (vx, _, _) = g.DebugMotion(100); bounce = MathF.Max(bounce, vx);
            topY = MathF.Max(topY, g.GetKart(103).Y);
        }
        _out.WriteLine($"into the hill: closest x {minX:F2} (face at {12f + PopScenery.Skirt:F1}), worst overlap {worst * 100:F2} cm, bounced back at {bounce:F1} m/s; up the run to y {topY:F2}");
        Assert.True(worst < 0.02f, $"{worst}");
        Assert.True(minX > 12f + PopScenery.Skirt, "stopped at the hill");
        Assert.True(bounce > 2f, "bounces off");
        Assert.Equal(3, g.GetKart(100).Balloons);
        Assert.True(topY > 4.4f, "the sled run still leads up");
    }

    [Fact]
    public void Bots_and_gremlins_never_drive_into_the_scenery()
    {
        var players = MinigameSimTests.MakePlayers(16);
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0f } };
        g.Start(players, 7, false);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
        float worst = 0f; int touching = 0, gremTicks = 0; var prev = new Dictionary<int, string>();
        for (int t = 0; t < 90 * 60 && !g.IsFinished; t++)
        {
            g.Tick(players.ToDictionary(p => p.PlayerId, p => g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal)));
            var f = (PopFrame)g.Snapshot();
            foreach (var p in players)
            {
                var k = g.GetKart(p.PlayerId);
                string was = prev.GetValueOrDefault(p.PlayerId, ""); prev[p.PlayerId] = k.State;
                // (a kart put back on the arena this tick is pushed clear in the next one)
                if (k.State is not ("drive" or "drift" or "air" or "gremlin" or "wound") || was is not ("drive" or "drift" or "air" or "gremlin" or "wound")) continue;
                if (k.State is "gremlin" or "wound") gremTicks++;
                float d = SceneryOverlap(g, p.PlayerId, f.K.First(x => x.Id == p.PlayerId).Car);
                if (d > 0f) touching++;
                worst = MathF.Max(worst, d);
            }
        }
        _out.WriteLine($"16 bots for 90 s: {touching} kart-ticks touching the scenery ({gremTicks} gremlin-ticks measured), worst overlap {worst * 100:F2} cm");
        Assert.True(worst < 0.03f, $"{worst}");
    }

    [Theory]
    [InlineData(9, 3)]
    [InlineData(16, 7)]
    [InlineData(36, 5)]
    public void Spawns_respawns_and_new_gremlins_are_never_placed_inside_a_hill_or_a_prop(int n, int seed)
    {
        // every tick, the placement tick included: the start grid, the respawn after a fall and a gremlin put at the rim
        var players = MinigameSimTests.MakePlayers(n);
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0f } };
        g.Start(players, seed, false);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
        float worst = 0f; int placed = 0; var prev = new Dictionary<int, string>();
        for (int t = 0; t < 75 * 60 && !g.IsFinished; t++)
        {
            if (t > 0) g.Tick(players.ToDictionary(p => p.PlayerId, p => g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal)));
            var f = (PopFrame)g.Snapshot();
            foreach (var p in players)
            {
                var k = g.GetKart(p.PlayerId);
                string was = prev.GetValueOrDefault(p.PlayerId, ""); prev[p.PlayerId] = k.State;
                if (k.State is not ("drive" or "drift" or "air" or "gremlin" or "wound")) continue;
                if (was != k.State && was is not ("drive" or "drift" or "air" or "gremlin" or "wound")) placed++;
                worst = MathF.Max(worst, SceneryOverlap(g, p.PlayerId, f.K.First(x => x.Id == p.PlayerId).Car));
            }
        }
        _out.WriteLine($"{n} bots, seed {seed}: {placed} placements, worst overlap with the scenery {worst * 100:F2} cm (placement ticks included)");
        Assert.True(placed >= n, $"{placed}");
        Assert.True(worst < 0.03f, $"{worst}");
    }

    // ---------------- determinism ----------------

    [Fact]
    public void The_sims_with_contacts_and_roll_overs_are_deterministic()
    {
        string RunRally()
        {
            var players = MinigameSimTests.MakePlayers(16);
            var g = new JingleRally { Options = new RallyOptions { Laps = 1, GhostSeconds = 0f } };
            g.Start(players, 21, false);
            var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
            var sb = new System.Text.StringBuilder();
            for (int t = 0; t < 1500; t++)
            {
                g.Tick(players.ToDictionary(p => p.PlayerId, p => g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal)));
                if (t % 50 == 0) sb.Append(JsonSerializer.Serialize((RallyFrame)g.Snapshot()));
            }
            return sb.ToString();
        }
        string RunPop()
        {
            var players = MinigameSimTests.MakePlayers(12);
            var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0f } };
            g.Start(players, 21, false);
            var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
            var sb = new System.Text.StringBuilder();
            for (int t = 0; t < 1500; t++)
            {
                g.Tick(players.ToDictionary(p => p.PlayerId, p => g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal)));
                if (t % 50 == 0) sb.Append(JsonSerializer.Serialize((PopFrame)g.Snapshot()));
            }
            return sb.ToString();
        }
        Assert.Equal(RunRally(), RunRally());
        Assert.Equal(RunPop(), RunPop());
    }
}
