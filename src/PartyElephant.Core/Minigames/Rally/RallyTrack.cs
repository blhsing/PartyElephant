using System.Text.Json;
using System.Text.Json.Serialization;

namespace PartyElephant.Core.Minigames;

// Track data for Jingle Rally (and, later, Jingle Pop arenas share the surfaces). Plain records, JSON-serialisable with
// the loader below. Format description for designers: docs/RALLY_TRACK.md.
//
// Conventions: metres, radians. Ground plane = XZ, Y up. Top-down TV view: +X right, -Z up (north). A lateral offset d
// is positive to the RIGHT of the direction of travel. "u" is a position along the centreline in control-point units:
// u = 3.0 is control point 3, u = 3.5 is halfway to point 4; the loop wraps at u = points.Length.

public enum RallySurface { Road, Snow, DeepSnow, Ice, Icing, Boost }

/// <summary>What stands at the side of the road. Wall: solid at the road edge. Shoulder: deep snow for
/// <c>shoulderWidth</c> metres, then a wall. Open: nothing, the kart flies off and falls.</summary>
public enum RallyEdge { Wall, Open, Shoulder }

public sealed record RallyPoint
{
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    /// <summary>Full road width at this point (m).</summary>
    public float W { get; init; } = 12f;
    /// <summary>Banking in radians; positive raises the right-hand edge.</summary>
    public float Bank { get; init; }
}

public sealed record RallySection
{
    public string Id { get; init; } = "";
    public string NameZh { get; init; } = "";
    public string NameEn { get; init; } = "";
    /// <summary>First control point of the section (inclusive).</summary>
    public float U0 { get; init; }
    /// <summary>End of the section (= U0 of the next one; the last one ends at points.Length).</summary>
    public float U1 { get; init; }
    public RallySurface Surface { get; init; } = RallySurface.Road;
    public RallyEdge LeftEdge { get; init; } = RallyEdge.Wall;
    public RallyEdge RightEdge { get; init; } = RallyEdge.Wall;
    public float ShoulderWidth { get; init; } = 6f;
}

/// <summary>Overrides the surface of part of the road: along u0..u1 and across latMin..latMax (fractions of the half width,
/// -1 = left edge, +1 = right edge).</summary>
public sealed record RallySurfaceZone
{
    public float U0 { get; init; }
    public float U1 { get; init; }
    public RallySurface Surface { get; init; } = RallySurface.Road;
    public float LatMin { get; init; } = -1f;
    public float LatMax { get; init; } = 1f;
}

public sealed record RallyCheckpoint
{
    public float U { get; init; }
}

public sealed record RallyRespawn
{
    public float U { get; init; }
    /// <summary>Lateral position as a fraction of the half width (-1 left edge .. 1 right edge).</summary>
    public float Lateral { get; init; }
}

public sealed record RallyItemBox
{
    public float U { get; init; }
    public float Lateral { get; init; }
    /// <summary>A risky box (on a shortcut).</summary>
    public bool Risky { get; init; }
}

/// <summary>A jump ramp: the road climbs at <c>pitch</c> from u0 to u1, then ends in a cliff of that height (the lip).</summary>
public sealed record RallyRamp
{
    public float U0 { get; init; }
    public float U1 { get; init; }
    public float Pitch { get; init; } = 0.3f;
}

/// <summary>A stretch with no road at all (a ravine). u0 and u1 must be whole control points.</summary>
public sealed record RallyGap
{
    public float U0 { get; init; }
    public float U1 { get; init; }
}

/// <summary>Design data the simulation does not act on yet (hazards, shortcuts, scenery hooks): the loader keeps it and the validator only
/// checks that the positions lie on the loop. <c>Kind</c> is free text (for example "railSwitch", "icePlate", "trainCrossing", "bell",
/// "bauble", "shortcut"); <c>Values</c> holds the numbers of the kind (timings, widths, risk).</summary>
public sealed record RallyFeature
{
    public string Kind { get; init; } = "";
    public string Id { get; init; } = "";
    public float U0 { get; init; }
    /// <summary>End of the feature along the road; equal to <c>U0</c> (or 0 = same as U0) for a point feature.</summary>
    public float U1 { get; init; }
    public float LatMin { get; init; } = -1f;
    public float LatMax { get; init; } = 1f;
    public string Note { get; init; } = "";
    public Dictionary<string, float> Values { get; init; } = new();
}

public sealed record RallyGrid
{
    /// <summary>Karts per row (1..4).</summary>
    public int Columns { get; init; } = 3;
    public float RowSpacing { get; init; } = 7.5f;
    public float ColumnSpacing { get; init; } = 5.5f;
    /// <summary>Distance from the start line to the first row (m).</summary>
    public float FirstRowGap { get; init; } = 6f;
}

public sealed record RallyTrack
{
    public int Version { get; init; } = 1;
    public string Id { get; init; } = "";
    public string NameZh { get; init; } = "";
    public string NameEn { get; init; } = "";
    public RallyPoint[] Points { get; init; } = [];
    public RallySection[] Sections { get; init; } = [];
    public RallySurfaceZone[] SurfaceZones { get; init; } = [];
    /// <summary>Position of the start/finish line (u).</summary>
    public float StartU { get; init; }
    public RallyGrid Grid { get; init; } = new();
    public RallyCheckpoint[] Checkpoints { get; init; } = [];
    public RallyRespawn[] Respawns { get; init; } = [];
    public RallyItemBox[] ItemBoxes { get; init; } = [];
    public RallyRamp[] Ramps { get; init; } = [];
    public RallyGap[] Gaps { get; init; } = [];
    /// <summary>Hazards, shortcuts and other design data the sim ignores for now (see <see cref="RallyFeature"/>).</summary>
    public RallyFeature[] Features { get; init; } = [];

    /// <summary>The same track mirrored left to right (x negated; left and right swap everywhere).</summary>
    public RallyTrack Mirrored()
    {
        static RallyEdge Same(RallyEdge e) => e;
        return this with
        {
            Id = Id + "-mirror",
            Points = Points.Select(p => p with { X = -p.X, Bank = -p.Bank }).ToArray(),
            Sections = Sections.Select(s => s with { LeftEdge = Same(s.RightEdge), RightEdge = Same(s.LeftEdge) }).ToArray(),
            SurfaceZones = SurfaceZones.Select(z => z with { LatMin = -z.LatMax, LatMax = -z.LatMin }).ToArray(),
            Respawns = Respawns.Select(r => r with { Lateral = -r.Lateral }).ToArray(),
            ItemBoxes = ItemBoxes.Select(b => b with { Lateral = -b.Lateral }).ToArray(),
            Features = Features.Select(f => f with { LatMin = -f.LatMax, LatMax = -f.LatMin }).ToArray(),
        };
    }
}

/// <summary>Thrown by <see cref="RallyTrackLoader.Load"/> when the JSON is malformed or fails validation.</summary>
public sealed class RallyTrackException(IReadOnlyList<string> errors)
    : Exception("Invalid rally track:\n" + string.Join("\n", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>JSON in and out, plus the validator. Same JSON conventions as the rest of the game (camelCase, enums as
/// camelCase strings, comments and trailing commas allowed); unknown members are rejected so typos are caught.</summary>
public static class RallyTrackLoader
{
    public static readonly JsonSerializerOptions ReadOptions = MakeOptions(strict: true, indented: false);
    public static readonly JsonSerializerOptions WriteOptions = MakeOptions(strict: false, indented: true);

    private static JsonSerializerOptions MakeOptions(bool strict, bool indented)
    {
        var o = CoreJson.Create(indented);
        if (strict) o.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        return o;
    }

    public static string ToJson(RallyTrack track) => JsonSerializer.Serialize(track, WriteOptions);

    /// <summary>Parses and validates. On failure <paramref name="errors"/> lists every problem found.</summary>
    public static bool TryLoad(string json, out RallyTrack? track, out IReadOnlyList<string> errors)
    {
        track = null;
        try
        {
            var t = JsonSerializer.Deserialize<RallyTrack>(json, ReadOptions);
            if (t is null) { errors = ["json: empty document"]; return false; }
            errors = RallyTrackValidator.Validate(t);
            if (errors.Count > 0) return false;
            track = t;
            return true;
        }
        catch (JsonException e)
        {
            errors = [$"json: {e.Message}"];
            return false;
        }
    }

    public static RallyTrack Load(string json) =>
        TryLoad(json, out var t, out var errors) ? t! : throw new RallyTrackException(errors);

    public static RallyTrackModel LoadModel(string json) => new(Load(json));
}

/// <summary>Every rule a track must satisfy (see docs/RALLY_TRACK.md "Validator rules"). Returns the list of problems; empty = valid.</summary>
public static class RallyTrackValidator
{
    public const int MinPoints = 8, MaxPoints = 400;
    public const float MinWidth = 6f, MaxWidth = 40f, MaxBank = 0.6f;
    public const float MinPointGap = 3f, MaxPointGap = 120f, MaxGapRatio = 3.5f;
    public const float MaxCheckpointSpacing = 260f, MaxRespawnSpacing = 220f;
    public const float MinSeparation = 4f;       // clear space between road edges where the road passes close to itself
    public const float MinBridgeHeight = 6f;     // …unless one part is at least this much above the other
    public const float MaxLap = 4000f, MinLap = 300f;
    public const float MaxGapLength = 80f;
    public const int MaxGridColumns = 4;

    public static IReadOnlyList<string> Validate(RallyTrack t)
    {
        var e = new List<string>();
        void Err(string s) => e.Add(s);
        bool Fin(float v) => float.IsFinite(v);

        if (t.Version != 1) Err($"version: must be 1 (got {t.Version})");
        if (string.IsNullOrWhiteSpace(t.Id) || !t.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            Err("id: required, letters, digits, '-' and '_' only");

        int n = t.Points.Length;
        if (n < MinPoints || n > MaxPoints) Err($"points: need {MinPoints}..{MaxPoints} control points (got {n})");
        for (int i = 0; i < n; i++)
        {
            var p = t.Points[i];
            if (!Fin(p.X) || !Fin(p.Y) || !Fin(p.Z) || !Fin(p.W) || !Fin(p.Bank)) { Err($"points[{i}]: numbers must be finite"); continue; }
            if (p.W < MinWidth || p.W > MaxWidth) Err($"points[{i}].w: {p.W} outside {MinWidth}..{MaxWidth} m");
            if (MathF.Abs(p.Bank) > MaxBank) Err($"points[{i}].bank: {p.Bank} outside ±{MaxBank} rad");
        }
        if (e.Count > 0) return e;   // geometry checks below need sane points

        var gaps = new List<float>();
        for (int i = 0; i < n; i++)
        {
            var a = t.Points[i]; var b = t.Points[(i + 1) % n];
            float d = MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
            gaps.Add(d);
            if (d < MinPointGap || d > MaxPointGap) Err($"points[{i}]→[{(i + 1) % n}]: spacing {d:F1} m outside {MinPointGap}..{MaxPointGap} m");
        }
        for (int i = 0; i < n; i++)
        {
            float r = gaps[i] / gaps[(i + 1) % n];
            if (r > MaxGapRatio || r < 1f / MaxGapRatio)
                Err($"points[{i + 1}]: neighbouring spacings {gaps[i]:F1} m and {gaps[(i + 1) % n]:F1} m differ by more than {MaxGapRatio}x (space points evenly)");
        }

        // sections
        float fn = n;
        if (t.Sections.Length == 0) Err("sections: at least one section is required");
        var ids = new HashSet<string>();
        for (int i = 0; i < t.Sections.Length; i++)
        {
            var s = t.Sections[i];
            if (string.IsNullOrWhiteSpace(s.Id)) Err($"sections[{i}].id: required");
            else if (!ids.Add(s.Id)) Err($"sections[{i}].id: duplicate '{s.Id}'");
            float expect0 = i == 0 ? 0f : t.Sections[i - 1].U1;
            if (MathF.Abs(s.U0 - expect0) > 1e-4f) Err($"sections[{i}].u0: must be {expect0} (sections must tile 0..{n} without gaps)");
            if (!(s.U1 > s.U0)) Err($"sections[{i}].u1: must be greater than u0");
            if (s.U1 > fn + 1e-4f) Err($"sections[{i}].u1: {s.U1} beyond the end of the loop ({n})");
            if (s.ShoulderWidth < 0 || s.ShoulderWidth > 30) Err($"sections[{i}].shoulderWidth: 0..30 m");
        }
        if (t.Sections.Length > 0 && MathF.Abs(t.Sections[^1].U1 - fn) > 1e-4f) Err($"sections: the last section must end at u = {n}");

        for (int i = 0; i < t.SurfaceZones.Length; i++)
        {
            var z = t.SurfaceZones[i];
            if (!(z.U0 >= 0 && z.U1 <= fn && z.U0 < z.U1)) Err($"surfaceZones[{i}]: need 0 <= u0 < u1 <= {n}");
            if (!(z.LatMin >= -1 && z.LatMax <= 1 && z.LatMin < z.LatMax)) Err($"surfaceZones[{i}]: need -1 <= latMin < latMax <= 1");
        }

        if (!(t.StartU >= 0 && t.StartU < fn)) Err($"startU: must be in 0..{n}");
        if (t.Grid.Columns < 1 || t.Grid.Columns > MaxGridColumns) Err($"grid.columns: 1..{MaxGridColumns}");
        if (t.Grid.RowSpacing < 5 || t.Grid.RowSpacing > 20) Err("grid.rowSpacing: 5..20 m");
        if (t.Grid.ColumnSpacing < 3.5f || t.Grid.ColumnSpacing > 12) Err("grid.columnSpacing: 3.5..12 m");
        if (t.Grid.FirstRowGap < 2 || t.Grid.FirstRowGap > 40) Err("grid.firstRowGap: 2..40 m");

        for (int i = 0; i < t.Ramps.Length; i++)
        {
            var r = t.Ramps[i];
            if (!(r.U0 >= 0 && r.U1 <= fn && r.U0 < r.U1)) Err($"ramps[{i}]: need 0 <= u0 < u1 <= {n}");
            if (!(r.Pitch >= 0.08f && r.Pitch <= 0.6f)) Err($"ramps[{i}].pitch: 0.08..0.6 rad");
        }
        for (int i = 0; i < t.Gaps.Length; i++)
        {
            var g = t.Gaps[i];
            if (!(g.U0 >= 0 && g.U1 <= fn && g.U0 < g.U1)) Err($"gaps[{i}]: need 0 <= u0 < u1 <= {n}");
            if (g.U0 != MathF.Round(g.U0) || g.U1 != MathF.Round(g.U1)) Err($"gaps[{i}]: u0 and u1 must be whole control points");
        }
        for (int i = 0; i < t.Checkpoints.Length; i++)
            if (!(t.Checkpoints[i].U >= 0 && t.Checkpoints[i].U < fn)) Err($"checkpoints[{i}].u: 0..{n}");
        for (int i = 0; i < t.Respawns.Length; i++)
        {
            var r = t.Respawns[i];
            if (!(r.U >= 0 && r.U < fn)) Err($"respawns[{i}].u: 0..{n}");
            if (!(r.Lateral >= -0.8f && r.Lateral <= 0.8f)) Err($"respawns[{i}].lateral: -0.8..0.8");
        }
        for (int i = 0; i < t.ItemBoxes.Length; i++)
        {
            var b = t.ItemBoxes[i];
            if (!(b.U >= 0 && b.U < fn)) Err($"itemBoxes[{i}].u: 0..{n}");
            if (!(b.Lateral >= -1 && b.Lateral <= 1)) Err($"itemBoxes[{i}].lateral: -1..1");
        }
        for (int i = 0; i < t.Features.Length; i++)
        {
            var f = t.Features[i];
            if (string.IsNullOrWhiteSpace(f.Kind)) Err($"features[{i}].kind: required");
            if (!(Fin(f.U0) && f.U0 >= 0 && f.U0 < fn)) Err($"features[{i}].u0: 0..{n}");
            if (!(Fin(f.U1) && f.U1 >= 0 && f.U1 <= fn)) Err($"features[{i}].u1: 0..{n}");
            if (!(f.LatMin >= -1 && f.LatMax <= 1 && f.LatMin <= f.LatMax)) Err($"features[{i}]: need -1 <= latMin <= latMax <= 1");
            if (f.Values.Values.Any(v => !Fin(v))) Err($"features[{i}].values: numbers must be finite");
        }
        if (e.Count > 0) return e;   // the baked checks need structurally valid data

        RallyTrackModel m;
        try { m = new RallyTrackModel(t); }
        catch (Exception ex) { Err($"geometry: could not build the track ({ex.Message})"); return e; }

        if (m.Length < MinLap || m.Length > MaxLap) Err($"lap length {m.Length:F0} m outside {MinLap}..{MaxLap} m");

        // ramps and gaps
        foreach (var (g, i) in t.Gaps.Select((g, i) => (g, i)))
        {
            float len = m.SAtU(g.U1 >= fn ? fn - 1e-3f : g.U1) - m.SAtU(g.U0);
            if (g.U1 >= fn) len = m.Length - m.SAtU(g.U0);
            if (len > MaxGapLength) Err($"gaps[{i}]: {len:F0} m long, at most {MaxGapLength} m");
            for (int j = i + 1; j < t.Gaps.Length; j++)
                if (g.U0 < t.Gaps[j].U1 && t.Gaps[j].U0 < g.U1) Err($"gaps[{i}] and gaps[{j}] overlap");
        }
        for (int i = 0; i < t.Ramps.Length; i++)
        {
            var r = t.Ramps[i];
            float len = m.SAtU(r.U1) - m.SAtU(r.U0);
            if (len < 6f) Err($"ramps[{i}]: only {len:F1} m long, at least 6 m");
            if (len * MathF.Tan(r.Pitch) > 9f) Err($"ramps[{i}]: lip {len * MathF.Tan(r.Pitch):F1} m high, at most 9 m");
            for (int j = i + 1; j < t.Ramps.Length; j++)
                if (r.U0 < t.Ramps[j].U1 && t.Ramps[j].U0 < r.U1) Err($"ramps[{i}] and ramps[{j}] overlap");
            foreach (var g in t.Gaps)
                if (r.U0 < g.U1 && g.U0 < r.U1) Err($"ramps[{i}] overlaps a gap (the ramp must end where the gap starts)");
        }

        // checkpoints
        if (t.Checkpoints.Length < 3) Err("checkpoints: at least 3 are needed");
        for (int i = 1; i < t.Checkpoints.Length; i++)
            if (!(t.Checkpoints[i].U > t.Checkpoints[i - 1].U)) Err($"checkpoints[{i}].u: must be greater than the previous one");
        float s0 = m.SAtU(t.StartU);
        var rel = t.Checkpoints.Select(c => m.RelToStart(m.SAtU(c.U))).OrderBy(x => x).ToList();
        if (rel.Count > 0)
        {
            if (rel[0] < 8f) Err("checkpoints: one lies within 8 m after the start line");
            if (rel[^1] > m.Length - 8f) Err("checkpoints: one lies within 8 m before the start line");
            float prev = 0;
            foreach (float r in rel.Append(m.Length)) { if (r - prev > MaxCheckpointSpacing) Err($"checkpoints: gap of {r - prev:F0} m between two of them (at most {MaxCheckpointSpacing} m)"); prev = r; }
        }

        // respawns
        if (t.Respawns.Length < 1) Err("respawns: at least 1 is needed");
        else
        {
            var rr = t.Respawns.Select(r => m.RelToStart(m.SAtU(r.U))).OrderBy(x => x).ToList();
            if (rr[0] > 40f) Err("respawns: none within 40 m after the start line (a fall right after the line needs one)");
            float prev = rr[^1] - m.Length;
            foreach (float r in rr) { if (r - prev > MaxRespawnSpacing) Err($"respawns: gap of {r - prev:F0} m between two of them (at most {MaxRespawnSpacing} m)"); prev = r; }
            foreach (var (r, i) in t.Respawns.Select((r, i) => (r, i)))
                if (!m.HasGroundAtU(r.U)) Err($"respawns[{i}]: lies in a gap");
        }
        foreach (var (b, i) in t.ItemBoxes.Select((b, i) => (b, i)))
            if (!m.HasGroundAtU(b.U)) Err($"itemBoxes[{i}]: lies in a gap");

        // start grid: straight, wide, flat, with ground
        {
            int rows = (36 + t.Grid.Columns - 1) / t.Grid.Columns;
            float gridLen = t.Grid.FirstRowGap + rows * t.Grid.RowSpacing;
            float need = (t.Grid.Columns - 1) * t.Grid.ColumnSpacing + 5f;
            float minW = float.MaxValue, minY = float.MaxValue, maxY = float.MinValue, maxTurn = 0;
            for (float back = 0; back <= gridLen; back += 2f)
            {
                var p = m.PositionAt(m.WrapS(s0 - back), 0);
                minW = MathF.Min(minW, p.Half * 2);
                minY = MathF.Min(minY, p.Y); maxY = MathF.Max(maxY, p.Y);
                maxTurn = MathF.Max(maxTurn, MathF.Abs(p.Curvature));
                if (!p.HasGround) { Err("grid: the start grid area has a gap in the road"); break; }
                if (p.LeftEdge == RallyEdge.Open || p.RightEdge == RallyEdge.Open) { Err("grid: the start grid area has an open (edgeless) side"); break; }
            }
            if (minW < need) Err($"grid: road is {minW:F1} m wide in the grid area, need {need:F1} m for {t.Grid.Columns} columns");
            if (maxY - minY > 1.5f) Err($"grid: the grid area is not flat ({maxY - minY:F1} m height difference)");
            if (maxTurn > 1f / 120f) Err($"grid: the grid area is not straight enough (radius {1f / maxTurn:F0} m, needs 120 m or more)");
        }

        // self-overlap: two parts of the road close together on the ground without one passing over the other
        {
            float margin = MinSeparation;
            for (int a = 0; a < m.Count; a += 2)
            {
                for (int b = a + 1; b < m.Count; b += 2)
                {
                    float ds = MathF.Abs(m.S[b] - m.S[a]);
                    ds = MathF.Min(ds, m.Length - ds);
                    if (ds < 70f) continue;
                    float dx = m.X[a] - m.X[b], dz = m.Z[a] - m.Z[b];
                    float need = m.Half[a] + m.Half[b] + margin;
                    if (dx * dx + dz * dz < need * need && MathF.Abs(m.Y[a] - m.Y[b]) < MinBridgeHeight)
                    {
                        Err($"overlap: the road near u={m.U[a]:F1} comes within {MathF.Sqrt(dx * dx + dz * dz):F1} m of the road near u={m.U[b]:F1} (needs {need:F1} m, or {MinBridgeHeight} m of height difference)");
                        a = m.Count; break;
                    }
                }
            }
        }
        return e;
    }
}
