namespace PartyElephant.Core.Minigames;

/// <summary>Flight arithmetic shared by the validator, the tests and the tools: how far a kart flies off a ramp or a launch pad.</summary>
public static class RallyJump
{
    /// <summary>Approach speed (m/s) the slowest car (top 43 m/s) holds into a jump. Every jump must be clearable at this speed.</summary>
    public const float MinSpeed = 39.5f;
    /// <summary>The fastest approach we plan for: top speed 53.5 m/s with a boost (+30 %), capped.</summary>
    public const float MaxSpeed = 64.8f;
    /// <summary>Air drag (1/s): the jumps are short at rally gravity, so it bites harder per second (the same share of the speed over a flight).</summary>
    public const float AirDrag = 0.144f;

    /// <summary>Horizontal distance (m) flown from take-off at speed <paramref name="v"/> with vertical speed <paramref name="vy"/>, starting <paramref name="h0"/> metres above the landing ground.</summary>
    public static float Distance(float v, float vy, float h0, out float airTime)
    {
        float disc = vy * vy + 2f * JingleRally.Gravity * h0;
        if (disc < 0f) { airTime = 0f; return 0f; }
        airTime = (vy + MathF.Sqrt(disc)) / JingleRally.Gravity;
        return v * (1f - MathF.Exp(-AirDrag * airTime)) / AirDrag;
    }

    /// <summary>Highest point of the flight above the take-off height.</summary>
    public static float Apex(float vy) => vy > 0f ? vy * vy / (2f * JingleRally.Gravity) : 0f;
}

/// <summary>Deterministic lap-time estimates for route fairness: the same speed profile the bots use, plus the waits and boosts of the elements.</summary>
public static class RallyTiming
{
    public sealed record SpanResult(float Main, float Route, float Gain);

    /// <summary>Seconds a driver needs along arc length s0..s1 of piece <paramref name="m"/> (a cap for the car's top speed times <paramref name="topFrac"/>, a share of the grip), without elements.</summary>
    public static float DriveTime(RallyTrackModel m, float s0, float s1, float gripUse, float topFrac, RallyCar car)
    {
        float g = gripUse;
        float aLat = JingleRally.TyreGrip * car.Grip * g * g * 0.92f;
        float vTop = car.RallyTop * topFrac;
        var prof = m.SpeedProfile(aLat, vTop, JingleRally.BotBrake, JingleRally.BotAccel);
        float t = 0, ds = 1.5f;
        for (float s = s0; s < s1; s += ds)
        {
            float step = MathF.Min(ds, s1 - s);
            float v = MathF.Max(m.ProfileAt(prof, s + step * 0.5f), 3f);
            var pl = m.PositionAt(s + step * 0.5f, 0);
            // the pull of the hill on the speed that is held (measured: uphill about -0.85 of the grade, downhill +0.5)
            float slope = SlopeAt(m, s + step * 0.5f);
            float f = slope > 0 ? 1f - 0.85f * slope : 1f - 0.5f * slope;
            _ = pl;
            t += step / MathF.Max(v * Math.Clamp(f, 0.7f, 1.15f), 3f);
        }
        return t;
    }

    private static float SlopeAt(RallyTrackModel m, float s)
    {
        var a = m.PositionAt(s - 3f, 0); var b = m.PositionAt(s + 3f, 0);
        float ds = MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
        return ds < 1f ? 0f : Math.Clamp((b.Y - a.Y) / ds, -0.4f, 0.4f);
    }

    /// <summary>Expected extra seconds (waits, slow-downs) and credit (boosts, negative) of the elements and boost patches in arc length s0..s1 of piece <paramref name="m"/>.</summary>
    public static float ElementTime(RallyTrackModel m, float s0, float s1, bool skilled)
    {
        float t = 0;
        foreach (var e in m.Elements)
        {
            if (e.Smid < s0 - 0.01f || e.Smid > s1 + 0.01f) continue;
            switch (e.Kind)
            {
                case RallyElementKind.Drawbridge: t += (1f - e.Down) * (1f - e.Down) * e.Period * 0.5f + 0.3f; break;
                case RallyElementKind.Trapdoor: t += e.Open * e.Open * e.Period * 0.5f + 0.1f; break;
                case RallyElementKind.MovingPlatform: t += e.Period * 0.45f + 1f; break;
                case RallyElementKind.SpinBlade: case RallyElementKind.SwingArm: t += skilled ? 0.45f : 0.9f; break;
                case RallyElementKind.SnowballCannon: case RallyElementKind.Icicle: t += skilled ? 0.2f : 0.5f; break;
                case RallyElementKind.Conveyor:
                    {
                        float len = e.S1 - e.S0, v = 40f;
                        t += len / MathF.Max(v + e.Speed, 6f) - len / v; break;
                    }
                case RallyElementKind.LaunchPad: t -= 0.1f * e.Strength; break;
                case RallyElementKind.BoostStrip:
                    {
                        // the time a driver gains on the strip: length at 22 m/s times (1 - 1/mult); a partial-width strip is a choice, the sloppy driver gets half
                        float share = Math.Clamp((e.LatMax - e.LatMin) * 0.75f, 0.3f, 1f);
                        t -= (e.S1 - e.S0) / 40f * (1f - 1f / e.Mult) * (skilled ? share : 0.5f * share); break;
                    }
                case RallyElementKind.SlowStrip:
                    {
                        // a partial-width strip is avoided by a skilled driver (a little lost to the line change); a sloppy one drives through
                        bool full = e.LatMax - e.LatMin >= 1.8f;
                        float cost = (e.S1 - e.S0) / 40f * (1f / e.Mult - 1f);
                        t += full ? cost : skilled ? 0.1f * cost + 0.1f : 0.7f * cost; break;
                    }
                case RallyElementKind.BoostRing: t -= 0.3f * e.Strength * e.Seconds * 0.25f; break;
                default: t += RallyCritters.ExpectedCost(e, skilled); break;
            }
        }
        foreach (var z in m.Data.SurfaceZones)
            if (z.Surface == RallySurface.Boost) { float zs = m.SAtU(z.U0); if (zs >= s0 && zs <= s1 && z.LatMax - z.LatMin > 0.5f) t -= 0.25f; }
        return t;
    }

    /// <summary>The time saved by shortcut <paramref name="route"/> over the stretch of the main road it replaces: for a skilled driver, and for a sloppy one (slower, and the shortcut's risk: a failed attempt costs time).</summary>
    public static (SpanResult Skilled, SpanResult Sloppy) Estimate(RallyTrackModel main, RallyTrackModel route)
    {
        var car = RallyCars.Dasher;
        float mainS = DriveTime(main, route.FromS, route.ToS, 0.97f, 1f, car) + ElementTime(main, route.FromS, route.ToS, true);
        float routeS = DriveTime(route, 0, route.Length, 0.97f, 1f, car) + ElementTime(route, 0, route.Length, true);
        float mainL = DriveTime(main, route.FromS, route.ToS, 0.7f, 0.88f, car) + ElementTime(main, route.FromS, route.ToS, false);
        float routeL = DriveTime(route, 0, route.Length, 0.7f, 0.88f, car) + ElementTime(route, 0, route.Length, false)
            + route.Route!.Risk * 4.5f;       // the expected cost of failed attempts for a driver who is not up to it
        return (new SpanResult(mainS, routeS, mainS - routeS), new SpanResult(mainL, routeL, mainL - routeL));
    }
}

public static partial class RallyTrackValidator
{
    public const float MinRouteWidth = 5f;
    public const float MaxGrade = 0.25f;
    public const float MinSaving = 0.45f, MaxSaving = 3.4f;     // seconds at rally speed (0.8..6 s when the karts were 1.8 times slower)
    public const float MinBridgeClearance = 5f;     // height between two roads that cross (kart 1.3 m + deck + margin)
    public const float MinRouteRatio = 0.45f, MaxRouteRatio = 2.6f;

    private static bool IsFin(float v) => float.IsFinite(v);

    // ---------------------------------------------------------------- structure (before the model is built)

    private static void ValidateRoutesStructure(RallyTrack t, Action<string> err)
    {
        float fn = t.Points.Length;
        var ids = new HashSet<string>();
        for (int i = 0; i < t.Routes.Length; i++)
        {
            var r = t.Routes[i];
            string at = $"routes[{i}]";
            if (string.IsNullOrWhiteSpace(r.Id) || !r.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) err($"{at}.id: required, letters, digits, '-' and '_' only");
            else if (!ids.Add(r.Id)) err($"{at}.id: duplicate '{r.Id}'");
            int n = r.Points.Length;
            float un = n - 1;
            if (n < 4 || n > 200) { err($"{at}.points: need 4..200 control points (got {n})"); continue; }
            if (!(IsFin(r.FromU) && IsFin(r.ToU) && r.FromU >= 0 && r.ToU <= fn && r.FromU < r.ToU)) err($"{at}: need 0 <= fromU < toU <= {t.Points.Length} (main-loop control-point units)");
            else if (t.StartU > r.FromU - 4f && t.StartU < r.ToU + 4f || (r.ToU >= fn - 0.01f && t.StartU < 4f) || r.FromU < 0.01f && t.StartU > fn - 4f)
                err($"{at}: the shortcut may not span the start line (startU {t.StartU}); the grid and the line are on the main road");
            if (!(IsFin(r.Risk) && r.Risk >= 0 && r.Risk <= 1)) err($"{at}.risk: 0..1");
            if (!(IsFin(r.GainMin) && IsFin(r.GainMax) && r.GainMin >= MinSaving && r.GainMax <= MaxSaving && r.GainMin <= r.GainMax))
                err($"{at}: gainMin/gainMax must satisfy {MinSaving} <= gainMin <= gainMax <= {MaxSaving} seconds");
            bool pointsOk = true;
            for (int j = 0; j < n; j++)
            {
                var p = r.Points[j];
                if (!IsFin(p.X) || !IsFin(p.Y) || !IsFin(p.Z) || !IsFin(p.W) || !IsFin(p.Bank)) { err($"{at}.points[{j}]: numbers must be finite"); pointsOk = false; continue; }
                if (p.W < MinRouteWidth || p.W > MaxWidth) err($"{at}.points[{j}].w: {p.W} outside {MinRouteWidth}..{MaxWidth} m");
                if (MathF.Abs(p.Bank) > MaxBank) err($"{at}.points[{j}].bank: {p.Bank} outside ±{MaxBank} rad");
            }
            if (pointsOk)
            {
                var gaps = new float[n - 1];
                for (int j = 0; j < n - 1; j++)
                {
                    var a = r.Points[j]; var b = r.Points[j + 1];
                    gaps[j] = MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                    if (gaps[j] < MinPointGap || gaps[j] > MaxPointGap) err($"{at}.points[{j}]→[{j + 1}]: spacing {gaps[j]:F1} m outside {MinPointGap}..{MaxPointGap} m");
                }
                for (int j = 1; j < n - 1; j++)
                {
                    float q = gaps[j - 1] / gaps[j];
                    if (q > MaxGapRatio || q < 1f / MaxGapRatio) err($"{at}.points[{j}]: neighbouring spacings {gaps[j - 1]:F1} m and {gaps[j]:F1} m differ by more than {MaxGapRatio}x");
                }
            }
            // sections tile 0..n-1
            if (r.Sections.Length == 0) err($"{at}.sections: at least one section is required");
            var sid = new HashSet<string>();
            for (int j = 0; j < r.Sections.Length; j++)
            {
                var s = r.Sections[j];
                string sa = $"{at}.sections[{j}]";
                if (string.IsNullOrWhiteSpace(s.Id)) err($"{sa}.id: required"); else if (!sid.Add(s.Id)) err($"{sa}.id: duplicate '{s.Id}'");
                float exp0 = j == 0 ? 0f : r.Sections[j - 1].U1;
                if (MathF.Abs(s.U0 - exp0) > 1e-4f) err($"{sa}.u0: must be {exp0} (sections tile 0..{un})");
                if (!(s.U1 > s.U0)) err($"{sa}.u1: must be greater than u0");
                if (s.U1 > un + 1e-4f) err($"{sa}.u1: {s.U1} beyond the end of the shortcut ({un})");
                if (s.VergeLimit is { } vl && !(IsFin(vl) && vl >= RallyVerge.MinMaxDistance && vl <= RallyVerge.MaxMaxDistance)) err($"{sa}.vergeLimit: {RallyVerge.MinMaxDistance}..{RallyVerge.MaxMaxDistance} m");
                if (!(IsFin(s.Ceiling) && (s.Ceiling == 0f || (s.Ceiling >= MinCeiling && s.Ceiling <= 30f)))) err($"{sa}.ceiling: 0 or {MinCeiling}..30 m");
                if (s.LeftEdge is RallyEdge.Wall or RallyEdge.Shoulder || s.RightEdge is RallyEdge.Wall or RallyEdge.Shoulder) { /* allowed (tunnel walls are walls) */ }
            }
            if (r.Sections.Length > 0 && MathF.Abs(r.Sections[^1].U1 - un) > 1e-4f) err($"{at}.sections: the last section must end at u = {un}");
            foreach (var (z, j) in r.SurfaceZones.Select((z, j) => (z, j)))
            {
                if (!(z.U0 >= 0 && z.U1 <= un && z.U0 < z.U1)) err($"{at}.surfaceZones[{j}]: need 0 <= u0 < u1 <= {un}");
                if (!(z.LatMin >= -1 && z.LatMax <= 1 && z.LatMin < z.LatMax)) err($"{at}.surfaceZones[{j}]: need -1 <= latMin < latMax <= 1");
            }
            foreach (var (g, j) in r.Gaps.Select((g, j) => (g, j)))
            {
                if (!(g.U0 >= 0 && g.U1 <= un && g.U0 < g.U1)) err($"{at}.gaps[{j}]: need 0 <= u0 < u1 <= {un}");
                if (g.U0 != MathF.Round(g.U0) || g.U1 != MathF.Round(g.U1)) err($"{at}.gaps[{j}]: u0 and u1 must be whole control points");
            }
            foreach (var (rp, j) in r.Ramps.Select((rp, j) => (rp, j)))
            {
                if (!(rp.U0 >= 0 && rp.U1 <= un && rp.U0 < rp.U1)) err($"{at}.ramps[{j}]: need 0 <= u0 < u1 <= {un}");
                if (!(rp.Pitch >= 0.08f && rp.Pitch <= 0.6f)) err($"{at}.ramps[{j}].pitch: 0.08..0.6 rad");
            }
            foreach (var (c, j) in r.Checkpoints.Select((c, j) => (c, j)))
            {
                if (!(c.U >= 0 && c.U <= un)) err($"{at}.checkpoints[{j}].u: 0..{un}");
                if (j > 0 && !(c.U > r.Checkpoints[j - 1].U)) err($"{at}.checkpoints[{j}].u: must be greater than the previous one");
            }
            foreach (var (c, j) in r.Respawns.Select((c, j) => (c, j)))
            {
                if (!(c.U >= 0 && c.U <= un)) err($"{at}.respawns[{j}].u: 0..{un}");
                if (!(c.Lateral >= -0.8f && c.Lateral <= 0.8f)) err($"{at}.respawns[{j}].lateral: -0.8..0.8");
            }
            foreach (var (b, j) in r.ItemBoxes.Select((b, j) => (b, j)))
                if (!(b.U >= 0 && b.U <= un && b.Lateral >= -1 && b.Lateral <= 1)) err($"{at}.itemBoxes[{j}]: u 0..{un}, lateral -1..1");
        }
        for (int i = 0; i < t.Routes.Length; i++)
            for (int j = i + 1; j < t.Routes.Length; j++)
                if (t.Routes[i].FromU < t.Routes[j].ToU + 1f && t.Routes[j].FromU < t.Routes[i].ToU + 1f)
                    err($"routes[{i}] and routes[{j}]: their stretches of the main road overlap or touch (leave at least 1 control point between two forks)");

        // elements
        for (int i = 0; i < t.Elements.Length; i++) ValidateElementStructure(t, i, err);
        foreach (var (l, i) in t.Landmarks.Select((l, i) => (l, i)))
        {
            if (string.IsNullOrWhiteSpace(l.Kind) || string.IsNullOrWhiteSpace(l.Id)) err($"landmarks[{i}]: id and kind are required");
            if (!(IsFin(l.X) && IsFin(l.Y) && IsFin(l.Z) && IsFin(l.Heading) && IsFin(l.Height) && l.Height > 0 && l.Height <= 200)) err($"landmarks[{i}]: finite numbers, height 0..200 m");
        }
    }

    private static void ValidateElementStructure(RallyTrack t, int i, Action<string> err)
    {
        var el = t.Elements[i];
        string at = $"elements[{i}]" + (string.IsNullOrEmpty(el.Id) ? "" : $" '{el.Id}'");
        if (!RallyElementKinds.ByName.TryGetValue(el.Kind ?? "", out var kind))
        {
            err($"{at}.kind: unknown '{el.Kind}' (known: {string.Join(", ", RallyElementKinds.ByName.Keys)})");
            return;
        }
        float umax = t.Points.Length;
        if (el.Route != "")
        {
            var r = t.Routes.FirstOrDefault(x => x.Id == el.Route);
            if (r is null) { err($"{at}.route: no shortcut '{el.Route}'"); return; }
            umax = r.Points.Length - 1;
        }
        bool zone = RallyElementKinds.IsZone(kind);
        if (!(IsFin(el.U0) && el.U0 >= 0 && el.U0 <= umax)) err($"{at}.u0: 0..{umax}");
        if (zone && !(IsFin(el.U1) && el.U1 > el.U0 && el.U1 <= umax)) err($"{at}.u1: this kind spans a stretch of road, need u0 < u1 <= {umax}");
        if (!(el.LatMin >= -1 && el.LatMax <= 1 && el.LatMin <= el.LatMax)) err($"{at}: need -1 <= latMin <= latMax <= 1");
        if (el.Values.Values.Any(v => !IsFin(v))) { err($"{at}.values: numbers must be finite"); return; }
        void Rng(string key, float lo, float hi, float def)
        {
            float v = el.V(key, def);
            if (!(v >= lo && v <= hi)) err($"{at}.values.{key}: {v} outside {lo}..{hi}");
        }
        Rng("phase", 0f, 1f, 0f);
        switch (kind)
        {
            case RallyElementKind.LaunchPad: Rng("vy", 10f, 33f, 18f); Rng("boost", 0f, 1f, 0.5f); Rng("boostSec", 0.2f, 2f, 0.8f); break;
            case RallyElementKind.BoostRing: Rng("height", 1f, 14f, 3f); Rng("radius", 2f, 6f, 3f); Rng("boost", 0f, 1f, 0.9f); Rng("boostSec", 0.3f, 2.5f, 1.2f); break;
            case RallyElementKind.Conveyor: Rng("speed", -14f, 14f, 6f); Rng("cross", -6f, 6f, 0f); break;
            case RallyElementKind.RotatingDisc: Rng("radius", 4f, 14f, 7f); Rng("omega", -1.3f, 1.3f, 0.5f); if (MathF.Abs(el.V("omega", 0.5f)) < 0.15f) err($"{at}.values.omega: at least 0.15 rad/s in either direction"); break;
            case RallyElementKind.MovingPlatform: Rng("length", 8f, 40f, 10f); Rng("period", 3f, 20f, 3f); break;
            case RallyElementKind.Drawbridge: Rng("period", 4f, 24f, 3f); Rng("down", 0.3f, 0.85f, 0.6f); break;
            case RallyElementKind.Trapdoor:
                {
                    Rng("period", 3f, 16f, 3f); Rng("open", 0.15f, 0.5f, 0.35f);
                    float period = el.V("period", 3f), open = el.V("open", 0.35f), warn = el.V("warn", 1f);
                    if (!(warn >= 0.6f && warn <= period * (1f - open))) err($"{at}.values.warn: 0.6 s up to the closed part of the cycle ({period * (1f - open):F1} s)");
                    if (el.LatMax - el.LatMin < 0.4f) err($"{at}: a trapdoor covers at least 0.4 of the road width");
                    break;
                }
            case RallyElementKind.SpinBlade: Rng("length", 3f, 14f, 5f); Rng("omega", -4f, 4f, 2.2f); Rng("arms", 1f, 4f, 2f); Rng("thick", 0.3f, 1.5f, 0.6f); if (MathF.Abs(el.V("omega", 2.2f)) < 0.8f) err($"{at}.values.omega: at least 0.8 rad/s in either direction"); break;
            case RallyElementKind.SwingArm: Rng("length", 4f, 18f, 5f); Rng("amp", 0.4f, 2f, 1f); Rng("period", 2f, 9f, 3f); Rng("thick", 0.5f, 2f, 1.1f); Rng("baseAngle", -3.2f, 3.2f, 1.57f); break;
            case RallyElementKind.SnowballCannon:
                {
                    Rng("period", 1.6f, 10f, 3f); Rng("speed", 8f, 30f, 16f); Rng("life", 0.5f, 4f, 1.6f); Rng("radius", 0.5f, 1.5f, 0.9f);
                    if (MathF.Abs(el.V("side", 1f)) < 0.5f) err($"{at}.values.side: 1 (fires from the right) or -1");
                    if (el.V("life", 1.6f) > el.V("period", 3f) - 0.2f) err($"{at}.values.life: shorter than the period (one snowball in flight at a time)");
                    break;
                }
            case RallyElementKind.Icicle:
                {
                    Rng("period", 2f, 12f, 3f); Rng("radius", 1f, 4f, 2.2f);
                    float period = el.V("period", 3f), warn = el.V("warn", 1.2f);
                    if (!(warn >= 0.8f && warn <= period - 0.4f)) err($"{at}.values.warn: 0.8 s up to period - 0.4 s");
                    break;
                }
            case RallyElementKind.GiftBox: Rng("radius", 0.8f, 2.5f, 1.3f); Rng("respawn", 0.5f, 30f, JingleRally.GiftRespawnSeconds); break;
            case RallyElementKind.BoostStrip:
            case RallyElementKind.SlowStrip:
                {
                    float mult = el.V("mult", SpeedStrips.DefaultMult(el.Kind ?? ""));
                    if (!SpeedStrips.MultInRange(el.Kind, mult))
                        err($"{at}.values.mult: {mult} outside " + (kind == RallyElementKind.BoostStrip ? $"{SpeedStrips.BoostMultMin}..{SpeedStrips.BoostMultMax} (boost strip)" : $"{SpeedStrips.SlowMultMin}..{SpeedStrips.SlowMultMax} (slow strip)"));
                    float dir = el.V("dir", 1f);
                    if (dir != -1f && dir != 0f && dir != 1f) err($"{at}.values.dir: {dir} must be 1 (along the road), -1 (against) or 0 (both)");
                    break;
                }
            default:
                if (RallyCritters.IsCritter(kind)) RallyCritters.ValidateValues(kind, el, at, err);
                break;
        }
    }

    // ---------------------------------------------------------------- baked checks

    private static void ValidateRoutesBaked(RallyTrack t, RallyTrackModel m, Action<string> err)
    {
        var pieces = m.Pieces;
        float fn = t.Points.Length;

        // gate checkpoints (the main checkpoints) lie outside every shortcut's stretch: every route passes the same gates
        for (int r = 0; r < t.Routes.Length; r++)
            foreach (var c in t.Checkpoints)
                if (c.U > t.Routes[r].FromU - 0.01f && c.U < t.Routes[r].ToU + 0.01f)
                    err($"checkpoints: u={c.U} lies on the stretch of the main road replaced by shortcut '{t.Routes[r].Id}' ({t.Routes[r].FromU}..{t.Routes[r].ToU}); gate checkpoints must lie outside every fork (put the shortcut's own checkpoints in the route)");

        for (int r = 0; r < t.Routes.Length; r++)
        {
            var route = t.Routes[r]; var p = pieces[r + 1];
            string at = $"routes[{r}] '{route.Id}'";
            float span = p.ToS - p.FromS;
            float ratio = p.Length / MathF.Max(span, 1f);
            if (p.Length < 40f) err($"{at}: only {p.Length:F0} m long (at least 40 m)");
            if (ratio < MinRouteRatio || ratio > MaxRouteRatio)
                err($"{at}: its length {p.Length:F0} m against the {span:F0} m of main road it replaces is a ratio of {ratio:F2}; keep it within {MinRouteRatio}..{MaxRouteRatio} (the progress is mapped onto that stretch)");

            // fork and rejoin sit on the main road, flush with it
            foreach (bool atEnd in new[] { false, true })
            {
                float sm = atEnd ? p.ToS : p.FromS;
                var pm = m.PositionAt(sm, 0);
                int k = atEnd ? p.Count - 1 : 0;
                float dx = p.X[k] - pm.X, dz = p.Z[k] - pm.Z, dist = MathF.Sqrt(dx * dx + dz * dz);
                string end = atEnd ? "rejoin" : "fork";
                if (dist > pm.Half * 0.8f) err($"{at}: its {end} point is {dist:F1} m from the main centreline at u={(atEnd ? route.ToU : route.FromU)}, outside {pm.Half * 0.8f:F1} m (it must start and end on the main road)");
                float dot = p.Tx[k] * pm.Tx + p.Tz[k] * pm.Tz;
                if (dot < 0.82f) err($"{at}: at the {end} the shortcut heads {MathF.Acos(Math.Clamp(dot, -1f, 1f)) * 57.3f:F0} deg away from the main road (at most 35 deg)");
                // flush across the mouth with the main road's surface under it (its bank included, not just its centreline height): a kart changes road
                // there only over a step it can drive (JingleRally.StepUp)
                for (int side = -1; side <= 1; side++)
                {
                    float d = side * p.Half[k] * 0.8f, qx = p.X[k] - p.Tz[k] * d, qz = p.Z[k] + p.Tx[k] * d;
                    var tq = m.Project(qx, qz, -1, p.Y[k]);
                    if (!m.HasGround(tq)) continue;
                    float step = MathF.Abs(p.Y[k] + p.Bank[k] * d - m.GroundHeight(tq));
                    if (step > JingleRally.StepUp)
                        err($"{at}: at its {end} the road is {step:F2} m above or below the main road's surface {(side == 0 ? "on its centreline" : side < 0 ? "at its left edge" : "at its right edge")} (at most {JingleRally.StepUp} m: match the main road's height and bank there)");
                }
                // and flush wherever it lies over the main road on the way in or out: a shortcut that comes down onto the main road (or climbs away from
                // it) while already over its lane is a slab the karts on the main road drive under (the kerb counts as lane)
                for (int i = 0; i < p.Count; i++)
                {
                    if (atEnd ? p.S[i] < p.Length - RallyTrackModel.MouthLength - 40f : p.S[i] > RallyTrackModel.MouthLength + 40f) continue;
                    if (!p.HasGroundAtU(p.U[i])) continue;
                    float worst = 0, worstD = 0;
                    for (float f = -1f; f <= 1.001f; f += 0.25f)
                    {
                        var q = p.PositionAt(p.S[i], f * p.Half[i]);
                        var tq = m.Project(q.X, q.Z, -1, q.Y);
                        if (MathF.Abs(tq.D) > tq.Half || !m.HasGround(tq)) continue;
                        float dy = q.Y - m.GroundHeight(tq);
                        if (MathF.Abs(dy) > MathF.Abs(worst)) { worst = dy; worstD = f * p.Half[i]; }
                    }
                    if (MathF.Abs(worst) > JingleRally.StepUp && MathF.Abs(worst) < MinBridgeClearance + 1f)
                    {
                        err($"{at}: near its {end} (u={p.U[i]:F2}, {worstD:+0.0;-0.0} m from its centreline) it lies {MathF.Abs(worst):F2} m {(worst > 0 ? "above" : "below")} the main road's lane under it (at most {JingleRally.StepUp} m, or {MinBridgeClearance + 1f} m clear as a bridge): bring it down to the main road's height before it reaches the lane");
                        break;
                    }
                }
                if (p.Data.Gaps.Any(g => atEnd ? g.U1 >= p.Data.Points.Length - 1.01f : g.U0 <= 0.01f)) err($"{at}: a gap at its {end}: keep solid road in the mouth");
                if (!atEnd && p.Elements.Any(e => e.S0 < RallyTrackModel.MouthLength * 0.7f && (RallyElementKinds.IsHazard(e.Kind) || RallyElementKinds.IsTimedGround(e.Kind))))
                    err($"{at}: no hazard or timed ground in the first {RallyTrackModel.MouthLength * 0.7f:F0} m (the mouth where karts change road)");
                if (atEnd && p.Elements.Any(e => e.S1 > p.Length - RallyTrackModel.MouthLength * 0.7f && (RallyElementKinds.IsHazard(e.Kind) || RallyElementKinds.IsTimedGround(e.Kind))))
                    err($"{at}: no hazard or timed ground in the last {RallyTrackModel.MouthLength * 0.7f:F0} m (the mouth where karts change road)");
            }

            // its own checkpoints and respawns
            if (route.Checkpoints.Length < 1) err($"{at}.checkpoints: at least 1 (its own checkpoint keeps the lap honest on this road)");
            var cps = p.CheckpointRel.Select(x => x).ToArray();
            var cpLocal = route.Checkpoints.Select(c => p.SAtU(c.U)).OrderBy(x => x).ToList();
            if (cpLocal.Count > 0)
            {
                if (cpLocal[0] < 8f) err($"{at}.checkpoints: one lies within 8 m of the fork");
                if (cpLocal[^1] > p.Length - 8f) err($"{at}.checkpoints: one lies within 8 m of the rejoin");
                float prev = 0;
                foreach (float c in cpLocal.Append(p.Length)) { if (c - prev > 200f) err($"{at}.checkpoints: {c - prev:F0} m between two of them (at most 200 m)"); prev = c; }
            }
            _ = cps;
            if (route.Respawns.Length < 1) err($"{at}.respawns: at least 1");
            else
            {
                var rl = route.Respawns.Select(x => p.SAtU(x.U)).OrderBy(x => x).ToList();
                if (rl[0] > 60f) err($"{at}.respawns: none within 60 m of the fork");
                float prev = 0;
                foreach (float x in rl.Append(p.Length)) { if (x - prev > 180f) err($"{at}.respawns: {x - prev:F0} m between two of them (at most 180 m)"); prev = x; }
                foreach (var (x, j) in route.Respawns.Select((x, j) => (x, j)))
                    if (!p.HasGroundAtU(x.U)) err($"{at}.respawns[{j}]: lies in a gap");
            }
            foreach (var (b, j) in route.ItemBoxes.Select((b, j) => (b, j)))
                if (!p.HasGroundAtU(b.U)) err($"{at}.itemBoxes[{j}]: lies in a gap");

            // a route may not be shorter than... it can be any length; but its time saving must lie in the stated band
            var (skilled, sloppy) = RallyTiming.Estimate(m, p);
            if (skilled.Gain < MinSaving || skilled.Gain > MaxSaving)
                err($"{at}: a skilled driver saves {skilled.Gain:F1} s here (main {skilled.Main:F1} s, shortcut {skilled.Route:F1} s); the shortcut must save {MinSaving}..{MaxSaving} s (change its length, surfaces or elements)");
            else if (skilled.Gain < route.GainMin - 0.01f || skilled.Gain > route.GainMax + 0.01f)
                err($"{at}: a skilled driver saves {skilled.Gain:F1} s, outside the stated gainMin..gainMax {route.GainMin}..{route.GainMax} s");
            if (sloppy.Gain > 1.0f || sloppy.Gain > skilled.Gain * 0.6f)
                err($"{at}: a sloppy driver still saves {sloppy.Gain:F1} s here (skilled {skilled.Gain:F1} s); the shortcut must not pay for drivers who miss the line (more risk, or less time saved)");
        }

        // roads may not run into one another (a shortcut and the main road, two shortcuts), except in the mouths and where one passes at least 5 m over the other
        for (int a = 1; a < pieces.Length; a++)
            for (int b = 0; b < a; b++)
                CheckPieceSeparation(t, m, pieces[a], pieces[b], err);

        // slopes: no grade steeper than 25 % over 8 m (jumps and ramps excluded)
        for (int pi = 0; pi < pieces.Length; pi++)
        {
            var p = pieces[pi];
            int step = 4;
            for (int k = 0; k + step < p.Count; k += 2)
            {
                float ds = p.S[k + step] - p.S[k];
                if (ds < 1f) continue;
                float grade = (p.Y[k + step] - p.Y[k]) / ds;
                bool jump = p.Data.Gaps.Any(g => p.U[k] > g.U0 - 1.5f && p.U[k + step] < g.U1 + 1.5f) || p.Data.Ramps.Any(r => p.U[k + step] > r.U0 && p.U[k] < r.U1);
                if (!jump && MathF.Abs(grade) > MaxGrade)
                {
                    err($"{(pi == 0 ? "main road" : $"route '{p.RouteId}'")}: the grade near u={p.U[k]:F1} is {grade * 100:F0} % (at most {MaxGrade * 100:F0} %); lengthen the climb or lower the height difference");
                    break;
                }
            }
        }

        // jumps: every gap, every launch pad
        for (int pi = 0; pi < pieces.Length; pi++) ValidateJumps(t, pieces[pi], pi == 0 ? "main road" : $"route '{pieces[pi].RouteId}'", err);

        // elements on the baked pieces
        for (int pi = 0; pi < pieces.Length; pi++) ValidateElementsBaked(t, pieces[pi], pi == 0 ? "main road" : $"route '{pieces[pi].RouteId}'", err);

        // boosts, slow patches and grip hazards never close the whole width: a clear lane of plain road is always left
        for (int pi = 0; pi < pieces.Length; pi++) ValidateClearLane(pieces[pi], pi == 0 ? "main road" : $"route '{pieces[pi].RouteId}'", err);

        // tunnels: roof high enough for the flight inside it
        for (int pi = 0; pi < pieces.Length; pi++)
        {
            var p = pieces[pi];
            for (int j = 0; j < p.Data.Sections.Length; j++)
            {
                var sec = p.Data.Sections[j];
                if (sec.Ceiling <= 0f) continue;
                string at = (pi == 0 ? "" : $"routes '{p.RouteId}' ") + $"section '{sec.Id}'";
                foreach (var rp in p.Data.Ramps)
                    if (rp.U0 < sec.U1 && rp.U1 > sec.U0)
                    {
                        float lip = (p.SAtU(rp.U1) - p.SAtU(rp.U0)) * MathF.Tan(rp.Pitch);
                        float apex = lip + RallyJump.Apex(RallyJump.MaxSpeed * MathF.Tan(rp.Pitch));
                        if (sec.Ceiling < apex + 2f) err($"{at}: a jump ramp inside the tunnel reaches {apex:F1} m (a kart flies {apex:F1} m up at {RallyJump.MaxSpeed} m/s); ceiling must be at least {apex + 2f:F1} m");
                    }
                foreach (var e in p.Elements)
                {
                    float su0 = p.SAtU(sec.U0), su1 = p.SAtU(sec.U1);
                    if (e.Smid < su0 || e.Smid > su1) continue;
                    if (e.Kind == RallyElementKind.LaunchPad && sec.Ceiling < RallyJump.Apex(e.Vy) + 3f) err($"{at}: the launch pad '{e.Data.Id}' throws a kart {RallyJump.Apex(e.Vy):F1} m up; ceiling must be at least {RallyJump.Apex(e.Vy) + 3f:F1} m");
                    if (e.Kind == RallyElementKind.BoostRing && sec.Ceiling < e.Height + e.Radius + 0.5f) err($"{at}: the boost ring '{e.Data.Id}' reaches {e.Height + e.Radius:F1} m; ceiling must be at least {e.Height + e.Radius + 0.5f:F1} m");
                    if (e.Kind is RallyElementKind.SpinBlade or RallyElementKind.SwingArm && sec.Ceiling < 3.5f) err($"{at}: a blade or arm needs headroom (ceiling at least 3.5 m)");
                }
            }
        }
    }

    /// <summary>Narrowest lane of plain road (m) a boost, slow patch or grip hazard must leave beside it: a kart width plus a margin.</summary>
    public const float MinClearLane = 2f * JingleRally.KartRadius + 1.3f;

    /// <summary>True for the surfaces that are plain road to drive on: road, the unpaved trail of a shortcut and the verge.</summary>
    public static bool IsPlainSurface(RallySurface s) => s is RallySurface.Road or RallySurface.Trail or RallySurface.Verge;

    /// <summary>
    /// Path choice (docs/RALLY_TRACK.md "Clear lane"): along the whole piece, the widest lateral run of plain road (no boost or slow surface,
    /// no grip hazard, no boost or slow strip) must be at least <see cref="MinClearLane"/> wide, so every boost is a line to take and every
    /// patch a thing to drive around, never a stretch every kart must cross.
    /// </summary>
    private static void ValidateClearLane(RallyTrackModel p, string label, Action<string> err)
    {
        const int N = 48;
        var strips = p.Elements.Where(e => e.Kind is RallyElementKind.BoostStrip or RallyElementKind.SlowStrip).ToArray();
        var plain = new bool[N + 1];
        float failFrom = -1f, worst = float.MaxValue, failTo = 0f;
        void Flush()
        {
            if (failFrom < 0f) return;
            err($"{label}: from s {failFrom:F0} to {failTo:F0} m (u {p.U[Array.FindIndex(p.S, v => v >= failFrom)]:F2}) the boosts, slow patches and hazards leave only {worst:F1} m of plain road side by side; leave a clear lane of at least {MinClearLane:F1} m (make the patch narrower or move it to one side)");
            failFrom = -1f; worst = float.MaxValue;
        }
        for (int k = 0; k < p.Count; k++)
        {
            if (!p.HasGroundAtU(p.U[k])) { Flush(); continue; }
            float half = p.Half[k], s = p.S[k];
            for (int i = 0; i <= N; i++)
            {
                float lat = -1f + 2f * i / N;
                var tp = new TrackPos { U = p.U[k], S = s, D = lat * half * 0.999f, Half = half, Section = p.SectionAt(k) };
                bool ok = IsPlainSurface(p.SurfaceAt(tp));
                if (ok)
                    foreach (var e in strips)
                        if (s >= e.S0 && s <= e.S1 && lat >= e.LatMin && lat <= e.LatMax) { ok = false; break; }
                plain[i] = ok;
            }
            float best = 0f; int run = 0;
            for (int i = 0; i <= N; i++)
            {
                run = plain[i] ? run + 1 : 0;
                if (run > 1) best = MathF.Max(best, (run - 1) * 2f * half / N);
            }
            if (best + 0.01f < MinClearLane)
            {
                if (failFrom < 0f) failFrom = s;
                failTo = s; worst = MathF.Min(worst, best);
            }
            else Flush();
        }
        Flush();
    }

    private static float VergeReach(RallyTrackModel p, int k)
    {
        var sec = p.Data.Sections[p.SectionAt(k)];
        bool verge = sec.LeftEdge == RallyEdge.Verge || sec.RightEdge == RallyEdge.Verge;
        return verge ? p.VergeLimit(p.SectionAt(k), p.Half[k]) : p.Half[k] + 0.8f;
    }

    private static void CheckPieceSeparation(RallyTrack t, RallyTrackModel main, RallyTrackModel a, RallyTrackModel b, Action<string> err)
    {
        float mouth = RallyTrackModel.MouthLength + 12f;
        string na = a.RouteId == "" ? "the main road" : $"shortcut '{a.RouteId}'", nb = b.RouteId == "" ? "the main road" : $"shortcut '{b.RouteId}'";
        for (int i = 0; i < a.Count; i += 2)
        {
            float sa = a.S[i];
            bool aMouth = a.IsOpen && (sa < mouth + 40f || sa > a.Length - mouth - 40f);
            for (int j = 0; j < b.Count; j += 2)
            {
                float dx = a.X[i] - b.X[j], dz = a.Z[i] - b.Z[j];
                float d2 = dx * dx + dz * dz;
                float reach = MathF.Max(VergeReach(a, i) + b.Half[j], VergeReach(b, j) + a.Half[i]) + 1f;
                if (d2 >= reach * reach) continue;
                if (MathF.Abs(a.Y[i] - b.Y[j]) >= MinBridgeClearance + 1f) continue;
                // the mouths: where a shortcut leaves or rejoins the road it is next to
                bool bMouth = false;
                if (aMouth && b == main && a.IsOpen)
                {
                    float ms = b.S[j];
                    bMouth = sa < mouth + 40f ? (ms >= a.FromS - 40f && ms <= a.FromS + mouth + 80f) : (ms >= a.ToS - mouth - 80f && ms <= a.ToS + 40f);
                }
                else if (aMouth && b.IsOpen && b != a)
                {
                    bMouth = false;
                }
                if (bMouth) continue;
                err($"overlap: {na} near u={a.U[i]:F1} comes within {MathF.Sqrt(d2):F1} m of {nb} near u={b.U[j]:F1} (needs {reach:F1} m: half widths plus the verge, or {MinBridgeClearance + 1f} m of height difference). Move the road, or lower vergeLimit in that section");
                return;
            }
        }
    }

    private static void ValidateJumps(RallyTrack t, RallyTrackModel p, string label, Action<string> err)
    {
        // gaps (ravines): the clearable distance at the slowest approach, the overshoot at the fastest, the landing run
        for (int gi = 0; gi < p.Data.Gaps.Length; gi++)
        {
            var g = p.Data.Gaps[gi];
            string at = $"{label}, gap {gi} (u {g.U0}..{g.U1})";
            // a drawbridge or a moving platform fills the gap
            if (p.Elements.Any(e => e.Kind is RallyElementKind.Drawbridge or RallyElementKind.MovingPlatform && MathF.Abs(e.Data.U0 - g.U0) < 0.01f && MathF.Abs(e.Data.U1 - g.U1) < 0.01f)) continue;
            float sa = p.SAtU(g.U0), sb = p.SAtU(g.U1);
            float G = sb - sa;
            var ramp = p.Data.Ramps.FirstOrDefault(r => MathF.Abs(r.U1 - g.U0) < 0.01f);
            var pad = p.Elements.Where(e => e.Kind == RallyElementKind.LaunchPad && e.S0 <= sa + 0.5f && e.S0 >= sa - 70f).OrderByDescending(e => e.S0).FirstOrDefault();
            var tpA = p.PositionAt(MathF.Max(sa - 0.2f, 0f), 0);
            float yLip = tpA.Y;
            float yLand = p.PositionAt(MathF.Min(sb + 0.3f, p.Length), 0).Y;
            float h0 = yLip - yLand;
            float roadSlope = (p.PositionAt(MathF.Max(sa - 0.2f, 0f), 0).Y - p.PositionAt(MathF.Max(sa - 4.2f, 0f), 0).Y) / 4f;
            float vyRatio = (ramp is null ? 0f : MathF.Tan(ramp.Pitch)) + roadSlope;
            float vMin = RallyJump.MinSpeed, vMax = RallyJump.MaxSpeed;
            float vy(float v) => v * vyRatio;
            float launchFrom = sa;                  // where the kart leaves the ground
            float h = h0;
            Func<float, float> vyF = vy;
            if (pad is not null)
            {
                launchFrom = pad.S0;
                h = p.PositionAt(pad.S0, 0).Y - yLand;
                float padV = pad.Vy;
                vyF = _ => padV;
                vMin = RallyJump.MinSpeed * (1f + 0.15f * pad.Strength);
            }
            float need = (sb - launchFrom) + 1.2f;
            float d = RallyJump.Distance(vMin, vyF(vMin), h, out float tAir);
            if (d < need)
                err($"{at}: a kart at {vMin:F0} m/s (the slowest car's approach) flies {d:F0} m but must clear {need:F0} m ({G:F0} m of ravine" + (pad is not null ? $" after the launch pad '{pad.Data.Id}'" : ramp is not null ? " after the ramp" : ", no ramp") + "): steeper or longer ramp, a launch pad, or a narrower gap");
            float dMax = RallyJump.Distance(vMax, vyF(vMax), h, out _);
            float landing = LandingRun(p, sb);
            if (landing < 12f) err($"{at}: only {landing:F0} m of solid road after the gap (at least 12 m of landing road)");
            else if (dMax - (sb - launchFrom) > landing - 5f)
                err($"{at}: a boosted kart at {vMax:F0} m/s flies {dMax:F0} m, {dMax - (sb - launchFrom):F0} m past the gap, but only {landing:F0} m of road lies beyond it (an overshoot would fly off the road: lengthen the landing, or lower the ramp)");
            float apexRise = RallyJump.Apex(vyF(vMax));
            float roof = RoofAt(p, g.U0);
            if (roof > 0f && roof < yLip - yLip + apexRise + 2f) err($"{at}: tunnel roof {roof:F1} m is lower than the flight ({apexRise + 2f:F1} m needed)");
            _ = tAir;
        }

        // launch pads without a gap: the arc must come back down on road (no gap within the flight, checked above for pads in front of gaps)
        foreach (var e in p.Elements.Where(e => e.Kind == RallyElementKind.LaunchPad))
        {
            float flight = RallyJump.Distance(RallyJump.MaxSpeed, e.Vy, 0f, out _);
            foreach (var g in p.Data.Gaps)
            {
                float ga = p.SAtU(g.U0), gb = p.SAtU(g.U1);
                if (ga > e.S0 && ga < e.S0 + flight && ga - e.S0 > 0 && !p.Elements.Any(x => x.Kind is RallyElementKind.Drawbridge or RallyElementKind.MovingPlatform && MathF.Abs(x.Data.U0 - g.U0) < 0.01f))
                {
                    // a pad with a gap inside its flight is a planned jump (checked with the gap)
                    _ = gb;
                }
            }
        }
    }

    private static float RoofAt(RallyTrackModel p, float u)
    {
        foreach (var s in p.Data.Sections) if (u >= s.U0 && u < s.U1) return s.Ceiling;
        return 0f;
    }

    /// <summary>Metres of solid road after arc length <paramref name="sb"/> up to the next gap or the end of the piece (at most 70; a shortcut that rejoins the main road gets the mouth on top).</summary>
    private static float LandingRun(RallyTrackModel p, float sb)
    {
        if (!p.IsOpen)
        {
            float run = 70f;
            foreach (var g in p.Data.Gaps)
            {
                float d = p.WrapS(p.SAtU(g.U0) - sb);
                if (d > 0.5f) run = MathF.Min(run, d);
            }
            return run;
        }
        float end = p.Length;
        foreach (var g in p.Data.Gaps) { float ga = p.SAtU(g.U0); if (ga > sb + 0.5f) end = MathF.Min(end, ga); }
        float r2 = end - sb;
        if (end >= p.Length - 0.01f) r2 += 40f;
        return MathF.Min(r2, 70f);
    }


    /// <summary>Speed strips (docs/RALLY_TRACK.md "Speed strips"): 6..120 m long, on solid road, no overlap, boost strips keep clear of jumps, slow strips never close the road.</summary>
    private static void ValidateStrip(RallyTrack t, RallyTrackModel p, RallyElementRt e, string at, Action<string> err)
    {
        float len = e.S1 - e.S0;
        if (len < 6f || len > 120f) err($"{at}: a strip is 6..120 m long, this one {len:F0} m");
        foreach (var g in p.Data.Gaps)
            if (g.U0 < e.Data.U1 && g.U1 > e.Data.U0) { err($"{at}: crosses the gap u {g.U0}..{g.U1} (a strip needs ground under all of it)"); break; }
        foreach (var o in p.Elements)
        {
            if (o == e || o.Kind is not (RallyElementKind.BoostStrip or RallyElementKind.SlowStrip) || o.Index < e.Index) continue;
            if (o.S0 < e.S1 && e.S0 < o.S1 && o.LatMin < e.LatMax && e.LatMin < o.LatMax)
                err($"{at}: overlaps the strip '{o.Data.Id}' (strips may not overlap)");
        }
        if (e.Kind == RallyElementKind.BoostStrip)
        {
            // jumps: the approach speed is already planned for (RallyJump.MaxSpeed), so a strip in front of a jump must be mild and end well before the lip
            var starts = new List<float>();
            foreach (var r in p.Data.Ramps) starts.Add(p.SAtU(r.U0));
            foreach (var g in p.Data.Gaps) if (!p.Data.Ramps.Any(r => MathF.Abs(r.U1 - g.U0) < 0.01f)) starts.Add(p.SAtU(g.U0));
            foreach (var x in p.Elements) if (x.Kind == RallyElementKind.LaunchPad) starts.Add(x.S0);
            foreach (float js in starts)
            {
                float ahead = js - e.S0;
                if (!p.IsOpen) ahead = p.WrapS(ahead);
                if (ahead < 0f || ahead > len + 60f) continue;
                if (js - e.S1 < 10f && js > e.S0 - 0.01f) { err($"{at}: ends {js - e.S1:F0} m before a jump (ramp, gap or launch pad at {js:F0} m); a boost strip must end at least 10 m before the lip"); break; }
                if (e.Mult > 1.25f) { err($"{at}: mult {e.Mult} within 60 m before a jump; at most 1.25 there (the landing is planned for {RallyJump.MaxSpeed} m/s)"); break; }
            }
        }
        else
        {
            bool full = e.LatMin <= -0.99f && e.LatMax >= 0.99f;
            if (full && e.Data.Route == "" && len > 40f) err($"{at}: a slow strip across the whole width of the main road may be at most 40 m long (use part of the width, or put it on a shortcut)");
            if (full)
                foreach (var c in p.Data.Checkpoints)
                    if (c.U > e.Data.U0 - 0.01f && c.U < e.Data.U1 + 0.01f) { err($"{at}: closes the whole road over the checkpoint at u={c.U}; keep a clear lane at a checkpoint"); break; }
        }
    }
    private static void ValidateElementsBaked(RallyTrack t, RallyTrackModel p, string label, Action<string> err)
    {
        foreach (var e in p.Elements)
        {
            string at = $"{label}, element '{e.Data.Id}' ({e.Data.Kind})";
            bool timedGroundKind = e.Kind is RallyElementKind.Drawbridge or RallyElementKind.MovingPlatform;
            if (timedGroundKind)
            {
                var gap = p.Data.Gaps.FirstOrDefault(g => MathF.Abs(g.U0 - e.Data.U0) < 0.01f && MathF.Abs(g.U1 - e.Data.U1) < 0.01f);
                if (gap is null) { err($"{at}: needs a gap in gaps[] with the same u0 and u1 (the deck or platform fills it)"); continue; }
                float G = e.S1 - e.S0;
                if (G > 40f) err($"{at}: the gap is {G:F0} m, at most 40 m for a bridge or platform");
                if (e.Kind == RallyElementKind.MovingPlatform && e.Length > G + 0.01f) err($"{at}: the platform ({e.Length:F0} m) is longer than the gap ({G:F0} m)");
                if (e.Kind == RallyElementKind.MovingPlatform && e.Length < 0.55f * G) err($"{at}: the platform ({e.Length:F0} m) covers less than 55 % of the gap ({G:F0} m)");
            }
            else if (!p.HasGroundAtU(e.Data.U0) || (e.IsZone && !p.HasGroundAtU(e.Data.U1 - 0.01f)))
                err($"{at}: lies in a gap");
            // fairness: no hazard in the first 15 m after a respawn on this piece (a kart put back must not be hit at once)
            if (RallyElementKinds.IsHazard(e.Kind) || e.Kind == RallyElementKind.Trapdoor)
                foreach (float rs in p.RespawnS)
                    if (rs <= e.Smid && e.Smid - rs < 22f) { err($"{at}: stands {e.Smid - rs:F0} m after a respawn point (at least 22 m, so a kart put back is not hit at once)"); break; }
            if (e.Kind == RallyElementKind.RotatingDisc)
            {
                float rmax = e.Half;
                if (e.Radius > rmax + 0.5f) err($"{at}: the disc radius {e.Radius:F1} m is wider than the road half width {rmax:F1} m");
            }
            if (e.Kind == RallyElementKind.SnowballCannon && e.Life * e.Speed < e.Half * 2f + 2f)
                err($"{at}: a snowball flies {e.Life * e.Speed:F0} m (life x speed) but must cross the road ({e.Half * 2f + 2f:F0} m)");
            if (e.Kind is RallyElementKind.SpinBlade or RallyElementKind.SwingArm)
            {
                // the arm must be able to sweep the road but must leave a way: a blade or arm that is longer than twice the road leaves no gap
                if (e.Length > e.Half * 2f + 6f) err($"{at}: the arm ({e.Length:F0} m) is longer than the road is wide plus 6 m");
            }
            if (e.Kind == RallyElementKind.Conveyor && MathF.Abs(e.Speed) > 12f && e.S1 - e.S0 > 40f) err($"{at}: a belt faster than 12 m/s may not be longer than 40 m");
            if (e.Kind is RallyElementKind.BoostStrip or RallyElementKind.SlowStrip) ValidateStrip(t, p, e, at, err);
            if (e.Critter is not null) RallyCritters.ValidateBaked(t, p, e, at, err);
        }
    }
}
