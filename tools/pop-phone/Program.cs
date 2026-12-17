// Writes what the phone's Jingle Pop predictor needs from the C# sim:
//   web/play/data/pop/<arena id>.json   the arena as JSON with every default filled in, notes and materials stripped (the phone bakes the same model from it),
//                                       plus "decor": the dressing the sim places (PopDecor) per player-count band, so the phone draws and collides with the same props
//   web/test/pop-vectors.json           per player count (1, 12, 36): scripted solo drives of one kart in a practice game (inputs per tick -> the phone view's own-kart
//                                       fields), generated from the arena data (approaches to every surface zone, ramp, spiral, solid and element kind, parked on every
//                                       hazard, the rim, ledges, the gremlin run, the Shake), and model probes (GroundAt, SurfaceAt, BlockedBelow, element motion)
// Run:  dotnet run --project tools/pop-phone -- <repo root>
using System.Text.Json;
using System.Text.Json.Nodes;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
string dataDir = Path.Combine(root, "web", "play", "data", "pop");
Directory.CreateDirectory(dataDir);
Directory.CreateDirectory(Path.Combine(root, "web", "test"));

static string PhoneJson(PopArena a)
{
    var n = JsonNode.Parse(PopArenaLoader.ToJson(a))!.AsObject();
    void Strip(JsonNode? node)
    {
        if (node is JsonObject o) { o.Remove("note"); o.Remove("material"); foreach (var kv in o.ToList()) Strip(kv.Value); }
        else if (node is JsonArray arr) foreach (var x in arr) Strip(x);
    }
    n.Remove("look"); Strip(n);
    n["decor"] = DecorBands(a);
    return n.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
}

// The dressing per band of player counts (the model changes only where a record's minPlayers starts a band): { minPlayers, items }, each item
// [kind (PopDecorKind), x, z, yaw, scale, shade, lantern 0/1, ground y, hx, hz, r, top] (popmodel.js reads them in this order).
static JsonArray DecorBands(PopArena a)
{
    var bands = a.Rings.Select(r => r.MinPlayers).Concat(a.Floors.Select(f => f.MinPlayers)).Concat(a.Ramps.Select(f => f.MinPlayers)).Concat(a.Spirals.Select(f => f.MinPlayers))
        .Concat(a.Solids.Select(f => f.MinPlayers)).Concat(a.SurfaceZones.Select(f => f.MinPlayers)).Concat(a.Elements.Select(f => f.MinPlayers)).Concat(a.ItemBoxes.Select(f => f.MinPlayers))
        .Append(1).Distinct().Order().ToList();
    var arr = new JsonArray();
    foreach (int mp in bands)
    {
        var m = new PopArenaModel(a, mp);
        var items = new JsonArray();
        foreach (var d in m.Decor)
            items.Add(new JsonArray((int)d.Kind, d.X, d.Z, d.Yaw, d.Scale, d.Shade, d.Lantern ? 1 : 0, d.Y, d.Hx, d.Hz, d.R, d.Top));
        arr.Add(new JsonObject { ["minPlayers"] = mp, ["items"] = items });
    }
    return arr;
}

foreach (var id in PopArenas.Ids)
    File.WriteAllText(Path.Combine(dataDir, id + ".json"), PhoneJson(PopArenas.Get(id)));

const int A = 1, B = 2, C = 4;
const int FocusId = 100;
var suites = new List<object>();
var JsonOpts = new JsonSerializerOptions { WriteIndented = false };

foreach (int players in new[] { 1, 12, 36 })
    suites.Add(BuildSuite(players));

File.WriteAllText(Path.Combine(root, "web", "test", "pop-vectors.json"), JsonSerializer.Serialize(new { suites }, JsonOpts));
Console.WriteLine($"wrote {dataDir} and pop-vectors.json ({suites.Count} suites)");
return;

JinglePop NewGame(int players, bool practice, string car = "dasher", int seed = 4)
{
    var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0, Cars = new Dictionary<int, string> { [FocusId] = car } } };
    var ps = new List<MinigamePlayer>();
    for (int i = 0; i < players; i++) ps.Add(new MinigamePlayer(FocusId + i, i, "P" + i, "av", false));
    g.Start(ps, seed, practice);
    for (int i = 1; i < players; i++) g.DebugGhost(FocusId + i, int.MaxValue / 2);     // the others stand still and are ghosts: nothing touches our kart
    g.DebugGhost(FocusId, 0);
    return g;
}

object BuildSuite(int players)
{
    var scenarios = new List<object>();
    var probe = NewGame(players, true);
    var M = probe.Model;
    string[] kinds = ["conveyor", "rotatingDisc", "launchPad", "drum", "boostStrip", "slowStrip", "switchPlate", "icePlate", "spinBlade", "swingArm", "snowballCannon", "icicle", "train", "press", "giftBox"];

    float[] Row(PopOwn m) => [m.X, m.Y, m.Z, m.H, m.Vx, m.Vy, m.Vz, m.Om, m.Gr, m.Dr, m.Bo, m.Sf, m.S, m.B, m.Iv, m.St, m.Sk, m.Gc, m.Gh, m.Pt ?? 0f, m.Rl ?? 0f, m.Yk ?? 0f, m.Tb ?? 0];

    // ---- model probes ----
    var rnd = new Random(7);
    var probes = new List<object>();
    for (int n = 0; n < 500; n++)
    {
        float ang = (float)(rnd.NextDouble() * Math.Tau), r = (float)(Math.Sqrt(rnd.NextDouble()) * (M.Radius + 3));
        float x = MathF.Sin(ang) * r, z = -MathF.Cos(ang) * r;
        float yq = new[] { 0.6f, 1.2f, 5f, 5.6f, 10f, 0.3f }[n % 6];
        float t = new[] { 0.5f, 3.7f, 9.1f }[n % 3];
        var dyn = new PopDyn { T = t, PlateBroken = new bool[M.Elements.Length], SolidGone = new bool[M.Solids.Length], GateShut = new bool[M.Gates.Length] };
        var g = M.GroundAt(x, z, yq, dyn);
        probes.Add(new { x, z, yq, t, has = g.Has, y = g.Has ? g.Y : 0f, kind = g.Kind, idx = g.Index, sf = g.Has ? (int)M.SurfaceAt(x, z, g.Y, g) : -1, bb = M.BlockedBelow(x, z, yq) });
    }
    var elemProbes = new List<object>();
    foreach (var e in M.Elements)
    {
        var at = new[] { 0.4f, 2.7f, 6.3f }.Select(t =>
        {
            bool ball = e.Rt.Ball(t, out float bx, out float bz, out _);
            int ic = e.Rt.IcicleState(t, out _);
            var (ex, ez) = e.Rt.ArmEnd(t, 0);
            return new { t, ax = ex, az = ez, ball, bx, bz, ic, cars = e.Kind == "train" ? JinglePop.TrainCarAngles(e.Data, t) : Array.Empty<float>() };
        }).ToArray();
        elemProbes.Add(new { idx = e.Index, kind = e.Kind, y = e.Y, reach = e.Reach, arms = e.Rt.Arms, at });
    }
    object[] solidProbes = M.Solids.Select((s, i) => (object)new { i, id = s.Id, p = new[] { 0.5f, 4.2f }.Select(t => { var (x, z, h) = M.SolidPose(s, t); return new { t, x, z, h }; }).ToArray() }).ToArray();

    // ---- one scripted drive ----
    object Drive(string nm, string car, Action<JinglePop> place, (int Ticks, float Steer, int Btn)[] runs, int idle = 0, bool practice = true, int stride = 0, float boost = 0f, bool gremlin = false)
    {
        if (stride == 0) stride = int.TryParse(Environment.GetEnvironmentVariable("POP_STRIDE"), out var es) ? es : 3;
        var g = NewGame(players, practice, car);
        for (int i = 0; i < idle; i++) g.Tick(new Dictionary<int, PlayerInput>());
        if (gremlin) g.DebugMakeGremlin(FocusId, 0, 0);
        place(g);
        if (boost > 0) g.DebugBoost(FocusId, boost, 0.9f);
        var rows = new List<float[]>();
        int seq = 0; var inputs = new Dictionary<int, PlayerInput>();
        PopView V() => (PopView)g.PhoneView(FocusId, false)!;
        rows.Add(Row(V().Me));
        var evs = new List<object>(); int lastEvT = -1;
        var dyn = new List<object>(); string lastDyn = "";
        void Dyn()
        {
            var v = V(); string key = string.Join(",", v.Br ?? []) + "|" + string.Join(",", v.Sg ?? []) + "|" + string.Join(",", v.Gs ?? []);
            if (key != lastDyn) { lastDyn = key; dyn.Add(new { t = seq, br = v.Br ?? [], sg = v.Sg ?? [], gs = v.Gs ?? [] }); }
        }
        Dyn();
        int clock0 = ((PopFrame)g.Snapshot()).T;
        foreach (var (ticks, steer, btn) in runs)
            for (int t = 0; t < ticks; t++)
            {
                inputs[FocusId] = new PlayerInput(0, 0, (Buttons)btn, steer, 0, 0, ++seq);
                g.Tick(inputs);
                foreach (var ev in ((PopFrame)g.Snapshot()).Ev)
                    if ((ev.P == FocusId || ev.K is "shake" or "shakeEnd") && ev.T > lastEvT && ev.K is "pad" or "drum" or "strip" or "hazard" or "smash" or "gift" or "shake" or "shakeEnd" or "jump" or "landHard" or "fall" or "boost")
                    { evs.Add(new { t = ev.T - clock0, k = ev.K, v = ev.V ?? 0f }); }
                foreach (var ev in ((PopFrame)g.Snapshot()).Ev) if (ev.T > lastEvT) lastEvT = ev.T;
                Dyn();
                if (seq % stride == 0) rows.Add(Row(V().Me));
            }
        var rr = runs.Select(r => new object[] { r.Ticks, r.Steer, r.Btn }).ToArray();
        return new { name = nm, car, stride, clock0, runs = rr, rows, ev = evs, dyn };
    }
    (int, float, int)[] Go(int t, float steer = 0f, int btn = A) => [(t, steer, btn)];
    Action<JinglePop> At(float x, float z, float h, float speed = 0f, float? y = null) => g => g.DebugPlace(FocusId, x, z, h, speed, y);
    // Starts beside the carousel tree (a solid at the hub), facing out.
    Action<JinglePop> AtHub(float h, float speed = 0f) => At(3.6f * MathF.Sin(h), -3.6f * MathF.Cos(h), h, speed);
    static float Head(float dx, float dz) => MathF.Atan2(dx, -dz);
    // a start point `back` metres before (cx, cz) on the line coming from (fx, fz)
    (float, float, float) Approach(float cx, float cz, float fromAng, float back)
    {
        float sx = cx + MathF.Sin(fromAng) * back, sz = cz - MathF.Cos(fromAng) * back;
        return (sx, sz, Head(cx - sx, cz - sz));
    }

    // basic driving on the core floor (clear of everything but the carousel at the centre: start on the flat ring at r 24, going round it)
    foreach (var car in new[] { "dasher", "gingersnap", "snowplow", "cometsled", "windup", "bigstocking" })
        scenarios.Add(Drive("straight_" + car, car, At(0, 29f, MathF.PI * 1.5f), Go(120)));
    scenarios.Add(Drive("steer_left", "dasher", At(0, 29f, MathF.PI * 1.5f), [(60, 0f, A), (100, -0.6f, A), (60, 0.3f, A)]));
    scenarios.Add(Drive("steer_right", "windup", At(0, -29f, MathF.PI * 0.5f), [(60, 0f, A), (100, 0.9f, A), (60, -0.3f, A)]));
    scenarios.Add(Drive("brake_reverse", "dasher", At(0, 29f, MathF.PI * 1.5f, 18f), [(40, 0f, A), (60, 0f, B), (100, 0.4f, B), (40, 0f, 0)]));
    scenarios.Add(Drive("coast", "gingersnap", At(0, 29f, MathF.PI * 1.5f, 22f), Go(150, 0.2f, 0)));
    scenarios.Add(Drive("quick_reverse", "dasher", At(0, 29f, MathF.PI * 1.5f), [(10, 0f, 0), (1, 0f, B), (60, 0f, 0), (40, 0f, A)]));
    scenarios.Add(Drive("drift_left", "dasher", At(0, 29f, MathF.PI * 1.5f), [(70, 0f, A), (150, -0.8f, A | B), (40, 0f, A)]));
    scenarios.Add(Drive("drift_right_long", "windup", At(0, -29f, MathF.PI * 0.5f), [(70, 0f, A), (230, 0.7f, A | B), (60, 0f, A)]));
    scenarios.Add(Drive("drift_tier3", "snowplow", At(0, 29f, MathF.PI * 1.5f), [(80, 0f, A), (260, -0.9f, A | B), (30, 0f, A)]));

    // surface zones: drive across the middle of each, and park a few seconds on it
    var data = M.Data;
    int zi = 0;
    foreach (var zn in M.Zones)
    {
        float zr = zn.Shape == "rect" ? MathF.Max(zn.Hx, zn.Hz) : zn.Shape == "ring" ? zn.R1 : zn.R;
        var (sx, sz, sh) = Approach(zn.X, zn.Z, (float)(zi * 1.3 + 0.4), zr + 12f);
        var g0 = M.GroundAt(zn.X, zn.Z, zn.YMax + 0.6f, null);
        float? y = g0.Has ? g0.Y : null;
        scenarios.Add(Drive($"zone_{zn.Id}_{zn.Surface}", zi % 2 == 0 ? "dasher" : "cometsled", At(sx, sz, sh, 0f, y), [(90, 0f, A), (90, 0.25f, A), (60, -0.25f, A | B)]));
        zi++;
    }

    // ramps: up the slope from 8 m before the foot
    foreach (var r in M.Ramps)
    {
        float fx = MathF.Sin(r.Heading), fz = -MathF.Cos(r.Heading);
        scenarios.Add(Drive("ramp_" + r.Id, "dasher", At(r.X - fx * 10f, r.Z - fz * 10f, r.Heading, 12f), Go(260)));
        scenarios.Add(Drive("ramp_off_" + r.Id, "bigstocking", At(r.X - fx * 10f, r.Z - fz * 10f, r.Heading, 12f), [(90, 0f, A), (160, 0.5f, A)]));
    }
    // spirals: start on the lane at its low end, following the bend with a constant steer
    foreach (var sp in M.Spirals)
    {
        float s0 = sp.A0, dirSign = sp.Sweep >= 0 ? 1f : -1f;
        float px = sp.Cx + MathF.Sin(s0) * sp.Radius, pz = sp.Cz - MathF.Cos(s0) * sp.Radius;
        float tang = s0 + dirSign * MathF.PI / 2;      // clockwise travel: the tangent heading is the polar angle + 90 degrees
        float steer = dirSign * Math.Clamp(8f / sp.Radius, 0.1f, 0.6f);
        scenarios.Add(Drive("spiral_" + sp.Id, "dasher", At(px, pz, tang, 8f, sp.Y0 + 0.05f), [(260, steer, A)]));
        scenarios.Add(Drive("spiral_straight_" + sp.Id, "windup", At(px, pz, tang, 8f, sp.Y0 + 0.05f), [(160, 0f, A)]));
    }

    // solids: straight at each one, slow and boosted (breakables smash), plus gates after the plate; spinning ones from the side
    int sI = 0;
    foreach (var s in M.Solids)
    {
        if (sI++ > 40) break;
        var (sx, sz, sh) = Approach(s.X, s.Z, (float)(sI * 0.9), 8f + (s.Shape == "rect" ? MathF.Max(s.Hx, s.Hz) : s.R));
        var gg = M.GroundAt(sx, sz, s.Y0 + 0.9f, null);
        float? y = gg.Has ? gg.Y : null;
        scenarios.Add(Drive("solid_" + s.Id, "snowplow", At(sx, sz, sh, 10f, y), [(70, 0f, A), (30, 0.4f, A), (60, -0.4f, A)]));
        if (s.Breakable || s.Spin != 0f) scenarios.Add(Drive("solid_boost_" + s.Id, "dasher", At(sx, sz, sh, 14f, y), Go(90), boost: 2f));
    }
    // the glass rim: out to the wall at a slant, and along it
    scenarios.Add(Drive("rim_head_on", "dasher", AtHub(MathF.PI * 0.5f, 10f), Go(260)));
    scenarios.Add(Drive("rim_slant", "bigstocking", AtHub(MathF.PI * 0.75f, 10f), [(240, 0f, A), (100, -0.3f, A)]));
    scenarios.Add(Drive("rim_drift", "windup", AtHub(MathF.PI * 0.68f, 10f), [(200, 0f, A), (160, 0.7f, A | B)]));

    // elements: an approach to each, and parked on it for hazards (blades, arms, cannons, icicles, presses, the train) so the hit ticks can be compared
    int ei = 0;
    foreach (var e in M.Elements)
    {
        ei++;
        float er = e.Data.Shape == "rect" ? MathF.Max(e.Data.Hx, e.Data.Hz) : e.Data.Shape == "ring" ? e.Data.R1 : e.Data.R;
        float back = Math.Max(10f, er + 8f);
        var (sx, sz, sh) = Approach(e.X, e.Z, e.Kind == "conveyor" || e.Kind == "launchPad" || e.Kind == "boostStrip" || e.Kind == "slowStrip" ? e.Data.Heading + MathF.PI : (float)(ei * 0.7), back);
        var gg = M.GroundAt(sx, sz, e.Y + 0.9f, null);
        float? y = gg.Has ? gg.Y : null;
        if (e.Kind == "train") { sx = 0f; sz = -52f; sh = MathF.PI * 0.5f; y = 0f; }
        scenarios.Add(Drive($"el_{e.Kind}_{e.Index}", ei % 3 == 0 ? "gingersnap" : "dasher", At(sx, sz, sh, 14f, y), [(80, 0f, A), (110, 0.15f, A), (120, 0f, 0)], idle: 0));
        if (e.Kind is "spinBlade" or "swingArm" or "snowballCannon" or "icicle" or "press" or "giftBox" or "switchPlate" or "icePlate" or "launchPad" or "drum" or "rotatingDisc" or "conveyor" or "boostStrip" or "slowStrip")
        {
            float px = e.X, pz = e.Z;
            if (e.Kind is "spinBlade" or "swingArm") { px = e.X + 3.5f; }
            if (e.Kind == "snowballCannon") { float nx = -e.Rt.Tz, nz = e.Rt.Tx, off = e.Rt.Half + 1.6f; px = e.X + nx * e.Rt.Side * (off + 6f); pz = e.Z + nz * e.Rt.Side * (off + 6f); }
            var g2 = M.GroundAt(px, pz, e.Y + 0.9f, null);
            scenarios.Add(Drive($"park_{e.Kind}_{e.Index}", "dasher", At(px, pz, 0f, 0f, g2.Has ? g2.Y : e.Y), Go(e.Kind is "icicle" or "press" or "snowballCannon" ? 1500 : 900, 0f, 0), stride: 6));
        }
    }
    // a ledge: off the edge of every raised floor and the gap beside the pond
    int fI = 0;
    foreach (var f in M.Floors.Where(f => f.Y > 1f && f.LiftPeriod == 0f).Take(6))
    {
        float fr = f.Shape == "rect" ? MathF.Max(f.Hx, f.Hz) : f.Shape == "ring" ? f.R1 : f.R;
        scenarios.Add(Drive("ledge_" + f.Id, "dasher", At(f.X, f.Z, (float)(fI++ * 1.1), 10f, f.Y), [(60, 0f, A), (240, 0f, A)]));
    }

    // gremlin: the run of a knocked-out kart, dashing with C
    scenarios.Add(Drive("gremlin_run", "dasher", At(0, 29f, MathF.PI * 1.5f), [(60, 0f, 0), (1, 0f, C), (80, 0.3f, 0), (1, 0f, A), (100, -0.4f, 0), (60, 0f, 0)], gremlin: true));
    scenarios.Add(Drive("gremlin_wall", "dasher", AtHub(MathF.PI * 0.5f), [(200, 0f, 0), (1, 0f, C), (160, 0f, 0)], gremlin: true));
    // a gremlin head-on against the carousel tree (stalled, it turns round: JinglePop.GremlinStall), straight and on full lock
    scenarios.Add(Drive("gremlin_tree_stall", "dasher", At(0f, -2.35f, MathF.PI), Go(200, 0f, 0), gremlin: true));
    scenarios.Add(Drive("gremlin_tree_lock", "dasher", At(0f, -2.35f, MathF.PI), Go(200, 1f, 0), gremlin: true));
    // the safety net: a kart and a gremlin found inside the tree's trunk go to the nearest free spot (JinglePop.FreeEmbedded)
    scenarios.Add(Drive("embedded_tree_kart", "dasher", At(0.3f, 0.2f, 0.7f), Go(60, 0.3f, A)));
    scenarios.Add(Drive("embedded_tree_gremlin", "dasher", At(-0.4f, 0.6f, 0.7f), Go(60, 0.3f, 0), gremlin: true));

    // the Shake: a normal game, idle until it starts (20 % of the 210 s), then driving through the 5 s
    scenarios.Add(Drive("shake_drive", "dasher", At(0, 29f, MathF.PI * 1.5f), [(60, 0f, A), (60, 0.4f, A), (120, -0.3f, A), (100, 0f, A), (160, 0.5f, A | B)], idle: (int)(0.2f * data.TimeLimit * 60f) - 50, practice: false));
    scenarios.Add(Drive("shake_jump", "bigstocking", AtHub(0f, 0f), [(120, 0f, A), (140, 0.4f, A)], idle: (int)(0.2f * data.TimeLimit * 60f) - 30, practice: false));

    return new { name = "p" + players, players, radius = M.Radius, boxes = M.Boxes.Length, elements = M.Elements.Length, solids = M.Solids.Length, probes, elemProbes, solidProbes, scenarios };
}
