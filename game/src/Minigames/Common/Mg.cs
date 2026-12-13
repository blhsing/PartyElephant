using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Shared helpers of the four minigame scenes (owner: minigame scenes): palette (docs/DESIGN.md §2), the 36 player
/// slot colours / markers (§6), fonts, shaders and small maths. Everything here is procedural; no imported assets
/// besides the characters and fonts.
/// </summary>
public static class Mg
{
    public const string ShaderDir = "res://assets/minigames/shaders/";

    // ---- palette (sRGB) ----
    public static readonly Color Ink = new("3A2348");
    public static readonly Color Midnight = new("2E2656");
    public static readonly Color Twilight = new("4B3F8F");
    public static readonly Color Snow = new("FFFFFF");
    public static readonly Color Cream = new("FFF6E5");
    public static readonly Color Frost = new("EAF4FF");
    public static readonly Color Red = new("F2364B");
    public static readonly Color Berry = new("B81F3A");
    public static readonly Color Pine = new("27B36A");
    public static readonly Color DeepPine = new("147A47");
    public static readonly Color Gold = new("FFC93C");
    public static readonly Color Caramel = new("E08A1E");
    public static readonly Color Ice = new("38B6FF");
    public static readonly Color IceLight = new("8FD0FF");
    public static readonly Color Pink = new("FF6FA3");
    public static readonly Color Grape = new("8A5CF6");
    public static readonly Color Tangerine = new("FF8A1F");
    public static readonly Color Wood = new("C98A5A");
    public static readonly Color WoodDark = new("8E5A3C");
    public static readonly Color[] Party = [Red, Gold, Pine, Ice, Pink, Grape, Tangerine, Snow];

    private static readonly string[] Vivid = ["F2364B", "38B6FF", "FFC93C", "27B36A", "8A5CF6", "FF8A1F", "FF6FA3", "14C8B8", "3D6BFF", "9BD53A", "E24BD6", "B5733C"];
    private static readonly string[] Light = ["FF9AA5", "A5DDFF", "FFE59A", "8FE0B4", "C6B0FB", "FFC48A", "FFB9D2", "8BE6DC", "A3B8FF", "CDEB98", "F2A8EC", "DDB892"];
    private static readonly string[] Deep = ["A3182B", "1378B8", "B38600", "12754A", "5330B0", "B85A00", "C2356E", "0B7F78", "1F3BB3", "5E8F12", "9A2191", "6E4322"];

    /// <summary>Colour of a 0-based slot (DESIGN §6: 12 hues × 3 tones).</summary>
    public static Color SlotColor(int slot)
    {
        slot = ((slot % 36) + 36) % 36;
        int hue = slot % 12, tone = slot / 12;
        return new Color(tone == 0 ? Vivid[hue] : tone == 1 ? Light[hue] : Deep[hue]);
    }

    /// <summary>0 vivid (solid), 1 light (dotted), 2 deep (striped).</summary>
    public static int SlotTone(int slot) => (((slot % 36) + 36) % 36) / 12;

    /// <summary>Second colour of the slot pattern (dots / stripes).</summary>
    public static Color SlotColor2(int slot)
    {
        var c = SlotColor(slot);
        return SlotTone(slot) switch { 1 => Snow, 2 => c.Lightened(0.35f), _ => c };
    }

    /// <summary>0 circle, 1 triangle, 2 square, 3 diamond, 4 star, 5 heart.</summary>
    public static int SlotMarker(int slot)
    {
        slot = ((slot % 36) + 36) % 36;
        return (slot + 2 * (slot / 12)) % 6;
    }

    /// <summary>True when text on the slot colour should be white (deep tones and red/violet/blue vivid).</summary>
    public static bool SlotTextWhite(int slot)
    {
        int tone = SlotTone(slot), hue = (((slot % 36) + 36) % 36) % 12;
        return tone == 2 || (tone == 0 && (hue == 0 || hue == 4 || hue == 8));
    }

    /// <summary>Linear-space colour for vertex colours / MultiMesh instance colours used by the mg_* shaders.</summary>
    public static Color Lin(Color c) => c.SrgbToLinear();

    // ---- avatars ----
    private static string[]? _avatarIds;
    public static string[] AvatarIds
    {
        get
        {
            if (_avatarIds is not null) return _avatarIds;
            var list = new List<string>();
            foreach (var sex in new[] { "f", "m" })
                foreach (var style in new[] { "cute", "cool", "evil" })
                    for (int i = 1; i <= 12; i++) list.Add($"{sex}-{style}-{i:00}");
            return _avatarIds = list.ToArray();
        }
    }

    /// <summary>A real avatar id for any id: known ids pass, anything else (bots: <c>bot:N</c>) maps deterministically.</summary>
    public static string ResolveAvatar(string? id, int salt = 0)
    {
        try { return Characters.AvatarFaces.Resolve(id, salt); } catch { }     // the shared rule (ARCHITECTURE §6)
        var ids = AvatarIds;
        if (id is not null && Array.IndexOf(ids, id) >= 0) return id;
        uint h = 2166136261;
        foreach (char ch in id ?? "") { h ^= ch; h *= 16777619; }
        int colon = (id ?? "").LastIndexOf(':');
        if (colon >= 0 && int.TryParse(id![(colon + 1)..], out int n)) h = (uint)(n * 29 + 5);   // bots spread over styles
        return ids[(int)((h + (uint)salt) % (uint)ids.Length)];
    }

    // ---- fonts ----
    private static Font? _font, _fontZh;
    /// <summary>Fredoka 700 with 粉圓 as fallback (digits/Latin in Fredoka, Chinese falls through).</summary>
    public static Font Font
    {
        get
        {
            if (_font is not null) return _font;
            var zh = (Font)new FontVariation { BaseFont = FontZh, VariationEmbolden = 0.8f };      // bold-ish Chinese next to Fredoka 700
            var fredoka = LoadFont("res://assets/fonts/Fredoka-Variable.ttf");
            if (fredoka is null) return _font = zh;
            var fv = new FontVariation { BaseFont = fredoka };
            fv.VariationOpentype = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = 700 };
            fv.Fallbacks = [zh];
            return _font = fv;
        }
    }

    private static Font? _nameFont;
    /// <summary>Player names (art review): Fredoka 600 for Latin, 粉圓 emboldened 0.8 for Traditional Chinese.</summary>
    public static Font NameFont
    {
        get
        {
            if (_nameFont is not null) return _nameFont;
            var fredoka = LoadFont("res://assets/fonts/Fredoka-Variable.ttf");
            if (fredoka is null) return _nameFont = FontZh;
            var zh = new FontVariation { BaseFont = FontZh, VariationEmbolden = 0.8f };
            var fv = new FontVariation { BaseFont = fredoka, VariationOpentype = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = 600 } };
            fv.Fallbacks = [zh];
            return _nameFont = fv;
        }
    }

    public static Font FontZh =>_fontZh ??= LoadFont("res://assets/fonts/jf-openhuninn-2.1.ttf") ?? ThemeDB.FallbackFont;

    private static Font? LoadFont(string path)
    {
        try
        {
            if (ResourceLoader.Exists(path) && ResourceLoader.Load(path) is Font f) return f;
            if (FileAccess.FileExists(path))
            {
                var ff = new FontFile();
                if (ff.LoadDynamicFont(path) == Error.Ok) return ff;
            }
        }
        catch (Exception e) { Log.Warn("mg", $"font {path}: {e.Message}"); }
        return null;
    }

    // ---- shaders / materials ----
    private static readonly Dictionary<string, Shader> Shaders = new();
    public static Shader Shader(string name)
    {
        if (Shaders.TryGetValue(name, out var s) && GodotObject.IsInstanceValid(s)) return s;
        string path = name.StartsWith("res://") ? name : ShaderDir + name + ".gdshader";
        s = ResourceLoader.Load<Shader>(path);
        if (s is null) { Log.Error("mg", $"shader missing: {path}"); s = new Shader { Code = "shader_type spatial; render_mode unshaded; void fragment(){ ALBEDO = vec3(1.0,0.0,1.0); }" }; }
        return Shaders[name] = s;
    }

    public static ShaderMaterial Mat(string shader, params (string name, Variant value)[] ps)
    {
        var m = new ShaderMaterial { Shader = Shader(shader) };
        foreach (var (n, v) in ps) m.SetShaderParameter(n, v);
        return m;
    }

    /// <summary>"X-ray" copy of an obstacle shader (glide_ball, glide_wall): the same picture drawn again without depth
    /// test at partial alpha (uniform / varying <c>xr</c>), after the opaque pass, so the obstacle stays visible through
    /// whatever stands in front of it. Sorting-proof alternative to making 36 skinned avatars alpha-blended.</summary>
    public static Shader Xray(string name)
    {
        string key = name + "#xray";
        if (Shaders.TryGetValue(key, out var s) && GodotObject.IsInstanceValid(s)) return s;
        string code = Shader(name).Code;
        int rm = code.IndexOf("render_mode unshaded", StringComparison.Ordinal);
        if (rm >= 0) code = code.Insert(rm + "render_mode unshaded".Length, ", depth_test_disabled, depth_draw_never, blend_mix");
        code = code.Replace("if (dither(FRAGCOORD.xy) > fade * appear) { discard; }", "");
        int last = code.LastIndexOf("ALBEDO = col;", StringComparison.Ordinal);
        if (last >= 0) code = code.Insert(last + "ALBEDO = col;".Length, " ALPHA = 0.6 * xr * fade * appear;");
        return Shaders[key] = new Shader { Code = code };
    }

    /// <summary>Toon prop material; with <paramref name="outline"/> &gt; 0 an ink hull of that width (m) is added.</summary>
    public static ShaderMaterial Toon(Color? tint = null, float outline = 0, float minPixels = 1.0f)
    {
        var m = Mat("mg_toon");
        if (tint is { } t) m.SetShaderParameter("tint", t);
        if (outline > 0) m.NextPass = Outline(outline, minPixels);
        return m;
    }

    public static ShaderMaterial Outline(float width, float minPixels = 1.0f, Color? color = null) =>
        Mat("mg_outline", ("width", width), ("min_pixels", minPixels), ("outline_color", color ?? Ink));

    /// <summary>Unlit transparent material for glows / blob shadows (vertex or instance colour × tint).</summary>
    public static ShaderMaterial Flat(Color? tint = null, float soft = 0, float ring = 0)
    {
        var m = Mat("mg_flat", ("soft", soft), ("ring", ring));
        if (tint is { } t) m.SetShaderParameter("tint", t);
        return m;
    }

    /// <summary>Inverted sphere with the gradient/stars/aurora sky; make it follow the camera or keep it huge.</summary>
    public static MeshInstance3D SkyDome(float radius, ShaderMaterial? mat = null)
    {
        var mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 32, Rings = 16 };
        return new MeshInstance3D
        {
            Name = "SkyDome",
            Mesh = mesh,
            MaterialOverride = mat ?? Mat("mg_sky"),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 16000,
        };
    }

    /// <summary>A flat XZ quad (1×1, facing up) for blob shadows and floor rings.</summary>
    public static QuadMesh GroundQuad(float size = 1) =>
        new() { Size = new Vector2(size, size), Orientation = PlaneMesh.OrientationEnum.Y };

    /// <summary>A MultiMeshInstance3D with per-instance colours (linear; use <see cref="Lin"/>) and a huge AABB.</summary>
    public static MultiMeshInstance3D Multi(Mesh mesh, int count, Material mat, string name = "Multi", bool custom = false)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = custom,
            Mesh = mesh,
            InstanceCount = count,
        };
        for (int i = 0; i < count; i++)
        {
            mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero));
            mm.SetInstanceColor(i, Colors.White);
        }
        return new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-5000, -5000, -5000), new Vector3(10000, 10000, 10000)),
        };
    }

    /// <summary>Transform at <paramref name="pos"/> with uniform <paramref name="scale"/> and yaw.</summary>
    public static Transform3D Xf(Vector3 pos, float scale = 1, float yaw = 0) =>
        new(new Basis(Vector3.Up, yaw).Scaled(new Vector3(scale, scale, scale)), pos);

    public static readonly Transform3D Hidden = new(Basis.FromScale(Vector3.Zero), new Vector3(0, -1000, 0));

    // ---- maths ----
    /// <summary>Frame-rate independent smoothing factor: <c>x += (target - x) * Damp(rate, dt)</c>.</summary>
    public static float Damp(float rate, double dt) => 1f - Mathf.Exp(-rate * (float)dt);

    public static float Hash(int n)
    {
        unchecked
        {
            uint x = (uint)n * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0xFFFFFF) / (float)0x1000000;
        }
    }

    public static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1;
        t = Mathf.Clamp(t, 0, 1);
        return 1 + c3 * Mathf.Pow(t - 1, 3) + c1 * Mathf.Pow(t - 1, 2);
    }

    public static float Smooth(float t) { t = Mathf.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Plays a sound at most once per <paramref name="minGap"/> seconds per id (36 players trigger a lot).</summary>
    public static void Sfx(string id, float volumeDb = 0, float pitch = 1, double minGap = 0.05)
    {
        double now = Log.Now;
        if (LastSfx.TryGetValue(id, out double last) && now - last < minGap) return;
        LastSfx[id] = now;
        try { AudioService.Sfx(id, volumeDb, pitch); } catch (Exception e) { Log.Warn("mg", $"sfx {id}: {e.Message}"); }
    }
    private static readonly Dictionary<string, double> LastSfx = new();

    /// <summary>One-shot sting from the manifest (pop_sting_*, rally_sting_*) over the playing loop.</summary>
    public static void Sting(string id, float volumeDb = 0)
    {
        try { if (AudioService.Instance is { } a && a.HasMusic(id)) a.PlaySting(id, volumeDb); } catch (Exception e) { Log.Warn("mg", $"sting {id}: {e.Message}"); }
    }

    /// <summary>Cross-fade the playing music to its "final" variant (true) or back to the base take (false); no-op without one.</summary>
    public static void MusicIntensity(bool final, float fadeSeconds = 1.2f)
    {
        try { AudioService.Instance?.SetMusicIntensity(final, fadeSeconds); } catch (Exception e) { Log.Warn("mg", $"music intensity: {e.Message}"); }
    }

    public static void Music(string id)
    {
        try { if (AudioService.Instance is { } a && a.HasMusic(id)) a.PlayMusic(id); } catch (Exception e) { Log.Warn("mg", $"music {id}: {e.Message}"); }
    }
}
