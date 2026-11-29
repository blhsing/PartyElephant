using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Debug;

/// <summary>Debug renderer for Trapdoor Twirl: ring floor, danger sectors (extrapolated), players, countdown.</summary>
[MinigameView("trapdoor", Priority = ScreenRegistry.DebugPriority)]
public partial class DebugTrapdoorView : MinigameViewBase
{
    private MeshInstance3D _floor = null!, _pillar = null!, _danger = null!;
    private ImmediateMesh _mesh = new();
    private StandardMaterial3D _dangerMat = null!;
    private Label3D _count = null!;
    private readonly Dictionary<int, Node3D> _players = new();
    private TrapdoorFrame? _last;
    private double _lastAt;

    protected override void OnBegin()
    {
        Debug3D.Lights(this, new Color(0.14f, 0.1f, 0.2f));
        _floor = Debug3D.Cylinder(1, 0.3f, new Color(0.7f, 0.62f, 0.5f));
        _floor.Position = new Vector3(0, -0.15f, 0);
        AddChild(_floor);
        _pillar = Debug3D.Cylinder(1, 3, new Color(0.45f, 0.35f, 0.55f));
        _pillar.Position = new Vector3(0, 1.5f, 0);
        AddChild(_pillar);
        _dangerMat = Debug3D.Mat(new Color(1, 0.3f, 0.2f), unshaded: true, alpha: 0.55f);
        _danger = new MeshInstance3D { Mesh = _mesh, MaterialOverride = _dangerMat };
        AddChild(_danger);
        _count = Debug3D.Tag("", 2.2f);
        _count.Position = new Vector3(0, 4.5f, 0);
        AddChild(_count);
        foreach (var p in Participants)
        {
            var n = new Node3D();
            var body = Debug3D.Box(new Vector3(0.6f, 1.1f, 0.6f), DebugUi.SlotColor(SlotOf(p.Id)));
            body.Position = new Vector3(0, 0.55f, 0);
            n.AddChild(body);
            var nose = Debug3D.Box(new Vector3(0.2f, 0.2f, 0.3f), Colors.White);
            nose.Position = new Vector3(0, 0.8f, 0.4f);
            n.AddChild(nose);
            var tag = Debug3D.Tag(p.Name);
            tag.Position = new Vector3(0, 1.6f, 0);
            n.AddChild(tag);
            AddChild(n);
            _players[p.Id] = n;
        }
        var cam = new Camera3D { Fov = 50, Current = true };
        AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, 19, 15), new Vector3(0, 0, 1), Vector3.Up);
    }

    protected override void OnFrame(JsonElement frame)
    {
        var f = Frame<TrapdoorFrame>(frame);
        if (f is null) return;
        _last = f;
        _lastAt = Log.Now;
        _floor.Scale = new Vector3(f.Ro, 1, f.Ro);
        _pillar.Scale = new Vector3(f.Ri, 1, f.Ri);
        _count.Text = f.Ph == "count" ? Math.Ceiling(f.Cd).ToString() : $"{DebugUi.T("wave", "第")} {f.W}/{f.Wn}";
        foreach (var p in f.Pl)
        {
            if (!_players.TryGetValue(p.Id, out var n)) continue;
            n.Visible = p.S != 3;
            n.Position = new Vector3(p.X, p.Y, p.Z);
            // r = atan2(vz, vx): rotate the +Z nose onto that heading
            n.Rotation = new Vector3(0, Mathf.Pi / 2 - p.R, 0);
        }
        foreach (var ev in Events.Take(f.Ev))
            switch (ev.K)
            {
                case "count": AudioService.Sfx("danger_tick"); break;
                case "freeze": AudioService.Sfx("danger_freeze"); break;
                case "fell": AudioService.Sfx("elimination_fall"); break;
            }
    }

    public override void _Process(double delta)
    {
        if (_last is not { } f) return;
        float a = f.A + f.Av * (float)(Log.Now - _lastAt);
        _dangerMat.AlbedoColor = f.Ph switch
        {
            "count" => new Color(1, 0.15f, 0.1f, 0.7f),
            "drop" => new Color(0.05f, 0.02f, 0.02f, 0.9f),
            "rest" => new Color(0.3f, 0.8f, 0.4f, 0.25f),
            _ => new Color(1, 0.6f, 0.2f, 0.45f),
        };
        _mesh.ClearSurfaces();
        if (f.K <= 0 || f.Sw <= 0) return;
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        const int steps = 24;
        for (int k = 0; k < f.K; k++)
        {
            float c = a + k * Mathf.Tau / f.K;
            for (int i = 0; i < steps; i++)
            {
                float a0 = c - f.Sw / 2 + f.Sw * i / steps, a1 = c - f.Sw / 2 + f.Sw * (i + 1) / steps;
                Vector3 P(float ang, float rad) => new(Mathf.Cos(ang) * rad, 0.03f, Mathf.Sin(ang) * rad);
                var i0 = P(a0, f.Ri); var o0 = P(a0, f.Ro); var i1 = P(a1, f.Ri); var o1 = P(a1, f.Ro);
                _mesh.SurfaceAddVertex(i0); _mesh.SurfaceAddVertex(o0); _mesh.SurfaceAddVertex(o1);
                _mesh.SurfaceAddVertex(i0); _mesh.SurfaceAddVertex(o1); _mesh.SurfaceAddVertex(i1);
            }
        }
        _mesh.SurfaceEnd();
        _dangerMat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
    }
}
