using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// Dissolves single instances of a MultiMesh scatter (trees, crowd, lamps) instead of shrinking them: a MultiMesh can't fade one instance, so a
/// fading instance is lifted out (hidden in the MultiMesh) and drawn by its own MeshInstance3D copy whose <c>GeometryInstance3D.Transparency</c>
/// fades. A tree that blocks the lens dissolves in place, so it never looks as if it were knocked down. The copy is freed once the instance is
/// fully back. Used by <see cref="OccluderFade"/> and <c>RallyFade</c>.
/// </summary>
public sealed class InstanceDissolve
{
    private readonly Dictionary<(object Set, int Index), MeshInstance3D[]> _lifted = new();
    public int Lifted => _lifted.Count;

    /// <param name="set">Any object identifying the scatter (the instance index is per set).</param>
    /// <param name="mms">The MultiMeshes that draw the instance (e.g. near and far model, or one per surface group).</param>
    /// <param name="local">Per MultiMesh a transform applied after <paramref name="xf"/> (null = identity).</param>
    /// <param name="amt">0 = fully shown, 1 = gone.</param>
    public void Apply(object set, IReadOnlyList<MultiMeshInstance3D> mms, IReadOnlyList<Transform3D>? local, int i, Transform3D xf, float amt, float maxTransparency = 0.97f)
    {
        var key = (set, i);
        bool lifted = _lifted.TryGetValue(key, out var clones);
        if (amt <= 0.001f)
        {
            if (!lifted) return;
            foreach (var c in clones!) if (GodotObject.IsInstanceValid(c)) c.QueueFree();
            _lifted.Remove(key);
            for (int m = 0; m < mms.Count; m++)
                if (GodotObject.IsInstanceValid(mms[m])) mms[m].Multimesh.SetInstanceTransform(i, local is null ? xf : xf * local[m]);
            return;
        }
        if (!lifted)
        {
            clones = new MeshInstance3D[mms.Count];
            for (int m = 0; m < mms.Count; m++)
            {
                var mm = mms[m];
                if (!GodotObject.IsInstanceValid(mm) || mm.Multimesh?.Mesh is null) continue;
                var t = local is null ? xf : xf * local[m];
                var c = new MeshInstance3D
                {
                    Name = "Dissolve",
                    Mesh = mm.Multimesh.Mesh,
                    MaterialOverride = mm.MaterialOverride,
                    MaterialOverlay = mm.MaterialOverlay,
                    CastShadow = mm.CastShadow,
                    Layers = mm.Layers,
                    VisibilityRangeBegin = mm.VisibilityRangeBegin,
                    VisibilityRangeEnd = mm.VisibilityRangeEnd,
                    VisibilityRangeBeginMargin = mm.VisibilityRangeBeginMargin,
                    VisibilityRangeEndMargin = mm.VisibilityRangeEndMargin,
                    VisibilityRangeFadeMode = mm.VisibilityRangeFadeMode,
                    Transform = t,
                };
                mm.AddChild(c);
                clones[m] = c;
                mm.Multimesh.SetInstanceTransform(i, new Transform3D(t.Basis.Scaled(new Vector3(1e-4f, 1e-4f, 1e-4f)), t.Origin));   // hidden in the batch
            }
            _lifted[key] = clones;
        }
        float tr = Math.Clamp(amt, 0f, 1f) * maxTransparency;
        foreach (var c in clones!)
        {
            if (c is null || !GodotObject.IsInstanceValid(c)) continue;
            c.Transparency = tr;
            c.Visible = amt < 0.995f;
            c.CastShadow = amt > 0.5f ? GeometryInstance3D.ShadowCastingSetting.Off : c.CastShadow;
        }
    }
}
