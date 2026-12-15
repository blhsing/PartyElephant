// Track tool for Jingle Rally designers.
//   dotnet run -c Release --project tools/rally_check -- check <track.json|id>            validate; print every problem, or the summary
//   dotnet run -c Release --project tools/rally_check -- dump  <track.json|id> <out.json> sample table for tools/rally_map/render_map.py
//   dotnet run -c Release --project tools/rally_check -- sim   <track.json|id> [laps=3] [counts=1,12,36] [skills=easy,normal,hard,expert] [mirror]
//   dotnet run -c Release --project tools/rally_check -- routes <track.json|id>           forced-route laps: measured time saving per shortcut and skill
// <id> is a built-in track id (santa-workshop-run, toyland-circuit).
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

if (args.Length < 2) { Console.WriteLine("usage: rally_check check|dump|sim|routes <track.json|id> ..."); return 2; }
string cmd = args[0];
RallyTrack Load(string a, out IReadOnlyList<string> errors)
{
    errors = [];
    if (a == RallyDemoTrack.Id) { var d = RallyDemoTrack.Create(); errors = RallyTrackValidator.Validate(d); return d; }
    if (RallyTracks.IsKnown(a)) return RallyTracks.Get(a);
    string json = File.ReadAllText(a);
    if (!RallyTrackLoader.TryLoad(json, out var t, out errors))
    {
        // still return the parsed track so tools can show the geometry
        return System.Text.Json.JsonSerializer.Deserialize<RallyTrack>(json, RallyTrackLoader.ReadOptions) ?? new RallyTrack();
    }
    return t!;
}

var track = Load(args[1], out var errs);
if (cmd == "check")
{
    if (errs.Count > 0) { Console.WriteLine($"{errs.Count} problem(s):"); foreach (var e in errs) Console.WriteLine("  " + e); return 1; }
    var m = new RallyTrackModel(track);
    // rule 28 (docs/RALLY_TRACK.md): no ghost prop on drivable ground, no loose prop inside a fixed solid
    var ghosts = RallyLooseProps.Ghosts(m);
    if (ghosts.Count > 0) { Console.WriteLine($"{ghosts.Count} ghost prop(s):"); foreach (var e in ghosts) Console.WriteLine("  " + e); return 1; }
    Console.WriteLine($"OK  {track.Id}: lap {m.Length:F0} m, {track.Points.Length} points, {track.Sections.Length} sections, {track.Routes.Length} shortcuts, {track.Elements.Length} elements, {track.Landmarks.Length} landmarks");
    foreach (var s in track.Sections) Console.WriteLine($"  section {s.Id,-16} {m.SAtU(s.U0):F0}..{(s.U1 >= track.Points.Length ? m.Length : m.SAtU(s.U1)):F0} m  (from the finish line: {m.RelToStart(m.SAtU(s.U0)):F0})  ceiling {s.Ceiling}");
    foreach (var p in m.Pieces.Skip(1))
    {
        var (sk, sl) = RallyTiming.Estimate(m, p);
        Console.WriteLine($"  route {p.RouteId,-14} {p.Length:F0} m replaces {p.ToS - p.FromS:F0} m (rel {p.FromRel:F0}); est. skilled {sk.Route:F1} s vs main {sk.Main:F1} s = gain {sk.Gain:F1} s; sloppy gain {sl.Gain:F1} s; risk {p.Route!.Risk}");
    }
    return 0;
}
if (errs.Count > 0) { Console.WriteLine("(the track has validation problems; run `check`)"); foreach (var e in errs.Take(5)) Console.WriteLine("  " + e); }
if (cmd == "dump") { Dump(track, args[2]); return 0; }
if (cmd == "json") { File.WriteAllText(args[2], RallyTrackLoader.ToJson(track)); return 0; }
if (cmd == "sim") return Sim(track, args);
if (cmd == "routes") return Routes(track);
if (cmd == "classes") return Classes(track, args);
return 2;

static void Dump(RallyTrack t, string path)
{
    var m = new RallyTrackModel(t);
    object Piece(RallyTrackModel p)
    {
        var secs = p.Data.Sections.Select(s => new { s.Id, s.NameEn, s.NameZh, s0 = p.SAtU(s.U0), s1 = s.U1 >= p.Data.Points.Length - (p.IsOpen ? 1 : 0) - 1e-4f ? p.Length : p.SAtU(s.U1), s.Ceiling, s.Lights, surface = s.Surface.ToString() }).ToArray();
        var gaps = p.Data.Gaps.Select(g => new { s0 = p.SAtU(g.U0), s1 = p.SAtU(g.U1) }).ToArray();
        var ramps = p.Data.Ramps.Select(r => new { s0 = p.SAtU(r.U0), s1 = p.SAtU(r.U1), r.Pitch }).ToArray();
        var zones = p.Data.SurfaceZones.Select(z => new { s0 = p.SAtU(z.U0), s1 = p.SAtU(z.U1), surface = z.Surface.ToString(), z.LatMin, z.LatMax }).ToArray();
        var els = p.Elements.Select(e => new { e.Data.Kind, e.Data.Id, s0 = e.S0, s1 = e.S1, x = e.CenterX, z = e.CenterZ, y = e.CenterY, e.Radius, e.Length, e.LatMin, e.LatMax }).ToArray();
        var cps = p.Data.Checkpoints.Select(c => p.SAtU(c.U)).ToArray();
        return new
        {
            id = p.RouteId, length = p.Length, fromS = p.FromS, toS = p.ToS, open = p.IsOpen,
            x = p.X.Select(v => MathF.Round(v, 2)), y = p.Y.Select(v => MathF.Round(v, 2)), z = p.Z.Select(v => MathF.Round(v, 2)),
            half = p.Half.Select(v => MathF.Round(v, 2)), s = p.S.Select(v => MathF.Round(v, 2)), u = p.U.Select(v => MathF.Round(v, 3)),
            sections = secs, gaps, ramps, zones, elements = els, checkpoints = cps,
            risk = p.Route?.Risk ?? 0, nameEn = p.Route?.NameEn ?? "", nameZh = p.Route?.NameZh ?? "", kind = p.Route?.Kind ?? "",
            dressing = p.Data.Sections.Select((s, i) => new { sec = i, d = s.Dressing.Select(x => x.Kind).ToArray() }).Where(x => x.d.Length > 0).ToArray(),
        };
    }
    var doc = new
    {
        id = t.Id, nameEn = t.NameEn, nameZh = t.NameZh, length = m.Length, startS = m.StartS,
        pieces = m.Pieces.Select(Piece).ToArray(),
        landmarks = t.Landmarks.Select(l => new { l.Id, l.Kind, l.X, l.Y, l.Z, l.Heading, l.Height, l.Note }).ToArray(),
        routes = t.Routes.Select(r => new { r.Id, r.NameEn, r.NameZh, r.FromU, r.ToU, r.Risk, r.Kind, r.Sign, r.GainMin, r.GainMax }).ToArray(),
    };
    File.WriteAllText(path, JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = false, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    Console.WriteLine($"wrote {path}");
}

static int Sim(RallyTrack track, string[] a)
{
    int laps = a.Length > 2 && int.TryParse(a[2], out var l) ? l : 3;
    var counts = (a.Length > 3 ? a[3] : "1,12,36").Split(',').Select(int.Parse).ToArray();
    var skills = (a.Length > 4 ? a[4] : "easy,normal,hard,expert").Split(',').Select(s => Enum.Parse<BotSkill>(s, true)).ToArray();
    bool mirror = a.Contains("mirror");
    var sb = new StringBuilder();
    foreach (var skill in skills)
        foreach (int n in counts)
        {
            Report(sb, track, mirror, n, skill, laps, 100 + n, null);
            Console.Write(sb.ToString()); sb.Clear();
        }
    return 0;
}

// classes LAPS N SKILLS RACES: N bots (a multiple of the six cars, each car fielded equally and the grid rotated every race), RACES races per
// skill with items and talents as in a normal game (RALLY_ITEMS / RALLY_TALENTS as for sim): per car the win share, mean place, median race
// time, best lap and falls per kart-lap
static int Classes(RallyTrack track, string[] a)
{
    int laps = a.Length > 2 && int.TryParse(a[2], out var l) ? l : 3;
    int n = a.Length > 3 ? int.Parse(a[3]) : 12;
    var skills = (a.Length > 4 ? a[4] : "easy,normal,hard,expert").Split(',').Select(s => Enum.Parse<BotSkill>(s, true)).ToArray();
    int races = a.Length > 5 ? int.Parse(a[5]) : 6;
    int nc = RallyCars.All.Count;
    foreach (var skill in skills)
    {
        var wins = new int[nc]; var ranks = new List<int>[nc]; var times = new List<double>[nc]; var laps1 = new List<double>[nc]; var fallsC = new int[nc]; var lapsC = new int[nc];
        for (int c = 0; c < nc; c++) { ranks[c] = new(); times[c] = new(); laps1[c] = new(); }
        var raceTimes = new List<double>(); var firstTimes = new List<double>(); var lastTimes = new List<double>(); int dnf = 0;
        for (int r = 0; r < races; r++)
        {
            int seed = 500 + r * 7;
            var players = Enumerable.Range(0, n).Select(i => new MinigamePlayer(100 + i * 3, i, $"Bot{i}", $"av{i}", true)).ToList();
            var cars = players.Select((p, i) => (p.PlayerId, RallyCars.All[(i + r) % nc].Id)).ToDictionary(x => x.PlayerId, x => x.Id);
            var g = new JingleRally { Options = new RallyOptions { Laps = laps, Track = track, FinishCountdownSeconds = 150f, Cars = cars, Items = Environment.GetEnvironmentVariable("RALLY_ITEMS") != "0", NoTalents = Environment.GetEnvironmentVariable("RALLY_TALENTS") == "0" } };
            var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
            g.Start(players, seed, false);
            var inputs = new Dictionary<int, PlayerInput>();
            var lastLaps = new int[n]; var lastLapTick = new int[n];
            var seen = new HashSet<(int, string, int)>();
            int tick = 0;
            for (; tick < 900 * 60 && !g.IsFinished; tick++)
            {
                foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
                g.Tick(inputs);
                for (int i = 0; i < n; i++)
                {
                    var k = g.GetKart(players[i].PlayerId);
                    if (k.LapsDone > lastLaps[i]) { int ci = RallyCars.All.ToList().FindIndex(c => c.Id == cars[players[i].PlayerId]); laps1[ci].Add((tick - lastLapTick[i]) / 60.0); lapsC[ci]++; lastLapTick[i] = tick; lastLaps[i] = k.LapsDone; }
                }
                foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
                {
                    if (e.K != "fell" || e.P < 0 || !seen.Add((e.T, e.K, e.P))) continue;
                    int ci = RallyCars.All.ToList().FindIndex(c => c.Id == cars[e.P]); fallsC[ci]++;
                }
            }
            var fr = (RallyFrame)g.Snapshot();
            var finishers = fr.K.Where(k => k.Ft > 0).OrderBy(k => k.Ft).ToList();
            dnf += n - finishers.Count;
            if (finishers.Count > 0) { firstTimes.Add(finishers[0].Ft); lastTimes.Add(finishers[^1].Ft); raceTimes.Add(finishers[finishers.Count / 2].Ft); }
            for (int i = 0; i < finishers.Count; i++)
            {
                int ci = RallyCars.All.ToList().FindIndex(c => c.Id == cars[finishers[i].Id]);
                ranks[ci].Add(i + 1); times[ci].Add(finishers[i].Ft);
                if (i == 0) wins[ci]++;
            }
        }
        double Med(List<double> v) => v.Count == 0 ? double.NaN : v.OrderBy(x => x).ElementAt(v.Count / 2);
        Console.WriteLine($"== {skill} x{n}, {races} races, {laps} laps: race (median finisher) {Med(raceTimes) / 60:F2} min, winner {Med(firstTimes) / 60:F2} min, last {Med(lastTimes) / 60:F2} min, dnf {dnf}");
        for (int c = 0; c < nc; c++)
            Console.WriteLine($"  {RallyCars.All[c].Id,-12} wins {wins[c],2} ({100.0 * wins[c] / races,3:F0}%)  mean place {(ranks[c].Count > 0 ? ranks[c].Average() : 0),5:F2}  median race {Med(times[c]),6:F1} s  median lap {Med(laps1[c]),5:F1} s  best lap {(laps1[c].Count > 0 ? laps1[c].Min() : 0),5:F1} s  falls/kart-lap {(double)fallsC[c] / Math.Max(1, lapsC[c]):F3}");
    }
    return 0;
}

static int Routes(RallyTrack track)
{
    var m = new RallyTrackModel(track);
    Console.WriteLine($"{track.Id}: forced-route single-bot laps (Dasher, 2 laps; the second lap is timed), seconds");
    var ids = track.Routes.Select(r => r.Id).ToList();
    foreach (var skill in new[] { BotSkill.Easy, BotSkill.Normal, BotSkill.Hard, BotSkill.Expert })
    {
        double baseLap = ForcedLap(track, skill, new HashSet<string>(), 7);
        var sbl = new StringBuilder($"  {skill,-6} main only {baseLap:F2}");
        foreach (var id in ids)
        {
            double t = ForcedLap(track, skill, new HashSet<string> { id }, 7);
            sbl.Append($" | {id}: {t:F2} ({baseLap - t:+0.0;-0.0} s)");
        }
        Console.WriteLine(sbl);
    }
    return 0;
}

static double ForcedLap(RallyTrack track, BotSkill skill, IReadOnlySet<string> routes, int seed)
{
    var g = new JingleRally { Options = new RallyOptions { Laps = 3, Track = track, FinishCountdownSeconds = 100f, GhostSeconds = 0, Cars = new Dictionary<int, string> { [100] = "dasher" } }, DebugForceRoutes = routes };
    var players = new List<MinigamePlayer> { new(100, 0, "Bot", "av", true) };
    g.Start(players, seed, false);
    var rng = new Random(seed);
    var inputs = new Dictionary<int, PlayerInput>();
    var lapTick = new List<int>(); int lastLaps = 0;
    for (int tick = 0; tick < 600 * 60 && !g.IsFinished; tick++)
    {
        inputs[100] = g.BotInput(100, rng, skill);
        g.Tick(inputs);
        var k = g.GetKart(100);
        if (k.LapsDone > lastLaps) { lapTick.Add(tick); lastLaps = k.LapsDone; }
    }
    if (lapTick.Count < 2) return double.NaN;
    return (lapTick[1] - lapTick[0]) / 60.0;
}

static void Report(StringBuilder sb, RallyTrack track, bool mirror, int n, BotSkill skill, int laps, int seed, IReadOnlySet<string>? force)
{
    var g = new JingleRally { Options = new RallyOptions { Laps = laps, Track = track, Mirrored = mirror, FinishCountdownSeconds = 150f, Items = Environment.GetEnvironmentVariable("RALLY_ITEMS") != "0", NoTalents = Environment.GetEnvironmentVariable("RALLY_TALENTS") == "0" }, DebugForceRoutes = force };
    var players = Enumerable.Range(0, n).Select(i => new MinigamePlayer(100 + i * 3, i, $"Bot{i}", $"av{i}", true)).ToList();
    var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
    g.Start(players, seed, false);
    var m = g.Model; float len = m.Length;
    var inputs = new Dictionary<int, PlayerInput>();
    var lapT = players.ToDictionary(p => p.PlayerId, _ => new List<double>());
    var lastLaps = new int[n]; var lastLapTick = new int[n];
    var lastProg = Enumerable.Repeat(-1e6f, n).ToArray(); var stallStart = new int[n]; var stallAt = new float[n];
    var stalls = new List<(int Kart, float Sec, float At, string Cause)>();
    var falls = new List<(int Kart, float At, string Route)>(); int crashes = 0, flips = 0, hits = 0, critHits = 0, dodges = 0, jumps = 0, tricks = 0, pads = 0, rings = 0, roofs = 0, items = 0, gifts = 0, boostStrips = 0, slowStrips = 0;
    var routeEnter = new int[Math.Max(1, g.Pieces.Count)];
    var seen = new HashSet<(int, string, int)>();
    var perRouteLap = new Dictionary<string, List<double>>();
    var inRoute = new string[n]; var routeStartTick = new int[n];
    var sw = Stopwatch.StartNew(); long tickTicks = 0; int tick = 0;
    float Loc(int pid) { var k = g.GetKart(pid); float p = k.Progress % len; return p < 0 ? p + len : p; }
    // item box rows of the main loop (by distance from the line): a kart that crosses one with a free item slot has a chance, taken when it
    // gets an item within 0.5 s of being 3 m short of it
    var rows = g.ItemBoxes.Where(b => b.Piece == 0).Select(b => MathF.Round(m.Project(b.X, b.Z, -1).S)).Distinct().OrderBy(x => x).ToArray();
    var lastLoc = new float[n]; var freeBefore = new bool[n]; var rowDue = new int[n]; int rowChances = 0, rowHits = 0;
    for (; tick < 600 * 60 && !g.IsFinished; tick++)
    {
        foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
        if (Environment.GetEnvironmentVariable("RALLY_WATCH") is { } wv && int.Parse(wv) is var wi && tick % 30 == 0 && tick > 120 * 60) { var wk = g.GetKart(players[wi].PlayerId); Console.WriteLine($"  t={tick / 60.0:F1} ({wk.X:F1},{wk.Y:F1},{wk.Z:F1}) v={wk.Speed:F1} prog={wk.Progress:F0} S={wk.S:F0} D={wk.D:F1} st={wk.State} route=\"{wk.Route}\" fin={wk.Finished}"); }
        long t0 = Stopwatch.GetTimestamp();
        g.Tick(inputs);
        tickTicks += Stopwatch.GetTimestamp() - t0;
        for (int i = 0; i < n; i++)
        {
            int pid = players[i].PlayerId; var k = g.GetKart(pid);
            if (Environment.GetEnvironmentVariable("RALLY_WATCH2") is { } watchV && watchV.Split(',') is [var wp, var wa, var wb] && int.Parse(wp) == pid && tick >= float.Parse(wa) * 60 && tick <= float.Parse(wb) * 60 && tick % 4 == 0)
                Console.WriteLine($"  watch {pid} t={tick / 60.0:F2} S={k.S:F1} D={k.D:F1} Y={k.Y:F2} v={k.Speed:F1} fwd={k.Forward:F1} lat={k.Lateral:F1} {k.State} gr={k.Grounded} {k.Surface} drift={k.Drifting} boost={k.Boosting} route={k.Route} in={inputs[pid].StickX:F2},{inputs[pid].Buttons}");
            if (k.LapsDone > lastLaps[i]) { lapT[pid].Add((tick - lastLapTick[i]) / 60.0); lastLapTick[i] = tick; lastLaps[i] = k.LapsDone; }
            if (k.Progress > lastProg[i] + 0.05f || k.Finished)
            {
                float secs = (tick - stallStart[i]) / 60f;
                if (secs >= 1f && stallStart[i] > 0 && lastLaps[i] < laps) { stalls.Add((i, secs, stallAt[i], k.State)); if (secs >= 4f && Environment.GetEnvironmentVariable("RALLY_TRACE") != null) Console.WriteLine($"  stall: kart {pid} {secs:F1} s from t={stallStart[i] / 60.0:F1} at {stallAt[i]:F0} m"); }
                lastProg[i] = MathF.Max(lastProg[i], k.Progress); stallStart[i] = tick; stallAt[i] = Loc(pid);
            }
            if (k.State is "drive" or "drift" or "air" && !k.Finished && string.IsNullOrEmpty(k.Route) && tick > 60)
            {
                float a = lastLoc[i], b = k.S;
                if (b > a && b - a < 5f && rows.Any(r => r - 3f > a && r - 3f <= b)) { if (freeBefore[i]) { rowChances++; rowDue[i] = tick + 30; } }
            }
            lastLoc[i] = string.IsNullOrEmpty(k.Route) ? k.S : -1e6f;
            { var it = g.ItemsOf(pid); freeBefore[i] = it.Slot0 < 0 || it.Slot1 < 0; }      // the next tick's pickup happens before this check
            string rt = k.Route;
            if (rt != (inRoute[i] ?? "")) { if (!string.IsNullOrEmpty(inRoute[i])) { if (!perRouteLap.TryGetValue(inRoute[i], out var lst)) perRouteLap[inRoute[i]] = lst = new(); lst.Add((tick - routeStartTick[i]) / 60.0); } inRoute[i] = rt; routeStartTick[i] = tick; }
        }
        foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
        {
            if (!seen.Add((e.T, e.K, e.P)) || e.P < 0) continue;
            switch (e.K)
            {
                case "crash": crashes++; break;
                case "flip": flips++; break;
                case "fell": { var fk = g.GetKart(e.P); falls.Add((e.P, Loc(e.P), fk.Route)); if (Environment.GetEnvironmentVariable("RALLY_TRACE") != null) Console.WriteLine($"  fell: kart {e.P} t={tick / 60.0:F1}s at ({fk.X:F1},{fk.Y:F1},{fk.Z:F1}) v={fk.Speed:F1} prog={fk.Progress:F0} S={fk.S:F0} lap={fk.LapsDone} state={fk.State} route=\"{fk.Route}\" D={fk.Lateral:F1}"); break; }
                case "jump": if ((e.V ?? 0) > 0.3f) jumps++; break;
                case "hit": hits++; break;
                case "hazard": critHits++; break;
                case "dodge": dodges++; break;
                case "trick": tricks++; break;
                case "pad": pads++; break;
                case "ring": rings++; break;
                case "roof": roofs++; break;
                case "item": { items++; int ki = players.FindIndex(p => p.PlayerId == e.P); if (ki >= 0 && rowDue[ki] >= tick) { rowHits++; rowDue[ki] = 0; } break; }
                case "gift": gifts++; break;
                case "strip": if ((e.V ?? 0) == 1) boostStrips++; else slowStrips++; break;
                case "route": { int ix = (int)(e.V ?? 0); if (ix > 0 && ix < routeEnter.Length) routeEnter[ix]++; break; }
            }
        }
    }
    double msTick = sw.Elapsed.TotalMilliseconds; _ = msTick;
    double simMs = tickTicks * 1000.0 / Stopwatch.Frequency / Math.Max(1, tick);
    var fr = (RallyFrame)g.Snapshot();
    sb.AppendLine();
    sb.AppendLine($"== {skill} x{n} (seed {seed}){(mirror ? " mirrored" : "")}: finished={g.IsFinished}, race {tick / 60.0:F1} s, sim {simMs:F3} ms/tick");
    var all = lapT.Values.Where(x => x.Count > 0).ToList();
    for (int lap = 0; lap < laps; lap++)
    {
        var v = all.Where(x => x.Count > lap).Select(x => x[lap]).ToList();
        if (v.Count > 0) sb.AppendLine($"  lap {lap + 1}: min {v.Min():F1}  median {v.OrderBy(x => x).ElementAt(v.Count / 2):F1}  max {v.Max():F1}  (karts {v.Count})");
    }
    var fin = fr.K.Count(k => k.Ft > 0);
    var best = fr.K.Where(k => k.Ft > 0).Select(k => k.Ft).DefaultIfEmpty(0).Min();
    sb.AppendLine($"  finished {fin}/{n}; first finish {best:F1} s ({best / laps:F1} s/lap)");
    var big = stalls.Where(s => s.Sec >= 2f).OrderByDescending(s => s.Sec).Take(6).ToList();
    sb.AppendLine($"  stalls >=1 s: {stalls.Count} (worst {stalls.Select(s => s.Sec).DefaultIfEmpty(0).Max():F1} s); >=2 s: " + (big.Count == 0 ? "none" : string.Join("; ", big.Select(s => $"{s.Sec:F1}s at {s.At:F0} m [{s.Cause}] kart {s.Kart}"))));
    int lapsRun = Math.Max(1, all.Sum(x => x.Count));
    sb.AppendLine($"  crashes {crashes}, flips {flips}, falls {falls.Count} ({(double)falls.Count / lapsRun:F2}/kart-lap), hits {hits}, critter hits {critHits}, dodges {dodges}, jumps landed {jumps}, tricks {tricks}, pads {pads}, rings {rings}, roof bumps {roofs}");
    sb.AppendLine($"  item pickups {items} ({(double)items / lapsRun:F2}/kart-lap), gift boxes opened {gifts}, strips entered: boost {boostStrips} ({(double)boostStrips / lapsRun:F2}/kart-lap), slow {slowStrips} ({(double)slowStrips / lapsRun:F2}/kart-lap)");
    sb.AppendLine($"  box rows crossed with a free slot {rowChances}, an item from it {rowHits} ({100.0 * rowHits / Math.Max(1, rowChances):F0} %)");
    if (falls.Count > 0) sb.AppendLine("  falls at (m from line): " + string.Join(" ", falls.GroupBy(f => ((int)(f.At / 40f) * 40, f.Route)).OrderBy(x => x.Key.Item1).Select(x => $"{x.Key.Item1}{(x.Key.Item2 == "" ? "" : "/" + x.Key.Item2)}:{x.Count()}")));
    if (routeEnter.Length > 1) sb.AppendLine("  shortcut entries: " + string.Join(", ", g.Pieces.Skip(1).Select((p, i) => $"{p.RouteId} x{routeEnter[i + 1]}" + (perRouteLap.TryGetValue(p.RouteId, out var lst) && lst.Count > 0 ? $" (median {lst.OrderBy(x => x).ElementAt(lst.Count / 2):F1} s)" : ""))));
}
