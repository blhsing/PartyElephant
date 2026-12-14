using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace PartyElephant.Game.Characters;

/// <summary>
/// Shared avatar data: the 72 avatar ids with names and colours, the layout of the expression sheets
/// (res://assets/characters/faces/faces.json, written by assets-src/characters/face_expr.py), the expression table
/// and cached textures. Everything is loaded lazily and survives missing files (the avatars then keep their baked
/// neutral face).
/// </summary>
public static class AvatarFaces
{
    public const string Dir = "res://assets/characters/";
    public const string FaceDir = Dir + "faces/";

    /// <summary>One avatar's face data.</summary>
    public sealed record Info(string Id, string Sex, string Style, string NameZh, string NameEn, Color Color,
        string Brow, string Mouth, float BrowTop, bool Over);

    /// <summary>The layers of one expression. Brows / Mouth null = the avatar's own.</summary>
    public sealed record Look(string Eyes, string? Brows, float BrowDy, string? Mouth, string? Fx, string? Emote);

    private static bool _loaded;
    private static readonly Dictionary<string, Info> Avatars = new();
    private static readonly List<string> IdList = new();
    private static readonly Dictionary<string, Vector2> Eyes = new(), SharedEyes = new(), Brows = new(), Mouths = new(),
        Fx = new(), Emotes = new();
    private static readonly Dictionary<Expression, Look> Looks = new();
    private static readonly Dictionary<string, Texture2D?> FaceTex = new();
    private static readonly Dictionary<Emote, AtlasTexture> EmoteTex = new();
    private static Texture2D? _shared;
    private static bool _sharedTried;

    public static float PxPerDegree { get; private set; } = 512f / 120f;
    public static Vector2 FaceSize { get; private set; } = new(1024, 1296);
    public static Vector2 SharedSize { get; private set; } = new(2048, 2048);
    public static float EmoteCell { get; private set; } = 256;

    /// <summary>True when faces.json was found: expressions are available.</summary>
    public static bool Available { get { Ensure(); return Looks.Count > 0; } }

    /// <summary>The 72 avatar ids, f-cute-01 … m-evil-12.</summary>
    public static IReadOnlyList<string> Ids { get { Ensure(); return IdList; } }

    public static Info? Get(string id) { Ensure(); return Avatars.GetValueOrDefault(id); }

    /// <summary>The personality of an avatar id (its <c>style</c>, else the middle part of the id; unknown = cute).</summary>
    public static AvatarStyle StyleOf(string? id)
    {
        string style = (id is not null ? Get(id)?.Style : null) ?? (id?.Split('-') is { Length: > 1 } p ? p[1] : "");
        return style switch { "cool" => AvatarStyle.Cool, "evil" => AvatarStyle.Evil, _ => AvatarStyle.Cute };
    }

    /// <summary>A real avatar id for any id: known ids pass; anything else (null, "bot:3", …) maps to a stable pick of
    /// the 72 (same rule as the minigame scenes: bots "…:N" spread over sexes and styles). <paramref name="salt"/>
    /// shifts the pick, e.g. to avoid two bots sharing an avatar.</summary>
    public static string Resolve(string? id, int salt = 0)
    {
        Ensure();
        if (id is not null && Avatars.ContainsKey(id)) return id;
        uint h = 2166136261;
        foreach (char ch in id ?? "") { h ^= ch; h *= 16777619; }
        int colon = (id ?? "").LastIndexOf(':');
        if (colon >= 0 && int.TryParse(id![(colon + 1)..], out int n)) h = (uint)(n * 29 + 5);
        return IdList[(int)((h + (uint)salt) % (uint)IdList.Count)];
    }

    public static Look LookOf(Expression e) { Ensure(); return Looks.GetValueOrDefault(e) ?? new Look("open", null, 0, null, null, null); }

    /// <summary>Cell of an eye state: xy = pixel position, z = 1 when it lives in the shared sheet.</summary>
    public static Vector3 EyesCell(string name)
    {
        Ensure();
        if (Eyes.TryGetValue(name, out var p)) return new Vector3(p.X, p.Y, 0);
        if (SharedEyes.TryGetValue(name, out p)) return new Vector3(p.X, p.Y, 1);
        return Eyes.TryGetValue("open", out p) ? new Vector3(p.X, p.Y, 0) : new Vector3(512, 0, 0);
    }

    /// <summary>True for eye states that can blink (the avatar's own drawn eyes).</summary>
    public static bool CanBlink(string eyes) => eyes is "open" or "half" or "wide" or "side" or "sparkle" or "teary" or "narrow";

    public static Vector2 OverCell { get { Ensure(); return Eyes.GetValueOrDefault("over", new Vector2(-1, -1)); } }
    public static Vector2 BrowCell(string name) { Ensure(); return Brows.GetValueOrDefault(name, Brows.GetValueOrDefault("soft")); }
    public static Vector2 MouthCell(string name) { Ensure(); return Mouths.GetValueOrDefault(name, Mouths.GetValueOrDefault("smile")); }
    public static Vector2 FxCell(string? name) { Ensure(); return name is not null && Fx.TryGetValue(name, out var p) ? p : new Vector2(-1, -1); }

    /// <summary>The per-avatar expression sheet (null when missing).</summary>
    public static Texture2D? FaceTexture(string id)
    {
        lock (FaceTex)   // also called from the pipeline warm-up's worker thread (PipelineWarmup)
        {
            if (FaceTex.TryGetValue(id, out var t)) return t;
            string path = FaceDir + id + ".webp";
            t = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
            if (t is null) Log.Warn("avatar", "no expression sheet " + path);
            return FaceTex[id] = t;
        }
    }

    /// <summary>The sheet shared by all avatars (mouths, brows, special eyes, overlays, emotes).</summary>
    public static Texture2D? SharedTexture
    {
        get
        {
            if (_sharedTried) return _shared;
            _sharedTried = true;
            string path = FaceDir + "_shared.webp";
            _shared = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
            if (_shared is null) Log.Warn("avatar", "no shared face sheet " + path);
            return _shared;
        }
    }

    /// <summary>An emote sticker (256 px, ink outline + white edge) for Sprite3D or any 2D Control.</summary>
    public static Texture2D? EmoteTexture(Emote e)
    {
        Ensure();
        lock (EmoteTex)   // also called from the pipeline warm-up's worker thread (PipelineWarmup)
        {
            if (EmoteTex.TryGetValue(e, out var at)) return at;
            var sheet = SharedTexture;
            if (sheet is null || !Emotes.TryGetValue(e.ToString().ToLowerInvariant(), out var p)) return null;
            at = new AtlasTexture { Atlas = sheet, Region = new Rect2(p.X, p.Y, EmoteCell, EmoteCell), FilterClip = true };
            return EmoteTex[e] = at;
        }
    }

    public static Emote? EmoteOf(string? name) =>
        name is not null && Enum.TryParse<Emote>(name, true, out var e) ? e : null;

    private static void Ensure()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            string path = FaceDir + "faces.json";
            if (FileAccess.FileExists(path))
            {
                using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
                var r = doc.RootElement;
                if (r.TryGetProperty("pxPerDegree", out var ppd)) PxPerDegree = ppd.GetSingle();
                FaceSize = V2(r, "faceSize", FaceSize);
                SharedSize = V2(r, "sharedSize", SharedSize);
                if (r.TryGetProperty("emoteCell", out var ec)) EmoteCell = ec.GetSingle();
                Cells(r, "eyes", Eyes); Cells(r, "sharedEyes", SharedEyes); Cells(r, "brows", Brows);
                Cells(r, "mouths", Mouths); Cells(r, "fx", Fx); Cells(r, "emotes", Emotes);
                if (r.TryGetProperty("expressions", out var ex))
                    foreach (var p in ex.EnumerateObject())
                        if (Enum.TryParse<Expression>(p.Name, true, out var e))
                            Looks[e] = new Look(Str(p.Value, "eyes") ?? "open", Str(p.Value, "brows"),
                                p.Value.TryGetProperty("browDy", out var dy) ? dy.GetSingle() : 0, Str(p.Value, "mouth"),
                                Str(p.Value, "fx"), Str(p.Value, "emote"));
                if (r.TryGetProperty("avatars", out var av))
                    foreach (var p in av.EnumerateObject())
                    {
                        var v = p.Value;
                        string[] part = p.Name.Split('-');
                        Avatars[p.Name] = new Info(p.Name, Str(v, "sex") ?? part[0], Str(v, "style") ?? (part.Length > 1 ? part[1] : "cute"),
                            Str(v, "nameZh") ?? p.Name, Str(v, "nameEn") ?? p.Name, new Color(Str(v, "color") ?? "#FF6FA3"),
                            Str(v, "brow") ?? "soft", Str(v, "mouth") ?? "smile",
                            v.TryGetProperty("browTop", out var bt) ? bt.GetSingle() : 30f,
                            v.TryGetProperty("over", out var ov) && ov.ValueKind == JsonValueKind.True);
                    }
            }
            else Log.Warn("avatar", "missing " + path + " (no expressions)");
        }
        catch (Exception e) { Log.Error("avatar", "faces.json failed", e); }
        foreach (var sex in new[] { "f", "m" })
            foreach (var style in new[] { "cute", "cool", "evil" })
                for (int i = 1; i <= 12; i++)
                {
                    string id = $"{sex}-{style}-{i:00}";
                    IdList.Add(id);
                    if (!Avatars.ContainsKey(id))
                        Avatars[id] = new Info(id, sex, style, id, id, new Color("#FF6FA3"), "soft", "smile", 30f, false);
                }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static Vector2 V2(JsonElement r, string name, Vector2 def) =>
        r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() >= 2
            ? new Vector2(v[0].GetSingle(), v[1].GetSingle()) : def;

    private static void Cells(JsonElement r, string name, Dictionary<string, Vector2> map)
    {
        if (!r.TryGetProperty(name, out var o) || o.ValueKind != JsonValueKind.Object) return;
        foreach (var p in o.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() >= 2)
                map[p.Name] = new Vector2(p.Value[0].GetSingle(), p.Value[1].GetSingle());
    }
}
