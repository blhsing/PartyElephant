using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Debug;

/// <summary>Debug renderer for Bumper Bash: shrinking disc, coloured balls, names.</summary>
[MinigameView("bumper", Priority = ScreenRegistry.DebugPriority)]
public partial class DebugBumperView : MinigameViewBase
{
    private MeshInstance3D _platform = null!;
    private readonly Dictionary<int, (Node3D node, MeshInstance3D ball, StandardMaterial3D mat)> _balls = new();
    private float _r0 = -1;

    protected override void OnBegin()
    {
        Debug3D.Lights(this, new Color(0.1f, 0.16f, 0.24f));
        _platform = Debug3D.Cylinder(1, 0.4f, new Color(0.55f, 0.6f, 0.7f));
        _platform.Position = new Vector3(0, -0.2f, 0);
        AddChild(_platform);
        foreach (var p in Participants)
        {
            var n = new Node3D();
            var color = DebugUi.SlotColor(SlotOf(p.Id));
            var ball = Debug3D.Sphere(0.6f, color);
            n.AddChild(ball);
            var tag = Debug3D.Tag(p.Name);
            tag.Position = new Vector3(0, 1.3f, 0);
            n.AddChild(tag);
            AddChild(n);
            _balls[p.Id] = (n, ball, (StandardMaterial3D)ball.MaterialOverride);
        }
        var cam = new Camera3D { Fov = 50, Current = true };
        AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, 17, 15), Vector3.Zero, Vector3.Up);
    }

    protected override void OnFrame(JsonElement frame)
    {
        var f = Frame<BumperFrame>(frame);
        if (f is null) return;
        if (_r0 < 0) _r0 = f.R;
        _platform.Scale = new Vector3(f.R, 1, f.R);
        foreach (var b in f.B)
        {
            if (!_balls.TryGetValue(b.Id, out var e)) continue;
            e.node.Visible = b.S != 3;
            e.node.Position = new Vector3(b.X, b.Y + 0.6f, b.Z);
            e.ball.Scale = b.S == 1 ? new Vector3(1.15f, 1.15f, 1.15f) : Vector3.One;
            e.mat.EmissionEnabled = b.S == 1;
            e.mat.Emission = e.mat.AlbedoColor;
        }
        foreach (var ev in Events.Take(f.Ev))
            switch (ev.K)
            {
                case "hit": AudioService.Sfx("bump"); break;
                case "dash": AudioService.Sfx("dash_whoosh"); break;
                case "fell": AudioService.Sfx("elimination_fall"); break;
            }
    }
}
