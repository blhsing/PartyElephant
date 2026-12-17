// Writes web/test/sizzle-vectors.json for the phone's Sizzle Cube own-pan predictor (web/play/js/sizzlepredict.js, checked by
// web/test/sizzle-test.mjs): scripted single-pan runs of the real sim (SizzleCube, practice, one player) with the input of every tick
// [tx, ty, flick, seq], the pan's pose after every tick, the sim's whole exported state (`sz.ph`, the predictor's reconciliation point)
// every 10 ticks, and the pan's events.
//   pose row: X[3], Q[4] (x, y, z, w), Tilt + Snap [2], PanPos[3], all x 10000, then s (the view's state code), the face down
// Run:  dotnet run --project tools/sizzle-phone -- <repo root>
using System.Text.Json;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
const int Id = 7;

var scenarios = new List<object>();

// input scripts: tick -> (tx, ty, flick); a flick goes out on 4 packets in a row as the phone does (app.js flickHold)
// numbered: flicks carry a number in `b` and ride every packet for `numbered` ticks (the phone's numbered flicks, SizzleCube)
void Run(string name, int ticks, Func<int, Random, (float tx, float ty, float f)> script, int seed = 3, int numbered = 0)
{
    var g = new SizzleCube();
    g.Start([new MinigamePlayer(Id, 1, "Ada", "f-cute-01", false)], seed, practice: true);
    var rng = new Random(seed * 31 + name.Length);
    var inputs = new List<float[]>();
    var poses = new List<int[]>();
    var states = new List<object>();
    var events = new List<object>();
    var seen = new HashSet<string>();
    int seq = 0, hold = 0, serial = 0; float holdF = 0, lastTx = float.NaN, lastTy = float.NaN;
    var v0 = (SizzleView)g.PhoneView(Id, true)!;
    states.Add(new { t = 0, ph = v0.Ph });
    for (int t = 1; t <= ticks; t++)
    {
        var (tx, ty, f) = script(t, rng);
        tx = MathF.Round(Math.Clamp(tx, -1, 1) * 1000) / 1000; ty = MathF.Round(Math.Clamp(ty, -1, 1) * 1000) / 1000;
        if (f > 0) { holdF = MathF.Round(f * 100) / 100; hold = numbered > 0 ? numbered : 4; if (numbered > 0) serial = serial % 255 + 1; }
        var btn = numbered > 0 && hold > 0 ? (Buttons)(uint)serial : Buttons.None;
        float sendF = hold > 0 ? holdF : 0;
        // the phone sends a packet when anything changed, a flick is held, or as a keep-alive (every 4th tick here)
        bool send = tx != lastTx || ty != lastTy || hold > 0 || t % 4 == 0;
        if (send) { seq++; if (hold > 0) hold--; lastTx = tx; lastTy = ty; }
        var inp = new PlayerInput(0, 0, btn, lastTx, lastTy, send ? sendF : 0, seq);
        // an unsent tick keeps the last packet (the server holds the latest input); its flick only counted on the packet's own tick
        if (!send) inp = new PlayerInput(0, 0, inputs.Count > 0 ? (Buttons)(uint)inputs[^1][4] : Buttons.None, lastTx, lastTy, inputs.Count > 0 ? inputs[^1][2] : 0, seq);
        inputs.Add([inp.TiltX, inp.TiltY, inp.Flick, inp.Seq, (uint)inp.Buttons]);
        g.Tick(new Dictionary<int, PlayerInput> { [Id] = inp });
        var v = (SizzleView)g.PhoneView(Id, false)!;
        var ph = v.Ph!;
        poses.Add([ph[0], ph[1], ph[2], ph[3], ph[4], ph[5], ph[6], v.Pa[0] * 10, v.Pa[1] * 10, v.Pa[2] * 10, v.Pa[3] * 10, v.Pa[4] * 10, v.S, v.F]);
        bool reset = (v.Ev ?? []).Any(e => e.T == t && e.K is "newcube" or "done");
        if (t % 10 == 0 || reset) states.Add(new { t, ph, ak = v.Ak, an = v.An, s = v.S });
        foreach (var e in v.Ev ?? [])
            if (seen.Add(e.T + ":" + e.K)) events.Add(new object?[] { e.T, e.K, e.V });
    }
    scenarios.Add(new { name, inputs, poses, states, events });
}

// 1. tilt only: slides into the walls, sweeps, wobble
Run("tilt-sweep", 600, (t, r) => (MathF.Sin(t * 0.021f) * 0.9f, MathF.Sin(t * 0.013f + 1) * 0.8f, 0));
// 2. a good flick from a level pan, then wait, three times
Run("flick-level", 600, (t, r) => (0, 0, t is 30 or 230 or 430 ? 1.9f : 0));
// 3. weak hops
Run("hops", 400, (t, r) => (0.05f, -0.05f, t is 40 or 160 or 280 ? 1.0f : 0));
// 4. a strong fling: the cube is lost, flies off, a new cube drops in
Run("fling", 400, (t, r) => (0.2f, 0.1f, t == 30 ? 4.2f : 0));
// 5. aimed flicks the way a bot does: tilt toward the lifted edge, then flick
Run("aimed", 700, (t, r) =>
{
    int ph = t / 140;
    float ax = (ph % 4) switch { 0 => 0.3f, 1 => -0.3f, 2 => 0, _ => 0 };
    float ay = (ph % 4) switch { 2 => 0.38f, 3 => -0.22f, _ => 0.08f };
    return (ax, ay, t % 140 == 70 ? 2.1f : 0);
});
// 6. a shaky hand with random flicks (seeded)
Run("random", 900, (t, r) =>
{
    float f = r.NextDouble() < 0.012 ? 0.8f + (float)r.NextDouble() * 2.6f : 0;
    return (MathF.Sin(t * 0.05f) * 0.25f + (float)(r.NextDouble() - 0.5) * 0.06f, MathF.Cos(t * 0.037f) * 0.2f + (float)(r.NextDouble() - 0.5) * 0.06f, f);
}, seed: 11);
// 7. flicks while the pan swings (the toss starts from a moving pan)
Run("swing-flick", 600, (t, r) => (MathF.Sin(t * 0.09f) * 0.6f, 0.1f, t % 120 == 60 ? 1.7f : 0), seed: 5);

// 8. numbered flicks riding 20 packets, and a second flick while the toss still runs (held until it ends)
Run("numbered", 700, (t, r) => (0.1f, 0.05f, t is 40 or 64 or 300 or 330 or 520 ? 1.9f : 0), seed: 6, numbered: 20);

var json = JsonSerializer.Serialize(new { hz = 60, scale = SizzlePhysics.StateScale, scenarios }, new JsonSerializerOptions { WriteIndented = false });
var path = Path.Combine(root, "web", "test", "sizzle-vectors.json");
File.WriteAllText(path, json);
Console.WriteLine($"{path}: {json.Length / 1024} KB, {scenarios.Count} scenarios");
