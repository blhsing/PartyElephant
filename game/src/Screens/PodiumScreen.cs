using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Characters;
using PartyElephant.Game.Ui;
using Situation = PartyElephant.Game.Ui.Situation;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Final podium: a snowy 3D stage with three gift-box steps (gold, silver, bronze). Everyone else stands on risers
/// behind and waves; 3rd, 2nd and 1st are revealed one after another with drum hits, the winners play their win
/// animation, the camera pushes in on the champion under confetti and a fanfare.
/// </summary>
[Screen(ScreenKeys.Podium)]
public partial class PodiumScreen : PeScreen
{
    private sealed class Entry
    {
        public PlayerView P = null!;
        public AvatarActor Avatar = null!;
        public Control Tag = null!;
        public float Height = 1.12f;
        public bool Shown;
    }

    private Backdrop _bg = null!;
    private SubViewport _vp = null!;
    private TextureRect _view = null!;

    /// <summary>The 3D stage renders at the real window resolution (crisp on a 4K TV), not at the 1080p design size.</summary>
    private static Vector2I GetWindowPixels()
    {
        var s = DisplayServer.WindowGetSize();
        return new Vector2I(Math.Max(320, s.X), Math.Max(180, s.Y));
    }
    private Camera3D _cam = null!;
    private Node3D _world = null!;
    private Control _tags = null!;
    private ToyTitle _title = null!;
    private CandyButton _next = null!;
    private readonly List<Entry> _entries = new();
    private readonly List<MeshInstance3D> _risers = new();
    private const int FrontRow = 8;
    private const float Riser = 0.5f;
    /// <summary>Top of a gift-box step above its body height (the lid: 0.16 tall, centred 0.02 below the body top).</summary>
    private const float LidTop = 0.06f;
    /// <summary>
    /// Avatars stand this far above the surface: the origin is the sole in the bind pose, but the shared clips dip the
    /// feet up to ~1.3 cm (bow, head-in-hands; measured with --podium-feet) and the ink outline hull reaches a little
    /// below the sole, which the surface would cut off.
    /// </summary>
    private const float FootLift = 0.02f;
    private readonly Dictionary<int, Entry> _top = new();
    private bool _built;
    private double _t;
    private int _stage;
    private CpuParticles2D? _rain;
    private AudioStreamPlayer? _drum;

    private void StopDrum()
    {
        if (_drum is null || !IsInstanceValid(_drum)) return;
        _drum.Stop();
        _drum.QueueFree();
        _drum = null;
    }

    public override void OnExit() => StopDrum();
    private Vector3 _camFrom = new(0, 3.2f, 9.8f), _camTo = new(0, 2.8f, 8.1f), _lookFrom = new(0, 1.2f, -0.8f), _lookTo = new(0, 1.3f, -0.4f);
    private float _push;

    public override void OnEnter(SessionView? session)
    {
        MouseFilter = MouseFilterEnum.Stop;
        _bg = new Backdrop(true, true);
        _bg.Drift!.Props = [("gift_red", 0.08f, 150), ("gift_blue", 0.15f, 110), ("gift_green", 0.9f, 150), ("gift_gold", 0.83f, 104)];
        _bg.Glow(Pal.Gold, 0.28f);
        AddChild(_bg);

        _view = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore }.Full();
        AddChild(_view);
        _vp = new SubViewport { TransparentBg = true, OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, HandleInputLocally = false, Size = GetWindowPixels(), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(_vp);
        _view.Texture = _vp.GetTexture();
        _world = new Node3D();
        _vp.AddChild(_world);
        BuildStage();

        _tags = new Control { MouseFilter = MouseFilterEnum.Ignore }.Full();
        AddChild(_tags);

        _title = new ToyTitle(T("podium.title"), 84);
        _title.Anchor(0, 0, 1, 0, 0, 96, 0, 216);
        AddChild(_title);

        _next = new CandyButton("", Candy.Primary, 38, "gift", () => Client.Next());
        _next.Anchor(1, 1, 1, 1, -520, -116, -44, -26);
        _next.GrowHorizontal = GrowDirection.Begin;
        _next.Modulate = new Color(1, 1, 1, 0);
        AddChild(_next);
        AudioService.Instance?.StopMusic(0.4f);
        _drum = AudioService.Instance?.PlayLoop("drumroll_loop");
    }

    /// <summary>A white elephant follows: on, and at least two humans (bots never take part, PLAN §3).</summary>
    private static bool Gifts(SessionView s) => s.Settings.WhiteElephant && s.Players.Count(p => !p.IsBot && !p.Left) >= 2;

    public override void OnLanguageChanged()
    {
        _title.Text = T(_stage >= 4 ? "podium.congrats" : "podium.title");
        if (Session is { } s) _next.Text = T(Gifts(s) ? "podium.toGifts" : "podium.finish");
    }

    private static StandardMaterial3D Mat(Color c, bool unshaded = false, float rough = 0.6f) => new()
    {
        AlbedoColor = c, Roughness = rough, ShadingMode = unshaded ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
    };

    private MeshInstance3D Add(Mesh mesh, Vector3 pos, Material mat, Node3D? parent = null)
    {
        var mi = new MeshInstance3D { Mesh = mesh, Position = pos, MaterialOverride = mat };
        (parent ?? _world).AddChild(mi);
        return mi;
    }

    private void BuildStage()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("C4BCEE"), AmbientLightEnergy = 0.62f, TonemapMode = Godot.Environment.ToneMapper.Linear,
        };
        _world.AddChild(new WorldEnvironment { Environment = env });
        var sun = new DirectionalLight3D { LightEnergy = 0.95f, LightColor = new Color("FFF3DA"), ShadowEnabled = true, ShadowBlur = 1.5f, DirectionalShadowMaxDistance = 30 };
        sun.RotationDegrees = new Vector3(-48, -28, 0);
        _world.AddChild(sun);
        _cam = new Camera3D { Fov = 33, Position = _camFrom, Current = true };
        _world.AddChild(_cam);
        _cam.LookAt(_lookFrom);

        // a floating snowy island with risers for the crowd
        var snow = Mat(new Color("EAF1FF"), false, 0.95f);
        var snowShade = Mat(new Color("CFDDF7"), false, 0.95f);
        var island = new Node3D { Position = new Vector3(0, 0, -3.2f), Scale = new Vector3(1.55f, 1, 1) };
        _world.AddChild(island);
        Add(new CylinderMesh { TopRadius = 4.7f, BottomRadius = 4.9f, Height = 0.5f, RadialSegments = 72 }, new Vector3(0, -0.25f, 0), snow, island);
        Add(new CylinderMesh { TopRadius = 4.9f, BottomRadius = 0.6f, Height = 3.2f, RadialSegments = 72 }, new Vector3(0, -2.1f, 0), Mat(new Color("8E7CC9"), false, 0.9f), island);
        for (int k = 0; k < 3; k++)
        {
            var riser = Add(new BoxMesh { Size = new Vector3(12.2f, Riser * (k + 1), 1.0f) }, new Vector3(0, Riser / 2 * (k + 1), -2.2f - k * 1.0f), k % 2 == 0 ? snowShade : snow);
            _risers.Add(riser);
        }
        // trees at the back
        foreach (var (x, z, sc) in new[] { (-6.2f, -5.6f, 1.0f), (-4.4f, -6.4f, 0.8f), (6.2f, -5.6f, 1.05f), (4.4f, -6.5f, 0.78f) })
        {
            var tree = new Node3D { Position = new Vector3(x, 0, z), Scale = Vector3.One * sc };
            _world.AddChild(tree);
            Add(new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.18f, Height = 0.5f }, new Vector3(0, 0.25f, 0), Mat(new Color("8A552C")), tree);
            for (int k = 0; k < 3; k++)
            {
                Add(new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.95f - k * 0.22f, Height = 0.9f, RadialSegments = 24 }, new Vector3(0, 0.9f + k * 0.55f, 0),
                    Mat(k % 2 == 0 ? Pal.DeepPine.Lighter(0.1f) : Pal.Pine.Darker(0.08f)), tree);
                Add(new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.36f - k * 0.08f, Height = 0.2f, RadialSegments = 24 }, new Vector3(0, 1.28f + k * 0.55f, 0), snow, tree);
            }
            Add(new SphereMesh { Radius = 0.14f, Height = 0.28f }, new Vector3(0, 2.52f, 0), Mat(Pal.Gold, true), tree);
        }
        // the three gift-box steps
        foreach (var (rank, x, h, col, ribbon) in new[] { (1, 0f, 1.15f, Pal.Gold, Pal.Red), (2, -1.5f, 0.8f, Pal.Silver, Pal.Ice), (3, 1.5f, 0.55f, Pal.Bronze, Pal.Pine) })
        {
            var step = new Node3D { Position = new Vector3(x, 0, 0) };
            _world.AddChild(step);
            Add(new BoxMesh { Size = new Vector3(1.36f, h, 1.2f) }, new Vector3(0, h / 2, 0), Mat(col, false, 0.45f), step);
            Add(new BoxMesh { Size = new Vector3(1.48f, 0.16f, 1.32f) }, new Vector3(0, h - 0.02f, 0), Mat(col.Lighter(0.18f), false, 0.4f), step);
            Add(new BoxMesh { Size = new Vector3(0.26f, h + 0.02f, 1.22f) }, new Vector3(0.42f, h / 2, 0), Mat(ribbon, false, 0.5f), step);
            Add(new BoxMesh { Size = new Vector3(0.27f, 0.17f, 1.34f) }, new Vector3(0.42f, h - 0.02f, 0), Mat(ribbon.Lighter(0.1f), false, 0.5f), step);
            var num = new Label3D
            {
                Text = rank.ToString(), Font = Fonts.Black, FontSize = 220, PixelSize = 0.0024f, OutlineSize = 44, Modulate = Pal.Snow, OutlineModulate = Pal.Ink,
                Position = new Vector3(-0.22f, h * 0.48f, 0.605f), Shaded = false,
            };
            step.AddChild(num);
        }
    }

    public override void OnSession(SessionView s)
    {
        _next.Text = T(Gifts(s) ? "podium.toGifts" : "podium.finish");
        _next.IconGlyph = Gifts(s) ? "gift" : "flag";
        if (_built) return;
        _built = true;
        var slots = Players.Slots(s);
        var ranked = s.Players.Where(p => p.Rank > 0).OrderBy(p => p.Rank).ToList();
        int n = ranked.Count;
        float[] stepH = [1.15f, 0.8f, 0.55f];
        float[] stepX = [0, -1.5f, 1.5f];
        var rest = ranked.Skip(3).ToList();
        foreach (var r in _risers) r.Visible = rest.Count > 4;
        for (int i = 0; i < n; i++)
        {
            var p = ranked[i];
            var e = new Entry { P = p };
            bool top = i < 3;
            e.Avatar = AvatarAdapter.Actor(p.AvatarId);
            e.Avatar.SetOutline(1.4f);
            AvatarAdapter.React(e.Avatar, top ? Situation.Idle : i == n - 1 && n > 3 ? Situation.PodiumLast : Situation.PodiumCrowd);
            if (top)
            {
                e.Avatar.Position = new Vector3(stepX[i], stepH[i] + LidTop + FootLift, 0.05f);
                e.Avatar.Scale = Vector3.One * 1.12f; // on their box from the start; the reveal makes them jump and cheer
                e.Height = 1.2f;
                e.Shown = true;
                _top[i + 1] = e;
            }
            else
            {
                int k = i - 3;
                int side = k % 2 == 0 ? -1 : 1;
                if (rest.Count <= 4)
                {
                    // a small party stands on the snow beside the podium instead of on the risers
                    e.Avatar.Position = new Vector3(side * (2.75f + (k / 2) * 0.95f), FootLift, 0.35f - (k / 2) * 0.12f);
                }
                else if (k < FrontRow)
                {
                    // lowest riser: left and right of the podium only, so nobody hides behind the boxes
                    e.Avatar.Position = new Vector3(side * (2.7f + (k / 2) * 0.86f), Riser + FootLift, -2.2f);
                }
                else
                {
                    // the two higher risers, full width
                    int back = rest.Count - FrontRow, firstRow = Math.Min(12, (back + 1) / 2);
                    int j = k - FrontRow, row = j < firstRow ? 1 : 2, col = row == 1 ? j : j - firstRow;
                    int inRow = row == 1 ? firstRow : back - firstRow;
                    float spacing = Math.Min(1.0f, 9.4f / Math.Max(1, inRow));
                    // spread over the width but never straight behind the winner: the middle of the row is pushed outwards
                    float bx = (col - (inRow - 1) / 2f) * spacing;
                    bx += (bx >= 0 ? 1 : -1) * 0.85f;
                    e.Avatar.Position = new Vector3(bx, Riser * (row + 1) + FootLift, -2.2f - row * 1.0f);
                }
                e.Avatar.Scale = Vector3.One * 0.92f;
                e.Avatar.Desync(k * 0.37f % 1f);
                e.Shown = true;
            }

            _world.AddChild(e.Avatar);
            e.Tag = MakeTag(p, slots.GetValueOrDefault(p.Id), top, true);
            e.Tag.Visible = false;
            _tags.AddChild(e.Tag);
            _entries.Add(e);
        }
        foreach (var e in _entries.Where(e => e.P.Rank <= 3).OrderByDescending(e => e.P.Rank))
        {
            _tags.MoveChild(e.Tag, -1);
        }
    }

    private static Control MakeTag(PlayerView p, int slot, bool top, bool compact)
    {
        if (!top && compact)
        {
            if (!p.IsBot) return new SlotMarker(slot, 40) { Size = new Vector2(40, 40) };
            // a bot in the crowd: slot marker with a small robot badge on its shoulder
            var holder = new Control { Size = new Vector2(40, 40), MouseFilter = MouseFilterEnum.Ignore };
            holder.AddChild(new SlotMarker(slot, 40) { Size = new Vector2(40, 40) });
            var bb = Widgets.BotBadge(p, 26);
            bb.CustomMinimumSize = Vector2.Zero;
            bb.Position = new Vector2(24, -10);
            bb.Size = new Vector2(26, 26);
            holder.AddChild(bb);
            return holder;
        }
        var chip = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(top ? 26 : 16).Border(top ? 5 : 3, Pal.Slot(slot).Darker(0.35f)).Ring(0).Shadow(6, 4, 0.3f);
        chip.SetPad(6, 2, top ? 18 : 12, 4);
        var row = Kit.H(6);
        row.AddChild(top ? Widgets.PlaceBadge(p.Rank, 60) : new SlotMarker(slot, 34));
        if (top) row.AddChild(new SlotMarker(slot, 46));      // the player's badge (shape + tag) next to the place, as everywhere else
        // crowd labels: names shrink to fit (FitLabel, down to 60 %) instead of being cut off
        Label name = top ? Kit.Text(p.Name, 34, p.Left ? Pal.InkSoft : Pal.Ink, true) : Kit.Name(p.Name, 24, p.Left ? Pal.InkSoft : Pal.Ink, 110);
        row.AddChild(name);
        if (p.IsBot) row.AddChild(Widgets.BotBadge(p, top ? 40 : 28));
        if (top) row.AddChild(Kit.Spacer(6, 0));
        if (top) row.AddChild(Kit.Text(I18n.T("common.points", ("n", p.Points)), 28, Pal.Red, true));
        chip.AddChild(row);
        return chip;
    }

    private void Reveal(int rank)
    {
        if (!_top.TryGetValue(rank, out var e)) return;
        e.Shown = true;
        Commentary.BroadcastController.Instance?.PodiumRevealed(rank);      // the hosts react to the place now
        var tw = e.Avatar.CreateTween();
        tw.TweenProperty(e.Avatar, "scale", new Vector3(1.0f, 1.42f, 1.0f), 0.12).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(e.Avatar, "scale", Vector3.One * 1.12f, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        AvatarAdapter.React(e.Avatar, rank == 1 ? Situation.PodiumFirst : rank == 2 ? Situation.PodiumSecond : Situation.PodiumThird);
        AudioService.Sfx("podium_hit_" + rank);
        var screen = _cam.UnprojectPosition(e.Avatar.GlobalPosition + new Vector3(0, 0.6f, 0)) * (Size / (Vector2)_vp.Size);
        Fx.Sparkle(this, screen, Pal.Place(rank), 22);
        Kit.Pop(e.Tag);
    }

    // ---------------------------------------------------------------- test hook: --podium-feet
    // Logs, per avatar, how far the soles go below the surface it stands on (sole ≈ foot bone − its rest height above
    // the mesh bottom), worst value and clip, so foot placement can be checked for every gesture.
    private readonly Dictionary<Entry, (float restFoot, float restMin, float worst, string clip, float surface)> _feet = new();
    private double _feetLogAt = 2;

    private static float MeshMinY(Node n, Transform3D toLocal)
    {
        float min = float.MaxValue;
        if (n is MeshInstance3D mi && mi.Mesh is not null)
        {
            var aabb = mi.GetAabb();
            var xf = toLocal * mi.GlobalTransform;
            for (int i = 0; i < 8; i++) min = Math.Min(min, (xf * aabb.GetEndpoint(i)).Y);
        }
        foreach (var c in n.GetChildren()) min = Math.Min(min, MeshMinY(c, toLocal));
        return min;
    }

    private float FootY(Entry e)
    {
        var sk = e.Avatar.Skeleton;
        if (sk is null) return float.NaN;
        float y = float.MaxValue;
        foreach (var name in new[] { "foot_L", "foot_R" })
        {
            int b = sk.FindBone(name);
            if (b >= 0) y = Math.Min(y, (sk.GlobalTransform * sk.GetBoneGlobalPose(b)).Origin.Y);
        }
        return y;
    }

    private void TrackFeet()
    {
        foreach (var e in _entries)
        {
            if (!e.Avatar.Loaded) continue;
            float foot = FootY(e);
            if (float.IsNaN(foot)) continue;
            if (!_feet.TryGetValue(e, out var f))
            {
                // first look: idle pose; surface = the top of the box / riser under the avatar
                float surface = e.Avatar.GlobalPosition.Y - FootLift;
                float restMin = MeshMinY(e.Avatar, Transform3D.Identity);
                _feet[e] = (foot, restMin, float.MinValue, "", surface);
                continue;
            }
            float sole = foot - (f.restFoot - f.restMin);
            float pen = f.surface - sole;
            if (pen > f.worst) _feet[e] = f with { worst = pen, clip = e.Avatar.Current };
        }
        if (_t > _feetLogAt)
        {
            _feetLogAt = _t + 3;
            foreach (var (e, f) in _feet.OrderBy(k => k.Key.P.Rank))
                Log.Info("test", $"feet rank={e.P.Rank} surface={f.surface:0.000} restSoleGap={f.restMin - f.surface:+0.000;-0.000} worstSink={f.worst:+0.000;-0.000} ({f.clip}) now={e.Avatar.Current}");
        }
    }

    // test hook --podium-close=DIR: the camera cycles over close-ups of the feet (1st, 2nd, 3rd, first and last of
    // the crowd), saving a PNG of each, through the whole reveal
    private double _closeAt = 0.3;
    private int _closeIdx = -1;
    private string? _closePending;

    private void CloseUp(string dir)
    {
        if (_closePending is not null) { Screenshot.Instance.SaveTo(_closePending); _closePending = null; }
        var targets = _entries.Where(e => e.P.Rank <= 3).OrderBy(e => e.P.Rank).ToList();
        if (_entries.Count > 3) { targets.Add(_entries[3]); targets.Add(_entries[^1]); }
        if (targets.Count == 0) return;
        if (_t > _closeAt)
        {
            _closeAt = _t + 0.45;
            _closeIdx++;
            var e = targets[_closeIdx % targets.Count];
            _closePending = System.IO.Path.Combine(dir, $"feet_{_t:00.0}s_rank{e.P.Rank}_{e.Avatar.Current}.png");
        }
        var tgt = targets[Math.Max(0, _closeIdx) % targets.Count].Avatar.GlobalPosition;
        _cam.Position = tgt + new Vector3(0.35f, 0.55f, 2.4f);
        _cam.LookAt(tgt + new Vector3(0, 0.25f, 0));
    }

    /// <summary>
    /// The crowd turns to whoever is in the spotlight: the place revealed last (3rd, then 2nd, then the winner, who
    /// keeps it). Before the first reveal they face the camera.
    /// </summary>
    private void TurnCrowdToSpotlight(float dt)
    {
        Entry? spot = null;
        for (int r = Math.Min(_stage, 3); r >= 1 && spot is null; r--)
            _top.TryGetValue(4 - r, out spot); // stage 1 → 3rd, 2 → 2nd, 3+ → 1st (falls back when a place is empty)
        if (spot is null) return;
        float k = 1 - Mathf.Exp(-5f * dt);
        var at = spot.Avatar.GlobalPosition;
        foreach (var e in _entries)
            if (e.P.Rank > 3) e.Avatar.FaceTo(at - e.Avatar.GlobalPosition, k);
    }

    public override void _Process(double delta)
    {
        if (!_built) return;
        if (Args.Has("podium-feet")) TrackFeet();
        if (Session is { Paused: false }) _t += delta;
        var px = GetWindowPixels();
        if (_vp.Size != px) _vp.Size = px;
        // with live hosts each reveal waits (frozen on the timeline) until their build-up to it has been said (at most a few seconds)
        static bool Held(int place) => Commentary.BroadcastController.Instance?.PodiumHoldsReveal(place) ?? false;
        if (_stage == 0 && _t > 1.0 && Held(3)) _t = 1.0;
        else if (_stage == 1 && _t > 2.3 && Held(2)) _t = 2.3;
        else if (_stage == 2 && _t > 3.9 && Held(1)) _t = 3.9;
        if (_stage == 0 && _t > 1.0) { _stage = 1; Reveal(3); if (!_top.ContainsKey(3)) _t += 0.8; }
        else if (_stage == 1 && _t > 2.3) { _stage = 2; Reveal(2); if (!_top.ContainsKey(2)) _t += 0.8; }
        else if (_stage == 2 && _t > 3.9)
        {
            _stage = 3;
            Reveal(1);
            StopDrum();
            AudioService.Sfx("drumroll_end");
            AudioService.Sfx("cheer_big");
            AudioService.Sfx("confetti");
            Fx.Burst(this, new Vector2(Size.X * 0.2f, Size.Y * 0.78f), 120, new Vector2(0.45f, -1), 1300);
            Fx.Burst(this, new Vector2(Size.X * 0.8f, Size.Y * 0.78f), 120, new Vector2(-0.45f, -1), 1300);
            _rain = Fx.Rain(this, Size.X, 110);
            MoveChild(_rain, _tags.GetIndex());
        }
        if (_t > 0.6) TestShot("podium_start");
        if (_stage == 1 && _t > 2.1) TestShot("podium_third");
        if (_stage == 2 && _t > 3.7) TestShot("podium_second");
        if (_stage == 3 && _t > 4.75) TestShot("podium");
        if (_stage == 3 && _t > 5.0)
        {
            _stage = 4;
            _title.Text = T("podium.congrats");
            AudioService.Sfx("vo_congratulations");
            AudioService.Sfx("applause");
            foreach (var e in _entries)
                if (e.P.Rank > 3 && e != _entries[^1]) AvatarAdapter.React(e.Avatar, Situation.Applaud);
            AudioService.Music("title");
            _next.CreateTween().TweenProperty(_next, "modulate:a", 1f, 0.3);
            _next.GrabFocus();
        }
        TurnCrowdToSpotlight((float)delta);
        if (_stage >= 3) _push = Mathf.MoveToward(_push, 1, (float)delta * 0.45f);
        float k = Mathf.SmoothStep(0, 1, _push);
        _cam.Position = _camFrom.Lerp(_camTo, k) + new Vector3(Mathf.Sin((float)_t * 0.5f) * 0.12f, 0, 0);
        _cam.LookAt(_lookFrom.Lerp(_lookTo, k));

        if (Args.Value("podium-close") is { } closeDir) CloseUp(closeDir);

        // name tags follow the heads; back rows show theirs once the camera has settled
        var size = Size;
        foreach (var e in _entries)
        {
            bool top = e.P.Rank <= 3;
            bool show = e.Shown && (top || _stage >= 4 || _t < 0.9);
            if (!top) show = e.Shown;
            e.Tag.Visible = show;
            if (!show) continue;
            var world = e.Avatar.GlobalPosition + new Vector3(0, top ? 1.42f : 1.02f, 0);
            if (_cam.IsPositionBehind(world)) { e.Tag.Visible = false; continue; }
            var sp = _cam.UnprojectPosition(world) * (size / (Vector2)_vp.Size);
            var ts = e.Tag.Size;
            e.Tag.Position = new Vector2(sp.X - ts.X / 2, sp.Y - ts.Y / 2);
        }
        // the three big labels win: small markers they would cover step aside
        foreach (var e in _entries)
        {
            if (e.P.Rank <= 3 || !e.Tag.Visible) continue;
            var r = new Rect2(e.Tag.Position, e.Tag.Size);
            foreach (var t in _top.Values)
            {
                if (t.Tag.Visible && new Rect2(t.Tag.Position, t.Tag.Size).Grow(6).Intersects(r)) { e.Tag.Visible = false; break; }
                // … and so do markers that would float on top of one of the three stars
                var feet = _cam.UnprojectPosition(t.Avatar.GlobalPosition) * (size / (Vector2)_vp.Size);
                var head = _cam.UnprojectPosition(t.Avatar.GlobalPosition + new Vector3(0, 1.3f, 0)) * (size / (Vector2)_vp.Size);
                float hw = (feet.Y - head.Y) * 0.42f;
                if (new Rect2(head.X - hw, head.Y, hw * 2, feet.Y - head.Y).Intersects(r)) { e.Tag.Visible = false; break; }
            }
        }
    }
}
