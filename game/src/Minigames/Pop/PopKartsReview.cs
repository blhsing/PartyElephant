using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Characters;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Review scene of the Jingle Pop kart layer (not part of the game flow): N karts with avatars and balloons drive circles on snow, balloons pop, a balloon is
/// stolen, a kart is knocked out and turns into a gremlin, status effects and every projectile type are shown. Run:
/// <code>tools\godot\run.ps1 -EngineArgs "res://src/Minigames/Pop/PopKartsReview.tscn" -GameArgs "--win --mute --attach --pop-karts=36 --shot=C:\tmp\a.png --shot-at=3,6 --quit-at=8"</code>
/// <c>--pop-cam=overview|close|balloons|steal|gremlin|status|proj|threeq|rear|near|snow|snownear</c> pins the camera (<c>--pop-subject=N</c>: the kart the close modes
/// look at); otherwise it follows a script of the first 18 seconds. The perf line logs GPU and render-CPU time of the main viewport; <c>--pop-camdist=10|60</c>
/// forces every kart to the near (textured, turning wheels) or far (_lod) level of detail for cost checks.
/// </summary>
public partial class PopKartsReview : Node3D
{
    private readonly List<PopKartRig> _rigs = new();
    private readonly List<PopKartPose> _poses = new();
    private int[] _bal = [];
    private int[] _state = [];
    private PopFx _fx = null!;
    private PopProjectileLayer _proj = null!;
    private Camera3D _cam = null!;
    private double _t;
    private int N;
    private string _camMode = "";
    private readonly double[] _popAt = new double[1];
    private int _popNext;
    private double _statT;
    private int _frames;
    private double _perfT;
    private bool _stole, _knocked, _grem;
    private Snowfall? _snow;
    private PopTrackLayer _tracks = null!;
    private int _surfaceArg = -1;
    private int _subject;
    private double _gpuSum, _cpuSum;

    public override void _Ready()
    {
        N = Math.Clamp(Args.Int("pop-karts") ?? 12, 1, 36);
        _camMode = Args.Value("pop-cam") ?? "";
        _subject = Math.Clamp(Args.Int("pop-subject") ?? 0, 0, 35);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        BuildWorld();
        var ids = Mg.AvatarIds;
        _surfaceArg = Args.Int("pop-surface") ?? -1;
        _fx = new PopFx(PopLayers.Live);
        _tracks = new PopTrackLayer(PopLayers.Live);
        AddChild(_tracks);
        AddChild(_fx);
        _proj = new PopProjectileLayer(PopLayers.Live);
        AddChild(_proj);
        _bal = new int[N]; _state = new int[N];
        for (int i = 0; i < N; i++)
        {
            int seat = i;
            var rig = new PopKartRig(i, seat, "K" + i, ids[(i * 5 + 3) % ids.Length], i % 6, PopLayers.Live, this) { Fx = _fx, Tracks = _tracks, Ground = (_, _, _) => 0f, Hard = Args.Has("pop-hard"), Surface = _surfaceArg >= 0 ? _surfaceArg : (i % 6 == 4 ? 1 : i % 6 == 5 ? 2 : i % 6 == 3 ? 3 : 0) };
            int ci = i;
            rig.BalloonLost += (pos, col, idx) => { _fx.Burst(pos, col); Mg.Sfx("pop", -6, 1f, 0.05); };
            _rigs.Add(rig);
            _poses.Add(new PopKartPose { Id = i });
            _bal[i] = 3 + (i % 3 == 0 ? 1 : 0);
        }
        if (N > 4) { _state[3] = 9; _state[4] = 8; }
        Log.Info("popreview", $"{N} rigs");
        Position = Vector3.Zero;
    }

    private void BuildWorld()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("6F86B8"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("A8B8E0"), AmbientLightEnergy = 0.35f,
            TonemapMode = Godot.Environment.ToneMapper.Aces, GlowEnabled = true, GlowIntensity = 0.3f, GlowHdrThreshold = 1.6f, SsaoEnabled = true,
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-38, -40, 0), LightColor = new Color("FFE2B8"), LightEnergy = 0.85f, ShadowEnabled = true, DirectionalShadowMaxDistance = 90 });
        var plane = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(600, 600) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = Args.Has("pop-hard") ? new Color("3B3D42") : new Color("B9C6DC"), Roughness = 0.85f } };
        AddChild(plane);
        _cam = new Camera3D { Fov = 55, Near = 0.3f, Far = 2000, Current = true, Position = new Vector3(0, 40, 60) };
        AddChild(_cam);
        _cam.LookAt(Vector3.Zero);
        _snow = new Snowfall();
        AddChild(_snow);
    }

    public override void _Process(double delta)
    {
        _t += delta;
        double dt = delta;
        Script(dt);
        for (int i = 0; i < N; i++) Drive(i, dt);
        // projectiles
        var pj = new List<PopProj>();
        if (_t > 11 || _camMode is "proj" or "snow" or "snownear")
        {
            float a = (float)_t;
            pj.Add(new PopProj(1, 0, 6 + Mathf.Sin(a) * 2, 1.2f, -8 + a % 3, 0.3f, 0, 0));
            pj.Add(new PopProj(2, 1, 0 + Mathf.Sin(a * 0.7f) * 2, 1.6f, -10, 0.3f, 0, 0));
            pj.Add(new PopProj(3, 0, -4, 0.4f, -8, (a * 0.3f) % 1f, 0, 0));
            pj.Add(new PopProj(4, 0, -10, 0.02f, -8, 0.3f, 0, 0));
            pj.Add(new PopProj(5, 0, 12, 0.8f, -6 + (a * 3) % 8, 0.3f, 0, 0));
            pj.Add(new PopProj(6, 0, -6, 0.0f, -14, (a * 0.4f) % 1f, 8, -14));
            pj.Add(new PopProj(7, 0, 9, 1.2f, -14 + (a * 6) % 8, 0.3f, 0, 0));
            pj.Add(new PopProj(8, 0, 3, 0.02f, -14, 0.3f, 0, 0));
            pj.Add(new PopProj(9, 0, -22, 0.02f, -10, 0.3f, 0, 0));
            pj.Add(new PopProj(10, 0, 14, 0.0f, -12, 0.3f, 0, 0));
        }
        _proj.Update(pj.ToArray(), _t, dt);
        Camera(dt);
        Perf(delta);
    }

    private void Script(double dt)
    {
        // pops every 1.4 s from 2 s on, round robin over karts that still have balloons
        if (_t > 2 && _t > 2 + _popNext * 1.4 && _popNext < 20)
        {
            int k = (_popNext * 7 + 2) % N;
            if (k == 2 && _bal[k] > 0) { }
            if (_bal[k] > 1 && _state[k] is 0 or 1) { _bal[k]--; _rigs[k].OnPopped(); }
            _popNext++;
        }
        if (_t > 6 && !_stole && N > 1)
        {
            _stole = true;
            var from = _rigs[0].BalloonWorldPos(0); var to = _rigs[1].SeatWorldPos + Vector3.Up * 1.2f;
            if (_bal[0] > 0) { _bal[0]--; _fx.StealFlight(from, to, _rigs[0].BalloonColor); _rigs[0].OnSteal(false); _rigs[1].OnSteal(true); _fx.FlightArrived += _ => { if (_bal[1] < 4) _bal[1]++; }; }
        }
        if (_t > 9 && !_knocked && N > 2)
        {
            _knocked = true; _bal[2] = 0; _state[2] = 5; _fx.KnockOut(_poses[2].Pos + Vector3.Up, _rigs[2].BalloonColor); _rigs[2].OnKnockedOut();
        }
        if (_t > 11.5 && !_grem && N > 2) { _grem = true; _state[2] = 7; }
    }

    private void Drive(int i, double dt)
    {
        float r = 14 + (i % 3) * 6 + (i / 12) * 5;
        float w = (i % 2 == 0 ? 1 : -1) * (0.22f - (i % 3) * 0.03f);
        float th = i * Mathf.Tau / N * 1.0f + (float)_t * w * 3.6f;
        var pos = new Vector3(Mathf.Cos(th) * r, 0, Mathf.Sin(th) * r);
        var vel = new Vector3(-Mathf.Sin(th), 0, Mathf.Cos(th)) * w * 3.6f * r;
        float yaw = Mathf.Atan2(vel.X, -vel.Z);
        float sp = vel.Length();
        var p = new PopKartPose
        {
            Id = i, State = _state[i], Balloons = _bal[i], Car = i % 6, Pos = pos, Vel = vel, Yaw = yaw, Speed = sp,
            Roll = Mathf.Sign(w) * -0.08f, Tier = i % 5 == 0 ? 2 : 0,
        };
        float dk = i % 4 == 0 ? Mathf.Clamp((Mathf.Sin((float)_t * 0.8f + i) + 0.2f) * 3f, 0f, 1f) : 0f;
        if (_state[i] == 0 && dk > 0.05f)     // drifting karts: nose swung into the turn, sliding sideways
        {
            p.State = dk > 0.3f ? 1 : 0; p.Yaw += Mathf.Sign(w) * 0.55f * dk; p.Roll = Mathf.Sign(w) * (-0.08f - 0.08f * dk);
        }
        if (i == 6 && _state[i] == 0)
        {
            float ph = (float)(_t % 4.0) / 1.3f;
            if (ph < 1f) { p.State = 2; p.Pos = new Vector3(pos.X, 3.2f * 4f * ph * (1f - ph), pos.Z); p.Vel = new Vector3(vel.X, 3.2f * 4f * (1f - 2f * ph) / 1.3f, vel.Z); }
        }
        if (Args.Has("pop-hard") && i % 4 == 1 && _state[i] == 0) { float ph = (float)((_t + i) % 3.0) / 3f; float k = ph < 0.55f ? 1f : Mathf.Clamp(1f - (ph - 0.55f) * 9f, 0.15f, 1f); p.Vel *= k; p.Speed = p.Vel.Length(); }   // hard braking
        if (_state[i] == 5) { p.Vel = Vector3.Zero; p.Speed = 0; }
        if (N > 5)
        {
            if (i == 5) p.Shield = true;
            if (i == 6) p.Mirror = true;
            if (i == 7) p.Holly = true;
            if (i == 8) p.Orbit = 3;
            if (i == 9) p.Boost = true;
            if (i == 10) { p.Ram = true; p.Boost = true; }
            if (i == 11) p.Invuln = true;
        }
        if (i == 1 && _t > 3 && _t < 5.5) p.Ghost = true;
        _poses[i] = p;
        float cd = Args.Int("pop-camdist") is { } forced ? forced : (_cam.GlobalPosition - pos).Length();   // forced: every kart near (10) or far (200) for cost checks
        _rigs[i].Apply(p, dt, _t, cd);
    }

    private void Camera(double dt)
    {
        var look = Vector3.Zero; Vector3 pos;
        string m = _camMode;
        if (m == "")
            m = _t < 2.8 ? "overview" : _t < 5.5 ? "close" : _t < 8.8 ? "steal" : _t < 11 ? "gremlin" : _t < 13.5 ? "status" : _t < 16 ? "proj" : "overview";
        int sj = Math.Min(_subject, N - 1);
        var p0 = _poses[sj].Pos;
        var f0 = new Vector3(Mathf.Sin(_poses[sj].Yaw), 0, -Mathf.Cos(_poses[sj].Yaw));
        var s0 = new Vector3(-f0.Z, 0, f0.X);
        switch (m)
        {
            case "threeq":      // front three-quarter view of the subject at about 5.5 m (the duel framing)
                pos = p0 + f0 * 4.2f + s0 * 3.2f + Vector3.Up * 1.9f; look = p0 + Vector3.Up * 1.0f; break;
            case "rear":        // chase from behind and above at 6 m (balloons between camera and kart)
                pos = p0 - f0 * 5.5f + Vector3.Up * 2.6f; look = p0 + Vector3.Up * 0.9f; break;
            case "near":        // the lens 1.6 m from the balloon bunch: it must dissolve
                pos = _rigs[sj].BalloonWorldPos(0) - f0 * 1.6f + s0 * 0.4f; look = p0 + Vector3.Up * 0.6f + f0 * 3f; break;
            case "snow":        // a thrown snowball at 3.2 m (relief) ...
            case "snownear":    // ... and at 1.0 m (culled)
            {
                float a = (float)_t; var sb = new Vector3(6 + Mathf.Sin(a) * 2, 1.2f, -8 + a % 3);
                pos = sb + (m == "snow" ? new Vector3(0.9f, 0.8f, 3.0f) : new Vector3(0.4f, 0.3f, 0.9f)); look = sb; break;
            }
            case "skid":       // above and behind the first drifting kart: the marks on the asphalt
                { var v = _poses[0].Vel.Normalized(); pos = p0 - v * 4f + Vector3.Up * 7f + new Vector3(v.Z, 0, -v.X) * 4f; look = p0 - v * 7f; break; }
            case "close":
                { var f = new Vector3(Mathf.Sin(_poses[0].Yaw), 0, -Mathf.Cos(_poses[0].Yaw)); pos = p0 - f * 7 + Vector3.Up * 3.2f + new Vector3(f.Z, 0, -f.X) * 2f; look = p0 + Vector3.Up * 1.6f + f * 2; break; }
            case "balloons":
                { var f = new Vector3(Mathf.Sin(_poses[0].Yaw), 0, -Mathf.Cos(_poses[0].Yaw)); pos = p0 + f * 6 + Vector3.Up * 2.6f + new Vector3(f.Z, 0, -f.X) * 1.5f; look = p0 + Vector3.Up * 2.2f; break; }
            case "drift":
                { var f = new Vector3(Mathf.Sin(_poses[0].Yaw), 0, -Mathf.Cos(_poses[0].Yaw)); var v = _poses[0].Vel.Normalized(); pos = p0 - v * 5.5f + Vector3.Up * 2.0f + new Vector3(v.Z, 0, -v.X) * 4f; look = p0 + Vector3.Up * 0.6f - v * 1.2f; break; }
            case "jump":
                { var q = _poses[Math.Min(6, N - 1)].Pos; pos = q + new Vector3(7, 3f, 9); look = q + Vector3.Up * 0.5f; break; }
            case "seat":
                { var f = new Vector3(Mathf.Sin(_poses[0].Yaw), 0, -Mathf.Cos(_poses[0].Yaw)); pos = p0 + f * 3.2f + Vector3.Up * 2.2f + new Vector3(f.Z, 0, -f.X) * 2.2f; look = p0 + Vector3.Up * 1.0f; break; }
            case "steal":
                { var mid = (_poses[0].Pos + _poses[Math.Min(1, N - 1)].Pos) / 2; pos = mid + new Vector3(0, 9, 14); look = mid + Vector3.Up * 2; break; }
            case "gremlin":
                { var g = _poses[Math.Min(2, N - 1)].Pos; pos = g + new Vector3(4, 3.5f, 6); look = g + Vector3.Up * 0.8f; break; }
            case "status":
                { var c = N > 9 ? (_poses[7].Pos + _poses[9].Pos) / 2 : p0; pos = c + new Vector3(0, 9, 16); look = c + Vector3.Up; break; }
            case "proj":
                pos = new Vector3(0, 6, 14); look = new Vector3(0, 1, -10); break;
            default:
                pos = new Vector3(0, N > 12 ? 62 : 40, N > 12 ? 78 : 52); look = Vector3.Zero; break;
        }
        bool snap = m is "skid" or "near" or "snow" or "snownear" or "threeq" or "rear";
        _cam.GlobalPosition = snap ? pos : _cam.GlobalPosition.Lerp(pos, Mathf.Min(1, (float)dt * (m == "overview" ? 2 : 5)));
        _cam.LookAt(look);
    }

    private void Perf(double delta)
    {
        _frames++; _perfT += delta;
        var vp = GetViewport().GetViewportRid();
        _gpuSum += RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp); _cpuSum += RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp);
        if (_perfT < 2.0) return;
        Log.Info("popreview", $"perf n={N} fps={Engine.GetFramesPerSecond():0} frame={_perfT / _frames * 1000:0.0}ms gpu={_gpuSum / _frames:0.00}ms rcpu={_cpuSum / _frames:0.00}ms draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} prims={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0} fx={_fx.Alive}");
        _perfT = 0; _frames = 0; _gpuSum = 0; _cpuSum = 0;
    }
}
