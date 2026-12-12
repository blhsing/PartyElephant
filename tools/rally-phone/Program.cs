// Writes what the phone's Jingle Rally predictor needs from the C# sim (kart step 2):
//   web/play/data/rally/toyland.json   the Toyland Circuit as track JSON (the phone bakes the same model from it)
//   web/test/rally-vectors.json        scripted solo drives: inputs per tick -> the phone view's own-kart fields per tick,
//                                      plus model probes (project / surface / ground height), for the JS port's parity test
// Run:  dotnet run --project tools/rally-phone -- <repo root>
using System.Text.Json;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var track = ToylandCircuit.Create();
Directory.CreateDirectory(Path.Combine(root, "web", "play", "data", "rally"));
Directory.CreateDirectory(Path.Combine(root, "web", "test"));
File.WriteAllText(Path.Combine(root, "web", "play", "data", "rally", "toyland.json"), RallyTrackLoader.ToJson(track));

var scenarios = new List<object>();
var probe = new JingleRally { Options = new RallyOptions { Track = track } };
probe.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
var M = probe.Model;

// model probes: a grid of world points near the road
var probes = new List<object>();
var rnd = new Random(7);
for (int n = 0; n < 160; n++)
{
    int k = rnd.Next(M.Count);
    float d = (float)(rnd.NextDouble() * 2 - 1) * (M.Half[k] + 4f);
    var pl = M.PositionAt(M.S[k], d);
    var tp = M.Project(pl.X, pl.Z, -1);
    bool hg = M.HasGround(tp);
    probes.Add(new { x = pl.X, z = pl.Z, s = tp.S, d = tp.D, u = tp.U, half = tp.Half, sec = tp.Section, sf = (int)M.SurfaceAt(tp), hg, gh = hg ? M.GroundHeight(tp) : 0f, sl = M.Slope(tp) });
}

// one scripted drive: place (rel metres past the line, lateral d, speed, heading offset), runs of (ticks, steer, buttons)
object Drive(string name, string car, float rel, float d, float speed, float hOff, (int Ticks, float Steer, int Btn)[] runs)
{
    var g = new JingleRally { Options = new RallyOptions { Track = track, Cars = new Dictionary<int, string> { [100] = car } } };
    g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
    g.DebugGhost(100, 0);
    g.DebugPlace(100, rel, d, speed, hOff);
    var rows = new List<float[]>();
    int seq = 0;
    var inputs = new Dictionary<int, PlayerInput>();
    void Record()
    {
        var v = (RallyView)g.PhoneView(100, false)!; var m = v.Me;
        rows.Add([m.X, m.Y, m.Z, m.H, m.Vx, m.Vy, m.Vz, m.Om, m.Gr, m.Dr, m.Bo, m.Sf, m.S, m.D]);
    }
    Record();
    foreach (var (ticks, steer, btn) in runs)
        for (int t = 0; t < ticks; t++)
        {
            inputs[100] = new PlayerInput(0, 0, (Buttons)btn, steer, 0, 0, ++seq);
            g.Tick(inputs);
            Record();
        }
    return new { name, car, rel, d, speed, hOff, runs = runs.Select(r => new object[] { r.Ticks, r.Steer, r.Btn }).ToArray(), rows };
}

// two karts: kart 100 is the phone's, kart 101 a scripted rival; rows for both, so the JS port can be fed the rival's real path
object Duel(string name, string car, (float Rel, float D, float Speed, float H) me, string rcar, (float Rel, float D, float Speed, float H) rv,
    (int Ticks, float Steer, int Btn)[] runs, (int Ticks, float Steer, int Btn)[] rruns)
{
    var g = new JingleRally { Options = new RallyOptions { Track = track, Cars = new Dictionary<int, string> { [100] = car, [101] = rcar } } };
    g.Start([new MinigamePlayer(100, 0, "A", "av", false), new MinigamePlayer(101, 1, "B", "bv", false)], 4, true);
    g.DebugGhost(100, 0); g.DebugGhost(101, 0);
    g.DebugPlace(100, me.Rel, me.D, me.Speed, me.H);
    g.DebugPlace(101, rv.Rel, rv.D, rv.Speed, rv.H);
    var rows = new List<float[]>(); var rrows = new List<float[]>();
    void Record()
    {
        var v = (RallyView)g.PhoneView(100, false)!; var m = v.Me;
        rows.Add([m.X, m.Y, m.Z, m.H, m.Vx, m.Vy, m.Vz, m.Om, m.Gr, m.Dr, m.Bo, m.Sf, m.S, m.D]);
        var w = (RallyView)g.PhoneView(101, false)!; var r = w.Me;
        rrows.Add([r.X, r.Y, r.Z, r.H, r.Vx, r.Vy, r.Vz, r.Om, r.Gr, r.Dr, r.Bo, r.Sf, r.S, r.D]);
    }
    Record();
    int seq = 0;
    int T = Math.Max(runs.Sum(r => r.Ticks), rruns.Sum(r => r.Ticks));
    (int Ticks, float Steer, int Btn) At((int Ticks, float Steer, int Btn)[] rs, int t) { int c = 0; foreach (var r in rs) { c += r.Ticks; if (t < c) return r; } return (0, 0f, 0); }
    for (int t = 0; t < T; t++)
    {
        var a = At(runs, t); var b = At(rruns, t); ++seq;
        g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, (Buttons)a.Btn, a.Steer, 0, 0, seq), [101] = new PlayerInput(0, 0, (Buttons)b.Btn, b.Steer, 0, 0, seq) });
        Record();
    }
    return new { name, car, rcar, runs = runs.Select(r => new object[] { r.Ticks, r.Steer, r.Btn }).ToArray(), rruns = rruns.Select(r => new object[] { r.Ticks, r.Steer, r.Btn }).ToArray(), rows, rrows };
}

const int A = 1, B = 2;
float RelOf(float u) => M.RelToStart(M.SAtU(u));
var ramp = track.Ramps[0];
float iceRel = RelOf(track.Sections.First(s => s.Surface == RallySurface.Ice).U0) + 5f;
var open = track.Sections.First(s => s.RightEdge == RallyEdge.Open || s.LeftEdge == RallyEdge.Open);
float openRel = RelOf(open.U0) + 20f;

scenarios.Add(Drive("straight", "dasher", 0, 0, 0, 0, [(480, 0f, A)]));
scenarios.Add(Drive("slalom", "dasher", 60, 0, 20, 0, [(60, 0.5f, A), (60, -0.5f, A), (60, 0.8f, A), (60, -0.3f, A), (60, 0f, A), (60, 1f, A)]));
scenarios.Add(Drive("drift", "dasher", 40, 0, 22, 0, [(60, 0f, A), (200, 0.8f, A | B), (60, 0.2f, A), (120, -0.7f, A | B), (90, 0f, A)]));
scenarios.Add(Drive("drift_windup", "windup", 40, 0, 22, 0, [(60, 0f, A), (180, -0.9f, A | B), (90, 0f, A)]));
scenarios.Add(Drive("brake_reverse", "dasher", 30, 0, 24, 0, [(30, 0f, A), (150, 0f, B), (120, 0.4f, B), (60, 0f, 0)]));
scenarios.Add(Drive("jump", "dasher", RelOf(ramp.U0) - 150f, 0, 20, 0, [(500, 0f, A)]));
scenarios.Add(Drive("jump_stocking", "bigstocking", RelOf(ramp.U0) - 150f, 0, 20, 0, [(500, 0f, A)]));
scenarios.Add(Drive("ice", "dasher", iceRel, 0, 22, 0, [(30, 0f, A), (150, 0.5f, A), (120, -0.5f, A)]));
scenarios.Add(Drive("ice_comet", "cometsled", iceRel, 0, 24, 0, [(30, 0f, A), (150, 0.5f, A), (120, -0.5f, A)]));
scenarios.Add(Drive("wall", "dasher", 120, 0, 25, 0.35f, [(300, 0f, A)]));
scenarios.Add(Drive("verge_enter", "dasher", 120, 0, 25, 0.35f, [(300, 0f, A)]));
scenarios.Add(Drive("verge_enter_stocking", "bigstocking", 120, 3, 23, 0.25f, [(60, 0f, A), (60, 0.2f, A), (240, 0f, A)]));
scenarios.Add(Drive("verge_limit", "dasher", 120, 0, 25, 0.7f, [(500, 0f, A)]));
scenarios.Add(Drive("verge_limit_windup", "windup", 300, 0, 22, -0.8f, [(500, 0f, A)]));
scenarios.Add(Drive("verge_graze", "snowplow", 120, 0, 22, 0.22f, [(45, 0f, A), (70, -0.6f, A), (200, 0f, A)]));
scenarios.Add(Drive("verge_graze_comet", "cometsled", 120, 0, 25, 0.2f, [(40, 0f, A), (60, -0.5f, A), (200, 0f, A)]));
scenarios.Add(Drive("verge_drift", "windup", 100, 0, 22, 0.15f, [(40, 0f, A), (100, 0.8f, A | B), (200, 0f, A)]));
scenarios.Add(Drive("coast", "snowplow", 200, 0, 25, 0, [(300, 0f, 0)]));
scenarios.Add(Drive("open_edge", "dasher", openRel, 0, 22, 0, [(100, 0.15f, A), (200, 0f, A)]));

var duels = new List<object>();
duels.Add(Duel("rear_end", "dasher", (0, 0, 24, 0), "snowplow", (16, 0, 8, 0), [(300, 0f, A)], [(300, 0f, 0)]));
duels.Add(Duel("rear_end_offset", "gingersnap", (0, -1, 24, 0), "bigstocking", (15, 0.6f, 8, 0), [(300, 0f, A)], [(300, 0f, 0)]));
duels.Add(Duel("side_swipe", "dasher", (80, -1.9f, 22, 0), "cometsled", (80, 0.4f, 22, 0), [(30, 0f, A), (50, 0.9f, A), (160, 0f, A)], [(240, 0f, A)]));
duels.Add(Duel("side_swipe_light", "snowplow", (80, 1.9f, 20, 0), "gingersnap", (80, -0.4f, 20, 0), [(30, 0f, A), (50, -0.9f, A), (160, 0f, A)], [(240, 0f, A)]));
duels.Add(Duel("brake_into", "dasher", (60, 0, 22, 0), "dasher", (62, 0.3f, 4, 0), [(60, 0f, A), (180, 0f, A)], [(240, 0f, 0)]));

var doc = new
{
    duels,
    length = M.Length, startS = M.StartS, count = M.Count, rampRel = RelOf(ramp.U0), iceRel, openRel,
    cars = RallyCars.All.Select(c => new { id = c.Id, top = c.Top, acc = c.Acc, yaw = c.Yaw, grip = c.Grip, drift = c.DriftCharge, ignore = c.Ignore, ice = c.IceGrip, lift = c.JumpLift }).ToArray(),
    probes, scenarios,
};
File.WriteAllText(Path.Combine(root, "web", "test", "rally-vectors.json"), JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = false }));
Console.WriteLine($"lap {M.Length:F1} m; {scenarios.Count} scenarios, {probes.Count} probes");

// optional: a 36-kart pile-up for the phone predictor's bump test (not committed, about 1 MB):
//   dotnet run --project tools/rally-phone -- <repo root> --pileup <ticks> <up>
// Kart 100 is a human driven by a centre-line autopilot whose input is decided at tick t and reaches the sim `up` ticks later;
// the other 35 are the sim's bots. Per tick: the input, and the phone view of kart 100 (me and near as arrays).
int pi = Array.IndexOf(args, "--pileup");
if (pi >= 0)
{
    int ticks = int.Parse(args[pi + 1]); int up = int.Parse(args[pi + 2]); float sign = args.Length > pi + 3 ? float.Parse(args[pi + 3]) : 1f; bool ram = args.Length > pi + 4 && args[pi + 4] == "ram";
    var players = new List<MinigamePlayer> { new(100, 0, "H", "av", false) };
    for (int b = 1; b < 36; b++) players.Add(new MinigamePlayer(100 + b, b, "B" + b, "bv", true));
    var g = new JingleRally { Options = new RallyOptions { Track = track, Cars = new Dictionary<int, string> { [100] = "dasher" } } };
    g.Start(players, 4, false);
    var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(7 + p.PlayerId));
    var queue = new Queue<(float St, int Btn)>();
    for (int i = 0; i < up; i++) queue.Enqueue((0f, 0));
    var frames = new List<object>(); var seqn = 0;
    for (int t = 0; t < ticks; t++)
    {
        var v = (RallyView)g.PhoneView(100, false)!; var m = v.Me;
        var tp = M.Project(m.X, m.Z, -1);
        float fx = MathF.Sin(m.H), fz = -MathF.Cos(m.H);
        float sp = MathF.Sqrt(m.Vx * m.Vx + m.Vz * m.Vz);
        var aim = M.PositionAt(tp.S + 8f + sp * 0.5f, -tp.D * 0.3f);                  // a point ahead, a little toward the centre
        float ax = aim.X - m.X, az = aim.Z - m.Z;
        if (ram && t > 330)                                                              // go for the nearest kart ahead: real hits
        {
            float bd = 30f * 30f;
            foreach (var n in v.Near)
            {
                float dx = n.X - m.X, dz = n.Z - m.Z, dd = dx * dx + dz * dz;
                if (dd < bd && dx * fx + dz * fz > 0 && n.S <= 2) { bd = dd; ax = dx; az = dz; }
            }
        }
        float e = MathF.Atan2(fx * az - fz * ax, fx * ax + fz * az);                    // + = the point is to the right of the heading
        float st = Math.Clamp(sign * e * 1.5f, -1f, 1f);
        int btn = MathF.Abs(e) > 0.55f && sp > 12f ? 2 : MathF.Abs(e) > 0.3f && sp > 16f ? 0 : 1;
        queue.Enqueue((st, btn));
        frames.Add(new { t, st = MathF.Round(st, 3), btn, me = new[] { m.X, m.Y, m.Z, m.H, m.Vx, m.Vy, m.Vz, m.Om, m.Gr, m.Dr, m.Bo, m.Sf, m.S, m.D, m.Car, m.Gh },
            near = v.Near.Select(n => new float[] { n.Id, n.X, n.Y, n.Z, n.H, n.Sp, n.S, n.Car, n.Gh }).ToArray() });
        var (ast, abtn) = queue.Dequeue();
        var all = new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, (Buttons)abtn, ast, 0, 0, ++seqn) };
        foreach (var bp in players) if (bp.IsBot) all[bp.PlayerId] = g.BotInput(bp.PlayerId, rngs[bp.PlayerId], BotSkill.Normal);
        g.Tick(all);
    }
    File.WriteAllText(Path.Combine(root, "web", "test", $"rally-pileup-u{up}{(ram ? "r" : "")}.json"), JsonSerializer.Serialize(new { up, frames }));
    Console.WriteLine($"pileup: {frames.Count} frames");
}
