using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Review scene of the Jingle Pop arena (not part of the game flow): the whole scene with a synthetic frame (clock, plates breaking, boxes popping,
/// the cocoa closing, the Shake). Run:
/// <code>tools\godot\run.ps1 -EngineArgs "res://src/Minigames/Pop/PopArenaReview.tscn" -GameArgs "--win --mute --pop-players=36 --pop-cam=2 --shot=C:\tmp\a.png --shot-at=3 --quit-at=5"</code>
/// <c>--pop-cam=0..11</c> picks a camera preset (default: a flight through them), <c>--pop-zone=R</c> pins the open radius, <c>--pop-shake</c> shakes, <c>--pop-clock=S</c> offsets the element clock.
/// </summary>
public partial class PopArenaReview : Node3D
{
    private PopArenaScene _scene = null!;
    private Camera3D _cam = null!;
    private double _t;
    private int _camFixed = -1;
    private float _zonePin;
    private bool _shake;
    private double _clockOffset;
    private readonly List<(Vector3 Pos, Vector3 Look)> _presets = new();
    private double _perf; private int _frames;

    public override void _Ready()
    {
        int players = Math.Clamp(Args.Int("pop-players") ?? 12, 1, 36);
        _camFixed = Args.Int("pop-cam") ?? -1;
        _zonePin = (float)(Args.Seconds("pop-zone") ?? 0);
        _shake = Args.Has("pop-shake");
        _clockOffset = Args.Seconds("pop-clock") ?? 0;
        var model = PopArenas.Model(PopArenas.Get(null), players);
        double t0 = Time.GetTicksMsec();
        _scene = new PopArenaScene(model, players);
        AddChild(_scene.Root);
        Log.Info("pop", $"review: build {(Time.GetTicksMsec() - t0):0} ms, draws {_scene.DrawStats}");
        _cam = new Camera3D { Fov = 62, Near = 0.2f, Far = 600 };
        AddChild(_cam);
        _cam.Current = true;
        _scene.ApplyTo(_cam);
        float R = model.Radius;
        _presets.Add((new Vector3(0, 62, 96), new Vector3(0, 2, 0)));
        _presets.Add((new Vector3(0, 14, 34), new Vector3(0, 3, 0)));
        _presets.Add((new Vector3(0, 15, -20), new Vector3(0, 6, -46)));
        _presets.Add((new Vector3(62, 16, 10), new Vector3(34, 4, -24)));
        _presets.Add((new Vector3(R * 0.78f, 6, R * 0.35f), new Vector3(-10, 3, -10)));
        _presets.Add((new Vector3(48, 14, 24), new Vector3(72, 2, -2)));
        _presets.Add((new Vector3(-46, 12, 0), new Vector3(-78, 4, 0)));
        _presets.Add((new Vector3(0, 14, 24), new Vector3(0, 1, 48)));
        _presets.Add((new Vector3(40, 10, -14), new Vector3(58, 2, 2)));
        _presets.Add((new Vector3(-6, 2.2f, 26), new Vector3(0, 1.4f, -20)));
        _presets.Add((new Vector3(0, 60, 150), new Vector3(0, 12, 0)));
        _presets.Add((new Vector3(0, 7, R * 0.6f), new Vector3(0, 6, R)));
    }

    public override void _Process(double delta)
    {
        _t += delta;
        double ck = _t + _clockOffset;
        int n = _scene.Model.Boxes.Length;
        var bx = new byte[n];
        for (int i = 0; i < n; i++) bx[i] = (byte)(((int)(ck * 0.5) + i) % 7 == 0 ? 0 : 1);
        var plates = _scene.Model.Elements.Where(e => e.Code == PopEl.Ice).Select(e => e.Index).ToArray();
        int broken = (int)(ck / 3.0) % (plates.Length + 1);
        var br = plates.Take(broken).ToArray();
        float zr = _zonePin > 0 ? _zonePin : (float)Math.Max(10, _scene.Radius - (ck % 40) * (_scene.Radius - 14) / 40);
        float zn = zr > 20 ? zr - 8 : 0;
        var gs = _scene.Model.Gates.Length > 0 && ((int)(ck / 4)) % 2 == 0 ? new[] { 0 } : [];
        var sg = ck > 6 ? new[] { 0 } : [];
        sg = _scene.Model.Solids.Select((s, i) => (s, i)).Where(p => p.s.Breakable).Select(p => p.i).Take(ck > 6 ? 1 : 0).ToArray();
        float sk = _shake ? 3f : 0f;
        var f = new PopFrame(0, (float)_t, "snow-globe", 100, zr, zn, _zonePin > 0 ? 5f : (float)(ck % 8), sk, 8, (float)ck, [], bx, [], br, sg, gs, []);
        if (_t > 0.5 && (int)(ck * 2) % 6 == 0 && !_crackedThisSecond) { foreach (int p in plates.Skip(broken).Take(2)) _scene.OnEvent(new FrameEvent(0, "plateCrack", -1, p), _scene.ElementPos(p)); _crackedThisSecond = true; }
        if ((int)(ck * 2) % 6 != 0) _crackedThisSecond = false;
        _scene.Update(f, _t, delta);
        int idx = _camFixed >= 0 ? Math.Min(_camFixed, _presets.Count - 1) : (int)(_t / 4.0) % _presets.Count;
        var (pos, look) = _presets[idx];
        if (_camFixed < 0) { float k = (float)((_t % 4.0) / 4.0); pos += new Vector3(MathF.Sin(k * 3f) * 4f, 0, 0); }
        _cam.Position = pos;
        _cam.LookAt(look, Vector3.Up);
        _frames++; _perf += delta;
        if (_perf > 2) { Log.Info("pop", $"review fps {_frames / _perf:0.0}"); _frames = 0; _perf = 0; }
    }

    private bool _crackedThisSecond;
}
