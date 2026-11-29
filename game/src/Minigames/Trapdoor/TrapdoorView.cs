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
        public int Id, Slot, State = -1;
        public MgChibi Chibi = null!;
        public MgNameTag Tag = null!;
        public Vector3 Pos;
        public float Yaw, Pop;
        public bool Seen, Gone, Lost;
    }

    private readonly Dictionary<int, Runner> _runners = new();
    private readonly List<Runner> _order = new();
    private readonly Dictionary<int, int> _idx = new();
    private TrapdoorFrame? _prev, _cur, _idxFor;
    private Camera3D _cam = null!;
    private ShaderMaterial _floorMat = null!;
    private Node3D _tree = null!, _star = null!, _flapRoot = null!;
    private readonly List<(Node3D hinge, float sign)> _flaps = new();
    private MultiMeshInstance3D _shadows = null!, _rings = null!;
    private Label _count = null!, _wave = null!;
    private float _ri = TrapdoorTwirl.PillarRadius, _ro, _flapAngle, _flapSw = -1, _show, _zoom;
    private int _flapK = -1, _lastCd = -1, _lastWave = -1;
    private string _phase = "";
    private float _countPunch;
    private Vector3 _zoomDir;
    private float _size = 1.12f, _treeH = 1;
    private readonly List<Runner> _winners = new();
    private double _confettiT;

    protected override void Build()
    {
        _ro = TrapdoorTwirl.OuterRadius(N);
        _size = N <= 8 ? 1.45f : N <= 16 ? 1.3f : 1.15f;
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
            var r = new Runner { Id = p.Id, Slot = i };
            r.Chibi = MgChibi.Create(p.AvatarId, i, N > 16 ? 1.6f : 1.3f);
            r.Chibi.Scale = Vector3.One * _size;
            AddChild(r.Chibi);
            r.Chibi.Base("idle");
            r.Chibi.Play("idle");
            r.Chibi.Desync(Mg.Hash(i * 13 + 5));
            float a = Mathf.Tau * i / Math.Max(1, N);
            r.Pos = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (_ri + _ro) * 0.5f;
            r.Chibi.Position = r.Pos;
            r.Chibi.FaceTo(r.Pos);
            r.Tag = AddTag(i, p.Id);
            r.Tag.Visible = false;
            _rings.Multimesh.SetInstanceColor(i, Mg.Lin(Mg.SlotColor(i)));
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
            LabelSettings = new LabelSettings { Font = Mg.Font, FontSize = 30, FontColor = Mg.Cream, OutlineSize = 10, OutlineColor = Mg.Ink },
            Size = new Vector2(400, 44),
            Visible = false,
        };
        Hud2D.AddChild(_wave);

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
        box.Lathe([new Vector2(ro + 0.02f, 0.0f), new Vector2(ro + 0.42f, -0.02f), new Vector2(ro + 0.42f, -0.5f), new Vector2(ro + 0.1f, -0.75f), new Vector2(ro * 0.92f, -1.7f),
                new Vector2(ro * 0.9f, -2.1f), new Vector2(ro * 0.6f, -3.6f), new Vector2(ro * 0.56f, -4.0f), new Vector2(ro * 0.2f, -5.6f), new Vector2(0.05f, -7.2f)],
            Vector3.Zero, Mg.Red, 72,
            [Mg.Gold, Mg.Gold, Mg.Red, Mg.Berry, Mg.Red, Mg.Gold, Mg.Twilight, Mg.Gold, Mg.Twilight, Mg.Midnight], flip: true);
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
        pit.Lathe([new Vector2(0.05f, -3.4f), new Vector2(ro * 0.55f, -3.2f), new Vector2(ro * 0.93f, -1.6f), new Vector2(ro + 0.01f, -0.02f)],
            Vector3.Zero, Mg.Ink, 48, [new Color("FF8A1F"), new Color("B81F3A"), new Color("5A2A5E"), new Color("3A2348")], flip: true);
        // pillar shaft below the floor
        pit.Cyl(_ri - 0.06f, _ri - 0.3f, 3.4f, new Vector3(0, -1.7f, 0), new Color("6E4322"), 32);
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
        _treeH = Mathf.Clamp(1f + 0.09f * (_ro - 7f), 1f, 1.4f);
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
        var mat = Mg.Toon();
        var meshA = new MgMesh().Wedge(_ri, _ro - 0.2f, 0, sw / 2, 0.22f, new Color("FFD9A0"), 10).Build();
        var meshB = new MgMesh().Wedge(_ri, _ro - 0.2f, -sw / 2, 0, 0.22f, new Color("FFD9A0"), 10).Build();
        for (int s = 0; s < k; s++)
        {
            foreach (float sign in new[] { -1f, 1f })
            {
                var pivot = new Node3D();
                var hinge = new Node3D();
                hinge.AddChild(new MeshInstance3D { Mesh = sign < 0 ? meshA : meshB, MaterialOverride = mat, Position = new Vector3(0, -0.01f, 0) });
                pivot.AddChild(hinge);
                pivot.SetMeta("sector", s);
                pivot.SetMeta("sign", sign);
                _flapRoot.AddChild(pivot);
                _flaps.Add((hinge, sign));
            }
        }
    }

    protected override void OnFrame(JsonElement frame)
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
                Mg.Sfx("elimination_fall", -3, 1f + Fx.Rand(-0.1f, 0.1f), 0.1);
                Fx.Hit(r.Pos + new Vector3(0, 0.6f, 0), 0.9f, 2);
                if (!Practice) r.Tag.SetDimmed(true);
                break;
            case "spawn":
                if (r is null) break;
                r.Tag.SetDimmed(false);
                r.Seen = false;
                r.Gone = false;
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
        foreach (var r in _order)
        {
            if (r.State is not (0 or 1) || r.Gone) continue;
            if (winnerIds is null || winnerIds.Contains(r.Id)) { _winners.Add(r); r.Chibi.SetMood(MgMood.Victory); r.Tag.Punch(); }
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
            float ang = c.Ph == _prev.Ph ? Mathf.LerpAngle(_prev.A, c.A, Mathf.Min(alpha, 1)) + (alpha > 1 ? c.Av * (alpha - 1) * (c.T - _prev.T) / 60f : 0) : c.A;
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
        // countdown numerals stick to the tree
        if (_count.Visible || _wave.Visible)
        {
            Vector2 vp = _cam.GetViewport().GetVisibleRect().Size;
            Vector2 k = Hud2D.Size / vp;
            Vector2 p = _cam.UnprojectPosition(new Vector3(0, 2.7f * _treeH, 0)) * k;
            _count.Position = p - _count.Size / 2;
            _countPunch = Mathf.Max(0, _countPunch - fdt * 3.2f);
            float s = 1 + 0.6f * _countPunch * _countPunch;
            _count.Scale = new Vector2(s, s);
            Vector2 w = _cam.UnprojectPosition(new Vector3(0, 0.45f, _ri)) * k;
            _wave.Position = w - new Vector2(_wave.Size.X / 2, _wave.Size.Y / 2);
        }
        Snowfall(dt, new Vector3(0, 7, 0), new Vector3(_ro + 4, 6, _ro + 4), 22, 0.14f, 1.5f);
        if (Ended && _winners.Count > 0)
        {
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
        // while the flaps are still closing after a drop, keep the hole cut
        _flapAngle = Mathf.MoveToward(_flapAngle, ph == "drop" ? 1 : 0, dt * (ph == "drop" ? 5f : 2.2f));
        bool open = ph == "drop" || _flapAngle > 0.02f;
        _floorMat.SetShaderParameter("angle", ang);
        _floorMat.SetShaderParameter("width", c.Sw);
        _floorMat.SetShaderParameter("sectors", Math.Max(1, c.K));
        _floorMat.SetShaderParameter("mode", open ? 3f : mode);
        _floorMat.SetShaderParameter("heat", heat);
        _floorMat.SetShaderParameter("show", open ? 1f : _show);

        // flaps
        _flapRoot.Visible = open;
        if (open)
        {
            float swing = Mg.EaseOutBack(_flapAngle) * Mathf.DegToRad(64);
            foreach (var child in _flapRoot.GetChildren())
            {
                if (child is not Node3D pivot) continue;
                int s = pivot.GetMeta("sector").AsInt32();
                float sign = pivot.GetMeta("sign").AsSingle();
                float a = ang + Mathf.Tau * s / Math.Max(1, c.K) + sign * c.Sw / 2;
                pivot.Rotation = new Vector3(0, a, 0);
                if (pivot.GetChildCount() > 0 && pivot.GetChild(0) is Node3D hinge) hinge.Rotation = new Vector3(sign * swing, 0, 0);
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
            _wave.Text = Practice ? "" : I18n.Pick($"Wave {c.W}/{c.Wn}", $"第 {c.W}/{c.Wn} 波");
            _wave.Visible = !Practice;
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
            if (c.S == 1) r.Chibi.Base("run", 1.5f);
            else r.Chibi.Base("idle");
            // nervous while standing on the danger wedge during the countdown
            r.Chibi.SetMood(_phase == "count" && InDanger(pos) ? MgMood.Nervous : MgMood.Neutral, body: false);
        }
        else
        {
            // winners turn to the camera
            r.Yaw = Mathf.LerpAngle(r.Yaw, Mathf.Atan2(_cam.Position.X - pos.X, _cam.Position.Z - pos.Z), Mg.Damp(6, dt));
            r.Chibi.Rotation = new Vector3(0, r.Yaw, 0);
        }
        var g = new Vector3(pos.X, 0.03f, pos.Z);
        _shadows.Multimesh.SetInstanceTransform(r.Slot, Mg.Xf(g, 0.95f * _size));
        _rings.Multimesh.SetInstanceTransform(r.Slot, Mg.Xf(g + new Vector3(0, 0.01f, 0), 1.15f * _size));
    }

    private void UpdateCamera(double dt)
    {
        float k = Intro;
        float R = _ro + 1.0f;
        float pitch = Mathf.DegToRad(Mathf.Lerp(20, 55, k));
        float yaw = Mathf.DegToRad(Mathf.Lerp(80, 0, k) + 2f * Mathf.Sin((float)Age * 0.35f));
        float dist = (3.05f * R + 2.5f) * Mathf.Lerp(0.6f, 1f, k);
        Vector3 focus = new(0, 0.3f, R * 0.10f);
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
