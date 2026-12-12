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
scenarios.Add(Drive("coast", "snowplow", 200, 0, 25, 0, [(300, 0f, 0)]));
scenarios.Add(Drive("open_edge", "dasher", openRel, 0, 22, 0, [(100, 0.15f, A), (200, 0f, A)]));

var doc = new
{
    length = M.Length, startS = M.StartS, count = M.Count, rampRel = RelOf(ramp.U0), iceRel, openRel,
    cars = RallyCars.All.Select(c => new { id = c.Id, top = c.Top, acc = c.Acc, yaw = c.Yaw, grip = c.Grip, drift = c.DriftCharge, ignore = c.Ignore, ice = c.IceGrip, lift = c.JumpLift }).ToArray(),
    probes, scenarios,
};
File.WriteAllText(Path.Combine(root, "web", "test", "rally-vectors.json"), JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = false }));
Console.WriteLine($"lap {M.Length:F1} m; {scenarios.Count} scenarios, {probes.Count} probes");
