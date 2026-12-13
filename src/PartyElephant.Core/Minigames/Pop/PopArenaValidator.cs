using System.Text.RegularExpressions;

namespace PartyElephant.Core.Minigames;

/// <summary>Every rule an arena must satisfy (docs/POP_ARENA.md "Validator rules"). Returns the list of problems; empty = valid.</summary>
public static class PopArenaValidator
{
    public static readonly string[] ElementKinds =
    [
        "rotatingDisc", "icePlate", "spinBlade", "swingArm", "snowballCannon", "icicle", "train", "switchPlate", "trapdoor", "conveyor", "press",
        "launchPad", "drum", "boostStrip", "slowStrip", "giftBox",
    ];
    private static readonly Regex Barrier = new("guard ?rail|railing|fence|barrier wall|barricade", RegexOptions.IgnoreCase);
    private static readonly Regex Pillar = new("pillar|column|stilt|\\bpiers?\\b|\\blegs?\\b|garage|parking|concrete|lamp ?posts?|storey|multi-?stor|scaffold", RegexOptions.IgnoreCase);
    public static readonly string[] Supports = ["terrain", "rock", "ice", "bridge", "stack", "cable"];
    private const int MaxBridges = 2;
    public const float MaxSolidLength = 30f, MaxSlope = 0.36f;

    public static IReadOnlyList<string> Validate(PopArena a)
    {
        var errs = new List<string>();
        void Err(string s) { if (errs.Count < 200) errs.Add(s); }
        try { Check(a, Err); }
        catch (Exception e) when (e is not OutOfMemoryException) { Err($"internal: {e.GetType().Name} {e.Message}"); }
        return errs;
    }

    private static void Area(PopAreaBase s, string at, Action<string> err, bool needMaterial = true)
    {
        void F(float v, string n) { if (!float.IsFinite(v) || MathF.Abs(v) > 400f) err($"{at}.{n}: {v} is not a sane number"); }
        F(s.X, "x"); F(s.Z, "z"); F(s.R, "r"); F(s.Hx, "hx"); F(s.Hz, "hz"); F(s.Heading, "heading");
        switch (s.Shape)
        {
            case "disc": if (s.R <= 0f) err($"{at}: a disc needs r > 0"); break;
            case "rect": if (s.Hx <= 0f || s.Hz <= 0f) err($"{at}: a rect needs hx and hz > 0"); break;
            case "ring": if (s.R0 < 0f || s.R1 <= s.R0) err($"{at}: a ring needs 0 <= r0 < r1"); break;
            default: err($"{at}.shape: '{s.Shape}' is not disc, rect or ring"); break;
        }
        if (s.MinPlayers < 1 || s.MinPlayers > 36) err($"{at}.minPlayers: 1..36");
        if (needMaterial && string.IsNullOrWhiteSpace(s.Material)) err($"{at}: material hint missing (realistic PBR material for the art step)");
    }

    private static void Check(PopArena a, Action<string> err)
    {
        if (string.IsNullOrWhiteSpace(a.Id)) err("id: required");
        if (a.Rings.Length == 0) err("rings: at least one");
        else
        {
            if (a.Rings[0].MinPlayers != 1) err("rings[0].minPlayers: must be 1");
            for (int i = 1; i < a.Rings.Length; i++)
                if (a.Rings[i].R <= a.Rings[i - 1].R || a.Rings[i].MinPlayers <= a.Rings[i - 1].MinPlayers) err($"rings[{i}]: must be bigger and need more players than the ring before");
            if (a.Rings[0].R < 20f) err("rings[0].r: the core must be at least 20 m");
            if (a.Rings[^1].R > 110f) err("rings: the arena may not be wider than 110 m");
        }
        if (a.Rim.Kind is not ("wall" or "open")) err("rim.kind: wall or open");
        if (a.Rim.Kind == "wall" && (a.Rim.Height < 4f || a.Rim.Height > 40f)) err("rim.height: 4..40 for a wall rim");
        if (a.TimeLimit < 60f || a.TimeLimit > 600f) err("timeLimit: 60..600 s");
        if (a.SpawnInset < 3f || a.SpawnInset > 20f) err("spawnInset: 3..20 m");
        if (a.ShakeSeconds < 2f || a.ShakeSeconds > 10f) err("shakeSeconds: 2..10");
        foreach (float s in a.Shakes) if (s < 0.1f || s > 0.9f) err($"shakes: {s} outside 0.1..0.9");
        for (int i = 1; i < a.Shakes.Length; i++) if (a.Shakes[i] - a.Shakes[i - 1] < 0.2f) err("shakes: at least 0.2 of the match apart (and in order)");
        foreach (var (c, i) in a.Closings.Select((c, i) => (c, i)))
        {
            if (c.R < 8f) err($"closings[{i}].r: at least 8 m (the final fight needs room)");
            if (c.At < 0.1f || c.At > 0.95f) err($"closings[{i}].at: 0.1..0.95");
            if (c.Kind is not ("cocoa" or "gates")) err($"closings[{i}].kind: cocoa or gates");
            if (c.Warn < 3f || c.Warn > 20f) err($"closings[{i}].warn: 3..20 s");
        }
        foreach (int n in new[] { 1, 8, 9, 20, 21, 36 })
        {
            var ap = a.Closings.Where(c => c.MinPlayers <= n && n <= c.MaxPlayers).OrderBy(c => c.At).ToList();
            for (int i = 1; i < ap.Count; i++) if (ap[i].R >= ap[i - 1].R) err($"closings: for {n} players the stage at {ap[i].At} (r {ap[i].R}) is not smaller than the one before");
        }

        void Unique(IEnumerable<string> ids, string what) { foreach (var g in ids.Where(s => s != "").GroupBy(s => s).Where(g => g.Count() > 1)) err($"{what}: duplicate id '{g.Key}'"); }
        Unique(a.Floors.Select(f => f.Id), "floors"); Unique(a.Ramps.Select(f => f.Id), "ramps"); Unique(a.Spirals.Select(f => f.Id), "spirals");
        Unique(a.Solids.Select(f => f.Id), "solids"); Unique(a.Elements.Select(f => f.Id), "elements"); Unique(a.ItemBoxes.Select(f => f.Id), "itemBoxes");
        if (a.Floors.Length == 0) err("floors: at least one");

        for (int i = 0; i < a.Floors.Length; i++)
        {
            var f = a.Floors[i]; string at = $"floors[{i}] '{f.Id}'";
            Area(f, at, err);
            if (f.Id == "") err($"{at}: id required");
            bool raised = f.Y > 0.5f || f.LiftY > 0.5f;
            if (raised && !Supports.Contains(f.Support)) err($"{at}.support: a raised floor needs a support hint (terrain, rock, ice, bridge, stack or cable), no pillars");
            if (Pillar.IsMatch(f.Id + " " + f.Support + " " + f.Note + " " + f.Material)) err($"{at}: raised ground rests on terrain, never on pillars, columns or garage-like structures");
            if (f.Y < -2f || f.Y > 40f) err($"{at}.y: -2..40 m");
            if (f.Reach is not ("ramp" or "bounce" or "lift" or "none")) err($"{at}.reach: ramp, bounce, lift or none");
            if (f.LiftPeriod > 0f && (f.LiftPeriod < 4f || f.LiftPeriod > 40f || MathF.Abs(f.LiftY - f.Y) < 1f || MathF.Abs(f.LiftY - f.Y) > 12f)) err($"{at}: a lift needs period 4..40 s and a travel of 1..12 m");
            if (f.TrapPeriod > 0f && (f.TrapPeriod < 3f || f.TrapOpen < 0.15f || f.TrapOpen > 0.6f)) err($"{at}: a trap floor needs period >= 3 s and open 0.15..0.6");
        }
        foreach (var (r, i) in a.Ramps.Select((r, i) => (r, i)))
        {
            string at = $"ramps[{i}] '{r.Id}'";
            if (r.Length < 4f || r.Width < 5f || r.Width > 24f) err($"{at}: length >= 4 m, width 5..24 m");
            else if (MathF.Abs(r.Y1 - r.Y0) / r.Length > MaxSlope) err($"{at}: slope {MathF.Abs(r.Y1 - r.Y0) / r.Length:F2} is steeper than {MaxSlope}");
            if (string.IsNullOrWhiteSpace(r.Material)) err($"{at}: material hint missing");
            if (r.Y1 > 0.5f && !Supports.Contains(r.Support)) err($"{at}.support: a ramp needs a support hint (terrain, rock, ice, bridge or stack)");
            if (Pillar.IsMatch(r.Id + " " + r.Support + " " + r.Note + " " + r.Material)) err($"{at}: ramps are cut into terrain, no pillars or garage structures");
        }
        foreach (var (s, i) in a.Spirals.Select((r, i) => (r, i)))
        {
            string at = $"spirals[{i}] '{s.Id}'";
            if (s.Radius < 5f || s.Width < 5f || s.Width > 14f || s.Width * 0.5f >= s.Radius) err($"{at}: radius >= 5 m, width 5..14 m and less than twice the radius");
            else
            {
                float len = s.Radius * MathF.Abs(s.Sweep);
                if (len < 4f || MathF.Abs(s.Sweep) > 4 * MathF.PI) err($"{at}: sweep too short or more than two turns");
                else if (MathF.Abs(s.Y1 - s.Y0) / len > MaxSlope) err($"{at}: slope {MathF.Abs(s.Y1 - s.Y0) / len:F2} is steeper than {MaxSlope}");
            }
            if (string.IsNullOrWhiteSpace(s.Material)) err($"{at}: material hint missing");
            if (s.Y1 > 0.5f && !Supports.Contains(s.Support)) err($"{at}.support: a spiral needs a support hint (terrain, rock, ice, bridge or stack)");
            if (Pillar.IsMatch(s.Id + " " + s.Support + " " + s.Note + " " + s.Material)) err($"{at}: spirals are paths on terrain, no pillars or garage structures");
        }
        if (a.Floors.Count(f => f.Support == "bridge") > MaxBridges) err($"floors: at most {MaxBridges} bridge-supported spans (a level is a landform, not a framework)");
        var plateIds = a.Elements.Where(e => e.Kind == "switchPlate").Select(e => e.Id).ToHashSet();
        for (int i = 0; i < a.Solids.Length; i++)
        {
            var s = a.Solids[i]; string at = $"solids[{i}] '{s.Id}'";
            Area(s, at, err);
            if (s.Shape == "ring") err($"{at}: a solid is a disc (post) or a rect (box)");
            if (s.Y1 - s.Y0 < 0.5f) err($"{at}: y1 - y0 must be at least 0.5 m");
            if (s.Breakable && s.Shape != "rect") err($"{at}: only a rect can be breakable");
            if (s.Gate != "" && !plateIds.Contains(s.Gate)) err($"{at}.gate: '{s.Gate}' is not the id of a switchPlate element");
            if (s.Shape == "rect" && MathF.Max(s.Hx, s.Hz) * 2f > MaxSolidLength) err($"{at}: longer than {MaxSolidLength} m (no wall may enclose the arena)");
            if (Barrier.IsMatch(s.Note + " " + s.Material + " " + s.Id)) err($"{at}: nothing may look like a guard rail or fence");
        }
        for (int i = 0; i < a.SurfaceZones.Length; i++) Area(a.SurfaceZones[i], $"surfaceZones[{i}] '{a.SurfaceZones[i].Id}'", err);
        foreach (var p in plateIds) if (!a.Solids.Any(s => s.Gate == p)) err($"switchPlate '{p}': no solid uses it as a gate");
        foreach (var (l, i) in a.Landmarks.Select((l, i) => (l, i)))
        {
            if (l.Id == "" || l.Kind == "" || string.IsNullOrWhiteSpace(l.Material)) err($"landmarks[{i}]: id, kind and material required");
            if (Barrier.IsMatch(l.Kind + " " + l.Note)) err($"landmarks[{i}]: nothing may look like a guard rail or fence");
            if (Pillar.IsMatch(l.Kind + " " + l.Note)) err($"landmarks[{i}]: no pillars, columns or garage structures");
        }
        foreach (var (d, i) in a.Dressing.Select((d, i) => (d, i)))
        {
            if (d.Kind == "" || d.On == "" || string.IsNullOrWhiteSpace(d.Material)) err($"dressing[{i}]: kind, on and material required");
            if (Barrier.IsMatch(d.Kind + " " + d.Note)) err($"dressing[{i}]: nothing may look like a guard rail or fence");
            if (Pillar.IsMatch(d.Kind + " " + d.Note)) err($"dressing[{i}]: no pillars, columns or lamp posts (hang lanterns in trees)");
            bool known = d.On == "rim" || a.Floors.Any(f => f.Id == d.On) || a.SurfaceZones.Any(f => f.Id == d.On) || a.Rings.Any(r => r.Id == d.On);
            if (!known) err($"dressing[{i}].on: '{d.On}' is not a floor, surface zone, ring or 'rim'");
        }
        for (int i = 0; i < a.Elements.Length; i++) CheckElement(a, a.Elements[i], i, err);
        for (int i = 0; i < a.ItemBoxes.Length; i++)
        {
            var b = a.ItemBoxes[i];
            if (!float.IsFinite(b.X) || !float.IsFinite(b.Z) || b.MinPlayers < 1) err($"itemBoxes[{i}] '{b.Id}': bad numbers");
        }
        
        CheckBaked(a, err);
    }


    private static void CheckElement(PopArena a, PopElement e, int i, Action<string> err)
    {
        string at = $"elements[{i}] '{e.Id}' ({e.Kind})";
        if (e.Id == "") err($"{at}: id required");
        if (!ElementKinds.Contains(e.Kind)) { err($"{at}.kind: unknown (known: {string.Join(", ", ElementKinds)})"); return; }
        bool areaKind = e.Kind is "rotatingDisc" or "icePlate" or "switchPlate" or "trapdoor" or "conveyor" or "press" or "launchPad" or "drum" or "boostStrip" or "slowStrip" or "giftBox";
        if (areaKind) Area(e, at, err);
        else { Area(e with { Shape = "disc", R = 1f }, at, err); }
        void Rng(string key, float lo, float hi, float def)
        {
            float v = e.V(key, def);
            if (!float.IsFinite(v) || v < lo || v > hi) err($"{at}.values.{key}: {v} outside {lo}..{hi}");
        }
        switch (e.Kind)
        {
            case "rotatingDisc": Rng("omega", -1.3f, 1.3f, 0.5f); if (MathF.Abs(e.V("omega", 0.5f)) < 0.1f) err($"{at}.values.omega: at least 0.1 rad/s"); if (e.Shape != "disc") err($"{at}: a disc shape"); break;
            case "icePlate": if (e.Shape != "disc" || e.R < 2f || e.R > 8f) err($"{at}: a disc of radius 2..8 m"); Rng("breakAfter", 3f, 30f, 8f); break;
            case "spinBlade": Rng("length", 3f, 14f, 5f); Rng("omega", -4f, 4f, 2.2f); Rng("arms", 1f, 4f, 2f); Rng("thick", 0.3f, 1.5f, 0.6f); if (MathF.Abs(e.V("omega", 2.2f)) < 0.8f) err($"{at}.values.omega: at least 0.8 rad/s"); break;
            case "swingArm": Rng("length", 3f, 18f, 5f); Rng("amp", 0.4f, 2f, 1f); Rng("period", 2f, 9f, 3f); Rng("thick", 0.5f, 2f, 1.1f); break;
            case "snowballCannon": Rng("speed", 8f, 30f, 16f); Rng("life", 0.8f, 5f, 1.6f); Rng("period", 2f, 12f, 4f); Rng("radius", 0.5f, 2f, 1f); break;
            case "icicle": Rng("period", 3f, 14f, 6f); Rng("warn", 0.8f, 2.5f, 1.2f); Rng("radius", 1.5f, 3.5f, 2.2f); if (e.V("warn", 1.2f) >= e.V("period", 6f) - 0.5f) err($"{at}: warn must be shorter than the period"); break;
            case "train": Rng("radius", 20f, 100f, 50f); Rng("width", 3f, 8f, 5f); Rng("omega", -0.4f, 0.4f, 0.16f); Rng("cars", 2f, 10f, 6f); Rng("carLength", 3f, 10f, 7f); Rng("gap", 0.5f, 3f, 1.2f); if (MathF.Abs(e.V("omega", 0.16f)) < 0.05f) err($"{at}.values.omega: at least 0.05 rad/s"); break;
            case "switchPlate": if (e.Shape != "disc") err($"{at}: a disc"); Rng("shut", 1f, 10f, 4f); Rng("cooldown", 4f, 40f, 12f); break;
            case "trapdoor": if (e.Shape != "rect") err($"{at}: a rect"); Rng("period", 3f, 20f, 6f); Rng("open", 0.2f, 0.6f, 0.4f); break;
            case "conveyor": if (e.Shape != "rect") err($"{at}: a rect"); Rng("speed", -14f, 14f, 6f); Rng("cross", -6f, 6f, 0f); break;
            case "press": if (e.Shape != "rect") err($"{at}: a rect"); Rng("period", 2.5f, 12f, 4f); Rng("warn", 0.8f, 6f, 1.4f); if (e.V("warn", 1.4f) >= e.V("period", 4f) - 0.6f) err($"{at}: warn must be shorter than the period"); break;
            case "launchPad": Rng("vy", 0f, 20f, 8f); Rng("push", 0f, 40f, 0f); break;
            case "drum": if (e.Shape != "disc") err($"{at}: a disc"); Rng("vy", 8f, 20f, 14f); break;
            case "boostStrip":
            case "slowStrip":
                if (e.Shape != "rect") err($"{at}: a strip is a rect (forward = heading)");
                float mult = e.V("mult", SpeedStrips.DefaultMult(e.Kind));
                if (!SpeedStrips.MultInRange(e.Kind, mult)) err($"{at}.values.mult: {mult} outside the band of a {e.Kind}");
                float dir = e.V("dir", 1f);
                if (dir is not (-1f or 0f or 1f)) err($"{at}.values.dir: -1, 0 or 1");
                if (e.Hz * 2f < 6f || e.Hz * 2f > 120f) err($"{at}: a strip is 6..120 m long");
                break;
            case "giftBox": Rng("respawn", 3f, 40f, 12f); break;
        }
    }

    /// <summary>Width of normal surface a boost or slow strip or a slick patch must leave beside it on any path: one kart and a margin (m).</summary>
    public const float ClearLane = 2f * JinglePop.KartRadius + 1.0f;

    /// <summary>The patches that change the surface: boost and slow strips, and every surface zone that is not plain road (ice, slush, oil, jelly...).</summary>
    public static IEnumerable<(string Id, PopAreaBase Area, float Y)> Patches(PopArenaModel m)
    {
        foreach (var e in m.Elements) if (e.Kind is "boostStrip" or "slowStrip") yield return (e.Data.Id, e.Data, e.Y);
        foreach (var z in m.Zones)
        {
            if (z.Surface == RallySurface.Road) continue;
            var g = m.GroundAt(z.X, z.Z, z.YMax + 0.5f, null);
            yield return (z.Id, z, g.Has ? g.Y : 0f);
        }
    }

    /// <summary>True when the patch cuts a path: on a fine grid round it (the patch and 10 m about), the places a kart can drive with half a clear lane
    /// of room to every wall, edge and step (normal surface) are flood-filled once with the patch and once without it (minus half a lane round
    /// the patch). If two stretches of the window's edge that join round the patch only join through it, the patch fills a path's whole width.</summary>
    public static bool BlocksPath(PopArenaModel m, PopAreaBase p, float y)
    {
        const float C = 0.25f, Margin = 10f;
        float reach = p.Shape == "disc" ? p.R : MathF.Sqrt(p.Hx * p.Hx + p.Hz * p.Hz);
        float half = reach + Margin;
        int n = (int)MathF.Ceiling(2f * half / C);
        float x0 = p.X - half, z0 = p.Z - half;
        var gy = new float[n * n]; var ground = new bool[n * n];
        float R = m.Radius - 0.6f;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = x0 + (i + 0.5f) * C, z = z0 + (j + 0.5f) * C;
                int k = j * n + i;
                if (x * x + z * z > R * R) continue;
                var g = m.GroundAt(x, z, y + 3f, null);
                if (!g.Has || g.Y < y - 3f) continue;
                bool solid = false;
                foreach (var so in m.Solids)
                    if (so.Spin == 0f && so.Y0 < g.Y + 1.5f && so.Y1 > g.Y + 0.2f && PopGeom.Contains(so, x, z)) { solid = true; break; }
                if (solid) continue;
                ground[k] = true; gy[k] = g.Y;
            }
        // a kart centre needs half a lane to every wall, drop or step
        float hl = ClearLane * 0.5f;
        int rc = (int)MathF.Ceiling(hl / C);
        var offs = new List<(int, int)>();
        for (int dj = -rc; dj <= rc; dj++) for (int di = -rc; di <= rc; di++) if ((di * di + dj * dj) * C * C <= hl * hl) offs.Add((di, dj));
        var free = new bool[n * n]; var cut = new bool[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = j * n + i;
                if (!ground[k]) continue;
                bool ok = true;
                foreach (var (di, dj) in offs)
                {
                    int ii = i + di, jj = j + dj;
                    if (ii < 0 || jj < 0 || ii >= n || jj >= n) continue;      // the window's edge is open
                    int q = jj * n + ii;
                    if (!ground[q] || MathF.Abs(gy[q] - gy[k]) > 0.45f * MathF.Sqrt(di * di + dj * dj) * C + 0.3f) { ok = false; break; }
                }
                if (!ok) continue;
                free[k] = true;
                float x = x0 + (i + 0.5f) * C, z = z0 + (j + 0.5f) * C;
                cut[k] = MathF.Abs(gy[k] - y) < 1.2f && PopGeom.Contains(p, x, z, hl);
            }
        int[] Label(bool[] open)
        {
            var lab = new int[n * n]; Array.Fill(lab, -1);
            var st = new Stack<int>();
            int next = 0;
            for (int k0 = 0; k0 < n * n; k0++)
            {
                if (!open[k0] || lab[k0] >= 0) continue;
                lab[k0] = next; st.Push(k0);
                while (st.Count > 0)
                {
                    int k = st.Pop(), i = k % n, j = k / n;
                    foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int ii = i + di, jj = j + dj;
                        if (ii < 0 || jj < 0 || ii >= n || jj >= n) continue;
                        int q = jj * n + ii;
                        if (open[q] && lab[q] < 0 && MathF.Abs(gy[q] - gy[k]) < 0.3f) { lab[q] = next; st.Push(q); }
                    }
                }
                next++;
            }
            return lab;
        }
        var all = Label(free);
        var without = new bool[n * n];
        for (int k = 0; k < n * n; k++) without[k] = free[k] && !cut[k];
        var rest = Label(without);
        // the window's edge cells: each component with the patch must stay one component without it
        var seen = new Dictionary<int, int>();
        for (int k = 0; k < n * n; k++)
        {
            int i = k % n, j = k / n;
            if (i != 0 && j != 0 && i != n - 1 && j != n - 1) continue;
            if (!without[k]) continue;
            if (seen.TryGetValue(all[k], out int r0)) { if (r0 != rest[k]) return true; }
            else seen[all[k]] = rest[k];
        }
        return false;
    }

    private static void CheckBaked(PopArena a, Action<string> err)
    {
        var counts = a.Rings.Select(r => r.MinPlayers).Concat([36]).Distinct().OrderBy(n => n).ToList();
        PopArenaModel? prev = null;
        foreach (int n in counts)
        {
            var m = new PopArenaModel(a, n);
            string tag = $"[{n} players]";
            // ramps lead somewhere
            foreach (var r in m.Ramps)
            {
                float s = MathF.Sin(r.Heading), c = MathF.Cos(r.Heading);
                var lo = m.GroundAt(r.X - s * 1.2f, r.Z + c * 1.2f, r.Y0 + 0.3f, null);
                var hi = m.GroundAt(r.X + s * (r.Length + 1.2f), r.Z - c * (r.Length + 1.2f), r.Y1 + 0.3f, null);
                if (!lo.Has || MathF.Abs(lo.Y - r.Y0) > 0.35f) err($"{tag} ramp '{r.Id}': no floor at its foot (height {r.Y0}) 1.2 m before it");
                if (!hi.Has || MathF.Abs(hi.Y - r.Y1) > 0.35f) err($"{tag} ramp '{r.Id}': no floor at its top (height {r.Y1}) 1.2 m after it");
            }
            foreach (var sp in m.Spirals)
            {
                float a0 = sp.A0, a1 = sp.A0 + sp.Sweep;
                var lo = m.GroundAt(sp.Cx + MathF.Sin(a0 - MathF.Sign(sp.Sweep) * 0.08f) * sp.Radius, sp.Cz - MathF.Cos(a0 - MathF.Sign(sp.Sweep) * 0.08f) * sp.Radius, sp.Y0 + 0.3f, null);
                float ri = sp.Radius - sp.Width * 0.5f + 0.2f;
                var hi = m.GroundAt(sp.Cx + MathF.Sin(a1) * ri, sp.Cz - MathF.Cos(a1) * ri, sp.Y1 + 0.3f, null);
                if (!lo.Has || MathF.Abs(lo.Y - sp.Y0) > 0.35f) err($"{tag} spiral '{sp.Id}': no floor at its foot");
                if (!hi.Has || MathF.Abs(hi.Y - sp.Y1) > 0.35f) err($"{tag} spiral '{sp.Id}': no floor at its top");
            }
            // spawn ring
            var nav = m.Nav;
            int first = -1;
            for (int i = 0; i < Math.Max(n, 8); i++)
            {
                var (x, z, _) = m.Spawn(i, Math.Max(n, 8));
                var g = m.GroundAt(x, z, a.SpawnY + 0.5f, null);
                if (!g.Has || MathF.Abs(g.Y - a.SpawnY) > 0.5f) { err($"{tag} spawn {i} at ({x:F0}, {z:F0}): no ground at the spawn level"); continue; }
                foreach (var s in m.Solids) if (PopGeom.Contains(s, x, z, 2.5f) && s.Y0 < a.SpawnY + 2f && s.Y1 > a.SpawnY) err($"{tag} spawn {i}: inside solid '{s.Id}'");
                foreach (var e in m.Elements)
                {
                    bool bad = e.Kind switch
                    {
                        "spinBlade" or "swingArm" => (x - e.X) * (x - e.X) + (z - e.Z) * (z - e.Z) < MathF.Pow(e.Rt.Length + 6f, 2),
                        "icicle" => (x - e.X) * (x - e.X) + (z - e.Z) * (z - e.Z) < MathF.Pow(e.Rt.Radius + 5f, 2),
                        "press" or "launchPad" or "drum" or "trapdoor" or "slowStrip" => PopGeom.Contains(e.Data, x, z, 4f),
                        _ => false,
                    };
                    if (bad && MathF.Abs(e.Y - a.SpawnY) < 3f) err($"{tag} spawn {i}: hazard '{e.Data.Id}' is too close");
                }
                if (first < 0) first = nav.NodeAt(x, z, a.SpawnY);
            }
            if (first < 0) { err($"{tag}: no walkable node at the spawn ring"); continue; }
            var reach = nav.Reachable(first);
            for (int fi = 0; fi < m.Floors.Length; fi++)
            {
                var f = m.Floors[fi];
                if (f.Reach != "ramp" || f.LiftPeriod > 0f || f.TrapPeriod > 0f) continue;
                bool ok = false;
                for (int k = 0; k < nav.Count && !ok; k++)
                    if (reach[k] && MathF.Abs(nav.NodeY[k] - f.Y) < 0.6f && PopGeom.Contains(f, nav.NodeX[k], nav.NodeZ[k], 1.5f)) ok = true;
                if (!ok) err($"{tag} floor '{f.Id}' (reach ramp) cannot be reached by ramps from the spawn ring");
            }
            // item boxes
            int boxes = m.Boxes.Length;
            if (boxes < (int)MathF.Ceiling(n / 3f)) err($"{tag}: {boxes} item boxes for {n} players (at least one per three)");
            foreach (var b in m.Boxes)
            {
                var (bx, bz) = m.BoxPos(b, 0f);
                var g = m.GroundAt(bx, bz, b.Y + 0.6f, null);
                if (!g.Has || MathF.Abs(g.Y - b.Y) > 0.6f) { err($"{tag} item box '{b.Id}': no floor at its height {b.Y}"); continue; }
                var fl = g.Kind == 0 ? m.Floors[g.Index] : null;
                if (fl is not null && fl.Reach != "ramp") continue;
                int node = nav.NodeAt(bx, bz, b.Y);
                if (!b.Risky && (node < 0 || !reach[node])) err($"{tag} item box '{b.Id}' cannot be reached from the spawn ring");
            }
            // strips: a boost strip must not aim a kart at the void
            foreach (var e in m.Elements.Where(e => e.Kind == "boostStrip"))
            {
                float dir = e.Data.V("dir", 1f);
                if (dir == 0f) continue;
                var d = e.Data;
                float fx = MathF.Sin(d.Heading) * dir, fz = -MathF.Cos(d.Heading) * dir;
                float ex = d.X + fx * (d.Hz + 10f), ez = d.Z + fz * (d.Hz + 10f);
                if (ex * ex + ez * ez > m.Radius * m.Radius && m.Data.Rim.Kind == "wall") continue;
                var g = m.GroundAt(ex, ez, e.Y + 6f, null);
                if (!g.Has || g.Y < e.Y - 1.2f) err($"{tag} boost strip '{d.Id}': no ground 10 m past its end (it would fire karts off an edge)");
            }
            // boost, slow and slick patches never fill a path's whole width: a lane of normal surface is always left beside them
            foreach (var (id, area, y) in Patches(m))
                if (BlocksPath(m, area, y)) err($"{tag} patch '{id}' fills the whole width of a path, ramp, bridge or corridor: leave a clear lane of at least {ClearLane} m beside it");
            var strips = m.Elements.Where(e => e.Kind is "boostStrip" or "slowStrip").ToArray();
            for (int x = 0; x < strips.Length; x++)
                for (int y = x + 1; y < strips.Length; y++)
                    if (MathF.Abs(strips[x].Y - strips[y].Y) < 2f && PopGeom.Contains(strips[x].Data, strips[y].Data.X, strips[y].Data.Z)) err($"{tag}: strips '{strips[x].Data.Id}' and '{strips[y].Data.Id}' overlap");
            foreach (var e in m.Elements)
            {
                var g = m.GroundAt(e.X, e.Z, e.Y + 0.6f, null);
                if (!g.Has) err($"{tag} element '{e.Data.Id}': no ground under it");
            }
            prev = m;
        }
    }
}
