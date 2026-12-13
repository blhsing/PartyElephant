using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Universal near and line-of-sight fade of the dressing: every prop instance (crowd, firs of all LODs, lamps, gifts, snowmen, banners, lanterns,
/// wreaths, arches) whose body meets the capsule from a camera to a subject kart, or that is within about 4 m of a camera, shrinks away within
/// roughly 0.15 s and grows back when the view is clear. Instances live in per-cell MultiMeshes (near and far model share the instance order), so a
/// group is only touched while a camera or segment is near it; the rest of the frame costs a handful of box tests.
/// </summary>
public sealed class RallyFade
{
    private sealed class Group
    {
        public MultiMeshInstance3D[] Mms = Array.Empty<MultiMeshInstance3D>();
        public Transform3D[] Xf = Array.Empty<Transform3D>();
        public float[] Amt = Array.Empty<float>();
        public float Radius, Height;
        public Aabb Box;
        public int Active;
    }

    private readonly List<Group> _groups = new();
    private readonly List<System.Numerics.Vector3> _cams = new(), _subs = new();
    public int Faded { get; private set; }
    public int TotalInstances { get; private set; }

    public void Add(IReadOnlyList<MultiMeshInstance3D> mms, IReadOnlyList<Transform3D> xf, float radius, float height)
    {
        if (xf.Count == 0 || mms.Count == 0) return;
        var g = new Group { Mms = new MultiMeshInstance3D[mms.Count], Xf = new Transform3D[xf.Count], Amt = new float[xf.Count], Radius = radius, Height = height };
        for (int i = 0; i < mms.Count; i++) g.Mms[i] = mms[i];
        var bb = new Aabb(xf[0].Origin, Vector3.Zero);
        for (int i = 0; i < xf.Count; i++)
        {
            g.Xf[i] = xf[i];
            float sc = MathF.Max(xf[i].Basis.Scale.X, xf[i].Basis.Scale.Y);
            bb = bb.Expand(xf[i].Origin).Expand(xf[i].Origin + new Vector3(0, height * sc, 0));
        }
        g.Box = bb.Grow(radius * 1.2f + 1f);
        _groups.Add(g);
        TotalInstances += xf.Count;
    }

    private static System.Numerics.Vector3 N(Vector3 v) => new(v.X, v.Y, v.Z);

    private static float DistToBox(Aabb b, Vector3 p)
    {
        var d = new Vector3(Math.Max(Math.Max(b.Position.X - p.X, 0), p.X - (b.Position.X + b.Size.X)), Math.Max(Math.Max(b.Position.Y - p.Y, 0), p.Y - (b.Position.Y + b.Size.Y)), Math.Max(Math.Max(b.Position.Z - p.Z, 0), p.Z - (b.Position.Z + b.Size.Z)));
        return d.Length();
    }

    /// <summary>Segment against a box, grown: true when the box could hold a prop that touches the segment (cheap slab-free test: distance of the box centre).</summary>
    private static bool MayTouch(Aabb b, Vector3 a, Vector3 c)
    {
        var centre = b.GetCenter(); float rad = b.Size.Length() * 0.5f;
        float len2 = (c - a).LengthSquared();
        float t = len2 < 1e-6f ? 0f : Math.Clamp((centre - a).Dot(c - a) / len2, 0f, 1f);
        return (a + (c - a) * t).DistanceTo(centre) <= rad + 2.5f;
    }

    /// <summary>One call per frame with every camera on air and the subject karts they are filming (the main picture, the inset, replay cameras).</summary>
    public void Update(IReadOnlyList<Vector3> cams, IReadOnlyList<Vector3> subjects, double dt)
    {
        _cams.Clear(); _subs.Clear();
        foreach (var c in cams) _cams.Add(N(c));
        foreach (var s in subjects) _subs.Add(N(s));
        float k = 1f - MathF.Exp(-(float)dt * 18f);
        int faded = 0;
        foreach (var g in _groups)
        {
            bool near = false;
            if (_cams.Count > 0)
            {
                foreach (var c in cams) if (DistToBox(g.Box, c) < 5f) { near = true; break; }
                if (!near)
                    foreach (var c in cams) { foreach (var s in subjects) if (MayTouch(g.Box, c, s)) { near = true; break; } if (near) break; }
            }
            if (!near && g.Active == 0) continue;
            int active = 0;
            for (int i = 0; i < g.Xf.Length; i++)
            {
                float target = 0f;
                float sc0 = MathF.Max(g.Xf[i].Basis.Scale.X, g.Xf[i].Basis.Scale.Y);
                if (near)
                {
                    var o = g.Xf[i].Origin;
                    // a tall prop is tested at three heights (foot, middle, top): a trunk and a crown both block a lens
                    float h = g.Height * sc0;
                    float rad = MathF.Max(0.25f, g.Radius * sc0 * 0.5f);
                    for (int q = 0; q < 3 && target < 0.99f; q++)
                    {
                        var c = N(new Vector3(o.X, o.Y + h * (0.12f + 0.38f * q), o.Z));
                        target = MathF.Max(target, OcclusionMath.FadeAmount(c, rad / 0.6f, _cams, _subs, 4f, 1.5f));
                    }
                }
                float a = g.Amt[i] + (target - g.Amt[i]) * k;
                if (target == 0f && a < 0.02f) a = 0f;
                if (target >= 0.99f && a > 0.98f) a = 1f;
                if (MathF.Abs(a - g.Amt[i]) < 0.004f) { if (a > 0.02f) active++; continue; }
                g.Amt[i] = a;
                float sc = MathF.Max(0.0005f, 1f - a);
                var xf = new Transform3D(g.Xf[i].Basis.Scaled(new Vector3(sc, sc, sc)), g.Xf[i].Origin);
                foreach (var mm in g.Mms) if (GodotObject.IsInstanceValid(mm)) mm.Multimesh.SetInstanceTransform(i, xf);
                if (a > 0.02f) active++;
            }
            g.Active = active; faded += active;
        }
        Faded = faded;
    }
}
