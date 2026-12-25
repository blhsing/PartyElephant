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

    /// <summary>
    /// The audit of every metre of road side: how much ground a kart has beside the road, and what ends it. The user: "driving on the side of the
    /// track sometimes still falls off the surface". Before: Santa's Workshop Run had 2,830 m of main-loop side with under 8 m and 783 m on the
    /// shortcuts, all ending in a pick-up; the Toyland Circuit 356 m.
    /// </summary>
    [Theory, MemberData(nameof(Tracks))]
    public void The_road_has_room_beside_it_and_short_ground_ends_at_a_bank_never_in_a_pickup(string id, bool mirrored)
    {
        var m = ModelOf(id, mirrored);
        float under8 = 0, routeUnder8 = 0, atLeast15 = 0, total = 0;
        foreach (var p in m.Pieces)
            for (int sgn = -1; sgn <= 1; sgn += 2)
                for (int k = 0; k < p.Count; k++)
                {
                    var sec = p.Data.Sections[p.SectionAt(k)];
                    if ((sgn < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge || !p.HasGroundAtU(p.U[k]) || sec.Ceiling > 0) continue;
                    float ds = p.Length / p.Count, room = p.GroundLimitAt(k, sgn) - p.Half[k];
                    if (p.BankAt(k, sgn)) room -= RallyLand.BankInset;
                    if (!p.IsOpen) { total += ds; if (room >= 14.9f) atLeast15 += ds; }
                    if (room < 8f) { if (p.IsOpen) routeUnder8 += ds; else under8 += ds; }
                    if (p.BankAt(k, sgn) || room >= 14.9f) continue;
                    // no bank and not far out: another piece's ground must take over at the edge
                    var q = p.PositionAt(p.S[k], sgn * (p.GroundLimitAt(k, sgn) + 0.3f));
                    Assert.True(m.Pieces.Any(o => o != p && o.Project(q.X, q.Z, -1, q.Y) is var tp && o.HasGround(tp) && MathF.Abs(o.GroundHeight(tp) - q.Y) < 0.8f),
                        $"{id} {p.RouteId} s {p.S[k]:F0} side {sgn}: the ground ends {room:F1} m beside the road with neither a bank nor another road's ground");
                }
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: main loop {total:F0} m of side, {100 * atLeast15 / total:F0} % with 15 m or more, {under8:F0} m under 8 m; shortcuts {routeUnder8:F0} m under 8 m");
        Assert.True(under8 < (id == RallyTracks.DefaultId ? 850f : 40f), $"{under8:F0} m of side with under 8 m");
        Assert.True(atLeast15 / total > (id == RallyTracks.DefaultId ? 0.65f : 0.85f));
    }

    [Theory, MemberData(nameof(Tracks))]
    public void No_snow_bank_stands_on_or_across_a_road(string id, bool mirrored)
    {
        var m = ModelOf(id, mirrored);
        foreach (var p in m.Pieces)
            for (int sgn = -1; sgn <= 1; sgn += 2)
                for (int k = 0; k < p.Count; k++)
                {
                    if (!p.BankDrawnAt(k, sgn)) continue;
                    const float back = RallyLand.BankInset;       // its face
                    {
                        var q = p.PositionAt(p.S[k], sgn * (p.GroundLimitAt(k, sgn) - back));
                        foreach (var o in m.Pieces)
                        {
                            var tp = o.Project(q.X, q.Z, -1, q.Y);
                            if (o == p || tp.Dist > MathF.Abs(tp.D) + 0.5f || MathF.Abs(tp.D) > tp.Half - 0.3f) continue;
                            Assert.False(o.GroundHeight(tp) - q.Y is > -1.3f and < 0.65f, $"the bank of '{p.RouteId}' s {p.S[k]:F0} side {sgn} stands on the road of '{o.RouteId}' s {tp.S:F0} d {tp.D:F1}");
                        }
                    }
                }
    }

    /// <summary>Drives off both sides of every road (every 20 m, two speeds, three angles) and looks where each kart is picked up.</summary>
    [Theory, MemberData(nameof(Tracks))]
    public void Driving_off_anywhere_a_kart_is_only_picked_up_far_from_every_road(string id, bool mirrored)
    {
        var m = ModelOf(id, mirrored);
        var players = MinigameSimTests.MakePlayers(1);
        int pid = players[0].PlayerId, runs = 0, pickups = 0, falls = 0;
        float least = float.MaxValue; string where = "";
        foreach (var p in m.Pieces)
            for (float s = 5f; s < p.Length - 5f; s += 20f)
            {
                var pl = p.PositionAt(s, 0);
                if (!pl.HasGround) continue;
                foreach (int sgn in new[] { -1, 1 })
                    foreach (float v in new[] { 9f, 25f })
                        foreach (float ang in new[] { 0.25f, 0.6f, 1.1f })
                        {
                            runs++;
                            var g = new JingleRally { Options = new RallyOptions { TrackId = id, Mirrored = mirrored, NoObstacles = true, NoLooseProps = true, Santa = false, Items = false, NoTalents = true } };
                            g.Start(players, 4, true);
                            g.DebugGhost(pid, 0);
                            if (p == m) g.DebugPlace(pid, m.RelToStart(s), sgn * (pl.Half - 1f), v, sgn * ang);
                            else g.DebugPlaceOnRoute(pid, p.RouteId, s, sgn * (pl.Half - 1f), v, sgn * ang);
                            var last = g.GetKart(pid);
                            for (int t = 0; t < 60 * 6; t++)
                            {
                                g.Tick(new Dictionary<int, PlayerInput> { [pid] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, t + 1) });
                                var k = g.GetKart(pid);
                                if (k.State == "falling") { falls++; break; }
                                if (k.State == "carried")
                                {
                                    pickups++;
                                    float room = float.MaxValue;
                                    foreach (var q in m.Pieces) { var tp = q.Project(last.X, last.Z, -1, last.Y); if (MathF.Abs(q.GroundHeight(tp) - last.Y) < 4f) room = MathF.Min(room, tp.Dist - tp.Half); }
                                    if (room < least) { least = room; where = $"{(p.RouteId == "" ? "main" : p.RouteId)} s {s:F0} side {sgn} speed {v} angle {ang}"; }
                                    break;
                                }
                                last = k;
                            }
                        }
            }
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: {runs} drives off the road, {pickups} picked up (the nearest {least:F1} m from a road edge: {where}), {falls} into a real drop");
        Assert.True(least > 9.5f, $"picked up {least:F1} m beside the road: {where}");
    }

    [Fact]
    public void A_kart_slides_along_the_snow_bank_and_a_frozen_shore_is_ice()
    {
        var rig = new Rig(RallyTracks.DefaultId);
        var m = rig.G.Model;
        int k = Enumerable.Range(0, m.Count - 30).First(i => m.HasGroundAtU(m.U[i]) && Enumerable.Range(0, 25).All(j => m.BankAt(i + j, 1)));
        rig.G.DebugPlace(rig.P.PlayerId, m.RelToStart(m.S[k]), m.GroundLimitAt(k, 1) - 4f, 12f, 0.3f);
        for (int t = 0; t < 120; t++)
        {
            rig.Hand(1, 0f);
            Assert.True(rig.K.State is "drive" or "air", rig.K.State);
            var tp = m.Project(rig.K.X, rig.K.Z, -1, rig.K.Y);
            if (m.BankAt(tp.Seg, 1)) Assert.True(tp.D < m.GroundLimit(tp, true) - RallyLand.BankInset + 0.1f, "through the bank");
        }
        int ice = Enumerable.Range(0, m.Count).First(i => m.IceAt(i, -1) && m.LandAt(i, -1) > 6f);
        var q = m.PositionAt(m.S[ice], -(m.VergeLimit(m.SectionAt(ice), m.Half[ice]) + 3f));
        Assert.Equal(RallySurface.Ice, m.SurfaceAt(m.Project(q.X, q.Z, ice)));
    }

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
                Assert.InRange(l, -RallyVerge.MaxMaxDistance, RallyLand.Width);
                if (l > 0) withLand++;
                if (l >= RallyLand.Width - 0.01f) full++;
            }
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: land on {withLand} of {sides} verge sides ({100f * withLand / sides:F0} %), the full {RallyLand.Width} m on {full}");
        Assert.True(withLand > sides / 4, "land along much of the verge");
        Assert.Empty(RallyTrackValidator.Validate(m.Data));      // the corner-cut rule sees the land (HasGround) and still holds
    }

    [Fact]
    public void The_mirrored_track_has_the_plain_land_with_the_sides_swapped()
    {
        var a = ModelOf(RallyTracks.DefaultId, false); var b = ModelOf(RallyTracks.DefaultId, true);
        Assert.Equal(a.Count, b.Count);
        for (int k = 0; k < a.Count; k++) { Assert.Equal(a.LandAt(k, -1), b.LandAt(k, 1)); Assert.Equal(a.LandAt(k, 1), b.LandAt(k, -1)); Assert.Equal(a.BankAt(k, 1), b.BankAt(k, -1)); Assert.Equal(a.IceAt(k, 1), b.IceAt(k, -1)); }
    }

    /// <summary>The sample (and side) of the main loop with the most land on a long run of it, away from the start.</summary>
    private static (int K, int Sgn) WidestLand(RallyTrackModel m)
    {
        int best = -1, bs = 1; float bl = 0;
        for (int k = 0; k < m.Count; k++)
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                float run = float.MaxValue;
                for (int j = -18; j <= 30; j++)
                {
                    int q = (k + j + m.Count) % m.Count;
                    run = MathF.Min(run, m.BankAt(q, sgn) || m.IceAt(q, sgn) || !m.HasGroundAtU(m.U[q]) ? 0f : m.LandAt(q, sgn));      // open snow
                }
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
        rig.G.DebugPlace(rig.P.PlayerId, rel, sgn * (verge - 3f), 16f, sgn * 0.55f);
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
                if (land <= 0f || m.BankAt(k, sgn) || Enumerable.Range(-3, 7).Any(j => !m.HasGroundAtU(m.U[(k + j + m.Count) % m.Count])) || m.SectionAt((k + m.Count - 1) % m.Count) != m.SectionAt(k) || m.SectionAt((k + 1) % m.Count) != m.SectionAt(k)) continue;      // a section boundary: the verge limit steps there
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
