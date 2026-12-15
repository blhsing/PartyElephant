using System.Security.Cryptography;
using System.Text;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The loose props of Jingle Rally (<see cref="RallyLooseProps"/>, JingleRally.Props.cs): the fallen log, field stones and single presents
/// are bodies a kart shoves by the masses; they roll, turn, slow by the ground, sleep and go back to their spots; the wire carries only the moved
/// ones; the sim stays a pure function of its inputs; no trail prop on drivable ground is a ghost.</summary>
public class RallyLoosePropTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    private static JingleRally Race(string car = "dasher", string trackId = RallyTracks.DefaultId, bool mirrored = false)
    {
        var g = new JingleRally { Options = new RallyOptions { TrackId = trackId, Mirrored = mirrored, Santa = false, Items = false, NoTalents = true, GhostSeconds = 0, Cars = new Dictionary<int, string> { [100] = car } } };
        g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
        g.DebugGhost(100, 0);
        return g;
    }

    private static int LogIndex(JingleRally g) => Array.FindIndex(g.Loose.Items, p => p.Kind == RallyLooseKind.Log);

    /// <summary>The hit speed: 14 m/s at the arena pace the props were tuned at, in rally terms (the rally karts and gravity run JingleRally.SpeedScale
    /// and its square times faster, so the same hit throws a prop the same distance).</summary>
    private const float HitSpeed = 14f * JingleRally.SpeedScale;

    /// <summary>Puts the kart <paramref name="back"/> m from the prop's centre on its piece's road, aimed at the prop (plus <paramref name="aimOff"/> m
    /// sideways), at <paramref name="speed"/>.</summary>
    private static void AimAt(JingleRally g, int p, float back, float speed, float aimOff = 0f, float fromD = float.NaN, float along = 0f)
    {
        var d0 = g.Loose.Items[p];
        var d = d0 with { X = d0.X + MathF.Sin(d0.Psi) * along, Z = d0.Z - MathF.Cos(d0.Psi) * along };
        var m = g.Pieces[d.Piece];
        var tp = m.Project(d.X, d.Z, -1, d.Y);
        float sd = float.IsNaN(fromD) ? tp.D - MathF.Sign(tp.D) * back : fromD;
        var pl = m.PositionAt(tp.S, sd);
        float ax = d.X - pl.X, az = d.Z - pl.Z, l = MathF.Sqrt(ax * ax + az * az);
        float tx = d.X + -az / l * aimOff, tz = d.Z + ax / l * aimOff;
        float want = MathF.Atan2(tx - pl.X, -(tz - pl.Z));
        float road = MathF.Atan2(pl.Tx, -pl.Tz);
        if (d.Piece == 0) g.DebugPlace(100, m.RelToStart(tp.S), sd, speed, RallyTrackModel.Wrap(want - road));
        else g.DebugPlaceOnRoute(100, m.RouteId, tp.S, sd, speed, RallyTrackModel.Wrap(want - road));
    }

    private static int _seq;
    private static void Drive(JingleRally g, int ticks, bool gas = true)
    {
        for (int t = 0; t < ticks; t++) g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, gas ? Buttons.A : Buttons.None, 0, 0, 0, ++_seq) });
    }

    private static float Moved(JingleRally g, int p)
    {
        var d = g.Loose.Items[p]; var q = g.LoosePose(p);
        return MathF.Sqrt((q.X - d.X) * (q.X - d.X) + (q.Z - d.Z) * (q.Z - d.Z));
    }

    [Fact]
    public void The_tracks_have_their_loose_props_and_a_mirrored_track_has_them_mirrored()
    {
        foreach (var id in RallyTracks.Ids)
        {
            var plain = RallyLooseProps.Of(RallyTracks.Model(RallyTracks.Get(id), false)).Items;
            var mir = RallyLooseProps.Of(RallyTracks.Model(RallyTracks.Get(id), true)).Items;
            _out.WriteLine($"{id}: {plain.Length} loose props ({string.Join(", ", plain.GroupBy(p => p.Kind).Select(g => $"{g.Key} {g.Count()}"))})");
            Assert.Equal(plain.Length, mir.Length);
            for (int i = 0; i < plain.Length; i++)
            {
                Assert.Equal(plain[i].Kind, mir[i].Kind);
                Assert.Equal(-plain[i].X, mir[i].X, 3);
                Assert.Equal(plain[i].Z, mir[i].Z, 3);
                Assert.Equal(RallyTrailProps.MirrorYaw(plain[i].Yaw), mir[i].Yaw, 4);
            }
            Assert.Contains(plain, p => p.Kind == RallyLooseKind.Present);
            Assert.True(plain.Length < 400, "a small fixed set per track");
        }
        var santa = RallyLooseProps.Of(RallyTracks.Model(RallyTracks.Get(RallyTracks.DefaultId), false)).Items;
        Assert.Contains(santa, p => p.Kind == RallyLooseKind.Log);
        Assert.Contains(santa, p => p.Kind == RallyLooseKind.Stones);
    }

    /// <summary>The validator rule: no prop Core places on drivable ground is a ghost (fences and marker poles are colliders, logs and stones loose
    /// bodies; only the reeds are soft).</summary>
    [Fact]
    public void No_trail_prop_on_drivable_ground_is_a_ghost()
    {
        foreach (var id in RallyTracks.Ids)
            foreach (bool mir in new[] { false, true })
            {
                var m = RallyTracks.Model(RallyTracks.Get(id), mir);
                var ghosts = RallyLooseProps.Ghosts(m);
                foreach (var gh in ghosts) _out.WriteLine(gh);
                Assert.Empty(ghosts);
            }
        // the rule bites: the same trail with no colliders for its fences would fail
        var santa = RallyTracks.Model(RallyTracks.Get(RallyTracks.DefaultId), false);
        Assert.Contains(RallyTrailProps.Of(santa), t => t.Kind == RallyTrailKind.Fence && RallyObstacles.OnAnyDrivable(santa, t.X, t.Y, t.Z, 0.5f));
        Assert.Contains(RallyObstacles.Of(santa).Items, o => o.Kind == RallyObstacleKind.TrailFence);
    }

    /// <summary>A kart driven into the side of the fallen log shoves it: the log rolls away across its length, the kart loses speed by the mass ratio
    /// (it is not stopped dead), the log comes to rest and sleeps.</summary>
    [Fact]
    public void A_kart_driven_into_the_log_shoves_it_and_loses_speed_by_the_mass_ratio()
    {
        var g = Race();
        int p = LogIndex(g);
        var d = g.Loose.Items[p];
        AimAt(g, p, 2.9f, HitSpeed, along: -0.9f);     // the log's free half (its west end lies against the adit's hill; a conveyor runs past it)
        float before = HitSpeed, after = float.NaN, minSp = 99f;
        bool touched = false;
        for (int t = 0; t < 60 && !touched; t++)
        {
            Drive(g, 1, gas: false);
            if (g.LoosePose(p).Moved) { touched = true; after = g.GetKart(100).Speed; }
        }
        Assert.True(touched, "the kart reached the log");
        for (int t = 0; t < 30; t++) { Drive(g, 1, gas: false); minSp = MathF.Min(minSp, g.GetKart(100).Speed); }
        float moved = Moved(g, p);
        _out.WriteLine($"log mass {d.Mass:F2}: kart {before:F1} -> {after:F1} m/s (lowest {minSp:F1}), log moved {moved:F2} m after 0.5 s");
        Assert.True(moved > 0.3f, $"the log moved {moved:F2} m");
        Assert.True(after < before - 2f, "the kart lost speed");
        Assert.True(minSp > 0.5f || moved > 1f, "not stopped dead against a wall");
        // it rolls on a little, then sleeps
        for (int t = 0; t < 240 && g.LoosePose(p).Awake; t++) Drive(g, 1, gas: false);
        Assert.False(g.LoosePose(p).Awake, "the log came to rest");
        var q = g.LoosePose(p);
        float ax = MathF.Sin(d.Psi), az = -MathF.Cos(d.Psi);
        float along = MathF.Abs((q.X - d.X) * ax + (q.Z - d.Z) * az), across = MathF.Abs((q.X - d.X) * -az + (q.Z - d.Z) * ax);
        _out.WriteLine($"at rest: {across:F2} m across its length, {along:F2} m along it, turned {RallyTrackModel.Wrap(q.Psi - d.Psi):F2} rad, rolled {q.Roll:F2} rad");
        Assert.True(across > along, "a log rolls across its length");
        Assert.True(MathF.Abs(q.Roll) > 0.3f, "and turns about its axis as it rolls");
    }

    /// <summary>A hit near one end turns the log about its centre; a light present is thrown far by the same hit, a heavy log moves little.</summary>
    [Fact]
    public void An_off_centre_hit_turns_the_log_and_a_present_scatters_further_than_the_log()
    {
        var g = Race();
        int p = LogIndex(g);
        AimAt(g, p, 2.9f, HitSpeed, along: -1.9f);     // its free end
        Drive(g, 90, gas: false);
        float turn = MathF.Abs(RallyTrackModel.Wrap(g.LoosePose(p).Psi - g.Loose.Items[p].Psi));
        float logMoved = Moved(g, p);
        _out.WriteLine($"end hit: the log turned {turn:F2} rad, moved {logMoved:F2} m");
        Assert.True(turn > 0.1f, $"the log turned {turn:F2} rad");

        var h = Race();
        int pr = Array.FindIndex(h.Loose.Items, x => x.Kind == RallyLooseKind.Present && x.Piece == 0);
        Assert.True(pr >= 0);
        AimAt(h, pr, 6f, HitSpeed);
        // the farthest it flew: this present lies near the road's edge and the kart comes in from the road, so a hard hit throws it off the edge,
        // and a prop with no ground under it goes straight back to its spot
        float presentMoved = 0f;
        for (int t = 0; t < 90; t++) { Drive(h, 1, gas: false); presentMoved = MathF.Max(presentMoved, Moved(h, pr)); }
        _out.WriteLine($"a present (mass {h.Loose.Items[pr].Mass}) hit at {HitSpeed:F1} m/s flew {presentMoved:F2} m");
        Assert.True(presentMoved > logMoved * 2f && presentMoved > 3f, "light things scatter");
    }

    /// <summary>The same shove sends a log further across its length (it rolls) than along it (it slides), and further on ice than on snow.</summary>
    [Fact]
    public void Ground_friction_depends_on_the_axis_and_the_surface()
    {
        float Run(Action<JingleRally, int> setup, bool across)
        {
            var g = Race();
            int p = LogIndex(g);
            setup(g, p);
            var q = g.LoosePose(p);
            float ax = MathF.Sin(q.Psi), az = -MathF.Cos(q.Psi);
            float x0 = q.X, z0 = q.Z;
            if (across) g.DebugPushProp(p, -az * 4f, ax * 4f); else g.DebugPushProp(p, ax * 4f, az * 4f);
            for (int t = 0; t < 400 && g.LoosePose(p).Awake; t++) Drive(g, 1, gas: false);
            var r = g.LoosePose(p);
            return MathF.Sqrt((r.X - x0) * (r.X - x0) + (r.Z - z0) * (r.Z - z0));
        }
        float across = Run((_, _) => { }, true), along = Run((_, _) => { }, false);
        _out.WriteLine($"log shoved at 4 m/s on its verge: rolls {across:F2} m across, slides {along:F2} m along");
        Assert.True(across > along * 2.5f);
        Assert.True(RallyLooseProps.GroundFriction(RallySurface.Ice) < RallyLooseProps.GroundFriction(RallySurface.Snow), "ice holds less than snow");
        Assert.True(RallyLooseProps.GroundFriction(RallySurface.Snow) < RallyLooseProps.GroundFriction(RallySurface.Verge), "the soft verge ploughs");
    }

    /// <summary>A log rolled onto the road (lying across a lane) is put back on its spot once it has lain there <see cref="JingleRally.PropBlockSeconds"/>,
    /// so the road is never left blocked; a moved prop nobody is near goes back after <see cref="JingleRally.PropQuietSeconds"/>.</summary>
    [Fact]
    public void A_log_left_across_the_road_goes_back_to_its_spot()
    {
        var g = Race();
        int p = LogIndex(g);
        var d = g.Loose.Items[p];
        var m = g.Pieces[d.Piece];
        var tp = m.Project(d.X, d.Z, -1, d.Y);
        var c = m.PositionAt(tp.S, 0);
        // across the road, from edge to edge, in the middle of the lane
        g.DebugPlaceProp(p, c.X, c.Z, MathF.Atan2(-c.Tz, c.Tx) + MathF.PI / 2f);
        Assert.True(g.PropOnRoad(p));
        // the kart is parked well away (not on the log's spot or on the log)
        g.DebugPlaceOnRoute(100, m.RouteId, MathF.Min(m.Length - 2f, tp.S + 40f), 0f, 0f);
        int ticks = 0;
        while (g.LoosePose(p).Moved && ticks < 10 * 60) { Drive(g, 1, gas: false); ticks++; }
        _out.WriteLine($"a log across the road went back after {ticks / 60f:F2} s");
        Assert.False(g.LoosePose(p).Moved, "the log went back");
        Assert.InRange(ticks / 60f, JingleRally.PropBlockSeconds - 0.1f, JingleRally.PropBlockSeconds + 1f);
        var q = g.LoosePose(p);
        Assert.Equal(d.X, q.X); Assert.Equal(d.Z, q.Z); Assert.Equal(d.Psi, q.Psi);

        // shoved off the road's edge into the verge: back after the quiet time once nobody is near
        var h = Race();
        h.DebugPushProp(p, 0f, 0f, 3f);
        h.DebugPlaceOnRoute(100, m.RouteId, MathF.Min(m.Length - 2f, tp.S + 60f), 0f, 0f);
        int n = 0;
        while (h.LoosePose(p).Moved && n < 30 * 60) { Drive(h, 1, gas: false); n++; }
        _out.WriteLine($"a turned log off the road went back after {n / 60f:F2} s");
        Assert.InRange(n / 60f, JingleRally.PropQuietSeconds, JingleRally.PropQuietSeconds + 1.5f);
    }

    /// <summary>Bots racing the shortcut with the log keep the race going: the log never stays on the road, and no bot is left stuck behind it.</summary>
    [Fact]
    public void A_pushed_log_never_blocks_the_road_for_long()
    {
        var players = MinigameSimTests.MakePlayers(12);
        var g = new JingleRally { Options = new RallyOptions { TrackId = RallyTracks.DefaultId, Santa = false, GhostSeconds = 0 } };
        g.Start(players, 9, false);
        int p = LogIndex(g);
        var d = g.Loose.Items[p];
        var m = g.Pieces[d.Piece];
        g.DebugForceRoutes = new HashSet<string> { m.RouteId };
        var rngs = players.ToDictionary(x => x.PlayerId, x => new Random(x.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        int onRoad = 0, longest = 0, moves = 0;
        for (int t = 0; t < 120 * 60; t++)
        {
            foreach (var pl in players) inputs[pl.PlayerId] = g.BotInput(pl.PlayerId, rngs[pl.PlayerId], BotSkill.Normal);
            // every 20 s the log is rolled onto the shortcut's road, square across it, right in the bots' way
            if (t % 1200 == 600)
            {
                var tp = m.Project(d.X, d.Z, -1, d.Y); var c = m.PositionAt(tp.S, 0);
                g.DebugPlaceProp(p, c.X, c.Z, MathF.Atan2(-c.Tz, c.Tx) + MathF.PI / 2f);
                moves++;
            }
            g.Tick(inputs);
            if (g.PropOnRoad(p)) { onRoad++; longest = Math.Max(longest, onRoad); } else onRoad = 0;
        }
        float fork = m.FromRel;
        _out.WriteLine($"{moves} times across the road: the longest it stayed there {longest / 60f:F2} s; progress {string.Join(",", players.Select(x => g.GetKart(x.PlayerId).Progress.ToString("F0")))} (the shortcut forks at {fork:F0} m)");
        Assert.True(longest <= (int)((JingleRally.PropMaxAwaySeconds + 1f) * 60), $"the log stayed on the road {longest / 60f:F1} s");
        Assert.All(players, x => Assert.True(g.GetKart(x.PlayerId).Progress > fork + m.Length + 100f, "every bot got through the shortcut"));
    }

    /// <summary>The wire: nothing while every prop is on its spot; six integers per moved prop; the TV frame and the phone view agree.</summary>
    [Fact]
    public void Only_moved_props_go_on_the_wire_quantised()
    {
        var g = Race();
        var f0 = (RallyFrame)g.Snapshot();
        Assert.Null(f0.Lp);
        int p = LogIndex(g);
        g.DebugPushProp(p, 1.5f, 0.5f, 0.2f);
        Drive(g, 10, gas: false);
        var f = (RallyFrame)g.Snapshot();
        Assert.NotNull(f.Lp);
        Assert.Equal(6, f.Lp!.Length);
        Assert.Equal(p, f.Lp[0]);
        var q = g.LoosePose(p); var d = g.Loose.Items[p];
        Assert.InRange(MathF.Abs(q.X - d.X - f.Lp[1] / 100f), 0f, 0.006f);
        Assert.InRange(MathF.Abs(q.Z - d.Z - f.Lp[2] / 100f), 0f, 0.006f);
        Assert.InRange(MathF.Abs(RallyTrackModel.Wrap(q.Yaw - d.Yaw) - f.Lp[4] / 1000f), 0f, 0.0006f);
        var v = (RallyView)g.PhoneView(100, false)!;
        Assert.Equal(f.Lp, v.Lp);
        string json = PartyElephant.Core.CoreJson.Serialize(f);
        Assert.Contains("\"lp\":[", json);
    }

    /// <summary>Two runs of the same race (bots, a kart shoving the log, presents knocked about) give bit-identical frames every tick.</summary>
    [Fact]
    public void Repeated_runs_are_bit_identical()
    {
        string Run()
        {
            var players = MinigameSimTests.MakePlayers(8);
            var g = new JingleRally { Options = new RallyOptions { TrackId = RallyTracks.DefaultId, Santa = false, GhostSeconds = 0 } };
            g.Start(players, 21, false);
            int p = LogIndex(g);
            g.DebugForceRoutes = new HashSet<string> { g.Pieces[g.Loose.Items[p].Piece].RouteId };
            var rngs = players.ToDictionary(x => x.PlayerId, x => new Random(x.PlayerId));
            var inputs = new Dictionary<int, PlayerInput>();
            using var sha = SHA256.Create();
            var all = new StringBuilder();
            for (int t = 0; t < 70 * 60; t++)
            {
                foreach (var pl in players) inputs[pl.PlayerId] = g.BotInput(pl.PlayerId, rngs[pl.PlayerId], BotSkill.Hard);
                if (t == 300) for (int q = 0; q < g.Loose.Items.Length; q += 7) g.DebugPushProp(q, 2f, -1f, 0.5f);
                g.Tick(inputs);
                if (t % 10 == 0) all.Append(PartyElephant.Core.CoreJson.Serialize(g.Snapshot()));
            }
            int movedFrames = all.ToString().Split("\"lp\":[").Length - 1;
            return $"{Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(all.ToString())))} ({movedFrames} frames with moved props)";
        }
        string a = Run(), b = Run();
        _out.WriteLine(a);
        Assert.Equal(a, b);
    }

    /// <summary>Critters and props both ways: the log put in a herd's way is shoved when the herd walks into it, and the beings that
    /// meet it are knocked (the critter physics' side, <c>RallyFrame.Cr</c>), with the kart parked far away.</summary>
    [Theory]
    [InlineData(RallyElementKind.ReindeerCrossing)]
    [InlineData(RallyElementKind.PenguinParade)]
    public void A_herd_and_a_prop_shove_each_other(RallyElementKind kind)
    {
        var g = Race();
        var e = g.Pieces.SelectMany(pc => pc.Elements).FirstOrDefault(x => x.Critter?.Kind == kind);
        Assert.NotNull(e);
        var c = e!.Critter!;
        int p = LogIndex(g);         // heavy enough to knock a being over (a present only nudges a reindeer: by the masses)
        g.DebugPlace(100, g.Model.RelToStart(g.Model.WrapS(e.Smid + 200f)), 0f, 0f);
        // wait for a being on the move, then put the log 0.7 m in front of it, on its way (a prop's reset rests 3 s first: they meet before)
        var bodies = new CritterBody[8];
        float px = 0f, pz = 0f;
        for (int t = 0; t < 60 * 60; t++)
        {
            Drive(g, 1, gas: false);
            int n = RallyCritters.Bodies(c, g.ElementClock, bodies);
            int k = -1;
            for (int j = 0; j < n; j++) if (bodies[j].Vx * bodies[j].Vx + bodies[j].Vz * bodies[j].Vz > 0.09f) { k = j; break; }
            if (k < 0) continue;
            var bd = bodies[k]; float v = MathF.Sqrt(bd.Vx * bd.Vx + bd.Vz * bd.Vz);
            px = bd.X + bd.Vx / v * (bd.R + 0.7f); pz = bd.Z + bd.Vz / v * (bd.R + 0.7f);
            g.DebugPlaceProp(p, px, pz, MathF.Atan2(bd.Vx, -bd.Vz) + MathF.PI / 2f);       // the log square across its way
            break;
        }
        Assert.True(px != 0f || pz != 0f, "a being on the move");
        bool knocked = false; float moved = 0f;
        for (int t = 0; t < 3 * 60 && !(knocked && moved > 0.5f); t++)
        {
            Drive(g, 1, gas: false);
            var q = g.LoosePose(p);
            if (q.Moved) moved = MathF.Max(moved, MathF.Sqrt((q.X - px) * (q.X - px) + (q.Z - pz) * (q.Z - pz)));
            if (((RallyFrame)g.Snapshot()).Cr is { Length: > 0 }) knocked = true;
        }
        _out.WriteLine($"{kind}: the log moved {moved:F2} m, beings knocked: {knocked}");
        Assert.True(moved > 0.5f, "the herd shoved the log");
        Assert.True(knocked, "and the log knocked the beings that met it");
    }
}
