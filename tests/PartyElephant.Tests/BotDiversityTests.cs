using System.Text;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// How varied the bots are: bot-only Jingle Rally races and Jingle Pop battles, measured.
/// Rally: lateral spread on straights (spread of the offset from the racing line), the "train" index (share of kart samples that sit
/// within 1 m sideways and 10 m behind another kart), shortcut usage, overtakes per kart-lap and the spread of finish times.
/// Pop: mean distance to the nearest rival and between all karts, the "convoy" index (share of samples that drive within 8 m behind another kart
/// heading the same way), and how the hunters' targets are shared out (largest share of hunters after one rival, distinct targets per sample).
/// Set <c>BOT_DIVERSITY</c> to a file to also write the report there.
/// </summary>
public class BotDiversityTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    internal sealed record RallyStats(string Track, BotSkill Skill, int Seed, bool Plain, double LatStd, double MeanAbsDev, double Train, double OpenTrain, double ShortcutShare,
        double ForkSplit, double OvertakesPerLap, double CrashesPerLap, double FinishStd, int Finished, int N)
    {
        public override string ToString() =>
            $"rally {(Plain ? "plain" : "pers."),-6} {Track,-20} {Skill,-6} seed {Seed,3}: lateral sd {LatStd:F2} m, mean |off line| {MeanAbsDev:F2} m, train {Train * 100:F1} % (open road {OpenTrain * 100:F1} %), shortcuts {ShortcutShare * 100:F0} % (fork split {ForkSplit:F2}), " +
            $"overtakes/kart-lap {OvertakesPerLap:F2}, crashes+falls/kart-lap {CrashesPerLap:F2}, finish sd {FinishStd:F1} s, finished {Finished}/{N}";
    }

    internal sealed record PopStats(BotSkill Skill, int Seed, bool Plain, double PopsPerMin, double NearestMean, double PairMean, double Convoy, double Cells, double TopTargetShare, double DistinctTargets,
        double HuntShare, string Goals)
    {
        public override string ToString() =>
            $"pop   {(Plain ? "plain" : "pers."),-6} {Skill,-6} seed {Seed,3}: pops/min {PopsPerMin:F1}, nearest rival {NearestMean:F1} m, mean pair distance {PairMean:F1} m, convoy {Convoy * 100:F1} %, cells {Cells * 100:F0} %, " +
            $"top target share {TopTargetShare * 100:F0} %, distinct targets {DistinctTargets:F2}/sample, hunting {HuntShare * 100:F0} %, goals {Goals}";
    }

    internal static RallyStats MeasureRally(string trackId, int n, BotSkill skill, int seed, bool plain, int laps = 2)
    {
        var g = new JingleRally { Options = new RallyOptions { Laps = laps, TrackId = trackId, FinishCountdownSeconds = 60f, NoTalents = true, Items = false }, DebugPlainBots = plain };   // the driving personalities alone (no talents, no items)
        var players = MinigameSimTests.MakePlayers(n);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
        g.Start(players, seed, false);
        var m = g.Model;
        float L = m.Length;
        var inputs = new Dictionary<int, PlayerInput>();
        var seen = new HashSet<(int, string, int)>();
        int overtakes = 0, crashes = 0, entries = 0, samples = 0, trains = 0, openTrains = 0;
        var taken = new HashSet<(int, int, string)>();
        var lastRoute = players.ToDictionary(p => p.PlayerId, _ => "");
        var onRoute = players.ToDictionary(p => p.PlayerId, _ => 0);
        double devSum = 0, devSq = 0, devAbs = 0; int devN = 0;
        var info = new RallyKartInfo[n];
        for (int tick = 0; tick < 400 * 60 && !g.IsFinished; tick++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
                if (seen.Add((e.T, e.K, e.P))) { if (e.K == "overtake") overtakes++; else if (e.K is "crash" or "fell") crashes++; }
            for (int i = 0; i < n; i++)
            {
                var k = info[i] = g.GetKart(players[i].PlayerId);
                // a shortcut counts as taken after 1.5 s on it (brushing its mouth does not count)
                if (k.Route != lastRoute[k.PlayerId]) onRoute[k.PlayerId] = 0;
                if (k.Route != "" && ++onRoute[k.PlayerId] == 90 && taken.Add((k.PlayerId, k.LapsDone, k.Route))) entries++;
                lastRoute[k.PlayerId] = k.Route;
            }
            if (tick < 8 * 60 || tick % 10 != 0) continue;
            for (int i = 0; i < n; i++)
            {
                var a = info[i];
                if (a.Finished || a.State is not ("drive" or "drift") || a.Route != "" || !a.Grounded || a.Speed < 5f) continue;
                samples++;
                if (MathF.Abs(m.LineCurvature(a.S)) < 1f / 200f)
                {
                    double dv = a.D - m.LineOffset(a.S);
                    devSum += dv; devSq += dv * dv; devAbs += Math.Abs(dv); devN++;
                }
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    var b = info[j];
                    if (b.Finished || b.State is not ("drive" or "drift" or "air") || b.Route != "") continue;
                    float ds = b.S - a.S; ds -= MathF.Round(ds / L) * L;
                    if (ds > 0f && ds <= 10f && MathF.Abs(b.D - a.D) < 1f) { trains++; if (m.LineBand(a.S).Free >= 1f) openTrains++; break; }
                }
            }
        }
        var fr = (RallyFrame)g.Snapshot();
        var fin = fr.K.Where(k => k.Ft > 0).Select(k => (double)k.Ft).ToList();
        double mean = fin.Count > 0 ? fin.Average() : 0, sd = fin.Count > 1 ? Math.Sqrt(fin.Sum(x => (x - mean) * (x - mean)) / fin.Count) : 0;
        int kartLaps = players.Sum(p => g.GetKart(p.PlayerId).LapsDone);
        int routes = Math.Max(1, g.Pieces.Count - 1);
        // fork split: per shortcut and lap, 4 p (1 - p) of the share p of the field that took it (1 = half and half, 0 = all the same way)
        var forks = Enumerable.Range(0, laps).SelectMany(l => g.Pieces.Skip(1).Select(pc => (l, pc.RouteId))).ToList();
        double split = forks.Count == 0 ? 0 : forks.Average(f => { double p = taken.Count(x => x.Item2 == f.l && x.Item3 == f.RouteId) / (double)n; return 4 * p * (1 - p); });
        if (Environment.GetEnvironmentVariable("BOT_DIVERSITY_ROUTES") is { Length: > 0 } rp) foreach (var f in forks) File.AppendAllText(rp, $"ROUTE {trackId} {skill} lap {f.l} {f.RouteId}: {taken.Count(x => x.Item2 == f.l && x.Item3 == f.RouteId)}/{n} risk {g.Pieces.First(pc => pc.RouteId == f.RouteId).Route!.Risk:F2}\n");
        double latMean = devN > 0 ? devSum / devN : 0;
        return new RallyStats(trackId, skill, seed, plain, devN > 0 ? Math.Sqrt(devSq / devN - latMean * latMean) : 0, devN > 0 ? devAbs / devN : 0,
            samples > 0 ? (double)trains / samples : 0, samples > 0 ? (double)openTrains / samples : 0, g.Pieces.Count > 1 ? (double)entries / Math.Max(1, kartLaps * routes) : 0, split,
            (double)overtakes / Math.Max(1, kartLaps), (double)crashes / Math.Max(1, kartLaps), sd, fin.Count, n);
    }

    internal static PopStats MeasurePop(int n, BotSkill skill, int seed, bool plain, int seconds = 120)
    {
        var mt = new PopBotsTests.Match(n, seed) { Skill = skill };
        var g = mt.G;
        g.DebugPlainBots = plain;
        double near = 0, pair = 0, cells = 0; int cellN = 0; int nearN = 0, pairN = 0, convoy = 0, conN = 0;
        double topShare = 0, distinct = 0; int tSamples = 0, hunting = 0, goalN = 0;
        var goals = new Dictionary<string, int>();
        for (int t = 0; t < seconds * 60 && !g.IsFinished; t++)
        {
            mt.Step();
            if (t < 6 * 60 || t % 15 != 0) continue;
            var ks = mt.Players.Select(p => g.GetKart(p.PlayerId)).Where(k => k.State is "drive" or "drift" or "air").ToList();
            // coverage: distinct 10 m cells occupied, as a share of the karts (1 = every kart in its own cell)
            if (ks.Count > 1) { cells += (double)ks.Select(k => ((int)MathF.Floor(k.X / 10f), (int)MathF.Floor(k.Z / 10f))).Distinct().Count() / ks.Count; cellN++; }
            for (int a = 0; a < ks.Count; a++)
            {
                float best = float.MaxValue;
                for (int b = 0; b < ks.Count; b++)
                {
                    if (a == b) continue;
                    float dx = ks[b].X - ks[a].X, dz = ks[b].Z - ks[a].Z, d = MathF.Sqrt(dx * dx + dz * dz);
                    best = MathF.Min(best, d);
                    if (b > a) { pair += d; pairN++; }
                }
                if (best < float.MaxValue) { near += best; nearN++; }
                // convoy: another kart 1..8 m ahead along my heading, within 2.5 m of my line, both moving and heading within 30 degrees, that I am not hunting
                var k = ks[a];
                if (k.Speed < 4f) continue;
                conN++;
                float fx = MathF.Sin(k.Heading), fz = -MathF.Cos(k.Heading);
                for (int b = 0; b < ks.Count; b++)
                {
                    if (a == b || ks[b].Speed < 4f || g.BotDebug(k.PlayerId).Target == ks[b].PlayerId) continue;
                    float dx = ks[b].X - k.X, dz = ks[b].Z - k.Z, along = dx * fx + dz * fz, side = MathF.Abs(dx * -fz + dz * fx);
                    if (along > 1f && along < 8f && side < 2.5f && MathF.Cos(ks[b].Heading - k.Heading) > 0.866f) { convoy++; break; }
                }
            }
            var targets = new Dictionary<int, int>(); int hunters = 0;
            foreach (var p in mt.Players)
            {
                if (g.GetKart(p.PlayerId).State is not ("drive" or "drift" or "air")) continue;
                var (goal, target) = g.BotDebug(p.PlayerId);
                goalN++; goals[goal] = goals.GetValueOrDefault(goal) + 1;
                if (target < 0) continue;
                hunters++; hunting++;
                targets[target] = targets.GetValueOrDefault(target) + 1;
            }
            if (hunters >= 2) { topShare += (double)targets.Values.Max() / hunters; distinct += targets.Count; tSamples++; }
        }
        string gs = string.Join(" ", goals.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}:{100.0 * kv.Value / Math.Max(1, goalN):F0}%"));
        return new PopStats(skill, seed, plain, mt.Pops / (mt.Ticks / 3600.0), nearN > 0 ? near / nearN : 0, pairN > 0 ? pair / pairN : 0, conN > 0 ? (double)convoy / conN : 0, cellN > 0 ? cells / cellN : 0,
            tSamples > 0 ? topShare / tSamples : 0, tSamples > 0 ? distinct / tSamples : 0, goalN > 0 ? (double)hunting / goalN : 0, gs);
    }

    [Fact]
    public void Bot_diversity_report()
    {
        // BOT_DIVERSITY_SEEDS: comma-separated seeds (default one seed per game, to keep the suite quick)
        var seeds = (Environment.GetEnvironmentVariable("BOT_DIVERSITY_SEEDS") ?? "11").Split(',').Select(int.Parse).ToArray();
        var sb = new StringBuilder();
        var rally = new List<RallyStats>();
        foreach (bool plain in new[] { true, false })
            foreach (var track in RallyTracks.Ids)
                foreach (var skill in new[] { BotSkill.Normal, BotSkill.Hard })
                    foreach (int seed in seeds)
                        rally.Add(MeasureRally(track, 12, skill, seed, plain, track == RallyTracks.ToylandId ? 4 : 2));     // two Toyland laps last under a minute at rally pace
        foreach (var r in rally) sb.AppendLine(r.ToString());
        foreach (var grp in rally.GroupBy(r => (r.Plain, r.Track)))
        {
            var g = grp.ToList();
            sb.AppendLine($"rally {(grp.Key.Plain ? "plain" : "pers."),-6} {grp.Key.Track,-20} mean: lateral sd {g.Average(r => r.LatStd):F2} m, mean |off line| {g.Average(r => r.MeanAbsDev):F2} m, train {g.Average(r => r.Train) * 100:F1} % (open road {g.Average(r => r.OpenTrain) * 100:F1} %), " +
                $"shortcuts {g.Average(r => r.ShortcutShare) * 100:F0} % (fork split {g.Average(r => r.ForkSplit):F2}), overtakes/kart-lap {g.Average(r => r.OvertakesPerLap):F2}, crashes+falls/kart-lap {g.Average(r => r.CrashesPerLap):F2}, finish sd {g.Average(r => r.FinishStd):F1} s");
        }
        var pop = new List<PopStats>();
        foreach (bool plain in new[] { true, false })
            foreach (var skill in new[] { BotSkill.Normal, BotSkill.Hard })
                foreach (int seed in seeds)
                    pop.Add(MeasurePop(12, skill, seed + 1, plain));
        foreach (var p in pop) sb.AppendLine(p.ToString());
        foreach (var grp in pop.GroupBy(p => p.Plain))
        {
            var g = grp.ToList();
            sb.AppendLine($"pop   {(grp.Key ? "plain" : "pers."),-6} mean: pops/min {g.Average(p => p.PopsPerMin):F1}, nearest rival {g.Average(p => p.NearestMean):F1} m, pair distance {g.Average(p => p.PairMean):F1} m, convoy {g.Average(p => p.Convoy) * 100:F1} %, cells {g.Average(p => p.Cells) * 100:F0} %, " +
                $"top target share {g.Average(p => p.TopTargetShare) * 100:F0} %, distinct targets {g.Average(p => p.DistinctTargets):F2}, hunting {g.Average(p => p.HuntShare) * 100:F0} %");
        }
        _out.WriteLine(sb.ToString());
        if (Environment.GetEnvironmentVariable("BOT_DIVERSITY") is { Length: > 0 } path) File.WriteAllText(path, sb.ToString());

        Assert.All(rally, r => Assert.True(r.Finished >= r.N - 1, r.ToString()));
        double TrainOf(bool plain) => rally.Where(r => r.Plain == plain).Average(r => r.Train);
        // 0.65: since Santa's Workshop Run's shortcuts stopped running through the tunnel rock, its personality field no longer crashes apart
        // there (crashes + falls 0.96 -> about 0.1 per kart-lap), so it stays together a little more (train 10.9 % -> 12 to 14 %, moving by a
        // couple of points with any small change to the shortcuts); Toyland Circuit is unchanged
        // at rally pace the cars' top speeds are closer together (42.5 to 50.5 m/s, 19 %, against 22 to 30 m/s, 36 %, at the old pace: the class
        // balance), so a field strings out less and Toyland Circuit (one narrow road, no forks) runs nose to tail more: the personalities must still
        // break up the trains on every track, and Santa's Workshop Run (the race track) stays under a quarter
        double TrainOn(bool plain, string track) => rally.Where(r => r.Plain == plain && r.Track == track).Average(r => r.Train);
        foreach (var track in RallyTracks.Ids)
            Assert.True(TrainOn(false, track) < TrainOn(true, track) * 0.85, $"{track}: train index {TrainOn(false, track):P1} (plain {TrainOn(true, track):P1})");
        Assert.True(TrainOn(false, RallyTracks.DefaultId) < 0.25 && TrainOn(false, RallyTracks.DefaultId) < TrainOn(true, RallyTracks.DefaultId) * 0.7, $"train index {TrainOn(false, RallyTracks.DefaultId):P1} (plain {TrainOn(true, RallyTracks.DefaultId):P1})");
        Assert.True(rally.Where(r => !r.Plain).Average(r => r.LatStd) > rally.Where(r => r.Plain).Average(r => r.LatStd), "the personalities spread the bots across the road");
        var forks = rally.Where(r => !r.Plain && r.ShortcutShare > 0).ToList();
        if (forks.Count > 0) Assert.True(forks.Average(r => r.ForkSplit) > 0.3, "the field splits at the forks");
        double TopOf(bool plain) => pop.Where(p => p.Plain == plain).Average(p => p.TopTargetShare);
        Assert.True(TopOf(false) < TopOf(true), $"hunters share out their targets ({TopOf(false):P0} vs plain {TopOf(true):P0})");
        Assert.True(pop.Where(p => !p.Plain).Average(p => p.PopsPerMin) > 0.5 * pop.Where(p => p.Plain).Average(p => p.PopsPerMin), "the battles still have action");
    }

    [Fact]
    public void Personalities_are_deterministic_per_seed_and_differ_between_bots_and_seeds()
    {
        string RallyRun(int seed)
        {
            var g = new JingleRally { Options = new RallyOptions { Laps = 1, TrackId = RallyTracks.DefaultId } };
            var players = MinigameSimTests.MakePlayers(8);
            var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
            g.Start(players, seed, false);
            var inputs = new Dictionary<int, PlayerInput>();
            for (int t = 0; t < 25 * 60; t++) { foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal); g.Tick(inputs); }
            return string.Join(";", players.Select(p => { var k = g.GetKart(p.PlayerId); return $"{k.X:F4},{k.Z:F4},{k.Place}"; }));
        }
        string PopRun(int seed)
        {
            var m = new PopBotsTests.Match(8, seed) { Skill = BotSkill.Normal };
            m.Run(25 * 60);
            return string.Join(";", m.Players.Select(p => { var k = m.G.GetKart(p.PlayerId); return $"{k.X:F4},{k.Z:F4},{k.Balloons}"; }));
        }
        Assert.Equal(RallyRun(5), RallyRun(5));
        Assert.Equal(PopRun(5), PopRun(5));

        var a = new JingleRally(); a.Start(MinigameSimTests.MakePlayers(12), 5, false);
        var b = new JingleRally(); b.Start(MinigameSimTests.MakePlayers(12), 6, false);
        var ta = MinigameSimTests.MakePlayers(12).Select(p => a.BotTraits(p.PlayerId)).ToList();
        var tb = MinigameSimTests.MakePlayers(12).Select(p => b.BotTraits(p.PlayerId)).ToList();
        Assert.True(ta.Select(t => MathF.Round(t.Line, 2)).Distinct().Count() >= 10, "every bot its own lane");
        Assert.Contains(ta, t => t.Line < -0.3f); Assert.Contains(ta, t => t.Line > 0.3f);
        Assert.NotEqual(ta[0], tb[0]);
        var pop = new JinglePop(); pop.Start(MinigameSimTests.MakePlayers(12), 5, false);
        Assert.True(MinigameSimTests.MakePlayers(12).Select(p => pop.BotTraits(p.PlayerId).Style).Distinct().Count() >= 3, "a mix of styles");
    }
}
