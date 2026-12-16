using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// The land beyond the verge (<see cref="RallyLand"/>): the user, from real play, "going off the track is like falling off the cliff when there's
/// clearly land - the kart should continue to drive on the land and get reset to the track if it's out of bound". A kart that runs wide drives on
/// past the verge limit where the scenery shows open snow, and past the land it is picked up and put back on the road at once (no fall through the
/// snow). The TV's terrain and the drawn verge strip agree with that ground on every track (both directions).
/// </summary>
public class RallyLandTests
{
    private readonly ITestOutputHelper _out;
    public RallyLandTests(ITestOutputHelper o) => _out = o;

    public static TheoryData<string, bool> Tracks() => new()
    {
        { RallyTracks.DefaultId, false }, { RallyTracks.DefaultId, true }, { RallyTracks.ToylandId, false }, { RallyTracks.ToylandId, true },
    };

    private static RallyTrackModel ModelOf(string id, bool mirrored) => RallyTracks.Model(RallyTracks.Get(id), mirrored);

    [Theory, MemberData(nameof(Tracks))]
    public void Every_track_has_land_beside_its_verges_and_stays_valid(string id, bool mirrored)
    {
        var m = ModelOf(id, mirrored);
        int sides = 0, withLand = 0, full = 0;
        for (int k = 0; k < m.Count; k++)
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var sec = m.Data.Sections[m.SectionAt(k)];
                if ((sgn < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge) continue;
                sides++;
                float l = m.LandAt(k, sgn);
                Assert.InRange(l, 0f, RallyLand.Width);
                if (l > 0) withLand++;
                if (l >= RallyLand.Width - 0.01f) full++;
            }
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: land on {withLand} of {sides} verge sides ({100f * withLand / sides:F0} %), the full {RallyLand.Width} m on {full}");
        Assert.True(withLand > sides / 4, "land along much of the verge");
        foreach (var p in m.Routes) for (int k = 0; k < p.Count; k++) Assert.Equal(0f, p.LandAt(k, -1) + p.LandAt(k, 1));
        Assert.Empty(RallyTrackValidator.Validate(m.Data));      // the corner-cut rule sees the land (HasGround) and still holds
    }

    [Fact]
    public void The_mirrored_track_has_the_plain_land_with_the_sides_swapped()
    {
        var a = ModelOf(RallyTracks.DefaultId, false); var b = ModelOf(RallyTracks.DefaultId, true);
        Assert.Equal(a.Count, b.Count);
        for (int k = 0; k < a.Count; k++) { Assert.Equal(a.LandAt(k, -1), b.LandAt(k, 1)); Assert.Equal(a.LandAt(k, 1), b.LandAt(k, -1)); }
    }

    /// <summary>The sample (and side) of the main loop with the most land on a long run of it, away from the start.</summary>
    private static (int K, int Sgn) WidestLand(RallyTrackModel m)
    {
        int best = -1, bs = 1; float bl = 0;
        for (int k = 0; k < m.Count; k++)
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                float run = float.MaxValue;
                for (int j = -12; j <= 12; j++) run = MathF.Min(run, m.LandAt((k + j + m.Count) % m.Count, sgn));
                if (run > bl + 0.01f) { bl = run; best = k; bs = sgn; }
            }
        return (best, bs);
    }

    private sealed class Rig
    {
        public readonly JingleRally G;
        public readonly MinigamePlayer P;
        public readonly List<FrameEvent> Events = new();
        private readonly HashSet<(int, string, int)> _seen = new();
        private int _seq;
        public Rig(string id, bool mirrored = false)
        {
            G = new JingleRally { Options = new RallyOptions { TrackId = id, Mirrored = mirrored, NoObstacles = true, NoLooseProps = true, Santa = false, Items = false } };
            var players = MinigameSimTests.MakePlayers(1);
            P = players[0];
            G.Start(players, 4, true);
            G.DebugGhost(P.PlayerId, 0);
        }
        public RallyKartInfo K => G.GetKart(P.PlayerId);
        public void Hand(int ticks, float steer, Action? each = null)
        {
            for (int t = 0; t < ticks; t++)
            {
                G.Tick(new Dictionary<int, PlayerInput> { [P.PlayerId] = new PlayerInput(steer, 0, Buttons.A, 0, 0, 0, ++_seq) });
                foreach (var e in ((RallyFrame)G.Snapshot()).Ev) if (_seen.Add((e.T, e.K, e.P))) Events.Add(e);
                each?.Invoke();
            }
        }
    }

    [Theory]
    [InlineData(RallyTracks.DefaultId, false)]
    [InlineData(RallyTracks.ToylandId, false)]
    [InlineData(RallyTracks.ToylandId, true)]
    public void A_kart_that_runs_wide_drives_on_over_the_land_and_is_put_back_on_the_road_past_it_without_a_fall(string id, bool mirrored)
    {
        var rig = new Rig(id, mirrored);
        var m = rig.G.Model;
        var (k, sgn) = WidestLand(m);
        Assert.True(k >= 0);
        float verge = m.VergeLimit(m.SectionAt(k), m.Half[k]), ground = m.GroundLimitAt(k, sgn);
        Assert.True(ground > verge + 4f, $"land at sample {k}: verge {verge:F1} ground {ground:F1}");
        // start on the verge 30 m before that sample, heading off at a shallow angle toward the land
        float rel = m.RelToStart(m.S[k]) - 30f;
        rig.G.DebugPlace(rig.P.PlayerId, rel, sgn * (verge - 3f), 16f, sgn * 0.35f);
        float maxD = 0f; bool airborne = false; string? state = null; int fallTick = -1, tick = 0;
        rig.Hand(60 * 6, 0f, () =>
        {
            tick++;
            var kk = rig.K;
            if (kk.State == "air") airborne = true;
            if (kk.State is "drive" or "drift")
            {
                maxD = MathF.Max(maxD, sgn * kk.D);
                if (sgn * kk.D > verge + 0.5f) Assert.Equal(RallySurface.Verge, kk.Surface);      // the land drives like the verge
            }
            if (fallTick < 0 && kk.State is "falling" or "carried") { fallTick = tick; state = kk.State; }
        });
        _out.WriteLine($"{id}: sample {k} side {sgn}: verge {verge:F1} m, ground {ground:F1} m; drove out to {maxD:F1} m, then {state} at tick {fallTick}");
        Assert.False(airborne, "the kart left the ground on flat land");
        Assert.True(maxD > verge + 3f, "it drove on past the verge limit onto the land");
        Assert.True(maxD < ground + 1f);
        Assert.Equal("carried", state);                      // picked up at once, never "falling"
        var fell = Assert.Single(rig.Events, e => e.K == "fell");
        Assert.Equal(1f, fell.V);                            // out of bounds
        Assert.Contains(rig.Events, e => e.K == "respawn");
        Assert.True(MathF.Abs(rig.K.D) < m.Half[0] + 4f && rig.K.Grounded, "back on the road");
    }

    [Fact]
    public void Where_there_is_no_land_the_verge_end_is_out_of_bounds_too_not_a_fall()
    {
        var rig = new Rig(RallyTracks.ToylandId);
        var m = rig.G.Model;
        int k = -1, sgn = 1;
        for (int i = 0; i < m.Count && k < 0; i++)
            for (int s = -1; s <= 1 && k < 0; s += 2)
            {
                var sec = m.Data.Sections[m.SectionAt(i)];
                if ((s < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge || !m.HasGroundAtU(m.U[i])) continue;
                bool none = true;
                for (int j = -20; j <= 20; j++) none &= m.LandAt((i + j + m.Count) % m.Count, s) == 0f && m.HasGroundAtU(m.U[(i + j + m.Count) % m.Count]);
                if (none && MathF.Abs(m.CurvatureAt(i)) < 0.004f) { k = i; sgn = s; }
            }
        Assert.True(k >= 0, "a stretch without land");
        float verge = m.VergeLimit(m.SectionAt(k), m.Half[k]);
        rig.G.DebugPlace(rig.P.PlayerId, m.RelToStart(m.S[k]) - 20f, sgn * (verge - 3f), 14f, sgn * 0.3f);
        string? state = null;
        rig.Hand(60 * 5, 0f, () => { if (state is null && rig.K.State is "falling" or "carried") state = rig.K.State; });
        Assert.Equal("carried", state);
        Assert.Equal(1f, rig.Events.First(e => e.K == "fell").V);
    }

    [Theory, MemberData(nameof(Tracks))]
    public void The_drawn_terrain_never_rises_above_the_land_and_the_far_land_is_out_of_bounds(string id, bool mirrored)
    {
        // what is drawn is what is driven on: the verge strip is drawn out to GroundLimitAt at the sim's ground height, so the terrain mesh must stay
        // under it all the way out (no snow through the strip), and just past the strip's cornice the sim's ground ends (the kart is put back)
        var m = ModelOf(id, mirrored);
        var t = RallyTracks.Get(id);
        int seed = 17; foreach (char c in m.Data.Id) seed = unchecked(seed * 31 + c);
        var field = new RallyTerrainField(m, seed & 0x7FFFFFFF);
        int checkedN = 0; float worst = 0f; string where = "";
        for (int k = 0; k < m.Count; k += 3)
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                float land = m.LandAt(k, sgn);
                if (land <= 0f || m.SectionAt((k + m.Count - 1) % m.Count) != m.SectionAt(k) || m.SectionAt((k + 1) % m.Count) != m.SectionAt(k)) continue;      // a section boundary: the verge limit steps there
                float verge = m.VergeLimit(m.SectionAt(k), m.Half[k]), lim = m.GroundLimitAt(k, sgn);
                for (float d = verge; d <= lim - 0.5f; d += 1.5f)
                {
                    var q = m.PositionAt(m.S[k], sgn * d);
                    var tp = m.Project(q.X, q.Z, k);
                    Assert.True(m.HasGround(tp), $"no sim ground on the land at sample {k} d {d:F1}");
                    float g = field.GridHeight(q.X, q.Z);
                    if (float.IsNaN(g)) continue;
                    checkedN++;
                    float over = g - (q.Y - 0.05f);
                    if (over > worst) { worst = over; where = $"sample {k} side {sgn} d {d:F1}"; }
                }
                var past = m.PositionAt(m.S[k], sgn * (lim + 1.2f));
                Assert.True(m.OutOfBounds(m.Project(past.X, past.Z, k)), $"past the land at sample {k} is not out of bounds");
            }
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: {checkedN} land points, terrain at most {worst:F2} m above the strip ({where})");
        Assert.True(checkedN > 200);
        Assert.True(worst <= 0f, $"terrain {worst:F2} m above the drawn land at {where}");
    }
}
