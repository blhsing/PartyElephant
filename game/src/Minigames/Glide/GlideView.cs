using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Glide Academy 滑翔學園: the whole flock seen from behind in a candy-cane ice tunnel through the aurora sky.
/// Avatars ride paper gliders in their slot colour + pattern; wrapping-paper walls with round gaps, baubles and
/// giant ornaments rush at them; ribbon rings, string lights, snow streaks and a widening FOV sell the speed.
/// Sim → Godot: (x, y, z) → (x, y, −z): the flock flies toward −Z, the camera sits behind it at +Z.
/// </summary>
[MinigameView("glide")]
public partial class GlideView : MgView
{
    private const float TunnelFront = 14f, TunnelLen = 140f, RingGap = 10f;
    private const int RingCount = 14, BulbsPerRing = 12, MaxBalls = 200, MaxDepthRings = 10;

    private sealed class Glider
    {
        public int Id, Slot, State = -1, Lives = 3;
        public Node3D Root = null!;
        public MeshInstance3D Plane = null!;
        public MgChibi Chibi = null!;
        public MgNameTag Tag = null!;
        public Vector3 Pos;
        public float Blink, Trail, Spin;
        public bool Seen, Lost;
    }

    private sealed class Wall
    {
        public MeshInstance3D Node = null!;
        public ShaderMaterial Mat = null!;
        public int SwarmId = -1;
        public bool Whooshed;
    }

    private readonly Dictionary<int, Glider> _gliders = new();
    private readonly List<Glider> _order = new();
    private readonly Dictionary<int, int> _idx = new(), _swIdx = new();
    private GlideFrame? _prev, _cur, _idxFor;
    private Camera3D _cam = null!;
    private MeshInstance3D _sky = null!, _tunnel = null!, _clouds = null!;
    private ShaderMaterial _tunnelMat = null!, _cloudMat = null!, _speedMat = null!;
    private MultiMeshInstance3D _rings = null!, _bulbs = null!, _balls = null!, _depth = null!, _isles = null!;
    private readonly List<Wall> _walls = new();
    private readonly HashSet<int> _passed = new();
    private AudioStreamPlayer? _wind;
    private float _radius = 6, _speed = 16, _dz, _fov = 60, _camDist = 12, _streak;
    private Vector3 _camCenter, _camPos;
    private bool _camInit;
    private int _musicTier = 1, _speedStep;
    private readonly List<Glider> _winners = new();
    private double _confettiT;
    private float[] _isleSeed = [];

    protected override int ParticleCapacity => 2200;

    protected override void Build()
    {
        _radius = GlideAcademy.StartTunnelRadius(N);
        Mg.Music("glide_1");
        try { _wind = AudioService.Instance?.PlayLoop("wind_loop", -8); } catch { _wind = null; }

        _sky = Mg.SkyDome(900, Mg.Mat("mg_sky", ("horizon", -0.1f), ("aurora", 1.5f), ("top", new Color("191547")), ("mid", new Color("3E3590")), ("bottom", new Color("9C8BE8"))));
        AddChild(_sky);
        _cloudMat = Mg.Mat("mg_clouds", ("base", new Color("5B4FB8")), ("puff", new Color("E9E4FF")), ("scale", 0.03f));
        _clouds = new MeshInstance3D { Name = "Clouds", Mesh = new PlaneMesh { Size = new Vector2(1600, 1600), SubdivideWidth = 24, SubdivideDepth = 24 }, MaterialOverride = _cloudMat, Position = new Vector3(0, -40, -300) };
        AddChild(_clouds);

        // floating snow islands drifting past outside the tunnel
        var isle = new MgMesh();
        isle.Sphere(2.2f, Vector3.Zero, Mg.Frost, new Vector3(1.6f, 0.55f, 1.6f), 12);
        isle.Cyl(2.6f, 0.4f, 3.2f, new Vector3(0, -1.9f, 0), new Color("7C6BD6"), 10);
        isle.Pine(new Vector3(-0.8f, 0.8f, 0.3f), 4.2f, 1.4f);
        isle.Pine(new Vector3(1.4f, 0.7f, -0.5f), 3.0f, 1.0f, Mg.DeepPine);
        isle.Gift(new Vector3(0.6f, 1.0f, 1.2f), new Vector3(1.1f, 0.9f, 1.1f), Mg.Red, Mg.Gold, 20);
        isle.CandyCane(new Vector3(-2.0f, 0.8f, -0.8f), 2.4f, 0.16f, 30);
        _isles = Mg.Multi(isle.Build(), 26, Mg.Toon(), "Isles");
        AddChild(_isles);
        _isleSeed = new float[26 * 3];
        for (int k = 0; k < _isleSeed.Length; k++) _isleSeed[k] = Mg.Hash(k * 17 + 3);

        // tunnel wall + ribbon rings + string lights
        _tunnelMat = Mg.Mat("glide_tunnel", ("radius", _radius));
        _tunnel = new MgMesh().Cyl(1, 1, TunnelLen, new Vector3(0, 0, TunnelFront - TunnelLen / 2), Colors.White, 48, new Vector3(90, 0, 0), caps: false).Instance(_tunnelMat, "Tunnel");
        AddChild(_tunnel);
        var ringMesh = new MgMesh().Torus(0.975f, 1.035f, Vector3.Zero, Colors.White, new Vector3(90, 0, 0), 64, 8).Build();
        _rings = Mg.Multi(ringMesh, RingCount, Mg.Mat("glide_ring"), "Rings");
        AddChild(_rings);
        _bulbs = Mg.Multi(new SphereMesh { Radius = 1, Height = 2, RadialSegments = 8, Rings = 4 }, RingCount * BulbsPerRing, Mg.Mat("mg_toon", ("twinkle", 1f), ("shade_value", 1f)), "Bulbs");
        for (int k = 0; k < RingCount * BulbsPerRing; k++) _bulbs.Multimesh.SetInstanceColor(k, Mg.Lin(Mg.Party[k % 7]));
        AddChild(_bulbs);

        // obstacles
        _balls = Mg.Multi(new SphereMesh { Radius = 1, Height = 2, RadialSegments = 20, Rings = 10 }, MaxBalls, Mg.Mat("glide_ball"), "Balls", custom: true);
        AddChild(_balls);
        var depthMesh = new MgMesh().Torus(0.93f, 1.0f, Vector3.Zero, Colors.White, new Vector3(90, 0, 0), 64, 6).Build();
        _depth = Mg.Multi(depthMesh, MaxDepthRings, Mg.Mat("glide_ring", ("stripes", 48f)), "DepthRings");
        AddChild(_depth);

        // gliders
        var planeMesh = PaperPlane();
        var planeMat = Mg.Mat("mg_slot", ("pattern_scale", 4.5f));
        for (int i = 0; i < N; i++)
        {
            var p = Participants[i];
            var g = new Glider { Id = p.Id, Slot = i };
            g.Root = new Node3D { Name = "Glider" + i };
            AddChild(g.Root);
            g.Plane = new MeshInstance3D { Mesh = planeMesh, MaterialOverride = planeMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            g.Plane.SetInstanceShaderParameter("color", Mg.SlotColor(i));
            g.Plane.SetInstanceShaderParameter("color2", Mg.SlotColor2(i));
            g.Plane.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(i));
            g.Root.AddChild(g.Plane);
            g.Chibi = MgChibi.Create(p.AvatarId, i, N > 16 ? 1.7f : 1.3f);
            g.Chibi.Rotation = new Vector3(0, Mathf.Pi, 0);      // the model faces +Z; the flock flies toward -Z
            g.Chibi.Position = new Vector3(0, 0.06f, 0.18f);
            g.Chibi.Scale = Vector3.One * 0.95f;
            g.Root.AddChild(g.Chibi);
            g.Chibi.Base("glide");
            g.Chibi.Play("glide");
            g.Chibi.Desync(Mg.Hash(i * 5 + 2));
            g.Tag = AddTag(i, p.Id, pips: true, miniAbove: 20);
            g.Tag.Visible = false;
            float a = Mathf.Tau * i / Math.Max(1, N);
            g.Pos = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * _radius * 0.5f;
            g.Root.Position = g.Pos;
            _gliders[p.Id] = g;
            _order.Add(g);
        }

        AddChild(Fx);
        _cam = new Camera3D { Name = "Camera", Fov = 60, Near = 0.3f, Far = 2500, Current = true };
        AddChild(_cam);

        // speed lines over the 3D view
        _speedMat = new ShaderMaterial { Shader = Mg.Shader("glide_speed") };
        var lines = new ColorRect { Name = "SpeedLines", Material = _speedMat, MouseFilter = Control.MouseFilterEnum.Ignore };
        lines.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Hud2D.AddChild(lines);
        Hud2D.MoveChild(lines, 0);

        UpdateTunnel(0.016f);
        UpdateCamera(0.016, true);
    }

    /// <summary>A folded paper dart (nose toward −Z), about 1.5 long and 1.3 wide; white = slot colour.</summary>
    private static ArrayMesh PaperPlane()
    {
        var m = new MgMesh();
        Vector3 nose = new(0, 0.02f, -0.85f);
        Vector3 wl = new(-0.68f, 0.10f, 0.55f), wr = new(0.68f, 0.10f, 0.55f);
        Vector3 fl = new(-0.11f, 0.06f, 0.55f), fr = new(0.11f, 0.06f, 0.55f);
        Vector3 keel = new(0, -0.24f, 0.55f);
        var white = Colors.White;
        var shade = new Color(0.86f, 0.86f, 0.9f);
        m.Tri(nose, wl, fl, white, false, Vector3.Up);
        m.Tri(nose, fr, wr, white, false, Vector3.Up);
        m.Tri(nose, fl, keel, shade, false, Vector3.Left);
        m.Tri(nose, keel, fr, shade, false, Vector3.Right);
        // winglets
        m.Tri(wl, wl + new Vector3(0.02f, 0.22f, 0.02f), wl + new Vector3(0.12f, 0.0f, -0.5f), shade, false, Vector3.Left);
        m.Tri(wr, wr + new Vector3(-0.02f, 0.22f, 0.02f), wr + new Vector3(-0.12f, 0.0f, -0.5f), shade, false, Vector3.Right);
        return m.Build();
    }

    protected override void OnFrame(JsonElement frame)
    {
        var f = Frame<GlideFrame>(frame);
        if (f is null || f.G is null) return;
        if (Clock.OnFrame(f.T)) { _prev = _cur ?? f; _cur = f; }
        foreach (var e in Events.Take(f.Ev)) OnEvent(e, f);
    }

    private void OnEvent(FrameEvent e, GlideFrame f)
    {
        _gliders.TryGetValue(e.P, out var g);
        switch (e.K)
        {
            case "hit":
                if (g is null) break;
                Fx.Hit(g.Pos, 1.1f, N > 20 ? 3 : 5);
                Fx.Puff(g.Pos, 0.9f, 4);
                g.Blink = 1.5f;
                g.Chibi.React(MgMood.Dizzy, 1.4f, body: false);
                Mg.Sfx("obstacle_hit", -1, 1f + Fx.Rand(-0.08f, 0.08f), 0.07);
                if (N <= 8) Shake(0.5f);
                break;
            case "out":
                if (g is null) break;
                Fx.Hit(g.Pos, 1.5f, 6);
                Fx.Puff(g.Pos, 1.6f, 9);
                Mg.Sfx("glider_out", -1, 1, 0.1);
                Mg.Sfx("player_out", -6, 1, 0.2);
                if (!Practice) g.Tag.SetDimmed(true);
                Shake(0.5f);
                break;
            case "bump":
                if (g is null) break;
                Fx.Sparks(g.Pos, Colors.White, 3, 2.5f, 0.2f, 0.3f);
                g.Chibi.React(MgMood.Shock, 0.4f, body: false);
                Mg.Sfx("boing", -10, 1f + Fx.Rand(-0.1f, 0.1f), 0.25);
                break;
            case "spawn":
                if (g is null) break;
                g.Seen = false;
                g.Tag.SetDimmed(false);
                break;
            case "end":
                GameOver(null);
                break;
        }
    }

    protected override void GameOver(HashSet<int>? winnerIds)
    {
        if (!MarkEnded()) return;
        _winners.Clear();
        foreach (var g in _order)
        {
            if (g.State is not (0 or 1)) continue;
            if (winnerIds is null || winnerIds.Contains(g.Id)) { _winners.Add(g); g.Chibi.SetMood(MgMood.Victory); g.Tag.Punch(); }
            else
            {
                // knocked out in the very last tick: that frame never arrived, so finish it here
                g.Lost = true;
                Fx.Hit(g.Pos, 1.5f, 6);
                Fx.Puff(g.Pos, 1.6f, 9);
                g.Tag.SetPips(0);
                g.Tag.SetDimmed(true);
                g.Root.Visible = false;
                g.State = 3;
            }
        }
        Mg.Sfx("whistle_end");
        if (_winners.Count > 0) Mg.Sfx("cheer_big", -2);
    }

    protected override void Draw(double dt)
    {
        float fdt = (float)dt;
        if (_cur is not null && _prev is not null)
        {
            var c = _cur;
            float alpha = Clock.Alpha(_prev.T, c.T);
            float a1 = Mathf.Min(alpha, 1);
            _radius = Mathf.Lerp(_prev.R, c.R, a1);
            _speed = Mathf.Lerp(_prev.V, c.V, a1);
            _dz = Mathf.Lerp(_prev.Dz, c.Dz, alpha);

            if (!ReferenceEquals(_idxFor, _prev))
            {
                _idx.Clear();
                for (int i = 0; i < _prev.G.Length; i++) _idx[_prev.G[i].Id] = i;
                _swIdx.Clear();
                if (_prev.Sw is not null) for (int i = 0; i < _prev.Sw.Length; i++) _swIdx[_prev.Sw[i].Id] = i;
                _idxFor = _prev;
            }
            foreach (var gl in c.G)
            {
                if (!_gliders.TryGetValue(gl.Id, out var g)) continue;
                var p = _idx.TryGetValue(gl.Id, out int pi) ? _prev.G[pi] : gl;
                DrawGlider(g, p, gl, alpha, dt);
            }
            if (!Ended) DrawSwarms(c, alpha, fdt);
            else
            {
                // the winner shot: clear the frozen obstacles out of the picture
                _balls.Multimesh.VisibleInstanceCount = 0;
                _depth.Multimesh.VisibleInstanceCount = 0;
                foreach (var w in _walls) w.Node.Visible = false;
            }
            UpdateAudio();
        }
        else if (Ended) { }
        else _dz += _speed * fdt;   // before the first frame: keep the tunnel moving

        UpdateTunnel(fdt);
        UpdateCamera(dt, false);
        foreach (var g in _order)
        {
            if (g.State == 3 || g.State < 0) { g.Tag.Visible = false; continue; }
            g.Tag.Follow(_cam, g.Pos + new Vector3(0, Ended && _winners.Contains(g) ? 1.25f : 0.6f, 0), 6);
        }

        // snow streaks rushing past
        _streak += fdt * (18 + _speed * 1.2f);
        while (_streak >= 1)
        {
            _streak -= 1;
            float a = Fx.Rand(0, Mathf.Tau), rr = _radius * Fx.Rand(0.3f, 1.25f);
            Fx.Emit(MgParticles.Shape.Dot, new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, -90), new Vector3(0, 0, _speed * 1.6f), Colors.White,
                Mathf.Min(4f, 110f / (_speed * 1.6f)), 0.12f, 0.14f, 0, 0, 0, 0.8f);
        }
        _speedMat.SetShaderParameter("amount", Mathf.Clamp((_speed - 14f) / 30f, 0.12f, 1f) * Intro);

        if (Ended && _winners.Count > 0)
        {
            _confettiT -= dt;
            if (_confettiT <= 0 && EndAge < 5)
            {
                _confettiT = 0.55;
                foreach (var w in _winners) Fx.Confetti(w.Pos + new Vector3(0, -0.5f, -1.5f), _winners.Count > 6 ? 12 : 40, 6f, 0.8f);
                Mg.Sfx("confetti", -4, 1, 0.4);
            }
        }
    }

    private void DrawGlider(Glider g, GlideBird p, GlideBird c, float alpha, double dt)
    {
        if (g.Lost) return;
        float fdt = (float)dt;
        int prevState = g.State;
        g.State = c.S;
        if (c.L != g.Lives) { g.Lives = c.L; g.Tag.SetPips(c.L); }
        if (c.S == 3)
        {
            if (g.Root.Visible) g.Root.Visible = false;
            return;
        }
        var pp = new Vector3(p.X, p.Y, -p.Z);
        var cp = new Vector3(c.X, c.Y, -c.Z);
        bool jump = !g.Seen || p.S == 3 || (cp - pp).LengthSquared() > 16f;
        Vector3 pos = jump ? cp : pp.Lerp(cp, alpha);
        if (!g.Seen || (prevState == 3 && c.S < 2))
        {
            g.Seen = true;
            g.Root.Visible = true;
            g.Spin = 0;
            Fx.Puff(pos, 1.0f, 6);
        }
        g.Pos = pos;
        g.Root.Position = pos;
        float roll = Mathf.LerpAngle(p.Rl, c.Rl, Mathf.Min(alpha, 1)), pitch = Mathf.Lerp(p.Pt, c.Pt, Mathf.Min(alpha, 1));
        float bob = 0.04f * Mathf.Sin((float)Age * 2.2f + g.Slot * 1.3f);
        if (c.S == 2)
        {
            g.Spin += fdt * 9;
            g.Root.Rotation = new Vector3(-0.9f, g.Spin * 0.3f, g.Spin);
            if (Fx.Rand(0, 1) < fdt * 30) Fx.Emit(MgParticles.Shape.Puff, pos, Fx.RandDir() * 0.5f, new Color("DAD3EA"), 0.6f, 0.3f, 0.8f, 0, 1, 0, 0.7f);
            g.Chibi.Base("fall");
            if (!Ended) g.Chibi.SetMood(MgMood.Sad, body: false);
        }
        else
        {
            g.Root.Rotation = new Vector3(pitch + bob, 0, -roll);
            g.Chibi.Base("glide");
            if (!Ended && prevState == 3) g.Chibi.SetMood(MgMood.Neutral);
        }

        // blink while invulnerable
        bool blinking = c.S == 1;
        if (blinking)
        {
            float b = 0.5f + 0.5f * Mathf.Sin((float)Age * 28);
            g.Chibi.SetRim(0.4f + 0.6f * b);
            g.Chibi.SetTint(Colors.White, 0.35f * b);
            g.Plane.SetInstanceShaderParameter("flash", 0.75f * b);
            g.Blink = 0.01f;
        }
        else if (g.Blink > 0)
        {
            g.Blink = 0;
            g.Chibi.SetRim(0);
            g.Chibi.SetTint(Colors.White, 0);
            g.Plane.SetInstanceShaderParameter("flash", 0f);
        }

        // wing-tip trail
        if (c.S < 2)
        {
            g.Trail += fdt * (N > 20 ? 9 : 16);
            if (g.Trail >= 1)
            {
                g.Trail = 0;
                var basis = g.Root.Basis;
                var col = Mg.SlotColor(g.Slot).Lightened(0.35f);
                Fx.Emit(MgParticles.Shape.Dot, pos + basis * new Vector3(-0.66f, 0.1f, 0.55f), new Vector3(0, 0, _speed * 0.5f), col, 0.35f, 0.11f, 0.02f, 0, 0, 0, 0.8f);
                Fx.Emit(MgParticles.Shape.Dot, pos + basis * new Vector3(0.66f, 0.1f, 0.55f), new Vector3(0, 0, _speed * 0.5f), col, 0.35f, 0.11f, 0.02f, 0, 0, 0, 0.8f);
            }
        }
    }

    private void DrawSwarms(GlideFrame c, float alpha, float dt)
    {
        var balls = _balls.Multimesh;
        var depth = _depth.Multimesh;
        int nb = 0, nd = 0;
        foreach (var w in _walls) w.Node.SetMeta("live", false);
        if (c.Sw is not null)
        {
            foreach (var s in c.Sw)
            {
                float pz = _swIdx.TryGetValue(s.Id, out int pi) && _prev!.Sw is not null ? _prev.Sw[pi].Z : s.Z + _speed * (c.T - _prev!.T) / 60f;
                float z = Mathf.Lerp(pz, s.Z, alpha);
                float fade = Mathf.Clamp((z + 2.2f) / 2.0f, 0, 1);      // gone before it reaches the camera
                if (z < 0.4f && _passed.Add(s.Id)) Mg.Sfx("glider_whoosh", -7, 1f + Fx.Rand(-0.1f, 0.1f), 0.15);
                if (nd < MaxDepthRings && fade > 0 && z > 0)
                {
                    float rr = _radius * 1.0f;
                    depth.SetInstanceTransform(nd, new Transform3D(Basis.FromScale(new Vector3(rr, rr, 2.2f)), new Vector3(0, 0, -z)));
                    depth.SetInstanceColor(nd, Mg.Lin(s.K == 0 ? Mg.Gold : s.K == 2 ? Mg.Red : Mg.Tangerine));
                    nd++;
                }
                if (s.K == 0)
                {
                    var wall = WallFor(s.Id);
                    wall.Node.SetMeta("live", true);
                    wall.Node.Position = new Vector3(0, 0, -z);
                    wall.Mat.SetShaderParameter("radius", _radius);
                    wall.Mat.SetShaderParameter("fade", fade);
                    if (wall.SwarmId != s.Id || wall.Node.GetMeta("set", false).AsBool() == false)
                    {
                        wall.SwarmId = s.Id;
                        wall.Node.SetMeta("set", true);
                        int gc = Math.Min(8, (s.G?.Length ?? 0) / 3);
                        var arr = new Vector3[8];
                        for (int k = 0; k < gc; k++) arr[k] = new Vector3(s.G![k * 3], s.G[k * 3 + 1], s.G[k * 3 + 2]);
                        wall.Mat.SetShaderParameter("gap_count", gc);
                        wall.Mat.SetShaderParameter("gaps", arr);
                        var (pa, pb, rb) = (s.Id % 3) switch
                        {
                            0 => (Mg.Red, Mg.Berry, Mg.Gold),
                            1 => (Mg.Pine, Mg.DeepPine, Mg.Red),
                            _ => (Mg.Grape, new Color("6A3FD6"), Mg.Gold),
                        };
                        wall.Mat.SetShaderParameter("paper", pa);
                        wall.Mat.SetShaderParameter("paper2", pb);
                        wall.Mat.SetShaderParameter("ribbon", rb);
                    }
                    wall.Node.Visible = fade > 0;
                }
                else if (s.B is not null && fade > 0)
                {
                    int count = s.B.Length / 3;
                    for (int k = 0; k < count && nb < MaxBalls; k++)
                    {
                        float bx = s.B[k * 3], by = s.B[k * 3 + 1], br = s.B[k * 3 + 2];
                        bool giant = s.K == 2 && k == 0;
                        float spin = (float)Age * (giant ? 0.5f : 1.2f) + k;
                        var basis = new Basis(new Vector3(0.3f, 1, 0.2f).Normalized(), spin).Scaled(new Vector3(br, br, br));
                        balls.SetInstanceTransform(nb, new Transform3D(basis, new Vector3(bx, by, -z)));
                        Color col = giant ? Mg.Tangerine : WarmColor(s.Id * 31 + k);
                        var lin = Mg.Lin(col);
                        balls.SetInstanceColor(nb, new Color(lin.R, lin.G, lin.B, fade));
                        balls.SetInstanceCustomData(nb, new Color(giant ? 1 : 0, 0, 0, 0));
                        nb++;
                    }
                }
            }
        }
        balls.VisibleInstanceCount = nb;
        depth.VisibleInstanceCount = nd;
        foreach (var w in _walls)
            if (!w.Node.GetMeta("live", false).AsBool()) { w.Node.Visible = false; w.SwarmId = -1; w.Node.SetMeta("set", false); }
        if (_passed.Count > 64) _passed.Clear();
    }

    private static Color WarmColor(int seed) => (((seed % 5) + 5) % 5) switch
    {
        0 => Mg.Red,
        1 => Mg.Gold,
        2 => Mg.Pink,
        3 => Mg.Tangerine,
        _ => new Color("FFF1DC"),
    };

    private Wall WallFor(int swarmId)
    {
        foreach (var w in _walls) if (w.SwarmId == swarmId) return w;
        foreach (var w in _walls) if (w.SwarmId < 0) { w.SwarmId = -2; w.Node.SetMeta("set", false); w.SwarmId = swarmId; return w; }
        var mat = new ShaderMaterial { Shader = Mg.Shader("glide_wall") };
        var node = new MeshInstance3D
        {
            Name = "Wall" + _walls.Count,
            Mesh = new QuadMesh { Size = new Vector2(2, 2) },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-30, -30, -1), new Vector3(60, 60, 2)),
        };
        node.SetMeta("set", false);
        AddChild(node);
        var wall = new Wall { Node = node, Mat = mat, SwarmId = swarmId };
        _walls.Add(wall);
        return wall;
    }

    private void UpdateTunnel(float dt)
    {
        float r = _radius * 1.04f;
        _tunnel.Scale = new Vector3(r, r, 1);
        _tunnelMat.SetShaderParameter("scroll", _dz);
        _tunnelMat.SetShaderParameter("radius", r);
        var rings = _rings.Multimesh;
        var bulbs = _bulbs.Multimesh;
        float span = RingCount * RingGap;
        for (int k = 0; k < RingCount; k++)
        {
            // rings stand still in the world: they slide toward the camera (+Z) as the flock flies, and wrap around
            float z = TunnelFront - span + Mathf.PosMod(_dz + k * RingGap, span);
            rings.SetInstanceTransform(k, new Transform3D(Basis.FromScale(new Vector3(r, r, r * 0.6f + 2)), new Vector3(0, 0, z)));
            rings.SetInstanceColor(k, Mg.Lin(k % 3 == 0 ? Mg.Red : k % 3 == 1 ? Mg.Pine : Mg.Ice));
            for (int j = 0; j < BulbsPerRing; j++)
            {
                float a = Mathf.Tau * (j + 0.5f * (k % 2)) / BulbsPerRing;
                float bs = 0.1f + r * 0.008f;
                bulbs.SetInstanceTransform(k * BulbsPerRing + j, Mg.Xf(new Vector3(Mathf.Cos(a) * r * 0.955f, Mathf.Sin(a) * r * 0.965f, z), bs));
            }
        }
        // scenery scroll
        _cloudMat.SetShaderParameter("offset", new Vector2(0, -_dz * 0.35f));
        var isles = _isles.Multimesh;
        const float IsleSpan = 520f;
        for (int k = 0; k < 26; k++)
        {
            float side = k % 2 == 0 ? -1 : 1;
            float rr = _radius + 7 + _isleSeed[k * 3 + 1] * 30;
            float z = -IsleSpan + 40 + Mathf.PosMod(_dz * 0.8f + k * (IsleSpan / 26f), IsleSpan);
            float y = -11 + _isleSeed[k * 3] * 13;
            float s = 1.0f + _isleSeed[k * 3 + 2] * 1.4f;
            isles.SetInstanceTransform(k, Mg.Xf(new Vector3(side * rr, y, z), s, k * 1.3f));
        }
    }

    private void UpdateAudio()
    {
        if (_wind is not null && IsInstanceValid(_wind)) _wind.PitchScale = Mathf.Clamp(0.85f + (_speed - 16f) / 60f, 0.8f, 1.5f);
        int step = (int)((_speed - 16f) / 6f);
        if (step > _speedStep) { _speedStep = step; Mg.Sfx("speed_up", -4); }
        int tier = _speed > 34 ? 3 : _speed > 25 ? 2 : 1;
        if (tier > _musicTier && !Ended) { _musicTier = tier; Mg.Music("glide_" + tier); }
    }

    private void UpdateCamera(double dt, bool snap)
    {
        // flock centre and spread
        Vector3 c = Vector3.Zero;
        int n = 0;
        foreach (var g in _order) if (g.State is 0 or 1 || g.State < 0) { c += g.Pos; n++; }
        if (n > 0) c /= n;
        float spread = 1.6f;
        foreach (var g in _order) if (g.State is 0 or 1 || g.State < 0) spread = Mathf.Max(spread, new Vector2(g.Pos.X - c.X, g.Pos.Y - c.Y).Length() + 1.2f);
        spread = Mathf.Min(spread, _radius + 0.6f);
        c.Z = 0;

        float targetFov = Mathf.Lerp(60, 75, Mathf.Clamp((_speed - 16f) / 26f, 0, 1));
        _fov = snap ? targetFov : Mathf.Lerp(_fov, targetFov, Mg.Damp(1.5f, dt));
        float half = Mathf.DegToRad(_fov) / 2;
        float dist = Mathf.Max(5.5f, spread * 1.15f / Mathf.Tan(half));
        float kc = snap ? 1 : Mg.Damp(3.3f, dt);
        _camCenter = _camInit ? _camCenter.Lerp(c * 0.75f, kc) : c * 0.75f;
        _camDist = _camInit ? Mathf.Lerp(_camDist, dist, kc) : dist;
        _camInit = true;

        float k = Intro;
        float yaw = Mathf.DegToRad(Mathf.Lerp(155, 0, k));
        float lift = Mathf.Lerp(0.05f, 0.14f, k);
        Vector3 focus = _camCenter;
        float d = _camDist * Mathf.Lerp(0.7f, 1f, k);
        Vector3 lookAhead = new(0, 0, -24);
        if (Ended && _winners.Count > 0)
        {
            Vector3 wc = Vector3.Zero;
            foreach (var w in _winners) wc += w.Pos;
            wc /= _winners.Count;
            float e = Mg.Smooth((float)EndAge / 1.8f);
            focus = focus.Lerp(wc, e);
            yaw = Mathf.Lerp(yaw, Mathf.DegToRad(150), e);
            d = Mathf.Lerp(d, 2.6f + _winners.Count * 0.7f, e);
            lookAhead *= 1 - e;
            lift = Mathf.Lerp(lift, 0.2f, e);
        }
        var pos = focus + new Vector3(Mathf.Sin(yaw) * d, lift * d, Mathf.Cos(yaw) * d);
        // looking back at the flock during the intro / winner shot, down the tunnel otherwise
        float behind = Mathf.Clamp(Mathf.Cos(yaw), 0, 1);
        Vector3 target = focus + lookAhead * behind;
        _cam.Position = pos;
        _cam.LookAt(target, Vector3.Up);
        _cam.Fov = _fov;
        _cam.Position += _cam.Basis * ShakeOffset(d, _fov);
        _sky.Position = _cam.Position;
    }

    protected override void Finish()
    {
        if (_wind is not null && IsInstanceValid(_wind)) { _wind.Stop(); _wind.QueueFree(); }
        _wind = null;
    }
}
