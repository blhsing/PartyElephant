using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// Fades props that would block a camera's view: anything within ~3 m of a camera and anything in the capsule between a camera and a subject.
/// Nodes fade with the engine's dithered per-instance <c>GeometryInstance3D.Transparency</c> (works on every material, no shader change needed);
/// MultiMesh scatter instances dissolve the same way through a lifted copy (<see cref="InstanceDissolve"/>; never shrunk, so a tree never looks felled). Generic: no game types. Call <see cref="Update"/> once per frame with every camera
/// (main, inset, split-screen cells) and every subject they follow; the fade is the maximum over all of them.
/// </summary>
public sealed class OccluderFade
{
    private sealed class NodeItem
    {
        public GeometryInstance3D[] Geos = Array.Empty<GeometryInstance3D>();
        public Vector3 Center; public float Radius; public float Amt;
    }

    private sealed class SetItem
    {
        public MultiMeshInstance3D[] Mms = Array.Empty<MultiMeshInstance3D>();
        public Transform3D[] Xf = Array.Empty<Transform3D>();
        public Transform3D[] Local = Array.Empty<Transform3D>();   // per MultiMeshInstance3D
        public float Radius, CenterHeight;
        public float[] Amt = Array.Empty<float>();
    }

    private readonly List<NodeItem> _nodes = new();
    private readonly List<SetItem> _sets = new();
    private readonly List<System.Numerics.Vector3> _cams = new(), _subs = new();
    private readonly InstanceDissolve _dissolve = new();
    public int FadedNodes { get; private set; }
    public int FadedInstances { get; private set; }
    public float MaxFade { get; set; } = 0.72f;      // semi-transparent, never gone: a ghost of the prop always stays

    /// <summary>Registers a prop (any node tree) whose world centre and bounding radius are given.</summary>
    public void AddNode(Node3D root, Vector3 centerWorld, float radius)
    {
        var geos = new List<GeometryInstance3D>();
        void Walk(Node n) { if (n is GeometryInstance3D g) geos.Add(g); foreach (var c in n.GetChildren()) Walk(c); }
        Walk(root);
        if (geos.Count > 0) _nodes.Add(new NodeItem { Geos = geos.ToArray(), Center = centerWorld, Radius = radius });
    }

    /// <summary>Registers a scatter: instance i is drawn as <c>xf[i] * local[m]</c> in MultiMesh m; fading shrinks xf[i] about its origin.</summary>
    public void AddInstances(IReadOnlyList<MultiMeshInstance3D> mms, IReadOnlyList<Transform3D> local, IReadOnlyList<Transform3D> xf, float radius, float centerHeight)
    {
        if (xf.Count == 0 || mms.Count == 0) return;
        var s = new SetItem { Mms = new MultiMeshInstance3D[mms.Count], Local = new Transform3D[mms.Count], Xf = new Transform3D[xf.Count], Radius = radius, CenterHeight = centerHeight, Amt = new float[xf.Count] };
        for (int i = 0; i < mms.Count; i++) { s.Mms[i] = mms[i]; s.Local[i] = local[i]; }
        for (int i = 0; i < xf.Count; i++) s.Xf[i] = xf[i];
        _sets.Add(s);
    }

    private static System.Numerics.Vector3 N(Vector3 v) => new(v.X, v.Y, v.Z);

    public void Update(IReadOnlyList<Vector3> cams, IReadOnlyList<Vector3> subjects, double dt)
    {
        _cams.Clear(); _subs.Clear();
        foreach (var c in cams) _cams.Add(N(c));
        foreach (var s in subjects) _subs.Add(N(s));
        float k = 1f - MathF.Exp(-(float)dt * 9f);
        int fn = 0, fi = 0;
        foreach (var it in _nodes)
        {
            float target = _cams.Count == 0 ? 0f : Shared.OcclusionMath.FadeAmount(N(it.Center), it.Radius, _cams, _subs);
            float a = it.Amt + (target - it.Amt) * k;
            if (MathF.Abs(a - it.Amt) < 0.004f && !(target == 0f && a > 0f)) continue;
            if (target == 0f && a < 0.01f) a = 0f;
            it.Amt = a;
            float t = a * MaxFade;
            foreach (var g in it.Geos) { if (GodotObject.IsInstanceValid(g)) g.Transparency = t; }
            if (a > 0.02f) fn++;
        }
        foreach (var set in _sets)
        {
            for (int i = 0; i < set.Xf.Length; i++)
            {
                var o = set.Xf[i].Origin;
                float target = 0f;
                if (_cams.Count > 0)
                {
                    // cheap reject: nothing near any camera segment can be affected
                    var c = N(new Vector3(o.X, o.Y + set.CenterHeight * set.Xf[i].Basis.Scale.Y, o.Z));
                    target = Shared.OcclusionMath.FadeAmount(c, set.Radius * set.Xf[i].Basis.Scale.X, _cams, _subs);
                }
                float a = set.Amt[i] + (target - set.Amt[i]) * k;
                if (target == 0f && a < 0.02f) a = 0f;
                if (MathF.Abs(a - set.Amt[i]) < 0.01f && !(a == 0f && set.Amt[i] != 0f)) { if (a > 0.05f) fi++; continue; }
                set.Amt[i] = a;
                _dissolve.Apply(set, set.Mms, set.Local, i, set.Xf[i], a, MaxFade);
                if (a > 0.05f) fi++;
            }
        }
        FadedNodes = fn; FadedInstances = fi;
    }
}
