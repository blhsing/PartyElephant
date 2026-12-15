using System;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The Blender models of Jingle Pop's items, guards and talents (<c>assets-src/rally/pop_*.py</c>, made by astra; installed as
/// <c>assets/minigames/rally/pop_*.glb</c> with the shared CC0 texture library by <c>assets-src/rally/install_pop.ps1</c>), loaded through
/// <see cref="GlbProp"/> (photo-textured surfaces kept, small trims folded flat, automatic LODs). The glb front (+Z) is turned to the scene's -Z
/// (the convention of PopProjectiles and PopKartRig). Named parts (wings, a lid, a head on its spring) come out as their own nodes with the origin
/// at their pivot, so the caller can animate them. Every call returns null when the model is missing (the caller keeps its procedural stand-in).
/// </summary>
public static class PopItemArt
{
    /// <summary>Half a turn about Y: glb +Z front to the scene's -Z.</summary>
    public static readonly Basis Turn = new(Vector3.Up, Mathf.Pi);

    public static bool Has(string stem) => GlbProp.Exists(stem) && GlbProp.Load(stem) is not null;

    /// <summary>The whole model (or the model without <paramref name="without"/>) as one mesh node under <paramref name="parent"/>, turned to face -Z.</summary>
    public static MeshInstance3D? Whole(Node3D parent, string stem, uint layer, bool shadow = false, string[]? without = null, string name = "")
    {
        var g = GlbProp.Load(stem, null, without);
        if (g is null) return null;
        var mi = new MeshInstance3D
        {
            Name = name.Length > 0 ? name : stem, Mesh = g.Mesh, Layers = layer, Basis = Turn,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>A named part: a pivot node at the part's origin (its pivot) in the turned model, unrotated, holding the part's mesh in its rest
    /// orientation. Rotating the pivot turns the part about scene axes through its pivot; moving it moves the part.</summary>
    public static Node3D? Part(Node3D parent, string stem, string part, uint layer, bool shadow = false)
    {
        var g = GlbProp.Load(stem, part);
        if (g is null) return null;
        var xf = new Transform3D(Turn, Vector3.Zero) * g.PartXf;
        var piv = new Node3D { Name = part, Position = xf.Origin };
        var mi = new MeshInstance3D
        {
            Name = part + "Mesh", Mesh = g.Mesh, Layers = layer, Basis = xf.Basis,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
        piv.AddChild(mi);
        parent.AddChild(piv);
        return piv;
    }

    /// <summary>Eases a near-perfect mirror metal off (the arena's sky gives little to reflect, so full metal at low roughness renders black: the
    /// close-up check of the mirror star and the cannon ball): per-surface copies with metallic at most <paramref name="maxMetal"/>, roughness at
    /// least <paramref name="minRough"/>, and optionally a glint of the surface's own texture as emission.</summary>
    public static void Unmirror(MeshInstance3D mi, float maxMetal, float minRough, Color? glint = null, float glintEnergy = 0f)
    {
        if (mi.Mesh is not { } mesh) return;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            if (mesh.SurfaceGetMaterial(s) is not BaseMaterial3D src || src.Metallic <= maxMetal && src.Roughness >= minRough && glint is null) continue;
            var m = (BaseMaterial3D)src.Duplicate();
            m.Metallic = Math.Min(m.Metallic, maxMetal);
            m.Roughness = Math.Max(m.Roughness, minRough);
            if (glint is { } g)
            {
                m.EmissionEnabled = true; m.Emission = g; m.EmissionEnergyMultiplier = glintEnergy;
                if (m.AlbedoTexture is { } tex) { m.EmissionTexture = tex; m.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply; }
            }
            mi.SetSurfaceOverrideMaterial(s, m);
        }
    }

    /// <summary>The model's bounds in the turned (scene) space.</summary>
    public static Aabb Bounds(string stem) => GlbProp.Load(stem) is { } g ? new Transform3D(Turn, Vector3.Zero) * g.Bounds : new Aabb();

    /// <summary>The first photo-textured material of a model (for a shader that samples the same CC0 maps).</summary>
    public static BaseMaterial3D? TexturedMaterial(string stem)
    {
        if (GlbProp.Load(stem) is not { } g) return null;
        for (int s = 0; s < g.Mesh.GetSurfaceCount(); s++)
            if (g.Mesh.SurfaceGetMaterial(s) is BaseMaterial3D m && m.AlbedoTexture is not null) return m;
        return null;
    }
}
