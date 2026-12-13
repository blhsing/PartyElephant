using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The tiled PBR surfaces of the rally world (CC0 ambientCG sets baked into three BPTC TextureLayered resources by
/// <c>tools/godot/bake_rally_surfaces.gd</c>; licences in <c>assets/minigames/rally/textures/LICENSES.md</c>). Materials built on
/// <c>rally_world</c> / <c>rally_snow</c> call <see cref="Apply"/>; without the resources the shaders fall back to vertex colours only.
/// </summary>
public static class RallySurfaces
{
    // layer numbers (UV.x = 10 + layer, so MgMesh.Surf = layer + 1... see MgMesh.U)
    public const int Snow = 1, Packed = 2, Ice = 3, Planks = 4, Cobbles = 5, Steel = 6, Gingerbread = 7, Asphalt = 8, Rock = 9;
    /// <summary>Unpaved shortcut ground (the small trail arrays, CC0 ambientCG Ground048 and Gravel022, baked by <c>tools/godot/bake_rally_trail.gd</c>).</summary>
    public const int Dirt = 10, Gravel = 11;

    private static TextureLayered? _albedo, _normal, _orm, _tAlbedo, _tNormal, _tOrm;
    private static Texture2D? _rockD, _rockN, _rockO;
    private static bool _tried;

    public static bool Available { get { Load(); return _albedo is not null; } }

    private static void Load()
    {
        if (_tried) return;
        _tried = true;
        _albedo = TryLoad("albedo"); _normal = TryLoad("normal"); _orm = TryLoad("orm");
        if (_albedo is null || _normal is null || _orm is null) { _albedo = null; Log.Warn("rally", "surface texture arrays missing: world drawn with vertex colours only"); }
        _tAlbedo = TryLoad("albedo", "trail"); _tNormal = TryLoad("normal", "trail"); _tOrm = TryLoad("orm", "trail");
    }

    private static TextureLayered? TryLoad(string n, string set = "surf") =>
        ResourceLoader.Exists($"res://assets/minigames/rally/textures/{set}_{n}.webp") ? ResourceLoader.Load<TextureLayered>($"res://assets/minigames/rally/textures/{set}_{n}.webp") : null;

    /// <summary>Gives <paramref name="m"/> the three surface arrays.</summary>
    public static ShaderMaterial Apply(ShaderMaterial m)
    {
        Load();
        if (_albedo is null || Args.Has("rally-no-surf")) { m.SetShaderParameter("surf_strength", 0f); if (_albedo is null) return m; }
        m.SetShaderParameter("surf_albedo", _albedo);
        m.SetShaderParameter("surf_normal", _normal);
        m.SetShaderParameter("surf_orm", _orm);
        _rockD ??= GD.Load<Texture2D>("res://assets/minigames/rally/textures/rock_d.jpg");
        _rockN ??= GD.Load<Texture2D>("res://assets/minigames/rally/textures/rock_n.jpg");
        _rockO ??= GD.Load<Texture2D>("res://assets/minigames/rally/textures/rock_orm.jpg");
        m.SetShaderParameter("rock_albedo", _rockD);
        m.SetShaderParameter("rock_normal", _rockN);
        m.SetShaderParameter("rock_orm", _rockO);
        if (_tAlbedo is not null && _tNormal is not null && _tOrm is not null)
        {
            m.SetShaderParameter("trail_albedo", _tAlbedo);
            m.SetShaderParameter("trail_normal", _tNormal);
            m.SetShaderParameter("trail_orm", _tOrm);
        }
        return m;
    }

    /// <summary>Texture memory of the three arrays in MiB (BPTC, mipmapped).</summary>
    public static double MegaBytes()
    {
        Load();
        if (_albedo is null) return 0;
        return 3 * 8 * (1024.0 * 1024 * 1.334) / (1024.0 * 1024);
    }
}
