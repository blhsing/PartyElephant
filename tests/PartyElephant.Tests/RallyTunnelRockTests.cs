using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The solid rock of the Jingle Rally tunnels (<see cref="RallyTunnelRock"/>): the bore's walls at the road edges, the headwalls, wing walls,
/// rock faces and skirts beside every mouth, the hill flanks a road reaches. A kart that slides into the rock beside a mouth bounces off it and
/// never ends up inside; the open bore and the roads stay clear of it.</summary>
public class RallyTunnelRockTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    public static IEnumerable<object[]> Tracks() => RallyTracks.Ids.SelectMany(id => new[] { new object[] { id, false }, new object[] { id, true } });

    private static bool InBlock(in RallyRock o, float x, float z, float margin)
    {
        float fx = MathF.Sin(o.Psi), fz = -MathF.Cos(o.Psi), dx = x - o.X, dz = z - o.Z;
        return MathF.Abs(dx * fx + dz * fz) < o.HalfLength - margin && MathF.Abs(-dx * fz + dz * fx) < o.HalfWidth - margin;
    }

    [Theory]
    [MemberData(nameof(Tracks))]
    public void The_rock_stands_off_every_road_the_bores_and_the_places_karts_are_put(string id, bool mirrored)
    {
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        var rock = RallyTunnelRock.Of(m);
        int tunnels = m.Pieces.Sum(p => p.Data.Sections.Count(s => s.Ceiling > 0));
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: {rock.Bores.Length} bores ({string.Join(", ", rock.Bores.Select(b => $"piece {b.Piece} {b.S0:F0}..{b.S1:F0} m"))}), {rock.Items.Length} blocks");
        if (tunnels == 0) { Assert.Empty(rock.Items); return; }
        Assert.NotEmpty(rock.Bores);
        Assert.True(rock.Items.Length >= 4 * rock.Bores.Length, "every mouth has rock on both sides");
        // no block on a road surface (the bores included: a block may touch the bore's edge, never reach into it)

        foreach (var p in m.Pieces)
            for (int i = 0; i < p.Count; i++)
            {
                if (!p.HasGroundAtU(p.U[i])) continue;
                for (float f = -1f; f <= 1.001f; f += 0.125f)
                {
                    var q = p.PositionAt(p.S[i], f * (p.Half[i] - 0.05f));
                    foreach (int n in rock.Near(q.X, q.Z))
                    {
                        var o = rock.Items[n];
                        if (q.Y < o.Y0 - RallyTunnelRock.BelowReach || q.Y > o.Top) continue;
                        Assert.False(InBlock(o, q.X, q.Z, 0.02f), $"a block on piece {p.PieceIndex} at s {p.S[i]:F1} d {f * p.Half[i]:F1} ({q.X:F1}, {q.Z:F1}): {rock.Tags[n]} block at ({o.X:F1}, {o.Z:F1}) {o.HalfLength:F1} x {o.HalfWidth:F1}");
                    }
                }
            }
        // nor near the spots karts are put (grid, respawns, item boxes)
        var spots = new List<(float X, float Y, float Z)>();
        for (int slot = 0; slot < 36; slot++) { var (s, d) = m.GridSlot(slot); var p = m.PositionAt(s, d); spots.Add((p.X, p.Y, p.Z)); }
        foreach (var p in m.Pieces)
        {
            for (int r = 0; r < p.RespawnS.Length; r++) { var q = p.PositionAt(p.RespawnS[r], p.RespawnLat[r] * p.PositionAt(p.RespawnS[r], 0).Half); spots.Add((q.X, q.Y, q.Z)); }
            foreach (var b in p.Data.ItemBoxes) { float s = p.SAtU(b.U); var q = p.PositionAt(s, b.Lateral * p.PositionAt(s, 0).Half); spots.Add((q.X, q.Y, q.Z)); }
        }
        foreach (var (x, y, z) in spots)
        {
            Assert.False(rock.Hits(x, z, 2f, y, y), $"a spot karts are put at ({x:F1}, {z:F1}) is within 2 m of the rock");
        }
    }

    /// <summary>No road runs through the rock the TV draws at a tunnel: no road's centreline or edge (or any point across it) lies in a mouth's
    /// headwall, wing wall, rock face or the hill's end, except the tunnel's own road meeting its mouth at the bore's edge; and no road cuts a
    /// hill back into its bore (<see cref="RallyTunnelRock.Conflicts"/>, a validator rule).</summary>
    [Theory]
    [MemberData(nameof(Tracks))]
    public void No_road_runs_through_a_tunnels_rock(string id, bool mirrored)
    {
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        var rock = RallyTunnelRock.Of(m);
        Assert.True(rock.Conflicts.Length == 0, string.Join("\n", rock.Conflicts));
        int checkedPoints = 0;
        foreach (var p in m.Pieces)
            for (int i = 0; i < p.Count; i++)
            {
                if (!p.HasGroundAtU(p.U[i])) continue;
                // the tunnel's own road at its mouths: its edge is the bore's edge, where the headwall starts
                if (rock.Bores.Any(b => b.Piece == p.PieceIndex && (MathF.Abs(p.S[i] - b.S0) < 12f || MathF.Abs(p.S[i] - b.S1) < 12f))) continue;
                for (float f = -1f; f <= 1.001f; f += 0.25f)
                {
                    var q = p.PositionAt(p.S[i], f * p.Half[i]);
                    checkedPoints++;
                    foreach (var o in rock.MouthBlocks)
                        if (q.Y >= o.Y0 - RallyTunnelRock.BelowReach && q.Y <= o.Top)
                            Assert.False(InBlock(o, q.X, q.Z, 0.05f), $"piece {p.PieceIndex} at s {p.S[i]:F0}, {f * p.Half[i]:+0.0;-0.0} m off its centreline, is inside a mouth's rock");
                }
            }
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: {rock.MouthBlocks.Length} mouth blocks, {checkedPoints} road points clear");
    }

    /// <summary>The rule catches a road through a mouth: Floe Hop moved back to rejoin at the mouth of the sack (u89, where it used to run through
    /// the right headwall) is reported, by the rock and by the validator.</summary>
    [Fact]
    public void A_shortcut_through_a_headwall_is_a_conflict_and_fails_validation()
    {
        var t = RallyTracks.Get(RallyTracks.DefaultId);
        int fi = Array.FindIndex(t.Routes, r => r.Id == "floe");
        var floe = t.Routes[fi];
        var pts = floe.Points.ToArray();
        int n = pts.Length - 1;
        pts[n - 1] = pts[n - 1] with { X = 323f, Z = -29f };
        pts[n] = pts[n] with { X = 324f, Z = -16f, Y = t.Points[89].Y, Bank = 0f };
        var routes = t.Routes.ToArray();
        routes[fi] = floe with { ToU = 89f, Points = pts };
        var bad = t with { Routes = routes };
        var rock = RallyTunnelRock.Of(new RallyTrackModel(bad));
        foreach (var c in rock.Conflicts) _out.WriteLine(c);
        Assert.Contains(rock.Conflicts, c => c.Contains("headwall over the road (piece 2"));
        Assert.Contains(RallyTrackValidator.Validate(bad), e => e.StartsWith("tunnel rock:"));
    }

    [Fact]
    public void A_mirrored_track_has_the_plain_tracks_rock_mirrored()
    {
        foreach (var id in RallyTracks.Ids)
        {
            var plain = RallyTunnelRock.Of(RallyTracks.Model(RallyTracks.Get(id), false));
            var mir = RallyTunnelRock.Of(RallyTracks.Model(RallyTracks.Get(id), true));
            Assert.Equal(plain.Items.Length, mir.Items.Length);
            for (int i = 0; i < plain.Items.Length; i++) { Assert.Equal(-plain.Items[i].X, mir.Items[i].X); Assert.Equal(plain.Items[i].Z, mir.Items[i].Z); Assert.Equal(-plain.Items[i].Psi, mir.Items[i].Psi); }
            Assert.Equal(plain.Bores, mir.Bores);
            Assert.Equal(plain.Items, RallyTunnelRock.Of(new RallyTrackModel(RallyTracks.Get(id))).Items);
        }
    }

    /// <summary>Every mouth of Santa's Workshop Run, both sides: a kart driven, steered and slid into the rock beside the opening (from the verge, at
    /// the jamb, sideways) bounces off it. It never ends up in the rock beside the bore, and its footprint never sinks into a block.</summary>
    [Theory]
    [InlineData("dasher", "straight", 22f)]
    [InlineData("snowplow", "angled", 20f)]
    [InlineData("cometsled", "slide", 18f)]
    [InlineData("bigstocking", "slide", 24f)]
    [InlineData("windup", "jamb", 16f)]
    public void A_kart_sliding_into_the_rock_beside_a_tunnel_mouth_bounces_off_it(string car, string how, float speed)
    {
        var track = RallyTracks.Get(RallyTracks.DefaultId);
        int carIx = Array.IndexOf(RallyCars.All.Select(c => c.Id).ToArray(), car);
        var shape = KartShapes.For(carIx);
        var touch = shape with { HalfLength = shape.HalfLength + 0.03f, HalfWidth = shape.HalfWidth + 0.03f };      // touching (after the push-out)
        var probe = new JingleRally { Options = new RallyOptions { Track = track, Santa = false, NoObstacles = true } };
        probe.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
        var rock = probe.Rock;
        Assert.NotEmpty(rock.Bores);
        int runs = 0, hits = 0;
        foreach (var bore in rock.Bores)
        {
            var m = probe.Pieces[bore.Piece];
            foreach (bool entry in new[] { true, false })
                foreach (int sd in new[] { -1, 1 })
                {
                    float sM = entry ? bore.S0 : bore.S1, dir = entry ? 1f : -1f;       // dir: the way into the tunnel along s
                    float half = m.PositionAt(sM, 0).Half;
                    // the start: on the approach, beside the bore
                    float s0, d0, hOff = entry ? 0f : MathF.PI, slideLat = 0f, hold = float.NaN;      // hold: steer to keep this far beyond the local road edge
                    switch (how)
                    {
                        case "straight": s0 = sM - dir * 14f; d0 = sd * (half + 2.6f); hold = 2.6f; break;
                        case "angled": s0 = sM - dir * 18f; d0 = sd * (half - 2f); hOff += dir * sd * 0.32f; break;
                        case "jamb": s0 = sM - dir * 12f; d0 = sd * (half - 0.4f); hold = -0.4f; break;
                        default: s0 = sM - dir * 7f; d0 = sd * (half - 2.5f); slideLat = 0.85f; break;       // nose along the road, sliding out sideways
                    }
                    var g = new JingleRally { Options = new RallyOptions { Track = track, Santa = false, NoObstacles = true, Cars = new Dictionary<int, string> { [100] = car } } };
                    g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
                    g.DebugGhost(100, 0);
                    if (bore.Piece == 0) g.DebugPlace(100, m.RelToStart(s0), d0, speed, hOff);
                    else g.DebugPlaceOnRoute(100, m.RouteId, s0, d0, speed, hOff);
                    if (slideLat > 0f)
                    {
                        var pl = m.PositionAt(s0, d0);
                        float tx = pl.Tx * dir, tz = pl.Tz * dir, rx = -pl.Tz * sd, rz = pl.Tx * sd;     // into the tunnel, and outward on side sd
                        float a = speed * MathF.Sqrt(1f - slideLat * slideLat), b = speed * slideLat;
                        g.DebugVelocity(100, tx * a + rx * b, tz * a + rz * b);
                    }
                    runs++;
                    float worstDepth = 0f, worstIn = 0f; bool hit = false; int seq = 0;
                    for (int t = 0; t < 110; t++)
                    {
                        float steer = 0f;
                        if (!float.IsNaN(hold))
                        {
                            var k0 = g.GetKart(100);
                            var tp0 = m.Project(k0.X, k0.Z, -1, k0.Y);
                            float sa = tp0.S + dir * 8f;
                            var aim = m.PositionAt(sa, sd * (m.PositionAt(sa, 0).Half + hold));
                            float fx = MathF.Sin(k0.Heading), fz = -MathF.Cos(k0.Heading), ax = aim.X - k0.X, az = aim.Z - k0.Z;
                            steer = Math.Clamp(MathF.Atan2(fx * az - fz * ax, fx * ax + fz * az) * 1.5f, -1f, 1f);
                        }
                        g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, Buttons.A, steer, 0, 0, ++seq) });
                        var k = g.GetKart(100);
                        if (k.State != "drive" && k.State != "drift" && k.State != "air") break;
                        var kb = KartContact.Body.Kart(shape, 1f, k.X, k.Z, k.Heading, 0, 0, 0);
                        var kt = KartContact.Body.Kart(touch, 1f, k.X, k.Z, k.Heading, 0, 0, 0);
                        foreach (int n in rock.Near(k.X, k.Z))
                        {
                            var o = rock.Items[n];
                            if (k.Y < o.Y0 - RallyTunnelRock.BelowReach || k.Y > o.Top) continue;
                            if (KartContact.Manifold(kb, RallyTunnelRock.Body(o), out _, out _, out float depth, out _, out _)) worstDepth = MathF.Max(worstDepth, depth);
                            if (KartContact.Manifold(kt, RallyTunnelRock.Body(o), out _, out _, out _, out _, out _)) hit = true;
                        }
                        // in the rock beside the bore: past the mouth on the tunnel's piece, beyond the road edge (a kart that took the shortcut
                        // leaving through the side of the mouth is on that road, not in the rock)
                        var tp = m.Project(k.X, k.Z, -1, k.Y);
                        bool byOtherRoad = probe.Pieces.Any(p => p != m && p.Project(k.X, k.Z, -1, k.Y) is var q && q.Dist < q.Half + 3f);
                        if (k.Grounded && !byOtherRoad && k.Route == m.RouteId && tp.S > bore.S0 + 0.3f && tp.S < bore.S1 - 0.3f && MathF.Abs(tp.D) < tp.Half + 30f) worstIn = MathF.Max(worstIn, MathF.Abs(tp.D) - tp.Half);
                    }
                    var e = g.GetKart(100);
                    if (hit) hits++;
                    _out.WriteLine($"piece {bore.Piece} {(entry ? "entry" : "exit")} {(sd < 0 ? "left" : "right")} (half {half:F1}): {car} {how} at {speed} m/s: " +
                                   $"touched the rock {hit}, worst overlap {worstDepth * 100:F1} cm, furthest beyond the bore's edge inside {worstIn:F2} m; ends at {e.Speed:F1} m/s {e.State}");
                    Assert.True(worstDepth < 0.03f, $"inside a block by {worstDepth:F3} m");
                    Assert.True(worstIn < 0.05f, $"{worstIn:F2} m into the rock beside the bore");
                }
        }
        // a kart held just inside the road edge meets the jamb only where the mouth is narrower than the approach (or the road bends into it)
        Assert.True(hits >= (how == "jamb" ? runs / 3 : runs / 2), $"the karts meet the rock ({hits} of {runs})");
    }

    /// <summary>Through the open bore at full speed, on the centre line and near each edge, every tunnel of Santa's Workshop Run: no crash, no
    /// contact with the mouths' rock (the footprint matches the opening, it does not snag the karts there).</summary>
    [Fact]
    public void A_kart_driven_through_the_bore_near_the_edge_does_not_snag_on_the_mouths()
    {
        var track = RallyTracks.Get(RallyTracks.DefaultId);
        var probe = new JingleRally { Options = new RallyOptions { Track = track, Santa = false } };
        probe.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
        var shape = KartShapes.For(0);
        foreach (var bore in probe.Rock.Bores)
        {
            var m = probe.Pieces[bore.Piece];
            foreach (float f in new[] { 0f, -1f, 1f })
            {
                float s0 = bore.S0 - 25f, half = m.PositionAt(bore.S0, 0).Half;
                float d = f * (half - shape.HalfWidth - 1f);
                var g = new JingleRally { Options = new RallyOptions { Track = track, Santa = false, NoObstacles = true, Cars = new Dictionary<int, string> { [100] = "dasher" } } };
                g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
                g.DebugGhost(100, 0);
                if (bore.Piece == 0) g.DebugPlace(100, m.RelToStart(s0), d, 22f);
                else g.DebugPlaceOnRoute(100, m.RouteId, s0, d, 22f);
                int seq = 0; bool touched = false;
                int ticks = (int)((bore.S1 - s0 + 10f) / 22f * 60f);
                for (int t = 0; t < ticks; t++)
                {
                    var k0 = g.GetKart(100);
                    var tp = m.Project(k0.X, k0.Z, -1, k0.Y);
                    float hl = m.PositionAt(tp.S + 10f, 0).Half; var aim = m.PositionAt(tp.S + 10f, f * (hl - shape.HalfWidth - 1f));
                    float fx = MathF.Sin(k0.Heading), fz = -MathF.Cos(k0.Heading), ax = aim.X - k0.X, az = aim.Z - k0.Z;
                    float err = MathF.Atan2(fx * az - fz * ax, fx * ax + fz * az);
                    g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, k0.Speed > (half < 6f ? 13f : 30f) ? Buttons.B : Buttons.A, Math.Clamp(err * 2f, -1f, 1f), 0, 0, ++seq) });
                    var k = g.GetKart(100);
                    var kb = KartContact.Body.Kart(shape, 1f, k.X, k.Z, k.Heading, 0, 0, 0);
                    foreach (int n in probe.Rock.Near(k.X, k.Z))
                    {
                        var o = probe.Rock.Items[n];
                        if (k.Y >= o.Y0 - RallyTunnelRock.BelowReach && k.Y <= o.Top && KartContact.Manifold(kb, RallyTunnelRock.Body(o), out _, out _, out _, out _, out _)) touched = true;
                    }
                    Assert.False(((RallyFrame)g.Snapshot()).Ev.Any(ev => ev.K == "crash" && ev.P == 100), $"crashed in the bore of piece {bore.Piece} at d {d:F1}: kart at ({k.X:F1}, {k.Z:F1}) s {m.Project(k.X, k.Z, -1, k.Y).S:F1} d {m.Project(k.X, k.Z, -1, k.Y).D:F1} route {k.Route} tick {t}");
                }
                _out.WriteLine($"piece {bore.Piece} bore {bore.S0:F0}..{bore.S1:F0} at d {d:+0.0;-0.0}: touched the mouths' rock {touched}, out at {g.GetKart(100).Speed:F1} m/s");
                Assert.False(touched, $"snagged on the rock of piece {bore.Piece} at d {d:F1}");
            }
        }
    }
}
