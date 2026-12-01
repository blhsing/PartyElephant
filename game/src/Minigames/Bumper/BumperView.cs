using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Bumper Bash 碰碰大亂鬥: a frozen pond rink on a toy lake. Every player rolls inside a translucent capsule ball
/// in the slot colour + pattern; the ice sheet shrinks (the band that breaks off next cracks and pulses, shards
/// drop into the water), dashes leave star trails, hard hits spark, knocked-off balls splash.
/// Sim → Godot: (x, y, z) → (x, y, −z) so that stick-up is away from the camera and stick-right is screen-right.
/// </summary>
[MinigameView("bumper")]
public partial class BumperView : MgView
{
    private const float BallR = BumperBash.BallRadius;
    private const float WaterY = -0.75f;
    private const float IceY = 0.04f;           // just above the ice top (y 0): ground rings lie here
    private const float PopBig = 0.5f;          // apex (m) from which a pop gets the full "whoa" (puff, trail, sound, face)
    private const float ShardStep = 0.6f;

    private sealed class Ball
    {
        public int Id, Slot, Seat, State = -1;
        public Node3D Root = null!;
        public MeshInstance3D Shell = null!;
        public MgChibi Chibi = null!;
        public MgNameTag Tag = null!;
        public Vector3 Pos, Vel;
        public float Glow, Dash, Fade = 1;
        // charge-up dash: smoothed charge 0..1, peak since the last release, power of the last dash 0..1
        public float Charge, ChargeTarget, Peak, Power = 0.5f, FullT;
        // pop-ups: apex of the current pop (m), landing squash spring (amplitude, time)
        public float PopApex, SquashA, SquashT;
        public bool Whee;           // the "WHEE!" for a launch over the rim was shown for this flight
        // floating in the lake after a knock-out (view-side buoyancy)
        public bool Floating;
        public bool OnShore;
        public float LastY;
        public float FloatT, FloatY, FloatVy, FloatSpin, FloatWake;
        public Vector3 FloatXZ, FloatVel;
        public bool HasCharge, Full;
        public bool Splashed, Seen, Lost;
        public float Yaw;
    }

    private struct Shard
    {
        public Vector3 Pos, Vel, Axis;
        public float Angle, Spin, Scale, FloatT;
        public bool Alive, Float, OnSnow;
    }

    private readonly Dictionary<int, Ball> _balls = new();
    private readonly List<Ball> _order = new();
    private BumperFrame? _prev, _cur;
    private Camera3D _cam = null!;
    protected override Camera3D? SharedCamera => _cam;
    private ShaderMaterial _iceMat = null!, _waterMat = null!;
    private MeshInstance3D _wall = null!;
    private MgPop _pop = null!;
    private MultiMeshInstance3D _shadows = null!, _rings = null!, _auras = null!, _posts = null!, _shardsMm = null!;
    private readonly Shard[] _shards = new Shard[220];
    private float _r0, _radius, _camR, _rate, _lastStepR = -1;
    private bool _warned;
    private Vector3 _camFocus, _camCen;
    private double _confettiT;
    private readonly List<Ball> _winners = new();

    protected override int ParticleCapacity => 1500;

    protected override void Build()
    {
        _r0 = BumperBash.StartRadius(N);
        _radius = _camR = _r0;
        Mg.Music("bumper");

        AddChild(Mg.SkyDome(400, Mg.Mat("mg_sky", ("horizon", -0.05f))));

        // water
        _waterMat = Mg.Mat("bumper_water", ("hole_radius", _r0));
        AddChild(new MeshInstance3D
        {
            Name = "Water",
            Mesh = new PlaneMesh { Size = new Vector2(600, 600) },
            MaterialOverride = _waterMat,
            Position = new Vector3(0, WaterY, 0),
        });

        // ice sheet + its side wall
        _iceMat = Mg.Mat("bumper_ice", ("radius", _r0), ("radius_next", _r0), ("radius0", _r0));
        var disc = new MgMesh().Cyl(_r0 + 0.05f, _r0 + 0.05f, 0.02f, new Vector3(0, -0.01f, 0), Colors.White, 96).Build();
        AddChild(new MeshInstance3D { Name = "Ice", Mesh = disc, MaterialOverride = _iceMat });
        var wallMesh = new MgMesh().Lathe([new Vector2(0.86f, WaterY - 0.3f), new Vector2(0.97f, WaterY + 0.1f), new Vector2(1f, -0.12f), new Vector2(1f, 0f)],
            Vector3.Zero, Mg.IceLight, 72, [new Color("4F9BE0"), new Color("6FB8F2"), Mg.IceLight, Mg.Frost]);
        _wall = wallMesh.Instance(Mg.Toon(), "IceWall");
        AddChild(_wall);

        BuildShore();

        // edge posts (candy bumpers riding the rim)
        var post = new MgMesh();
        for (int k = 0; k < 4; k++) post.Cyl(0.13f, 0.13f, 0.14f, new Vector3(0, 0.07f + k * 0.14f, 0), k % 2 == 0 ? Mg.Red : Mg.Snow, 10);
        post.Sphere(0.17f, new Vector3(0, 0.66f, 0), Mg.Gold, null, 10);
        _posts = Mg.Multi(post.Build(), 48, Mg.Toon(null, 0.02f), "Posts");
        AddChild(_posts);

        // shards
        var shard = new MgMesh();
        shard.Add(new PrismMesh { Size = new Vector3(0.7f, 0.5f, 0.3f), LeftToRight = 0.3f }, new Transform3D(Basis.Identity, Vector3.Zero), Mg.Frost);
        _shardsMm = Mg.Multi(shard.Build(), _shards.Length, Mg.Toon(new Color("BFE6FF")), "Shards");
        AddChild(_shardsMm);

        // blob shadows + slot rings
        _shadows = Mg.Multi(Mg.GroundQuad(), N, Mg.Flat(new Color(Mg.Ink, 0.38f), soft: 0.6f), "Shadows");
        _rings = Mg.Multi(Mg.GroundQuad(), N, Mg.Flat(null, soft: 0.08f, ring: 0.72f), "Rings");
        AddChild(_shadows);
        AddChild(_rings);
        // charge-up auras (billboard halos, one per ball)
        var auraMat = Mg.Mat("bumper_aura");
        auraMat.RenderPriority = 10;     // after the translucent shells (same centre, so sorting alone is a coin toss)
        _auras = Mg.Multi(new QuadMesh { Size = Vector2.One }, N, auraMat, "Auras");
        for (int i = 0; i < N; i++) _auras.Multimesh.SetInstanceTransform(i, Mg.Hidden);
        AddChild(_auras);
        _pop = new MgPop { MaxLive = 3 };
        Hud2D.AddChild(_pop);

        var shellMesh = new SphereMesh { Radius = BallR, Height = BallR * 2, RadialSegments = N > 20 ? 20 : 28, Rings = N > 20 ? 10 : 14 };
        var shellMat = Mg.Mat("bumper_ball");
        for (int i = 0; i < N; i++)
        {
            var p = Participants[i];
            int seat = Seat(i);
            var b = new Ball { Id = p.Id, Slot = i, Seat = seat };
            b.Root = new Node3D { Name = "Ball" + i };
            AddChild(b.Root);
            b.Chibi = MgChibi.Create(p.AvatarId, seat, N > 16 ? 1.6f : 1.3f, emotes: N <= 16);
            b.Chibi.Scale = Vector3.One * 0.98f;
            b.Chibi.Position = new Vector3(0, -BallR + 0.07f, 0);
            b.Root.AddChild(b.Chibi);
            b.Chibi.Base("idle");
            b.Chibi.Play("idle");
            b.Chibi.Desync(Mg.Hash(i * 7 + 1));
            b.Shell = new MeshInstance3D { Mesh = shellMesh, MaterialOverride = shellMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            b.Shell.SetInstanceShaderParameter("color", Mg.SlotColor(seat));
            b.Shell.SetInstanceShaderParameter("color2", Mg.SlotColor2(seat));
            b.Shell.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(seat));
            b.Root.AddChild(b.Shell);
            b.Tag = AddTag(seat, p.Id);
            b.Tag.Visible = false;
            // start spread on a circle until the first frame arrives
            float a = Mathf.Tau * i / Math.Max(1, N);
            b.Pos = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * _r0 * 0.6f + new Vector3(0, BallR, 0);
            b.Root.Position = b.Pos;
            _balls[p.Id] = b;
            _order.Add(b);
            _rings.Multimesh.SetInstanceColor(i, Mg.Lin(Mg.SlotColor(seat)));
        }

        AddChild(Fx);
        _cam = new Camera3D { Name = "Camera", Fov = 35, Near = 0.5f, Far = 900, Current = true };
        AddChild(_cam);
        UpdateCamera(0.016, true);
    }

    private void BuildShore()
    {
        float rs = _r0 + 2.4f;
        var snow = new MgMesh();
        snow.Lathe([new Vector2(rs, WaterY - 0.5f), new Vector2(rs + 0.5f, 0.1f), new Vector2(rs + 2.2f, 0.5f), new Vector2(rs + 7f, 0.8f), new Vector2(rs + 16f, 0.4f), new Vector2(rs + 30f, -1.2f)],
            Vector3.Zero, Mg.Frost, 64, [new Color("A9D2F2"), new Color("D6E9FB"), Mg.Frost, new Color("DCEBFA"), new Color("CFE3F8"), new Color("BBD6F1")], flip: true);
        AddChild(snow.Instance(Mg.Toon(), "Shore"));

        var deco = new MgMesh();
        var bulbs = new List<(Vector3 pos, Color col)>();
        int trees = 18 + N / 2;
        for (int k = 0; k < trees; k++)
        {
            float a = Mathf.Tau * (k + Mg.Hash(k * 3) * 0.6f) / trees;
            float rr = rs + 3.2f + Mg.Hash(k * 5 + 2) * 6f;
            float h = 2.6f + Mg.Hash(k * 11 + 1) * 2.4f;
            var pos = new Vector3(Mathf.Cos(a) * rr, 0.6f, Mathf.Sin(a) * rr);
            deco.Pine(pos, h, h * 0.36f, k % 3 == 0 ? Mg.DeepPine : Mg.Pine);
            for (int j = 0; j < 4; j++)
            {
                float ba = Mg.Hash(k * 31 + j) * Mathf.Tau, by = 0.25f + 0.18f * j;
                float br = h * 0.36f * (1 - by) * 0.85f;
                bulbs.Add((pos + new Vector3(Mathf.Cos(ba) * br, h * by + 0.2f, Mathf.Sin(ba) * br), Mg.Party[(k + j) % 7]));
            }
        }
        int canes = 12 + N / 3;
        for (int k = 0; k < canes; k++)
        {
            float a = Mathf.Tau * (k + 0.5f) / canes;
            var pos = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (rs + 1.1f) + new Vector3(0, 0.25f, 0);
            deco.CandyCane(pos, 1.5f, 0.11f, Mathf.RadToDeg(-a) + 90);
            // string lights between canes
            for (int j = 1; j < 6; j++)
            {
                float aj = a + Mathf.Tau / canes * j / 6f;
                float sag = Mathf.Sin(j / 6f * Mathf.Pi) * 0.35f;
                bulbs.Add((new Vector3(Mathf.Cos(aj), 0, Mathf.Sin(aj)) * (rs + 1.1f) + new Vector3(0, 1.75f - sag, 0), Mg.Party[(k * 5 + j) % 7]));
            }
        }
        for (int k = 0; k < 10; k++)
        {
            float a = Mathf.Tau * (k + 0.3f) / 10 + 0.2f;
            float rr = rs + 2.0f + Mg.Hash(k * 17) * 1.5f;
            float s = 0.6f + Mg.Hash(k * 13 + 4) * 0.5f;
            deco.Gift(new Vector3(Mathf.Cos(a) * rr, 0.48f, Mathf.Sin(a) * rr), new Vector3(s, s * 0.8f, s), Mg.Party[k % 6], k % 2 == 0 ? Mg.Gold : Mg.Snow, k * 37);
        }
        for (int k = 0; k < 3; k++)
        {
            float a = Mathf.Tau * k / 3 + 0.9f;
            var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (rs + 2.6f) + new Vector3(0, 0.5f, 0);
            deco.Sphere(0.55f, p + new Vector3(0, 0.45f, 0), Mg.Snow).Sphere(0.4f, p + new Vector3(0, 1.15f, 0), Mg.Snow).Sphere(0.3f, p + new Vector3(0, 1.7f, 0), Mg.Snow);
            var toC = -new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            deco.Cyl(0.0f, 0.07f, 0.3f, p + new Vector3(0, 1.7f, 0) + toC * 0.38f, Mg.Tangerine, 8, new Vector3(90, Mathf.RadToDeg(Mathf.Atan2(toC.X, toC.Z)), 0));
            deco.Cyl(0.2f, 0.22f, 0.3f, p + new Vector3(0, 2.1f, 0), Mg.Red, 10).Cyl(0.32f, 0.32f, 0.05f, p + new Vector3(0, 1.96f, 0), Mg.Berry, 10);
        }
        AddChild(deco.Instance(Mg.Toon(null, 0.03f), "Deco"));

        var bulbMm = Mg.Multi(new SphereMesh { Radius = 0.11f, Height = 0.22f, RadialSegments = 8, Rings = 4 }, bulbs.Count, Mg.Mat("mg_toon", ("twinkle", 1f), ("shade_value", 1f)), "Bulbs");
        for (int k = 0; k < bulbs.Count; k++)
        {
            bulbMm.Multimesh.SetInstanceTransform(k, new Transform3D(Basis.Identity, bulbs[k].pos));
            bulbMm.Multimesh.SetInstanceColor(k, Mg.Lin(bulbs[k].col));
        }
        AddChild(bulbMm);
    }

    protected override void OnSimFrame(JsonElement frame)
    {
        var f = Frame<BumperFrame>(frame);
        if (f is null || f.B is null) return;
        if (Clock.OnFrame(f.T)) { _prev = _cur ?? f; _cur = f; ReadCharges(frame); }
        foreach (var e in Events.Take(f.Ev)) OnEvent(e, f);
    }

    /// <summary>Charge-up dash (PLAN §4): per-ball charge 0..1, read from the raw frame so the view works with and
    /// without the field (older sims send none: then the dash looks like a medium one).</summary>
    private void ReadCharges(JsonElement frame)
    {
        if (!frame.TryGetProperty("b", out var arr) || arr.ValueKind != JsonValueKind.Array) return;
        foreach (var e in arr.EnumerateArray())
        {
            if (!e.TryGetProperty("id", out var idv) || !idv.TryGetInt32(out int id) || !_balls.TryGetValue(id, out var b)) continue;
            JsonElement cv = default;
            bool has = e.TryGetProperty(ChargeKey, out cv) || e.TryGetProperty("ch", out cv) || e.TryGetProperty("charge", out cv);
            if (!has || cv.ValueKind != JsonValueKind.Number) continue;
            b.HasCharge = true;
            b.ChargeTarget = Mathf.Clamp(cv.GetSingle(), 0, 1);
            if (b.ChargeTarget > 0 && !_chargeLogged) { _chargeLogged = true; Log.Info("mg", $"bumper: first charge seen (player {id}, {b.ChargeTarget:0.00})"); }
            if (b.ChargeTarget > b.Peak) b.Peak = b.ChargeTarget;
        }
    }
    /// <summary>A bump at <paramref name="contact"/> (between the two balls), strength 0..1: a flat shockwave lying ON
    /// the ice (never clipped by it), a white flash + star / spark burst at contact height (sprites are pulled in
    /// front of the floor by the particle shader) and a comic pop in screen space. Everything grows with the strength.</summary>
    private void Bump(Vector3 contact, float k, int seat)
    {
        var g = new Vector3(contact.X, IceY, contact.Z);
        var h = new Vector3(contact.X, Mathf.Max(BallR, contact.Y), contact.Z);
        Fx.Emit(MgParticles.Shape.GroundRing, g, Vector3.Zero, Colors.White, 0.3f + 0.15f * k, 0.8f, 2.4f + 3.6f * k, alpha: 0.9f);
        if (k > 0.45f) Fx.Emit(MgParticles.Shape.GroundRing, g, Vector3.Zero, Mg.SlotColor(seat).Lightened(0.2f), 0.45f, 0.6f, 3.0f + 4f * k, alpha: 0.75f);
        Fx.Emit(MgParticles.Shape.Sparkle, h, Vector3.Zero, Colors.White, 0.16f + 0.06f * k, 0.5f, 1.4f + 1.4f * k);
        int stars = (N > 20 ? 3 : 4) + (int)(k * 4);
        for (int i = 0; i < stars; i++)
        {
            var d = Fx.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.8f + 0.25f;
            Fx.Emit(MgParticles.Shape.Star, h, d * Fx.Rand(2.4f, 4.2f) * (1 + 0.4f * k), Mg.Gold, Fx.Rand(0.45f, 0.75f), 0.32f + 0.12f * k, 0.08f, 6f, 1.5f, Fx.Rand(-8, 8));
        }
        if (k > 0.3f) Fx.Sparks(h, Mg.Gold, (N > 20 ? 3 : 6) + (int)(k * 4), 3f + 4f * k, 0.15f, 0.45f);

        // small comic pop, only for the strongest hits (top quarter / charged dashes) and never with more than 16
        // players on the rink (there the ground shockwave + sparks carry it). About one ball wide, lifted well above
        // the two balls so it does not sit on an avatar; the MgPop control caps how many show at once.
        if (k < 0.75f || N > 16) return;
        var at3 = new Vector3(contact.X, BallR * 4.2f, contact.Z);
        if (_cam.IsPositionBehind(at3)) return;
        var sc = ScreenCam;
        Vector2 k2 = Hud2D.Size / sc.GetViewport().GetVisibleRect().Size;
        Vector2 at = sc.UnprojectPosition(at3) * k2;
        float ballPx = (sc.UnprojectPosition(at3 + sc.GlobalBasis.X * (2 * BallR)) * k2 - at).Length();
        _pop.Show(at, I18n.T("mgScenes.bumper.bonk"), Mathf.Clamp(ballPx / MgPop.BaseWidth, 0.25f, 0.9f), k > 0.9f ? Mg.Red : Mg.Gold);
    }

    /// <summary>Friction pop-up (apex in m). Pops are frequent and mostly tiny hops: every pop gets a subtle cue (a faint
    /// dust ring on the ice); only from <see cref="PopBig"/> up a puff, a sparkle trail while airborne, a "boing" and a
    /// surprised face. Logged from 0.3 m so test runs can find them in the screenshots.</summary>
    private void OnPop(Ball b, float apex)
    {
        b.PopApex = apex;
        var g = new Vector3(b.Pos.X, IceY, b.Pos.Z);
        Fx.Emit(MgParticles.Shape.GroundRing, g, Vector3.Zero, Colors.White, 0.25f, 0.9f, 1.6f + 1.5f * Mathf.Min(apex, 1), alpha: 0.45f + 0.3f * Mathf.Min(apex, 1));
        if (apex < PopBig) return;
        Fx.Puff(new Vector3(b.Pos.X, 0.15f, b.Pos.Z), 0.6f + 0.5f * Mathf.Min(apex, 1), N > 20 ? 3 : 6, new Color("F2FBFF"));
        Mg.Sfx("boing", N > 16 ? -8 : -4, 1.15f - 0.2f * Mathf.Min(apex, 1), 0.12);
        b.Chibi.React(MgMood.Shock, 0.5f + 0.5f * Mathf.Min(apex, 1));
        Log.Info("mg", $"bumper: pop player {b.Id} apex {apex:0.00} m");
    }

    /// <summary>Landing: squash-and-bounce scaled by the impact speed; a ring + snow dust when it was a real fall;
    /// a dizzy face after a big pop.</summary>
    private void OnLand(Ball b, float speed)
    {
        float k = Mathf.Clamp(speed / 6f, 0, 1);
        b.SquashA = Mathf.Clamp(0.06f + 0.3f * k, 0.06f, 0.34f);
        b.SquashT = 0;
        if (speed > 2.2f)
        {
            var g = new Vector3(b.Pos.X, IceY, b.Pos.Z);
            Fx.Emit(MgParticles.Shape.GroundRing, g, Vector3.Zero, Colors.White, 0.3f, 1.0f, 2.0f + 2f * k, alpha: 0.6f);
            Fx.Puff(new Vector3(b.Pos.X, 0.12f, b.Pos.Z), 0.5f + 0.5f * k, N > 20 ? 2 : 4, new Color("F2FBFF"));
            Mg.Sfx("bump", N > 16 ? -10 : -6, 0.8f, 0.1);
        }
        if (b.PopApex >= 1.5f) b.Chibi.React(MgMood.Dizzy, 0.9f + 0.3f * Mathf.Min(b.PopApex - 1.5f, 1.5f));
        b.PopApex = 0;
        b.Whee = false;
    }

    /// <summary>A ball launched over the rim: a small "WHEE!" (≈ one ball wide, above the ball, out over the water where
    /// no avatars stand) and a cheeky whistle. At most once per flight.</summary>
    private void Whee(Ball b, Vector3 pos)
    {
        Mg.Sfx("crowd_ooh", N > 16 ? -10 : -6, 1.1f, 0.4);
        Log.Info("mg", $"bumper: whee player {b.Id}");
        var at3 = pos + new Vector3(0, BallR * 3.8f, 0);   // above the name tag (BallR + 0.45), not on it
        if (_cam.IsPositionBehind(at3)) return;
        var sc = ScreenCam;
        Vector2 k2 = Hud2D.Size / sc.GetViewport().GetVisibleRect().Size;
        Vector2 at = sc.UnprojectPosition(at3) * k2;
        float ballPx = (sc.UnprojectPosition(at3 + sc.GlobalBasis.X * (2 * BallR)) * k2 - at).Length();
        _pop.Show(at, I18n.T("mgScenes.bumper.whee"), Mathf.Clamp(ballPx / MgPop.BaseWidth, 0.4f, 0.9f), Mg.SlotColor(b.Seat).Lightened(0.3f));
    }

    /// <summary>Name tags: with many players they pile up over the rink centre. Tags are walked nearest-first (lowest on
    /// screen); a tag whose rectangle overlaps one already kept fades out (the colour ring under each ball still says
    /// whose ball it is). Fades, never pops.</summary>
    private void DeclutterTags(float dt)
    {
        _tagOrder.Clear();
        foreach (var b in _order) if (b.Tag.Visible) _tagOrder.Add(b);
        _tagOrder.Sort((x, y) => y.Tag.Position.Y.CompareTo(x.Tag.Position.Y));
        _kept.Clear();
        foreach (var b in _tagOrder)
        {
            var r = new Rect2(b.Tag.Position, b.Tag.Size).Grow(-3);
            bool clash = false;
            foreach (var k in _kept) if (k.Intersects(r)) { clash = true; break; }
            if (!clash) _kept.Add(r);
            // winners keep their tags at the end
            float target = clash && !(Ended && _winners.Contains(b)) ? 0f : 1f;
            float a = Mathf.MoveToward(b.Tag.Modulate.A, target, dt * 6);
            b.Tag.Modulate = new Color(1, 1, 1, a);
        }
    }
    private readonly List<Ball> _tagOrder = new();
    private readonly List<Rect2> _kept = new();

    private const string ChargeKey = "c";
    private bool _chargeLogged;

    private void OnEvent(FrameEvent e, BumperFrame f)
    {
        _balls.TryGetValue(e.P, out var b);
        switch (e.K)
        {
            case "hit":
                if (b is null) break;
                float speed = b.Vel.Length();
                // the other ball: the nearest one (the event names only the player knocked harder)
                Ball? o = null;
                float best = 9f;
                foreach (var x in _order)
                {
                    if (x == b || x.State is not (0 or 1 or 4) || x.Lost) continue;
                    float d2 = (x.Pos - b.Pos).LengthSquared();
                    if (d2 < best) { best = d2; o = x; }
                }
                // impact strength: knock speed (a full-charge dash reaches ≈ 13 m/s) or the dasher's released power
                float hk = Mathf.Clamp((speed - 4f) / 8f, 0, 1);
                if (o is { State: 1 }) hk = Mathf.Max(hk, o.Power);
                Vector3 contact = o is null ? b.Pos : (b.Pos + o.Pos) * 0.5f;
                Bump(contact, hk, o is null ? b.Seat : o.Seat);
                b.Glow = 1;
                b.Chibi.React(MgMood.Dizzy, 0.55f + 0.5f * hk);
                Mg.Sfx(speed > 7 ? "bump_big" : "bump", hk > 0.8f ? 2 : 0, 1f - 0.1f * hk + Fx.Rand(-0.08f, 0.08f), 0.06);
                if (speed > 8.5f) Shake(0.5f + 0.5f * hk);
                break;
            case "dash":
                if (b is null) break;
                {
                    // released power: the peak charge since the last dash (no charge field: a medium dash)
                    float pw = b.HasCharge ? Mathf.Clamp(Mathf.Max(b.Peak, b.Charge), 0, 1) : 0.5f;
                    b.Power = pw;
                    b.Peak = 0;
                    b.Glow = Mathf.Max(b.Glow, 0.6f + 0.4f * pw);
                    var col = Mg.SlotColor(b.Seat);
                    var gp = new Vector3(b.Pos.X, IceY, b.Pos.Z);
                    Fx.Emit(MgParticles.Shape.GroundRing, gp, Vector3.Zero, col, 0.3f + 0.2f * pw, 1.2f, 2.4f + 3.2f * pw, alpha: 0.85f);
                    if (pw > 0.5f) Fx.Emit(MgParticles.Shape.GroundRing, gp, Vector3.Zero, Colors.White, 0.4f, 0.8f, 1.8f + 3.5f * pw, alpha: 0.7f);
                    if (pw > 0.8f) Fx.Sparks(b.Pos, col.Lightened(0.4f), N > 20 ? 4 : 8, 4f, 0.15f, 0.4f);
                    Mg.Sfx("dash_whoosh", -5 + 4 * pw, 1.15f - 0.25f * pw + Fx.Rand(-0.06f, 0.06f), 0.08);
                }
                break;
            case "pop":
                if (b is null) break;
                OnPop(b, e.V ?? 0.1f);
                break;
            case "land":
                if (b is null) break;
                OnLand(b, e.V ?? 1f);
                break;
            case "fell":
                if (b is null) break;
                Mg.Sfx("elimination_fall", -2, 1f, 0.12);
                b.Chibi.React(MgMood.Shock, 0.8f, body: false);
                if (!Practice) b.Tag.SetDimmed(true);
                break;
            case "spawn":
                if (b is null) break;
                b.Floating = false;
                b.OnShore = false;
                b.Splashed = false;
                b.Whee = false;
                b.Tag.SetDimmed(false);
                b.Seen = false;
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
        foreach (var b in _order)
        {
            if (b.State is not (0 or 1 or 2 or 4) || b.Lost) continue;
            if (b.State != 2 && (winnerIds is null || winnerIds.Contains(b.Id))) { _winners.Add(b); b.Chibi.Celebrate(); b.Tag.Punch(); }
            else
            {
                // knocked off in the very last tick: that frame never arrived, so finish it here
                b.Lost = true;
                Fx.Hit(b.Pos, 1.3f, 4);
                Fx.Puff(b.Pos, 1.6f, 9);
                b.Tag.SetDimmed(true);
                b.Root.Visible = false;
                _shadows.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
                _rings.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            }
        }
        // finale: knocked-out players still floating near a winner cry or hold their heads
        foreach (var b in _order)
        {
            if (!b.Floating || !b.Root.Visible || _winners.Contains(b)) continue;
            var at = new Vector3(b.FloatXZ.X, 0, b.FloatXZ.Z);
            if (_winners.Any(w => new Vector3(w.Pos.X, 0, w.Pos.Z).DistanceTo(at) < 9f)) b.Chibi.Grieve();
        }
        Mg.Sfx("whistle_end");
        if (_winners.Count > 0) Mg.Sfx("cheer_big", -2);
    }

    protected override void Draw(double dt)
    {
        float fdt = (float)dt;
        if (_cur is not null && _prev is not null)
        {
            float alpha = Clock.Alpha(_prev.T, _cur.T);
            float r = Mathf.Lerp(_prev.R, _cur.R, Mathf.Min(alpha, 1));
            float span = Math.Max(1, _cur.T - _prev.T) / 60f;
            float rate = Mathf.Max(0, (_prev.R - _cur.R) / span);
            _rate += (rate - _rate) * Mg.Damp(2, dt);
            UpdateRadius(r, fdt);

            var prevById = _prevIndex(_prev);
            for (int i = 0; i < _cur.B.Length; i++)
            {
                var c = _cur.B[i];
                if (!_balls.TryGetValue(c.Id, out var b)) continue;
                var p = prevById.TryGetValue(c.Id, out int pi) ? _prev.B[pi] : c;
                DrawBall(b, p, c, alpha, dt);
            }
        }
        UpdateShards(fdt);
        UpdateWater();
        UpdateCamera(dt, false);
        foreach (var b in _order)
        {
            if (b.State == 3 || b.State < 0 || b.Lost) { b.Tag.Visible = false; continue; }
            b.Tag.Follow(_cam, b.Pos + new Vector3(0, BallR + 0.45f, 0), 4);
        }
        DeclutterTags(fdt);
        Snowfall(dt, new Vector3(0, 6, 0), new Vector3(_r0 + 6, 5, _r0 + 6), 26, 0.14f, 1.6f);
        if (Ended && _winners.Count > 0)
        {
            _confettiT -= dt;
            if (_confettiT <= 0 && EndAge < 5)
            {
                _confettiT = 0.55;
                foreach (var w in _winners) Fx.Confetti(w.Pos + new Vector3(Fx.Rand(-1, 1), 0.2f, Fx.Rand(-1, 1)), _winners.Count > 6 ? 14 : 40, 7f);
                Mg.Sfx("confetti", -4, 1, 0.4);
            }
        }
    }

    private readonly Dictionary<int, int> _idx = new();
    private BumperFrame? _idxFor;
    private Dictionary<int, int> _prevIndex(BumperFrame f)
    {
        if (ReferenceEquals(_idxFor, f)) return _idx;
        _idx.Clear();
        for (int i = 0; i < f.B.Length; i++) _idx[f.B[i].Id] = i;
        _idxFor = f;
        return _idx;
    }

    private void DrawBall(Ball b, BumperBall p, BumperBall c, float alpha, double dt)
    {
        if (b.Lost) return;
        float fdt = (float)dt;
        int prevState = b.State;
        b.State = c.S;
        if (b.Floating)
        {
            if (c.S is 0 or 1 or 4) b.Floating = false;      // respawned (practice): back to the sim
            else { UpdateFloat(b, fdt); return; }
        }
        if (c.S == 3)
        {
            if (!b.Splashed && prevState == 2 && b.Seen)
            {
                // went out before the splash frame was drawn: splash and float from the last seen spot
                b.Splashed = true;
                if (OverShore(b.Pos)) StartShore(b, new Vector3(b.Pos.X, ShoreH(new Vector2(b.Pos.X, b.Pos.Z).Length()) + BallR, b.Pos.Z), 5f, b.Vel);
                else
                {
                    Splash(new Vector3(b.Pos.X, WaterTop, b.Pos.Z), 0.6f);
                    StartFloat(b, new Vector3(b.Pos.X, WaterTop, b.Pos.Z), 5f);
                }
                _shadows.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
                _rings.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
                return;
            }
            if (b.Root.Visible) b.Root.Visible = false;
            _shadows.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            _rings.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            return;
        }
        var pp = new Vector3(p.X, p.Y + BallR, -p.Z);
        var cp = new Vector3(c.X, c.Y + BallR, -c.Z);
        bool jump = (cp - pp).LengthSquared() > 9f || !b.Seen || p.S == 3;
        Vector3 pos = jump ? cp : pp.Lerp(cp, alpha);
        if (!jump && (c.S == 4 || p.S == 4))
        {
            // ballistic between the two frames: a straight lerp of y would cut the top off small hops
            float span = _cur is not null && _prev is not null ? Math.Max(1, _cur.T - _prev.T) / 60f : 1 / 30f;
            float a = Mathf.Clamp(alpha, 0, 1);
            pos.Y += 0.5f * BumperBash.AirGravity * a * (1 - a) * span * span;
        }
        // never into the ice (or below a ball's resting height) unless it is really falling off
        if (c.S is not (2 or 3) && pos.Y < BallR) pos.Y = BallR;
        Vector3 vel = new(c.Vx, 0, -c.Vz);
        if (!b.Seen || (prevState == 3 && c.S < 2))
        {
            b.Seen = true;
            b.Root.Visible = true;
            b.Fade = 0;
            Fx.Puff(pos, 1.2f, 8);
        }
        b.Pos = pos;
        b.Vel = vel;
        b.Fade = Mathf.Min(1, b.Fade + fdt * 4);
        float baseScale = 0.6f + 0.4f * Mg.EaseOutBack(b.Fade);
        // landing squash-and-bounce: a damped spring started by "land" (amplitude from the impact speed); the ball is
        // squashed about its bottom so it stays on the ice
        float sq = 0;
        if (b.SquashA > 0)
        {
            b.SquashT += fdt;
            sq = b.SquashA * Mathf.Exp(-7f * b.SquashT) * Mathf.Cos(20f * b.SquashT);
            if (b.SquashT > 0.8f) b.SquashA = 0;
        }
        float sy = 1 - sq, sxz = 1 + 0.5f * sq;
        b.Root.Scale = new Vector3(sxz, sy, sxz) * baseScale;
        b.Root.Position = pos - new Vector3(0, (1 - sy) * BallR * baseScale, 0);

        // spin the shell from the sim's angular velocity (sim → Godot mirrors z: w' = (−wx, −wy, wz)), interpolated
        float speed = vel.Length();
        var w = new Vector3(-Mathf.Lerp(p.Wx, c.Wx, Mathf.Min(alpha, 1)), -Mathf.Lerp(p.Wy, c.Wy, Mathf.Min(alpha, 1)), Mathf.Lerp(p.Wz, c.Wz, Mathf.Min(alpha, 1)));
        float wl = w.Length();
        if (wl > 0.01f && c.S != 3) b.Shell.Basis = new Basis(w / wl, wl * fdt) * b.Shell.Basis;
        b.Shell.Basis = b.Shell.Basis.Orthonormalized();
        if (Ended && _winners.Contains(b))
            b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(_cam.Position.X - pos.X, _cam.Position.Z - pos.Z), Mg.Damp(6, dt));   // finale: cheer to the camera
        else if (speed > 0.6f && c.S is 0 or 1) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(vel.X, vel.Z), Mg.Damp(12, dt));
        b.Chibi.Rotation = new Vector3(0, b.Yaw, 0);
        if (c.S == 4)
        {
            b.Chibi.Base(b.PopApex >= PopBig ? "fall" : "jump");
            // a small trail only for the big pops
            if (b.PopApex >= PopBig && Fx.Rand(0, 1) < fdt * (N > 20 ? 10 : 20))
                Fx.Emit(MgParticles.Shape.Sparkle, pos + Fx.RandDir() * 0.35f, Vector3.Down * 0.5f, Mg.SlotColor(b.Seat).Lightened(0.4f), 0.35f, 0.3f, 0.04f);
        }
        else if (c.S == 2) b.Chibi.Base("fall");
        else if (speed > 0.7f) b.Chibi.Base("run", Mathf.Clamp(speed / 3.2f, 0.6f, 2.4f));
        else b.Chibi.Base("idle");
        // charge-up: smoothed toward the sim value (rises over ~1 s, drops at once on release)
        float tgt = c.S < 2 ? b.ChargeTarget : 0;
        b.Charge = Mathf.MoveToward(b.Charge, tgt, fdt * (tgt < b.Charge ? 12 : 5));
        bool charging = b.Charge > 0.04f && c.S == 0;
        if (!Ended)
        {
            if (charging) b.Chibi.SetMood(MgMood.Effort);          // effort pose (lean) while building power
            else
                b.Chibi.SetMood(c.S == 2 ? MgMood.Shock : c.S == 1 ? MgMood.Effort
                    : new Vector2(pos.X, pos.Z).Length() > _radius - 1.2f ? MgMood.Nervous : MgMood.Neutral, body: false);
        }
        if (charging)
        {
            float ch = b.Charge;
            var col = Mg.SlotColor(b.Seat);
            if (ch >= 0.97f && !b.Full)
            {
                // full: a small sparkle burst + ping
                b.Full = true;
                for (int k = 0; k < (N > 20 ? 5 : 9); k++)
                {
                    var d = Fx.RandDir(); d.Y = Mathf.Abs(d.Y);
                    Fx.Emit(MgParticles.Shape.Sparkle, pos + d * BallR, d * Fx.Rand(1.5f, 3f), col.Lightened(0.5f), 0.4f, 0.35f, 0.04f);
                }
                Fx.Emit(MgParticles.Shape.Star, pos + Vector3.Up * (BallR + 0.3f), Vector3.Up * 1.2f, Mg.Gold, 0.5f, 0.45f, 0.1f, 0, 2, 4);
                Mg.Sfx("dash_ready", -6, 1.3f, 0.15);
            }
            // the halo grows with the charge and pulses faster as it fills
            b.FullT += fdt * (3f + 11f * ch * ch);
            float pulse = 0.5f + 0.5f * Mathf.Sin(b.FullT);
            float size = BallR * 2 * (1.15f + 0.75f * ch + 0.12f * pulse * (0.4f + ch));
            float a = (0.35f + 0.55f * ch) * (0.75f + 0.25f * pulse);
            _auras.Multimesh.SetInstanceTransform(b.Slot, Mg.Xf(pos, size));
            _auras.Multimesh.SetInstanceColor(b.Slot, Mg.Lin(new Color(col.Lightened(0.15f), a)));
            b.Glow = Mathf.Max(b.Glow, 0.25f + 0.5f * ch * pulse);
            // energy motes drawn in toward the ball
            if (N <= 20 && Fx.Rand(0, 1) < fdt * (4 + 14 * ch))
            {
                var d = Fx.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.6f;
                Fx.Emit(MgParticles.Shape.Dot, pos + d * (BallR * 2.2f), -d * 2.2f, col.Lightened(0.4f), 0.35f, 0.1f, 0.03f);
            }
        }
        else
        {
            if (b.Charge <= 0.04f) b.Full = false;
            _auras.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
        }

        // dash trail
        b.Dash = c.D;
        if (c.S == 1 && speed > 1)
        {
            var back = -vel / speed;
            // longer, brighter and starrier with the released power
            float pw = b.Power;
            var tcol = Mg.SlotColor(b.Seat).Lightened(0.3f);
            int n = 1 + (pw > 0.6f && N <= 20 ? 1 : 0);
            for (int k = 0; k < n; k++)
                Fx.Emit(MgParticles.Shape.Sparkle, pos + back * (0.5f + 0.4f * k) + Fx.RandDir() * 0.3f, back * (1.2f + 1.5f * pw), tcol, 0.25f + 0.3f * pw, 0.35f + 0.35f * pw, 0.05f);
            if (Fx.Rand(0, 1) < 0.2f + 0.4f * pw) Fx.Emit(MgParticles.Shape.Star, pos + back * 0.4f, back * 2 + Vector3.Up * 1.5f, Mg.Gold, 0.35f + 0.3f * pw, 0.2f + 0.2f * pw, 0.05f, 4f, 0, 6);
            b.Glow = Mathf.Max(b.Glow, 0.3f + 0.4f * pw);
        }
        if (b.Glow > 0)
        {
            b.Glow = Mathf.Max(0, b.Glow - fdt * 3);
            b.Shell.SetInstanceShaderParameter("glow", b.Glow);
        }

        // splash
        if (c.S == 2 && !b.Splashed && OverShore(pos) && pos.Y <= ShoreH(new Vector2(pos.X, pos.Z).Length()) + BallR)
        {
            // came down on the snowy shore, not in the lake
            b.Splashed = true;
            float vys = fdt > 0 ? Mathf.Max(0, (b.LastY - pos.Y) / fdt) : 5f;
            StartShore(b, new Vector3(pos.X, ShoreH(new Vector2(pos.X, pos.Z).Length()) + BallR, pos.Z), vys, vel);
            _shadows.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            _rings.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            return;
        }
        if (c.S == 2 && !b.Splashed && !OverShore(pos) && pos.Y < WaterY + 0.2f)
        {
            b.Splashed = true;
            // entry speed from the last two draws (falling off the rim ≈ 4–6 m/s, a high launch up to ≈ 9)
            float vy = fdt > 0 ? Mathf.Max(0, (b.LastY - pos.Y) / fdt) : 5f;
            Splash(pos, Mathf.Clamp((vy - 2.5f) / 6f, 0.3f, 1f));
            StartFloat(b, pos, vy);
            _shadows.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            _rings.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            return;
        }
        b.LastY = pos.Y;

        // ground markers
        bool grounded = c.S is 0 or 1 or 4;
        if (grounded)
        {
            bool overWater = new Vector2(pos.X, pos.Z).Length() > _radius + 0.05f;   // launched over the rim: shadow on the water
            var g = new Vector3(pos.X, overWater ? WaterY + 0.04f : 0.03f, pos.Z);
            if (c.S == 4 && overWater && !b.Whee) { b.Whee = true; Whee(b, pos); }
            // contact shadow: shrinks and fades as the ball rises (airborne pops)
            float h = Mathf.Max(0, pos.Y - BallR);
            float hk = Mathf.Clamp(h / 3f, 0, 1);                // launches reach ~3 m
            _shadows.Multimesh.SetInstanceTransform(b.Slot, Mg.Xf(g, 1.5f * (1 - 0.55f * Mathf.Sqrt(hk))));
            _shadows.Multimesh.SetInstanceColor(b.Slot, new Color(1, 1, 1, 1 - 0.7f * hk));
            float pulse = c.D >= 1 ? 1.75f + 0.06f * Mathf.Sin((float)Age * 6 + b.Slot) : 1.3f + 0.35f * c.D;
            if (b.Charge > 0.04f) pulse += b.Charge * (0.6f + 0.25f * Mathf.Sin(b.FullT));   // the slot ring swells with the charge
            pulse *= 1 - 0.35f * hk;
            _rings.Multimesh.SetInstanceTransform(b.Slot, Mg.Xf(g + new Vector3(0, 0.01f, 0), pulse));
        }
        else
        {
            _shadows.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
            _rings.Multimesh.SetInstanceTransform(b.Slot, Mg.Hidden);
        }
    }

    private void UpdateRadius(float r, float dt)
    {
        _radius = r;
        float next = Mathf.Max(0.2f, r - Mathf.Clamp(_rate * 4f, 0.4f, 1.4f));   // the ring that breaks off next
        _iceMat.SetShaderParameter("radius", r);
        _iceMat.SetShaderParameter("radius_next", _rate > 0.01f ? next : r + 1);
        _waterMat.SetShaderParameter("hole_radius", r);
        _wall.Scale = new Vector3(r, 1, r);

        UpdatePosts(r, dt);

        if (_rate > 0.01f && !_warned) { _warned = true; Mg.Sfx("platform_warning"); }
        if (_lastStepR < 0) _lastStepR = r;
        if (_lastStepR - r >= ShardStep)
        {
            SpawnShards(_lastStepR);
            _lastStepR = r;
            Mg.Sfx("platform_crumble", -5, 1f + Fx.Rand(-0.1f, 0.1f), 0.5);
        }
        else if (r > _lastStepR) _lastStepR = r;
    }

    // ---- water: splashes, ripples (16 sources in the water shader, oldest replaced), delayed droplet re-entries.
    private const int MaxRipples = 16, MaxDrops = 24;
    private readonly Vector4[] _rip = new Vector4[MaxRipples];
    private int _ripNext;
    private bool _ripDirty;
    private readonly Vector4[] _drops = new Vector4[MaxDrops];   // x, z, due time (Age), size; w = 0 → free
    private float WaterTop => WaterY + 0.05f;

    private void AddRipple(Vector3 at, float amp)
    {
        _rip[_ripNext] = new Vector4(at.X, at.Z, (float)Age, amp);
        _ripNext = (_ripNext + 1) % MaxRipples;
        _ripDirty = true;
    }

    /// <summary>Something enters the water at <paramref name="at"/> with strength k 0..1 (impact speed × mass): a crown
    /// sheet, ballistic droplets (some re-enter with small secondary splashes), a fading foam patch, mist for big hits,
    /// a ripple source and a splash sound by size.</summary>
    private void Splash(Vector3 at, float k, bool sound = true)
    {
        k = Mathf.Clamp(k, 0, 1);
        var w = new Vector3(at.X, WaterTop, at.Z);
        bool crowd = N > 20;
        // crown: a ring of water drops thrown up and out (stretched along their flight by the particle shader)
        var water = new Color("9ED8F5");
        int crown = (crowd ? 12 : 18) + (int)(k * (crowd ? 10 : 18));
        for (int i = 0; i < crown; i++)
        {
            float a = Mathf.Tau * (i + Fx.Rand(0, 0.6f)) / crown;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            float up = Fx.Rand(2.4f, 3.4f) + 3.4f * k, outV = Fx.Rand(1.0f, 1.8f) + 1.8f * k;
            Fx.Emit(MgParticles.Shape.Drop, w + d * (0.25f + 0.3f * k), d * outV + Vector3.Up * up, water,
                2 * up / 13f, 0.17f + 0.1f * k, 0.11f, 13f, 0.3f, 0, 0.92f);
        }
        // the crown sheet rising from a ring round the impact (its rim sheds the drops above)
        StartCrown(w, k);
        // big hits: when the air cavity behind the ball collapses, a Worthington jet shoots up from the middle
        if (k > 0.4f)
            for (int j = 0; j < _jets.Length; j++)
                if (_jets[j].W <= 0) { _jets[j] = new Vector4(w.X, w.Z, (float)Age + 0.22f + 0.12f * k, k); break; }
        // the impact ring on the surface
        Fx.Emit(MgParticles.Shape.GroundRing, w + Vector3.Up * 0.02f, Vector3.Zero, new Color("F2FBFF"), 0.5f + 0.3f * k, 0.5f, 1.8f + 1.8f * k, 0, 0, 0, 0.7f);
        int drops = (crowd ? 5 : 8) + (int)(k * (crowd ? 6 : 12));
        const float g = 12f;
        for (int i = 0; i < drops; i++)
        {
            var d = Fx.RandDir(); d.Y = 0; d = d.Normalized();
            float vy = Fx.Rand(2.5f, 4.5f + 3f * k), vh = Fx.Rand(0.8f, 2.4f + 1.5f * k);
            float tFly = 2 * vy / g;                       // back down to the surface
            Fx.Emit(MgParticles.Shape.Drop, w + Vector3.Up * 0.1f, d * vh + Vector3.Up * vy, new Color("B4E3F8"), tFly, 0.1f + 0.05f * k, 0.08f, g, 0, 0, 0.95f);
            if (i < 4)
            {
                // a few droplets come back down with a tiny splash where they land
                for (int j = 0; j < MaxDrops; j++)
                    if (_drops[j].W <= 0) { var land = w + d * vh * tFly; _drops[j] = new Vector4(land.X, land.Z, (float)Age + tFly, 0.12f + 0.1f * k); break; }
            }
        }
        // foam patch that spreads and fades
        Fx.Emit(MgParticles.Shape.Foam, w + Vector3.Up * 0.01f, Vector3.Zero, new Color("EEF9FF"), 1.4f + 1.0f * k, 0.7f + 0.7f * k, 1.6f + 1.8f * k, 0, 0, Fx.Rand(-0.3f, 0.3f), 0.6f);
        // faint spray haze for big hits (kept thin: thick white puffs read as snow)
        if (k > 0.55f)
            for (int i = 0; i < (crowd ? 2 : 4); i++)
                Fx.Emit(MgParticles.Shape.Puff, w + Fx.RandDir() * 0.3f + Vector3.Up * 0.6f, Fx.RandDir() * 0.5f + Vector3.Up * 0.9f, new Color("DDF2FF"), 0.8f, 0.4f, 1.1f, -0.2f, 1.0f, 0, 0.14f);
        AddRipple(w, 0.35f + 0.9f * k);
        if (sound)
        {
            if (k > 0.5f) Mg.Sfx("player_out", -6 + 4 * k, 1.05f - 0.2f * k, 0.12);
            else Mg.Sfx("cube_land", -12 + 6 * k, 1.5f - 0.4f * k, 0.08);
        }
    }

    // ---- splash crowns (a pooled open cylinder each, bumper_splash_crown shader) and delayed Worthington jets
    private const int MaxCrowns = 10;
    private MeshInstance3D[]? _crowns;
    private readonly Vector4[] _crownData = new Vector4[MaxCrowns];   // x, z, start (Age), k; k <= 0 → free
    private int _crownNext;
    private readonly Vector4[] _jets = new Vector4[8];                // x, z, due (Age), k; k <= 0 → free

    private void StartCrown(Vector3 w, float k)
    {
        if (_crowns is null)
        {
            var mesh = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1, CapTop = false, CapBottom = false, RadialSegments = 40, Rings = 3 };
            // one material per crown (plain uniforms, no per-instance shader parameters)
            _crowns = new MeshInstance3D[MaxCrowns];
            for (int i = 0; i < MaxCrowns; i++)
            {
                _crowns[i] = new MeshInstance3D { Name = $"Crown{i}", Mesh = mesh, MaterialOverride = Mg.Mat("bumper_splash_crown"), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                AddChild(_crowns[i]);
            }
        }
        int n = _crownNext;
        _crownNext = (_crownNext + 1) % MaxCrowns;
        _crownData[n] = new Vector4(w.X, w.Z, (float)Age, Mathf.Max(k, 0.05f));
        ((ShaderMaterial)_crowns[n].MaterialOverride).SetShaderParameter("seed", Fx.Rand(0, 100));
        UpdateCrown(n);
    }

    private void UpdateCrown(int n)
    {
        var c = _crownData[n];
        var mi = _crowns![n];
        if (c.W <= 0) { mi.Visible = false; return; }
        float k = c.W, life = 0.45f + 0.35f * k;
        float t = ((float)Age - c.Z) / life;
        if (t >= 1) { _crownData[n].W = 0; mi.Visible = false; return; }
        t = Mathf.Max(t, 0);
        // the ring opens fast then slows; the sheet climbs to its peak at ~40 % of its life and falls back
        float r = BallR * (0.9f + 0.3f * k) * (1 + 0.8f * (1 - (1 - t) * (1 - t)));
        float hgt = (0.2f + 0.65f * k) * Mathf.Sin(Mathf.Pi * Mathf.Pow(t, 0.75f));
        // too flat to see (start and end), or a bad value: hide rather than draw a degenerate sheet
        if (hgt < 0.03f || !float.IsFinite(r + hgt + c.X + c.Y)) { mi.Visible = false; return; }
        mi.Visible = true;
        mi.Position = new Vector3(c.X, WaterTop - 0.03f + hgt * 0.5f, c.Y);
        mi.Scale = new Vector3(r, hgt, r);
        ((ShaderMaterial)mi.MaterialOverride).SetShaderParameter("t", t);
    }

    private void Jet(Vector3 at, float k)
    {
        // a column of drops, fastest on top, that rises straight up and falls back with a small plop
        bool crowd = N > 20;
        int n = crowd ? 4 : 7;
        var water = new Color("A8DDF6");
        for (int i = 0; i < n; i++)
        {
            float up = (2.6f + 4.2f * k) * (0.55f + 0.45f * i / (n - 1f));
            var side = Fx.RandDir() with { Y = 0 } * 0.15f;
            Fx.Emit(MgParticles.Shape.Drop, at + Vector3.Up * 0.05f, side + Vector3.Up * up, water, 2 * up / 13f,
                (0.2f + 0.08f * k) * (1 - 0.35f * i / n), 0.1f, 13f, 0.1f, 0, 0.92f);
        }
        AddRipple(at, 0.2f + 0.3f * k);
    }

    private void UpdateWater()
    {
        if (_crowns is not null) for (int i = 0; i < MaxCrowns; i++) if (_crownData[i].W > 0) UpdateCrown(i);
        for (int j = 0; j < _jets.Length; j++)
            if (_jets[j].W > 0 && Age >= _jets[j].Z)
            {
                Jet(new Vector3(_jets[j].X, WaterTop, _jets[j].Y), _jets[j].W);
                _jets[j].W = 0;
            }
        for (int j = 0; j < MaxDrops; j++)
        {
            var d = _drops[j];
            if (d.W <= 0 || Age < d.Z) continue;
            _drops[j].W = 0;
            var at = new Vector3(d.X, WaterTop, d.Y);
            for (int i = 0; i < 3; i++)
            {
                var dir = Fx.RandDir(); dir.Y = Mathf.Abs(dir.Y) + 0.6f;
                Fx.Emit(MgParticles.Shape.Drop, at, dir * 1.4f, new Color("B4E3F8"), 0.22f, d.W * 0.8f, 0.03f, 10f);
            }
            if (d.W > 0.18f) AddRipple(at, 0.12f);
        }
        _waterMat.SetShaderParameter("now", (float)Age);
        if (_ripDirty) { _ripDirty = false; _waterMat.SetShaderParameter("rip", _rip); }
    }

    /// <summary>A knocked-out ball floats: it plunges in (capped depth), bobs back with a damped spring, then drifts away
    /// from the rink spinning slowly with a sad / dizzy avatar, leaving a small ripple wake, and fades out after a while.
    /// View-side only: the sim already counts the player out.</summary>
    private void StartFloat(Ball b, Vector3 pos, float fallSpeed)
    {
        b.OnShore = false;
        b.Floating = true;
        b.FloatT = 0;
        b.FloatY = pos.Y;
        b.FloatVy = -Mathf.Clamp(fallSpeed, 2f, 9f) * 0.6f;
        var outDir = new Vector3(pos.X, 0, pos.Z);
        outDir = outDir.LengthSquared() > 1e-4f ? outDir.Normalized() : Vector3.Right;
        b.FloatXZ = new Vector3(pos.X, 0, pos.Z);
        b.FloatVel = outDir * Fx.Rand(0.35f, 0.6f) + new Vector3(b.Vel.X, 0, b.Vel.Z) * 0.15f;
        b.FloatSpin = Fx.Rand(-0.6f, 0.6f);
        Log.Info("mg", $"bumper: player {b.Id} splashes in at {fallSpeed:0.0} m/s");
        b.Root.Visible = true;
        b.Chibi.SetMood(MgMood.Sad, body: false);
        b.Chibi.React(MgMood.Dizzy, 1.6f);
        b.Chibi.Base("idle");
    }

    /// <summary>Outer radius of the lake (where the snowy shore starts) and the shore's surface height at horizontal
    /// distance <paramref name="d"/> from the centre (same profile as the shore lathe in BuildShore).</summary>
    private float LakeR => _r0 + 2.4f;
    private float ShoreH(float d)
    {
        float rs = LakeR;
        if (d < rs + 0.5f) return Mathf.Lerp(WaterY - 0.5f, 0.1f, Mathf.Clamp((d - rs) / 0.5f, 0, 1));
        if (d < rs + 2.2f) return Mathf.Lerp(0.1f, 0.5f, (d - rs - 0.5f) / 1.7f);
        if (d < rs + 7f) return Mathf.Lerp(0.5f, 0.8f, (d - rs - 2.2f) / 4.8f);
        return Mathf.Lerp(0.8f, 0.4f, Mathf.Clamp((d - rs - 7f) / 9f, 0, 1));
    }
    private bool OverShore(Vector3 p) => new Vector2(p.X, p.Z).Length() > LakeR + 0.2f;

    /// <summary>Snow impact: puff + flying clumps by speed, a dent / skid mark, a thud.</summary>
    private void SnowHit(Vector3 at, float k, bool sound = true)
    {
        k = Mathf.Clamp(k, 0, 1);
        float d = new Vector2(at.X, at.Z).Length();
        var g = new Vector3(at.X, ShoreH(d) + 0.02f, at.Z);
        Fx.Puff(g + Vector3.Up * 0.15f, 0.8f + 0.9f * k, (N > 20 ? 4 : 7) + (int)(k * 6), Colors.White);
        for (int i = 0; i < (N > 20 ? 4 : 7) + (int)(k * 8); i++)
        {
            var dir = Fx.RandDir(); dir.Y = Mathf.Abs(dir.Y) + 0.5f;
            Fx.Emit(MgParticles.Shape.Puff, g, dir * Fx.Rand(1.5f, 2.5f + 2.5f * k), new Color("F4F9FF"), Fx.Rand(0.5f, 0.9f), 0.16f + 0.1f * k, 0.1f, 11f, 0.6f, 0, 0.95f);
        }
        // dent: a soft blue-grey patch pressed into the snow, fading slowly
        Fx.Emit(MgParticles.Shape.Foam, g + Vector3.Up * 0.02f, Vector3.Zero, new Color("A8C6E6"), 6f, 0.9f + 0.6f * k, 1.2f + 0.8f * k, 0, 0, 0, 0.55f);
        if (sound) Mg.Sfx("cube_land", -6 + 4 * k, 0.75f - 0.15f * k, 0.1);
    }

    /// <summary>A ball comes down on the shore: snow impact, a small bounce, then it rolls to rest on the slope (back into
    /// the lake if the slope takes it there), dizzy avatar; out of the game, fades after a while.</summary>
    private void StartShore(Ball b, Vector3 pos, float fallSpeed, Vector3 vel)
    {
        SnowHit(pos, Mathf.Clamp((fallSpeed - 2f) / 7f, 0.2f, 1f));
        b.Floating = true;
        b.OnShore = true;
        b.FloatT = 0;
        b.FloatY = pos.Y;
        b.FloatVy = Mathf.Clamp(fallSpeed, 1f, 9f) * 0.35f;              // first bounce
        b.FloatXZ = new Vector3(pos.X, 0, pos.Z);
        var h = new Vector3(vel.X, 0, vel.Z);
        b.FloatVel = h.LimitLength(3f) * 0.5f;
        b.FloatSpin = Fx.Rand(-0.4f, 0.4f);
        b.Root.Visible = true;
        b.Chibi.SetMood(MgMood.Sad, body: false);
        b.Chibi.React(MgMood.Dizzy, 2f);
        b.Chibi.Base("idle");
        Log.Info("mg", $"bumper: player {b.Id} lands on the shore at {fallSpeed:0.0} m/s");
    }

    private void UpdateShore(Ball b, float dt)
    {
        b.FloatT += dt;
        float d = new Vector2(b.FloatXZ.X, b.FloatXZ.Z).Length();
        float ground = ShoreH(d) + BallR;
        // slope pulls it along the surface (down the bank), snow friction slows it
        float dd = 0.1f, slope = (ShoreH(d + dd) - ShoreH(d - dd)) / (2 * dd);
        var outDir = d > 1e-3f ? new Vector3(b.FloatXZ.X / d, 0, b.FloatXZ.Z / d) : Vector3.Right;
        bool grounded = b.FloatY <= ground + 0.02f;
        if (grounded) b.FloatVel += -outDir * slope * 4.5f * dt;
        b.FloatVel *= 1 - (grounded ? 1.6f : 0.2f) * dt;
        b.FloatXZ += b.FloatVel * dt;
        b.FloatVy -= 9.8f * dt;
        b.FloatY += b.FloatVy * dt;
        if (b.FloatY < ground)
        {
            b.FloatY = ground;
            if (b.FloatVy < -1.2f) { b.FloatVy = -b.FloatVy * 0.35f; SnowHit(new Vector3(b.FloatXZ.X, 0, b.FloatXZ.Z), 0.1f, false); b.SquashA = 0.15f; b.SquashT = 0; }
            else b.FloatVy = 0;
        }
        var pos = new Vector3(b.FloatXZ.X, b.FloatY, b.FloatXZ.Z);
        // rolled back into the lake: splash and float from here
        if (d < LakeR + 0.15f)
        {
            b.OnShore = false;
            Splash(pos, 0.35f);
            StartFloat(b, new Vector3(pos.X, WaterTop, pos.Z), 2f);
            return;
        }
        b.Pos = pos;
        float sp = b.FloatVel.Length();
        if (sp > 0.02f) b.Shell.Basis = (new Basis(Vector3.Up.Cross(b.FloatVel).Normalized(), sp * dt / BallR) * b.Shell.Basis).Orthonormalized();
        float fade = Mathf.Clamp((8f - b.FloatT) / 1.2f, 0, 1);
        b.Root.Position = pos;
        b.Root.Scale = Vector3.One * Mathf.Max(0.001f, fade);
        if (fade <= 0) { b.Floating = false; b.OnShore = false; b.Root.Visible = false; }
    }

    private void UpdateFloat(Ball b, float dt)
    {
        if (b.OnShore) { UpdateShore(b, dt); return; }
        b.FloatT += dt;
        float rest = WaterY + BallR * 0.45f;
        b.FloatVy += (-38f * (b.FloatY - rest) - 4.2f * b.FloatVy) * dt;
        b.FloatY += b.FloatVy * dt;
        b.FloatY = Mathf.Max(b.FloatY, WaterY - BallR * 0.85f);        // plunge depth capped
        b.FloatXZ += b.FloatVel * dt;
        b.FloatVel *= 1 - 0.12f * dt;
        var pos = new Vector3(b.FloatXZ.X, b.FloatY + 0.04f * Mathf.Sin(b.FloatT * 2.3f), b.FloatXZ.Z);
        b.Pos = pos;
        b.Shell.Basis = (new Basis(Vector3.Up, b.FloatSpin * dt) * new Basis(new Vector3(1, 0, 0.3f).Normalized(), 0.3f * dt * Mathf.Sin(b.FloatT * 1.7f)) * b.Shell.Basis).Orthonormalized();
        b.Yaw += b.FloatSpin * dt * 0.5f;
        b.Chibi.Rotation = new Vector3(0, b.Yaw, 0);
        float fade = Mathf.Clamp((7.5f - b.FloatT) / 1.2f, 0, 1);       // sinks out of sight after ≈ 7 s
        b.Root.Position = pos;
        b.Root.Scale = Vector3.One * Mathf.Max(0.001f, fade);
        if ((b.FloatWake -= dt) <= 0 && b.FloatT < 6)
        {
            b.FloatWake = 0.7f + Fx.Rand(0, 0.3f);
            AddRipple(new Vector3(pos.X, WaterTop, pos.Z), b.FloatT < 1.2f ? 0.3f : 0.14f);
        }
        if (fade <= 0) { b.Floating = false; b.Root.Visible = false; }
    }

    // ---- rim posts: one fixed set, never rebuilt. Standing posts ride the rim inward (and glide along it to stay evenly
    // spaced); when they get closer than PostSpacing one topples at a time, staggered and spread around the ring
    // (bit-reversed order), outward off the edge into the water with ice chips, a splash and its bulb flickering out.
    // Toppling is released by the crumble steps (a post on the band that breaks away goes with it).
    private const int MaxPosts = 48;
    private const float PostSpacing = 1.9f, ToppleTime = 0.75f, PostFloat = 4.5f;
    private readonly float[] _postA = new float[MaxPosts], _postT = new float[MaxPosts];   // angle; topple time (−1 standing, ≥ 0 falling, 9 gone)
    private readonly float[] _postR = new float[MaxPosts];
    private readonly int[] _postOrder = new int[MaxPosts];
    private int _postCount, _postStanding, _postNextOrder, _postsReleased;
    private float _postCooldown;

    private void InitPosts()
    {
        _postCount = Mathf.Clamp((int)(Mathf.Tau * _r0 / PostSpacing), 5, MaxPosts);
        for (int k = 0; k < MaxPosts; k++)
        {
            _postA[k] = Mathf.Tau * k / Math.Max(1, _postCount);
            _postT[k] = k < _postCount ? -1 : 9;
            _postR[k] = _r0;
        }
        _postStanding = _postCount;
        // removal order: bit-reversed indices, so consecutive removals are far apart on the ring
        int bits = 0; while ((1 << bits) < _postCount) bits++;
        int n = 0;
        for (int i = 0; i < (1 << bits) && n < _postCount; i++)
        {
            int rev = 0; for (int b = 0; b < bits; b++) if ((i & (1 << b)) != 0) rev |= 1 << (bits - 1 - b);
            if (rev < _postCount) _postOrder[n++] = rev;
        }
        _postNextOrder = 0;
    }

    private void UpdatePosts(float r, float dt)
    {
        if (_postCount == 0) InitPosts();
        var mm = _posts.Multimesh;
        // how many may stand on this rim; extra ones are released by crumble steps (or slowly if the ice is not crumbling)
        int target = Mathf.Clamp((int)(Mathf.Tau * r / PostSpacing), 3, _postCount);
        _postCooldown -= dt;
        if (_postStanding > target && _postCooldown <= 0 && (_postsReleased > 0 || _rate < 0.01f))
        {
            while (_postNextOrder < _postCount && _postT[_postOrder[_postNextOrder]] >= 0) _postNextOrder++;
            if (_postNextOrder < _postCount)
            {
                int k = _postOrder[_postNextOrder++];
                _postT[k] = 0;
                _postStanding--;
                if (_postsReleased > 0) _postsReleased--;
                _postCooldown = 0.14f;
                var at = new Vector3(Mathf.Cos(_postA[k]), 0, Mathf.Sin(_postA[k])) * _postR[k];
                for (int i = 0; i < 4; i++)
                    Fx.Emit(MgParticles.Shape.Dot, at + new Vector3(0, 0.05f, 0), new Vector3(Mathf.Cos(_postA[k]) * Fx.Rand(1, 2), Fx.Rand(1.5f, 3), Mathf.Sin(_postA[k]) * Fx.Rand(1, 2)), new Color("DFF4FF"), 0.5f, 0.14f, 0.05f, 10f);
                Mg.Sfx("trapdoor_clunk", -12, 1.4f, 0.12);
                Log.Info("mg", $"bumper: rim post {k} topples ({_postStanding} left)");
            }
        }
        // standing posts glide toward even spacing among themselves (a removal never leaves a hole for long)
        int idx = 0;
        float step = Mathf.Tau / Math.Max(1, _postStanding);
        for (int k = 0; k < _postCount; k++)
        {
            if (_postT[k] >= 0) continue;
            float goal = _postBase + step * idx++;
            _postA[k] = Mathf.LerpAngle(_postA[k], goal, Mg.Damp(1.5f, dt));
        }
        for (int k = 0; k < MaxPosts; k++)
        {
            float t = _postT[k];
            if (k >= _postCount || t >= 9) { mm.SetInstanceTransform(k, Mg.Hidden); continue; }
            float a = _postA[k];
            var outDir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var tangent = new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a));
            if (t < 0)
            {
                // ride the rim: interpolated with the radius, a nervous wobble while the ice is crumbling
                _postR[k] = r - 0.02f;
                float wob = _rate > 0.01f ? 0.06f * Mathf.Sin((float)Age * 14 + k * 1.7f) : 0;
                mm.SetInstanceTransform(k, new Transform3D(new Basis(tangent, wob), outDir * _postR[k]));
                continue;
            }
            // toppling outward off the edge, dropping into the water
            t += dt;
            _postT[k] = t;
            if (t > ToppleTime)
            {
                // floating on its side: bobs, drifts away from the rink, then sinks (shrinks) out of sight
                float ft = t - ToppleTime;
                if (t - dt <= ToppleTime) Splash(outDir * (_postR[k] + 0.95f) + new Vector3(0, WaterY, 0), 0.3f, N <= 20);
                float sink = Mathf.Clamp((PostFloat - ft) / 1.0f, 0, 1);
                var fp = outDir * (_postR[k] + 0.95f + 0.3f * ft) + new Vector3(0, WaterY + 0.08f + 0.05f * Mathf.Sin(ft * 2.6f + k), 0);
                var fb = new Basis(tangent, -Mathf.Pi / 2) * new Basis(Vector3.Up, 0.1f * Mathf.Sin(ft * 1.9f + k));
                mm.SetInstanceTransform(k, new Transform3D(fb.Scaled(Vector3.One * Mathf.Max(0.001f, sink)), fp));
                if (ft > PostFloat) { _postT[k] = 9; mm.SetInstanceTransform(k, Mg.Hidden); }
                continue;
            }
            float u = Mathf.Clamp(t / ToppleTime, 0, 1);
            float tip = Mathf.Min(1, u * 1.6f) * 1.75f;                         // rotation outward (≈ 100°)
            float drop = u * u * (0.4f - WaterY + 0.6f);
            var pos = outDir * (_postR[k] + 0.55f * Mathf.Min(1, u * 1.6f) + 0.4f * u) + new Vector3(0, -drop, 0);
            mm.SetInstanceTransform(k, new Transform3D(new Basis(tangent, -tip), pos));
            // the bulb flickers out: a few fading sparkles on the cap in the first half
            if (u < 0.5f && Fx.Rand(0, 1) < dt * 14)
                Fx.Emit(MgParticles.Shape.Sparkle, pos + new Basis(tangent, -tip) * new Vector3(0, 0.66f, 0), Vector3.Zero, Mg.Gold, 0.12f, 0.35f * (1 - u * 2), 0.05f);
        }
    }
    private float _postBase;

    private void SpawnShards(float r)
    {
        // a band broke away: the posts standing on it (the surplus for the new rim) may now go, one at a time
        _postsReleased = Math.Max(_postsReleased, _postStanding - Mathf.Clamp((int)(Mathf.Tau * _radius / PostSpacing), 3, Math.Max(3, _postCount)));
        int n = Mathf.Clamp((int)(Mathf.Tau * r / 1.3f), 6, 44);
        float off = Fx.Rand(0, Mathf.Tau);
        int k = 0;
        for (int i = 0; i < _shards.Length && k < n; i++)
        {
            if (_shards[i].Alive) continue;
            float a = off + Mathf.Tau * k / n + Fx.Rand(-0.08f, 0.08f);
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            _shards[i] = new Shard
            {
                Alive = true,
                Pos = dir * (r - 0.15f) + new Vector3(0, -0.1f, 0),
                Vel = dir * Fx.Rand(0.6f, 1.6f) + new Vector3(0, Fx.Rand(1.2f, 3f), 0),
                Axis = Fx.RandDir(),
                Spin = Fx.Rand(-5, 5),
                Scale = Fx.Rand(0.7f, 1.4f),
            };
            k++;
        }
    }

    private void UpdateShards(float dt)
    {
        var mm = _shardsMm.Multimesh;
        for (int i = 0; i < _shards.Length; i++)
        {
            ref var s = ref _shards[i];
            if (!s.Alive) continue;
            if (s.Float)
            {
                // a chunk of ice bobbing in the lake, drifting away and melting
                s.FloatT += dt;
                s.Pos += new Vector3(s.Vel.X, 0, s.Vel.Z) * dt;
                float melt = Mathf.Clamp(1 - s.FloatT / 3.2f, 0, 1);
                var fp = s.OnSnow ? new Vector3(s.Pos.X, ShoreH(new Vector2(s.Pos.X, s.Pos.Z).Length()) + 0.05f, s.Pos.Z)
                    : new Vector3(s.Pos.X, WaterY + 0.04f + 0.04f * Mathf.Sin(s.FloatT * 3f + i), s.Pos.Z);
                if (melt <= 0) { s.Alive = false; mm.SetInstanceTransform(i, Mg.Hidden); continue; }
                mm.SetInstanceTransform(i, new Transform3D(new Basis(s.Axis, s.Angle * 0.2f).Scaled(new Vector3(1, 0.5f, 1) * s.Scale * melt), fp));
                continue;
            }
            s.Vel.Y -= 11f * dt;
            s.Pos += s.Vel * dt;
            s.Angle += s.Spin * dt;
            if (OverShore(s.Pos) && s.Pos.Y < ShoreH(new Vector2(s.Pos.X, s.Pos.Z).Length()))
            {
                // thud on the snow (no splash), then it lies there melting
                s.Float = true; s.OnSnow = true; s.FloatT = 0; s.Vel = Vector3.Zero;
                SnowHit(s.Pos, 0.05f, Fx.Rand(0, 1) < 0.2f);
                continue;
            }
            if (s.Pos.Y < WaterY)
            {
                // plop: a small splash (sound only now and then, ripples via Splash), then it floats and melts
                s.Float = true;
                s.FloatT = 0;
                var outDir = new Vector3(s.Pos.X, 0, s.Pos.Z).Normalized();
                s.Vel = outDir * Fx.Rand(0.15f, 0.35f);
                if (i % 4 == 0) Splash(s.Pos, 0.12f, Fx.Rand(0, 1) < 0.3f);   // every 4th: a real splash (particles, ripple)
                else for (int q = 0; q < 2; q++) Fx.Emit(MgParticles.Shape.Dot, new Vector3(s.Pos.X, WaterTop, s.Pos.Z), new Vector3(Fx.Rand(-0.8f, 0.8f), Fx.Rand(1.5f, 2.5f), Fx.Rand(-0.8f, 0.8f)), new Color("DDF3FF"), 0.35f, 0.1f, 0.05f, 12f);
                continue;
            }
            mm.SetInstanceTransform(i, new Transform3D(new Basis(s.Axis, s.Angle).Scaled(Vector3.One * s.Scale), s.Pos));
        }
    }

    private float _camLift;
    private void UpdateCamera(double dt, bool snap)
    {
        // frame the players that are still rolling (plus a margin so the nearby rim shows), never more than the rink
        Vector3 cen = Vector3.Zero; int alive = 0;
        foreach (var b in _order) if (b.State is 0 or 1 or 4 && !b.Lost) { cen += new Vector3(b.Pos.X, 0, b.Pos.Z); alive++; }
        if (alive > 0) cen /= alive;
        cen *= 0.75f;
        float spread = 0;
        foreach (var b in _order) if (b.State is 0 or 1 or 4 && !b.Lost) spread = Mathf.Max(spread, new Vector2(b.Pos.X - cen.X, b.Pos.Z - cen.Z).Length());
        float full = Mathf.Max(_radius, 2.6f) + 0.9f;
        float targetR = alive > 0 ? Mathf.Clamp(spread + 1.9f, 3.2f, full + cen.Length()) : full;
        if (snap || Age < IntroSeconds) { targetR = full; cen = Vector3.Zero; }
        _camR = snap ? targetR : Mathf.Lerp(_camR, targetR, Mg.Damp(targetR > _camR ? 3.5f : 1.2f, dt));
        _camCen = snap ? cen : _camCen.Lerp(cen, Mg.Damp(1.8f, dt));
        // a ball high in the air (launches reach ~3 m): open up a little and lift the focus so it stays in view
        float high = 0;
        foreach (var b in _order) if (b.State == 4 && !b.Lost) high = Mathf.Max(high, b.Pos.Y - BallR);
        _camLift = Mathf.Lerp(_camLift, Mathf.Min(high, 3.5f), Mg.Damp(high > _camLift ? 4f : 1.5f, dt));
        float k = Intro;
        float pitch = Mathf.DegToRad(Mathf.Lerp(24, 52, k));
        float yaw = Mathf.DegToRad(Mathf.Lerp(-70, 0, k));
        float dist = (2.55f * _camR + 2.5f) * Mathf.Lerp(0.72f, 1f, k);
        dist *= 1 + 0.07f * _camLift;
        Vector3 focus = _camCen + new Vector3(0, 0, _camR * 0.04f);
        focus.Y += 0.4f * _camLift;
        if (Ended && _winners.Count > 0)
        {
            Vector3 c = Vector3.Zero;
            foreach (var w in _winners) c += w.Pos;
            c /= _winners.Count;
            // finale: zoom in and come down to the winners' level, framing them face-on (they turn to the camera)
            float wsp = 1.3f;
            foreach (var w in _winners) wsp = Mathf.Max(wsp, (w.Pos - c).Length() + 1.2f);
            float e = Mg.Smooth((float)EndAge / 1.6f);
            focus = focus.Lerp(c + new Vector3(0, 0.45f, 0), e);
            dist = Mathf.Lerp(dist, 2.2f * wsp + 1.8f, e);
            pitch = Mathf.Lerp(pitch, Mathf.DegToRad(14), e);
            yaw += e * 0.25f * Mathf.Sin((float)EndAge * 0.5f);
        }
        _camFocus = snap ? focus : _camFocus.Lerp(focus, Mg.Damp(4, dt));
        var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        _cam.Position = _camFocus + dir * dist;
        _cam.LookAt(_camFocus, Vector3.Up);
        _cam.Position += _cam.Basis * ShakeOffset(dist, _cam.Fov);
    }

}
