using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The loose props of the track (Core <see cref="RallyLooseProps"/>: the fallen log, field stones, single presents) drawn where the sim has them:
/// one <see cref="MultiMesh"/> per kind, every instance at its spot until the frames' <c>Lp</c> list moves it. Poses are interpolated between the
/// two frames around the render tick (position, yaw and the log's roll about its axis); a prop that leaves the list (put back on its spot by the
/// sim) snaps home and reports both places for a puff of snow (<see cref="TakeResets"/>). Cheap: only the props in motion are touched each frame.
/// </summary>
public sealed class RallyLooseLayer
{
    private readonly record struct Pose(float Dx, float Dz, float Dy, float Dyaw, float Roll)
    {
        public bool Home => Dx == 0f && Dz == 0f && Dy == 0f && Dyaw == 0f && Roll == 0f;
    }

    public Node3D Root { get; } = new() { Name = "LooseProps" };
    private readonly RallyLooseProp[] _items;
    private readonly MultiMesh?[] _mm = new MultiMesh?[3];
    private readonly int[] _slot;
    private readonly float[] _artH;
    private Pose[] _a, _b;
    private int _ta = -1, _tb = -1;
    private readonly HashSet<int> _active = new();
    private readonly List<int> _done = new();
    private readonly List<(Vector3 From, Vector3 To)> _resets = new();

    public static string Art(RallyLooseKind k) => k switch { RallyLooseKind.Log => "wk_trail_log", RallyLooseKind.Stones => "wk_trail_stones", _ => "prop_present" };

    public RallyLooseLayer(RallyLooseProps props)
    {
        _items = props.Items;
        _slot = new int[_items.Length];
        _artH = new float[_items.Length];
        _a = new Pose[_items.Length]; _b = new Pose[_items.Length];
        var counts = new int[3];
        for (int i = 0; i < _items.Length; i++) _slot[i] = counts[(int)_items[i].Kind]++;
        for (int k = 0; k < 3; k++)
        {
            if (counts[k] == 0) continue;
            var prop = RallyProps.Get(Art((RallyLooseKind)k));
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = prop.Near, InstanceCount = counts[k] };
            _mm[k] = mm;
            var bb = new Aabb();
            bool first = true;
            for (int i = 0; i < _items.Length; i++)
            {
                if ((int)_items[i].Kind != k) continue;
                var p = new Vector3(_items[i].X, _items[i].Y, _items[i].Z);
                if (first) { bb = new Aabb(p, Vector3.Zero); first = false; } else bb = bb.Expand(p);
            }
            var node = new MultiMeshInstance3D
            {
                Name = "Loose_" + Art((RallyLooseKind)k), Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                CustomAabb = bb.Grow(RallyLooseProps.Reach + 6f),
            };
            Root.AddChild(node);
        }
        for (int i = 0; i < _items.Length; i++)
        {
            var it = _items[i];
            _artH[i] = Math.Max(0.3f, RallyProps.Get(Art(it.Kind)).Height);
            var mm = _mm[(int)it.Kind]!;
            mm.SetInstanceTransform(_slot[i], Xform(i, default));
            // presents get a slight shade each (as the dressing gives its props); logs and stones their art's colours
            float v = it.Kind == RallyLooseKind.Present ? 0.9f + 0.1f * ((i * 37 % 11) / 10f) : 1f;
            mm.SetInstanceColor(_slot[i], new Color(v, v, v));
        }
    }

    /// <summary>The art transform of prop <paramref name="i"/> at a pose (offsets from its spot): the art's origin sits <see cref="RallyLooseProp.AxisOffset"/>
    /// behind the collider centre along its axis; a log rolls about its trunk's axis (0.3 m up in the art).</summary>
    private Transform3D Xform(int i, in Pose q)
    {
        var it = _items[i];
        float yaw = it.Yaw + q.Dyaw;
        float sc = it.Kind == RallyLooseKind.Present ? it.Scale / _artH[i] : it.Scale;
        var basis = new Basis(Vector3.Up, yaw);
        var axis = basis.X;
        var centre = new Vector3(it.X + q.Dx, it.Y + q.Dy, it.Z + q.Dz);
        var origin = centre - axis * it.AxisOffset;
        if (it.Kind == RallyLooseKind.Log && q.Roll != 0f)
        {
            float lift = 0.3f * sc;
            var rolled = basis * new Basis(Vector3.Right, q.Roll);
            var pivot = origin + Vector3.Up * lift;
            return new Transform3D(rolled.Scaled(new Vector3(sc, sc, sc)), pivot - rolled * (Vector3.Up * lift));
        }
        return new Transform3D(basis.Scaled(new Vector3(sc, sc, sc)), origin);
    }

    /// <summary>A new frame: its tick and the moved props (<c>RallyFrame.Lp</c>, six integers each; null = all on their spots).</summary>
    public void Frame(int tick, int[]? lp)
    {
        if (tick == _tb) return;
        (_a, _b) = (_b, _a);
        _ta = _tb < 0 ? tick : _tb; _tb = tick;
        foreach (int i in _active) _b[i] = default;
        if (lp is not null)
            for (int n = 0; n + 5 < lp.Length; n += 6)
            {
                int i = lp[n];
                if ((uint)i >= (uint)_items.Length) continue;
                _b[i] = new Pose(lp[n + 1] / 100f, lp[n + 2] / 100f, lp[n + 3] / 100f, lp[n + 4] / 1000f, lp[n + 5] / 100f);
                _active.Add(i);
            }
        foreach (int i in _active)
            if (!_a[i].Home && _b[i].Home && _a[i].Dx * _a[i].Dx + _a[i].Dz * _a[i].Dz > 0.25f)
            {
                var it = _items[i];
                _resets.Add((new Vector3(it.X + _a[i].Dx, it.Y + _a[i].Dy, it.Z + _a[i].Dz), new Vector3(it.X, it.Y, it.Z)));
            }
    }

    /// <summary>Poses the moving props at the render tick (interpolated between the last two frames; a put-back snaps home).</summary>
    public void Draw(double renderTick)
    {
        if (_active.Count == 0) return;
        float t = _tb > _ta ? Mathf.Clamp((float)((renderTick - _ta) / (_tb - _ta)), 0f, 1.15f) : 1f;
        _done.Clear();
        foreach (int i in _active)
        {
            Pose a = _a[i], b = _b[i];
            Pose q;
            if (b.Home) q = b;
            else
            {
                float dx = b.Dx - a.Dx, dz = b.Dz - a.Dz;
                if (dx * dx + dz * dz > 9f) a = b;            // a jump (a reset and a new push in one frame): no sliding across
                q = new Pose(a.Dx + (b.Dx - a.Dx) * t, a.Dz + (b.Dz - a.Dz) * t, a.Dy + (b.Dy - a.Dy) * t,
                    a.Dyaw + Mathf.Wrap(b.Dyaw - a.Dyaw, -Mathf.Pi, Mathf.Pi) * t, a.Roll + Mathf.Wrap(b.Roll - a.Roll, -Mathf.Pi, Mathf.Pi) * t);
            }
            _mm[(int)_items[i].Kind]!.SetInstanceTransform(_slot[i], Xform(i, q));
            if (a.Home && b.Home) _done.Add(i);
        }
        foreach (int i in _done) _active.Remove(i);
    }

    /// <summary>Props the sim put back since the last call: where each lay and its spot (for a puff of snow at both).</summary>
    public List<(Vector3 From, Vector3 To)> TakeResets()
    {
        var r = new List<(Vector3, Vector3)>(_resets);
        _resets.Clear();
        return r;
    }

    /// <summary>Where prop <paramref name="i"/> is drawn now (its collider centre), for cameras and shots.</summary>
    public Vector3 Centre(int i)
    {
        var it = _items[i]; var q = _b[i];
        return new Vector3(it.X + q.Dx, it.Y + q.Dy, it.Z + q.Dz);
    }

    public int Count => _items.Length;
}
