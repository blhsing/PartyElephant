using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>
/// Path choice in Jingle Rally (docs/RALLY_TRACK.md "Clear lane"): boosts, slow patches and grip hazards never close the whole road, so every
/// patch is a line to take or a thing to drive around; the bots make their own call.
/// </summary>
public class RallyClearLaneTests
{
    private static IReadOnlyList<string> Errs(Func<RallyTrack, RallyTrack> edit) => RallyTrackValidator.Validate(edit(ToylandCircuitData.Load()));
    private static RallyTrack Zone(RallyTrack t, float u0, float u1, RallySurface s, float lmin, float lmax) =>
        t with { SurfaceZones = [.. t.SurfaceZones, new RallySurfaceZone { U0 = u0, U1 = u1, Surface = s, LatMin = lmin, LatMax = lmax }] };
    private static bool Lane(string e) => e.Contains("clear lane");

    [Fact]
    public void Both_tracks_and_their_mirrors_leave_a_clear_lane_everywhere()
    {
        foreach (var id in new[] { RallyTracks.DefaultId, RallyTracks.ToylandId })
        {
            var t = RallyTracks.Get(id);
            Assert.DoesNotContain(RallyTrackValidator.Validate(t), Lane);
            Assert.DoesNotContain(RallyTrackValidator.Validate(t.Mirrored()), Lane);
        }
    }

    [Fact]
    public void No_boost_slow_or_hazard_patch_spans_the_whole_width()
    {
        foreach (var id in new[] { RallyTracks.DefaultId, RallyTracks.ToylandId })
        {
            var t = RallyTracks.Get(id);
            var zones = t.SurfaceZones.Concat(t.Routes.SelectMany(r => r.SurfaceZones));
            foreach (var z in zones.Where(z => !RallyTrackValidator.IsPlainSurface(z.Surface)))
                Assert.True(z.LatMax - z.LatMin <= 1.3f, $"{id}: {z.Surface} zone u {z.U0}..{z.U1} spans lat {z.LatMin}..{z.LatMax}");
            foreach (var e in t.Elements.Where(e => SpeedStrips.IsStripKind(e.Kind)))
                Assert.True(e.LatMax - e.LatMin <= 1.3f, $"{id}: strip {e.Id} spans lat {e.LatMin}..{e.LatMax}");
        }
    }

    [Fact]
    public void The_validator_rejects_patches_that_close_the_road()
    {
        // a full-width boost pad, a full-width ice sheet, a full-width boost strip
        Assert.Contains(Errs(t => Zone(t, 6f, 6.5f, RallySurface.Boost, -1f, 1f)), Lane);
        Assert.Contains(Errs(t => Zone(t, 6f, 7f, RallySurface.Ice, -1f, 1f)), Lane);
        Assert.Contains(Errs(t => t with { Elements = [.. t.Elements, new RallyElement { Id = "x", Kind = "boostStrip", U0 = 6f, U1 = 6.6f, LatMin = -1f, LatMax = 1f, Values = new() { ["mult"] = 1.3f } }] }), Lane);
        // two patches side by side that leave less than a kart and a margin between them (Gift Wrap is 20 m wide: 0.2 of the half width = 2 m)
        Assert.Contains(Errs(t => Zone(Zone(t, 6f, 7f, RallySurface.Slush, -1f, -0.1f), 6f, 7f, RallySurface.Boost, 0.1f, 1f)), Lane);
        // half the width is fine, and so is a patch beside another with a real lane between them
        Assert.DoesNotContain(Errs(t => Zone(t, 6f, 7f, RallySurface.Ice, -1f, 0f)), Lane);
        Assert.DoesNotContain(Errs(t => Zone(Zone(t, 6f, 7f, RallySurface.Mud, -1f, -0.45f), 6f, 7f, RallySurface.Boost, 0.25f, 0.85f)), Lane);
    }

    [Fact]
    public void The_validator_checks_shortcuts_too()
    {
        var t = RallyTracks.Get(RallyTracks.DefaultId);
        var r = t.Routes[0];
        var bad = t with { Routes = [r with { SurfaceZones = [.. r.SurfaceZones, new RallySurfaceZone { U0 = 3f, U1 = 4f, Surface = RallySurface.Mud, LatMin = -1f, LatMax = 1f }] }, .. t.Routes.Skip(1)] };
        Assert.Contains(RallyTrackValidator.Validate(bad), e => Lane(e) && e.Contains($"route '{r.Id}'"));
    }

    [Fact]
    public void Bots_do_not_all_make_the_same_call_on_the_boost_pads()
    {
        // six Hard bots, two laps of Toyland: which boost pads each bot drove over on each lap
        var t = RallyTracks.Get(RallyTracks.ToylandId);
        var g = new JingleRally { Options = new RallyOptions { Laps = 2, Track = t } };
        var players = MinigameSimTests.MakePlayers(6);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(11 + p.PlayerId));
        g.Start(players, 11, false);
        var m = new RallyTrackModel(t);
        var pads = t.SurfaceZones.Where(z => z.Surface == RallySurface.Boost).ToArray();
        var hit = new HashSet<(int Pid, int Lap, int Pad)>();
        var inp = new Dictionary<int, PlayerInput>();
        for (int tick = 0; tick < 300 * 60 && !g.IsFinished; tick++)
        {
            foreach (var p in players) inp[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Hard);
            g.Tick(inp);
            foreach (var p in players)
            {
                var k = g.GetKart(p.PlayerId);
                if (k.Surface != RallySurface.Boost || k.Route != "") continue;
                for (int j = 0; j < pads.Length; j++)
                    if (k.S >= m.SAtU(pads[j].U0) - 1f && k.S <= m.SAtU(pads[j].U1) + 1f) hit.Add((p.PlayerId, k.LapsDone, j));
            }
        }
        Assert.NotEmpty(hit);
        // for some pad, some bot-laps took it and others did not
        int laps = players.Count * 2;
        bool split = Enumerable.Range(0, pads.Length).Any(j => { int n = hit.Count(h => h.Pad == j); return n > 0 && n < laps; });
        Assert.True(split, $"every bot made the same call on every pad ({hit.Count} hits)");
    }
}
