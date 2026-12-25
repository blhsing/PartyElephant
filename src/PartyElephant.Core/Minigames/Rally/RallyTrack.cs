using System.Text.Json;
using System.Text.Json.Serialization;

namespace PartyElephant.Core.Minigames;

// Track data for Jingle Rally (and, later, Jingle Pop arenas share the surfaces). Plain records, JSON-serialisable with
// the loader below. Format description for designers: docs/RALLY_TRACK.md.
//
// Conventions: metres, radians. Ground plane = XZ, Y up. Top-down TV view: +X right, -Z up (north). A lateral offset d
// is positive to the RIGHT of the direction of travel. "u" is a position along the centreline in control-point units:
// u = 3.0 is control point 3, u = 3.5 is halfway to point 4; the loop wraps at u = points.Length.

/// <summary><c>Verge</c> is the soft snow or grass beside the road (see <see cref="RallyEdge.Verge"/>); it is only ever the surface of ground
/// beyond the road edge, never a section or zone surface. <c>Trail</c> is the unpaved ground of a shortcut (dirt, gravel, packed snow, a frozen creek bed):
/// a little less grip and top speed than the road (see <see cref="RallyTrackModel.SurfaceGrip"/>), the off-road stat gives half of it back.</summary>
public enum RallySurface { Road, Snow, DeepSnow, Ice, Icing, Boost, Verge, Mud, Slush, Oil, Jelly, Trail }

/// <summary>The looks of an unpaved <see cref="RallySection.Trail"/> (renderers only; the physics come from the section surface).</summary>
public static class RallyTrails
{
    /// <summary>dirt: a rutted logging track through the trees (mud ruts, frozen puddles, roots and logs); snowmobile: a packed-snow sled track
    /// with cleat marks and marker poles; creek: a frozen creek bed (glassy ice over pebbles, gravel bars, frozen reeds); gravel: a loose
    /// service track (stones, ruts, fence rails).</summary>
    public static readonly string[] Styles = ["dirt", "snowmobile", "creek", "gravel"];
}

/// <summary>What lies at the side of the road. <b>Verge</b> (the default): no wall at all; beyond the road edge the kart drives on a soft
/// verge (strong drag, little grip, low speed cap) up to <see cref="RallyTrack.VergeMaxDistance"/> (or the section's <c>vergeLimit</c>) from the
/// centreline; past that the ground ends and the kart falls and is carried back. Wall: solid at the road edge. Shoulder: deep snow for
/// <c>shoulderWidth</c> metres, then a wall. Open: nothing, the kart flies off at once and falls (a real drop). Wall and Shoulder stay for
/// old tracks and tests.</summary>
public enum RallyEdge { Wall, Open, Shoulder, Verge }

/// <summary>Constants of the verge physics, shared by the simulation, the bots, the validator and the tests.</summary>
public static class RallyVerge
{
    /// <summary>Lateral grip of the verge relative to the road.</summary>
    public const float Grip = 0.55f;
    /// <summary>Top speed on the verge as a share of the road top speed (the car's off-road stat gives back half of the loss).</summary>
    public const float SpeedCap = 0.62f;
    /// <summary>Extra drag in 1/s (velocity is multiplied by 1 - Drag * dt each step). With the cap this settles a Dasher at about 10 m/s: slow, never stopped.</summary>
    public const float Drag = 0.6f;
    /// <summary>The verge is at least this wide (m) beyond the road edge, whatever <c>vergeLimit</c> says.</summary>
    public const float MinWidth = 6f;
    public const float DefaultMaxDistance = 18f;
    public const float MinMaxDistance = 8f, MaxMaxDistance = 40f;
    /// <summary>Validator: the shortest way across a verge may not beat the road line by more than this many metres of road driving (about 0.1 s at top speed).</summary>
    public const float CutMarginMetres = 3f;
}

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
    public RallyEdge LeftEdge { get; init; } = RallyEdge.Verge;
    public RallyEdge RightEdge { get; init; } = RallyEdge.Verge;
    public float ShoulderWidth { get; init; } = 6f;
    /// <summary>Verge sections: distance from the centreline (m) where the verge ends; null = the track's <see cref="RallyTrack.VergeMaxDistance"/>.
    /// The verge is never narrower than <see cref="RallyVerge.MinWidth"/> beyond the road edge.</summary>
    public float? VergeLimit { get; init; }
    /// <summary>What the verge is made of, for the renderer: "snow" (default), "grass", "frozen" (lake shore), "rock".</summary>
    public string VergeGround { get; init; } = "snow";
    /// <summary>An unpaved stretch (renderers only): "" = a paved road with kerbs and lane paint, otherwise one of <see cref="RallyTrails.Styles"/>
    /// (no paint, no kerbs, ragged edges, ruts and trailside props). Use it with the <c>trail</c> surface.</summary>
    public string Trail { get; init; } = "";
    /// <summary>Optional scenery hints for the TV art step (the sim ignores them). See <see cref="RallyDressing"/>.</summary>
    public RallyDressing[] Dressing { get; init; } = [];
    /// <summary>Tunnel: height of the roof above the road (m); 0 = open sky. The kart is kept under it (a jump bumps the roof); the TV builds a tunnel and the phone may render darker.</summary>
    public float Ceiling { get; init; }
    /// <summary>Tunnel lighting hint for the renderers: "" (none), "warm", "cool", "strobe", "dark".</summary>
    public string Lights { get; init; } = "";
}

/// <summary>A scenery hint for one stretch of a section: what the art step should put on the verge and beyond. Pure data.
/// <c>Kind</c> is free text; the ones the art step knows: treeLine, lights, snowBank, lampPosts, crowd, cottages, giftStacks, candyCanes, rocks,
/// iceShore, bunting, snowmen, bushes, flags. There is no guard rail or wall kind on purpose: nothing may look like a barrier.</summary>
public sealed record RallyDressing
{
    public string Kind { get; init; } = "";
    /// <summary>"left", "right" or "both" (relative to the direction of travel).</summary>
    public string Side { get; init; } = "both";
    /// <summary>Distance from the road edge (m) to the start of the dressed band.</summary>
    public float Offset { get; init; } = 3f;
    /// <summary>Depth of the band (m), measured outwards from <c>Offset</c>.</summary>
    public float Depth { get; init; } = 10f;
    /// <summary>0..1: how thick the dressing is.</summary>
    public float Density { get; init; } = 0.5f;
    /// <summary>Spacing in metres between single props (lights, lamp posts); 0 = scattered by density.</summary>
    public float Spacing { get; init; }
    /// <summary>Prop height range (m); 0 = the art step decides.</summary>
    public float HeightMin { get; init; }
    public float HeightMax { get; init; }
    /// <summary>First and last part of the section covered, as fractions 0..1 (default: all of it).</summary>
    public float From { get; init; }
    public float To { get; init; } = 1f;
    /// <summary>Nothing taller than a small bush stands closer to the road edge than this (m): the verge next to the road stays clear.</summary>
    public float ClearMargin { get; init; } = 2.5f;
    public string Note { get; init; } = "";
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

/// <summary>
/// An element the simulation acts on (docs/RALLY_TRACK.md "Elements"): launch pads, boost rings, conveyors, rotating discs, moving platforms,
/// drawbridges, trapdoors, spinning blades, swinging arms, snowball cannons, falling icicles and gift boxes. It sits on the main loop
/// (<c>Route</c> empty) or on a shortcut route (<c>Route</c> = the route id). <c>U0</c>/<c>U1</c> are control-point units on that road
/// (a point element uses <c>U0</c>), <c>LatMin</c>/<c>LatMax</c> the lateral range (fractions of the half width). All timing is
/// deterministic: a function of the tick number, never of a random number.
/// </summary>
public sealed record RallyElement
{
    public string Kind { get; init; } = "";
    public string Id { get; init; } = "";
    /// <summary>"" = main loop, otherwise the id of a <see cref="RallyRoute"/>.</summary>
    public string Route { get; init; } = "";
    public float U0 { get; init; }
    public float U1 { get; init; }
    public float LatMin { get; init; } = -1f;
    public float LatMax { get; init; } = 1f;
    public string Note { get; init; } = "";
    /// <summary>The numbers of the kind (see the table in the docs): period, phase, speed, length, omega ...</summary>
    public Dictionary<string, float> Values { get; init; } = new();

    public float V(string key, float fallback) => Values.TryGetValue(key, out var v) ? v : fallback;
}

/// <summary>
/// A shortcut: an optional, narrower and riskier road that leaves the main loop at <c>FromU</c> and rejoins it at <c>ToU</c> (both
/// main-loop control-point positions). It is an open spline of its own with its own sections, surface zones, ramps, gaps,
/// checkpoints, respawns, item boxes and elements. Progress along it is mapped onto the span of the main loop it replaces, so
/// no route can skip distance or checkpoints. The first point lies on the main road at the fork, the last on the main road at the rejoin.
/// </summary>
public sealed record RallyRoute
{
    public string Id { get; init; } = "";
    public string NameZh { get; init; } = "";
    public string NameEn { get; init; } = "";
    /// <summary>Main-loop position where the shortcut leaves and where it rejoins (<c>FromU &lt; ToU</c>, not across the start line).</summary>
    public float FromU { get; init; }
    public float ToU { get; init; }
    /// <summary>Design rating 0..1: how much skill the shortcut asks for (bots of a lower skill rarely take it).</summary>
    public float Risk { get; init; } = 0.5f;
    /// <summary>Free text for the art step and the bots' notes: "jump", "tunnel", "mud", "narrow", "factory", "lake", "alley", ...</summary>
    public string Kind { get; init; } = "";
    /// <summary>What the sign at the fork says (the TV draws it before <c>FromU</c>).</summary>
    public string Sign { get; init; } = "";
    /// <summary>The time a skilled driver should save on this shortcut, in seconds ([min, max]); the validator estimates the saving and checks it lies in this band (and in the global 0.8..6 s band).</summary>
    public float GainMin { get; init; } = 1f;
    public float GainMax { get; init; } = 4f;
    public RallyPoint[] Points { get; init; } = [];
    public RallySection[] Sections { get; init; } = [];
    public RallySurfaceZone[] SurfaceZones { get; init; } = [];
    public RallyCheckpoint[] Checkpoints { get; init; } = [];
    public RallyRespawn[] Respawns { get; init; } = [];
    public RallyItemBox[] ItemBoxes { get; init; } = [];
    public RallyRamp[] Ramps { get; init; } = [];
    public RallyGap[] Gaps { get; init; } = [];
}

/// <summary>A giant landmark for the TV art step (a huge Santa, a nutcracker bridge ...): placement only, the road itself is data. The sim ignores it.</summary>
public sealed record RallyLandmark
{
    public string Id { get; init; } = "";
    public string Kind { get; init; } = "";
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    /// <summary>Heading in radians (0 = faces north / -Z, clockwise), the way the front of the figure looks.</summary>
    public float Heading { get; init; }
    /// <summary>Height of the figure in metres.</summary>
    public float Height { get; init; } = 30f;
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
    /// <summary>Verge sections: where the verge ends, as a distance from the centreline (m); a section can override it with <c>vergeLimit</c>.</summary>
    public float VergeMaxDistance { get; init; } = RallyVerge.DefaultMaxDistance;
    public RallyCheckpoint[] Checkpoints { get; init; } = [];
    public RallyRespawn[] Respawns { get; init; } = [];
    public RallyItemBox[] ItemBoxes { get; init; } = [];
    public RallyRamp[] Ramps { get; init; } = [];
    public RallyGap[] Gaps { get; init; } = [];
    /// <summary>Hazards, shortcuts and other design data the sim ignores for now (see <see cref="RallyFeature"/>).</summary>
    public RallyFeature[] Features { get; init; } = [];
    /// <summary>Shortcuts that leave and rejoin the main loop (see <see cref="RallyRoute"/>).</summary>
    public RallyRoute[] Routes { get; init; } = [];
    /// <summary>Simulated elements on the main loop and on the routes (see <see cref="RallyElement"/>).</summary>
    public RallyElement[] Elements { get; init; } = [];
    /// <summary>Giant landmarks for the art step (placement only).</summary>
    public RallyLandmark[] Landmarks { get; init; } = [];
    /// <summary>Internal: the model of a shortcut is built from a synthetic track with <c>Open = true</c> (an open spline, not a loop). Leave it out in files.</summary>
    public bool Open { get; init; }

    private static readonly string[] MirroredValueKeys = ["side", "baseAngle", "omega", "cross", "swing0"];

    /// <summary>The same track mirrored left to right (x negated; left and right swap everywhere).</summary>
    public RallyTrack Mirrored()
    {
        static RallyEdge Same(RallyEdge e) => e;
        static string SwapSide(string side) => side == "left" ? "right" : side == "right" ? "left" : side;
        RallySection[] Secs(RallySection[] a) => a.Select(s => s with { LeftEdge = Same(s.RightEdge), RightEdge = Same(s.LeftEdge), Dressing = s.Dressing.Select(d => d with { Side = SwapSide(d.Side) }).ToArray() }).ToArray();
        RallyPoint[] Pts(RallyPoint[] a) => a.Select(p => p with { X = -p.X, Bank = -p.Bank }).ToArray();
        RallySurfaceZone[] Zs(RallySurfaceZone[] a) => a.Select(z => z with { LatMin = -z.LatMax, LatMax = -z.LatMin }).ToArray();
        RallyRespawn[] Rs(RallyRespawn[] a) => a.Select(r => r with { Lateral = -r.Lateral }).ToArray();
        RallyItemBox[] Bs(RallyItemBox[] a) => a.Select(b => b with { Lateral = -b.Lateral }).ToArray();
        return this with
        {
            Id = Id + "-mirror",
            Points = Pts(Points),
            Sections = Secs(Sections),
            SurfaceZones = Zs(SurfaceZones),
            Respawns = Rs(Respawns),
            ItemBoxes = Bs(ItemBoxes),
            Features = Features.Select(f => f with { LatMin = -f.LatMax, LatMax = -f.LatMin }).ToArray(),
            Routes = Routes.Select(r => r with { Points = Pts(r.Points), Sections = Secs(r.Sections), SurfaceZones = Zs(r.SurfaceZones), Respawns = Rs(r.Respawns), ItemBoxes = Bs(r.ItemBoxes) }).ToArray(),
            Elements = Elements.Select(e => e with
            {
                LatMin = -e.LatMax, LatMax = -e.LatMin,
                Values = e.Values.ToDictionary(kv => kv.Key, kv => MirroredValueKeys.Contains(kv.Key) ? -kv.Value : kv.Value),
            }).ToArray(),
            Landmarks = Landmarks.Select(l => l with { X = -l.X, Heading = -l.Heading }).ToArray(),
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
public static partial class RallyTrackValidator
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
    public const float MinCeiling = 3.5f;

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
            if (!(Fin(s.Ceiling) && (s.Ceiling == 0f || (s.Ceiling >= MinCeiling && s.Ceiling <= 30f)))) Err($"sections[{i}].ceiling: 0 (open sky) or {MinCeiling}..30 m (a kart is 1.3 m tall)");
            if (s.VergeLimit is { } vl && !(Fin(vl) && vl >= RallyVerge.MinMaxDistance && vl <= RallyVerge.MaxMaxDistance))
                Err($"sections[{i}].vergeLimit: {RallyVerge.MinMaxDistance}..{RallyVerge.MaxMaxDistance} m from the centreline");
            if (string.IsNullOrWhiteSpace(s.VergeGround)) Err($"sections[{i}].vergeGround: required (snow, grass, frozen, rock)");
            if (s.Trail is null || (s.Trail != "" && !RallyTrails.Styles.Contains(s.Trail))) Err($"sections[{i}].trail: \"\" (paved) or one of {string.Join(", ", RallyTrails.Styles)}");
            for (int j = 0; j < s.Dressing.Length; j++)
            {
                var d = s.Dressing[j];
                string at = $"sections[{i}].dressing[{j}]";
                if (string.IsNullOrWhiteSpace(d.Kind)) Err($"{at}.kind: required");
                if (d.Side is not ("left" or "right" or "both")) Err($"{at}.side: left, right or both");
                if (!(Fin(d.Offset) && d.Offset >= 0 && d.Offset <= 60)) Err($"{at}.offset: 0..60 m");
                if (!(Fin(d.Depth) && d.Depth > 0 && d.Depth <= 80)) Err($"{at}.depth: above 0, at most 80 m");
                if (!(Fin(d.Density) && d.Density >= 0 && d.Density <= 1)) Err($"{at}.density: 0..1");
                if (!(Fin(d.Spacing) && d.Spacing >= 0)) Err($"{at}.spacing: 0 or more");
                if (!(Fin(d.HeightMin) && Fin(d.HeightMax) && d.HeightMin >= 0 && d.HeightMax >= d.HeightMin)) Err($"{at}: need 0 <= heightMin <= heightMax");
                if (!(d.From >= 0 && d.To <= 1 && d.From < d.To)) Err($"{at}: need 0 <= from < to <= 1");
                if (!(Fin(d.ClearMargin) && d.ClearMargin >= 0 && d.ClearMargin <= 20)) Err($"{at}.clearMargin: 0..20 m");
            }
        }
        if (!(Fin(t.VergeMaxDistance) && t.VergeMaxDistance >= RallyVerge.MinMaxDistance && t.VergeMaxDistance <= RallyVerge.MaxMaxDistance))
            Err($"vergeMaxDistance: {RallyVerge.MinMaxDistance}..{RallyVerge.MaxMaxDistance} m from the centreline");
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
        ValidateRoutesStructure(t, Err);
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

        ValidateVerge(t, m, Err);
        ValidateRoutesBaked(t, m, Err);
        // no road through a tunnel's rock as the TV draws it: a headwall, a wing wall, a natural face or the hill's end over a road, or a hill cut
        // back by a road into its bore (RallyTunnelRock.Conflicts; move the road or the tunnel)
        foreach (var c in RallyTunnelRock.Of(m).Conflicts) Err($"tunnel rock: {c}");
        return e;
    }


    /// <summary>The verge rules (docs/RALLY_TRACK.md rules 14 to 16): no bend tighter than the verge is wide, no verge that reaches another stretch of
    /// road, and no corner that is quicker across the verge than along the road line (by more than <see cref="RallyVerge.CutMarginMetres"/>).</summary>
    private static void ValidateVerge(RallyTrack t, RallyTrackModel m, Action<string> err)
    {
        bool anyVerge = t.Sections.Any(s => s.LeftEdge == RallyEdge.Verge || s.RightEdge == RallyEdge.Verge);
        if (!anyVerge) return;
        int M = m.Count;

        // 14. a verge may not reach the centre of the bend (the projection onto the centreline would flip over)
        for (int k = 0; k < M; k += 2)
        {
            float c = m.CurvatureAt(k);
            if (MathF.Abs(c) < 1e-4f) continue;
            var sec = t.Sections[m.SectionAt(k)];
            var inside = c > 0 ? sec.RightEdge : sec.LeftEdge;      // + = turning right = the right side is the inside
            if (inside != RallyEdge.Verge) continue;
            float lim = m.VergeLimit(m.SectionAt(k), m.Half[k]);
            if (lim > 1f / MathF.Abs(c) - 1f)
            {
                err($"verge: the bend near u={m.U[k]:F1} has a radius of {1f / MathF.Abs(c):F0} m but its verge reaches {lim:F0} m from the centreline (the verge must end at least 1 m short of the centre of the bend; lower vergeLimit)");
                break;
            }
        }

        // 15. a verge may not reach a different stretch of road (more than 70 m away along the lap) unless it lies at least 6 m above or below it
        for (int a = 0; a < M; a += 2)
        {
            var sa = t.Sections[m.SectionAt(a)];
            float reachA = (sa.LeftEdge == RallyEdge.Verge || sa.RightEdge == RallyEdge.Verge) ? m.VergeLimit(m.SectionAt(a), m.Half[a]) : 0f;
            if (reachA <= 0) continue;
            for (int b = 0; b < M; b += 2)
            {
                float ds = MathF.Abs(m.S[b] - m.S[a]);
                ds = MathF.Min(ds, m.Length - ds);
                if (ds < 70f || MathF.Abs(m.Y[a] - m.Y[b]) >= RallyTrackValidator.MinBridgeHeight) continue;
                float dx = m.X[a] - m.X[b], dz = m.Z[a] - m.Z[b];
                float need = reachA + m.Half[b] + 1f;
                if (dx * dx + dz * dz < need * need)
                {
                    err($"verge: the verge near u={m.U[a]:F1} reaches the road near u={m.U[b]:F1} (centrelines {MathF.Sqrt(dx * dx + dz * dz):F1} m apart, need {need:F1} m: lower vergeLimit, or move the road)");
                    a = M; break;
                }
            }
        }

        // 16. corner cuts (see MaxVergeCutGain)
        float worst = MaxVergeCutGain(t, m, out int worstA, out int worstB);
        if (worst > RallyVerge.CutMarginMetres)
            err($"verge: cutting across the verge from u={m.U[worstA]:F1} to u={m.U[worstB]:F1} saves {worst:F1} m of driving over the racing line (at most {RallyVerge.CutMarginMetres} m; narrow the verge with vergeLimit or widen the bend)");
    }

    /// <summary>The largest saving (metres of road driving) of any straight chord between two points of the racing line, up to 260 m apart, that crosses only verge
    /// (and road): the chord is driven at <paramref name="speedFactor"/> of the road speed off the road. Chords that leave the verge, cross a gap or an open edge, wall or
    /// shoulder do not count (the kart falls or is stopped). <paramref name="a"/> and <paramref name="b"/> are the sample indexes of the best chord (-1 when there is none).</summary>
    public static float MaxVergeCutGain(RallyTrack t, RallyTrackModel m, out int a, out int b, float speedFactor = RallyVerge.SpeedCap)
    {
        int M = m.Count;
        float L = m.Length;
        var lineX = new float[M]; var lineZ = new float[M]; var cum = new float[M + 1];
        for (int k = 0; k < M; k++) { var (x, z) = m.LinePoint(m.S[k]); lineX[k] = x; lineZ[k] = z; }
        for (int k = 0; k < M; k++)
        {
            int k2 = (k + 1) % M;
            cum[k + 1] = cum[k] + MathF.Sqrt((lineX[k2] - lineX[k]) * (lineX[k2] - lineX[k]) + (lineZ[k2] - lineZ[k]) * (lineZ[k2] - lineZ[k]));
        }
        float lineLen = cum[M];
        float worst = 0; a = -1; b = -1;
        int maxSpan = (int)(260f / (L / M));
        for (int ia = 0; ia < M; ia += 3)
        {
            int hint = ia;
            for (int n = 6; n <= maxSpan; n += 3)
            {
                int ib = (ia + n) % M;
                float arc = ib >= ia ? cum[ib] - cum[ia] : lineLen - cum[ia] + cum[ib];
                float dx = lineX[ib] - lineX[ia], dz = lineZ[ib] - lineZ[ia];
                float chord = MathF.Sqrt(dx * dx + dz * dz);
                if (chord >= arc - RallyVerge.CutMarginMetres) continue;      // cannot win even with no slowdown at all
                // walk the chord
                int steps = Math.Max(2, (int)(chord / 3f));
                float time = 0, prevX = lineX[ia], prevZ = lineZ[ia], prevS = m.S[ia];
                bool valid = true;
                for (int i = 1; i <= steps && valid; i++)
                {
                    float f = i / (float)steps;
                    float px = lineX[ia] + dx * f, pz = lineZ[ia] + dz * f;
                    var p = m.Project(px, pz, hint); hint = p.Seg;
                    float rel = m.WrapS(p.S - m.S[ia]);
                    if (rel > (n + 8) * (L / M) && rel < L - 20f) { valid = false; break; }     // the chord strays near another stretch of road
                    if (!m.HasGround(p)) { valid = false; break; }
                    var (wl, wr) = m.WallLimits(p);
                    if (p.D < wl || p.D > wr) { valid = false; break; }              // a snow bank ends the land there
                    float jump = MathF.Abs(p.S - prevS); prevS = p.S;
                    if (MathF.Min(jump, L - jump) > 40f) { valid = false; break; }   // over the bank between two stretches
                    var sec = t.Sections[p.Section];
                    bool off = MathF.Abs(p.D) > p.Half;
                    if (off)
                    {
                        var edge = p.D > 0 ? sec.RightEdge : sec.LeftEdge;
                        if (edge != RallyEdge.Verge) { valid = false; break; }      // wall, shoulder or open: not ia way across
                    }
                    float seg = MathF.Sqrt((px - prevX) * (px - prevX) + (pz - prevZ) * (pz - prevZ));
                    time += off ? seg / (m.SurfaceAt(p) == RallySurface.Ice ? 1f : speedFactor) : seg;
                    prevX = px; prevZ = pz;
                }
                if (!valid) continue;
                float gain = arc - time;      // metres of road driving saved
                if (gain > worst) { worst = gain; a = ia; b = ib; }
            }
        }
        return worst;
    }
}
