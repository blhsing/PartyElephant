using System.Text.Json;
using System.Text.Json.Serialization;

namespace PartyElephant.Core.Minigames;

// Arena data for Jingle Pop (docs/POP_ARENA.md). Plain records, JSON-serialisable with PopArenaLoader. Metres, radians, Y up, ground plane XZ,
// top view: +X right, -Z up (north). Headings and polar angles use the sim convention: 0 = north (-Z), positive clockwise (atan2(dx, -dz)).
// Every object may carry MinPlayers: it exists only in a game with at least that many players (the arena grows in rings: 1-8 core, 9-20 middle, 21-36 full).

/// <summary>Where a shape sits: <c>disc</c> (x, z, r), <c>rect</c> (x, z, hx, hz, heading: half sizes, rotated) or <c>ring</c> (x, z, r0, r1).</summary>
public record PopAreaBase
{
    public string Id { get; init; } = "";
    public string Shape { get; init; } = "disc";
    public float X { get; init; }
    public float Z { get; init; }
    public float R { get; init; }
    public float R0 { get; init; }
    public float R1 { get; init; }
    public float Hx { get; init; }
    public float Hz { get; init; }
    public float Heading { get; init; }
    public int MinPlayers { get; init; } = 1;
    /// <summary>Free text for the art step (what it is, what to dress it with).</summary>
    public string Note { get; init; } = "";
    /// <summary>The realistic PBR material the art step should texture it with (docs/POP_PROPS.md "Materials").</summary>
    public string Material { get; init; } = "";
}

/// <summary>A flat floor at a height: the base of a level. <c>Block</c>: a solid block, karts on lower levels cannot drive into its footprint (a fort, a stage).
/// <c>Reach</c> says how karts get on it: "ramp" (default: the nav check requires a way up by ramps or spirals), "bounce" (drums or jump pads), "lift", "none".
/// <c>Lift</c> moves the floor between Y and LiftY; <c>TrapPeriod</c> opens it as a hole for part of the cycle; <c>BreakAfter</c> breaks it for good after that many entries.</summary>
public sealed record PopFloor : PopAreaBase
{
    /// <summary>What a raised floor (y above 0.5 m) rests on, for the TV: terrain (a hill, knoll or mound), rock, ice, bridge (a log or plank span that springs from two landforms), stack (a pile of big presents) or cable (a hanging sleigh lift). Never a pillar.</summary>
    public string Support { get; init; } = "";
    public float Y { get; init; }
    public RallySurface Surface { get; init; } = RallySurface.Road;
    public bool Block { get; init; }
    public string Reach { get; init; } = "ramp";
    public string Level { get; init; } = "";
    public float LiftY { get; init; }
    public float LiftPeriod { get; init; }
    public float LiftPhase { get; init; }
    public float LiftDwell { get; init; } = 0.2f;
    public float TrapPeriod { get; init; }
    public float TrapOpen { get; init; } = 0.35f;
    public float TrapPhase { get; init; }
    /// <summary>The floor sinks into the cocoa when the zone it lies in closes (art hint; the sim only counts the zone damage).</summary>
    public bool SinksInFlood { get; init; }
}

/// <summary>A straight ramp: starts at (x, z) (middle of its low edge), runs <c>Length</c> metres along <c>Heading</c>, <c>Width</c> wide, from Y0 to Y1.</summary>
public sealed record PopRamp
{
    /// <summary>What the ramp is cut into or rests on: terrain, rock, ice, bridge or stack (see <see cref="PopFloor.Support"/>).</summary>
    public string Support { get; init; } = "";
    public string Id { get; init; } = "";
    public float X { get; init; }
    public float Z { get; init; }
    public float Heading { get; init; }
    public float Length { get; init; } = 20f;
    public float Width { get; init; } = 8f;
    public float Y0 { get; init; }
    public float Y1 { get; init; }
    public RallySurface Surface { get; init; } = RallySurface.Road;
    public int MinPlayers { get; init; } = 1;
    public string Note { get; init; } = "";
    public string Material { get; init; } = "";
}

/// <summary>A spiral ramp around (cx, cz): the centre line has radius <c>Radius</c>, the lane <c>Width</c>; it starts at polar angle <c>A0</c> and sweeps <c>Sweep</c> radians
/// (negative = anticlockwise) while it climbs from Y0 to Y1.</summary>
public sealed record PopSpiral
{
    /// <summary>What the spiral path is cut into or rests on: terrain, rock, ice, bridge or stack.</summary>
    public string Support { get; init; } = "";
    public string Id { get; init; } = "";
    public float Cx { get; init; }
    public float Cz { get; init; }
    public float Radius { get; init; } = 10f;
    public float Width { get; init; } = 7f;
    public float A0 { get; init; }
    public float Sweep { get; init; } = 4.5f;
    public float Y0 { get; init; }
    public float Y1 { get; init; }
    public RallySurface Surface { get; init; } = RallySurface.Road;
    public int MinPlayers { get; init; } = 1;
    public string Note { get; init; } = "";
    public string Material { get; init; } = "";
}

/// <summary>A solid obstacle (gift-box wall, post, fort wall). Karts, balls and bots treat it as a wall between <c>Y0</c> and <c>Y1</c> (absolute heights).
/// <c>Breakable</c> (cardboard): a boosting or ramming kart smashes it. <c>Spin</c> turns it about the arena centre (carousel poles). <c>Gate</c> links it to a switch plate:
/// it is solid only while that plate's gate is shut.</summary>
public sealed record PopSolid : PopAreaBase
{
    public float Y0 { get; init; }
    public float Y1 { get; init; } = 2.5f;
    public bool Breakable { get; init; }
    public float Spin { get; init; }
    public string Gate { get; init; } = "";
}

/// <summary>Overrides the surface where it lies (between YMin and YMax); later zones win.</summary>
public sealed record PopSurfaceZone : PopAreaBase
{
    public RallySurface Surface { get; init; } = RallySurface.Road;
    public float YMin { get; init; } = -1f;
    public float YMax { get; init; } = 1f;
}

/// <summary>An element the sim acts on (docs/POP_ARENA.md "Elements"). Same names and numbers as the Jingle Rally elements where one exists
/// (spinBlade, swingArm, snowballCannon, icicle, conveyor, rotatingDisc, launchPad, giftBox, boostStrip, slowStrip); plus drum, press, train, switchPlate, icePlate, lift, spill.
/// <c>Y</c> is the floor height the element stands on (NaN or omitted: found from the ground at x, z).</summary>
public sealed record PopElement : PopAreaBase
{
    public string Kind { get; init; } = "";
    public float? Y { get; init; }
    public Dictionary<string, float> Values { get; init; } = new();
    public float V(string key, float fallback) => Values.TryGetValue(key, out var v) ? v : fallback;
}

public sealed record PopBox
{
    public string Id { get; init; } = "";
    public float X { get; init; }
    public float Z { get; init; }
    public float Y { get; init; }
    public int MinPlayers { get; init; } = 1;
    public float Spin { get; init; }
    public bool Risky { get; init; }
}

public sealed record PopRing
{
    public string Id { get; init; } = "";
    /// <summary>Outer radius of the ring; the arena of a game is the largest ring whose MinPlayers is reached.</summary>
    public float R { get; init; }
    public int MinPlayers { get; init; } = 1;
    public string NameZh { get; init; } = "";
    public string NameEn { get; init; } = "";
}

/// <summary>A closing stage: at fraction <c>At</c> of the time limit everything farther than <c>R</c> from the centre is closed (warned <c>Warn</c> seconds before).
/// Stages whose radius is not smaller than the game's arena radius, or outside MinPlayers..MaxPlayers, are skipped.</summary>
public sealed record PopClosing
{
    public float R { get; init; }
    public float At { get; init; }
    public float Warn { get; init; } = 8f;
    public int MinPlayers { get; init; } = 1;
    public int MaxPlayers { get; init; } = 99;
    /// <summary>"cocoa" (the hot cocoa rises) or "gates" (the gates shut): what the renderers show.</summary>
    public string Kind { get; init; } = "cocoa";
}

public sealed record PopRim
{
    /// <summary>"wall": a glass dome rim solid at the ground level (the Snow Globe's design choice); "open": nothing, karts fall off.</summary>
    public string Kind { get; init; } = "open";
    public float Radius { get; init; }
    public float Height { get; init; } = 6f;
}

public sealed record PopLandmark
{
    public string Id { get; init; } = "";
    public string Kind { get; init; } = "";
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    public float Heading { get; init; }
    public float Height { get; init; } = 10f;
    public string Note { get; init; } = "";
    public string Material { get; init; } = "";
}

/// <summary>A scenery hint: what the art step puts on or around an area (a floor id, a ring id or "rim"). Never a guard rail or fence.</summary>
public sealed record PopDressing
{
    public string Kind { get; init; } = "";
    public string On { get; init; } = "";
    public float Density { get; init; } = 0.5f;
    public float Spacing { get; init; }
    public float HeightMin { get; init; }
    public float HeightMax { get; init; }
    public string Material { get; init; } = "";
    public string Note { get; init; } = "";
}

public sealed record PopArena
{
    public int Version { get; init; } = 1;
    public string Id { get; init; } = "";
    public string NameZh { get; init; } = "";
    public string NameEn { get; init; } = "";
    public PopRing[] Rings { get; init; } = [];
    public PopRim Rim { get; init; } = new();
    /// <summary>Spawn ring: karts stand this many metres inside the arena radius, on the ground level, facing the centre.</summary>
    public float SpawnInset { get; init; } = 5f;
    public float SpawnY { get; init; }
    /// <summary>Time limit in seconds (the setting scales it 2..5 min).</summary>
    public float TimeLimit { get; init; } = 210f;
    public PopFloor[] Floors { get; init; } = [];
    public PopRamp[] Ramps { get; init; } = [];
    public PopSpiral[] Spirals { get; init; } = [];
    public PopSolid[] Solids { get; init; } = [];
    public PopSurfaceZone[] SurfaceZones { get; init; } = [];
    public PopElement[] Elements { get; init; } = [];
    public PopBox[] ItemBoxes { get; init; } = [];
    public PopClosing[] Closings { get; init; } = [];
    /// <summary>The Shake: fractions of the time limit at which the giant hand shakes the globe, and for how many seconds.</summary>
    public float[] Shakes { get; init; } = [];
    public float ShakeSeconds { get; init; } = 5f;
    public PopLandmark[] Landmarks { get; init; } = [];
    public PopDressing[] Dressing { get; init; } = [];
    /// <summary>Look hints for the art step: sky, lights, mood (free text per key).</summary>
    public Dictionary<string, string> Look { get; init; } = new();
}

public sealed class PopArenaException(IReadOnlyList<string> errors) : Exception("invalid arena: " + string.Join("; ", errors.Take(8)) + (errors.Count > 8 ? $" (+{errors.Count - 8} more)" : ""))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

public static class PopArenaLoader
{
    public static readonly JsonSerializerOptions ReadOptions = Make(strict: true, indented: false);
    public static readonly JsonSerializerOptions WriteOptions = Make(strict: false, indented: true);

    private static JsonSerializerOptions Make(bool strict, bool indented)
    {
        var o = CoreJson.Create(indented);
        if (strict) o.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        return o;
    }

    public static string ToJson(PopArena a) => JsonSerializer.Serialize(a, WriteOptions);

    public static bool TryLoad(string json, out PopArena? arena, out IReadOnlyList<string> errors)
    {
        arena = null;
        try
        {
            var a = JsonSerializer.Deserialize<PopArena>(json, ReadOptions);
            if (a is null) { errors = ["json: empty document"]; return false; }
            errors = PopArenaValidator.Validate(a);
            if (errors.Count > 0) return false;
            arena = a;
            return true;
        }
        catch (JsonException e) { errors = [$"json: {e.Message}"]; return false; }
    }

    public static PopArena Load(string json) => TryLoad(json, out var a, out var errors) ? a! : throw new PopArenaException(errors);
}

/// <summary>The built-in arenas by id (setting <c>popArena</c>), embedded JSON, with a cache of their baked models.</summary>
public static class PopArenas
{
    public const string SnowGlobeId = "snow-globe";
    /// <summary>The built-in arenas. A second arena (a toy-factory floor) is a data-only addition: drop a file in Data, embed it, add its id here.</summary>
    public static readonly IReadOnlyList<string> Ids = [SnowGlobeId];
    private static readonly Lazy<PopArena> Globe = new(() => PopArenaLoader.Load(Read("PartyElephant.Core.Pop.snow_globe.json")));
    private static readonly Dictionary<(string, int), PopArenaModel> Cache = new();

    public static string Read(string resource)
    {
        using var s = typeof(PopArenas).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"embedded arena {resource} is missing");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public static bool IsKnown(string? id) => id is not null && Ids.Contains(id);
    public static PopArena Get(string? id) => Globe.Value;
    public static string GlobeJson() => Read("PartyElephant.Core.Pop.snow_globe.json");

    /// <summary>The baked model for this arena and player count (cached; models are read-only).</summary>
    public static PopArenaModel Model(PopArena a, int players)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue((a.Id, players), out var m)) Cache[(a.Id, players)] = m = new PopArenaModel(a, players);
            return m;
        }
    }
}
