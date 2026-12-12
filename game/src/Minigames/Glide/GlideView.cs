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
        public int Id, Slot, Seat, State = -1, Lives = 3;
        public Node3D Root = null!;
        public MeshInstance3D Plane = null!;
        public MgChibi Chibi = null!;
        public MgNameTag Tag = null!;
        public Vector3 Pos;
        public float Blink, Trail, Spin;
        public bool Seen, Lost;
        // view-side knock-out physics (the sim already counts the player out) and non-fatal hit wobble
        public bool Ko, Flung;
        public float KoT, Alpha = 1, Wob, WobT;
        public Vector3 KoPos, KoVel, KoAng, ChibiPos, ChibiVel, ChibiAng, WobDir;
        public Basis KoRot = Basis.Identity, ChibiRot = Basis.Identity;
        public readonly List<GeometryInstance3D> Meshes = new();
    }

    private sealed class Wall
    {
        public MeshInstance3D Node = null!;
        public ShaderMaterial Mat = null!, MatX = null!;
        public MeshInstance3D NodeX = null!;
        public readonly Vector3[] Gaps = new Vector3[8];
        public int GapCount = -1;
        public int SwarmId = -1;
        public bool Whooshed;
    }

    private readonly Dictionary<int, Glider> _gliders = new();
    private readonly List<Glider> _order = new();
    private readonly Dictionary<int, int> _idx = new(), _swIdx = new();
    private GlideFrame? _prev, _cur, _idxFor;
    private Camera3D _cam = null!;
    protected override Camera3D? SharedCamera => _cam;
    private MeshInstance3D _sky = null!, _tunnel = null!, _clouds = null!;
    private ShaderMaterial _tunnelMat = null!, _cloudMat = null!, _speedMat = null!;
    private MultiMeshInstance3D _rings = null!, _bulbs = null!, _balls = null!, _depth = null!, _isles = null!;
    private readonly List<Wall> _walls = new();
    private MultiMeshInstance3D _ballsX = null!, _pathDots = null!, _pathRings = null!;
    private readonly HashSet<string> _seenPatterns = new();
    private readonly HashSet<int> _seenSwarms = new();
    private Label _banner = null!;
    private float _bannerT;
    private const int MaxPathDots = 480, MaxPathRings = 48, PathSteps = 9;
    private readonly HashSet<int> _passed = new();
    private const float FadeSpan = 4f;          // m behind the flock over which a passed obstacle fades out
    private readonly HashSet<int> _curIds = new();
    private readonly Dictionary<int, (GlideSwarm s, float z)> _lastSw = new();
    private readonly List<(GlideSwarm s, float z)> _ghosts = new();
    private AudioStreamPlayer? _wind;
    private float _radius = 6, _speed = 16, _dz, _fov = 60, _camDist = 12, _streak, _endDz;
    private Vector3 _camCenter, _camPos;
    private bool _camInit;
    private int _musicTier = 1, _speedStep;
    private readonly List<Glider> _winners = new();
    private readonly List<MgNameTag> _tagList = new();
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
        // see-through copies of the obstacles, drawn over the flock (the gliders never hide what is coming)
        _ballsX = new MultiMeshInstance3D
        {
            Name = "BallsXray", Multimesh = _balls.Multimesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new ShaderMaterial { Shader = Mg.Xray("glide_ball"), RenderPriority = 20 },
            CustomAabb = _balls.CustomAabb,
        };
        AddChild(_ballsX);
        var depthMesh = new MgMesh().Torus(0.93f, 1.0f, Vector3.Zero, Colors.White, new Vector3(90, 0, 0), 64, 6).Build();
        _depth = Mg.Multi(depthMesh, MaxDepthRings, Mg.Mat("glide_ring", ("stripes", 48f)), "DepthRings");
        AddChild(_depth);

        // telegraphs for moving obstacles: a dotted path to where a gap / giant will be when it reaches the flock,
        // and a ghost ring at that spot
        _pathDots = Mg.Multi(new QuadMesh { Size = Vector2.One }, MaxPathDots, Mg.Flat(null, soft: 0.5f), "PathDots");
        _pathRings = Mg.Multi(new QuadMesh { Size = Vector2.One }, MaxPathRings, Mg.Flat(null, soft: 0.06f, ring: 0.84f), "PathRings");
        _pathDots.Multimesh.VisibleInstanceCount = 0;
        _pathRings.Multimesh.VisibleInstanceCount = 0;
        AddChild(_pathDots);
        AddChild(_pathRings);
        _banner = new Label
        {
            Name = "PatternBanner", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            LabelSettings = new LabelSettings { Font = Mg.Font, FontSize = 76, FontColor = Mg.Gold, OutlineSize = 22, OutlineColor = Mg.Ink, ShadowSize = 10, ShadowColor = new Color(1, 1, 1, 0.95f), ShadowOffset = Vector2.Zero },
        };
        _banner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        _banner.OffsetTop = 120; _banner.OffsetBottom = 240;
        _banner.ZIndex = 20;      // above the name tags of the flock
        Hud2D.AddChild(_banner);

        // gliders
        var planeMesh = PaperPlane();
        var planeMat = Mg.Mat("mg_slot", ("pattern_scale", 4.5f));
        for (int i = 0; i < N; i++)
        {
            var p = Participants[i];
            int seat = Seat(i);
            var g = new Glider { Id = p.Id, Slot = i, Seat = seat };
            g.Root = new Node3D { Name = "Glider" + i };
            AddChild(g.Root);
            g.Plane = new MeshInstance3D { Mesh = planeMesh, MaterialOverride = planeMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            g.Plane.SetInstanceShaderParameter("color", Mg.SlotColor(seat));
            g.Plane.SetInstanceShaderParameter("color2", Mg.SlotColor2(seat));
            g.Plane.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(seat));
            g.Root.AddChild(g.Plane);
            g.Chibi = MgChibi.Create(p.AvatarId, seat, N > 16 ? 1.7f : 1.3f, emotes: N <= 16);
            g.Chibi.Rotation = new Vector3(0, Mathf.Pi, 0);      // the model faces +Z; the flock flies toward -Z
            g.Chibi.Position = new Vector3(0, 0.06f, 0.18f);
            g.Chibi.Scale = Vector3.One * 0.95f;
            g.Root.AddChild(g.Chibi);
            g.Chibi.Base("glide");
            g.Chibi.Play("glide");
            g.Chibi.Desync(Mg.Hash(i * 5 + 2));
            g.Tag = AddTag(seat, p.Id);
            _tagList.Add(g.Tag);
            g.Tag.LifeFill = true;   // lives = the tag's fill: each life lost turns a third of it white
            g.Tag.SetPips(3);
            g.Tag.Modulate = new Color(1, 1, 1, N > 12 ? 0.85f : 0.92f);     // tags must not hide what is coming either
            g.Tag.Visible = false;
            float a = Mathf.Tau * i / Math.Max(1, N);
            g.Pos = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * _radius * 0.5f;
            g.Root.Position = g.Pos;
            _gliders[p.Id] = g;
            _order.Add(g);
        }

        AddChild(Fx);
        // debris / confetti flying at the camera turns see-through and vanishes before the near plane
        if (Fx.MaterialOverride is ShaderMaterial fxm) { fxm.SetShaderParameter("near_fade", 1f); fxm.SetShaderParameter("near_full", _camDist * 0.8f); }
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

    protected override void OnSimFrame(JsonElement frame)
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
                StartWobble(g, f);
                Fx.Hit(g.Pos, 1.1f, N > 20 ? 3 : 5);
                Fx.Puff(g.Pos, 0.9f, 4);
                g.Blink = 1.5f;
                g.Chibi.React(MgMood.Dizzy, 1.4f, body: false);
                Mg.Sfx("obstacle_hit", -1, 1f + Fx.Rand(-0.08f, 0.08f), 0.07);
                if (N <= 8) Shake(0.5f);
                break;
            case "out":
                if (g is null) break;
                StartKo(g, f);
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
                EndKo(g);
                g.Seen = false;
                g.Tag.SetDimmed(false);
                break;
            case "end":
                RequestGameOver();
                break;
        }
    }

    protected override void GameOver(HashSet<int>? winnerIds)
    {
        if (!MarkEnded()) return;
        _winners.Clear();
        foreach (var g in _order)
        {
            if (g.State is not (0 or 1 or 2) || g.Lost) continue;
            if (g.State != 2 && (winnerIds is null || winnerIds.Contains(g.Id))) { _winners.Add(g); g.Chibi.Celebrate(); g.Tag.Punch(); }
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
            _dz = Ended ? Mathf.Lerp(_prev.Dz, c.Dz, Mathf.Min(alpha, 1)) : Mathf.Lerp(_prev.Dz, c.Dz, alpha);
            // finale: the frames stop, but the winners keep flying forward while they cheer (the tunnel keeps
            // streaming past at the last speed)
            if (Ended) { _endDz += _speed * fdt; _dz += _endDz; }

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
                _ballsX.Visible = false;
                _pathDots.Multimesh.VisibleInstanceCount = 0;
                _pathRings.Multimesh.VisibleInstanceCount = 0;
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
            if (g.State == 3 || g.State < 0 || g.Ko) { g.Tag.Visible = false; continue; }
            g.Tag.Follow(_cam, g.Pos + new Vector3(0, Ended && _winners.Contains(g) ? 1.25f : 0.6f, 0), 6);
        }
        DeclutterTags(_tagList, t => Ended && _winners.Exists(w => w.Tag == t));

        // snow streaks rushing past
        _streak += fdt * (18 + _speed * 1.2f);
        while (_streak >= 1)
        {
            _streak -= 1;
            float a = Fx.Rand(0, Mathf.Tau), rr = _radius * Fx.Rand(0.3f, 1.25f);
            Fx.Emit(MgParticles.Shape.Dot, new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, -90), new Vector3(0, 0, _speed * 1.6f), Colors.White,
                Mathf.Min(4f, 110f / (_speed * 1.6f)), 0.12f, 0.14f, 0, 0, 0, 0.8f);
        }
        if (_bannerT > 0)
        {
            _bannerT -= fdt;
            float inn = Mg.EaseOutBack(Mathf.Clamp((_bannerLen - _bannerT) / 0.28f, 0, 1));
            _banner.PivotOffset = _banner.Size / 2;
            _banner.Scale = Vector2.One * (0.6f + 0.4f * inn);
            _banner.RotationDegrees = -3f + 1.5f * Mathf.Sin((float)Age * 5);
            _banner.Modulate = new Color(1, 1, 1, Mathf.Clamp(_bannerT / 0.3f, 0, 1));
            if (_bannerT <= 0 || Ended) { _banner.Visible = false; NextBanner(); }
        }
        _speedMat.SetShaderParameter("amount",
 Mathf.Clamp((_speed - 14f) / 30f, 0.12f, 1f) * Intro);

        if (Ended && _winners.Count > 0)
        {
            KeepClear(_cam, _winners.ConvertAll(w => w.Pos));
            _confettiT -= dt;
            if (_confettiT <= 0 && EndAge < 5)
            {
                _confettiT = 0.55;
                foreach (var w in _winners) Fx.Confetti(w.Pos + new Vector3(0, -0.5f, -1.5f), _winners.Count > 6 ? 12 : 40, 6f, 0.8f);
                Mg.Sfx("confetti", -4, 1, 0.4);
            }
        }
    }

    // ---------------------------------------------------------------- knock-out physics (view-side)

    /// <summary>The obstacle a glider just met, from the newest frame: contact normal (pointing from the obstacle to the
    /// glider, view space), closing speed (flock speed + the obstacle's own lateral speed), and whether it was a giant.</summary>
    private (Vector3 n, float closing, bool hard) Contact(Glider g, GlideFrame f)
    {
        Vector3 best = new(0, 0, 1);
        float bestD = float.MaxValue, lateral = 0;
        bool giant = false;
        if (f.Sw is not null)
        {
            foreach (var s in f.Sw)
            {
                if (Mathf.Abs(s.Z) > 4f) continue;
                if (s.K == 0 && s.G is not null)
                {
                    // a wall: pushed back off the paper, and sideways away from the gap edge it clipped
                    for (int k = 0; k + 2 < s.G.Length; k += 3)
                    {
                        var gc = new Vector2(s.G[k], s.G[k + 1]);
                        var off = new Vector2(g.Pos.X, g.Pos.Y) - gc;
                        float d = Mathf.Abs(off.Length() - s.G[k + 2]);
                        if (d < bestD) { bestD = d; var o = off.LengthSquared() > 1e-4f ? off.Normalized() : Vector2.Up; best = new Vector3(o.X * 0.45f, o.Y * 0.45f, 1f); giant = false; }
                    }
                }
                else if (s.B is not null)
                {
                    for (int k = 0; k + 2 < s.B.Length; k += 3)
                    {
                        var off = new Vector2(g.Pos.X - s.B[k], g.Pos.Y - s.B[k + 1]);
                        float d = off.Length() - s.B[k + 2];
                        if (d < bestD)
                        {
                            bestD = d;
                            var o = off.LengthSquared() > 1e-4f ? off.Normalized() : Vector2.Up;
                            best = new Vector3(o.X, o.Y, 0.55f);
                            giant = s.K == 2 && k == 0;
                        }
                    }
                }
                if (s.M is { Length: > 0 }) lateral = Mathf.Max(lateral, 2.5f);     // moving obstacles hit harder
            }
        }
        float closing = _speed + lateral;
        return (best.Normalized(), closing, giant || closing > 22f);
    }

    private List<GeometryInstance3D> MeshesOf(Glider g)
    {
        if (g.Meshes.Count == 0)
        {
            var stack = new Stack<Node>();
            stack.Push(g.Root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (n is GeometryInstance3D gi) g.Meshes.Add(gi);
                foreach (var ch in n.GetChildren()) stack.Push(ch);
            }
        }
        return g.Meshes;
    }

    /// <summary>Opacity of a glider (plane, avatar, outline): anything coming at the camera turns see-through so it never
    /// blocks the view of the others, and is gone before the near plane.</summary>
    private void SetAlpha(Glider g, float a)
    {
        if (Mathf.IsEqualApprox(a, g.Alpha)) return;
        g.Alpha = a;
        foreach (var m in MeshesOf(g)) if (IsInstanceValid(m)) m.Transparency = 1 - a;
    }

    private float CameraFade(Vector3 pos)
    {
        float toCam = _cam.GlobalPosition.DistanceTo(pos);
        float behind = pos.Z > 0.8f ? 0.3f : 1f;                     // closer to the camera than the flock plane
        return Mathf.Min(behind, Mathf.Clamp((toCam - 1.2f) / 2.5f, 0, 1));
    }

    private void StartWobble(Glider g, GlideFrame f)
    {
        if (g.Ko) return;
        var (n, closing, _) = Contact(g, f);
        g.Wob = 1;
        g.WobT = 0;
        g.WobDir = n * Mathf.Clamp(closing / 16f, 0.6f, 1.4f);
    }

    private void StartKo(Glider g, GlideFrame f)
    {
        if (g.Ko) return;
        var (n, closing, hard) = Contact(g, f);
        g.Ko = true;
        g.KoT = 0;
        Log.Info("mg", $"glide: knock-out player {g.Id} (closing {closing:0} m/s, hard={hard})");
        g.KoPos = g.Pos;
        // impulse along the contact normal by closing speed, a little pop up; then it falls behind the flock
        g.KoVel = n * (2f + 0.22f * closing) + new Vector3(0, 1.2f, 0);
        // off-centre hit: a wing-tip hit (sideways normal) rolls / yaws it, a nose hit (along z) pitches it over
        float side = new Vector2(n.X, n.Y).Length();
        g.KoAng = new Vector3(n.Z * (5f + 0.2f * closing) * (Fx.Rand(0, 1) < 0.5f ? 1 : -1), n.X * 3f, -Mathf.Sign(n.X == 0 ? 1 : n.X) * side * (7f + 0.25f * closing))
            + new Vector3(Fx.Rand(-1, 1), Fx.Rand(-1, 1), Fx.Rand(-1, 1));
        g.KoRot = g.Root.Basis.Orthonormalized();
        // the paper crumples on a hard impact; scraps and confetti burst off at the contact point
        g.Plane.Scale = hard ? new Vector3(0.6f, 1.25f, 0.8f) : new Vector3(0.86f, 1.05f, 0.95f);
        g.Plane.Rotation = hard ? new Vector3(0.25f, 0.2f, 0.35f) : new Vector3(0.08f, 0, 0.12f);
        var contact = g.Pos - n * 0.5f;
        var col = Mg.SlotColor(g.Seat);
        for (int i = 0; i < (N > 20 ? 5 : 9); i++)
            Fx.Emit(MgParticles.Shape.Confetti, contact, (n + Fx.RandDir() * 0.8f) * Fx.Rand(2, 5), i % 2 == 0 ? col : Colors.White, Fx.Rand(0.8f, 1.4f), 0.22f, 0.16f, 6f, 1.5f, Fx.Rand(-12, 12));
        Fx.Confetti(contact, N > 20 ? 10 : 20, 4f, 0.8f, 0.8f);
        g.Chibi.React(MgMood.Shock, 0.45f);
        g.Chibi.SetMood(MgMood.Dizzy, body: false);
        if (hard)
        {
            // flung off: the avatar flies its own short arc
            g.Flung = true;
            g.ChibiPos = g.Chibi.GlobalPosition;
            g.ChibiRot = g.Chibi.GlobalBasis.Orthonormalized();
            g.Chibi.TopLevel = true;
            g.Chibi.GlobalPosition = g.ChibiPos;
            g.ChibiVel = g.KoVel * 1.3f + new Vector3(0, 3f, 0);
            g.ChibiAng = new Vector3(Fx.Rand(-6, 6), Fx.Rand(-3, 3), Fx.Rand(-6, 6));
            g.Chibi.Base("fall");
        }
        g.Wob = 0;
    }

    private void EndKo(Glider g)
    {
        if (!g.Ko && !g.Flung && g.Alpha >= 1) return;
        g.Ko = false;
        if (g.Flung)
        {
            g.Flung = false;
            g.Chibi.TopLevel = false;
            g.Chibi.Position = new Vector3(0, 0.06f, 0.18f);
            g.Chibi.Rotation = new Vector3(0, Mathf.Pi, 0);
            g.Chibi.Scale = Vector3.One * 0.95f;
        }
        g.Plane.Scale = Vector3.One;
        g.Plane.Rotation = Vector3.Zero;
        SetAlpha(g, 1);
    }

    /// <summary>Paper plane without lift: gravity against strong air drag (light paper, low terminal speed), it drops behind
    /// and below the flock, the hit spin decays into a falling-leaf flutter; gone once out of the tunnel or past the camera.</summary>
    private void UpdateKo(Glider g, float dt)
    {
        g.KoT += dt;
        g.KoVel += new Vector3(0, -9.8f, 0) * dt;
        g.KoVel -= g.KoVel * Mathf.Min(1, 1.9f * dt);                            // terminal ≈ 5 m/s
        g.KoVel.Z += (0.75f * _speed - g.KoVel.Z) * Mathf.Min(1, 0.9f * dt);      // no thrust: the flock flies on
        float leaf = Mathf.Clamp(g.KoT - 0.35f, 0, 1);
        g.KoPos += g.KoVel * dt + new Vector3(Mathf.Cos(g.KoT * 4.6f) * 1.6f * leaf, 0, 0) * dt;
        g.KoAng *= 1 - Mathf.Min(1, 1.6f * dt);
        float w = g.KoAng.Length();
        if (w > 1e-3f) g.KoRot = (new Basis(g.KoAng / w, w * dt) * g.KoRot).Orthonormalized();
        var flutter = new Basis(Vector3.Back, 0.7f * leaf * Mathf.Sin(g.KoT * 4.6f)) * new Basis(Vector3.Right, -0.5f * leaf);
        g.Root.Basis = g.KoRot * flutter;
        g.Root.Position = g.KoPos;
        g.Pos = g.KoPos;
        if (g.Flung)
        {
            g.ChibiVel += new Vector3(0, -9.8f, 0) * dt;
            g.ChibiVel -= g.ChibiVel * Mathf.Min(1, 0.6f * dt);
            g.ChibiVel.Z += (0.75f * _speed - g.ChibiVel.Z) * Mathf.Min(1, 0.6f * dt);
            g.ChibiPos += g.ChibiVel * dt;
            float cw = g.ChibiAng.Length();
            if (cw > 1e-3f) g.ChibiRot = (new Basis(g.ChibiAng / cw, cw * dt) * g.ChibiRot).Orthonormalized();
            g.Chibi.GlobalTransform = new Transform3D(g.ChibiRot.Scaled(Vector3.One * 0.95f), g.ChibiPos);
        }
        // see-through toward the camera; fade out after the fall
        float a = CameraFade(g.KoPos);
        if (g.Flung) a = Mathf.Min(a, CameraFade(g.ChibiPos));
        a *= Mathf.Clamp((3.2f - g.KoT) / 0.5f, 0, 1);
        SetAlpha(g, Mathf.MoveToward(g.Alpha, a, dt / 0.15f));
        if (Fx.Rand(0, 1) < dt * 10 && g.Alpha > 0.3f)
            Fx.Emit(MgParticles.Shape.Puff, g.KoPos, Fx.RandDir() * 0.4f, new Color("DAD3EA"), 0.5f, 0.25f, 0.6f, 0, 1, 0, 0.5f * g.Alpha);
        bool gone = g.KoT > 3.5f || g.KoPos.Y < -_radius - 4f || g.Alpha <= 0.001f && g.KoT > 0.5f;
        if (gone) g.Root.Visible = false;
    }

    private void DrawGlider(Glider g, GlideBird p, GlideBird c, float alpha, double dt)
    {
        if (g.Lost) return;
        float fdt = (float)dt;
        int prevState = g.State;
        g.State = c.S;
        if (c.L != g.Lives) { g.Lives = c.L; g.Tag.SetPips(c.L); }
        if (g.Ko)
        {
            if (c.S is 0 or 1 && prevState is 3) { EndKo(g); }          // respawned (practice)
            else { UpdateKo(g, fdt); return; }
        }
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
            if (g.Wob > 0)
            {
                // non-fatal hit: knocked back along the contact normal, a wobble and a short spin, blended back to the
                // sim position within ≈ 0.3 s
                g.WobT += fdt;
                float back = Mathf.Exp(-10f * g.WobT), wob = Mathf.Exp(-5f * g.WobT);
                g.Root.Position = pos + g.WobDir * 0.9f * back;
                g.Root.Rotation += new Vector3(0.25f * wob * Mathf.Sin(g.WobT * 15f), 2.2f * wob * g.WobT, 0.55f * wob * Mathf.Sin(g.WobT * 18f));
                if (g.WobT > 0.9f) g.Wob = 0;
            }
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
                var col = Mg.SlotColor(g.Seat).Lightened(0.35f);
                Fx.Emit(MgParticles.Shape.Dot, pos + basis * new Vector3(-0.66f, 0.1f, 0.55f), new Vector3(0, 0, _speed * 0.5f), col, 0.35f, 0.11f, 0.02f, 0, 0, 0, 0.8f);
                Fx.Emit(MgParticles.Shape.Dot, pos + basis * new Vector3(0.66f, 0.1f, 0.55f), new Vector3(0, 0, _speed * 0.5f), col, 0.35f, 0.11f, 0.02f, 0, 0, 0, 0.8f);
            }
        }
    }

    private void DrawSwarms(GlideFrame c, float alpha, float dt)
    {
        var balls = _balls.Multimesh;
        var depth = _depth.Multimesh;
        int nb = 0, nd = 0, np = 0, nr = 0;
        var pdots = _pathDots.Multimesh;
        var prings = _pathRings.Multimesh;
        foreach (var w in _walls) w.Node.SetMeta("live", false);
        // swarms that left the frame while still fading: ghosts finish the fade at their last motion
        _curIds.Clear();
        if (c.Sw is not null) foreach (var s in c.Sw) _curIds.Add(s.Id);
        foreach (var kv in _lastSw)
            if (!_curIds.Contains(kv.Key) && kv.Value.z > -FadeSpan) _ghosts.Add(kv.Value);
        _lastSw.Clear();
        for (int gi = _ghosts.Count - 1; gi >= 0; gi--)
        {
            var gh = _ghosts[gi];
            gh.z -= _speed * dt;
            if (gh.z <= -FadeSpan || Ended) { _ghosts.RemoveAt(gi); continue; }
            _ghosts[gi] = gh;
            One(gh.s, gh.z, -1);
        }
        if (c.Sw is not null)
        {
            foreach (var s0 in c.Sw)
            {
                int pi0 = _swIdx.TryGetValue(s0.Id, out int ix) ? ix : -1;
                float pz = pi0 >= 0 && _prev!.Sw is not null ? _prev.Sw[pi0].Z : s0.Z + _speed * (c.T - _prev!.T) / 60f;
                float z0 = Mathf.Lerp(pz, s0.Z, alpha);
                _lastSw[s0.Id] = (s0, z0);
                One(s0, z0, pi0);
            }
        }
        void One(GlideSwarm s, float z, int pi)
        {
            {
                // fades out quickly once it has passed the flock (z 0 → −FadeSpan, ≈ 0.25 s at 16 m/s), never pops;
                // dithered per-instance / per-wall uniform, so 36 players cost nothing extra
                float fade = z >= 0 ? 1f : Mathf.Clamp(1 + z / FadeSpan, 0, 1);
                fade = fade * fade * (3 - 2 * fade);
                float xray = 1 - Mathf.SmoothStep(12f, 26f, z);           // see-through copy only when it is close to the flock
                // moving obstacles: gaps and balls are interpolated between the two frames; anything that moves leaves a trail
                float[]? pG = pi >= 0 && _prev!.Sw is not null && pi < _prev.Sw.Length && _prev.Sw[pi].Id == s.Id ? _prev.Sw[pi].G : null;
                float[]? pB = pi >= 0 && _prev!.Sw is not null && pi < _prev.Sw.Length && _prev.Sw[pi].Id == s.Id ? _prev.Sw[pi].B : null;
                float a1 = Mathf.Min(alpha, 1), perSec = 60f / Math.Max(1, c.T - _prev!.T);
                bool trails = z < 46 && z > 0 && dt > 0;
                if (z < 0.4f && _passed.Add(s.Id)) Mg.Sfx("glider_whoosh", -7, 1f + Fx.Rand(-0.1f, 0.1f), 0.15);
                if (nd < MaxDepthRings && fade > 0 && z > 0)
                {
                    float rr = _radius * 1.0f;
                    depth.SetInstanceTransform(nd, new Transform3D(Basis.FromScale(new Vector3(rr, rr, 2.2f)), new Vector3(0, 0, -z)));
                    depth.SetInstanceColor(nd, Mg.Lin(s.K == 0 ? Mg.Gold : s.K == 2 ? Mg.Red : Mg.Tangerine));
                    nd++;
                }
                if (s.M is { Length: > 0 })
                {
                    if (_seenSwarms.Add(s.Id)) Announce(s.M);
                    if (z > 3 && z < 62 && s.Ta > s.Ag)
                    {
                        float show = Mathf.Clamp((62 - z) / 10f, 0, 1) * Mathf.Clamp((z - 3) / 4f, 0, 1);
                        float[]? src = s.K == 0 ? s.G0 : s.B0;
                        float[]? now = s.K == 0 ? s.G : s.B;
                        int n = src is null || now is null ? 0 : Math.Min(src.Length, now.Length) / 3;
                        if (s.K != 0) n = Math.Min(n, s.K == 2 ? 1 : 0);        // balls: only the giant gets a path
                        var plin = Mg.Lin(s.K == 0 ? Mg.Gold : new Color("FFE9A8"));
                        for (int k = 0; k < n; k++)
                        {
                            var b0 = new Vector3(src![k * 3], src[k * 3 + 1], src[k * 3 + 2]);
                            Vector3 end = EvalMotion(s, b0, k, s.Ta);
                            var here = new Vector2(now![k * 3], now[k * 3 + 1]);
                            if ((new Vector2(end.X, end.Y) - here).LengthSquared() < 0.09f) continue;     // (almost) there already
                            for (int i = 1; i <= PathSteps && np < MaxPathDots; i++)
                            {
                                float f = i / (float)(PathSteps + 1);
                                Vector3 p = EvalMotion(s, b0, k, Mathf.Lerp(s.Ag, s.Ta, f));
                                float march = 0.75f + 0.25f * Mathf.Sin((float)Age * 9 - i * 0.9f);
                                pdots.SetInstanceTransform(np, Mg.Xf(new Vector3(p.X, p.Y, -z + 0.06f), (0.2f + 0.2f * f) * (s.K == 0 ? 1 : 1.6f)));
                                pdots.SetInstanceColor(np, new Color(plin.R, plin.G, plin.B, show * march));
                                np++;
                            }
                            if (nr < MaxPathRings)
                            {
                                float pulse = 1 + 0.05f * Mathf.Sin((float)Age * 7);
                                prings.SetInstanceTransform(nr, Mg.Xf(new Vector3(end.X, end.Y, -z + 0.07f), 2 * end.Z * pulse));
                                prings.SetInstanceColor(nr, new Color(1, 1, 1, show * 0.9f));
                                nr++;
                            }
                        }
                    }
                }
                if (s.K == 0)
                {
                    var wall = WallFor(s.Id);
                    wall.Node.SetMeta("live", true);
                    wall.Node.Position = new Vector3(0, 0, -z);
                    wall.Mat.SetShaderParameter("radius", _radius);
                    wall.Mat.SetShaderParameter("fade", fade);
                    wall.MatX.SetShaderParameter("radius", _radius);
                    wall.MatX.SetShaderParameter("fade", fade);
                    wall.MatX.SetShaderParameter("xr", xray);
                    int gc = Math.Min(8, (s.G?.Length ?? 0) / 3);
                    bool gapsSame = pG is not null && s.G is not null && pG.Length == s.G.Length;
                    bool moved = false;
                    var arr = wall.Gaps;
                    for (int k = 0; k < gc; k++)
                    {
                        var cur = new Vector3(s.G![k * 3], s.G[k * 3 + 1], s.G[k * 3 + 2]);
                        var g0 = gapsSame ? new Vector3(pG![k * 3], pG[k * 3 + 1], pG[k * 3 + 2]) : cur;
                        var v = g0.Lerp(cur, a1);
                        if (v != arr[k]) { arr[k] = v; moved = true; }
                        Vector2 vel = new Vector2(cur.X - g0.X, cur.Y - g0.Y) * perSec;
                        if (trails && vel.LengthSquared() > 0.36f && Fx.Rand(0, 1) < dt * 24)
                        {
                            // sparkles off the trailing rim + a bright one ahead: shows where the gap is heading
                            Vector2 dir = vel.Normalized();
                            Fx.Emit(MgParticles.Shape.Sparkle, new Vector3(v.X - dir.X * v.Z, v.Y - dir.Y * v.Z, -z), new Vector3(-vel.X * 0.3f, -vel.Y * 0.3f, 0), Mg.Gold, 0.45f, 0.38f, 0.05f);
                            Fx.Emit(MgParticles.Shape.Dot, new Vector3(v.X + dir.X * (v.Z + 0.5f), v.Y + dir.Y * (v.Z + 0.5f), -z), new Vector3(vel.X, vel.Y, 0), Colors.White, 0.3f, 0.2f, 0.04f, 0, 0, 0, 0.9f);
                        }
                    }
                    if (moved || wall.GapCount != gc)
                    {
                        wall.GapCount = gc;
                        wall.Mat.SetShaderParameter("gap_count", gc);
                        wall.Mat.SetShaderParameter("gaps", arr);
                        wall.MatX.SetShaderParameter("gap_count", gc);
                        wall.MatX.SetShaderParameter("gaps", arr);
                    }
                    if (wall.SwarmId != s.Id || wall.Node.GetMeta("set", false).AsBool() == false)
                    {
                        wall.SwarmId = s.Id;
                        wall.Node.SetMeta("set", true);
                        var (pa, pb, rb) = (s.Id % 3) switch
                        {
                            0 => (Mg.Red, Mg.Berry, Mg.Gold),
                            1 => (Mg.Pine, Mg.DeepPine, Mg.Red),
                            _ => (Mg.Grape, new Color("6A3FD6"), Mg.Gold),
                        };
                        wall.Mat.SetShaderParameter("paper", pa);
                        wall.Mat.SetShaderParameter("paper2", pb);
                        wall.Mat.SetShaderParameter("ribbon", rb);
                        wall.MatX.SetShaderParameter("paper", pa);
                        wall.MatX.SetShaderParameter("paper2", pb);
                        wall.MatX.SetShaderParameter("ribbon", rb);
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
                        if (pB is not null && pB.Length == s.B.Length)
                        {
                            float px = pB[k * 3], py = pB[k * 3 + 1];
                            Vector2 vel = new Vector2(bx - px, by - py) * perSec;
                            bx = Mathf.Lerp(px, bx, a1); by = Mathf.Lerp(py, by, a1); br = Mathf.Lerp(pB[k * 3 + 2], br, a1);
                            if (trails && vel.LengthSquared() > 0.36f && Fx.Rand(0, 1) < dt * (giant ? 30 : 12))
                                Fx.Emit(MgParticles.Shape.Dot, new Vector3(bx, by, -z) + Fx.RandDir() * br * 0.5f, new Vector3(-vel.X * 0.2f, -vel.Y * 0.2f, 0),
                                    (giant ? Mg.Tangerine : WarmColor(s.Id * 31 + k)).Lightened(0.4f), 0.4f, br * 0.7f, br * 0.1f, 0, 0, 0, 0.55f);
                        }
                        float spin = (float)Age * (giant ? 0.5f : 1.2f) + k;
                        var basis = new Basis(new Vector3(0.3f, 1, 0.2f).Normalized(), spin).Scaled(new Vector3(br, br, br));
                        balls.SetInstanceTransform(nb, new Transform3D(basis, new Vector3(bx, by, -z)));
                        Color col = giant ? Mg.Tangerine : WarmColor(s.Id * 31 + k);
                        var lin = Mg.Lin(col);
                        balls.SetInstanceColor(nb, new Color(lin.R, lin.G, lin.B, fade));
                        balls.SetInstanceCustomData(nb, new Color(giant ? 1 : 0, xray, 0, 0));
                        nb++;
                    }
                }
            }
        }
        balls.VisibleInstanceCount = nb;
        pdots.VisibleInstanceCount = np;
        prings.VisibleInstanceCount = nr;
        _ballsX.Visible = nb > 0;
        depth.VisibleInstanceCount = nd;
        foreach (var w in _walls)
            if (!w.Node.GetMeta("live", false).AsBool()) { w.Node.Visible = false; w.SwarmId = -1; w.Node.SetMeta("set", false); }
        if (_passed.Count > 64) _passed.Clear();
    }

    /// <summary>Position (x, y) and radius (z) of element <paramref name="k"/> of a swarm at swarm age <paramref name="tau"/>:
    /// the motion formulas of PROTOCOL "Minigame frames" (glide), applied in order, then clamped into the tunnel.</summary>
    private Vector3 EvalMotion(GlideSwarm s, Vector3 b0, int k, float tau)
    {
        Vector2 p = new(b0.X, b0.Y), bas = p;
        float r = b0.Z;
        float e = Mg.Smooth(s.Ta > 0 ? tau / s.Ta : 1);
        bool giantBall = s.K == 2 && k == 0;
        static Vector2 Rot(Vector2 v, float a) => new(v.X * Mathf.Cos(a) - v.Y * Mathf.Sin(a), v.X * Mathf.Sin(a) + v.Y * Mathf.Cos(a));
        static float Tri(float a) => 2f / Mathf.Pi * Mathf.Asin(Mathf.Sin(a));
        foreach (var m in s.M)
        {
            bool giantOnly = m.P is "weave" or "seek";
            if (s.K == 2 && giantOnly != giantBall) continue;
            float th = m.W * tau + m.Ph;
            Vector2 dir = new(Mathf.Cos(m.D), Mathf.Sin(m.D)), c = new(m.Cx, m.Cy);
            switch (m.P)
            {
                case "slideH": p.X += m.A * Mathf.Sin(th); break;
                case "bobV": p.Y += m.A * Mathf.Sin(th); break;
                case "diagonal": p += dir * m.A * Mathf.Sin(th); break;
                case "zigzag": p += dir * m.A * Tri(th); break;
                case "pulse": r *= 1 + m.A * Mathf.Sin(th); break;
                case "orbit": p += m.A * new Vector2(Mathf.Cos(th), Mathf.Sin(th)); break;
                case "windmill": p = c + Rot(p - c, th); break;
                case "pendulum": p = c + Rot(p - c, m.A * Mathf.Sin(th)); break;
                case "spiralIn": case "spiralOut": p = c + Rot(p - c, th) * (m.A + (m.B - m.A) * e); break;
                case "figure8": p += Rot(new Vector2(Mathf.Sin(th), 0.5f * Mathf.Sin(2 * th)), m.D) * m.A; break;
                case "swirl": p += m.A * new Vector2(Mathf.Cos(th + 1.7f * k), Mathf.Sin(th + 1.7f * k)); break;
                case "bounce": p += new Vector2(m.A * Tri(th), m.B * Tri(1.37f * th + 1)); break;
                case "pincers": p.X += Mathf.Sign(bas.X) * m.A * (1 - e); break;
                case "split": p += dir * Mathf.Sign(bas.Dot(dir)) * m.A * (0.5f - 0.5f * Mathf.Cos(th)); break;
                case "weave": p += new Vector2(m.A * Mathf.Sin(th), m.B * Mathf.Sin(0.7f * th + 1)); break;
                case "seek":
                {
                    Vector2 to = c - bas;
                    float dist = to.Length();
                    p = dist < 1e-4f ? c : bas + to / dist * Mathf.Min(dist, m.W * tau);
                    break;
                }
            }
        }
        float limit = s.K == 0 ? Mathf.Max(0, _radius - 0.6f * r) : _radius;
        if (p.Length() > limit) p = p.Normalized() * limit;
        return new Vector3(p.X, p.Y, r);
    }

    /// <summary>A playful banner the first time a motion pattern shows up in this run.</summary>
    private readonly Queue<string> _bannerQueue = new();

    /// <summary>
    /// Every new motion pattern gets its own banner the first time it appears in a round. Banners never replace
    /// each other: new ones wait in a queue and play one after another (shorter while others are waiting).
    /// </summary>
    private void Announce(GlideMove[] moves)
    {
        foreach (var m in moves)
        {
            string key = m.P is "spiralIn" or "spiralOut" ? "spiral" : m.P ?? "";
            if (key.Length == 0 || !_seenPatterns.Add(key)) continue;
            // texts: game/i18n/*.json, block "mgScenes.glide" (one key per pattern; unknown patterns get no banner)
            string id = "mgScenes.glide." + key;
            if (I18n.Has(id)) _bannerQueue.Enqueue(I18n.T(id));
        }
        NextBanner();
    }

    private void NextBanner()
    {
        if (_bannerT > 0 || Ended || _bannerQueue.Count == 0) return;
        _banner.Text = _bannerQueue.Dequeue();
        _banner.Visible = true;
        _bannerT = _bannerQueue.Count > 0 ? 1.7f : 2.4f;
        _bannerLen = _bannerT;
        Mg.Sfx("wave_start", -6, 1.15f, 1.0);
    }

    private float _bannerLen = 2.4f;

    private static Color WarmColor(int seed)
 => (((seed % 5) + 5) % 5) switch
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
        var matX = new ShaderMaterial { Shader = Mg.Xray("glide_wall"), RenderPriority = 19 };
        var nodeX = new MeshInstance3D { Name = "Xray", Mesh = node.Mesh, MaterialOverride = matX, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = node.CustomAabb };
        node.AddChild(nodeX);
        var wall = new Wall { Node = node, Mat = mat, MatX = matX, NodeX = nodeX, SwarmId = swarmId };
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
            // finale: swing round to the front of the winners (who keep facing the way they fly) as they cheer
            yaw = Mathf.Lerp(yaw, Mathf.DegToRad(165), e);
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
