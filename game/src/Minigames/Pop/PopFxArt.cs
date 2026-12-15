using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The textures and materials of Jingle Pop's guard and talent effects made by astra in Blender (<c>assets/minigames/pop/fx/</c>: rendered
/// ground decals, the bauble shield's etched band, the ice rink's CC0-derived ice maps and outline mask, the tow rope) and the Pop-only shaders
/// that draw them (<c>pop_bauble_shield</c>, <c>pop_ice_rink</c>, <c>pop_fx_decal</c>). Every getter returns null when its texture is missing,
/// so the callers keep their procedural stand-ins. Materials are cached per process (a few, shared by every kart).
/// </summary>
public static class PopFxArt
{
    public const string Dir = "res://assets/minigames/pop/fx/";
    private static readonly Dictionary<string, Texture2D?> Texs = new();
    private static readonly Dictionary<string, Material> Mats = new();

    public static Texture2D? Tex(string name)
    {
        if (Texs.TryGetValue(name, out var t) && (t is null || GodotObject.IsInstanceValid(t))) return t;
        string path = Dir + name + ".png";
        t = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        return Texs[name] = t;
    }

    private static T? Cached<T>(string key, Func<T?> make) where T : Material
    {
        if (Mats.TryGetValue(key, out var m) && GodotObject.IsInstanceValid(m)) return (T)m;
        var made = make();
        if (made is not null) Mats[key] = made;
        return made;
    }

    /// <summary>The ring of a decal texture sits at this share of the quad's half width (astra's decals): a quad 2 r / 0.75 wide puts it at radius r.</summary>
    public const float DecalRing = 0.75f;

    /// <summary>A ground decal (one of the rendered PNGs) on a horizontal quad: alpha-blended, or added for a glow; instance uniform <c>fade</c>
    /// (0..1) and <c>spin</c> (radians) per mesh.</summary>
    public static ShaderMaterial? Decal(string name, bool additive = false) => Cached($"decal:{name}:{additive}", () =>
    {
        if (Tex(name) is not { } t) return null;
        var m = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + (additive ? "pop_fx_decal_add.gdshader" : "pop_fx_decal.gdshader")), RenderPriority = 1 };
        m.SetShaderParameter("tex", t);
        return m;
    });

    /// <summary>The Bauble Shield's glass shell (astra's pop_bauble_shield shader with its etched band), for a SphereMesh of radius 1.75.</summary>
    public static ShaderMaterial? Shield() => Cached("shield", () =>
    {
        if (Tex("pop_etch") is not { } etch) return null;
        var m = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + "pop_bauble_shield.gdshader") };
        m.SetShaderParameter("etch", etch);
        return m;
    });

    /// <summary>The Ice Rink's clear ice (astra's pop_ice_rink shader) for a horizontal 16 x 16 m quad; instance uniform <c>coverage</c> melts it.</summary>
    public static ShaderMaterial? Rink() => Cached("rink", () =>
    {
        if (Tex("pop_rink_mask") is not { } mask) return null;
        var m = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + "pop_ice_rink.gdshader") };
        m.SetShaderParameter("rink_d", Tex("pop_rink_d"));
        m.SetShaderParameter("rink_n", Tex("pop_rink_n"));
        m.SetShaderParameter("rink_orm", Tex("pop_rink_orm"));
        m.SetShaderParameter("rink_mask", mask);
        return m;
    });
}
