using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Debug;

/// <summary>
/// Debug renderer for Glide Academy: tunnel rings scrolling with distance, gliders, obstacle swarms, seen from
/// behind. Sim x (right) is drawn as Godot −x because the camera looks along +Z.
/// </summary>
[MinigameView("glide", Priority = ScreenRegistry.DebugPriority)]
public partial class DebugGlideView : MinigameViewBase
{
    private readonly List<MeshInstance3D> _rings = new();
    private TorusMesh _ringMesh = new() { InnerRadius = 0.95f, OuterRadius = 1f, Rings = 48, RingSegments = 6 };
    private readonly Dictionary<int, (Node3D node, StandardMaterial3D mat, Label3D tag)> _gliders = new();
    private readonly Dictionary<int, Node3D> _swarms = new();
    private Camera3D _cam = null!;
    private float _r = 6;
    private const float RingGap = 8;

    protected override void OnBegin()
    {
        Debug3D.Lights(this, new Color(0.45f, 0.65f, 0.9f));
        var ringMat = Debug3D.Mat(new Color(0.9f, 0.9f, 1f), unshaded: true, alpha: 0.5f);
        for (int i = 0; i < 12; i++)
        {
            var ring = new MeshInstance3D { Mesh = _ringMesh, MaterialOverride = ringMat, RotationDegrees = new Vector3(90, 0, 0) };
            AddChild(ring);
            _rings.Add(ring);
        }
        foreach (var p in Participants)
        {
            var n = new Node3D();
            var color = DebugUi.SlotColor(SlotOf(p.Id));
            var body = Debug3D.Box(new Vector3(0.8f, 0.12f, 0.5f), color);
            n.AddChild(body);
            var tag = Debug3D.Tag(p.Name, 0.35f);
            tag.Position = new Vector3(0, 0.4f, 0);
            n.AddChild(tag);
            AddChild(n);
            _gliders[p.Id] = (n, (StandardMaterial3D)body.MaterialOverride, tag);
        }
        _cam = new Camera3D { Fov = 65, Current = true };
        AddChild(_cam);
    }

    protected override void OnFrame(JsonElement frame)
    {
        var f = Frame<GlideFrame>(frame);
        if (f is null) return;
        _r = f.R;
        _cam.LookAtFromPosition(new Vector3(0, _r * 0.25f, -_r * 1.6f), new Vector3(0, 0, 10), Vector3.Up);
        float phase = f.Dz % RingGap;
        for (int i = 0; i < _rings.Count; i++)
        {
            _rings[i].Position = new Vector3(0, 0, i * RingGap - phase - RingGap);
            _rings[i].Scale = new Vector3(_r, _r, _r);
        }
        bool blink = ((int)(Log.Now * 10) & 1) == 0;
        foreach (var g in f.G)
        {
            if (!_gliders.TryGetValue(g.Id, out var e)) continue;
            e.node.Visible = g.S != 3 && !(g.S == 1 && blink);
            e.node.Position = new Vector3(-g.X, g.Y, g.Z);
            e.node.Rotation = new Vector3(-g.Pt, 0, g.Rl);
            e.mat.AlbedoColor = new Color(e.mat.AlbedoColor, g.S == 2 ? 0.4f : 1f);
            e.tag.Text = $"{NameOf(g.Id)} {new string('♥', System.Math.Max(0, g.L))}";
        }
        var seen = new HashSet<int>();
        foreach (var s in f.Sw)
        {
            seen.Add(s.Id);
            if (!_swarms.TryGetValue(s.Id, out var node)) { node = BuildSwarm(s); _swarms[s.Id] = node; AddChild(node); }
            node.Position = new Vector3(0, 0, s.Z);
        }
        foreach (var id in new List<int>(_swarms.Keys))
            if (!seen.Contains(id)) { _swarms[id].QueueFree(); _swarms.Remove(id); }
        foreach (var ev in Events.Take(f.Ev))
            switch (ev.K)
            {
                case "hit": AudioService.Sfx("obstacle_hit"); break;
                case "out": AudioService.Sfx("glider_out"); break;
                case "swarm": AudioService.Sfx("glider_whoosh", -8); break;
            }
    }

    private Node3D BuildSwarm(GlideSwarm s)
    {
        var n = new Node3D();
        if (s.K == 0)
        {
            var wall = Debug3D.Cylinder(_r, 0.2f, new Color(0.9f, 0.4f, 0.3f), 0.35f);
            wall.RotationDegrees = new Vector3(90, 0, 0);
            n.AddChild(wall);
            for (int i = 0; i + 2 < s.G.Length; i += 3)
            {
                var gap = new MeshInstance3D
                {
                    Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f, Rings = 32, RingSegments = 6 },
                    MaterialOverride = Debug3D.Mat(new Color(0.3f, 1f, 0.4f), unshaded: true),
                    RotationDegrees = new Vector3(90, 0, 0),
                    Position = new Vector3(-s.G[i], s.G[i + 1], -0.15f),
                    Scale = Vector3.One * s.G[i + 2],
                };
                n.AddChild(gap);
            }
        }
        for (int i = 0; i + 2 < s.B.Length; i += 3)
        {
            var ball = Debug3D.Sphere(s.B[i + 2], s.K == 2 && i == 0 ? new Color(0.6f, 0.2f, 0.8f) : new Color(0.95f, 0.5f, 0.2f));
            ball.Position = new Vector3(-s.B[i], s.B[i + 1], 0);
            n.AddChild(ball);
        }
        return n;
    }
}
