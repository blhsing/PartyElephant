using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class KartContactTests
{
    private readonly ITestOutputHelper _out;
    public KartContactTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Diag_pack_overlap()
    {
        foreach (int seed in new[] { 3, 7 })
        {
            var (st, r, lap) = KartPackMeasure.Run(36, seed, 140);
            _out.WriteLine($"seed {seed} start: {st}");
            _out.WriteLine($"seed {seed} race:  {r}  first lap {lap:F1}");
        }
    }

    [Fact]
    public void Diag_stalls()
    {
        int n = 12;
        var toy = ToylandCircuitData.Load();
        var g = new JingleRally { Options = new RallyOptions { Laps = 3, Track = toy, Mirrored = true, FinishCountdownSeconds = 150f } };
        var players = MinigameSimTests.MakePlayers(n);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(31 * n + p.PlayerId));
        g.Start(players, 100 + n, false);
        var inputs = new Dictionary<int, PlayerInput>();
        var lastProg = new float[n]; var stallStart = new int[n]; var reported = new bool[n];
        var seen = new HashSet<(int, string, int)>(); var dumped = new HashSet<int>();
        var hist = Enumerable.Range(0, n).Select(_ => new Queue<string>()).ToArray();
        for (int tick = 0; tick < 600 * 60 && !g.IsFinished; tick++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal);
            g.Tick(inputs);
            for (int i = 0; i < n; i++)
            {
                var kk = g.GetKart(players[i].PlayerId); var ow = ((RallyView)g.PhoneView(players[i].PlayerId, false)!).Me;
                var rh = hist[i]; rh.Enqueue($"{tick} {kk.State} sp {kk.Speed:F1} lat {kk.Lateral:F1} d {kk.D:F1} hdg {kk.Heading:F2} om {ow.Om} yk {ow.Yk} in {inputs[players[i].PlayerId].Buttons} {inputs[players[i].PlayerId].StickX:F2}"); if (rh.Count > 150) rh.Dequeue();
            }
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
            {
                if (seen.Add((e.T, e.K, e.P)) && e.K is "flip" or "upright" or "righting" or "fell") _out.WriteLine($"{tick}: {e.K} p{e.P} {e.V}");
                if (e.K == "fell" && dumped.Add(e.P * 100000 + e.T)) { int ix = players.FindIndex(p => p.PlayerId == e.P); int c = 0; foreach (var l in hist[ix]) if (c++ % 5 == 0) _out.WriteLine("     " + l); }
            }
            if (false)
            {
                var kk = g.GetKart(124); var fk = ((RallyFrame)g.Snapshot()).K.First(x => x.Id == 124);
                var ow = ((RallyView)g.PhoneView(124, false)!).Me; _out.WriteLine($"   {tick} p124 yk {ow.Yk} om {ow.Om} h {ow.H} {kk.State} x {kk.X:F2} y {kk.Y:F2} z {kk.Z:F2} sp {kk.Speed:F2} d {kk.D:F2} pt {fk.Pt} rl {fk.Rl} tb {fk.Tb} gh {kk.Ghost} in {inputs[124].Buttons} {inputs[124].StickX:F2}");
            }
            for (int i = 0; i < n; i++)
            {
                var k = g.GetKart(players[i].PlayerId);
                if (k.Progress > lastProg[i] + 0.05f || k.Finished || tick < 300) { lastProg[i] = MathF.Max(lastProg[i], k.Progress); stallStart[i] = tick; reported[i] = false; }
                else if (!k.Finished && tick - stallStart[i] > 170 && !reported[i])
                {
                    reported[i] = true; { int c = 0; foreach (var l in hist[i]) if (c++ % 5 == 0) _out.WriteLine("     " + l); }
                    var near = players.Where((p, j) => j != i).Select(p => g.GetKart(p.PlayerId)).OrderBy(o => (o.X - k.X) * (o.X - k.X) + (o.Z - k.Z) * (o.Z - k.Z)).First();
                    _out.WriteLine($"{tick}: stall p{k.PlayerId} since {stallStart[i]} sp {k.Speed:F1} fwd {k.Forward:F1} lat {k.Lateral:F1} d {k.D:F1} s {k.S:F0} near p{near.PlayerId} dist {MathF.Sqrt((near.X - k.X) * (near.X - k.X) + (near.Z - k.Z) * (near.Z - k.Z)):F2} {near.State}");
                }
            }
        }
    }

    [Fact]
    public void Diag_single_bot_events()
    {
        var players = MinigameSimTests.MakePlayers(1);
        var g = new JingleRally { Options = new RallyOptions { Laps = 2 } };
        g.Start(players, 3, false);
        var rng = new Random(3 * 31 + players[0].PlayerId);
        int last = 0; var seen = new Dictionary<string, int>();
        for (int t = 0; t < 300 * 60 && !g.IsFinished; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [players[0].PlayerId] = g.BotInput(players[0].PlayerId, rng, BotSkill.Expert) });
            var f = (RallyFrame)g.Snapshot();
            if (t >= 2320 && t <= 2376) _out.WriteLine($"  {t} y {f.K[0].Y} pt {f.K[0].Pt} rl {f.K[0].Rl} s {f.K[0].S} sp {f.K[0].Sp}");
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev) if (e.T > last) { seen[e.K] = seen.GetValueOrDefault(e.K) + 1; if (e.K is "flip" or "upright" or "righting" or "jump" or "landHard") _out.WriteLine($"{t}: {e.K} {e.V}"); }
            last = t;
        }
        _out.WriteLine(string.Join(", ", seen.Select(kv => $"{kv.Key}={kv.Value}")) + $" finish {((RallyFrame)g.Snapshot()).K[0].Ft}");
    }
}
