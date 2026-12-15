// Writes what the phone's Jingle Rally predictor needs from the C# sim (kart step 2):
//   web/play/data/rally/<track id>.json   both built-in tracks as track JSON (the phone bakes the same model from it; dressing and notes stripped)
//   web/test/rally-vectors.json           per track (and a "lab" copy of Santa's Workshop Run with mud and slush added): scripted and autopilot
//                                         solo drives (inputs per tick -> the phone view's own-kart fields per tick), kart-to-kart duels and
//                                         model probes (project / surface / ground / timed ground / element motion), for the JS port's parity test
// Run:  dotnet run --project tools/rally-phone -- <repo root>
using System.Text.Json;
using System.Text.Json.Nodes;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
string dataDir = Path.Combine(root, "web", "play", "data", "rally");
Directory.CreateDirectory(dataDir);
Directory.CreateDirectory(Path.Combine(root, "web", "test"));

static string PhoneJson(RallyTrack t)
{
    var n = JsonNode.Parse(RallyTrackLoader.ToJson(t))!.AsObject();
    void Strip(JsonObject o)
    {
        if (o["sections"] is JsonArray secs) foreach (var s in secs) s!.AsObject().Remove("dressing");
        o.Remove("features");
        if (o["elements"] is JsonArray els) foreach (var e in els) e!.AsObject().Remove("note");
        if (o["landmarks"] is JsonArray lms) foreach (var l in lms) l!.AsObject().Remove("note");
    }
    Strip(n);
    if (n["routes"] is JsonArray rs) foreach (var r in rs) Strip(r!.AsObject());
    // the solid roadside props the sim places (RallyObstacles): [kind, variant, x, y, z, r, top, height, yaw]
    var obs = new JsonArray();
    foreach (var o in RallyObstacles.Of(RallyTracks.Model(t, false)).Items)
        obs.Add(new JsonArray((int)o.Kind, o.Variant, o.X, o.Y, o.Z, o.R, o.Top, o.Height, o.Yaw));
    n["obstacles"] = obs;
    // the loose props (RallyLooseProps: logs, stones, single presents; the server moves them, frames carry the moved ones as lp):
    // [kind 0 log / 1 stones / 2 present, variant, x, y, z (collider centre), yaw (art), scale, halfLength, halfWidth, radius, height, mass, axisOffset]
    var loose = new JsonArray();
    foreach (var l in RallyLooseProps.Of(RallyTracks.Model(t, false)).Items)
        loose.Add(new JsonArray((int)l.Kind, l.Variant, l.X, l.Y, l.Z, l.Yaw, l.Scale, l.HalfLength, l.HalfWidth, l.Radius, l.Height, l.Mass, l.AxisOffset));
    n["loose"] = loose;
    // the tunnel rock (RallyTunnelRock): blocks [x, z, psi, halfLength, halfWidth, y0, top] and bores [piece, s0, s1]
    var tr = RallyTunnelRock.Of(RallyTracks.Model(t, false));
    var rocks = new JsonArray();
    foreach (var o in tr.Items) rocks.Add(new JsonArray(o.X, o.Z, o.Psi, o.HalfLength, o.HalfWidth, o.Y0, o.Top));
    n["rocks"] = rocks;
    var bores = new JsonArray();
    foreach (var b in tr.Bores) bores.Add(new JsonArray(b.Piece, b.S0, b.S1));
    n["bores"] = bores;
    // where the renderers stop a verge short of another road (RallyVergeDraw): [piece, sample, side -1 left / 1 right, metres from the centreline]
    var vd = new JsonArray();
    var model = RallyTracks.Model(t, false);
    var cuts = RallyVergeDraw.All(model);
    for (int p = 0; p < model.Pieces.Length; p++)
    {
        var pc = model.Pieces[p];
        for (int k = 0; k < pc.Count; k++)
        {
            float lim = pc.VergeLimit(pc.SectionAt(k), pc.Half[k]);
            if (cuts[p].Left[k] < lim - 0.01f) vd.Add(new JsonArray(p, k, -1, MathF.Round(cuts[p].Left[k], 2)));
            if (cuts[p].Right[k] < lim - 0.01f) vd.Add(new JsonArray(p, k, 1, MathF.Round(cuts[p].Right[k], 2)));
        }
    }
    n["vergeDraw"] = vd;
    return n.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
}

foreach (var id in RallyTracks.Ids)
    File.WriteAllText(Path.Combine(dataDir, id + ".json"), PhoneJson(RallyTracks.Get(id)));
var oldToyland = Path.Combine(dataDir, "toyland.json");
if (File.Exists(oldToyland)) File.Delete(oldToyland);

const int A = 1, B = 2;
const float Sc = JingleRally.SpeedScale;      // scripted launches: the old arcs at rally speed
var suites = new List<object>();

object BuildSuite(string name, RallyTrack track, bool embed, bool labOnly = false, bool strips = false)
{
    var scenarios = new List<object>();
    var probe = new JingleRally { Options = new RallyOptions { NoLooseProps = true, Track = track } };
    probe.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
    var M = probe.Model; var P = M.Pieces.ToArray();
    float RelOf(float u) => M.RelToStart(M.SAtU(u));
    float WrapRel(float rel) => rel < 0 ? rel + M.Length : rel;

    // ---- model probes ----
    var probes = new List<object>(); var rnd = new Random(7);
    for (int n = 0; n < (labOnly ? 20 : 400); n++)
    {
        var p = P[n % P.Length];
        int k = rnd.Next(p.Count);
        float d = (float)(rnd.NextDouble() * 2 - 1) * (p.Half[k] + 4f);
        var pl = p.PositionAt(p.S[k], d);
        bool useY = n % 3 == 2;                                      // a third of the probes ask with a height (stacked roads)
        float qy = pl.Y + (float)(rnd.NextDouble() * 2 - 1) * 0.6f;
        var tp = useY ? p.Project(pl.X, pl.Z, -1, qy) : p.Project(pl.X, pl.Z, -1);
        bool hg = p.HasGround(tp);
        probes.Add(new
        {
            piece = p.PieceIndex, x = pl.X, z = pl.Z, y = useY ? qy : (float?)null, s = tp.S, d = tp.D, u = tp.U, half = tp.Half, sec = tp.Section,
            sf = (int)p.SurfaceAt(tp), hg, gh = hg ? p.GroundHeight(tp) : 0f, sl = p.Slope(tp), rsl = p.RoadSlope(tp), ce = p.CeilingAt(tp),
            hgt = new[] { 0.5f, 2.2f, 5.1f, 9.4f }.Select(t => p.HasGroundAt(tp, t)).ToArray(),
            pv = p.PlatformVelocityAt(tp, 2.2f),
        });
    }
    var elemProbes = new List<object>();
    foreach (var p in P)
        foreach (var e in p.Elements)
        {
            var at = new[] { 0.4f, 2.7f, 6.3f }.Select(t =>
            {
                bool ball = e.Ball(t, out float bx, out float bz, out _);
                int ic = e.IcicleState(t, out float icf);
                var (ex, ez) = e.ArmEnd(t, 0);
                return new { t, dd = e.DeckDown(t), to = e.TrapOpen(t), pc = e.PlatformCentre(t), pv = e.PlatformVelocity(t), ax = ex, az = ez, ball, bx, bz, ic, icf };
            }).ToArray();
            // critters (RallyCritters.cs): the beings, the bodies, the phase, the snow slide, the elf's present and the snowball at clocks over
            // several cycles, for the JS port (web/play/js/rallycritters.js)
            object? crit = null;
            if (e.Critter is { } cr)
            {
                var bs = new CritterBeing[RallyCritters.BeingCount(cr)]; var bd = new CritterBody[RallyCritters.MaxBodies(cr)];
                var times = new List<float>();
                for (int q = 0; q < 48; q++) times.Add(0.137f + q * cr.Period * 0.0731f);                       // 3.5 periods in odd steps
                crit = new
                {
                    ox = cr.Ox, oz = cr.Oz, half = cr.Half, wait = cr.Wait, side = cr.Side, period = cr.Period,
                    at = times.Select(t =>
                    {
                        int nb = RallyCritters.Beings(cr, t, bs), nbd = RallyCritters.Bodies(cr, t, bd);
                        int ph = RallyCritters.Phase(cr, t, out float into);
                        int pr = RallyCritters.Present(cr, t, out float pl, out float pa, out float pf);
                        bool sb = RallyCritters.Snowball(cr, t, out float sl, out float sa, out float sr);
                        return new
                        {
                            t, ph, into, cov = RallyCritters.SnowCover(cr, t),
                            be = bs.Take(nb).Select(b => new[] { b.X, b.Z, b.Heading, b.State, b.Gait, b.Lat, b.Along, b.Height }).ToArray(),
                            bo = bd.Take(nbd).Select(b => new[] { b.X, b.Z, b.R, b.Bottom, b.Top, (float)b.Harm, b.Vx, b.Vz }).ToArray(),
                            pr = new[] { pr, pl, pa, pf }, sb = sb ? new[] { sl, sa, sr } : null,
                        };
                    }).ToArray(),
                };
            }
            elemProbes.Add(new { piece = p.PieceIndex, idx = e.Index, kind = e.Data.Kind, id = e.Data.Id, s0 = e.S0, s1 = e.S1, cx = e.CenterX, cy = e.CenterY, cz = e.CenterZ, heading = e.Heading, half = e.Half, reach = e.Reach, arms = e.Arms, mult = e.Mult, dir = e.Dir, latMin = e.LatMin, latMax = e.LatMax, at, crit });
        }

    List<float[]> rows;
    // a few drives that are about drifting, not the roadside props, run without them (noObs in the vector: the port drops them too); a trunk hit after
    // a drift turns a centimetre of drift error into a different contact normal. The trunk hits have their own scenarios (trunk_*).
    bool noObs = false;
    object NoObs(object sc) { var n = JsonSerializer.SerializeToNode(sc)!; n["noObs"] = true; return n; }
    // the exact start state of kart 100 (x, y, z, psi, vx, vy, vz, om; the view rows are rounded to 1 cm and 1 mrad): the port starts from it, so a
    // contact decided by millimetres (a kart placed tangent to a trunk) is not decided by the rounding of the first row
    var kField = typeof(JingleRally).GetField("_k", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
    float[] Raw(JingleRally g, int slot = 0)
    {
        var k = ((Array)kField.GetValue(g)!).GetValue(slot)!; var t = k.GetType();
        return new[] { "X", "Y", "Z", "Psi", "Vx", "Vy", "Vz", "Om" }.Select(n => (float)t.GetField(n)!.GetValue(k)!).ToArray();
    }
    object WithX0(object sc, float[] x0) { var n = JsonSerializer.SerializeToNode(sc)!; n["x0"] = JsonSerializer.SerializeToNode(x0); return n; }
    float[] Row(RallyOwn m) => [m.X, m.Y, m.Z, m.H, m.Vx, m.Vy, m.Vz, m.Om, m.Gr, m.Dr, m.Bo, m.Sf, m.S, m.D, m.Rt, m.S_, m.Ce, m.St, m.Pt ?? 0f, m.Rl ?? 0f, m.Yk ?? 0f, m.Tb ?? 0];
    // the sim's `strip` events of kart 100 since the last call: [tick of the drive (1 = after the first tick), value]
    int lastEvT = -1;
    void StripEvents(JingleRally g, int t, List<float[]> into)
    {
        foreach (var ev in ((RallyFrame)g.Snapshot()).Ev)
            if (ev.K == "strip" && ev.P == 100 && ev.T > lastEvT) { into.Add([t, ev.V ?? 0f]); lastEvT = ev.T; }
    }

    // ---- one scripted drive: place (rel metres past the line, lateral d, speed, heading offset), runs of (ticks, steer, buttons) ----
    object Drive(string nm, string car, float rel, float d, float speed, float hOff, (int Ticks, float Steer, int Btn)[] runs, bool withEv = false, int stride = 2)
    {
        var g = new JingleRally { Options = new RallyOptions { NoLooseProps = true, Track = track, NoObstacles = noObs, Cars = new Dictionary<int, string> { [100] = car } } };
        g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
        g.DebugGhost(100, 0);
        g.DebugPlace(100, WrapRel(rel), d, speed, hOff);
        var x0 = Raw(g);
        rows = new List<float[]>();
        int seq = 0; var inputs = new Dictionary<int, PlayerInput>();
        void Record() => rows.Add(Row(((RallyView)g.PhoneView(100, false)!).Me));
        Record();
        var evs = new List<float[]>(); lastEvT = -1;
        foreach (var (ticks, steer, btn) in runs)
            for (int t = 0; t < ticks; t++)
            {
                inputs[100] = new PlayerInput(0, 0, (Buttons)btn, steer, 0, 0, ++seq);
                g.Tick(inputs);
                if (withEv) StripEvents(g, seq, evs);
                if (seq % stride == 0) Record();
            }
        var rr = runs.Select(r => new object[] { r.Ticks, r.Steer, r.Btn }).ToArray();
        return WithX0(withEv ? new { name = nm, car, stride, runs = rr, rows, ev = evs } : new { name = nm, car, stride, runs = rr, rows }, x0);
    }

    // ---- an autopilot drive: the inputs are decided from the sim's own view and recorded tick by tick; the JS port replays them ----
    // route: piece to follow (0 = main loop; a shortcut piece is followed until the kart is back on the main loop); trick: hold the brake in the air;
    // coastAfter: no throttle from that tick on (slopes); launch: put the kart airborne instead of on the road.
    int lastAutoDrops = 0;
    List<float[]> lastAutoRows = new();
    // over: (tick, own view, steer, buttons) -> (steer, buttons), to script part of the drive; withEv: record the strip events
    object Auto(string nm, string car, Action<JingleRally> place, int ticks, int route = 0, float aimD = 0f, bool trick = false, int coastAfter = -1, int stride = 3, float look = 8f,
        Func<int, RallyOwn, float, int, (float, int)>? over = null, bool withEv = false, (int Tick, float Side)[]? gifts = null)
    {
        // Santa's gifts are put where the same drive without them passes at those ticks (Side m to its right)
        List<float[]>? path = null;
        if (gifts is not null) { Auto(nm, car, place, ticks, route, aimD, trick, coastAfter, 1, look, over); path = lastAutoRows; }
        var g = new JingleRally { Options = new RallyOptions { NoLooseProps = true, Track = track, NoObstacles = noObs, Cars = new Dictionary<int, string> { [100] = car } } };
        g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
        g.DebugGhost(100, 0);
        place(g);
        var x0 = Raw(g);
        // Santa's gifts on the road (ready from tick 0); the vector carries them in the wire form (SantaWire.G) for the JS port
        float[]? santa = null;
        if (gifts is not null)
        {
            foreach (var (gt, side) in gifts) { var r = path![gt]; g.DebugSantaGift(r[0] + MathF.Cos(r[3]) * side, r[1], r[2] + MathF.Sin(r[3]) * side); }
            santa = g.Santa.Wire(g.TickNo)!.G;
        }
        var taken = new List<float[]>(); var takenIds = new HashSet<int>();     // [tick, gift id] of each take on the server
        var rr = new List<float[]>(); var runs = new List<object[]>();
        int seq = 0; bool onRoute = false; float prevSp = 0f; lastAutoDrops = 0;
        var evs = new List<float[]>(); lastEvT = -1;
        for (int t = 0; t <= ticks; t++)
        {
            var m = ((RallyView)g.PhoneView(100, false)!).Me;
            if (t % stride == 0) rr.Add(Row(m));
            if (t == ticks) break;
            int tgt = route;
            if (route > 0) { if (m.Rt == route) onRoute = true; if (onRoute && m.Rt == 0) tgt = 0; }
            var pc = P[tgt];
            var tp = pc.Project(m.X, m.Z, -1, m.Y);
            float fx = MathF.Sin(m.H), fz = -MathF.Cos(m.H), sp = MathF.Sqrt(m.Vx * m.Vx + m.Vz * m.Vz);
            if (t > 0 && sp < prevSp * 0.75f) lastAutoDrops++;          // a hazard's hit takes 45 % of the speed in one tick
            prevSp = sp;
            var aim = pc.PositionAt(tp.S + look + sp * 0.5f, aimD + (aimD - tp.D) * 0.3f);
            float ax = aim.X - m.X, az = aim.Z - m.Z;
            float e = MathF.Atan2(fx * az - fz * ax, fx * ax + fz * az);
            float st = MathF.Round(Math.Clamp(e * 1.5f, -1f, 1f), 3);
            int btn = MathF.Abs(e) > 0.55f && sp > 12f ? B : A;
            if (trick && m.Gr == 0) btn = B;
            if (coastAfter >= 0 && t >= coastAfter) btn = 0;
            if (over is not null) (st, btn) = over(t, m, st, btn);
            runs.Add([1, st, btn]);
            g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, (Buttons)btn, st, 0, 0, ++seq) });
            if (withEv) StripEvents(g, t + 1, evs);
            if (santa is not null) foreach (var ev in ((RallyFrame)g.Snapshot()).Ev) if (ev.K == "santaGift" && takenIds.Add((int)ev.V!.Value)) taken.Add([t + 1, ev.V!.Value]);
        }
        lastAutoRows = rr;
        if (santa is not null) return WithX0(new { name = nm, car, stride, runs, rows = rr, santa, santaTaken = taken }, x0);
        return WithX0(withEv ? new { name = nm, car, stride, runs, rows = rr, ev = evs } : new { name = nm, car, stride, runs, rows = rr }, x0);
    }
    Action<JingleRally> OnRoad(float rel, float d, float speed) => g => g.DebugPlace(100, WrapRel(rel), d, speed);
    Action<JingleRally> OnRoute(string id, float s, float d, float speed) => g => g.DebugPlaceOnRoute(100, id, s, d, speed);
    float StartBefore(float s, float metres) => WrapRel(M.RelToStart(s) - metres);

    // ---- two karts: kart 100 is the phone's, kart 101 a scripted rival; rows for both ----
    object Duel(string nm, string car, (float Rel, float D, float Speed, float H) me, string rcar, (float Rel, float D, float Speed, float H) rv,
        (int Ticks, float Steer, int Btn)[] runs, (int Ticks, float Steer, int Btn)[] rruns)
    {
        var g = new DuelRally { Options = new RallyOptions { NoLooseProps = true, Track = track, Cars = new Dictionary<int, string> { [100] = car, [101] = rcar } } };
        g.Start([new MinigamePlayer(100, 0, "A", "av", false), new MinigamePlayer(101, 1, "B", "bv", false)], 4, true);
        g.DebugGhost(100, 0); g.DebugGhost(101, 0);
        g.DebugPlace(100, WrapRel(me.Rel), me.D, me.Speed, me.H);
        g.DebugPlace(101, WrapRel(rv.Rel), rv.D, rv.Speed, rv.H);
        var x0 = Raw(g);
        var rw = new List<float[]>(); var rrw = new List<float[]>(); var rx = new List<float[]>();
        // rx: the rival's exact state as each substep's Collide meets it (two per tick, after both karts stepped, before the contact solve:
        // x, y, z, psi, vx, vz, yaw rate incl. the contact yaw Yk). A light swipe is decided by millimetres of overlap: the rounded rows, or the
        // rival's state after the tick (already pushed apart by the solve), would decide it differently
        float[] RawRival()
        {
            var k = ((Array)kField.GetValue(g)!).GetValue(1)!; var t = k.GetType();
            float F(string n) => (float)t.GetField(n)!.GetValue(k)!;
            var b = (KartBody)t.GetField("B")!.GetValue(k)!;
            return [F("X"), F("Y"), F("Z"), F("Psi"), F("Vx"), F("Vz"), F("Om") + b.Yk];
        }
        void Record() { rw.Add(Row(((RallyView)g.PhoneView(100, false)!).Me)); rrw.Add(Row(((RallyView)g.PhoneView(101, false)!).Me)); }
        g.BeforeCollide = _ => rx.Add(RawRival());
        Record();
        int seq = 0, T = Math.Max(runs.Sum(r => r.Ticks), rruns.Sum(r => r.Ticks));
        (int Ticks, float Steer, int Btn) At((int Ticks, float Steer, int Btn)[] rs, int t) { int c = 0; foreach (var r in rs) { c += r.Ticks; if (t < c) return r; } return (0, 0f, 0); }
        for (int t = 0; t < T; t++)
        {
            var a = At(runs, t); var b = At(rruns, t); ++seq;
            g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, (Buttons)a.Btn, a.Steer, 0, 0, seq), [101] = new PlayerInput(0, 0, (Buttons)b.Btn, b.Steer, 0, 0, seq) });
            Record();
        }
        return new { name = nm, car, rcar, runs = runs.Select(r => new object[] { r.Ticks, r.Steer, r.Btn }).ToArray(), rruns = rruns.Select(r => new object[] { r.Ticks, r.Steer, r.Btn }).ToArray(), rows = rw, rrows = rrw, rx, x0 };
    }

    // ---- where to drive: the straightest stretch of plain road (no gap, zone, element, roof), for the scripted drives ----
    float straightRel = 0f;
    for (int pass = 0; pass < 2 && straightRel == 0f; pass++)
    {
        float best = float.MaxValue;
        for (float s = 0; s < M.Length - 260f; s += 10f)
        {
            bool ok = true;
            for (float q = 0; q <= 260f && ok; q += 20f)
            {
                var pl = M.PositionAt(s + q, 0);
                var tp = M.Project(pl.X, pl.Z, -1, pl.Y);
                if (!M.HasGround(tp) || M.CeilingAt(tp) > 0 || MathF.Abs(M.RoadSlope(tp)) > (pass == 0 ? 0.04f : 0.07f) || tp.Half < 6f) ok = false;
                if (pass == 0)
                {
                    if (M.SurfaceAt(tp) != RallySurface.Road) ok = false;
                    foreach (var e in M.Elements) if (MathF.Abs(e.Smid - (s + q)) < e.Reach + 10f) ok = false;
                    foreach (var z in track.SurfaceZones) if (tp.U >= z.U0 - 0.5f && tp.U <= z.U1 + 0.5f) ok = false;
                    foreach (var r in track.Ramps) if (tp.U >= r.U0 - 1f && tp.U <= r.U1 + 1f) ok = false;
                }
            }
            if (!ok) continue;
            var a = M.PositionAt(s, 0); var b = M.PositionAt(s + 260f, 0);
            float h0 = MathF.Atan2(a.Tx, -a.Tz), worst = 0f;
            for (float q = 0; q <= 260f; q += 20f) { var c = M.PositionAt(s + q, 0); worst = MathF.Max(worst, MathF.Abs(RallyTrackModel.Wrap(MathF.Atan2(c.Tx, -c.Tz) - h0))); }
            if (worst < best) { best = worst; straightRel = M.RelToStart(s + 10f); }
        }
    }
    float R0 = straightRel;
    // the flattest stretch of plain road, for the hops (a trick landing needs level ground)
    float flatRel = R0 + 20f;
    {
        float bestSl = float.MaxValue;
        for (float s = 10f; s < M.Length - 100f; s += 5f)
        {
            float worst = 0f; bool ok = true;
            for (float q = 0; q <= 80f && ok; q += 8f)
            {
                var pl = M.PositionAt(s + q, 0); var tp = M.Project(pl.X, pl.Z, -1, pl.Y);
                if (!M.HasGround(tp) || M.CeilingAt(tp) > 0 || M.SurfaceAt(tp) != RallySurface.Road || tp.Half < 5f) { ok = false; break; }
                foreach (var e in M.Elements) if (MathF.Abs(e.Smid - (s + q)) < e.Reach + 8f) ok = false;
                foreach (var r in track.Ramps) if (tp.U >= r.U0 - 1f && tp.U <= r.U1 + 1f) ok = false;
                worst = MathF.Max(worst, MathF.Abs(M.RoadSlope(tp)));
            }
            if (ok && worst < bestSl) { bestSl = worst; flatRel = M.RelToStart(s); }
        }
    }
    var openSec = track.Sections.FirstOrDefault(s => s.RightEdge == RallyEdge.Open || s.LeftEdge == RallyEdge.Open);
    var rampOne = track.Ramps.Length > 0 ? track.Ramps[0] : null;

    // ---- generic scripted drives (on the straightest stretch) ----
    if (!labOnly) {
    scenarios.Add(Drive("straight", "dasher", R0, 0, 0, 0, [(480, 0f, A)]));
    scenarios.Add(Drive("slalom", "dasher", R0, 0, 20, 0, [(60, 0.5f, A), (60, -0.5f, A), (60, 0.8f, A), (60, -0.3f, A), (60, 0f, A), (60, 1f, A)]));
    noObs = true;
    scenarios.Add(NoObs(Drive("drift", "dasher", R0, 0, 22, 0, [(60, 0f, A), (200, 0.8f, A | B), (60, 0.2f, A), (120, -0.7f, A | B), (90, 0f, A)])));
    noObs = false;
    scenarios.Add(Drive("drift_windup", "windup", R0, 0, 22, 0, [(60, 0f, A), (180, -0.9f, A | B), (90, 0f, A)]));
    scenarios.Add(Drive("brake_reverse", "dasher", R0, 0, 24, 0, [(30, 0f, A), (150, 0f, B), (120, 0.4f, B), (60, 0f, 0)]));
    scenarios.Add(Drive("wall", "dasher", R0, 0, 25, 0.35f, [(300, 0f, A)]));
    scenarios.Add(Drive("verge_enter_stocking", "bigstocking", R0, 3, 23, 0.25f, [(60, 0f, A), (60, 0.2f, A), (240, 0f, A)]));
    scenarios.Add(Drive("verge_limit", "dasher", R0, 0, 25, 0.7f, [(500, 0f, A)]));
    scenarios.Add(Drive("verge_limit_windup", "windup", R0 + 100f, 0, 22, -0.8f, [(500, 0f, A)]));
    scenarios.Add(Drive("verge_graze", "snowplow", R0, 0, 22, 0.22f, [(45, 0f, A), (70, -0.6f, A), (200, 0f, A)]));
    scenarios.Add(Drive("verge_graze_comet", "cometsled", R0, 0, 25, 0.2f, [(40, 0f, A), (60, -0.5f, A), (200, 0f, A)]));
    scenarios.Add(Drive("verge_drift", "windup", R0, 0, 22, 0.15f, [(40, 0f, A), (100, 0.8f, A | B), (200, 0f, A)]));
    scenarios.Add(Drive("coast", "snowplow", R0, 0, 25, 0, [(300, 0f, 0)]));
    // solid roadside props (RallyObstacles): straight into a trunk on a straight stretch, and a glancing hit on another one
    var trunks = probe.Obstacles.Items.Where(o => o.Piece == 0 && o.Kind is RallyObstacleKind.Fir or RallyObstacleKind.SmallFir or RallyObstacleKind.LampPost)
        .Select(o => (O: o, Tp: M.Project(o.X, o.Z, -1, o.Y)))
        .Where(q => Enumerable.Range(-6, 8).All(j => MathF.Abs(M.PositionAt(q.Tp.S + j * 4f, 0).Curvature) < 0.004f)).Take(2).ToArray();
    if (trunks.Length > 0) scenarios.Add(Drive("trunk_head_on", "dasher", M.RelToStart(trunks[0].Tp.S) - 20f, trunks[0].Tp.D, 16, 0, [(75, 0f, A)]));
    if (trunks.Length > 1) scenarios.Add(Drive("trunk_glance", "snowplow", M.RelToStart(trunks[1].Tp.S) - 20f, trunks[1].Tp.D - MathF.Sign(trunks[1].Tp.D) * 1.1f, 18, 0, [(90, 0f, A)]));
    // the tunnel rock (RallyTunnelRock): from the verge straight into the headwall beside a mouth, and a slide into the jamb from the road
    foreach (var (bore, bi) in probe.Rock.Bores.Where(b => b.Piece == 0).Select((b, j) => (b, j)).Take(2))
    {
        float half = M.PositionAt(bore.S0, 0).Half;
        scenarios.Add(Drive($"tunnel_headwall_{bi}", "dasher", M.RelToStart(bore.S0) - 16f, -(half + 2.6f), 18, 0, [(80, 0f, A)]));
        scenarios.Add(Drive($"tunnel_jamb_{bi}", "cometsled", M.RelToStart(bore.S0) - 18f, half - 2f, 20, 0.3f, [(40, 0f, A), (50, 0.5f, A), (40, 0f, A)]));
    }
    // Santa's gifts: one taken, the next too soon after it (3 s cooldown), a later one taken again, one beside the line missed
    scenarios.Add(Auto("santa_gifts", "dasher", OnRoad(R0, 0, 18), 600, gifts: [(100, 0f), (150, 0.4f), (445, -0.3f), (475, 4.5f)]));
    scenarios.Add(Auto("santa_gifts_fast", "cometsled", OnRoad(R0, 0, 26), 300, gifts: [(60, 1f), (240, -1f)]));
    if (openSec is not null) scenarios.Add(Drive("open_edge", "dasher", RelOf(openSec.U0) + 20f, 0, 22, 0, [(100, 0.15f, A), (200, 0f, A)]));
    if (rampOne is not null)
    {
        scenarios.Add(Drive("jump", "dasher", RelOf(rampOne.U0) - 150f, 0, 20, 0, [(500, 0f, A)]));
        scenarios.Add(Drive("jump_stocking", "bigstocking", RelOf(rampOne.U0) - 150f, 0, 20, 0, [(500, 0f, A)]));
    }

    }
    // ---- surface zones: a drive through the first zone of each surface ----
    var doneSurf = new HashSet<RallySurface>();
    foreach (var z in track.SurfaceZones)
    {
        if (!doneSurf.Add(z.Surface) || z.Surface == RallySurface.Road) continue;
        if (labOnly && z.Surface is not (RallySurface.Mud or RallySurface.Slush)) continue;
        string sn = z.Surface.ToString().ToLowerInvariant();
        float rel = StartBefore(M.SAtU(z.U0), 40f);
        scenarios.Add(Auto("zone_" + sn, "dasher", OnRoad(rel, 0, 20), 330));
        if (z.Surface is RallySurface.Ice or RallySurface.Icing or RallySurface.Oil)
            scenarios.Add(Auto("zone_" + sn + "_comet", "cometsled", OnRoad(rel, 0, 22), 330));
        if (z.Surface is RallySurface.Mud or RallySurface.Slush or RallySurface.Jelly or RallySurface.DeepSnow)
            scenarios.Add(Auto("zone_" + sn + "_plow", "snowplow", OnRoad(rel, 0, 20), 330));
        scenarios.Add(Drive("zone_" + sn + "_slide", "dasher", rel, 0, 22, 0, [(130, 0f, A), (90, 0.7f, A), (110, -0.7f, A)]));
    }

    // ---- slopes and banks ----
    if (!labOnly) {
        float bestUp = 0, bestDown = 0, sUp = 0, sDown = 0, bestBank = 0, sBank = 0;
        for (float s = 20f; s < M.Length - 120f; s += 4f)
        {
            float sum = 0; bool ok = true; float bankMax = 0;
            for (float q = 0; q <= 80f && ok; q += 8f)
            {
                var pl = M.PositionAt(s + q, 0); var tp = M.Project(pl.X, pl.Z, -1, pl.Y);
                if (!M.HasGround(tp) || M.CeilingAt(tp) > 0) { ok = false; break; }
                foreach (var r in track.Ramps) if (tp.U >= r.U0 - 1f && tp.U <= r.U1 + 1f) ok = false;
                foreach (var e in M.Elements) if (MathF.Abs(e.Smid - (s + q)) < e.Reach + 5f) ok = false;
                sum += M.RoadSlope(tp); bankMax = MathF.Max(bankMax, MathF.Abs(tp.Bank));
            }
            if (!ok) continue;
            float mean = sum / 11f;
            if (mean > bestUp) { bestUp = mean; sUp = s; }
            if (mean < bestDown) { bestDown = mean; sDown = s; }
            if (bankMax > bestBank) { bestBank = bankMax; sBank = s; }
        }
        if (bestUp > 0.02f) { scenarios.Add(Auto("slope_up", "dasher", OnRoad(M.RelToStart(sUp) - 10f, 0, 14), 330)); scenarios.Add(Auto("slope_up_coast", "snowplow", OnRoad(M.RelToStart(sUp) - 10f, 0, 22), 360, coastAfter: 60)); }
        if (bestDown < -0.02f) { scenarios.Add(Auto("slope_down", "dasher", OnRoad(M.RelToStart(sDown) - 10f, 0, 14), 330)); scenarios.Add(Auto("slope_down_coast", "dasher", OnRoad(M.RelToStart(sDown) - 10f, 0, 8), 360, coastAfter: 30)); }
        if (bestBank > 0.03f) { scenarios.Add(Auto("bank_turn", "dasher", OnRoad(M.RelToStart(sBank) - 25f, 0, 18), 360)); scenarios.Add(Auto("bank_turn_windup", "windup", OnRoad(M.RelToStart(sBank) - 25f, 0, 18), 360)); }
        Console.WriteLine($"{name}: slope up {bestUp:F3} down {bestDown:F3} bank {bestBank:F3}");
    }

    // ---- elements: an autopilot drive through each kind (first of its kind on the main road) ----
    foreach (var grp in M.Elements.Where(_ => !labOnly).GroupBy(e => e.Data.Kind))
    {
        int c = 0;
        foreach (var e in grp.Take(2))
        {
            float rel = StartBefore(e.S0, 45f);
            bool hazard = RallyElementKinds.IsHazard(e.Kind);
            // drive at the blade, the arm (through its sweep, clear of the solid hub post on the road edge), the icicle
            float aimD = !hazard || e.Kind == RallyElementKind.SnowballCannon ? 0f
                : e.Kind is RallyElementKind.SpinBlade or RallyElementKind.SwingArm ? e.LatMid * MathF.Max(0f, e.Half - e.PostRadius - 1.8f) : e.LatMid * e.Half * 0.8f;
            scenarios.Add(Auto($"el_{grp.Key}{(c == 0 ? "" : "_" + c)}", "dasher", OnRoad(rel, aimD * 0.5f, 20), e.Kind == RallyElementKind.Icicle ? 250 : 330, aimD: aimD));
            if (e.Critter is { } cr)
            {
                // critters: every start distance up to 144 m further back; the drives kept are from the middle of a run of hits (or of misses), so
                // a graze (a few cm decide) is not one of them: the port must hit the same beings on the same tick
                var runs = new List<(int Off, bool Hit, object Sc)>();
                for (int off = 1; off <= 144; off++)
                {
                    var sc = Auto($"el_{grp.Key}{(c == 0 ? "" : "_" + c)}_o{off}", "gingersnap", OnRoad(StartBefore(e.S0, 45f + off), aimD * 0.5f, 20), 330, aimD: aimD);
                    runs.Add((off, lastAutoDrops > 0, sc));
                }
                bool Steady(int i) => i >= 2 && i < runs.Count - 2 && Enumerable.Range(i - 2, 5).All(j => runs[j].Hit == runs[i].Hit);
                int hitsKept = 0, missKept = 0, lastHit = -99, lastMiss = -99;
                for (int i = 0; i < runs.Count; i++)
                {
                    if (!Steady(i)) continue;
                    if (runs[i].Hit && hitsKept < 3 && i - lastHit > 4) { scenarios.Add(runs[i].Sc); hitsKept++; lastHit = i; }
                    else if (!runs[i].Hit && missKept < 2 && i - lastMiss > 8) { scenarios.Add(runs[i].Sc); missKept++; lastMiss = i; }
                }
                Console.WriteLine($"{name}: {e.Data.Id} ({e.Data.Kind}) hits kept {hitsKept} of {runs.Count(r => r.Hit)}, misses kept {missKept}");
                // the yeti's snow slide is a slow strip, not a hit: drives on its side of the road from further and further back, so they reach
                // it while the snow lies, while it melts and after it has gone (every drive starts at clock 0)
                if (cr.Kind == RallyElementKind.Yeti)
                {
                    float sd = cr.Side * e.Half * 0.6f;
                    foreach (float back in new[] { 30f, 55f, 80f, 110f, 130f })
                        scenarios.Add(Auto($"el_{grp.Key}{(c == 0 ? "" : "_" + c)}_snow{(int)back}", "dasher", OnRoad(StartBefore(e.S0, back), sd * 0.5f, 18), (int)((back + 40f) / 18f * 60f), aimD: sd, stride: 2));
                }
            }
            else if (e.Kind is RallyElementKind.SnowballCannon or RallyElementKind.Icicle)
            {
                // the timing decides: scan the start distance for drives that really get hit (and keep two that do, plus two that do not)
                int hitsKept = 0, missKept = 0;
                for (float off = 1f; off <= 150f && (hitsKept < 2 || missKept < 2); off += 1f)
                {
                    int tk = e.Kind == RallyElementKind.Icicle ? 250 : 330;
                    var sc = Auto($"el_{grp.Key}{(c == 0 ? "" : "_" + c)}_o{(int)off}", "gingersnap", OnRoad(StartBefore(e.S0, 45f + off), aimD * 0.5f, 20), tk, aimD: aimD);
                    if (lastAutoDrops > 0 && hitsKept < 2) { scenarios.Add(sc); hitsKept++; }
                    else if (lastAutoDrops == 0 && missKept < 2 && off > 20f) { scenarios.Add(sc); missKept++; }
                }
                Console.WriteLine($"{name}: {e.Data.Id} hits kept {hitsKept}");
            }
            else if (e.Kind is RallyElementKind.Drawbridge or RallyElementKind.Trapdoor or RallyElementKind.MovingPlatform || hazard)
                foreach (float off in hazard ? new[] { 3f, 6f, 9f, 12f, 15f, 18f } : new[] { 4f, 9f, 15f })
                    scenarios.Add(Auto($"el_{grp.Key}{(c == 0 ? "" : "_" + c)}_p{(int)off}", "gingersnap", OnRoad(StartBefore(e.S0, 45f + off), aimD * 0.5f, 20), 330, aimD: aimD));
            c++;
        }
    }

    // ---- speed strips (docs/RALLY.md "Speed strips"): per strip on the main road an autopilot drive through it (entry, effect, afterglow end);
    // a boost strip also coasting (no throttle: the strip pushes), braking on it (no push), drifting over it; a slow strip also from above
    // the cap (the bleed) and with the heavy car; every strip driven against the road (dir test), a creep start on it from rest (a kart
    // slower than 1 m/s always matches, backwards and forwards) and a hop that lands on it (no effect in the air). Stride 2 and the sim's
    // `strip` events, so the onset can be compared tick for tick.
    if (!labOnly || strips)
        foreach (var e in M.Elements.Where(e => e.Kind is RallyElementKind.BoostStrip or RallyElementKind.SlowStrip))
        {
            if (labOnly && e.Dir == 1f) continue;                // the lab only adds the changed directions
            string id = e.Data.Id; bool boost = e.Kind == RallyElementKind.BoostStrip;
            float aimD = e.LatMid * e.Half, len = e.S1 - e.S0;
            int tk = (int)((35f + len + 30f) / 18f * 60f);       // through it and 30 m on (the afterglow ends), not into the next element
            Console.WriteLine($"{name}: strip {id} {e.Data.Kind} s {e.S0:F0}..{e.S1:F0} ({len:F0} m) lat {e.LatMin}..{e.LatMax} mult {e.Mult} dir {e.Dir}");
            scenarios.Add(Auto($"strip_{id}", "dasher", OnRoad(StartBefore(e.S0, 35f), aimD * 0.5f, 18), tk, aimD: aimD, stride: 2, look: 5f, withEv: true));
            if (boost)
            {
                scenarios.Add(Auto($"strip_{id}_coast", "snowplow", OnRoad(StartBefore(e.S0, 35f), aimD * 0.5f, 16), tk, aimD: aimD, coastAfter: 0, stride: 2, look: 5f, withEv: true));
                int braked = 0;
                scenarios.Add(Auto($"strip_{id}_brake", "dasher", OnRoad(StartBefore(e.S0, 35f), aimD * 0.5f, 18), tk, aimD: aimD, stride: 2, look: 5f, withEv: true,
                    over: (t, m, st, b) => m.St == 1 && braked++ < 30 ? (st, B) : (st, b)));
                // a drift across it: kick in (steer 0.5) 8 m before the strip on its left edge, then hold the widest line (steer -1 against the drift)
                float dl = e.LatMin * e.Half + 0.6f;
                noObs = true;
                scenarios.Add(NoObs(Auto($"strip_{id}_drift", "windup", OnRoad(StartBefore(e.S0, 35f), dl * 0.5f, 19), tk, aimD: dl, stride: 2, look: 5f, withEv: true,
                    over: (t, m, st, b) => m.S_ > e.S0 - 8f && m.S_ < e.S0 + len * 0.8f ? (m.S == 1 ? -1f : 0.5f, A | B) : (st, b))));
                noObs = false;
            }
            else
            {
                scenarios.Add(Auto($"strip_{id}_fast", "cometsled", OnRoad(StartBefore(e.S0, 35f), aimD, 48), Math.Min(tk, 150), aimD: aimD, stride: 2, withEv: true));     // 2.5 s: at 48 m/s it is far past the strip by then
                scenarios.Add(Auto($"strip_{id}_plow", "snowplow", OnRoad(StartBefore(e.S0, 50f), aimD * 0.5f, 20), tk, aimD: aimD, stride: 2, withEv: true));
            }
            scenarios.Add(Drive($"strip_{id}_against", "dasher", M.RelToStart(e.S1) + 6f, aimD, 12, MathF.PI, [(60 + (int)(len * 4f), 0f, A)], withEv: true, stride: 2));
            scenarios.Add(Drive($"strip_{id}_creep_back", "dasher", M.RelToStart(e.Smid), aimD, 0, MathF.PI, [(120, 0f, A)], withEv: true, stride: 2));
            scenarios.Add(Drive($"strip_{id}_creep", "dasher", M.RelToStart(e.S0) + 1f, aimD, 0, 0, [(150, 0f, A)], withEv: true, stride: 2));
            scenarios.Add(Auto($"strip_{id}_air", "dasher", g =>
            {
                var pl = M.PositionAt(e.S0 - 6f, aimD);
                g.DebugLaunch(100, pl.X, pl.Y + 0.1f, pl.Z, pl.Tx * 20f * Sc, 6f * Sc, pl.Tz * 20f * Sc);
            }, tk / 2, aimD: aimD, stride: 2, withEv: true));
        }

    // ---- shortcuts ----
    for (int r = 1; r < P.Length && !labOnly; r++)
    {
        var rp = P[r];
        // 45 m before the fork; before the launch pad when one throws the karts over a gap right in front of it (the floe: a kart placed in
        // the pad's flight zone at 20 m/s would drop into the gap)
        float back = 45f;
        foreach (var pe in M.Elements.Where(e => e.Kind == RallyElementKind.LaunchPad))
        {
            float ahead = rp.FromRel - M.RelToStart(pe.S0);
            if (ahead > 0f && ahead < 150f) back = MathF.Max(back, ahead + 60f);
        }
        float rel = WrapRel(rp.FromRel - back);
        // through a narrow bore (RallyTunnelRock: its lining is a wall) the autopilot looks less far ahead, so it keeps off the lining in the bends
        // (a scrape along it turns the float32 difference of the first touch into metres by the rejoin)
        float look = probe.Rock.Bores.Any(b => b.Piece == r) ? 5f : 8f;
        scenarios.Add(Auto("route_" + rp.RouteId, "dasher", OnRoad(rel, 0, 20), (int)((rp.Length + 25f + back) / 18f * 60f), route: r, look: look));
        scenarios.Add(Auto("route_" + rp.RouteId + "_heavy", "snowplow", OnRoad(rel, 0, 18), (int)((rp.Length + 25f + back) / 16f * 60f), route: r));
        scenarios.Add(Auto("route_" + rp.RouteId + "_placed", "dasher", OnRoute(rp.RouteId, 3f, 0, 18), (int)((rp.Length + 60f) / 18f * 60f), route: r));
        scenarios.Add(Auto("fork_pass_" + rp.RouteId, "dasher", OnRoad(rel, 0, 20), 330));            // stays on the main road past the fork
        scenarios.Add(Auto("route_" + rp.RouteId + "_late", "dasher", OnRoad(WrapRel(rp.FromRel - 25f), 2.5f, 20), (int)((rp.Length + 70f) / 18f * 60f), route: r));
    }

    // ---- multi-story crossing and tunnels: through the section with the roof ----
    {
        var tun = track.Sections.Where(s => s.Ceiling > 0 && !labOnly).ToArray();
        foreach (var ts in tun)
        {
            float s0 = M.SAtU(ts.U0), s1 = M.SAtU(ts.U1);
            int tk = (int)((s1 - s0 + 90f) / 16f * 60f);
            scenarios.Add(Auto("tunnel_" + ts.Id, "dasher", OnRoad(StartBefore(s0, 40f), 0, 18), tk));
            scenarios.Add(Auto("tunnel_" + ts.Id + "_jump", "dasher", g =>
            {
                var pl = M.PositionAt(s0 + (s1 - s0) * 0.3f, 0);
                g.DebugLaunch(100, pl.X, pl.Y + 0.2f, pl.Z, pl.Tx * 14f * Sc, 21f * Sc, pl.Tz * 14f * Sc);
            }, 240));
        }
    }

    // ---- a hop on the straight with a trick: brake held in the air, then the flat landing's boost (a launch at 7 m/s up, 25 m/s along the road,
    //      both times JingleRally.SpeedScale: the same arc at rally speed) ----
    if (!labOnly)
    {
        Action<JingleRally> Hop(float vy) => g =>
        {
            var pl = M.PositionAt(M.WrapS(M.StartS + flatRel + 10f), 0);
            g.DebugLaunch(100, pl.X, pl.Y + 0.05f, pl.Z, pl.Tx * 25f * Sc, vy * Sc, pl.Tz * 25f * Sc);
        };
        scenarios.Add(Auto("trick_hop", "dasher", Hop(7f), 200, trick: true));
        scenarios.Add(Auto("trick_hop_big", "bigstocking", Hop(7.5f), 200, trick: true));
        scenarios.Add(Auto("hop_notrick", "dasher", Hop(7f), 200));
        scenarios.Add(Auto("trick_hop_short", "dasher", Hop(5f), 200, trick: true));
    }
    // ---- a jump with a trick: brake held in the air, then the landing boost ----
    foreach (var r in track.Ramps.Take(labOnly ? 0 : 2))
    {
        float rel = StartBefore(M.SAtU(r.U0), 100f);
        scenarios.Add(Auto("jump_trick", "dasher", OnRoad(rel, 0, 20), 480, trick: true));
        scenarios.Add(Auto("jump_notrick", "dasher", OnRoad(rel, 0, 20), 480));
        break;
    }
    foreach (var e in M.Elements.Where(e => e.Kind == RallyElementKind.LaunchPad && !labOnly).Take(3))
        scenarios.Add(Auto($"pad_trick_{e.Data.Id}", "dasher", OnRoad(StartBefore(e.S0, 60f), 0, 20), 480, trick: true));

    var duels = new List<object>();
    if (!labOnly) {
    duels.Add(Duel("rear_end", "dasher", (R0, 0, 24, 0), "snowplow", (R0 + 7, 0, 8, 0), [(300, 0f, A)], [(300, 0f, 0)]));
    duels.Add(Duel("rear_end_offset", "gingersnap", (R0, -1, 24, 0), "bigstocking", (R0 + 7, 0.2f, 8, 0), [(300, 0f, A)], [(300, 0f, 0)]));
    duels.Add(Duel("side_swipe", "dasher", (R0 + 20, -1.9f, 22, 0), "cometsled", (R0 + 20, 0.4f, 22, 0), [(30, 0f, A), (50, 0.9f, A), (160, 0f, A)], [(240, 0f, A)]));
    duels.Add(Duel("side_swipe_light", "snowplow", (R0 + 20, 1.9f, 20, 0), "gingersnap", (R0 + 20, -0.4f, 20, 0), [(30, 0f, A), (50, -0.9f, A), (160, 0f, A)], [(240, 0f, A)]));
    duels.Add(Duel("brake_into", "dasher", (R0 + 10, 0, 22, 0), "dasher", (R0 + 12, 0.3f, 4, 0), [(60, 0f, A), (120, 0f, A)], [(180, 0f, 0)]));     // 3 s: an off-centre hit turns the kart, and far beyond the hit 2 mm of rounding in the view decide whether it catches a boost strip
    }

    var cars = RallyCars.All.Select(c => new { id = c.Id, top = c.Top, acc = c.Acc, yaw = c.Yaw, grip = c.Grip, drift = c.DriftCharge, ignore = c.Ignore, ice = c.IceGrip, lift = c.JumpLift, mass = c.Weight_, rallyTop = c.RallyTop, rallyAcc = c.RallyAcc, rallyIce = c.RallyIceGrip }).ToArray();
    Console.WriteLine($"{name}: lap {M.Length:F1} m; {P.Length} pieces; {scenarios.Count} scenarios, {duels.Count} duels, {probes.Count} probes, {elemProbes.Count} element probes; straight at rel {R0:F0}");
    return new { name, track = embed ? JsonNode.Parse(PhoneJson(track)) : null, length = M.Length, startS = M.StartS, count = M.Count, straightRel = R0, cars, probes, elemProbes, duels, scenarios };
}

// the lab: Santa's Workshop Run with mud and slush on the opening parade (so those surfaces are covered; each leaves a clear lane, the centreline
// runs over both), and a trapdoor-free, roof-free test bed
RallyTrack Lab()
{
    var j = JsonNode.Parse(RallyTrackLoader.ToJson(RallyTracks.Get(RallyTracks.DefaultId)))!.AsObject();
    var zones = j["surfaceZones"]!.AsArray();
    zones.Add(JsonNode.Parse("""{"u0":0.4,"u1":2.2,"surface":"mud","latMin":-1,"latMax":0.45}"""));
    zones.Add(JsonNode.Parse("""{"u0":2.6,"u1":4.4,"surface":"slush","latMin":-0.45,"latMax":1}"""));
    return RallyTrackLoader.Load(j.ToJsonString());
}

// the strip lab: Toyland Circuit with the strip directions changed (none of the shipped strips is one-way against the road or two-way)
RallyTrack StripLab()
{
    var j = JsonNode.Parse(RallyTrackLoader.ToJson(RallyTracks.Get(RallyTracks.ToylandId)))!.AsObject();
    foreach (var e in j["elements"]!.AsArray())
    {
        var o = e!.AsObject();
        if (o["kind"]?.GetValue<string>() is not ("boostStrip" or "slowStrip")) continue;
        var vals = o["values"] as JsonObject ?? (JsonObject)(o["values"] = new JsonObject());
        string id = o["id"]!.GetValue<string>();
        if (id is "candyRun" or "syrupAvalanche") vals["dir"] = -1;
        else if (id is "trainRun") vals["dir"] = 0;
    }
    j["id"] = "lab-strips";
    return RallyTrackLoader.Load(j.ToJsonString());
}

suites.Add(BuildSuite(RallyTracks.DefaultId, RallyTracks.Get(RallyTracks.DefaultId), false));
suites.Add(BuildSuite(RallyTracks.ToylandId, RallyTracks.Get(RallyTracks.ToylandId), false));
suites.Add(BuildSuite("lab", Lab(), true, true));
suites.Add(BuildSuite("lab-strips", StripLab(), true, true, strips: true));
File.WriteAllText(Path.Combine(root, "web", "test", "rally-vectors.json"), JsonSerializer.Serialize(new { suites }, new JsonSerializerOptions { WriteIndented = false }));
Console.WriteLine($"wrote {suites.Count} suites");

// optional: a 36-kart pile-up for the phone predictor's bump test (not committed, about 1 MB):
//   dotnet run --project tools/rally-phone -- <repo root> --pileup <ticks> <up> [sign] [ram]
// Kart 100 is a human driven by a centre-line autopilot whose input is decided at tick t and reaches the sim `up` ticks later;
// the other 35 are the sim's bots. Per tick: the input, and the phone view of kart 100 (me and near as arrays). The track is Santa's Workshop Run.
int pi = Array.IndexOf(args, "--pileup");
if (pi >= 0)
{
    var track = RallyTracks.Get(RallyTracks.DefaultId);
    var g0 = new JingleRally { Options = new RallyOptions { NoLooseProps = true, Track = track } };
    g0.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
    var M = g0.Model;
    int ticks = int.Parse(args[pi + 1]); int up = int.Parse(args[pi + 2]); float sign = args.Length > pi + 3 ? float.Parse(args[pi + 3]) : 1f; bool ram = args.Length > pi + 4 && args[pi + 4] == "ram";
    var players = new List<MinigamePlayer> { new(100, 0, "H", "av", false) };
    for (int b = 1; b < 36; b++) players.Add(new MinigamePlayer(100 + b, b, "B" + b, "bv", true));
    var g = new JingleRally { Options = new RallyOptions { NoLooseProps = true, Track = track, Cars = new Dictionary<int, string> { [100] = "dasher" } } };
    g.Start(players, 4, false);
    var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(7 + p.PlayerId));
    var queue = new Queue<(float St, int Btn)>();
    for (int i = 0; i < up; i++) queue.Enqueue((0f, 0));
    var frames = new List<object>(); var seqn = 0;
    for (int t = 0; t < ticks; t++)
    {
        var v = (RallyView)g.PhoneView(100, false)!; var m = v.Me;
        var pc = M.Pieces[Math.Clamp(m.Rt, 0, M.Pieces.Length - 1)];
        var tp = pc.Project(m.X, m.Z, -1, m.Y);
        float fx = MathF.Sin(m.H), fz = -MathF.Cos(m.H);
        float sp = MathF.Sqrt(m.Vx * m.Vx + m.Vz * m.Vz);
        var aim = pc.PositionAt(tp.S + 8f + sp * 0.5f, -tp.D * 0.3f);                  // a point ahead, a little toward the centre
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
        frames.Add(new { t, st = MathF.Round(st, 3), btn, me = new[] { m.X, m.Y, m.Z, m.H, m.Vx, m.Vy, m.Vz, m.Om, m.Gr, m.Dr, m.Bo, m.Sf, m.S, m.D, m.Car, m.Gh, m.Rt },
            near = v.Near.Select(n => new float[] { n.Id, n.X, n.Y, n.Z, n.H, n.Sp, n.S, n.Car, n.Gh }).ToArray() });
        var (ast, abtn) = queue.Dequeue();
        var all = new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, (Buttons)abtn, ast, 0, 0, ++seqn) };
        foreach (var bp in players) if (bp.IsBot) all[bp.PlayerId] = g.BotInput(bp.PlayerId, rngs[bp.PlayerId], BotSkill.Normal);
        g.Tick(all);
    }
    File.WriteAllText(Path.Combine(root, "web", "test", $"rally-pileup-u{up}{(ram ? "r" : "")}.json"), JsonSerializer.Serialize(new { up, frames }));
    Console.WriteLine($"pileup: {frames.Count} frames");
}

/// <summary>JingleRally with JingleRally.OnTick spelled out (private steps through reflection) so a duel can record the rival as each substep's
/// Collide sees it: after both karts stepped, before the contact solve. The phone port collides against that state; the rival's state after
/// the tick is already pushed apart, and replaying it would decide a light swipe by the solve's own separation. Keep in step with OnTick.</summary>
sealed class DuelRally : JingleRally
{
    const System.Reflection.BindingFlags Priv = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    static System.Reflection.MethodInfo M(string n) => typeof(JingleRally).GetMethod(n, Priv)!;
    static readonly System.Reflection.MethodInfo ReadInputM = M("ReadInput"), StepKartM = M("StepKart"), CollideM = M("Collide"), PostKartM = M("PostKart"),
        CritterTickM = M("CritterTick"), SantaTickM = M("SantaTick"), RankM = M("Rank"), DuskTickM = M("DuskTick");
    static readonly System.Reflection.FieldInfo TField = typeof(JingleRally).GetField("_t", Priv)!;
    /// <summary>Called before each substep's Collide with the substep index.</summary>
    public Action<int>? BeforeCollide;
    protected override void OnTick(PlayerInput[] inputs)
    {
        TField.SetValue(this, TickNo * Dt);
        for (int i = 0; i < N; i++) ReadInputM.Invoke(this, [i, inputs[i]]);
        const int sub = 2;
        float dt = Dt / sub;
        for (int s = 0; s < sub; s++)
        {
            for (int i = 0; i < N; i++) StepKartM.Invoke(this, [i, dt]);
            BeforeCollide?.Invoke(s);
            CollideM.Invoke(this, null);
        }
        for (int i = 0; i < N; i++) PostKartM.Invoke(this, [i]);
        CritterTickM.Invoke(this, null); SantaTickM.Invoke(this, null); RankM.Invoke(this, null); DuskTickM.Invoke(this, null);
        if (!Practice) CheckEnd();
    }
}
