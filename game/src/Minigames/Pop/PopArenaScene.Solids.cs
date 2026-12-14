using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>How a scattered model becomes a line-of-sight solid (see <see cref="PopArenaScene.AddInstanceSolids"/>).</summary>
public enum SolidShape { None, Box, Cone, Pole, Blob }

/// <summary>
/// Camera solids of the dressing and terrain: every static mesh taller than about 1 m (trees, rocks, presents, snowmen, powder drifts, ice shelves,
/// the bridge deck) is an <see cref="OccluderVolume"/>, so <see cref="LineClear"/>, <see cref="PushOut"/>, <see cref="CameraSafeY"/> and
/// <see cref="ConeClear"/> keep cameras out of them and never film from behind them. Queries pre-filter the volumes near the segment.
/// </summary>
public sealed partial class PopArenaScene
{
    /// <summary>Static scatter instances (local model bounds <paramref name="local"/>, placed by <paramref name="xf"/>) taller than <paramref name="minH"/> become solids.</summary>
    private void AddInstanceSolids(IReadOnlyList<Transform3D> xf, Aabb local, SolidShape shape, float minH = 1f)
    {
        if (shape == SolidShape.None) return;
        foreach (var t in xf)
        {
            var wb = t * local;
            float h = wb.Size.Y;
            if (h < minH) continue;
            var bx = t.Basis.Column0; var bz = t.Basis.Column2;
            float yaw = MathF.Atan2(-bx.Z, bx.X);
            float hx = local.Size.X * 0.5f * new Vector2(bx.X, bx.Z).Length(), hz = local.Size.Z * 0.5f * new Vector2(bz.X, bz.Z).Length();
            var c = t * local.GetCenter();
            float y0 = wb.Position.Y, y1 = wb.End.Y;
            switch (shape)
            {
                case SolidShape.Box: _occ.Add(OccluderVolume.Box(c.X, c.Z, yaw, hx * 0.9f, hz * 0.9f, y0, y1 - 0.05f * h)); break;
                case SolidShape.Blob: _occ.Add(OccluderVolume.Box(c.X, c.Z, yaw, hx * 0.72f, hz * 0.72f, y0, y0 + 0.8f * h)); break;
                case SolidShape.Pole: _occ.Add(OccluderVolume.Cylinder(c.X, c.Z, MathF.Max(0.2f, MathF.Min(hx, hz) * 0.35f), y0, y1)); break;
                case SolidShape.Cone: AddConeSolids(c.X, c.Z, MathF.Min(hx, hz), y0, y1); break;
            }
        }
    }

    /// <summary>A tapering tree (fir, the Christmas tree) as three stacked cylinders.</summary>
    private void AddConeSolids(float x, float z, float r, float y0, float y1)
    {
        float h = y1 - y0;
        _occ.Add(OccluderVolume.Cylinder(x, z, r * 0.66f, y0, y0 + h * 0.36f));
        _occ.Add(OccluderVolume.Cylinder(x, z, r * 0.44f, y0 + h * 0.36f, y0 + h * 0.66f));
        _occ.Add(OccluderVolume.Cylinder(x, z, r * 0.22f, y0 + h * 0.66f, y0 + h * 0.94f));
    }

    /// <summary>Solids of the landforms that are not in the heightfield: the ice shelves (top and the sloping glacier sides) and the log bridge deck.</summary>
    private void BuildFloorSolids()
    {
        foreach (var f in Model.Floors)
        {
            if (f.Shape != "rect") continue;
            if (f.Support == "ice" && f.Y > 1f)
                _occ.Add(OccluderVolume.Box(f.X, f.Z, -f.Heading, f.Hx + 1.3f, f.Hz + 1.3f, -0.5f, f.Y - 0.1f));
            else if (f.Support == "bridge")
                _occ.Add(OccluderVolume.Box(f.X, f.Z, -f.Heading, f.Hx, f.Hz, f.Y - 1.0f, f.Y - 0.1f));
        }
    }

    // ---- queries (the volumes near the query only) ----

    private readonly List<OccluderVolume> _nearOcc = new();

    /// <summary>The volumes whose bounds come within <paramref name="grow"/> of the box spanned by a and b.</summary>
    private List<OccluderVolume> NearVolumes(Vector3 a, Vector3 b, float grow)
    {
        _nearOcc.Clear();
        float x0 = MathF.Min(a.X, b.X) - grow, x1 = MathF.Max(a.X, b.X) + grow, z0 = MathF.Min(a.Z, b.Z) - grow, z1 = MathF.Max(a.Z, b.Z) + grow;
        foreach (var v in _occ)
        {
            float r = v.Round ? v.Hx : MathF.Sqrt(v.Hx * v.Hx + v.Hz * v.Hz);
            if (v.X + r < x0 || v.X - r > x1 || v.Z + r < z0 || v.Z - r > z1) continue;
            _nearOcc.Add(v);
        }
        return _nearOcc;
    }

    /// <summary>
    /// The near cone of a camera: true when no solid, and not the terrain, comes within <paramref name="radius"/> of the line from <paramref name="cam"/>
    /// toward <paramref name="target"/> (the width tapers to 0.25 m; the last 2 m around the target are not tested, so a subject beside a wall still counts).
    /// Use it to accept camera spots and cuts: a camera that passes sees its subject without a tree, drift, shelf or wall filling the frame.
    /// </summary>
    public bool ConeClear(Vector3 cam, Vector3 target, float radius, bool withTree = true)
    {
        float len = cam.DistanceTo(target);
        float end = len - 2f;
        if (end <= 0.2f) return true;
        var dir = (target - cam) / len;
        var vols = NearVolumes(cam, cam + dir * end, radius + 0.5f);
        if (!withTree && _treeOcc0 >= 0) vols = vols.Where(v => !IsTreeVolume(v)).ToList();
        const int Parts = 4;
        for (int i = 0; i < Parts; i++)
        {
            float s0 = end * i / Parts, s1 = end * (i + 1) / Parts;
            float pad = Mathf.Lerp(radius, 0.25f, s0 / end);
            var a = ToN(cam + dir * s0); var b = ToN(cam + dir * s1);
            foreach (var v in vols) if (v.SegmentHits(a, b, pad)) return false;
        }
        int n = Math.Max(2, (int)end);
        for (int i = 0; i <= n; i++)
        {
            var p = cam + dir * (end * i / n);
            if (p.Y < HeightAt(p.X, p.Z) + 0.3f) return false;
        }
        return true;
    }

    /// <summary>After the dressing and elements are in: drop camera spots that now sit in a solid or see the centre ring through one (re-planned when too few are left).</summary>
    private void RecheckCameraSpots()
    {
        float ringR = MathF.Min(14f, Radius * 0.25f);
        var ring = Enumerable.Range(0, 6).Select(k => { float a = MathF.Tau * k / 6f; float x = MathF.Sin(a) * ringR, z = -MathF.Cos(a) * ringR; return new Vector3(x, HeightAt(x, z) + 1f, z); }).ToArray();
        var keep = new List<Vector3>();
        foreach (var s in _spots)
        {
            var p = s;
            if (CameraClearance.InsideAny(ToN(p), NearVolumes(p, p, 2f), 1.2f)) p = PushOut(p, Vector3.Zero, 1.2f);
            int clear = ring.Count(q => LineClear(p, q) && ConeClear(p, q, 1.2f));
            if (clear >= 3) keep.Add(p);
        }
        int before = _spots.Count;
        if (keep.Count >= 6) { _spots.Clear(); _spots.AddRange(keep); }
        Log.Info("pop", $"  camera spots after dressing: {keep.Count} of {before} keep a clear near cone to the centre ring; solids {_occ.Count}");
    }
}
