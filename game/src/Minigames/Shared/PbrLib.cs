using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>What one realistic material hint of the arena data looks like: a CC0 photo-scanned texture set (or none), a tint, and the PBR numbers.</summary>
public sealed record PbrSpec(string? Tex, Color Tint, float Rough = 0.6f, float Metal = 0f, float Scale = 0.25f, float Normal = 1f, float Emission = 0f, float Alpha = 1f, float Clearcoat = 0f);

/// <summary>
/// The material library of the Snow Globe (docs/POP_PROPS.md "Materials"): the hint written on every arena object becomes a lit
/// <see cref="StandardMaterial3D"/> with triplanar CC0 PBR textures from <c>res://assets/minigames/pop/textures</c> (ambientCG, records in LICENSES.md).
/// A hint without textures (or when a texture file is missing) gets a tasteful coloured material of the same character (glossy red lacquer, satin
/// paper, brushed metal), never a plain white box. Shared: any scene may ask for a hint.
/// </summary>
public static class PbrLib
{
    public const string TexDir = "res://assets/minigames/pop/textures/";
    private static readonly Dictionary<string, Texture2D?> Textures = new();
    private static readonly Dictionary<string, StandardMaterial3D> Cache = new();
    private static readonly Dictionary<string, ShaderMaterial> ShaderCache = new();

    private static Color C(string hex) => new(hex);

    /// <summary>All hints of docs/POP_PROPS.md mapped to a look; unknown hints fall back by keyword (see <see cref="Describe"/>).</summary>
    public static readonly Dictionary<string, PbrSpec> Specs = new()
    {
        ["plowedAsphalt"] = new("asphalt031", C("6E7076"), 0.7f, 0f, 0.22f),
        ["plowedAsphaltHill"] = new("asphalt031", C("6E7076"), 0.7f, 0f, 0.22f),
        ["plowedAsphaltSlope"] = new("asphalt031", C("6A6C72"), 0.72f, 0f, 0.22f),
        ["clearGlazeIce"] = new("ice002", C("9CC4DC"), 0.05f, 0f, 0.12f, 0.3f, 0f, 1f, 1f),
        ["packedSnowGround"] = new("snow006", C("F2F7FF"), 0.85f, 0f, 0.22f),
        ["packedSnowGroundHill"] = new("snow006", C("EDF3FF"), 0.85f, 0f, 0.22f),
        ["packedSnowSlope"] = new("snow006", C("E4EDFA"), 0.9f, 0f, 0.26f),
        ["powderSnowDrift"] = new("snow010a", C("F6F9FF"), 0.95f, 0f, 0.18f),
        ["snowCoveredBoulder"] = new("snow010a", C("F0F5FF"), 0.9f, 0f, 0.2f),
        ["compactSnowCarrotNose"] = new("snow006", C("F4F8FF"), 0.8f, 0f, 0.5f),
        ["frozenPondIce"] = new("ice002", C("5E8AA8"), 0.08f, 0f, 0.12f, 0.6f, 0f, 1f, 0.8f),
        ["frozenPondIcePlate"] = new("ice002", C("8FB4CC"), 0.1f, 0f, 0.14f, 0.6f, 0f, 1f, 0.7f),
        ["glacierBlueIce"] = new("ice002", C("6FA8D6"), 0.12f, 0f, 0.1f, 0.8f, 0.05f, 1f, 0.6f),
        ["frozenWaterfallIce"] = new("ice002", C("7FB6E4"), 0.14f, 0f, 0.1f, 0.8f, 0.06f, 0.92f, 0.6f),
        ["clearGlassIcicle"] = new("ice002", C("BFE0F5"), 0.05f, 0f, 0.2f, 0.4f, 0.04f, 0.75f, 0.9f),
        ["frostedGlass"] = new(null, C("DDEBFA"), 0.12f, 0f, 1f, 1f, 0f, 0.18f, 0.6f),
        ["polishedWalnutWood"] = new("woodfloor043", C("6B3E22"), 0.28f, 0f, 0.3f, 0.8f, 0f, 1f, 0.5f),
        ["gingerbreadBakedBoard"] = new("lib:ginger", C("F4E8DC"), 0.72f, 0f, 0.55f, 1f),
        ["royalIcing"] = new("lib:icing", C("FFFFFF"), 0.5f, 0f, 0.7f, 0.6f),
        ["gingerbreadRoofIcing"] = new("cork003", C("F4EDE3"), 0.35f, 0f, 0.5f, 0.5f, 0f, 1f, 0.4f),
        ["gingerbreadWithIcing"] = new("cork003", C("C27A32"), 0.55f, 0f, 0.45f, 1f),
        ["giftBoxStackWrapped"] = new(null, C("C8283C"), 0.32f, 0f, 1f, 1f, 0f, 1f, 0.3f),
        ["wrappingPaperBox"] = new(null, C("2B9F5F"), 0.34f, 0f, 1f, 1f, 0f, 1f, 0.3f),
        ["giftWrapRibbonRamp"] = new(null, C("D6283F"), 0.25f, 0f, 1f, 1f, 0f, 1f, 0.5f),
        ["cardboardCorrugated"] = new("cardboard002", C("D3A66E"), 0.88f, 0f, 0.35f),
        ["paintedTinToyPlatform"] = new("metal032", C("B8242B"), 0.35f, 0.5f, 0.3f, 0.5f),
        ["paintedTinCannon"] = new("metal032", C("2C6B3A"), 0.32f, 0.55f, 0.3f, 0.5f),
        ["paintedTinTrain"] = new("metal032", C("C0232B"), 0.3f, 0.55f, 0.3f, 0.5f),
        ["paintedToyDrumSkin"] = new(null, C("EFE6D2"), 0.55f, 0f, 1f),
        ["paintedWoodPlatform"] = new("woodfloor043", C("B3342F"), 0.42f, 0f, 0.3f, 0.7f),
        ["paintedWoodNutcracker"] = new("woodfloor043", C("A82731"), 0.4f, 0f, 0.3f, 0.7f),
        ["paintedWoodSleigh"] = new("woodfloor043", C("B02030"), 0.3f, 0f, 0.3f, 0.7f, 0f, 1f, 0.5f),
        ["paintedBrassPole"] = new(null, C("D6A23A"), 0.22f, 0.95f, 1f),
        ["candyCaneStripedPaint"] = new(null, C("F4F0EA"), 0.2f, 0f, 1f, 1f, 0f, 1f, 0.8f),
        ["candyStripedWoodGate"] = new("woodfloor043", C("E8E2DA"), 0.35f, 0f, 0.3f, 0.5f),
        ["candyCaneBridgeDeck"] = new(null, C("EDE6DC"), 0.3f, 0f, 1f),
        ["weatheredLogPlanks"] = new("woodfloor043", C("8A6B4C"), 0.8f, 0f, 0.28f),
        ["mossyGraniteBoulder"] = new("rock030", C("A7AEA3"), 0.85f, 0f, 0.2f),
        ["mossyGraniteSnow"] = new("rock030", C("B8BFC6"), 0.85f, 0f, 0.2f),
        ["brushedSteelPress"] = new("metal032", C("B9C0C8"), 0.38f, 0.9f, 0.3f),
        ["brushedSteelChute"] = new("metal032", C("C2C9D0"), 0.34f, 0.9f, 0.3f),
        ["rubberConveyorBelt"] = new(null, C("1D1C22"), 0.85f, 0f, 1f),
        ["yellowPressurePlate"] = new("metal032", C("F2B91F"), 0.3f, 0.3f, 0.4f),
        ["redJellySpill"] = new(null, C("D0182E"), 0.08f, 0f, 1f, 1f, 0.08f, 0.82f, 0.9f),
        ["maplesyrupPuddle"] = new(null, C("B8680F"), 0.06f, 0f, 1f, 1f, 0.05f, 0.88f, 0.9f),
        ["machineOilPuddle"] = new(null, C("141218"), 0.03f, 0.2f, 1f, 1f, 0f, 0.95f, 1f),
        ["grayWetSlush"] = new("snow006", C("A5AEB8"), 0.35f, 0f, 0.3f),
        ["stickyTapeRoll"] = new(null, C("B88A55"), 0.3f, 0f, 1f, 1f, 0f, 0.9f, 0.5f),
        ["chevronBoostDecal"] = new(null, C("FFD23C"), 0.4f, 0f, 1f, 1f, 1.0f),
        ["pineNeedlesFlockedSnow"] = new("snow010a", C("2F5F42"), 0.8f, 0f, 0.3f),
        ["pineNeedlesAndGlassBaubles"] = new("snow010a", C("2A6A3E"), 0.78f, 0f, 0.3f),
        ["pineTrunkBark"] = new("bark014", C("7A5B45"), 0.9f, 0f, 0.3f),
        ["weatheredPlankSnowBrick"] = new("woodfloor043", C("7C6A5A"), 0.9f, 0f, 0.28f),
        ["woodenTrapdoorHatch"] = new("woodfloor043", C("8A5A33"), 0.7f, 0f, 0.3f),
        ["paperLanternWarm"] = new(null, C("FFB45A"), 0.7f, 0f, 1f, 1f, 1.4f, 0.95f),
        ["glassBulbWarmWhite"] = new(null, C("FFE7B0"), 0.1f, 0f, 1f, 1f, 2.2f),
        ["mirrorGlassBauble"] = new(null, C("E8EEF5"), 0.04f, 1f, 1f),
        ["softSkin"] = new(null, C("E8B598"), 0.6f, 0f, 1f),
    };

    /// <summary>The look of a hint, with a keyword fallback for hints that are not in the table (new art from the helpers).</summary>
    public static PbrSpec Describe(string hint)
    {
        if (Specs.TryGetValue(hint, out var s)) return s;
        string h = hint.ToLowerInvariant();
        if (h.Contains("asphalt") || h.Contains("road")) return Specs["plowedAsphalt"];
        if (h.Contains("snow")) return Specs["packedSnowGround"];
        if (h.Contains("ice") || h.Contains("glacier")) return Specs["glacierBlueIce"];
        if (h.Contains("rock") || h.Contains("granite") || h.Contains("boulder")) return Specs["mossyGraniteBoulder"];
        if (h.Contains("wood") || h.Contains("plank") || h.Contains("log")) return Specs["weatheredLogPlanks"];
        if (h.Contains("tin") || h.Contains("steel") || h.Contains("metal")) return Specs["brushedSteelPress"];
        if (h.Contains("gift") || h.Contains("paper") || h.Contains("ribbon")) return Specs["wrappingPaperBox"];
        if (h.Contains("ginger")) return Specs["gingerbreadWithIcing"];
        if (h.Contains("pine") || h.Contains("fir") || h.Contains("needle")) return Specs["pineNeedlesFlockedSnow"];
        if (h.Contains("glass")) return Specs["frostedGlass"];
        return new PbrSpec(null, C("B9788C"), 0.5f);   // an unknown hint is a dusty rose lacquer, not a white box
    }

    /// <summary>Texture sets shared with the Rally art (<c>rally/textures/lib</c>, CC0, records in the Rally LICENSES): colour, normal, ORM (rough in G).
    /// Their colour maps are real albedo (not mid grey), so the tint is not lifted.</summary>
    private static readonly Dictionary<string, string[]> LibSets = new()
    {
        ["lib:ginger"] = ["ginger_d_a0b4aa72.jpg", "ginger_n_535fc9f1.jpg", "ginger_orm_bdbc5326.jpg"],
        ["lib:icing"] = ["snow_d_5a9f7522.jpg", "snow_n_b688abce.jpg", "snow_orm_88bd53e9.jpg"],
    };
    public const string LibDir = "res://assets/minigames/rally/textures/lib/";

    public static Texture2D? Tex(string id, string kind)
    {
        string key = id + "_" + kind;
        if (Textures.TryGetValue(key, out var t)) return t;
        string path = LibSets.TryGetValue(id, out var lib) ? LibDir + lib[kind == "color" ? 0 : kind == "normal" ? 1 : 2] : TexDir + key + ".jpg";
        Texture2D? tex = null;
        try
        {
            if (ResourceLoader.Exists(path)) tex = ResourceLoader.Load<Texture2D>(path);
            else
            {
                string abs = ProjectSettings.GlobalizePath(path);
                if (System.IO.File.Exists(abs)) { var img = Image.LoadFromFile(abs); if (img is not null) { img.GenerateMipmaps(); tex = ImageTexture.CreateFromImage(img); } }
            }
        }
        catch (Exception e) { Log.Warn("pop", $"texture {path}: {e.Message}"); }
        if (tex is null) Log.Warn("pop", $"texture missing: {path} (coloured fallback)");
        return Textures[key] = tex;
    }

    /// <summary>A lit material for a hint. <paramref name="world"/>: triplanar in world space (static scenery); else in object space (props that move).
    /// <paramref name="vertexColor"/>: multiply the mesh's vertex colours in (stripes, trim). Cached per argument set; do not mutate the result.</summary>
    public static StandardMaterial3D Mat(string hint, bool world = true, bool vertexColor = false, Color? tint = null)
    {
        string key = hint + (world ? "|w" : "|o") + (vertexColor ? "|v" : "") + (tint is { } tc ? "|" + tc.ToHtml() : "");
        if (Cache.TryGetValue(key, out var m)) return m;
        var spec = Describe(hint);
        var col = tint ?? spec.Tint;
        m = new StandardMaterial3D
        {
            ResourceName = hint,
            AlbedoColor = col,
            Roughness = spec.Rough,
            Metallic = spec.Metal,
            MetallicSpecular = 0.5f,
            VertexColorUseAsAlbedo = vertexColor,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        };
        if (spec.Tex is { } id)
        {
            var a = Tex(id, "color");
            if (a is not null)
            {
                m.AlbedoTexture = a;
                m.Uv1Triplanar = true;
                m.Uv1WorldTriplanar = world;
                m.Uv1Scale = new Vector3(spec.Scale, spec.Scale, spec.Scale);
                m.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                bool lib = LibSets.ContainsKey(id);
                m.AlbedoColor = lib ? col : col * (spec.Metal > 0.3f ? 1.4f : 1.9f);   // photo textures are mid grey: lift to the intended tint
                if (Tex(id, "normal") is { } n) { m.NormalEnabled = true; m.NormalTexture = n; m.NormalScale = spec.Normal; }
                if (Tex(id, "rough") is { } r) { m.RoughnessTexture = r; m.RoughnessTextureChannel = lib ? BaseMaterial3D.TextureChannel.Green : BaseMaterial3D.TextureChannel.Red; m.Roughness = Math.Clamp(spec.Rough * 1.25f, 0f, 1f); }
            }
        }
        if (spec.Clearcoat > 0) { m.ClearcoatEnabled = true; m.Clearcoat = spec.Clearcoat; m.ClearcoatRoughness = 0.08f; }
        if (spec.Emission > 0) { m.EmissionEnabled = true; m.Emission = spec.Tint; m.EmissionEnergyMultiplier = spec.Emission; }
        if (spec.Alpha < 0.99f) { m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha; m.AlbedoColor = new Color(m.AlbedoColor, spec.Alpha); }
        return Cache[key] = m;
    }

    /// <summary>The lit landscape shader with all its CC0 texture sets bound (shaders/pop_terrain.gdshader).</summary>
    public static ShaderMaterial Terrain()
    {
        if (ShaderCache.TryGetValue("terrain", out var sm)) return sm;
        sm = new ShaderMaterial { Shader = Mg.Shader("pop_terrain") };
        void Set(string uniform, string id, string kind) { if (Tex(id, kind) is { } t) sm.SetShaderParameter(uniform, t); }
        Set("asph_a", "asphalt031", "color"); Set("asph_n", "asphalt031", "normal"); Set("asph_r", "asphalt031", "rough");
        Set("snow_a", "snow006", "color"); Set("snow_n", "snow006", "normal"); Set("snow_r", "snow006", "rough");
        Set("pow_a", "snow010a", "color"); Set("pow_n", "snow010a", "normal");
        Set("ice_a", "ice002", "color"); Set("ice_n", "ice002", "normal");
        Set("rock_a", "rock030", "color"); Set("rock_n", "rock030", "normal"); Set("rock_r", "rock030", "rough");
        Set("wood_a", "woodfloor043", "color"); Set("wood_n", "woodfloor043", "normal");
        Set("bisc_a", "cork003", "color"); Set("bisc_n", "cork003", "normal");
        return ShaderCache["terrain"] = sm;
    }
}
