using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Review scene for the Jingle Pop HUD (not part of the game flow): fake data for <c>--pop-players=N</c> (default 12) on a snowy backdrop. Run:
/// <code>tools\godot\run.ps1 -EngineArgs "res://src/Minigames/Pop/PopHudReview.tscn" -GameArgs "--win --mute --lang=en --shot=C:\tmp\hud.png --shot-at=2 --quit-at=3 --pop-players=36"</code>
/// <c>--pop-split</c> shows the compact HUD and a cell HUD instead.
/// </summary>
public partial class PopHudReview : Control
{
    private PopHud _hud = null!;
    private double _t;
    private int _n = 12;

    public override void _Ready()
    {
        _n = Math.Clamp(Args.Int("pop-players") ?? 12, 1, 36);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var bg = new ColorRect { Color = new Color("B9CCE3") };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var tex = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Linear, FillFrom = new Vector2(0, 0), FillTo = new Vector2(0, 1), Gradient = new Gradient { Colors = [new Color("6E83B5"), new Color("D9E7F5")] } };
        var tr = new TextureRect { Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale };
        tr.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(tr);
        _hud = new PopHud { Players = _n, TimeLimit = 210, Started = true, ArenaRadius = _n > 20 ? 88 : _n > 8 ? 62 : 34, CamLabel = I18n.T("mgScenes.pop.cam.duel"), Compact = Args.Has("pop-split") };
        string[] names = ["Ada", "Ben", "Cleo", "Dobby", "Elsa", "Fritz", "Gus", "Hana", "Ivy", "Jinx", "Kiki", "Lumi", "Momo", "Nico", "Otto", "Pip", "Quinn", "Rosa", "Sven", "Tilly", "Uno", "Vera", "Wren", "Xavi", "Yuki", "Zed", "小明", "阿寶", "雪球", "叮噹", "Bartholomew", "Mia", "Leo", "Nova", "Ray", "Sky"];
        var rng = new Random(7);
        int out_ = 0;
        float R = _hud.ArenaRadius;
        for (int i = 0; i < _n; i++)
        {
            var row = new PopRow { Id = i, Seat = (i * 5) % 36, Name = names[i % names.Length], Balloons = 1 + rng.Next(4), Pops = rng.Next(6) };
            if (i >= _n - Math.Max(2, _n / 6)) { row.Balloons = 0; row.State = 7; row.Pops += 1; }
            else if (i >= _n - Math.Max(3, _n / 3)) { row.Balloons = 0; row.State = 5; row.OutOrder = ++out_; }
            float a = i * 2.4f, rr = R * (0.15f + 0.8f * (float)rng.NextDouble());
            row.Map = new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
            _hud.Rows.Add(row);
        }
        _hud.Alive = _hud.Rows.FindAll(r => r.Balloons > 0).Count;
        _hud.Left = 118; _hud.Zr = R * 0.62f; _hud.Zn = R * 0.4f; _hud.Zt = 5; _hud.Sk = 3.4f;
        _hud.Map.Radius = R;
        _hud.Map.Rings.AddRange([34, 62, 88]);
        _hud.Map.Shapes.Add(PopMapShape.Ring(0, 0, 12, 30, 0, 1));
        _hud.Map.Shapes.Add(PopMapShape.Rect(0, -41, 12, 9, 0, 4.5f));
        _hud.Map.Shapes.Add(PopMapShape.Disc(0, -41, 5.8f, 9));
        _hud.Map.Shapes.Add(PopMapShape.Rect(36, -22, 6, 6, 0, 4.5f, 2));
        _hud.Map.Shapes.Add(PopMapShape.Disc(0, 0, 9, 0.4f, 2));
        _hud.Map.Icons.AddRange([new PopMapIcon(new Vector2(0, -41), PopMapIconKind.House), new PopMapIcon(new Vector2(58, 0), PopMapIconKind.Tunnel), new PopMapIcon(new Vector2(-58, 0), PopMapIconKind.Tunnel),
            new PopMapIcon(new Vector2(86, 10), PopMapIconKind.Workshop), new PopMapIcon(new Vector2(41, -22), PopMapIconKind.Cannon, -1.57f), new PopMapIcon(new Vector2(-9, -47.5f), PopMapIconKind.Cannon, 0), new PopMapIcon(Vector2.Zero, PopMapIconKind.Tree)]);
        if (R > 40) { _hud.Map.TrackR = 58; _hud.Map.TrackW = 5; }
        var boxes = new Vector2[10]; for (int i = 0; i < 10; i++) boxes[i] = new Vector2(Mathf.Cos(i * 0.63f) * R * 0.6f, Mathf.Sin(i * 0.63f) * R * 0.6f);
        _hud.Map.Boxes = boxes; _hud.Map.BoxUp = new bool[10]; for (int i = 0; i < 10; i++) _hud.Map.BoxUp[i] = i % 3 != 0;
        _hud.CamPos = new Vector2(R * 0.3f, R * 0.4f); _hud.CamHeading = 3.9f; _hud.CamValid = true;
        _hud.Hot.Add(1); _hud.Hot.Add(2);
        _hud.Call(I18n.T("mgScenes.pop.itemUse", ("a", "Ada"), ("item", I18n.T("mgScenes.pop.item." + PartyElephant.Core.Minigames.PopItems.Fruitcake))), Mg.Cream, 3, new Ui.Icons3D.Ref("pop", "fruitcake"));
        _hud.Call(I18n.T("mgScenes.pop.lastBalloon", ("a", "Cleo")), Mg.Red, 7, Ui.Icons3D.Ref.Event("pop"));
        _hud.Call(I18n.T("mgScenes.pop.outBy", ("a", "Dobby"), ("b", "Elsa")), Mg.Red, 9, Ui.Icons3D.Ref.Event("pop"));
        AddChild(_hud);
        if (Args.Has("pop-split"))
        {
            var cell = new PopCellHud { Balloons = 3, Pops = 2, Alive = _hud.Alive, Left = 118, Seat = 4, Sk = 2, Size = new Vector2(900, 500), Position = new Vector2(500, 300) };
            cell.ZoneWarn = 2.4f;
            AddChild(cell);
            cell.SetAnchorsPreset(LayoutPreset.TopLeft); cell.Position = new Vector2(500, 300); cell.Size = new Vector2(900, 500);
        }
    }

    public override void _Process(double delta)
    {
        _t += delta;
        foreach (var t in _hud.Ticker) t.Age = Math.Min(t.Age, 1.0);
    }
}
