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
/// <c>--pop-cam=0..11</c> picks a camera preset (default: a flight through them), <c>--pop-zone=R</c> pins the open radius, <c>--pop-shake</c> shakes, <c>--pop-clock=S</c> offsets the element clock,
/// <c>--pop-train-cam=car,out,up,ahead</c> rides beside a train car (out > 0: outside the ring) looking at it. <c>--pop-proj=ty@x,y,z;...</c> places items in play
/// (PopProjectileLayer types, e.g. 4 = eggnog slick; <c>ty@x,y,z@bx,by,bz,ba,br</c> adds its loose body's pose) to judge them in the arena's light; <c>--pop-look=px,py,pz,lx,ly,lz[;...]</c> is a free camera (several: 2 s each,
/// with <c>--pop-look-shots=C:\dir\name</c> a screenshot <c>name_&lt;i&gt;.png</c> of each; <c>--pop-see</c> opens the tree's see-through window toward the look point on every second camera).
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
    private PopProjectileLayer? _proj;
    private PopProj[] _projList = [];
    private double _lookT = -1;
    private bool _seeOn;
    private int _lookShot;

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
        if (Args.Has("pop-probe")) Probe(_scene.Root);
        if (Args.Has("pop-train-check"))
        {
            // nothing may reach into the train's swept envelope (PopTrainClearance.cs): list the offenders, exit 3 when there are any
            var hits = _scene.TrainClearanceHits();
            // the sim keeps its solids out of an envelope of its own (PopScenery.TrainEnvelopeHalf, Top; tested in Core): the art's must fit in it
            if (_scene.TrainRadius > 0f && (_scene.TrainEnvelopeHalfWidth > PopScenery.TrainEnvelopeHalf || _scene.TrainEnvelopeTop > PopScenery.TrainEnvelopeTop))
                hits.Add($"the train's envelope (+- {_scene.TrainEnvelopeHalfWidth:0.00} m, top {_scene.TrainEnvelopeTop:0.0} m) is larger than the sim's "
                    + $"(+- {PopScenery.TrainEnvelopeHalf:0.00} m, top {PopScenery.TrainEnvelopeTop:0.0} m): raise PopScenery.TrainEnvelopeHalf / Top");
            Log.Info("pop", $"train clearance ({players} players): envelope r {_scene.TrainRadius:0.0} +- {_scene.TrainEnvelopeHalfWidth:0.00} m, "
                + $"y {PopArenaScene.TrainEnvelopeFloor:0.0}..{_scene.TrainEnvelopeTop:0.0} m: {hits.Count} hits");
            foreach (var h in hits) Log.Error("pop", "train clearance: " + h);
            // no camera or presets were set up: the frames before the quit takes effect must not run the review
            SetProcess(false);
            // deferred, after anything the boot queued (App quits a second running game with 3, deferred): the check's result is the exit code
            int code = hits.Count > 0 ? 3 : 0;
            Callable.From(() => GetTree().Quit(code)).CallDeferred();
            return;
        }
        _cam = new Camera3D { Fov = 62, Near = 0.2f, Far = 600 };
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        AddChild(_cam);
        _cam.Current = true;
        _scene.ApplyTo(_cam);
        if (Args.Has("pop-nolights")) foreach (var n in _scene.Root.GetChildren().OfType<OmniLight3D>()) n.Visible = false;
        if (Args.Value("pop-hide") is { } hide) foreach (var nm in hide.Split(',')) foreach (var n in _scene.Root.FindChildren(nm, "", true, false)) if (n is Node3D n3) n3.Visible = false;
        if (Args.Has("pop-noshadow")) _scene.Sun.ShadowEnabled = false;
        if (Args.Value("pop-proj") is { } pj)
        {
            var list = new List<PopProj>();
            foreach (var item in pj.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = item.Split('@');
                var v = parts[1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                var w = new PopProj(int.Parse(parts[0]), list.Count, v[0], v[1], v[2], 0.3f, 0, 0);
                // ty@x,y,z@bx,by,bz,ba,br: its loose body's pose (a spill's bottle shoved aside: JinglePop.Loose.cs)
                if (parts.Length > 2) { var b = parts[2].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); w = w with { Bx = b[0], By = b[1], Bz = b[2], Ba = b[3], Br = b.Length > 4 ? b[4] : 0f }; }
                list.Add(w);
            }
            _projList = list.ToArray();
            _proj = new PopProjectileLayer(PopLayers.Live);
            AddChild(_proj);
        }
        float R = model.Radius;
        _presets.Add((new Vector3(0, 19, 74), new Vector3(0, 0, -6)));
        _presets.Add((new Vector3(0, 14, 34), new Vector3(0, 3, 0)));
        _presets.Add((new Vector3(0, 15, -20), new Vector3(0, 6, -41)));
        _presets.Add((new Vector3(62, 16, 10), new Vector3(34, 4, -24)));
        _presets.Add((new Vector3(R * 0.78f, 6, R * 0.35f), new Vector3(-10, 3, -10)));
        _presets.Add((new Vector3(48, 14, 24), new Vector3(72, 2, -2)));
        _presets.Add((new Vector3(-46, 12, 0), new Vector3(-78, 4, 0)));
        _presets.Add((new Vector3(0, 14, 24), new Vector3(0, 1, 48)));
        _presets.Add((new Vector3(40, 10, -14), new Vector3(58, 2, 2)));
        _presets.Add((new Vector3(-6, 2.2f, 26), new Vector3(0, 1.4f, -20)));
        _presets.Add((new Vector3(0, 60, 150), new Vector3(0, 12, 0)));
        _presets.Add((new Vector3(0, 7, R * 0.6f), new Vector3(0, 6, R)));
        _presets.Add((new Vector3(0, 30, 24f), new Vector3(0, 0, 0)));
        _presets.Add((new Vector3(0, 44, -39), new Vector3(0, 0, -41.5f)));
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
        // --pop-night: a review-only night (Pop plays in late-afternoon light) to judge the glowing windows and lights in the dark
        if (Args.Has("pop-night"))
        {
            _scene.Sun.LightEnergy = 0.07f; _scene.Sun.LightColor = new Color("9DB4FF");
            _scene.Env.AmbientLightEnergy = 0.16f; _scene.Env.BackgroundEnergyMultiplier = 0.12f; _scene.Env.FogLightColor = new Color("1C2436");
            foreach (var l in _scene.Root.GetChildren().OfType<DirectionalLight3D>()) if (l != _scene.Sun) l.LightEnergy = 0.05f;
        }
        int idx = _camFixed >= 0 ? Math.Min(_camFixed, _presets.Count - 1) : (int)(_t / 4.0) % _presets.Count;
        var (pos, look) = _presets[idx];
        if (_camFixed < 0) { float k = (float)((_t % 4.0) / 4.0); pos += new Vector3(MathF.Sin(k * 3f) * 4f, 0, 0); }
        if (Args.Value("pop-train-cam") is { } tcam && _scene.Model.Elements.FirstOrDefault(x => x.Code == PopEl.Train) is { } tr)
        {
            // --pop-train-cam=car,out,up,ahead: a camera riding beside train car `car` (out > 0: outside the ring), looking at the car
            var v = tcam.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var ang = JinglePop.TrainCarAngles(tr.Data, (float)ck);
            float a = ang[Math.Clamp((int)v[0], 0, ang.Length - 1)], rr = tr.Data.V("radius", 58f);
            var p = new Vector3(MathF.Sin(a) * rr, 0, -MathF.Cos(a) * rr);
            var outw = p.Normalized(); var fwd = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
            pos = p + outw * v[1] + Vector3.Up * v[2] + fwd * (v.Length > 3 ? v[3] : 0f);
            look = p + Vector3.Up * 2.2f;
        }
        if (Args.Value("pop-look") is { } lk)
        {
            var cams = lk.Split(';', StringSplitOptions.RemoveEmptyEntries);
            _lookT = _lookT < 0 ? 0 : _lookT + Math.Min(delta, 0.1);
            int ci = Math.Min(cams.Length - 1, (int)(_lookT / 2.0));
            _seeOn = ci % 2 == 1;
            var v = cams[ci].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            pos = new Vector3(v[0], v[1], v[2]); look = new Vector3(v[3], v[4], v[5]);
            if (Args.Value("pop-look-shots") is { } ls && _lookShot < cams.Length && _lookT > _lookShot * 2.0 + 1.8)
                Screenshot.Instance.SaveTo($"{ls}_{_lookShot++}.png");
        }
        _proj?.Update(_projList, _t, delta);
        if (Args.Has("pop-push")) pos = _scene.PushOut(pos, look, 1.2f);
        _cam.Position = pos;
        _cam.LookAt(look, Vector3.Up);
        if (!Args.Has("pop-noocc")) _scene.SetOcclusion([pos], [look]);
        // --pop-see: the centre tree's see-through window toward the look point on every second --pop-look camera (the same view with and without it)
        if (Args.Has("pop-see")) PopArenaScene.SetSee(pos, look, look, _seeOn ? new Vector2(1, 0) : Vector2.Zero);
        _frames++; _perf += delta;
        if (_perf > 2)
        {
            var vp = GetViewport().GetViewportRid();
            Log.Info("pop", $"review fps {_frames / _perf:0.0}, draw calls {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0}, primitives {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0}, objects {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame):0}, GPU {RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp):0.00} ms, CPU {RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp):0.00} ms, faded {_scene.OcclusionFaded}");
            _frames = 0; _perf = 0;
        }
    }

    private bool _crackedThisSecond;

    private static void Probe(Node n)
    {
        if (n is VisualInstance3D v && v.IsInsideTree() is var _)
        {
            var a = v.GlobalTransform * v.GetAabb();
            if (a.End.Y > 30f && MathF.Abs(a.Position.X) < 40f) Log.Info("pop", $"probe {n.GetPath()} {n.GetType().Name} aabb {a.Position} {a.Size}");
        }
        foreach (var c in n.GetChildren()) Probe(c);
    }
}
