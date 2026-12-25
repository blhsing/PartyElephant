using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Rally without guard rails: the verge edge mode (soft verge, speed cap, respawn at its end), the corner-cut margin,
/// progress protection and bots on the verge. Docs: RALLY_TRACK.md rules 14 to 16, RALLY.md "Verge".</summary>
public class RallyVergeTests
{
    private readonly ITestOutputHelper _out;
    public RallyVergeTests(ITestOutputHelper output) => _out = output;

    private static RallyTrack Toy => ToylandCircuitData.Load();
    /// <summary>The track without boost pads, for physics runs on the Gift Wrap Straight.</summary>
    private static RallyTrack Flat => Toy with { SurfaceZones = Toy.SurfaceZones.Where(z => z.Surface != RallySurface.Boost).ToArray() };

    /// <summary>One hand-driven or bot-driven kart (practice, no ghost) on a track.</summary>
    private sealed class Rig
    {
        public readonly JingleRally G;
        public readonly MinigamePlayer P;
        private readonly Random _rng = new(7);
        private int _seq;
        public int Ticks;
        public readonly List<FrameEvent> Events = new();
        private readonly HashSet<(int, string, int)> _seen = new();

        public Rig(RallyTrack track, string car = "dasher", bool mirrored = false, bool obstacles = true)
        {
            G = new JingleRally { Options = new RallyOptions { Track = track, Mirrored = mirrored, NoObstacles = !obstacles, Cars = new Dictionary<int, string> { [100] = car } } };
            var players = MinigameSimTests.MakePlayers(1);
            P = players[0];
            G.Start(players, 4, true);
            G.DebugGhost(P.PlayerId, 0);
        }
        public RallyTrackModel M => G.Model;
        public RallyKartInfo K => G.GetKart(P.PlayerId);

        public void Place(float rel, float d, float speed, float headingOffset = 0f) => G.DebugPlace(P.PlayerId, rel, d, speed, headingOffset);

        public void Step(PlayerInput input)
        {
            G.Tick(new Dictionary<int, PlayerInput> { [P.PlayerId] = input });
            Ticks++;
            foreach (var e in ((RallyFrame)G.Snapshot()).Ev) if (_seen.Add((e.T, e.K, e.P))) Events.Add(e);
        }
        public void Hand(int ticks, Buttons b = Buttons.A, float steer = 0f, Action? each = null)
        {
            for (int t = 0; t < ticks; t++) { Step(new PlayerInput(steer, 0, b, 0, 0, 0, ++_seq)); each?.Invoke(); }
        }
        public void Bot(int ticks, BotSkill skill = BotSkill.Expert, Func<bool>? stop = null, Action? each = null)
        {
            for (int t = 0; t < ticks; t++)
            {
                Step(G.BotInput(P.PlayerId, _rng, skill));
                each?.Invoke();
                if (stop != null && stop()) break;
            }
        }
    }

    // the Gift Wrap Straight from its start, 96 m before the line (road half width 10, verge ends at 18 m; 132 m of straight)
    private static float StraightRel(RallyTrackModel m) => m.Length - 96f;

    // ---------------- the verge as data ----------------

    [Fact]
    public void Toyland_has_no_walls_anywhere_and_only_the_avalanche_drop_stays_open()
    {
        foreach (var t in new[] { Toy, ToylandCircuit.Create(), Toy.Mirrored() })
        {
            foreach (var s in t.Sections)
            {
                Assert.NotEqual(RallyEdge.Wall, s.LeftEdge); Assert.NotEqual(RallyEdge.Wall, s.RightEdge);
                Assert.NotEqual(RallyEdge.Shoulder, s.LeftEdge); Assert.NotEqual(RallyEdge.Shoulder, s.RightEdge);
            }
            var open = t.Sections.SelectMany(s => new[] { (s.Id, s.LeftEdge), (s.Id, s.RightEdge) }).Where(x => x.Item2 == RallyEdge.Open).ToList();
            Assert.Single(open);
            Assert.Equal("avalanche", open[0].Id);
            Assert.Equal(18f, t.VergeMaxDistance);
            Assert.Empty(RallyTrackValidator.Validate(t));
        }
        // the old modes still load and work
        var walled = ToylandCircuit.Create(walled: true);
        Assert.Contains(walled.Sections, s => s.LeftEdge == RallyEdge.Wall);
        Assert.Contains(walled.Sections, s => s.LeftEdge == RallyEdge.Shoulder);
        Assert.Empty(RallyTrackValidator.Validate(walled));
    }

    [Fact]
    public void Verge_data_and_dressing_round_trip_and_the_mirror_swaps_sides()
    {
        var t = Toy;
        Assert.All(t.Sections, s => Assert.NotEmpty(s.Dressing));
        Assert.All(t.Sections, s => Assert.Contains(s.Dressing, d => d.Kind == "snowBank" || d.Kind == "iceShore" || d.Kind == "rocks" || d.Kind == "boughs"));
        var kinds = t.Sections.SelectMany(s => s.Dressing).Select(d => d.Kind).ToHashSet();
        foreach (var kind in new[] { "treeLine", "lights", "snowBank", "lampPosts", "cottages", "candyCanes" }) Assert.Contains(kind, kinds);
        Assert.DoesNotContain(kinds, k => k.Contains("rail", StringComparison.OrdinalIgnoreCase) || k.Contains("wall", StringComparison.OrdinalIgnoreCase) || k.Contains("fence", StringComparison.OrdinalIgnoreCase));
        var back = RallyTrackLoader.Load(RallyTrackLoader.ToJson(t));
        Assert.Equal(RallyTrackLoader.ToJson(t), RallyTrackLoader.ToJson(back));
        Assert.Equal(t.Sections.Select(s => s.VergeLimit), back.Sections.Select(s => s.VergeLimit));
        var mir = t.Mirrored();
        var avalanche = t.Sections.First(s => s.Id == "avalanche"); var mAval = mir.Sections.First(s => s.Id == "avalanche");
        Assert.Equal(RallyEdge.Open, avalanche.RightEdge); Assert.Equal(RallyEdge.Open, mAval.LeftEdge);
        Assert.Equal(avalanche.Dressing.Count(d => d.Side == "left"), mAval.Dressing.Count(d => d.Side == "right"));
        Assert.Equal(avalanche.Dressing.Count(d => d.Side == "right"), mAval.Dressing.Count(d => d.Side == "left"));
        // the model tells the renderer where the ground ends
        var m = new RallyTrackModel(t);
        var pp = m.PositionAt(m.WrapS(m.StartS - 60f), 0); var p = m.Project(pp.X, pp.Z);
        var (lo, hi) = m.GroundExtent(p);
        Assert.Equal(-m.GroundLimit(p, false), lo, 3); Assert.Equal(m.GroundLimit(p, true), hi, 3);      // the verge and the land beyond it (RallyLand)
        Assert.InRange(-lo, 18f, 18f + RallyLand.Width); Assert.InRange(hi, 18f, 18f + RallyLand.Width);
        Assert.Equal(18f, m.VergeLimit(p.Section, p.Half), 1);
        Assert.Equal(float.PositiveInfinity, m.GroundExtent(m.Project(m.PositionAt(m.SAtU(60f), 0).X, m.PositionAt(m.SAtU(60f), 0).Z)).Right);
    }

    [Fact]
    public void The_validator_checks_verge_fields_dressing_and_the_reach_of_a_verge()
    {
        var t = Toy;
        string Msg(RallyTrack bad) => string.Join("|", RallyTrackValidator.Validate(bad));
        Assert.Contains("vergeMaxDistance", Msg(t with { VergeMaxDistance = 3f }));
        Assert.Contains("vergeMaxDistance", Msg(t with { VergeMaxDistance = 90f }));
        Assert.Contains("sections[2].vergeLimit", Msg(t with { Sections = t.Sections.Select((s, i) => i == 2 ? s with { VergeLimit = 2f } : s).ToArray() }));
        Assert.Contains("dressing[0].side", Msg(t with { Sections = t.Sections.Select((s, i) => i == 1 ? s with { Dressing = [s.Dressing[0] with { Side = "up" }] } : s).ToArray() }));
        Assert.Contains("dressing[0].kind", Msg(t with { Sections = t.Sections.Select((s, i) => i == 1 ? s with { Dressing = [s.Dressing[0] with { Kind = "" }] } : s).ToArray() }));
        Assert.Contains("dressing[0].density", Msg(t with { Sections = t.Sections.Select((s, i) => i == 1 ? s with { Dressing = [s.Dressing[0] with { Density = 2f }] } : s).ToArray() }));
        // a verge so wide that it reaches the centre of a bend, or another stretch of road
        var wide = t with { VergeMaxDistance = 40f, Sections = t.Sections.Select(s => s with { VergeLimit = null }).ToArray() };
        string wm = Msg(wide);
        Assert.Contains("verge:", wm);
        Assert.True(wm.Contains("centre of the bend") || wm.Contains("reaches the road"), wm);
    }

    // ---------------- verge physics ----------------

    [Fact]
    public void On_the_verge_the_kart_is_slow_and_slippery_but_never_stopped_and_nothing_is_solid()
    {
        var rig = new Rig(Flat);
        var m = rig.M;
        float rel = StraightRel(m);
        var road = new Rig(Flat);
        road.Place(rel, 0f, 24f); road.Hand(180);
        float roadSpeed = road.K.Speed;
        rig.Place(rel, 13f, 24f);                       // 3 m beyond the road edge, 5 m short of the end of the verge
        var speeds = new List<float>();
        rig.Hand(60 * 4, each: () => speeds.Add(rig.K.Speed));
        var k = rig.K;
        _out.WriteLine($"road after 3 s {roadSpeed:F1} m/s; verge speed after 1 s {speeds[59]:F1}, 2 s {speeds[119]:F1}, 4 s {k.Speed:F1}; D={k.D:F1}");
        Assert.Equal(RallySurface.Verge, k.Surface);
        Assert.True(speeds[59] < 18.5f, "strong drag: the speed falls fast");
        Assert.InRange(k.Speed, 6f, 0.7f * roadSpeed);              // slower than the road by far, but never a dead stop
        Assert.True(speeds.Skip(120).All(v => v > 6f), "never a dead stop");
        Assert.DoesNotContain(rig.Events, e => e.K is "crash" or "fell");
        Assert.Equal("drive", k.State);
        Assert.True(MathF.Abs(k.D - 13f) < 1f, "there is no wall: the kart keeps its line on the verge");
        // less grip: a full-lock turn at the same speed slides more on the verge than on the road
        float Turn(float d)
        {
            var r = new Rig(Flat);
            r.Place(rel, d, 14f);
            r.Hand(20, steer: 0f);
            float h0 = r.K.Heading;
            r.Hand(30, steer: 1f);
            return RallyTrackModel.Wrap(r.K.Heading - h0);      // radians turned in half a second at full lock
        }
        float roadSlide = Turn(0f), vergeSlide = Turn(12f);
        _out.WriteLine($"heading change in 0.5 s at full lock: road {roadSlide:F2} rad, verge {vergeSlide:F2} rad");
        Assert.True(vergeSlide < roadSlide - 0.1f, "less grip on the verge: wider turns");
    }

    [Fact]
    public void The_off_road_stat_softens_the_verge_a_little_but_never_cancels_it()
    {
        float Top(string car)
        {
            var r = new Rig(Flat, car);
            r.Place(StraightRel(r.M), 12f, 20f);
            r.Hand(60 * 4);
            return r.K.Speed;
        }
        float Road(string car)
        {
            var r = new Rig(Flat, car);
            r.Place(StraightRel(r.M), 0f, 20f);
            r.Hand(60 * 4);
            return r.K.Speed;
        }
        foreach (var car in new[] { "dasher", "snowplow", "cometsled" })
            _out.WriteLine($"{car}: verge {Top(car):F1} vs road {Road(car):F1} m/s after 4 s");
        Assert.True(Top("snowplow") > Top("dasher"));
        Assert.True(Top("snowplow") < 0.75f * Road("snowplow"), "even the Snowplow is much slower on the verge");
        Assert.True(Top("cometsled") < 0.65f * Road("cometsled"));
    }

    [Fact]
    public void Mirrored_variant_has_its_verge_on_the_left_too()
    {
        var rig = new Rig(Flat, mirrored: true);
        float rel = StraightRel(rig.M);
        rig.Place(rel, -13f, 22f);
        rig.Hand(60 * 3);
        Assert.Equal(RallySurface.Verge, rig.K.Surface);
        Assert.InRange(rig.K.Speed, 6f, 17f);
        Assert.DoesNotContain(rig.Events, e => e.K is "crash" or "fell");
        // the avalanche drop is on the left in the mirror: a kart pushed over it falls, over the verge side it does not
        var m = rig.M;
        float s = m.SAtU(60f);
        var fall = new Rig(Toy, mirrored: true);
        fall.G.DebugPlace(fall.P.PlayerId, fall.M.RelToStart(s), -3f, 20f, -0.7f);
        fall.Hand(60 * 2);
        Assert.Contains(fall.Events, e => e.K == "fell");
    }

    [Theory]
    [InlineData(18f)]
    [InlineData(20f)]
    public void Past_the_end_of_the_verge_and_its_land_the_kart_is_put_back_on_the_road_without_a_fall_or_a_crash(float limit)
    {
        // out of bounds (RallyLand, RallyLandTests): no fall through the snow first, the elf picks the kart up where it stops having ground
        var t = Flat with { VergeMaxDistance = limit, Sections = Toy.Sections.Select(s => s with { VergeLimit = null }).ToArray() };
        var rig = new Rig(t, obstacles: false);           // the verge itself (the roadside trunks would stop the kart first)
        var m = rig.M;
        // a straight stretch whose right side ends in the open (no snow bank there: RallyLand)
        int k0 = Enumerable.Range(0, m.Count).First(i => Enumerable.Range(0, 20).All(j => { int q = (i + j) % m.Count; return !m.BankAt(q, 1) && m.HasGroundAtU(m.U[q]) && m.Data.Sections[m.SectionAt(q)].RightEdge == RallyEdge.Verge && !m.IceAt(q, 1) && MathF.Abs(m.CurvatureAt(q)) < 0.012f; }));
        float rel = m.RelToStart(m.S[k0]);
        rig.Place(rel, 8f, 20f, 0.6f);          // a shallow angle off the road, towards the right
        float maxD = 0; float dAtOut = float.NaN, endAtOut = float.NaN; bool fellFirst = false; float backD = float.NaN; bool backGrounded = false;
        rig.Hand(60 * 9, each: () =>
        {
            var k = rig.K;
            if (k.State == "drive") maxD = MathF.Max(maxD, k.D);
            if (k.State == "falling" && float.IsNaN(dAtOut)) fellFirst = true;      // before it is put back (afterwards it drives on down the road)
            if (!float.IsNaN(dAtOut) && float.IsNaN(backD) && k.State == "drive") { backD = k.D; backGrounded = k.Grounded; }      // the first tick back on its wheels
            if (float.IsNaN(dAtOut) && k.State == "carried")
            {
                dAtOut = maxD;
                var tp = m.Project(k.X, k.Z, -1);
                endAtOut = m.GroundLimit(tp, true);
            }
        });
        _out.WriteLine($"limit {limit}: put back after D={dAtOut:F1} (the ground ends at {endAtOut:F1} there)");
        Assert.False(fellFirst, "no fall through the snow");
        Assert.Equal(1f, rig.Events.First(e => e.K == "fell").V);      // out of bounds
        Assert.DoesNotContain(rig.Events, e => e.K == "crash");
        Assert.InRange(dAtOut, limit - 0.5f, endAtOut + 0.6f);
        Assert.InRange(endAtOut, limit, limit + RallyLand.Width + 0.1f);
        // the carry (no fall first), then it drives again on the road
        var fell = rig.Events.First(e => e.K == "fell"); var back = rig.Events.First(e => e.K == "respawn");
        Assert.InRange(back.T - fell.T, JingleRally.CarryTicks - 3, JingleRally.CarryTicks + 3);
        Assert.True(MathF.Abs(backD) < 6f && backGrounded, $"back on the road: D {backD:F1}");
        // inside the limit nothing happens
        var calm = new Rig(t, obstacles: false);
        calm.Place(rel, limit - 2.5f, 22f);
        calm.Hand(60 * 2);
        Assert.DoesNotContain(calm.Events, e => e.K == "fell");
    }

    [Fact]
    public void The_ski_jump_ravine_and_the_avalanche_drop_stay_real_hazards()
    {
        var m = new RallyTrackModel(Toy);
        // the gap spans the whole width, verge included
        var g = Toy.Gaps[0];
        var mid = m.PositionAt(m.SAtU((g.U0 + g.U1) / 2), 12f);
        Assert.False(m.HasGround(m.Project(mid.X, mid.Z)));
        // the open edge of the pass has no ground just beyond the road, the verge on the other side has
        var pass = m.PositionAt(m.SAtU(60f), 0);
        float half = m.Project(pass.X, pass.Z).Half;
        var rightOf = m.PositionAt(m.SAtU(60f), half + 2f); var leftOf = m.PositionAt(m.SAtU(60f), -(half + 2f));
        Assert.False(m.HasGround(m.Project(rightOf.X, rightOf.Z)));
        Assert.True(m.HasGround(m.Project(leftOf.X, leftOf.Z)));
        Assert.Equal(RallySurface.Verge, m.SurfaceAt(m.Project(leftOf.X, leftOf.Z)));
    }

    // ---------------- progress and checkpoints on the verge ----------------

    [Fact]
    public void Progress_is_ground_truth_on_the_verge_a_lap_needs_every_checkpoint_and_a_jump_across_does_not_count()
    {
        // (1) a kart that drives onto the verge and along it earns exactly the distance along the road
        var a = new Rig(Flat);
        float rel = StraightRel(a.M);
        a.Place(rel, 0f, 20f);
        float p0 = a.K.Progress;
        a.Hand(60 * 3, steer: 0f);
        float onRoad = a.K.Progress - p0;
        var b = new Rig(Flat);
        b.Place(rel, 12f, 20f);
        float q0 = b.K.Progress;
        b.Hand(60 * 3, steer: 0f);
        _out.WriteLine($"progress in 3 s: road {onRoad:F1} m, verge {b.K.Progress - q0:F1} m");
        Assert.True(b.K.Progress - q0 > 20f && b.K.Progress - q0 < onRoad);

        // (2) a lap is counted on the verge too (the line is crossed 12 m right of the centre), after the checkpoints before it
        var c = new Rig(Toy);
        c.Place(c.M.Length - 36f, 12f, 16f);
        c.Hand(60 * 6);
        Assert.Equal(1, c.K.LapsDone);

        // (3) with verges wide enough to reach another stretch of road (an invalid track, on purpose), driving straight across never credits the other road
        var wide = Toy with { VergeMaxDistance = 40f, Sections = Toy.Sections.Select(s => s with { VergeLimit = 40f }).ToArray() };
        var d = new Rig(wide);
        var md = d.M;
        float sA = md.SAtU(17.2f), sB = md.SAtU(44.5f);
        var pa = md.PositionAt(sA, 0); var pb = md.PositionAt(sB, 0);
        float want = MathF.Atan2(pb.X - pa.X, -(pb.Z - pa.Z));
        float tangent = MathF.Atan2(pa.Tx, -pa.Tz);
        d.G.DebugPlace(d.P.PlayerId, md.RelToStart(sA), 0f, 20f, RallyTrackModel.Wrap(want - tangent));
        float start = d.K.Progress, maxJump = 0, prev = start, minDist = float.MaxValue; bool reset = false;
        d.Hand(60 * 6, each: () => { minDist = MathF.Min(minDist, MathF.Sqrt((d.K.X - pb.X) * (d.K.X - pb.X) + (d.K.Z - pb.Z) * (d.K.Z - pb.Z))); if (d.K.State is "drive" or "drift" or "air" && !reset) maxJump = MathF.Max(maxJump, MathF.Abs(d.K.Progress - prev)); else reset = true; prev = d.K.Progress; });      // jumps while driving (a kart put back out of bounds is moved by the elf, not credited)
        float dist = MathF.Sqrt((d.K.X - pb.X) * (d.K.X - pb.X) + (d.K.Z - pb.Z) * (d.K.Z - pb.Z));
        _out.WriteLine($"cross-country: progress {d.K.Progress - start:F1} m (the other road is {md.RelToStart(sB) - md.RelToStart(sA):F0} m ahead), largest step {maxJump:F2} m, closest approach {minDist:F1} m, now {dist:F0} m away, state {d.K.State}");
        Assert.True(maxJump < 3f * 24f / 60f + 3f, "progress never jumps");
        Assert.True(minDist < 6f, "the kart really did reach the other road");
        Assert.True(d.K.Progress - start < 20f, "the shortcut is not credited");
    }

    // ---------------- corner cuts ----------------

    private sealed record CornerWindow(float S0, float S1);

    private static List<CornerWindow> Corners(RallyTrackModel m, float minCurv = 1f / 230f, float minLen = 24f)
    {
        var list = new List<CornerWindow>();
        float? start = null; float last = 0;
        for (float s = 0; s < m.Length; s += 3f)
        {
            bool bend = MathF.Abs(m.LineCurvature(s)) > minCurv;
            if (bend) { start ??= s; last = s; }
            else if (start is { } s0 && s - last > 25f)
            {
                if (last - s0 >= minLen) list.Add(new CornerWindow(s0, last));
                start = null;
            }
        }
        if (start is { } e && last - e >= minLen) list.Add(new CornerWindow(e, last));
        // skip the jumps (the cars must take those straight)
        return list.Where(w => !Jumpy(m, w)).ToList();
    }

    private static bool Jumpy(RallyTrackModel m, CornerWindow w)
    {
        foreach (var r in m.Data.Ramps.Select(r => m.SAtU(r.U0)).Concat(m.Data.Gaps.Select(g => m.SAtU(g.U0))))
            if (r > w.S0 - 90f && r < w.S1 + 90f) return true;
        return false;
    }

    /// <summary>A line that hugs the inside end of the verge through the bends (2.5 m short of the end of the ground) and follows the road line elsewhere.</summary>
    private static Func<float, float> CutLine(RallyTrackModel m)
    {
        return s =>
        {
            float c = 0; for (int j = -4; j <= 4; j++) c += m.LineCurvature(s + j * 5f); c /= 9f;
            float line = m.LineOffset(s);
            float w = Math.Clamp((MathF.Abs(c) - 1f / 400f) / (1f / 200f - 1f / 400f), 0f, 1f);
            w = w * w * (3f - 2f * w);
            var p = m.PositionAt(s, 0);
            var tp = m.Project(p.X, p.Z);
            float lim = m.VergeLimit(tp.Section, tp.Half) - 2.5f;
            var sec = m.Data.Sections[tp.Section];
            var inside = c > 0 ? sec.RightEdge : sec.LeftEdge;
            if (inside != RallyEdge.Verge) return line;
            return line + (MathF.Sign(c) * lim - line) * w;
        };
    }

    private static (float Seconds, int Falls) Time(RallyTrack track, bool mirrored, CornerWindow w, string car, bool cut)
    {
        var rig = new Rig(track, car, mirrored);
        var m = rig.M;
        if (cut) rig.G.DebugAimOffset = CutLine(m);
        float s0 = m.WrapS(w.S0 - 110f), s1 = w.S1 + 70f;
        rig.G.DebugPlace(rig.P.PlayerId, m.RelToStart(s0), m.LineOffset(s0), 17f);
        float target = rig.K.Progress + (s1 - s0);
        rig.Bot(60 * 60, BotSkill.Expert, stop: () => rig.K.Progress >= target);
        return (rig.Ticks / 60f, rig.Events.Count(e => e.K == "fell"));
    }

    [Theory]
    [InlineData("dasher", false)]
    [InlineData("snowplow", false)]
    [InlineData("cometsled", false)]
    [InlineData("dasher", true)]
    public void Cutting_a_corner_across_the_verge_never_beats_the_road_line(string car, bool mirrored)
    {
        const float margin = 0.25f;           // seconds per corner window (stated margin; the numbers below are far from it)
        var track = Toy;
        var m = new RallyTrackModel(mirrored ? track.Mirrored() : track);
        var corners = Corners(m);
        Assert.True(corners.Count >= 4, $"{corners.Count} corners found");
        float worst = float.MaxValue;
        foreach (var w in corners)
        {
            var (tRoad, fRoad) = Time(track, mirrored, w, car, cut: false);
            var (tCut, fCut) = Time(track, mirrored, w, car, cut: true);
            float gain = tRoad - tCut;
            worst = MathF.Min(worst, -gain);
            _out.WriteLine($"{car}{(mirrored ? " mirrored" : "")} corner s={w.S0:F0}-{w.S1:F0} m: road {tRoad:F2} s, verge cut {tCut:F2} s (cut gains {gain:+0.00;-0.00} s), falls {fRoad}/{fCut}");
            Assert.True(gain <= margin, $"cutting the corner at {w.S0:F0} m gains {gain:F2} s (margin {margin} s)");
        }
        _out.WriteLine($"{car}: the cut loses {worst:F2} s at best over {corners.Count} corners");
    }

    [Fact]
    public void The_validator_measures_the_best_chord_over_the_verge_and_the_toyland_circuit_is_within_the_margin()
    {
        foreach (var track in new[] { Toy, Toy.Mirrored(), ToylandCircuit.Create() })
        {
            var m = new RallyTrackModel(track);
            float gain = RallyTrackValidator.MaxVergeCutGain(track, m, out int a, out int b);
            _out.WriteLine($"{track.Id}: best chord saves {gain:F2} m (limit {RallyVerge.CutMarginMetres} m) between u={(a >= 0 ? m.U[a] : -1):F1} and u={(b >= 0 ? m.U[b] : -1):F1}");
            Assert.True(gain <= RallyVerge.CutMarginMetres);
        }
        // the rule has teeth: if the verge were as fast as the road, cutting corners would pay
        var mm = new RallyTrackModel(Toy);
        Assert.True(RallyTrackValidator.MaxVergeCutGain(Toy, mm, out _, out _, speedFactor: 1f) > RallyVerge.CutMarginMetres);
    }

    [Fact]
    public void A_full_lap_cutting_every_bend_is_slower_than_the_road_line()
    {
        double Lap(bool cut)
        {
            var rig = new Rig(Toy);
            if (cut) rig.G.DebugAimOffset = CutLine(rig.M);
            rig.G.DebugPlace(rig.P.PlayerId, 0f, rig.M.LineOffset(rig.M.StartS), 15f);
            float target = rig.K.Progress + 2 * rig.M.Length;
            int falls = 0;
            rig.Bot(60 * 400, BotSkill.Expert, stop: () => rig.K.Progress >= target);
            falls = rig.Events.Count(e => e.K == "fell");
            _out.WriteLine($"{(cut ? "cutting" : "road line")}: {rig.Ticks / 60.0:F1} s for 2 laps, falls {falls}");
            return rig.Ticks / 60.0;
        }
        double road = Lap(false), cut = Lap(true);
        Assert.True(cut >= road - 0.25, $"cut {cut:F1} s vs road {road:F1} s");
    }

    // ---------------- bots ----------------

    [Fact]
    public void A_bot_that_finds_itself_on_the_verge_drives_back_onto_the_road_line()
    {
        foreach (var (d, heading) in new[] { (13f, 0.5f), (-13f, -0.5f), (9f, 0.0f), (12f, -0.8f) })
        {
            var rig = new Rig(Toy);
            rig.Place(StraightRel(rig.M), d, 14f, heading);
            float onRoadAt = -1;
            rig.Bot(60 * 12, BotSkill.Normal, each: () =>
            {
                if (onRoadAt < 0 && MathF.Abs(rig.K.D) < rig.M.PositionAt(rig.K.S, 0).Half - 1f) onRoadAt = rig.Ticks / 60f;
            });
            _out.WriteLine($"start d={d} heading {heading}: back on the road after {onRoadAt:F1} s, falls {rig.Events.Count(e => e.K == "fell")}");
            Assert.DoesNotContain(rig.Events, e => e.K == "fell");
            Assert.InRange(onRoadAt, 0f, 7f);      // the land beyond the verge has trees too (RallyLand)
            Assert.True(rig.K.Speed > 12f, "and back up to speed");
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(12, false)]
    [InlineData(36, false)]
    [InlineData(1, true)]
    [InlineData(12, true)]
    public void Bots_finish_three_laps_without_stalls(int n, bool mirrored)
    {
        // Santa's gift boosts and the items are left out: this measures the bots' own driving (a fall resets progress a little, which reads as a stall)
        var g = new JingleRally { Options = new RallyOptions { Laps = 3, Track = Toy, Mirrored = mirrored, FinishCountdownSeconds = 150f, LastKartSeconds = 150f, Santa = false, NoTalents = true, Items = false } };   // the bots' own driving (the talents knock karts about on purpose)
        var players = MinigameSimTests.MakePlayers(n);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(31 * n + p.PlayerId));
        g.Start(players, 100 + n, false);
        var inputs = new Dictionary<int, PlayerInput>();
        var lastProg = new float[n]; var stallStart = new int[n]; float worstStall = 0; int falls = 0, crashes = 0;
        var seen = new HashSet<(int, string, int)>();
        int tick = 0;
        for (; tick < 600 * 60 && !g.IsFinished; tick++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal);
            g.Tick(inputs);
            for (int i = 0; i < n; i++)
            {
                var k = g.GetKart(players[i].PlayerId);
                if (k.Progress > lastProg[i] + 0.05f || k.Finished || tick < 300) { if (tick > 300 && !k.Finished) worstStall = MathF.Max(worstStall, (tick - stallStart[i]) / 60f); lastProg[i] = MathF.Max(lastProg[i], k.Progress); stallStart[i] = tick; }
                else if (!k.Finished && k.State == "drive") worstStall = MathF.Max(worstStall, (tick - stallStart[i]) / 60f);
            }
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
            {
                if (!seen.Add((e.T, e.K, e.P))) continue;
                if (e.K == "fell") falls++;
                if (e.K == "crash") crashes++;
            }
        }
        var fr = (RallyFrame)g.Snapshot();
        _out.WriteLine($"{n} bots{(mirrored ? " mirrored" : "")}: race {tick / 60.0:F1} s, finished {fr.K.Count(k => k.Ft > 0)}/{n}, worst stall {worstStall:F1} s, falls {falls}, crashes {crashes}");
        Assert.True(g.IsFinished);
        Assert.All(fr.K, k => Assert.True(k.Ft > 0, $"kart {k.Id} did not finish"));
        Assert.True(worstStall < 3.5f, $"a kart made no progress for {worstStall:F1} s");     // 3.1 s once with the Rally class scales (a bump in a pack)
        Assert.Equal(0, crashes);
        Assert.True(falls <= Math.Max(1, n / 6), $"{falls} falls");
    }

    [Fact]
    public void Karts_still_bump_each_other_on_the_verge()
    {
        var g = new JingleRally { Options = new RallyOptions { Track = Toy } };
        var players = MinigameSimTests.MakePlayers(2);
        g.Start(players, 4, true);
        float rel = StraightRel(g.Model);
        g.DebugGhost(players[0].PlayerId, 0); g.DebugGhost(players[1].PlayerId, 0);
        g.DebugPlace(players[0].PlayerId, rel, 12f, 12f);
        g.DebugPlace(players[1].PlayerId, rel - 1.2f, 12f, 17f);       // right behind it and faster
        var inputs = new Dictionary<int, PlayerInput>();
        bool bumped = false;
        for (int t = 0; t < 120; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, t + 1);
            g.Tick(inputs);
            bumped |= ((RallyFrame)g.Snapshot()).Ev.Any(e => e.K == "bump");
        }
        Assert.True(bumped);
    }
}
