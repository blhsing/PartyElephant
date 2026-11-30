using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Characters;

/// <summary>
/// Review scene for the avatar component (not part of the game flow). Run it as the main scene:
/// <code>
/// tools\godot\run.ps1 -EngineArgs "res://src/Characters/AvatarTest.tscn" -NoServerBuild
///     -GameArgs "--win --mute --attach --avatar-test=expr --shot=C:\tmp\expr.png --shot-at=3,7,11 --quit-at=12"
/// </code>
/// <c>--avatar-test=expr</c>: pages of 2 avatars × 15 expressions (AvatarPortrait tiles, a new page every 4 s);
/// <c>gest</c>: all 32 clips side by side in 3D; <c>react</c>: 36 avatars (rows: cute, cool, evil) reacting to a new situation every 2.5 s.
/// <c>--avatar-ids=a,b,…</c> picks the avatars.
/// </summary>
public partial class AvatarTest : Node
{
    private string _mode = "expr";
    private readonly List<string> _ids = new();
    private Control? _page;
    private int _pageIndex = -1;
    private double _t;
    private readonly List<AvatarActor> _crowd = new();
    private int _situation = -1;
    private Label? _caption;

    public override void _Ready()
    {
        _mode = Args.Value("avatar-test") ?? "expr";
        foreach (var id in (Args.Value("avatar-ids") ?? "f-cute-01,m-cool-01,f-evil-09,m-cute-07,f-cool-05,m-evil-01").Split(','))
            if (id.Trim().Length > 0) _ids.Add(id.Trim());
        if (_mode == "gest") BuildGestures();
        else if (_mode == "react") BuildCrowd();
        else
        {
            var bg = new CanvasLayer { Layer = -5 };      // 2D only: a canvas layer would cover the 3D modes
            AddChild(bg);
            var rect = new ColorRect { Color = new Color("EAF4FF") };
            rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            bg.AddChild(rect);
        }
    }

    public override void _Process(double delta)
    {
        _t += delta;
        if (_mode == "expr")
        {
            int page = (int)(_t / 4.0) % Math.Max(1, (_ids.Count + 1) / 2);
            if (page != _pageIndex) { _pageIndex = page; BuildExpressionPage(page); }
        }
        else if (_mode == "react")
        {
            int s = (int)(_t / 2.5) % Enum.GetValues<Situation>().Length;
            if (s != _situation)
            {
                _situation = s;
                foreach (var a in _crowd) a.React((Situation)s);
                if (_caption is not null) _caption.Text = ((Situation)s) + "   (front: cute, middle: cool, back: evil)";
            }
        }
    }

    private static Label Text(string s, int size = 18) =>
        new() { Text = s, HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color("3A2348"), ThemeTypeVariation = "", LabelSettings = new LabelSettings { FontSize = size, FontColor = new Color("3A2348") } };

    private void BuildExpressionPage(int page)
    {
        _page?.QueueFree();
        _page = new Control();
        _page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var layer = new CanvasLayer { Layer = 1 };
        AddChild(layer);
        layer.AddChild(_page);
        _page.TreeExited += layer.QueueFree;
        const int tile = 200, cols = 8;
        var exprs = Enum.GetValues<Expression>();
        for (int k = 0; k < 2; k++)
        {
            int ai = page * 2 + k;
            if (ai >= _ids.Count) break;
            for (int i = 0; i < exprs.Length; i++)
            {
                var p = AvatarPortrait.Create(_ids[ai], tile);
                p.Position = new Vector2(40 + i % cols * (tile + 30), 20 + (k * 2 + i / cols) * (tile + 58));
                p.Size = new Vector2(tile, tile);
                p.Actor.IdleVariety = false;
                p.Actor.AutoBlink = false;
                p.Actor.ShowEmotes = false;
                p.Actor.SetExpression(exprs[i]);
                if (AvatarFaces.EmoteOf(AvatarFaces.LookOf(exprs[i]).Emote) is { } em) p.Actor.ShowEmote(em, 600);
                _page.AddChild(p);
                var l = Text($"{exprs[i]}  ({_ids[ai]})");
                l.Position = p.Position + new Vector2(-15, tile + 2);
                l.Size = new Vector2(tile + 30, 24);
                _page.AddChild(l);
            }
        }
    }

    private void BuildGestures()
    {
        var world = new Node3D();
        AddChild(world);
        var env = new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("EAF4FF") } };
        world.AddChild(env);
        var gestures = Enum.GetValues<Gesture>();
        const int cols = 8;
        int rows = (gestures.Length + cols - 1) / cols;
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = rows * 1.52f, Near = 0.1f, Far = 60, Current = true };
        cam.Position = new Vector3(2.2f, rows * 0.68f + 1.75f, 14);
        cam.RotationDegrees = new Vector3(-6, 9, 0);
        world.AddChild(cam);
        var all = AvatarFaces.Ids;
        for (int i = 0; i < gestures.Length; i++)
        {
            var g = gestures[i];
            var a = AvatarActor.Create(_ids.Count > 0 && i < _ids.Count ? _ids[i] : all[(i * 7 + 3) % all.Count]);
            a.Position = new Vector3((i % cols - (cols - 1) / 2f) * 1.25f, (rows - 1 - i / cols) * 1.36f + 0.2f, 0);
            a.IdleVariety = false;
            world.AddChild(a);
            a.PlayGesture(g, loop: true);
            a.SetExpression(g switch
            {
                Gesture.Cheer or Gesture.Win or Gesture.FistPump => Expression.Cheering,
                Gesture.VictoryDance or Gesture.Taunt or Gesture.Point => Expression.Laughing,
                Gesture.Clap or Gesture.Wave or Gesture.Bow => Expression.Happy,
                Gesture.Slump or Gesture.Lose or Gesture.HeadInHands => Expression.Disappointed,
                Gesture.EffortLean or Gesture.Hold => Expression.Effort,
                Gesture.Run or Gesture.Glide or Gesture.Jump or Gesture.Think => Expression.Focused,
                Gesture.Fidget => Expression.Nervous,
                Gesture.ShockJump or Gesture.Hit or Gesture.Fall => Expression.Surprised,
                Gesture.Sneak or Gesture.RubHands => Expression.Smug,
                Gesture.Pout => Expression.Pouty,
                Gesture.DizzyWobble => Expression.Dizzy,
                Gesture.Sleepy => Expression.Sleepy,
                Gesture.Love => Expression.LoveStruck,
                Gesture.Cry => Expression.Crying,
                _ => Expression.Neutral,
            });
            var l = new Label3D
            {
                Text = g.ToString(), FontSize = 40, PixelSize = 0.004f, Modulate = new Color("3A2348"), OutlineSize = 0,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Position = a.Position + new Vector3(0, -0.12f, 0.3f),
            };
            world.AddChild(l);
        }
    }

    private void BuildCrowd()
    {
        var world = new Node3D();
        AddChild(world);
        world.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("2E2656") } });
        var cam = new Camera3D { Fov = 30, Current = true, Position = new Vector3(0, 6.2f, 12.5f), RotationDegrees = new Vector3(-24, 0, 0) };
        world.AddChild(cam);
        // one row per style (front: cute, middle: cool, back: evil), 6 f + 6 m each, to compare the personalities
        var ids = new List<string>();
        foreach (var style in new[] { "cute", "cool", "evil" })
            for (int k = 0; k < 12; k++) ids.Add($"{(k % 2 == 0 ? "f" : "m")}-{style}-{k / 2 + 1:00}");
        for (int i = 0; i < 36; i++)
        {
            var a = AvatarActor.Create(ids[i]);
            a.Position = new Vector3((i % 12 - 5.5f) * 0.95f, 0, -(i / 12) * 1.6f);
            a.Scale = Vector3.One * 1.1f;
            world.AddChild(a);
            _crowd.Add(a);
        }
        var layer = new CanvasLayer { Layer = 2 };
        AddChild(layer);
        _caption = new Label { Position = new Vector2(40, 30), LabelSettings = new LabelSettings { FontSize = 44, FontColor = Colors.White } };
        layer.AddChild(_caption);
    }
}
