using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The train's swept envelope and the check that nothing in the built scene reaches into it: every vertex of every static mesh and scattered
/// instance (trees with their whole canopy, bushes, rocks, drifts, snowmen, posts, presents, landmarks, dressing on every tier) must stay out of
/// the band |r - R| &lt; <see cref="TrainEnvelopeHalfWidth"/> between <see cref="TrainEnvelopeFloor"/> and <see cref="TrainEnvelopeTop"/>.
/// The half width is the widest train car's half width (measured from the art), its overhang on the curve (a straight car of half length L
/// on a ring of radius R sticks out by about L^2 / 2R) and a clearance margin. Run by the review scene (<c>--pop-train-check</c>, exit code 3 on
/// a hit); the railway itself, the train and its smoke, the ground and the tunnel bores are what the envelope is made for and are left out.
/// </summary>
public sealed partial class PopArenaScene
{
    /// <summary>Clearance kept beyond the train's own body (branches, needles and rock lips included).</summary>
    public const float TrainClearMargin = 0.75f;
    private float _trainHalfW = 2.2f, _trainTop = 5.2f, _trainHalfLen = 3.85f;
    private const float ProfileStep = 0.2f;
    /// <summary>The cars' half width per height band (world y / ProfileStep), from the art: roofs and chimneys are narrower than the bodies.</summary>
    private float[] _trainProfile = [];

    /// <summary>Half width of the envelope at height <paramref name="y"/> (negative above or below it): the widest car within the margin
    /// above or below that height, plus the curve overhang and the margin.</summary>
    public float EnvelopeHalfWidthAt(float y)
    {
        if (y < TrainEnvelopeFloor || y > TrainEnvelopeTop) return -1f;
        float R = TrainRadius, overhang = R > 1f ? _trainHalfLen * _trainHalfLen / (2f * R) : 0f;
        if (_trainProfile.Length == 0) return TrainEnvelopeHalfWidth;
        int lo = Math.Max(0, (int)MathF.Floor((y - TrainClearMargin) / ProfileStep)), hi = Math.Min(_trainProfile.Length - 1, (int)MathF.Floor((y + TrainClearMargin) / ProfileStep));
        float w = 0f;
        for (int k = lo; k <= hi; k++) w = MathF.Max(w, _trainProfile[k]);
        // below the cars' floor the bogies and wheels still need the full width at the margin's distance
        return w > 0f ? w + overhang + TrainClearMargin : -1f;
    }

    /// <summary>Half width of the swept envelope about the track centre line (m).</summary>
    public float TrainEnvelopeHalfWidth
    {
        get
        {
            float R = TrainRadius;
            float overhang = R > 1f ? _trainHalfLen * _trainHalfLen / (2f * R) : 0f;
            return _trainHalfW + overhang + TrainClearMargin;
        }
    }
    /// <summary>Lowest checked height: the ballast, sleepers and rails are below this (m above the ground).</summary>
    public const float TrainEnvelopeFloor = 0.6f;
    /// <summary>Top of the envelope: the tallest car plus the margin (m).</summary>
    public float TrainEnvelopeTop => _trainTop + TrainClearMargin;

    /// <summary>Radius of the train's ring (0 when the arena has no train).</summary>
    public float TrainRadius
    {
        get { foreach (var e in Model.Elements) if (e.Code == PopEl.Train) return e.Data.V("radius", 58f); return 0f; }
    }

    /// <summary>Records the widest and tallest car (car-local bounds of the art) for the envelope.</summary>
    private void MeasureTrain(IEnumerable<Node3D> cars)
    {
        float hw = 0f, top = 0f, hl = 0f;
        var prof = new float[64];
        foreach (var car in cars)
        {
            foreach (var n in Descend(car))
                if (n is MeshInstance3D mi && mi.Mesh is not null && mi.Visible && mi.Name.ToString() != "Far")
                {
                    // the mesh's transform relative to the car root (the scene is not in the tree yet: no global transforms)
                    var rel = Transform3D.Identity;
                    for (Node? c = mi; c is not null && c != car; c = c.GetParent()) if (c is Node3D c3) rel = c3.Transform * rel;
                    var b = rel * mi.Mesh.GetAabb();
                    for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                        foreach (var v in mi.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                        {
                            var p = rel * v;
                            int k = Math.Clamp((int)MathF.Floor((p.Y + TrainRailTop) / ProfileStep), 0, prof.Length - 1);
                            prof[k] = MathF.Max(prof[k], MathF.Abs(p.X));
                        }
                    hw = MathF.Max(hw, MathF.Max(MathF.Abs(b.Position.X), MathF.Abs(b.End.X)));
                    hl = MathF.Max(hl, MathF.Max(MathF.Abs(b.Position.Z), MathF.Abs(b.End.Z)));
                    top = MathF.Max(top, b.End.Y);
                }
        }
        if (hw > 0.5f) { _trainHalfW = hw; _trainTop = top + TrainRailTop; _trainHalfLen = MathF.Max(hl, 1f); _trainProfile = prof; }
    }

    /// <summary>Everything in the scene that reaches into the train's envelope: "node: n vertices, e.g. (x, y, z)" per offender.</summary>
    public List<string> TrainClearanceHits()
    {
        var hits = new List<string>();
        float R = TrainRadius;
        if (R <= 0f) return hits;
        float hw = TrainEnvelopeHalfWidth, y0 = TrainEnvelopeFloor, y1 = TrainEnvelopeTop;
        float rin = R - hw, rout = R + hw;
        bool In(Vector3 p)
        {
            float w = EnvelopeHalfWidthAt(p.Y);
            if (w <= 0f) return false;
            float rr = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
            return MathF.Abs(rr - R) < w;
        }
        foreach (var n in Descend(Root))
        {
            if (n is not GeometryInstance3D gi || !gi.IsVisibleInTree() || Exempt(n)) continue;
            if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
            {
                // a quick reject on the bounds, then the vertices
                var box = mi.GlobalTransform * mesh.GetAabb();
                if (!BoxMeetsBand(box, rin, rout, y0, y1)) continue;
                int count = 0; Vector3 at = default;
                var t = mi.GlobalTransform;
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                    foreach (var v in mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                    {
                        var p = t * v;
                        if (In(p)) { if (count == 0) at = p; count++; }
                    }
                if (count > 0) hits.Add($"{Path(n)}: {count} vertices, e.g. ({at.X:0.0}, {at.Y:0.0}, {at.Z:0.0})");
            }
            else if (n is MultiMeshInstance3D mmi && mmi.Multimesh is { Mesh: { } im } mm)
            {
                Vector3[]? verts = null;
                var g = mmi.GlobalTransform;
                int shown = mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount;
                for (int i = 0; i < shown; i++)
                {
                    var xf = mm.GetInstanceTransform(i);
                    if (xf.Basis.Determinant() < 1e-6f) continue;          // hidden instance
                    var wx = g * xf;
                    if (!BoxMeetsBand(wx * im.GetAabb(), rin, rout, y0, y1)) continue;
                    if (verts is null)
                    {
                        var all = new List<Vector3>();
                        for (int s = 0; s < im.GetSurfaceCount(); s++) all.AddRange(im.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array());
                        verts = all.ToArray();
                    }
                    int count = 0; Vector3 at = default;
                    foreach (var v in verts) { var p = wx * v; if (In(p)) { if (count == 0) at = p; count++; } }
                    if (count > 0) hits.Add($"{Path(n)}[{i}]: {count} vertices, e.g. ({at.X:0.0}, {at.Y:0.0}, {at.Z:0.0})");
                }
            }
        }
        return hits;

        static string Path(Node n)
        {
            var parts = new List<string>();
            for (var c = n; c is not null && parts.Count < 4; c = c.GetParent()) parts.Insert(0, c.Name);
            return string.Join("/", parts);
        }
    }

    private static bool BoxMeetsBand(Aabb b, float rin, float rout, float y0, float y1)
    {
        if (b.End.Y < y0 || b.Position.Y > y1) return false;
        // nearest and farthest horizontal distance of the box from the ring's centre
        float nx = MathF.Max(b.Position.X, MathF.Min(0f, b.End.X)), nz = MathF.Max(b.Position.Z, MathF.Min(0f, b.End.Z));
        float near = MathF.Sqrt(nx * nx + nz * nz);
        float fx = MathF.Max(MathF.Abs(b.Position.X), MathF.Abs(b.End.X)), fz = MathF.Max(MathF.Abs(b.Position.Z), MathF.Abs(b.End.Z));
        float far = MathF.Sqrt(fx * fx + fz * fz);
        return near < rout && far > rin;
    }

    /// <summary>True when world bounds reach into the train's envelope (scatter placement drops such instances: a tree's whole canopy counts).</summary>
    private bool InTrainBand(Aabb world)
    {
        float R = TrainRadius;
        if (R <= 0f) return false;
        float hw = TrainEnvelopeHalfWidth;
        return BoxMeetsBand(world, R - hw, R + hw, TrainEnvelopeFloor, TrainEnvelopeTop);
    }

    /// <summary>Bounds of a model in its own root's space (works before the scene is in the tree).</summary>
    private static Aabb LocalAabbOf(Node root)
    {
        Aabb? bb = null;
        void Walk(Node x, Transform3D t)
        {
            if (x != root && x is Node3D n3) t *= n3.Transform;
            if (x is MeshInstance3D mi && mi.Mesh is not null) { var b = t * mi.Mesh.GetAabb(); bb = bb is null ? b : bb.Value.Merge(b); }
            foreach (var c in x.GetChildren()) Walk(c, t);
        }
        Walk(root, Transform3D.Identity);
        return bb ?? new Aabb();
    }

    /// <summary>What the envelope is for: the railway, the train cars and their smoke, the ground, sky and weather, and the tunnels' open bores
    /// (their jambs and lintel are checked by the vertex test like everything else: only the empty bore is the train's).</summary>
    private static bool Exempt(Node n)
    {
        for (var c = n; c is not null; c = c.GetParent())
        {
            string s = c.Name;
            if (s.StartsWith("Track") || s.StartsWith("TrainCar") || s == "TrainSmoke" || s == "Wagons" || s.StartsWith("trainLoco")
                || s.Contains("Snowfall") || s.Contains("Sky") || s.Contains("Weather")) return true;
        }
        return n is GpuParticles3D or CpuParticles3D;
    }
}
