using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The solid roadside props of Jingle Rally (<see cref="RallyObstacles"/>): placed in Core, hit like walls, clear of the roads, the racing
/// line, respawns, item boxes and the grid, and the same list (mirrored) on a mirrored track.</summary>
public class RallyObstacleTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    public static IEnumerable<object[]> Tracks() => RallyTracks.Ids.SelectMany(id => new[] { new object[] { id, false }, new object[] { id, true } });

    [Theory]
    [MemberData(nameof(Tracks))]
    public void Every_prop_stands_on_the_verge_clear_of_roads_respawns_boxes_the_grid_and_the_racing_line(string id, bool mirrored)
    {
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        var obs = RallyObstacles.Of(m).Items;
        Assert.True(obs.Count(o => o.Kind == RallyObstacleKind.Fir || o.Kind == RallyObstacleKind.SmallFir || o.Kind == RallyObstacleKind.CandyCane) > 20, "trees on the verges");
        float minEdge = 99f, minLine = 99f, minSpot = 99f, minTrail = 99f;
        foreach (var o in obs)
        {
            if (o.Kind is RallyObstacleKind.LandmarkTrunk or RallyObstacleKind.ElementPost or RallyObstacleKind.CritterFixture) continue;      // a landmark's trunk, an arm's hub post, a critter's fixed part: placed by those
            if (o.Kind is RallyObstacleKind.TrailFence or RallyObstacleKind.TrailMarker) continue;        // a trail's own fence and marker poles line its edge (RallyTrailProps; RallyLoosePropTests)
            Assert.InRange(o.R, 0.25f, o.Kind is RallyObstacleKind.Snowman or RallyObstacleKind.GiftPile ? 4f : 1.4f);      // the giant snowmen of the Toyland land are 10 m tall
            Assert.True(o.Top > o.Y + 0.3f, $"{o.Kind} collider {o.Top - o.Y:F2} m tall");
            if (o.Kind is RallyObstacleKind.Fir or RallyObstacleKind.SmallFir or RallyObstacleKind.CandyCane) Assert.InRange(o.R, 0.3f, 0.6f);
            Assert.True(RallyObstacles.OnAnyDrivable(m, o.X, o.Y, o.Z, 0f), $"{o.Kind} at ({o.X:F1}, {o.Z:F1}) is not on drivable ground");
            foreach (var p in m.Pieces)
            {
                var tp = p.Project(o.X, o.Z, -1, o.Y);
                if (tp.Dist > MathF.Abs(tp.D) + 0.5f || MathF.Abs(p.GroundHeight(tp) - o.Y) > 2.5f) continue;
                minEdge = MathF.Min(minEdge, MathF.Abs(tp.D) - tp.Half - o.R);
                if (p.SectionOf(tp).Trail != "") minTrail = MathF.Min(minTrail, MathF.Abs(tp.D) - tp.Half - o.R);
                var lp = p.LinePoint(tp.S);
                minLine = MathF.Min(minLine, MathF.Sqrt((lp.X - o.X) * (lp.X - o.X) + (lp.Z - o.Z) * (lp.Z - o.Z)) - o.R);
            }
        }
        // the places karts are put: the grid, every respawn point and every item box of every road
        var spots = new List<(float X, float Z)>();
        for (int slot = 0; slot < 36; slot++) { var (s, d) = m.GridSlot(slot); var p = m.PositionAt(s, d); spots.Add((p.X, p.Z)); }
        foreach (var p in m.Pieces)
        {
            for (int r = 0; r < p.RespawnS.Length; r++) { var q = p.PositionAt(p.RespawnS[r], p.RespawnLat[r] * p.PositionAt(p.RespawnS[r], 0).Half); spots.Add((q.X, q.Z)); }
            foreach (var b in p.Data.ItemBoxes) { float s = p.SAtU(b.U); var q = p.PositionAt(s, b.Lateral * p.PositionAt(s, 0).Half); spots.Add((q.X, q.Z)); }
        }
        foreach (var (x, z) in spots)
            foreach (var o in obs.Where(o => o.Kind is not (RallyObstacleKind.TrailFence or RallyObstacleKind.TrailMarker))) minSpot = MathF.Min(minSpot, MathF.Sqrt((x - o.X) * (x - o.X) + (z - o.Z) * (z - o.Z)) - o.R);
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: {obs.Length} props ({string.Join(", ", obs.GroupBy(o => o.Kind).Select(g => $"{g.Key} {g.Count()}"))}); " +
                       $"closest to a road edge {minEdge:F2} m, to the racing line {minLine:F2} m, to a grid slot, respawn or item box {minSpot:F2} m, to a trail's edge {minTrail:F2} m");
        Assert.True(minEdge >= 1.5f, "beside the road, never on it");
        Assert.True(minTrail >= 3f, "no trunk on a trail or among its edge props");
        Assert.True(minLine >= 4f, "the racing line stays clear");
        Assert.True(minSpot >= 3f, "spawns and boxes stay clear");
    }

    [Fact]
    public void A_mirrored_track_has_the_plain_tracks_props_mirrored_and_the_list_is_the_same_every_game()
    {
        foreach (var id in RallyTracks.Ids)
        {
            var plain = RallyObstacles.Of(RallyTracks.Model(RallyTracks.Get(id), false)).Items;
            var mir = RallyObstacles.Of(RallyTracks.Model(RallyTracks.Get(id), true)).Items;
            Assert.Equal(plain.Length, mir.Length);
            for (int i = 0; i < plain.Length; i++) { Assert.Equal(-plain[i].X, mir[i].X); Assert.Equal(plain[i].Z, mir[i].Z); Assert.Equal(plain[i].R, mir[i].R); }
            // a fresh bake of the same track gives the same list
            var again = RallyObstacles.Of(new RallyTrackModel(RallyTracks.Get(id))).Items;
            Assert.Equal(plain, again);
            var g = new JingleRally { Options = new RallyOptions { TrackId = id } };
            g.Start(MinigameSimTests.MakePlayers(2), 3, false);
            Assert.Equal(plain, g.Obstacles.Items);
        }
    }

    /// <summary>A kart driven at a trunk, head on and glancing, at several speeds: it is stopped or deflected and its footprint never ends up inside
    /// the trunk (more than a contact's slop); a hard hit is a crash (event and hit haptic), a soft one a bump.</summary>
    [Theory]
    [InlineData("dasher", 0f, 24f)]
    [InlineData("dasher", 0f, 9f)]
    [InlineData("snowplow", 0.7f, 20f)]
    [InlineData("cometsled", -0.6f, 28f)]
    [InlineData("bigstocking", 0.3f, 14f)]
    public void A_kart_driven_into_a_trunk_is_stopped_or_deflected_and_never_ends_up_inside_it(string car, float offset, float speed)
    {
        var track = RallyTracks.Get(RallyTracks.DefaultId);
        var g = new JingleRally { Options = new RallyOptions { Track = track, Santa = false, Cars = new Dictionary<int, string> { [100] = car } } };
        g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
        g.DebugGhost(100, 0);
        var m = g.Model;
        // a fir or a lamp post beside a straight stretch, reached from the middle of the road 16 m back with nothing else in the way
        (RallyObstacle o, float sx, float sz, float tangent) pick = default;
        foreach (var x in g.Obstacles.Items.Where(x => x.Piece == 0 && x.Kind is RallyObstacleKind.Fir or RallyObstacleKind.SmallFir or RallyObstacleKind.LampPost))
        {
            var q = m.Project(x.X, x.Z, -1, x.Y);
            if (!Enumerable.Range(-6, 8).All(j => MathF.Abs(m.PositionAt(q.S + j * 4f, 0).Curvature) < 0.004f)) continue;
            var p0 = m.PositionAt(q.S - 16f, 0);
            float lx = x.X - p0.X, lz = x.Z - p0.Z, len = MathF.Sqrt(lx * lx + lz * lz);
            bool clear = g.Obstacles.Items.All(y => y.Equals(x) || SegmentDistance(p0.X, p0.Z, x.X, x.Z, y.X, y.Z) > y.R + 2.5f);
            if (clear) { pick = (x, p0.X, p0.Z, MathF.Atan2(p0.Tx, -p0.Tz)); break; }
        }
        var o = pick.o;
        Assert.True(o.R > 0f, "a trunk to drive at");
        float dx = o.X - pick.sx, dz = o.Z - pick.sz, dist = MathF.Sqrt(dx * dx + dz * dz);
        float ux = dx / dist, uz = dz / dist;                                     // the path, and its right-hand normal (-uz, ux)
        float ax = o.X - uz * offset, az = o.Z + ux * offset;                     // aim at a point beside the trunk for a glancing hit
        float want = MathF.Atan2(ax - pick.sx, -(az - pick.sz));
        var tp0 = m.Project(pick.sx, pick.sz);
        g.DebugPlace(100, m.RelToStart(tp0.S), 0f, speed, RallyTrackModel.Wrap(want - pick.tangent));
        var shape = KartShapes.For(Array.IndexOf(RallyCars.All.Select(c => c.Id).ToArray(), car));
        float worst = 0f;
        bool crash = false, haptic = false, through = false; int seq = 0;
        float prevAlong = 0f;
        for (int t = 0; t < 120; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, ++seq) });
            var k = g.GetKart(100);
            // through it: the kart's centre passes the trunk's station closer to its line than the trunk and the kart's half width allow
            float al = (k.X - pick.sx) * ux + (k.Z - pick.sz) * uz, ac = (k.X - pick.sx) * -uz + (k.Z - pick.sz) * ux;
            if (prevAlong < dist && al >= dist && MathF.Abs(ac) < o.R + shape.HalfWidth - 0.1f) through = true;
            prevAlong = al;
            var kb = KartContact.Body.Kart(shape, 1f, k.X, k.Z, k.Heading, 0, 0, 0);
            var ob = KartContact.Body.Circle(o.R, 1f, o.X, o.Z, 0, 0);
            if (k.Y < o.Top && KartContact.Manifold(kb, ob, out _, out _, out float depth, out _, out _)) worst = MathF.Max(worst, depth);
            crash |= ((RallyFrame)g.Snapshot()).Ev.Any(e => e.K == "crash" && e.P == 100);
            haptic |= g.PhoneFeedback(100).Haptic is Haptics.Hit or Haptics.Bump;
        }
        var e = g.GetKart(100);
        float along = (e.X - pick.sx) * ux + (e.Z - pick.sz) * uz, across = (e.X - pick.sx) * -uz + (e.Z - pick.sz) * ux;
        _out.WriteLine($"{car} at {speed} m/s into the {o.Kind} (r {o.R:F2}) {dist:F1} m away, aimed {offset:+0.0;-0.0} m beside it: worst overlap {worst * 100:F2} cm, " +
                       $"crash {crash}, haptic {haptic}; ends {along - dist:+0.0;-0.0} m past it, {across:+0.00;-0.00} m off the line, at {e.Speed:F1} m/s");
        Assert.True(worst < 0.02f, $"inside the trunk by {worst} m");
        Assert.True(haptic, "the hit is felt");
        Assert.False(through, "never through it");
        if (MathF.Abs(offset) < 0.5f && speed >= 12f) Assert.True(crash, "a hard hit is a crash");
    }

    private static float SegmentDistance(float ax, float az, float bx, float bz, float px, float pz)
    {
        float vx = bx - ax, vz = bz - az, t = Math.Clamp(((px - ax) * vx + (pz - az) * vz) / (vx * vx + vz * vz), 0f, 1f);
        float ex = ax + vx * t - px, ez = az + vz * t - pz;
        return MathF.Sqrt(ex * ex + ez * ez);
    }

    [Fact]
    public void A_kart_jumping_high_over_a_small_fir_passes_over_it()
    {
        var o = new RallyObstacle(RallyObstacleKind.SmallFir, 0, 0, 0, 0, 0.3f, 1.6f, 1.6f, 0, 0);
        var obs = new RallyObstacles([o]);
        Assert.True(obs.Hits(0.5f, 0, 0.3f, 0.2f, 0.2f));
        Assert.False(obs.Hits(0.5f, 0, 0.3f, 2.5f, 2.5f));
        Assert.False(obs.Hits(2f, 0, 0.3f, 0.2f, 0.2f));
    }
}
