using System.Reflection;
using System.Runtime.CompilerServices;

namespace PartyElephant.Core.Minigames;

/// <summary>The built-in Jingle Rally tracks by id (setting <c>rallyTrack</c>), with a cache of their baked models.</summary>
public static class RallyTracks
{
    /// <summary>Default for new games: the flagship track.</summary>
    public const string DefaultId = "santa-workshop-run";
    public const string ToylandId = "toyland-circuit";
    public static readonly IReadOnlyList<string> Ids = [DefaultId, ToylandId];

    public const string SantaResource = "PartyElephant.Core.Rally.santa_workshop_run.json";

    private static readonly Lazy<RallyTrack> Santa = new(() => RallyTrackLoader.Load(ReadResource(SantaResource)));
    private static readonly Lazy<RallyTrack> Toyland = new(ToylandCircuitData.Load);

    public static string ReadResource(string name)
    {
        using var s = typeof(RallyTracks).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"embedded track {name} is missing");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public static string SantaJson() => ReadResource(SantaResource);

    /// <summary>The track with this id (a trailing "-mirror" is ignored); unknown ids give the default. "toyland" is the grey-box generator track.</summary>
    public static RallyTrack Get(string? id)
    {
        if (id is { } s && s.EndsWith("-mirror", StringComparison.Ordinal)) id = s[..^7];
        return id switch
        {
            ToylandId => Toyland.Value,
            "toyland" => ToylandCircuit.Create(),
            _ => Santa.Value,
        };
    }

    public static bool IsKnown(string? id) => id is not null && (Ids.Contains(id) || id == "toyland");

    /// <summary>The track a frame names (the TV builds its scene from this): <paramref name="trk"/> is <c>RallyFrame.Trk</c>, <paramref name="mirrored"/> <c>RallyFrame.Mir</c>.</summary>
    public static RallyTrack ForFrame(string trk, bool mirrored)
    {
        var t = Get(trk);
        return mirrored ? t.Mirrored() : t;
    }

    private sealed class Models
    {
        public readonly object Lock = new();
        public RallyTrackModel? Plain, Mirror;
    }

    private static readonly ConditionalWeakTable<RallyTrack, Models> Cache = new();

    /// <summary>The baked model of a track (cached per track object; models are read-only and thread safe).</summary>
    public static RallyTrackModel Model(RallyTrack t, bool mirrored)
    {
        var c = Cache.GetValue(t, _ => new Models());
        lock (c.Lock)
        {
            if (mirrored) return c.Mirror ??= new RallyTrackModel(t.Mirrored());
            return c.Plain ??= new RallyTrackModel(t);
        }
    }
}
