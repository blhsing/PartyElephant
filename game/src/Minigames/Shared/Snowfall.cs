using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// Soft fluffy falling snow for any 3D scene (Jingle Pop, and Rally when its dressing merges): two MultiMeshes of camera-facing flakes
/// (many small ones and a few big, blurry ones near the lens) animated entirely in the vertex shader (shaders/pop_snowfall.gdshader),
/// wrapped in a box around whichever camera renders them. Zero CPU cost per frame. <see cref="Layers"/> puts the flakes on a 3D layer
/// (Jingle Pop uses its world layer so that replay cameras see them too).
/// </summary>
public partial class Snowfall : Node3D
{
    private readonly ShaderMaterial _far, _near;
    private readonly MultiMeshInstance3D _farMm, _nearMm;

    public Snowfall(int fineFlakes = 5200, int bigFlakes = 700, float boxSize = 70f)
    {
        Name = "Snowfall";
        _far = new ShaderMaterial { Shader = Mg.Shader("pop_snowfall"), RenderPriority = 5 };
        _far.SetShaderParameter("box", new Vector3(boxSize, boxSize * 0.6f, boxSize));
        _far.SetShaderParameter("size", 0.11f);
        _far.SetShaderParameter("opacity", 0.85f);
        _near = new ShaderMaterial { Shader = Mg.Shader("pop_snowfall"), RenderPriority = 6 };
        _near.SetShaderParameter("box", new Vector3(boxSize * 0.35f, boxSize * 0.22f, boxSize * 0.35f));
        _near.SetShaderParameter("size", 0.34f);
        _near.SetShaderParameter("fall", 0.95f);
        _near.SetShaderParameter("opacity", 0.55f);
        _farMm = Mg.Multi(new QuadMesh { Size = Vector2.One }, fineFlakes, _far, "FineFlakes");
        _nearMm = Mg.Multi(new QuadMesh { Size = Vector2.One }, bigFlakes, _near, "BigFlakes");
        AddChild(_farMm); AddChild(_nearMm);
    }

    public uint Layers { set { _farMm.Layers = value; _nearMm.Layers = value; } }

    /// <summary>Wind in m/s (x, y, z); a gust during the Shake blows sideways.</summary>
    public void SetWind(Vector3 w) { _far.SetShaderParameter("wind", w); _near.SetShaderParameter("wind", w * 1.3f); }

    public void SetFall(float speed) { _far.SetShaderParameter("fall", speed); _near.SetShaderParameter("fall", speed * 0.75f); }
}
