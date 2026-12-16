using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Boost rings (hoops) are flown through from their ramps by every kart class at its own race pace: Santa's Workshop Run's aurora ring
/// (12 m over the landing terrace, radius 5.5, after the liftoff pad and the 20.9 m Rocket Sleigh Ravine gap). Toyland Circuit's two gold rings
/// are design records under <c>features</c>, not elements, so the sim has no ring there.</summary>
public class RallyBoostRingTests
{
    private readonly ITestOutputHelper _out;
    public RallyBoostRingTests(ITestOutputHelper output) => _out = output;

    private sealed class RingStat
    {
        public int Crossings, Hits;
        public readonly List<float> Above = [], Lat = [], Speed = [];
    }

    /// <summary>Six bots of one car class race <paramref name="laps"/> laps; per ring on the main loop: how often a kart crosses it, how often
    /// it takes the ring's boost, and the kart's height above the ring centre, lateral offset from it and speed as it crosses.</summary>
    private static Dictionary<int, RingStat> Probe(string track, string car, BotSkill skill, int laps, int seed, int n = 6)
    {
        var players = MinigameSimTests.MakePlayers(n);
        var g = new JingleRally { Options = new RallyOptions { TrackId = track, Laps = laps, Santa = false, Items = false, FinishCountdownSeconds = 60f, LastKartSeconds = 60f, Cars = players.ToDictionary(p => p.PlayerId, _ => car) } };
        g.Start(players, seed, false);
        var m = g.Model;
        Assert.DoesNotContain(g.Pieces.Skip(1).SelectMany(p => p.Elements), e => e.Kind == RallyElementKind.BoostRing);    // a shortcut ring: extend this probe
        var rings = m.Elements.Where(e => e.Kind == RallyElementKind.BoostRing).ToList();
        var stats = rings.ToDictionary(e => e.Index, _ => new RingStat());
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        var prevS = players.ToDictionary(p => p.PlayerId, _ => float.NaN);
        var seen = new HashSet<(int, string, int, float?)>();
        for (int t = 0; t < 400 * SimBase.Hz && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
                if (e.K == "ring" && seen.Add((e.T, e.K, e.P, e.V)) && stats.TryGetValue((int)e.V!, out var st)) st.Hits++;
            foreach (var p in players)
            {
                var k = g.GetKart(p.PlayerId);
                float s0 = prevS[p.PlayerId];
                prevS[p.PlayerId] = string.IsNullOrEmpty(k.Route) && !k.Finished ? k.S : float.NaN;
                if (float.IsNaN(s0) || float.IsNaN(prevS[p.PlayerId])) continue;
                foreach (var e in rings)
                {
                    if (!(s0 < e.S0 && k.S >= e.S0 && k.S - s0 < 10f)) continue;
                    var st = stats[e.Index];
                    st.Crossings++;
                    st.Above.Add(k.Y - e.CenterY - e.Height);
                    st.Lat.Add(k.D - e.LatMid * e.Half);
                    st.Speed.Add(k.Speed);
                }
            }
        }
        return stats;
    }

    public static IEnumerable<object[]> Cars() => RallyCars.All.Select(c => new object[] { c.Id });

    /// <summary>Per car class and bot skill (six karts of the class, two laps): every kart that crosses the aurora ring flies through it. Measured
    /// at the current class speeds (38..57 m/s over the ravine): all 12 of 12 crossings through for every class and skill, the kart 0.5 m below to
    /// 1.7 m above the ring centre (radius 5.5: neither over nor under the hoop), at most 5.4 m to the side (an Easy line); the radial miss stays
    /// within the radius with the vertical margin to spare.</summary>
    [Theory]
    [MemberData(nameof(Cars))]
    public void Every_class_flies_through_the_aurora_ring_from_its_pad(string car)
    {
        foreach (var skill in new[] { BotSkill.Easy, BotSkill.Normal, BotSkill.Expert })
        {
            var stats = Probe(RallyTracks.DefaultId, car, skill, 2, 21);
            Assert.NotEmpty(stats);
            foreach (var (ix, st) in stats)
            {
                static string Q(List<float> v) => v.Count == 0 ? "-" : $"{v.Min():0.0}..{v.Max():0.0} (median {v.OrderBy(x => x).ElementAt(v.Count / 2):0.0})";
                _out.WriteLine($"{car} {skill} ring #{ix}: {st.Hits}/{st.Crossings} through; height vs centre {Q(st.Above)}; lateral {Q(st.Lat)}; speed {Q(st.Speed)}");
                Assert.True(st.Crossings >= 10, $"{car} {skill}: only {st.Crossings} crossings of ring #{ix}");
                Assert.True(st.Hits >= st.Crossings - 1, $"{car} {skill}: {st.Hits}/{st.Crossings} through ring #{ix}");
                // the jump arc meets the hoop near its middle: no kart flies over the top or under the bottom half
                Assert.True(st.Above.All(a => MathF.Abs(a) < 3f), $"{car} {skill}: heights vs the ring centre {string.Join(" ", st.Above.Select(a => a.ToString("0.0")))}");
            }
        }
    }
}
