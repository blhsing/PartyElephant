using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Speed strips in Jingle Rally (docs/RALLY.md "Speed strips"): effect, direction, validator, bots, tracks.</summary>
public class RallyStripTests
{
    private readonly ITestOutputHelper _out;
    public RallyStripTests(ITestOutputHelper o) => _out = o;

    internal static double LapTime(RallyTrack track, BotSkill level, int seed = 3, int laps = 2, bool mirror = false)
    {
        var g = new JingleRally { Options = new RallyOptions { Laps = laps, Track = track, Mirrored = mirror, Items = false } };     // the bots' own driving (no items)
        var players = MinigameSimTests.MakePlayers(1);
        var rng = new Random(seed);
        g.Start(players, seed, false);
        var inp = new Dictionary<int, PlayerInput>();
        for (int t = 0; t < 600 * 60 && !g.IsFinished; t++)
        {
            inp[players[0].PlayerId] = g.BotInput(players[0].PlayerId, rng, level);
            g.Tick(inp);
        }
        Assert.True(g.IsFinished, $"{track.Id} {level} did not finish");
        return ((RallyFrame)g.Snapshot()).K[0].Ft / (double)laps;
    }

    [Fact]
    public void Lap_times_report()
    {
        foreach (var id in new[] { RallyTracks.DefaultId, RallyTracks.ToylandId })
        {
            var t = RallyTracks.Get(id);
            _out.WriteLine($"{id}: " + string.Join(", ", new[] { BotSkill.Easy, BotSkill.Normal, BotSkill.Hard, BotSkill.Expert }.Select(l => $"{l} {LapTime(t, l):F2}")));
        }
    }
}
public class RallyStripEffectTests
{
    private static RallyTrack WithStrips(params RallyElement[] els) =>
        ToylandCircuitData.Load() with { Elements = els, Routes = [], Features = [] };

    private static RallyElement Strip(string id, string kind, float u0, float u1, float mult, float dir = 1f, float lmin = -1f, float lmax = 1f) =>
        new() { Id = id, Kind = kind, U0 = u0, U1 = u1, LatMin = lmin, LatMax = lmax, Values = new() { ["mult"] = mult, ["dir"] = dir } };

    private sealed class Rig
    {
        public readonly JingleRally G; public readonly int Id; private int _seq;
        public Rig(RallyTrack t)
        {
            G = new JingleRally { Options = new RallyOptions { Track = t } };
            var p = MinigameSimTests.MakePlayers(1); Id = p[0].PlayerId;
            G.Start(p, 4, true); G.DebugGhost(Id, 0);
        }
        public void Place(float u, float speed, float heading = 0f) => G.DebugPlace(Id, G.Model.RelToStart(G.Model.SAtU(u)), 0f, speed, heading);
        public float Run(int ticks, bool gas = true, Action<RallyKartInfo>? each = null)
        {
            var d = new Dictionary<int, PlayerInput>();
            for (int i = 0; i < ticks; i++) { d[Id] = new PlayerInput(0, 0, gas ? Buttons.A : Buttons.None, 0, 0, 0, ++_seq); G.Tick(d); each?.Invoke(G.GetKart(Id)); }
            return G.GetKart(Id).Speed;
        }
        public int St => ((RallyFrame)G.Snapshot()).K[0].St;
        public int Events(string kind) => ((RallyFrame)G.Snapshot()).Ev.Count(e => e.K == kind);
    }

    [Fact]
    public void A_boost_strip_lifts_the_speed_over_the_normal_top_speed_and_it_fades_after_the_strip()
    {
        float top = RallyCars.Dasher.RallyTop;
        var r = new Rig(WithStrips(Strip("b", "boostStrip", 18.4f, 19.5f, 1.3f)));
        r.Place(18.2f, top);
        float peak = 0; int stSeen = 0;
        r.Run(75, true, k => { peak = MathF.Max(peak, k.Speed); if (r.St == 1) stSeen++; });
        Assert.InRange(peak, top * 1.15f, top * 1.3f * 1.02f);
        Assert.True(stSeen > 20);
        r.Run(120);
        Assert.True(r.G.GetKart(r.Id).Speed < top * 1.05f, "back to the normal top speed after the afterglow");
        Assert.Equal(0, r.St);
    }

    [Fact]
    public void A_boost_strip_accelerates_even_without_the_throttle_and_a_stronger_strip_is_faster()
    {
        float Peak(float mult)
        {
            var r = new Rig(WithStrips(Strip("b", "boostStrip", 18.4f, 19.5f, mult)));
            r.Place(18.2f, RallyCars.Dasher.RallyTop * 0.8f);
            float p = 0; r.Run(50, false, k => p = MathF.Max(p, k.Speed)); return p;
        }
        Assert.True(Peak(1.3f) > RallyCars.Dasher.RallyTop * 0.9f);
        Assert.True(Peak(1.4f) > Peak(1.15f));
    }

    [Fact]
    public void A_slow_strip_bleeds_the_speed_off_to_its_multiplier()
    {
        float top = RallyCars.Dasher.RallyTop;
        var r = new Rig(WithStrips(Strip("s", "slowStrip", 18.4f, 19.9f, 0.6f)));
        r.Place(18.2f, top);
        float low = 99; r.Run(100, true, k => { if (k.Forward > 0) low = MathF.Min(low, k.Speed); });
        Assert.True(low < top * 0.7f, $"slowed to {low:F1} of {top}");
        Assert.True(low > top * 0.5f);
    }

    [Fact]
    public void Strips_know_their_direction_and_leave_an_airborne_kart_alone()
    {
        float top = RallyCars.Dasher.RallyTop;
        // against the strip's direction (dir -1 strip, kart going along the road): no effect
        var a = new Rig(WithStrips(Strip("b", "boostStrip", 18.4f, 19.5f, 1.3f, dir: -1f)));
        a.Place(18.2f, top); float peakA = 0; a.Run(120, true, k => peakA = MathF.Max(peakA, k.Speed));
        Assert.True(peakA < top * 1.03f, $"peak {peakA}");
        var b = new Rig(WithStrips(Strip("b", "boostStrip", 18.4f, 19.5f, 1.3f, dir: 0f)));
        b.Place(18.2f, top); float peakB = 0; b.Run(120, true, k => peakB = MathF.Max(peakB, k.Speed));
        Assert.True(peakB > top * 1.12f);
        // airborne over the strip: nothing
        var c = new Rig(WithStrips(Strip("b", "boostStrip", 18.4f, 19.5f, 1.3f)));
        c.Place(18.0f, top);
        var s = c.G.GetKart(c.Id);
        c.G.DebugLaunch(c.Id, s.X, s.Y + 6f, s.Z, s.Vx, 0f, s.Vz);
        int stOnGround = 0, ticks = 0;
        c.Run(20, true, k => { ticks++; if (!k.Grounded && c.St != 0) stOnGround++; });
        Assert.Equal(0, stOnGround);
    }

    [Fact]
    public void A_strip_is_announced_once_with_its_kind_and_stays_deterministic()
    {
        var r = new Rig(WithStrips(Strip("b", "boostStrip", 18.4f, 19.5f, 1.3f), Strip("s", "slowStrip", 22, 23, 0.6f, lmin: -0.5f, lmax: 0.5f)));
        r.Place(18.2f, RallyCars.Dasher.RallyTop);
        int boosts = 0; var seen = new HashSet<int>();
        r.Run(200, true, _ => { foreach (var e in ((RallyFrame)r.G.Snapshot()).Ev) if (e.K == "strip" && seen.Add(e.T) && e.V == SpeedStrips.CodeBoost) boosts++; });
        Assert.Equal(1, boosts);
        (float, float) Trace()
        {
            var q = new Rig(WithStrips(Strip("b", "boostStrip", 18.4f, 19.5f, 1.3f)));
            q.Place(18.2f, 20f); float sp = q.Run(120); var k = q.G.GetKart(q.Id); return (sp, k.X + k.Z);
        }
        Assert.Equal(Trace(), Trace());
    }

    [Fact]
    public void Strip_data_survives_mirroring_and_both_tracks_carry_strips()
    {
        foreach (var id in new[] { RallyTracks.DefaultId, RallyTracks.ToylandId })
        {
            var t = RallyTracks.Get(id);
            var strips = t.Elements.Where(e => SpeedStrips.IsStripKind(e.Kind)).ToArray();
            if (id == RallyTracks.ToylandId) { Assert.Contains(strips, e => e.Kind == "boostStrip"); Assert.Contains(strips, e => e.Kind == "slowStrip"); }   // Santa gets its strips when it is re-layered
            var mir = t.Mirrored();
            Assert.Empty(RallyTrackValidator.Validate(mir));
            foreach (var (a, b) in strips.Zip(mir.Elements.Where(e => SpeedStrips.IsStripKind(e.Kind))))
            { Assert.Equal(-a.LatMax, b.LatMin); Assert.Equal(-a.LatMin, b.LatMax); Assert.Equal(a.V("dir", 1f), b.V("dir", 1f)); }
        }
    }

    // ---- validator ----

    private static IReadOnlyList<string> Errs(Func<RallyTrack, RallyTrack> edit) => RallyTrackValidator.Validate(edit(ToylandCircuitData.Load()));
    private static RallyTrack Add(RallyTrack t, params RallyElement[] e) => t with { Elements = [.. t.Elements, .. e] };

    [Fact]
    public void The_validator_rejects_bad_strips()
    {
        Assert.Contains(Errs(t => Add(t, Strip("x", "boostStrip", 30, 31, 1.9f))), e => e.Contains("mult"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "slowStrip", 30, 31, 0.2f))), e => e.Contains("mult"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "boostStrip", 30, 31, 1.3f, dir: 2f))), e => e.Contains("dir"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "boostStrip", 30, 30.1f, 1.3f))), e => e.Contains("6..120"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "boostStrip", 49.5f, 52f, 1.2f))), e => e.Contains("gap"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "boostStrip", 20.2f, 21f, 1.3f))), e => e.Contains("overlaps"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "boostStrip", 46.5f, 47.8f, 1.3f))), e => e.Contains("jump"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "slowStrip", 28, 32, 0.6f))), e => e.Contains("slow strip across the whole width"));
        Assert.Contains(Errs(t => Add(t, Strip("x", "slowStrip", 12.2f, 12.6f, 0.6f))), e => e.Contains("checkpoint"));
        Assert.Empty(Errs(t => t));
    }

    // ---- bots ----

    [Fact]
    public void Bots_finish_a_race_over_the_strips_and_the_strips_save_time()
    {
        var t = RallyTracks.Get(RallyTracks.ToylandId);
        double withS = RallyStripTests.LapTime(t, BotSkill.Expert), without = RallyStripTests.LapTime(t with { Elements = t.Elements.Where(e => !SpeedStrips.IsStripKind(e.Kind)).ToArray() }, BotSkill.Expert);
        Assert.True(withS < without - 0.2, $"with {withS:F2} without {without:F2}");
        foreach (var level in new[] { BotSkill.Easy, BotSkill.Normal, BotSkill.Hard }) RallyStripTests.LapTime(t, level, 5, 1);
    }
}
