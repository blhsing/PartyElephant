using System.Text;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>
/// Bot race harness for track design (opt-in, it takes minutes). Set <c>RALLY_HARNESS</c> to the report file to write, optionally
/// <c>RALLY_TRACK</c> (track JSON file, default: the embedded Toyland Circuit), <c>RALLY_VARIANT</c> (plain | mirror), <c>RALLY_COUNTS</c>
/// (default "1,12,36"), <c>RALLY_SEEDS</c> (default 1). Run: <c>RALLY_HARNESS=out.txt dotnet test tests/PartyElephant.Tests --filter RallyHarness</c>.
/// The report lists, per bot level and field size: lap times, stalls (no progress for 1 s or more, with the distance along the lap), wall hits
/// per lap and where, falls and where, jump success over the ravines, and the finish order.
/// </summary>
public class RallyHarness
{
    private sealed record Stall(int Kart, float Seconds, float At, string Cause);

    [Fact]
    public void Bot_race_report()
    {
        string? outPath = Environment.GetEnvironmentVariable("RALLY_HARNESS");
        if (string.IsNullOrEmpty(outPath)) return;     // opt-in
        string? trackPath = Environment.GetEnvironmentVariable("RALLY_TRACK");
        var track = trackPath == "greybox" ? ToylandCircuit.Create() : string.IsNullOrEmpty(trackPath) ? ToylandCircuitData.Load() : RallyTrackLoader.Load(File.ReadAllText(trackPath));
        bool mirror = Environment.GetEnvironmentVariable("RALLY_VARIANT") == "mirror";
        var counts = (Environment.GetEnvironmentVariable("RALLY_COUNTS") ?? "1,12,36").Split(',').Select(int.Parse).ToArray();
        int seeds = int.Parse(Environment.GetEnvironmentVariable("RALLY_SEEDS") ?? "1");
        var sb = new StringBuilder();
        var model0 = new RallyTrackModel(mirror ? track.Mirrored() : track);
        sb.AppendLine($"track {track.Id}{(mirror ? " (mirrored)" : "")}: lap {model0.Length:F0} m, {track.Points.Length} points, {track.Sections.Length} sections");
        foreach (var s in track.Sections) sb.AppendLine($"  section {s.Id}: from {model0.SAtU(s.U0):F0} m to {(s.U1 >= track.Points.Length ? model0.Length : model0.SAtU(s.U1)):F0} m");
        foreach (var g in track.Gaps) sb.AppendLine($"  gap u {g.U0}-{g.U1}: {model0.SAtU(g.U0):F0} m to {model0.SAtU(g.U1):F0} m");
        foreach (var skill in new[] { BotSkill.Easy, BotSkill.Normal, BotSkill.Hard, BotSkill.Expert })
            foreach (int n in counts)
                for (int seed = 1; seed <= seeds; seed++)
                    Report(sb, track, mirror, n, skill, 100 * seed + n);
        File.WriteAllText(outPath, sb.ToString());
    }

    private static void Report(StringBuilder sb, RallyTrack track, bool mirror, int n, BotSkill skill, int seed)
    {
        const int laps = 3;
        var g = new JingleRally { Options = new RallyOptions { Laps = laps, Track = track, Mirrored = mirror, FinishCountdownSeconds = 150f, LastKartSeconds = 150f } };
        var players = MinigameSimTests.MakePlayers(n);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
        g.Start(players, seed, false);
        var m = g.Model;
        float len = m.Length;
        var inputs = new Dictionary<int, PlayerInput>();
        var lapT = players.ToDictionary(p => p.PlayerId, _ => new List<double>());
        var lastLaps = new int[n]; var lastLapTick = new int[n];
        var lastProg = Enumerable.Repeat(-1e6f, n).ToArray(); var stallStart = new int[n]; var stallAt = new float[n];
        var stalls = new List<Stall>();
        var crashes = new List<(int Kart, float At, float V)>(); var falls = new List<(int Kart, float At)>();
        int jumps = 0; var seen = new HashSet<(int, string, int)>();
        int tick = 0;
        float Loc(int pid) { var k = g.GetKart(pid); float p = k.Progress % len; return p < 0 ? p + len : p; }
        for (; tick < 600 * 60 && !g.IsFinished; tick++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            for (int i = 0; i < n; i++)
            {
                int pid = players[i].PlayerId; var k = g.GetKart(pid);
                if (k.LapsDone > lastLaps[i]) { lapT[pid].Add((tick - lastLapTick[i]) / 60.0); lastLapTick[i] = tick; lastLaps[i] = k.LapsDone; }
                if (k.Progress > lastProg[i] + 0.05f || k.Finished) { Close(i, tick, k.State); lastProg[i] = MathF.Max(lastProg[i], k.Progress); stallStart[i] = tick; stallAt[i] = Loc(pid); }
            }
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
            {
                if (!seen.Add((e.T, e.K, e.P)) || e.P < 0) continue;
                if (e.K == "crash") crashes.Add((e.P, Loc(e.P), e.V ?? 0));
                else if (e.K == "fell") falls.Add((e.P, Loc(e.P)));
                else if (e.K == "jump" && (e.V ?? 0) > 0.3f) jumps++;
            }
            void Close(int i, int now, string state)
            {
                float secs = (now - stallStart[i]) / 60f;
                if (secs >= 1f && stallStart[i] > 0 && lastLaps[i] < laps) stalls.Add(new Stall(i, secs, stallAt[i], state));
            }
        }
        var fr = (RallyFrame)g.Snapshot();
        sb.AppendLine();
        sb.AppendLine($"== {skill} x{n} (seed {seed}): finished={g.IsFinished}, race time {tick / 60.0:F1} s");
        var all = lapT.Values.Where(l => l.Count > 0).ToList();
        for (int lap = 0; lap < laps; lap++)
        {
            var v = all.Where(l => l.Count > lap).Select(l => l[lap]).ToList();
            if (v.Count > 0) sb.AppendLine($"  lap {lap + 1}: min {v.Min():F1}  median {v.OrderBy(x => x).ElementAt(v.Count / 2):F1}  max {v.Max():F1}  (karts {v.Count})");
        }
        var fin = fr.K.Count(k => k.Ft > 0);
        var best = fr.K.Where(k => k.Ft > 0).Select(k => k.Ft).DefaultIfEmpty(0).Min();
        var med = fr.K.Where(k => k.Ft > 0).Select(k => k.Ft).OrderBy(x => x).ToList();
        sb.AppendLine($"  finished {fin}/{n}; first finish {best:F1} s ({best / laps:F1} s/lap); median finish {(med.Count > 0 ? med[med.Count / 2] : 0):F1} s; laps2+3 mean (all karts) {all.Where(l => l.Count >= 3).SelectMany(l => l.Skip(1)).DefaultIfEmpty(0).Average():F1} s");
        var order = fr.K.OrderBy(k => k.Pl).Take(5).Select(k => $"#{k.Id}={k.Ft:F1}");
        sb.AppendLine($"  finish order (top 5): {string.Join(" ", order)}");
        var big = stalls.Where(s => s.Seconds >= 2f).OrderByDescending(s => s.Seconds).Take(8).ToList();
        float worst = stalls.Select(s => s.Seconds).DefaultIfEmpty(0).Max();
        sb.AppendLine($"  stalls >=1 s: {stalls.Count} (worst {worst:F1} s); >=2 s: " + (big.Count == 0 ? "none" : string.Join("; ", big.Select(s => $"{s.Seconds:F1}s at {s.At:F0} m [{s.Cause}] kart {s.Kart}"))));
        int lapsRun = Math.Max(1, all.Sum(l => l.Count));
        sb.AppendLine($"  wall crashes (impact>=9): {crashes.Count} = {(double)crashes.Count / lapsRun:F2} per kart-lap; {Hist(crashes.Select(c => c.At), len)}");
        sb.AppendLine($"  falls: {falls.Count} = {(double)falls.Count / lapsRun:F2} per kart-lap; {Hist(falls.Select(c => c.At), len)}");
        var gapWin = track.Gaps.Select(gp => (a: m.RelToStart(m.SAtU(gp.U0)) - 30, b: m.RelToStart(m.SAtU(gp.U1)) + 40)).ToList();
        int jumpFalls = falls.Count(f => { float rel = f.At; return gapWin.Any(w => rel >= w.a && rel <= w.b); });
        sb.AppendLine($"  jumps landed {jumps}, falls near a gap {jumpFalls}: success {(jumps + jumpFalls > 0 ? 100.0 * jumps / (jumps + jumpFalls) : 0):F0} %");
        sb.AppendLine("  (locations are metres from the start line, lap start = 0)");
        string Hist(IEnumerable<float> at, float L)
        {
            var bins = at.Select(a => (int)(a / 50f)).GroupBy(b => b).OrderBy(b => b.Key).Select(b => $"{b.Key * 50}-{b.Key * 50 + 50}:{b.Count()}");
            return string.Join(" ", bins);
        }
    }
}
