using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Trapdoor Twirl 陷阱轉轉樂: a round music-box stage floating over a cloud sea. Ring floor of wooden toy tiles
/// around a giant slowly spinning Christmas tree; the danger wedge sweeps as a hot spotlight, the countdown stamps
/// big numbers on the tree, then the wedge opens (two trapdoor flaps swing down) and whoever stands there drops.
/// Sim → Godot: (x, y, z) → (x, y, −z); a sim angle θ is the direction (cos θ, 0, −sin θ).
/// </summary>
[MinigameView("trapdoor")]
public partial class TrapdoorView : MgView
{
    private sealed class Runner
    {
        public int Id, Slot, Seat, State = -1;
        public MgChibi Chibi = null!;
        public MgNameTag Tag = null!;
        public Vector3 Pos;
        public float Yaw, Pop;
        // shove: the shover's lunge, the victim's stumble (seconds since, < 0 = none) and push direction / strength
        public float LungeT = -1, StumbleT = -1, StumbleK;
        public Vector3 StumbleDir;
        public bool Seen, Gone, Lost;
    }

    private readonly Dictionary<int, Runner> _runners = new();
    private readonly List<Runner> _order = new();
    private readonly Dictionary<int, int> _idx = new();
    private TrapdoorFrame? _prev, _cur, _idxFor;
    private Camera3D _cam = null!;
    protected override Camera3D? SharedCamera => _cam;
    private ShaderMaterial _floorMat = null!;
    private Node3D _tree = null!, _star = null!, _flapRoot = null!;
    private readonly List<(Node3D hinge, float sign)> _flaps = new();
    private MultiMeshInstance3D _shadows = null!, _rings = null!;
    private Label _count = null!, _wave = null!;
    private float _ri = TrapdoorTwirl.PillarRadius, _ro, _flapSw = -1, _show, _zoom;
    private int _flapK = -1, _lastCd = -1, _lastWave = -1;
    private string _phase = "";
    private float _countPunch;
    private Vector3 _zoomDir;
    private float _size = 1.12f, _treeH = 1;
    private readonly List<Runner> _winners = new();
    private readonly List<MgNameTag> _tagList = new();
    private double _confettiT;

    protected override void Build()
    {
        _ro = TrapdoorTwirl.OuterRadius(N);
        _size = N <= 8 ? 1.7f : N <= 16 ? 1.5f : 1.3f;
        Mg.Music("trapdoor");

        AddChild(Mg.SkyDome(500, Mg.Mat("mg_sky", ("horizon", -0.25f), ("aurora", 0.8f))));
        AddChild(new MeshInstance3D
        {
            Name = "Clouds",
            Mesh = new PlaneMesh { Size = new Vector2(700, 700), SubdivideWidth = 16, SubdivideDepth = 16 },
            MaterialOverride = Mg.Mat("mg_clouds", ("base", new Color("6F63C9")), ("puff", new Color("F3EEFF")), ("scale", 0.1f), ("far_color", new Color("8478D8")), ("far_start", 60f), ("far_end", 330f)),
            Position = new Vector3(0, -9, 0),
        });

        // floor (flat annulus; the shader draws tiles and the danger wedge and cuts the open sector)
        _floorMat = Mg.Mat("trapdoor_floor", ("ri", _ri), ("ro", _ro));
        var ring = new MgMesh();
        const int Seg = 128;
        for (int s = 0; s < Seg; s++)
        {
            float a0 = Mathf.Tau * s / Seg, a1 = Mathf.Tau * (s + 1) / Seg;
            Vector3 P(float r, float a) => new(Mathf.Cos(a) * r, 0, -Mathf.Sin(a) * r);
            ring.Quad(P(_ri - 0.05f, a0), P(_ri - 0.05f, a1), P(_ro, a1), P(_ro, a0), Colors.White, false, Vector3.Up);
        }
        AddChild(ring.Instance(_floorMat, "Floor"));

        BuildStage();
        BuildTree();

        _flapRoot = new Node3D { Name = "Flaps" };
        AddChild(_flapRoot);

        _shadows = Mg.Multi(Mg.GroundQuad(), N, Mg.Flat(new Color(Mg.Ink, 0.36f), soft: 0.6f), "Shadows");
        _rings = Mg.Multi(Mg.GroundQuad(), N, Mg.Flat(null, soft: 0.08f, ring: 0.62f), "Rings");
        AddChild(_shadows);
        AddChild(_rings);

        for (int i = 0; i < N; i++)
        {
            var p = Participants[i];
            int seat = Seat(i);
            var r = new Runner { Id = p.Id, Slot = i, Seat = seat };
            r.Chibi = MgChibi.Create(p.AvatarId, seat, N > 16 ? 1.6f : 1.3f, emotes: N <= 16);
            r.Chibi.Scale = Vector3.One * _size;
            AddChild(r.Chibi);
            r.Chibi.Base("idle");
            r.Chibi.Play("idle");
            r.Chibi.Desync(Mg.Hash(i * 13 + 5));
            float a = Mathf.Tau * i / Math.Max(1, N);
            r.Pos = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (_ri + _ro) * 0.5f;
            r.Chibi.Position = r.Pos;
            r.Chibi.FaceTo(r.Pos);
            r.Tag = AddTag(seat, p.Id);
            _tagList.Add(r.Tag);
            r.Tag.Visible = false;
            _rings.Multimesh.SetInstanceColor(i, Mg.Lin(Mg.SlotColor(seat)));
            _runners[p.Id] = r;
            _order.Add(r);
        }

        // countdown numerals on the pillar + wave tag
        _count = new Label
        {
            Name = "Countdown",
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { Font = Mg.Font, FontSize = 250, FontColor = Mg.Gold, OutlineSize = 36, OutlineColor = Mg.Ink, ShadowSize = 14, ShadowColor = new Color(1, 1, 1, 0.95f), ShadowOffset = Vector2.Zero },
            Size = new Vector2(400, 320),
            PivotOffset = new Vector2(200, 160),
            Visible = false,
        };
        Hud2D.AddChild(_count);
        _wave = new Label
        {
            Name = "Wave",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { Font = Mg.Font, FontSize = 40, FontColor = Mg.Cream, OutlineSize = 14, OutlineColor = Mg.Ink },
            Size = new Vector2(560, 56),
            Visible = false,
        };
        Hud2D.AddChild(_wave);
        _toast = new Label
        {
            Name = "GoToast", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            LabelSettings = new LabelSettings { Font = Mg.Font, FontSize = 72, FontColor = Mg.Gold, OutlineSize = 22, OutlineColor = Mg.Ink, ShadowSize = 10, ShadowColor = new Color(1, 1, 1, 0.95f), ShadowOffset = Vector2.Zero },
        };
        _toast.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        _toast.OffsetTop = 84; _toast.OffsetBottom = 190;
        _toast.ZIndex = 20;       // above the name tags
        Hud2D.AddChild(_toast);


        AddChild(Fx);
        _cam = new Camera3D { Name = "Camera", Fov = 35, Near = 0.5f, Far = 1200, Current = true };
        AddChild(_cam);
        UpdateCamera(0.016);
    }

    private void BuildStage()
    {
        // the music box under the floor
        var box = new MgMesh();
        float ro = _ro;
        // the doors hang straight down from their radial hinges (up to L deep), so the box keeps a straight wall that deep before it tapers
        float L = _ro * 0.72f;      // a quarter door hanging from its radial edge reaches ≈ ro·sin 45° down
        box.Lathe([new Vector2(ro + 0.02f, 0.0f), new Vector2(ro + 0.42f, -0.02f), new Vector2(ro + 0.42f, -0.5f), new Vector2(ro + 0.36f, -0.75f), new Vector2(ro + 0.36f, -L - 0.4f),
                new Vector2(ro * 0.92f, -L - 1.3f), new Vector2(ro * 0.9f, -L - 1.7f), new Vector2(ro * 0.6f, -L - 3.2f), new Vector2(ro * 0.56f, -L - 3.6f), new Vector2(ro * 0.2f, -L - 5.2f), new Vector2(0.05f, -L - 6.8f)],
            Vector3.Zero, Mg.Red, 72,
            [Mg.Gold, Mg.Gold, Mg.Red, Mg.Berry, Mg.Red, Mg.Red, Mg.Gold, Mg.Twilight, Mg.Gold, Mg.Twilight, Mg.Midnight], flip: true);
        // candy posts on the rim
        int posts = Mathf.Clamp((int)(Mathf.Tau * ro / 2.4f), 8, 28);
        for (int k = 0; k < posts; k++)
        {
            float a = Mathf.Tau * k / posts;
            var pos = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (ro + 0.24f);
            for (int j = 0; j < 4; j++) box.Cyl(0.1f, 0.1f, 0.16f, pos + new Vector3(0, 0.08f + j * 0.16f, 0), j % 2 == 0 ? Mg.Snow : Mg.Red, 8);
            box.Sphere(0.15f, pos + new Vector3(0, 0.74f, 0), k % 2 == 0 ? Mg.Gold : Mg.Pine, null, 8);
        }
        // a few gift islands floating around for depth
        for (int k = 0; k < 7; k++)
        {
            float a = Mathf.Tau * k / 7 + 0.4f;
            float rr = ro + 5 + Mg.Hash(k * 7) * 5;
            var pos = new Vector3(Mathf.Cos(a) * rr, -2.5f - Mg.Hash(k * 3) * 3, Mathf.Sin(a) * rr);
            box.Sphere(1.5f, pos + new Vector3(0, -0.5f, 0), Mg.Frost, new Vector3(1.5f, 0.6f, 1.5f), 12);
            float s = 1.0f + Mg.Hash(k * 11) * 0.8f;
            box.Gift(pos + new Vector3(0, 0.2f, 0), new Vector3(s, s * 0.85f, s), Mg.Party[k % 7], k % 2 == 0 ? Mg.Gold : Mg.Snow, k * 40);
            if (k % 2 == 0) box.Pine(pos + new Vector3(1.3f, 0.1f, 0.4f), 2.4f, 0.8f);
        }
        AddChild(box.Instance(Mg.Toon(null, 0.035f), "MusicBox"));

        // the pit seen through open trapdoors
        var pit = new MgMesh();
        pit.Lathe([new Vector2(0.05f, -L - 1.6f), new Vector2(ro * 0.55f, -L - 1.4f), new Vector2(ro * 0.93f, -L - 0.6f), new Vector2(ro + 0.3f, -L - 0.2f), new Vector2(ro + 0.3f, -0.3f), new Vector2(ro + 0.01f, -0.02f)],
            Vector3.Zero, Mg.Ink, 48, [new Color("FF8A1F"), new Color("D9452E"), new Color("B81F3A"), new Color("8A2552"), new Color("5A2A5E"), new Color("3A2348")], flip: true);
        // pillar shaft below the floor
        pit.Cyl(_ri - 0.06f, _ri - 0.3f, L + 1.6f, new Vector3(0, -(L + 1.6f) / 2, 0), new Color("6E4322"), 32);
        AddChild(pit.Instance(new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        }, "Pit"));

        // string lights round the rim
        int n = (int)(Mathf.Tau * ro / 0.75f);
        var bulbs = Mg.Multi(new SphereMesh { Radius = 0.12f, Height = 0.24f, RadialSegments = 8, Rings = 4 }, n, Mg.Mat("mg_toon", ("twinkle", 1f), ("shade_value", 1f)), "Bulbs");
        for (int k = 0; k < n; k++)
        {
            float a = Mathf.Tau * k / n;
            float sag = 0.62f - 0.16f * Mathf.Abs(Mathf.Sin(a * posts / 2f));
            bulbs.Multimesh.SetInstanceTransform(k, new Transform3D(Basis.Identity, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (ro + 0.26f) + new Vector3(0, sag, 0)));
            bulbs.Multimesh.SetInstanceColor(k, Mg.Lin(Mg.Party[k % 7]));
        }
        AddChild(bulbs);
    }

    private void BuildTree()
    {
        _tree = new Node3D { Name = "Tree" };
        AddChild(_tree);
        var t = new MgMesh();
        float r = _ri;
        // music-box drum
        t.Lathe([new Vector2(r, 0f), new Vector2(r, 0.62f), new Vector2(r - 0.12f, 0.8f), new Vector2(r - 0.5f, 0.86f)], Vector3.Zero, Mg.Red, 48,
            [Mg.Berry, Mg.Red, Mg.Gold, Mg.Gold]);
        for (int k = 0; k < 16; k++)
        {
            float a = Mathf.Tau * k / 16;
            t.Sphere(0.16f, new Vector3(Mathf.Cos(a) * (r + 0.02f), 0.34f, Mathf.Sin(a) * (r + 0.02f)), k % 2 == 0 ? Mg.Snow : Mg.Gold, new Vector3(1, 1, 1), 8);
        }
        // tiers
        float[] rad = [2.05f, 1.72f, 1.36f, 0.98f];
        float[] y0 = [0.8f, 1.6f, 2.35f, 3.05f];
        for (int k = 0; k < 4; k++)
        {
            float h = 1.35f;
            t.Cyl(0.12f, rad[k], h, new Vector3(0, y0[k] + h / 2, 0), k % 2 == 0 ? Mg.Pine : new Color("2FC578"), 24);
            t.Torus(rad[k] - 0.2f, rad[k] + 0.02f, new Vector3(0, y0[k] + 0.04f, 0), Mg.Frost, null, 24, 8);
            int nb = 8 - k;
            for (int j = 0; j < nb; j++)
            {
                float a = Mathf.Tau * (j + 0.5f * k) / nb;
                float br = rad[k] * 0.78f;
                t.Sphere(0.2f - k * 0.02f, new Vector3(Mathf.Cos(a) * br, y0[k] + 0.42f, Mathf.Sin(a) * br), Mg.Party[(j + k * 2) % 7], null, 10);
            }
        }
        _tree.AddChild(t.Instance(Mg.Toon(null, 0.035f), "TreeMesh"));
        _treeH = Mathf.Clamp(0.8f + 0.06f * (_ro - 7f), 0.8f, 1.0f);   // low: the camera is flat, players behind must show
        _tree.Scale = new Vector3(1, _treeH, 1);
        _star = new Node3D { Name = "Star", Position = new Vector3(0, 4.75f * _treeH, 0) };
        _star.AddChild(new MgMesh().Star(0.62f, 0.28f, 0.2f, Vector3.Zero, Mg.Gold).Instance(Mg.Toon(null, 0.03f), "StarMesh"));
        AddChild(_star);
    }

    private void BuildFlaps(int k, float sw)
    {
        foreach (var c in _flapRoot.GetChildren()) c.QueueFree();
        _flaps.Clear();
        _flapK = k; _flapSw = sw;
        // PROTOCOL trapdoor: every open quarter is a pair of doors hinged on the quarter's two radial side edges, meeting
        // at its centre line (a three-quarter go = three quarter doors, six flaps). Both swing down by the sim's `fa`.
        // double-sided (a hanging or tilting door shows both faces; the toon material culled the top face from this camera)
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, NextPass = Mg.Outline(0.03f),
        };
        int q = Math.Max(1, Mathf.RoundToInt(sw / (Mathf.Tau / 4)));
        float sub = sw / q, e = 0.006f;
        var meshA = new MgMesh().Wedge(_ri + 0.01f, _ro, e, sub / 2 - e, 0.2f, new Color("FFD9A0"), 10).Build();
        var meshB = new MgMesh().Wedge(_ri + 0.01f, _ro, -sub / 2 + e, -e, 0.2f, new Color("FFD9A0"), 10).Build();
        for (int s = 0; s < k; s++)
        {
            for (int j = 0; j < q; j++)
            {
                foreach (float sign in new[] { -1f, 1f })
                {
                    var pivot = new Node3D();
                    var hinge = new Node3D();
                    hinge.AddChild(new MeshInstance3D { Mesh = sign < 0 ? meshA : meshB, MaterialOverride = mat, Position = new Vector3(0, -0.005f, 0) });
                    pivot.AddChild(hinge);
                    pivot.SetMeta("sector", s);
                    pivot.SetMeta("sign", sign);
                    // hinge line: this door's radial side edge, relative to the sector centre
                    pivot.SetMeta("off", (j - (q - 1) * 0.5f) * sub + sign * sub / 2);
                    _flapRoot.AddChild(pivot);
                    _flaps.Add((hinge, sign));
                }
            }
        }
    }
    private float _faNow;

    protected override void OnSimFrame(JsonElement frame)
    {
        var f = Frame<TrapdoorFrame>(frame);
        if (f is null || f.Pl is null) return;
        if (Clock.OnFrame(f.T)) { _prev = _cur ?? f; _cur = f; }
        foreach (var e in Events.Take(f.Ev)) OnEvent(e, f);
    }

    private void OnEvent(FrameEvent e, TrapdoorFrame f)
    {
        _runners.TryGetValue(e.P, out var r);
        switch (e.K)
        {
            case "brake":
                // the wheel starts slowing down: it will stop exactly when the countdown reaches zero
                Mg.Sfx("rank_move", -4, 0.8f, 0.3);
                Shake(0.25f);
                break;
            case "count":
                Mg.Sfx("wave_start", -2);
                break;
            case "freeze":
                Mg.Sfx("danger_freeze");
                Mg.Sfx("trapdoor_clunk", 0, 1, 0.2);
                Shake(0.8f);
                _zoom = 1;
                // relief hop for everybody who was not standing on the wedge
                foreach (var o in _order)
                    if (o.State is 0 or 1 && !o.Gone && !InDanger(o.Pos)) o.Chibi.React(MgMood.Cheer, 0.7f + Mg.Hash(o.Slot) * 0.3f);
                _zoomDir = Dir(f.A) * (_ri + _ro) * 0.5f;
                for (int s = 0; s < f.K; s++)
                {
                    float a = f.A + Mathf.Tau * s / Math.Max(1, f.K);
                    for (int j = 0; j < 10; j++)
                    {
                        float aa = a + Fx.Rand(-f.Sw / 2, f.Sw / 2), rr = Fx.Rand(_ri + 0.3f, _ro - 0.3f);
                        Fx.Emit(MgParticles.Shape.Puff, Dir(aa) * rr + new Vector3(0, 0.1f, 0), new Vector3(0, Fx.Rand(0.5f, 1.5f), 0), new Color("FFD9B0"), 0.7f, 0.4f, 1.1f, 0, 1, 0, 0.7f);
                    }
                }
                break;
            case "fell":
                if (r is null) break;
                Log.Info("mg", $"trapdoor: player {r.Id} fell at ({r.Pos.X:0.00}, {r.Pos.Z:0.00}) r={Mathf.Sqrt(r.Pos.X * r.Pos.X + r.Pos.Z * r.Pos.Z):0.00}");
                Mg.Sfx("elimination_fall", -3, 1f + Fx.Rand(-0.1f, 0.1f), 0.1);
                Fx.Hit(r.Pos + new Vector3(0, 0.6f, 0), 0.9f, 2);
                if (!Practice) r.Tag.SetDimmed(true);
                break;
            case "shove":
                if (r is null) break;
                r.LungeT = 0;
                r.Chibi.React(MgMood.Effort, 0.4f);           // effort lean = the push pose
                {
                    // a small whoosh arc in front of the shover
                    var fwd = new Vector3(Mathf.Sin(r.Yaw), 0, Mathf.Cos(r.Yaw));
                    var side = new Vector3(fwd.Z, 0, -fwd.X);
                    for (int i = 0; i < (N > 20 ? 4 : 7); i++)
                    {
                        float u = i / (N > 20 ? 3f : 6f) - 0.5f;
                        var at = r.Pos + fwd * (0.55f * _size - Mathf.Abs(u) * 0.25f) + side * u * 0.9f * _size + Vector3.Up * 0.55f * _size;
                        Fx.Emit(MgParticles.Shape.Dot, at, fwd * 2.2f, Colors.White, 0.22f, 0.12f, 0.03f, 0, 2, 0, 0.9f);
                    }
                }
                Mg.Sfx("dash_whoosh", N > 16 ? -10 : -6, 1.25f, 0.06);
                break;
            case "shoved":
                if (r is null) break;
                {
                    float k = Mathf.Clamp((e.V ?? 2.5f) / 5f, 0.2f, 1f);
                    r.StumbleT = 0;
                    r.StumbleK = k;
                    Log.Info("mg", $"trapdoor: player {r.Id} shoved ({e.V ?? 0:0.0} m/s)");
                    // pushed away from the nearest shover (whoever lunged most recently close by)
                    Runner? by = null; float bd = 9f;
                    foreach (var o in _order) if (o != r && o.LungeT is >= 0 and < 0.3f) { float d2 = (o.Pos - r.Pos).LengthSquared(); if (d2 < bd) { bd = d2; by = o; } }
                    var away = by is null ? new Vector3(-Mathf.Sin(r.Yaw), 0, -Mathf.Cos(r.Yaw)) : (r.Pos - by.Pos) with { Y = 0 };
                    r.StumbleDir = away.LengthSquared() > 1e-4f ? away.Normalized() : Vector3.Back;
                    r.Chibi.React(MgMood.Shock, 0.5f + 0.4f * k);
                    for (int i = 0; i < 3 + (int)(k * 4); i++)
                        Fx.Emit(MgParticles.Shape.Puff, r.Pos + new Vector3(Fx.Rand(-0.2f, 0.2f), 0.06f, Fx.Rand(-0.2f, 0.2f)), r.StumbleDir * Fx.Rand(0.4f, 1.2f) + Vector3.Up * 0.3f, new Color("F1D2A6"), 0.45f, 0.14f, 0.38f, 0, 1.5f, 0, 0.7f);
                    if (k > 0.5f) Fx.Hit(r.Pos + Vector3.Up * 0.9f * _size, 0.5f + 0.4f * k, 2 + (int)(k * 3));
                    Mg.Sfx("bump", (N > 16 ? -10 : -5) + 3 * k, 1.15f - 0.15f * k, 0.06);
                }
                break;
            case "flung":
                if (r is null) break;
                r.Chibi.React(MgMood.Shock, 0.8f);
                Fx.Puff(r.Pos + new Vector3(0, 0.15f, 0), 0.7f, 5, new Color("F1D2A6"));
                Mg.Sfx("boing", -5, 1.1f, 0.1);
                break;
            case "land":
                if (r is null) break;
                Fx.Puff(r.Pos + new Vector3(0, 0.1f, 0), 0.6f, 4, new Color("FFE2C2"));
                Mg.Sfx("cube_land", -8, 0.9f, 0.1);
                break;
            case "spawn":
                if (r is null) break;
                r.Tag.SetDimmed(false);
                r.Seen = false;
                r.Gone = false;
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
        foreach (var r in _order)
        {
            if (r.State is not (0 or 1 or 2) || r.Gone) continue;
            if (r.State != 2 && (winnerIds is null || winnerIds.Contains(r.Id))) { _winners.Add(r); r.Chibi.Celebrate(); r.Tag.Punch(); }
            else
            {
                // dropped in the very last tick: that frame never arrived, so finish it here
                r.Lost = true;
                r.Gone = true;
                Fx.Hit(r.Pos + new Vector3(0, 0.6f, 0), 1.0f, 3);
                Fx.Puff(r.Pos + new Vector3(0, 0.4f, 0), 1.5f, 9, new Color("FFE2C2"));
                r.Tag.SetDimmed(true);
                r.Chibi.Visible = false;
                _shadows.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
                _rings.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
            }
        }
        _wave.Visible = false;
        _count.Visible = false;
        Mg.Sfx("whistle_end");
        if (_winners.Count > 0) Mg.Sfx("cheer_big", -2);
    }

    /// <summary>True when a floor position lies in a danger sector of the newest frame.</summary>
    private bool InDanger(Vector3 pos)
    {
        if (_cur is null) return false;
        float an = Mathf.Atan2(-pos.Z, pos.X);
        float seg = Mathf.Tau / Math.Max(1, _cur.K);
        float d = Mathf.Abs(Mathf.PosMod(an - _cur.A + seg / 2, seg) - seg / 2);
        return d <= _cur.Sw / 2;
    }

    /// <summary>Prize-wheel feel: a click each time the wedge passes a tile seam (24 per turn; the clicks slow down with the
    /// wheel), smoothed speed for the streak in the floor shader.</summary>
    private void Wheel(float ang, float av, float dt, string phase)
    {
        _wheelAv = Mathf.Lerp(_wheelAv, av, Mg.Damp(14, dt));
        if (phase is not ("sweep" or "count") || Ended) { _wheelStep = int.MinValue; return; }
        int step = Mathf.FloorToInt(ang / (Mathf.Tau / 24f));
        float sp = Mathf.Abs(av);
        // above ≈5.5 rad/s (goes 2–6 start at 5.8–9 rad/s) 24 clicks a turn would be 21–34 a second, faster than the sfx
        // throttle lets through (uneven rattle): click on every second seam there, which keeps a steady 12–17 Hz
        bool seam = sp < 5.5f ? step != _wheelStep : (step >> 1) != (_wheelStep >> 1);
        if (_wheelStep != int.MinValue && seam && sp > 0.05f)
        {
            Mg.Sfx("danger_tick", Mathf.Lerp(-11, -6, Mathf.Clamp(1 - sp / 8f, 0, 1)), Mathf.Clamp(0.9f + sp * 0.06f, 0.9f, 1.6f), 0.04);
            // a little spark on the pillar rim at the leading edge
            if (sp < 6 || Fx.Rand(0, 1) < 0.3f)
            {
                float lead = ang + Mathf.Sign(av) * (_cur?.Sw ?? 0) * 0.5f;
                Fx.Emit(MgParticles.Shape.Sparkle, Dir(lead) * (_ri + 0.15f) + new Vector3(0, 0.12f, 0), new Vector3(0, 1.2f, 0), Mg.Gold, 0.3f, 0.35f, 0.05f);
            }
        }
        _wheelStep = step;
    }
    private float _wheelAv, _safeGlow, _trapShown = -1, _toastT, _wavePunch;
    private Label _toast = null!;
    private int _wheelStep = int.MinValue;

    private static Vector3 Dir(float simAngle) => new(Mathf.Cos(simAngle), 0, -Mathf.Sin(simAngle));

    protected override void Draw(double dt)
    {
        float fdt = (float)dt;
        _tree.RotateY(fdt * 0.25f);
        _star.RotateY(fdt * 1.6f);
        _star.Position = new Vector3(0, 4.75f * _treeH + 0.08f * Mathf.Sin((float)Age * 2), 0);

        if (_cur is not null && _prev is not null)
        {
            var c = _cur;
            float alpha = Clock.Alpha(_prev.T, c.T);
            // roulette wheel: integrate the angle from the previous frame with its velocity and the deceleration between the
            // two frames (a plain angle lerp would take the short way round when the wedge spins fast)
            float span = Math.Max(1, c.T - _prev.T) / 60f, tt = alpha * span;
            float ang, avNow;
            if (c.Ph == _prev.Ph && (c.Av != 0 || _prev.Av != 0))
            {
                float accel = _prev.Aa != 0 ? _prev.Aa : (c.Av - _prev.Av) / span;
                // while braking, never extrapolate past the stop (the wheel would creep backwards at 9 rad/s starts)
                if (accel * _prev.Av < 0) tt = Mathf.Min(tt, Mathf.Abs(_prev.Av / accel));
                ang = _prev.A + _prev.Av * tt + 0.5f * accel * tt * tt;
                avNow = _prev.Av + accel * Mathf.Min(tt, span);
                // stay locked to the sim: correct toward the frame angle as the interval completes
                ang += Mathf.AngleDifference(_prev.A + (_prev.Av + c.Av) * 0.5f * span, c.A) * Mathf.Min(alpha, 1);
            }
            else { ang = c.Ph == _prev.Ph ? Mathf.LerpAngle(_prev.A, c.A, Mathf.Min(alpha, 1)) : c.A; avNow = 0; }
            Wheel(ang, avNow, fdt, c.Ph ?? "");
            _faNow = c.Ph == _prev.Ph || c.Fa > 0 ? Mathf.Lerp(_prev.Fa, c.Fa, Mathf.Min(alpha, 1)) : c.Fa;
            if (c.K != _flapK || !Mathf.IsEqualApprox(c.Sw, _flapSw)) BuildFlaps(c.K, c.Sw);
            UpdateFloor(c, ang, fdt);

            if (!ReferenceEquals(_idxFor, _prev))
            {
                _idx.Clear();
                for (int i = 0; i < _prev.Pl.Length; i++) _idx[_prev.Pl[i].Id] = i;
                _idxFor = _prev;
            }
            foreach (var pl in c.Pl)
            {
                if (!_runners.TryGetValue(pl.Id, out var r)) continue;
                var p = _idx.TryGetValue(pl.Id, out int pi) ? _prev.Pl[pi] : pl;
                DrawRunner(r, p, pl, alpha, dt);
            }
        }

        UpdateCamera(dt);
        foreach (var r in _order)
        {
            if (r.State == 3 || r.State < 0 || r.Gone) { r.Tag.Visible = false; continue; }
            r.Tag.Follow(_cam, r.Pos + new Vector3(0, _size * 1.08f, 0), 3);
        }
        DeclutterTags(_tagList, t => Ended && _winners.Exists(w => w.Tag == t));
        // countdown numerals stick to the tree
        if (_count.Visible || _wave.Visible)
        {
            var sc = ScreenCam;
            Vector2 vp = sc.GetViewport().GetVisibleRect().Size;
            Vector2 k = Hud2D.Size / vp;
            Vector2 p = sc.UnprojectPosition(new Vector3(0, 2.7f * _treeH, 0)) * k;
            _count.Position = p - _count.Size / 2;
            _countPunch = Mathf.Max(0, _countPunch - fdt * 3.2f);
            float s = 1 + 0.6f * _countPunch * _countPunch;
            _count.Scale = new Vector2(s, s);
            Vector2 w = sc.UnprojectPosition(new Vector3(0, 0.45f, _ri)) * k;
            _wave.Position = w - new Vector2(_wave.Size.X / 2, _wave.Size.Y / 2);
            _wavePunch = Mathf.Max(0, _wavePunch - fdt * 2.5f);
            _wave.PivotOffset = _wave.Size / 2;
            _wave.Scale = Vector2.One * (1 + 0.5f * _wavePunch * _wavePunch);

        }
        if (_toastT > 0)
        {
            _toastT -= fdt;
            _toast.PivotOffset = _toast.Size / 2;
            _toast.Scale = Vector2.One * (0.6f + 0.4f * Mg.EaseOutBack(Mathf.Clamp((2.6f - _toastT) / 0.28f, 0, 1)));
            _toast.Modulate = new Color(1, 1, 1, Mathf.Clamp(_toastT / 0.3f, 0, 1));
            if (_toastT <= 0 || Ended) _toast.Visible = false;
        }
        Snowfall(dt, new Vector3(0, 7, 0),
 new Vector3(_ro + 4, 6, _ro + 4), 22, 0.14f, 1.5f);
        if (Ended && _winners.Count > 0)
        {
            KeepClear(_cam, _winners.ConvertAll(w => w.Pos + new Vector3(0, _size * 0.5f, 0)));
            _confettiT -= dt;
            if (_confettiT <= 0 && EndAge < 5)
            {
                _confettiT = 0.6;
                foreach (var w in _winners) Fx.Confetti(w.Pos + new Vector3(0, 0.3f, 0), _winners.Count > 6 ? 12 : 36, 7f);
                Fx.Confetti(new Vector3(0, 4.8f * _treeH, 0), 40, 8f, 0.9f);
                Mg.Sfx("confetti", -4, 1, 0.4);
            }
        }
    }

    private void UpdateFloor(TrapdoorFrame c, float ang, float dt)
    {
        string ph = c.Ph ?? "";
        if (ph != _phase)
        {
            if (_phase == "drop") Mg.Sfx("trapdoor_reset", -3);
            _phase = ph;
            _lastCd = -1;
        }
        float mode = ph switch { "sweep" => 1, "count" => 2, "drop" => 3, _ => 0 };
        float showTarget = ph == "rest" ? 0 : 1;
        _show = Mathf.MoveToward(_show, showTarget, dt * 3);
        float heat = ph == "count" ? Mathf.Clamp(1 - c.Cd / TrapdoorTwirl.CountdownSeconds, 0, 1) : ph == "drop" ? 1 : 0;
        // the open quarters are holes exactly while the sim's flap angle is above 0 (open 0.25 s, drop, close 0.7 s)
        bool open = _faNow > 0.0005f || c.Fa > 0;
        _floorMat.SetShaderParameter("angle", ang);
        // how much of the ring is trap: more than half means the SAFE part is the thing to show (glowing safe zone)
        float trap = Math.Max(1, c.K) * c.Sw / Mathf.Tau;
        _safeGlow = Mathf.MoveToward(_safeGlow, trap > 0.55f && ph != "rest" ? 1 : 0, dt * 2.5f);
        _floorMat.SetShaderParameter("safe_glow", _safeGlow);
        if (_trapShown >= 0 && trap > _trapShown + 0.1f && !Practice && !Ended)
        {
            // the trap count steps up: little fanfare from the tree
            int quarters = Mathf.RoundToInt(trap * 4);
            _toast.Text = I18n.T(quarters >= 3 ? "mgScenes.trapdoor.oneSafe" : "mgScenes.trapdoor.twoTraps");
            _toast.Visible = true;
            _toastT = 2.6f;
            Fx.Confetti(new Vector3(0, 4.8f * _treeH, 0), 46, 8f, 0.95f);
            Fx.Emit(MgParticles.Shape.GroundRing, new Vector3(0, 0.05f, 0), Vector3.Zero, Mg.Gold, 0.7f, _ri * 2, _ro * 2.2f, alpha: 0.9f);   // lies on the stage
            Mg.Sfx("drumroll_end", -3, 1, 0.5);
            Mg.Sfx("crowd_ooh", -6, 1, 0.5);
        }
        _trapShown = trap;

        _floorMat.SetShaderParameter("blur", open ? 0f : Mathf.Clamp(_wheelAv * 0.09f, -0.75f, 0.75f));
        _floorMat.SetShaderParameter("width", c.Sw);
        _floorMat.SetShaderParameter("sectors", Math.Max(1, c.K));
        _floorMat.SetShaderParameter("mode", open ? 3f : mode);
        _floorMat.SetShaderParameter("heat", heat);
        _floorMat.SetShaderParameter("show", open ? 1f : _show);

        // flaps
        _flapRoot.Visible = open;
        if (open)
        {
            foreach (var child in _flapRoot.GetChildren())
            {
                if (child is not Node3D pivot) continue;
                int s = pivot.GetMeta("sector").AsInt32();
                float a = ang + Mathf.Tau * s / Math.Max(1, c.K) + pivot.GetMeta("off").AsSingle();
                pivot.Rotation = new Vector3(0, a, 0);
                // swing about the radial hinge line by exactly the sim's angle (sign: both doors go down)
                if (pivot.GetChildCount() > 0 && pivot.GetChild(0) is Node3D hinge) hinge.Rotation = new Vector3(pivot.GetMeta("sign").AsSingle() * _faNow, 0, 0);
            }
        }

        // countdown numerals
        if (ph == "count")
        {
            int n = Mathf.Clamp((int)Mathf.Ceil(c.Cd), 1, 9);
            if (n != _lastCd)
            {
                _lastCd = n;
                _count.Text = n.ToString();
                _count.LabelSettings.FontColor = n >= 4 ? Mg.Gold : n >= 2 ? Mg.Tangerine : Mg.Red;
                _countPunch = 1;
                _count.Visible = true;
                Mg.Sfx(n % 2 == 1 ? "danger_tick" : "danger_tock", n <= 2 ? 0 : -3, n <= 2 ? 1.12f : 1f);
            }
        }
        else _count.Visible = false;

        if (c.W != _lastWave)
        {
            _lastWave = c.W;
            _wave.Text = Practice ? "" : I18n.T("mgScenes.trapdoor.wave", ("n", c.W), ("total", c.Wn));
            _wave.Visible = !Practice;
            _wavePunch = 1;
        }
    }

    private void DrawRunner(Runner r, TrapPlayer p, TrapPlayer c, float alpha, double dt)
    {
        if (r.Lost) return;
        float fdt = (float)dt;
        int prevState = r.State;
        r.State = c.S;
        if (c.S == 3)
        {
            if (r.Chibi.Visible) r.Chibi.Visible = false;
            _shadows.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
            _rings.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
            return;
        }
        var pp = new Vector3(p.X, p.Y, -p.Z);
        var cp = new Vector3(c.X, c.Y, -c.Z);
        bool jump = !r.Seen || p.S == 3 || (cp - pp).LengthSquared() > 9f;
        Vector3 pos = jump ? cp : pp.Lerp(cp, alpha);
        if (!r.Seen || (prevState == 3 && c.S < 2))
        {
            r.Seen = true;
            r.Gone = false;
            r.Chibi.Visible = true;
            r.Pop = 0;
            Fx.Puff(pos + new Vector3(0, 0.4f, 0), 1.1f, 7);
        }
        r.Pos = pos;
        r.Pop = Mathf.Min(1, r.Pop + fdt * 4);
        float scale = _size * (0.5f + 0.5f * Mg.EaseOutBack(r.Pop));

        if (c.S == 2)
        {
            // dropped: tumble into the glowing pit, then a parachute puff
            if (pos.Y < -2.9f)
            {
                if (!r.Gone)
                {
                    r.Gone = true;
                    r.Chibi.Visible = false;
                    Fx.Puff(new Vector3(pos.X, -2.6f, pos.Z), 1.8f, 9, new Color("FFE2C2"));
                    Fx.Sparks(new Vector3(pos.X, -2.4f, pos.Z), Mg.Gold, 5, 4f, 0.25f, 0.6f);
                }
            }
            else
            {
                r.Chibi.Base("fall");
                r.Chibi.SetMood(MgMood.Shock, body: false);
                r.Chibi.Rotation = new Vector3(0, r.Chibi.Rotation.Y + fdt * 7, 0);
                scale *= Mathf.Clamp(1 + pos.Y * 0.12f, 0.55f, 1);
            }
            r.Chibi.Position = pos;
            r.Chibi.Scale = Vector3.One * scale;
            _shadows.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
            _rings.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
            return;
        }

        r.Chibi.Position = pos;
        r.Chibi.Scale = Vector3.One * scale;
        if (!(Ended && _winners.Contains(r)))
        {
            r.Yaw = Mathf.LerpAngle(r.Yaw, Mathf.Atan2(Mathf.Cos(c.R), -Mathf.Sin(c.R)), Mg.Damp(14, dt));
            r.Chibi.Rotation = new Vector3(0, r.Yaw, 0);
            // shove: a quick lunge forward (view offset, back within 0.3 s); the victim leans back and stumbles
            if (r.LungeT >= 0)
            {
                r.LungeT += fdt;
                float l = Mathf.Sin(Mathf.Clamp(r.LungeT / 0.3f, 0, 1) * Mathf.Pi);
                r.Chibi.Position = pos + new Vector3(Mathf.Sin(r.Yaw), 0, Mathf.Cos(r.Yaw)) * 0.28f * _size * l;
                r.Chibi.Rotation = new Vector3(0.3f * l, r.Yaw, 0);
                if (r.LungeT > 0.3f) r.LungeT = -1;
            }
            if (r.StumbleT >= 0)
            {
                r.StumbleT += fdt;
                float s = Mathf.Exp(-5f * r.StumbleT) * Mathf.Sin(Mathf.Min(r.StumbleT / 0.12f, 1) * Mathf.Pi * 0.5f);
                var tiltAxis = new Vector3(r.StumbleDir.Z, 0, -r.StumbleDir.X);
                r.Chibi.Basis = (new Basis(tiltAxis, -0.5f * r.StumbleK * s) * Basis.FromEuler(new Vector3(0, r.Yaw, 0))).Scaled(Vector3.One * scale);
                r.Chibi.Position += Vector3.Up * 0.12f * r.StumbleK * Mathf.Abs(Mathf.Sin(r.StumbleT * 14f)) * Mathf.Exp(-6f * r.StumbleT);
                if (r.StumbleT > 0.8f) r.StumbleT = -1;
            }
            if (c.S == 4)
            {
                // sliding down a tilted flap: flailing (fall clip), shocked face, slipping feet kick up wood dust
                r.Chibi.Base("fall", 0.8f);
                r.Chibi.SetMood(MgMood.Shock, body: false);
                if (Fx.Rand(0, 1) < fdt * 10) Fx.Emit(MgParticles.Shape.Puff, pos + new Vector3(Fx.Rand(-0.15f, 0.15f), 0.05f, Fx.Rand(-0.15f, 0.15f)), Vector3.Up * 0.4f, new Color("F1D2A6"), 0.4f, 0.12f, 0.3f, 0, 1, 0, 0.6f);
            }
            else if (c.S == 5) { r.Chibi.Base("jump"); r.Chibi.SetMood(MgMood.Shock, body: false); }   // flung by a closing flap
            else
            {
                if (c.S == 1) r.Chibi.Base("run", 1.5f);
                else r.Chibi.Base("idle");
                // nervous while standing on the danger wedge during the countdown
                r.Chibi.SetMood(_phase == "count" && InDanger(pos) ? MgMood.Nervous : MgMood.Neutral, body: false);
            }
        }
        else
        {
            // winners turn to the camera
            r.Yaw = Mathf.LerpAngle(r.Yaw, Mathf.Atan2(_cam.Position.X - pos.X, _cam.Position.Z - pos.Z), Mg.Damp(6, dt));
            r.Chibi.Rotation = new Vector3(0, r.Yaw, 0);
        }
        // shadow + slot ring: on the flap surface while sliding (pos.Y is the sim's height on the flap), on the floor
        // below a hop (smaller and fainter with height), none over an open hole
        bool overHole = c.S == 5 && _faNow > 0.001f && InDanger(pos);
        if (overHole)
        {
            _shadows.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
            _rings.Multimesh.SetInstanceTransform(r.Slot, Mg.Hidden);
            return;
        }
        float gy = c.S == 4 ? pos.Y + 0.03f : 0.03f;
        float hk = c.S == 5 ? Mathf.Clamp(pos.Y / 1.5f, 0, 1) : 0;
        var g = new Vector3(pos.X, gy, pos.Z);
        _shadows.Multimesh.SetInstanceTransform(r.Slot, Mg.Xf(g, 0.95f * _size * (1 - 0.5f * hk)));
        _rings.Multimesh.SetInstanceTransform(r.Slot, Mg.Xf(g + new Vector3(0, 0.01f, 0), 1.15f * _size * (1 - 0.3f * hk)));
    }

    private void UpdateCamera(double dt)
    {
        float k = Intro;
        float R = _ro + 1.0f;
        float pitch = Mathf.DegToRad(Mathf.Lerp(18, 44, k));
        float yaw = Mathf.DegToRad(Mathf.Lerp(80, 0, k) + 2f * Mathf.Sin((float)Age * 0.35f));
        float dist = (2.3f * R + 2.2f) * Mathf.Lerp(0.6f, 1f, k);
        Vector3 focus = new(0, 0.5f, R * 0.06f);
        _zoom = Mathf.Max(0, _zoom - (float)dt * 1.4f);
        if (_zoom > 0)
        {
            float z = Mathf.Sin(Mathf.Min(1, _zoom) * Mathf.Pi);
            dist *= 1 - 0.05f * z;
            focus += _zoomDir * 0.12f * z;
        }
        if (Ended && _winners.Count > 0)
        {
            Vector3 c = Vector3.Zero;
            foreach (var w in _winners) c += w.Pos;
            c /= _winners.Count;
            float e = Mg.Smooth((float)EndAge / 1.8f);
            if (_winners.Count <= 3)
            {
                focus = focus.Lerp(c + new Vector3(0, 0.6f, 0), e);
                dist = Mathf.Lerp(dist, 11f + _winners.Count * 2, e);
                pitch = Mathf.Lerp(pitch, Mathf.DegToRad(30), e);
                yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(c.X, c.Z), e);
            }
            else
            {
                dist *= 1 - 0.12f * e;
                yaw += e * 0.3f * Mathf.Sin((float)EndAge * 0.4f);
            }
        }
        var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        _cam.Position = focus + dir * dist;
        _cam.LookAt(focus, Vector3.Up);
        _cam.Position += _cam.Basis * ShakeOffset(dist, _cam.Fov);
    }
}
