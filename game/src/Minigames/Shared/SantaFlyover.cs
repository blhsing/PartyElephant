using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// Santa's flyover on the TV (Jingle Rally and Jingle Pop; docs/RALLY.md "Santa's flyover"). Fed by the frame's <see cref="SantaWire"/> and the
/// santa events, it flies the sleigh along the sim's path at the render tick, leaves a sparkle trail, drops the presents (tumbling under a ribbon
/// parachute), puffs snow where they land, rings the sleigh bells and shouts "Ho ho ho!", and cuts the broadcast to a sky shot of the pass for a
/// few seconds. The model <c>sky_santa_sleigh.glb</c> (rally assets: origin at the sleigh, the team 15.8 m ahead along glTF +Z, looping clip
/// <c>fly_loop</c> with no root motion, a <c>Trail</c> empty behind the sleigh; <c>sky_santa_sleigh_lod.glb</c> beyond <see cref="LodDistance"/>)
/// is used when present, else a procedural sleigh with Santa, his sack and five reindeer (Rudolph in front).
/// <para>Hooks (a few lines per view): construct after the scene is built, <see cref="Frame"/> on every sim frame, <see cref="Event"/> for the
/// santa events, <see cref="Update"/> every display frame. Debug: <c>--santa-snap=DIR</c> saves the TV picture during the sky shot and once the
/// presents are down.</para>
/// </summary>
public partial class SantaFlyover : Node3D
{
    public const string ModelPath = "res://assets/minigames/rally/sky_santa_sleigh.glb", LodPath = "res://assets/minigames/rally/sky_santa_sleigh_lod.glb";
    /// <summary>Beyond this distance (metres at scale 1) the low-poly sleigh is drawn instead.</summary>
    public const float LodDistance = 120f;
    /// <summary>Seconds after the pass begins before the sky shot, and how long it holds.</summary>
    public const double CutDelay = 0.7, CutSeconds = 3.4;

    private readonly MgParticles _fx;
    private readonly uint _layers;
    private readonly string _game;
    private readonly float _scale;
    private SantaWire? _sa;
    private int _shownPass;
    private Node3D? _sleigh;
    private Node3D? _trail;
    private readonly List<Node3D> _legs = new();
    private AudioStreamPlayer3D? _bells;
    private readonly Dictionary<int, Gift> _gifts = new();
    private Camera3D? _cut, _restore;
    private double _cutStart = -1, _passStartAge = -1, _age;
    private bool _hoMid, _snapCut, _snapGifts, _snapFade;
    private static readonly string? SnapDir = Args.Value("santa-snap");
    private float _lastTick;
    /// <summary>How far the team reaches ahead of the sleigh (model metres): the sky shot frames sleigh and reindeer together.</summary>
    private float _team = 8f;

    private sealed class Gift
    {
        public Node3D Root = null!;
        public Node3D Chute = null!;
        public bool Landed, Gone;
        public double GoneAge;
        public GeometryInstance3D[] Geos = Array.Empty<GeometryInstance3D>();
        public float Fade;
    }

    /// <summary>Body of a present for the camera fade and keep-out: centre above the root, radius (the chute adds height while it falls).</summary>
    private static (Vector3 C, float R) Body(Gift g) => g.Landed ? (g.Root.Position + Vector3.Up * 0.65f, 1.0f) : (g.Root.Position + Vector3.Up * 1.4f, 1.8f);

    private readonly List<System.Numerics.Vector3> _fadeCams = new(), _fadeSubs = new();

    /// <param name="fx">The view's particles.</param><param name="layers">Render layers of the live scene (kept out of the replay cameras).</param>
    /// <param name="game">"rally" or "pop" (log lines).</param><param name="scale">Size of the sleigh (the Rally broadcast shows it from far away).</param>
    public SantaFlyover(MgParticles fx, uint layers, string game, float scale = 1.6f)
    {
        _fx = fx; _layers = layers; _game = game; _scale = scale;
        Name = "SantaFlyover";
    }

    /// <summary>True while the sky shot holds the screen (the view hides its kart tags).</summary>
    public bool CutActive => _cut is not null && _cut.Current;

    // ------------------------------------------------------------------ input

    /// <summary>The frame's Santa field (null = nothing in the sky or on the ground).</summary>
    public void Frame(SantaWire? sa) => _sa = sa;

    /// <summary>A santa event: santaStart (v = pass), santaGift (v = gift id, <paramref name="at"/> = the taker), giftDrop, santaEnd.</summary>
    public void Event(string kind, float v, Vector3? at = null)
    {
        switch (kind)
        {
            case "santaStart":
                _passStartAge = _age; _hoMid = false; _snapCut = false; _snapGifts = false;
                Mg.Sfx("santa_hohoho", 0, 1f, 1.0);
                Log.Info("santa", $"{_game}: pass {(int)v} starts" + (_sa?.P is { } p ? $", {p.Length / 3} path points, {_sa.G.Length / SantaSky.GiftWords} gifts down so far" : ""));
                break;
            case "giftDrop":
                Mg.Sfx("gift_ribbon", -12, 1.3f, 0.15);
                break;
            case "santaGift":
                if (_gifts.TryGetValue((int)v, out var g) && !g.Gone)
                {
                    var pos = g.Root.GlobalPosition + Vector3.Up * 0.7f;
                    _fx.Confetti(pos, 26, 5f, 0.6f, 0.8f);
                    _fx.Sparks(pos, Mg.Gold, 10, 4f, 0.2f, 0.5f);
                    Mg.Sfx("gift_reveal", -6, 1.1f, 0.2);
                    g.Gone = true; g.GoneAge = _age;
                }
                break;
            case "santaEnd":
                Log.Info("santa", $"{_game}: pass {(int)v} ends");
                break;
        }
    }

    // ------------------------------------------------------------------ camera helpers (called by the views)

    /// <summary>The cameras that look (main or split cells) and what they follow: presents near a lens or on a sight line fade out like the
    /// scenery (dithered <see cref="GeometryInstance3D.Transparency"/>, the same rule as <see cref="OccluderFade"/>). Call every display frame.</summary>
    public void Fade(IReadOnlyList<Vector3> cams, IReadOnlyList<Vector3> subjects, double dt)
    {
        _fadeCams.Clear(); _fadeSubs.Clear();
        foreach (var c in cams) _fadeCams.Add(new(c.X, c.Y, c.Z));
        foreach (var x in subjects) _fadeSubs.Add(new(x.X, x.Y, x.Z));
        float k = 1f - MathF.Exp(-(float)dt * 12f);
        foreach (var g in _gifts.Values)
        {
            if (g.Gone) continue;
            var (c, r) = Body(g);
            float target = OcclusionMath.FadeAmount(new(c.X, c.Y, c.Z), r, _fadeCams, _fadeSubs, nearDist: 2.5f, coneRadius: 1.2f);
            float a = g.Fade + (target - g.Fade) * k;
            if (Math.Abs(a - g.Fade) < 0.004f && !(target == 0f && a > 0f)) continue;
            if (target == 0f && a < 0.01f) a = 0f;
            g.Fade = a;
            // a barely-there fade stays opaque: any Transparency > 0 moves the present into the transparent pass
            foreach (var geo in g.Geos) if (IsInstanceValid(geo)) geo.Transparency = a < 0.08f ? 0f : a * 0.94f;
        }
    }

    /// <summary>A camera position moved out of any present (the chase camera rides low behind a kart). Call on the final position.</summary>
    public Vector3 KeepOut(Vector3 cam)
    {
        foreach (var g in _gifts.Values)
        {
            if (g.Gone) continue;
            var (c, r) = Body(g);
            r += 0.5f;   // the near plane and a little air
            var d = cam - c;
            float len = d.Length();
            if (len >= r) continue;
            var dir = len > 1e-3f ? d / len : Vector3.Up;
            if (dir.Y < 0.2f) dir = (dir + Vector3.Up * 0.4f).Normalized();   // out over the top rather than into the road
            cam = c + dir * r;
        }
        return cam;
    }

    // ------------------------------------------------------------------ per display frame

    /// <param name="tick">The render tick (MgClock.RenderTick).</param><param name="main">The broadcast camera (the cut copies its environment and hands back to it).</param>
    /// <param name="allowCut">False in split screen, during a replay, after the end.</param>
    public void Update(double dt, double tick, Camera3D? main, bool allowCut)
    {
        _age += dt;
        _lastTick = (float)tick;
        var sa = _sa;
        UpdateSleigh(sa, (float)tick, dt);
        UpdateGifts(sa, (float)tick, dt);
        UpdateCut(sa, (float)tick, main, allowCut);
        Snap(sa, (float)tick, allowCut ? main : null);
    }

    private void UpdateSleigh(SantaWire? sa, float tick, double dt)
    {
        bool fly = sa?.P is { Length: >= 6 } && tick >= sa.T0 - 30 && tick <= sa.T1 + 30;
        if (!fly)
        {
            if (_sleigh is not null && _sleigh.Visible) { _fx.Sparks(_sleigh.GlobalPosition, Mg.Gold, 24, 6f, 0.35f, 0.9f); _sleigh.Visible = false; }
            if (_bells is not null && _bells.Playing) _bells.Stop();
            return;
        }
        EnsureSleigh();
        var s = sa!;
        float span = Math.Max(1, s.T1 - s.T0);
        float u = Math.Clamp((tick - s.T0) / span, 0f, 1f);
        var a = At(s.P!, u);
        var b = At(s.P!, Math.Min(1f, u + 0.02f));
        var c = At(s.P!, Math.Max(0f, u - 0.02f));
        var dir = (b - c); dir.Y = 0;
        float yaw = dir.LengthSquared() > 1e-4f ? Mathf.Atan2(dir.X, -dir.Z) : _sleigh!.Rotation.Y;
        // appear and vanish in a poof of sparkles at the ends of the path
        bool wasHidden = !_sleigh!.Visible;
        _sleigh.Visible = tick >= s.T0 && tick <= s.T1;
        if (_sleigh.Visible && wasHidden) { _fx.Sparks(a, Mg.Gold, 30, 7f, 0.4f, 1f); _fx.Puff(a, 2.2f, 10, Mg.Cream); }
        if (!_sleigh.Visible) { if (_bells is not null && _bells.Playing) _bells.Stop(); return; }
        float bob = Mathf.Sin((float)_age * 2.6f) * 0.45f;
        _sleigh.Position = a + Vector3.Up * bob;
        _sleigh.Rotation = new Vector3(Mathf.Sin((float)_age * 1.3f) * 0.05f, -yaw, Mathf.Sin((float)_age * 0.9f) * 0.06f);
        for (int i = 0; i < _legs.Count; i++) _legs[i].Rotation = new Vector3(Mathf.Sin((float)_age * 9f + i * 1.7f) * 0.6f, 0, 0);
        // sparkle trail from the runners
        var tp = _trail is not null ? _trail.GlobalPosition : _sleigh.ToGlobal(new Vector3(0, 0.3f, 2.4f));
        var glit = KartFireSmoke.Of(_fx);
        for (int i = 0; i < 4; i++)
        {
            var col = i < 2 ? new Color(1f, 0.82f, 0.45f) : i == 2 ? new Color(1f, 0.97f, 0.92f) : new Color(1f, 0.72f, 0.78f);
            glit.Glitter(tp + _fx.RandDir() * 0.6f * _scale, _fx.RandDir() * 0.8f + Vector3.Down * 0.6f, col, 0.5f * _scale);
        }
        if (_bells is not null && !_bells.Playing) _bells.Play();
        if (!_hoMid && u > 0.5f) { _hoMid = true; Mg.Sfx("santa_hohoho", -3, 0.97f, 1.0); }
    }

    private void UpdateGifts(SantaWire? sa, float tick, double dt)
    {
        var seen = new HashSet<int>();
        if (sa is not null)
        {
            var g = sa.G;
            for (int o = 0; o + SantaSky.GiftWords <= g.Length; o += SantaSky.GiftWords)
            {
                int id = (int)g[o];
                float x = g[o + 1], y = g[o + 2], z = g[o + 3], dt0 = g[o + 4], lt = g[o + 5], et = g[o + 6];
                if (tick < dt0) continue;
                seen.Add(id);
                if (!_gifts.TryGetValue(id, out var gift)) { gift = MakeGift(); _gifts[id] = gift; }
                if (gift.Gone) continue;
                var land = new Vector3(x, y, z);
                if (tick < lt)
                {
                    // from the sleigh's position at the drop: out fast, then the parachute ribbon slows it
                    float f = (tick - dt0) / Math.Max(1f, lt - dt0);
                    var from = sa.P is { Length: >= 6 } ? At(sa.P, (dt0 - sa.T0) / Math.Max(1f, sa.T1 - sa.T0)) : land + Vector3.Up * 20f;
                    float e = 1 - (1 - f) * (1 - f);
                    var p = new Vector3(Mathf.Lerp(from.X, land.X, e), Mathf.Lerp(from.Y, land.Y, f), Mathf.Lerp(from.Z, land.Z, e));
                    gift.Root.Position = p;
                    gift.Root.Rotation = new Vector3(Mathf.Sin(f * 9f) * 0.35f, f * 6.3f, Mathf.Cos(f * 7f) * 0.3f);
                    gift.Chute.Visible = true;
                    if (_fx.Rand(0, 1) < 0.35f) KartFireSmoke.Of(_fx).Glitter(p + Vector3.Up * 2.4f + _fx.RandDir() * 0.8f, Vector3.Down * 0.3f, new Color(1f, 0.85f, 0.5f), 0.3f);
                }
                else
                {
                    if (!gift.Landed)
                    {
                        gift.Landed = true; gift.Chute.Visible = false;
                        KartFireSmoke.Of(_fx).SnowPuff(land, 1.1f);      // powder thrown up and rolling out in a ring
                        Mg.Sfx("boing", -14, 1.4f, 0.12);
                    }
                    float left = (et - tick) / 60f;
                    float pulse = left < 3f ? 0.6f + 0.4f * Mathf.Abs(Mathf.Sin((float)_age * 8f)) : 1f;
                    gift.Root.Position = land + Vector3.Up * (0.1f + Mathf.Abs(Mathf.Sin((float)_age * 2f + id)) * 0.15f);
                    gift.Root.Rotation = new Vector3(0, (float)_age * 0.8f + id, 0);
                    gift.Root.Scale = Vector3.One * pulse;
                    if (_fx.Rand(0, 1) < 0.08f) KartFireSmoke.Of(_fx).Glitter(land + Vector3.Up * 1.4f + _fx.RandDir() * 0.5f, Vector3.Up * 0.5f, new Color(1f, 0.85f, 0.5f), 0.22f);
                }
            }
        }
        // taken (popped in Event), expired (a little poof) or gone from the wire
        var drop = new List<int>();
        foreach (var (id, gift) in _gifts)
        {
            if (gift.Gone) { float k = (float)Math.Clamp((_age - gift.GoneAge) / 0.25, 0, 1); gift.Root.Scale = Vector3.One * (1 - k); if (k >= 1) drop.Add(id); continue; }
            if (!seen.Contains(id)) { if (gift.Landed) _fx.Puff(gift.Root.Position + Vector3.Up * 0.5f, 0.9f, 6, Mg.Cream); drop.Add(id); }
        }
        foreach (var id in drop) { _gifts[id].Root.QueueFree(); _gifts.Remove(id); }
    }

    private void UpdateCut(SantaWire? sa, float tick, Camera3D? main, bool allowCut)
    {
        if (_cut is not null && _cut.Current)
        {
            bool over = _age - _cutStart > CutSeconds || !allowCut || _sleigh is null || !_sleigh.Visible;
            if (over) { EndCut(); return; }
            _cut.LookAt(ShotTarget(), Vector3.Up);
            return;
        }
        if (_passStartAge < 0 || !allowCut || main is null || !main.Current || sa?.P is not { Length: >= 6 } || _sleigh is null || !_sleigh.Visible) return;
        // a replay may hold the screen at the start: the shot can still begin while the sleigh is in the first part of its path
        if (_age - _passStartAge < CutDelay || _age - _passStartAge > CutDelay + 5.0) return;
        if ((tick - sa.T0) / Math.Max(1f, sa.T1 - sa.T0) > 0.45f) return;
        _passStartAge = -1;
        // the camera waits beside the path, a few seconds ahead of the sleigh and a little below it: the sleigh flies towards it and past
        float span = Math.Max(1, sa.T1 - sa.T0);
        float u = Math.Clamp((tick - sa.T0) / span, 0f, 1f);
        float ahead = Math.Min(1f, u + (float)(CutSeconds * 0.55 * 60.0) / span);
        var p = At(sa.P, ahead);
        var d = At(sa.P, Math.Min(1f, ahead + 0.02f)) - At(sa.P, Math.Max(0f, ahead - 0.02f)); d.Y = 0;
        var side = d.LengthSquared() > 1e-4f ? new Vector3(-d.Z, 0, d.X).Normalized() : Vector3.Right;
        _cut ??= new Camera3D { Name = "SantaCam", Near = 0.4f };
        if (_cut.GetParent() is null) AddChild(_cut);
        _cut.Environment = main.Environment; _cut.Attributes = main.Attributes; _cut.Far = main.Far; _cut.CullMask = main.CullMask; _cut.Fov = 48;
        _cut.GlobalPosition = p + side * (10f + _team * 0.7f) * _scale - Vector3.Up * 4.5f;
        MoonFill(_cut);
        _cut.LookAt(ShotTarget(), Vector3.Up);
        _restore = main;
        _cut.MakeCurrent();
        _cutStart = _age;
        Log.Info("santa", $"{_game}: sky shot");
    }

    /// <summary>The middle of sleigh and team, a little above the runners.</summary>
    private Vector3 ShotTarget() => _sleigh!.ToGlobal(new Vector3(0, 1.2f * _scale, -_team * 0.45f * _scale));

    private void EndCut()
    {
        if (_cut is null) return;
        if (_restore is not null && IsInstanceValid(_restore)) _restore.MakeCurrent();
        _cut.Current = false;
        _restore = null;
    }

    public override void _ExitTree() => EndCut();

    private void Snap(SantaWire? sa, float tick, Camera3D? live)
    {
        if (SnapDir is null) return;
        bool cutMid = CutActive && _age - _cutStart > CutSeconds * 0.5 && !_snapCut;
        // presents on the ground and in the live picture: at least two landed ones in front of the broadcast camera, within 45 m
        bool giftsDown = live is not null && live.Current && !_snapGifts && sa is not null && _sleigh is not null && !_sleigh.Visible && SeenGifts(live) >= 2;
        // a present faded because it sits by a lens or on the sight line (once per run)
        bool faded = !cutMid && !giftsDown && !_snapFade && live is not null && live.Current && FadedGift();
        if (!cutMid && !giftsDown && !faded) return;
        if (cutMid) _snapCut = true; else if (giftsDown) _snapGifts = true; else _snapFade = true;
        try
        {
            // the window's picture (the view's world may sit in a SubViewport)
            string lang = I18n.Language;
            string file = Path.Combine(SnapDir, $"santa_{_game}_{lang}_{(cutMid ? "sky" : giftsDown ? "gifts" : "fade")}_{(int)tick}.png");
            Screenshot.Instance.SaveTo(file);
            var near = new System.Text.StringBuilder();
            var camAt = live?.GlobalPosition ?? GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
            foreach (var (id, g) in _gifts)
                if (!g.Gone) near.Append($" #{id}:{(g.Landed ? "down" : "fall")} {camAt.DistanceTo(Body(g).C):0.0}m fade {g.Fade:0.00};");
            Log.Info("santa", "snap " + file + " presents:" + near);
        }
        catch (Exception e) { Log.Warn("santa", "snap: " + e.Message); }
    }

    private bool FadedGift() { foreach (var g in _gifts.Values) if (!g.Gone && g.Fade > 0.6f) return true; return false; }

    private int SeenGifts(Camera3D cam)
    {
        int n = 0;
        foreach (var g in _gifts.Values)
            if (g.Landed && !g.Gone && cam.IsPositionInFrustum(g.Root.GlobalPosition) && cam.GlobalPosition.DistanceTo(g.Root.GlobalPosition) < 45f * _scale) n++;
        return n;
    }

    private static Vector3 At(float[] p, float u) { var (x, y, z) = SantaPath.At(p, u); return new Vector3(x, y, z); }

    // ------------------------------------------------------------------ building

    private void EnsureSleigh()
    {
        if (_sleigh is not null) return;
        Node3D? model = LoadModel(ModelPath, 0, LodDistance * _scale);
        Node3D? lod = model is null ? null : LoadModel(LodPath, LodDistance * _scale, 0);
        if (model is not null)
        {
            _trail = model.FindChild("Trail", true, false) as Node3D;
            _team = 15.8f;
            if (lod is null) foreach (var gi in AllGeometry(model)) gi.VisibilityRangeEnd = 0;
            Log.Info("santa", $"sleigh model {ModelPath}{(lod is not null ? " + lod" : "")}, trail {(_trail is not null ? "node" : "fallback")}");
        }
        model ??= BuildProcedural();
        model.Scale = Vector3.One * _scale;
        _sleigh = new Node3D { Name = "Sleigh", Visible = false };
        _sleigh.AddChild(model);
        if (lod is not null) { lod.Scale = Vector3.One * _scale; _sleigh.AddChild(lod); }
        if (lod is not null || model.Name != "ProceduralSleigh") AddLights(_sleigh);
        AddChild(_sleigh);
        SetLayers(_sleigh);
        var bells = AudioService.Instance?.GetSfxStream("santa_bells");
        if (bells is not null)
        {
            _bells = new AudioStreamPlayer3D { Name = "Bells", Stream = bells, Bus = "SFX", UnitSize = 60f, MaxDistance = 900f, VolumeDb = (AudioService.Instance?.GainOf("santa_bells") ?? 0) + 7f };
            _sleigh.AddChild(_bells);
        }
    }

    /// <summary>Instantiates a sleigh glb (turned to face -Z like the scenes), loops its clip and limits its meshes to a distance band.</summary>
    private static Node3D? LoadModel(string path, float from, float to)
    {
        if (!ResourceLoader.Exists(path)) return null;
        try
        {
            var model = ResourceLoader.Load<PackedScene>(path)?.Instantiate<Node3D>();
            if (model is null) return null;
            if (model.FindChild("AnimationPlayer", true, false) is AnimationPlayer ap && ap.GetAnimationList() is { Length: > 0 } names)
            {
                string clip = Array.IndexOf(names, "fly_loop") >= 0 ? "fly_loop" : names[0];
                ap.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
                ap.Play(clip);
            }
            model.RotationDegrees = new Vector3(0, 180, 0);       // glTF forward is +Z, scenes face -Z (ModelRegistry)
            var tuned = new Dictionary<Material, Material>();
            foreach (var gi in AllGeometry(model))
            {
                if (gi is MeshInstance3D mi && mi.Mesh is { } mesh)
                    for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                        if (mesh.SurfaceGetMaterial(i) is BaseMaterial3D bm)
                        {
                            if (!tuned.TryGetValue(bm, out var t)) tuned[bm] = t = Tune(bm);
                            if (t != bm) mi.SetSurfaceOverrideMaterial(i, t);
                        }
                gi.VisibilityRangeBegin = from; gi.VisibilityRangeEnd = to;
                gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;   // high in the sky: its shadow would only flicker over the far cascades
            }
            return model;
        }
        catch (Exception e) { Log.Warn("santa", $"sleigh model {path}: {e.Message}"); return null; }
    }

    /// <summary>Material touches the glTF cannot carry: hair cards take their per-card coat colour from the vertex colours, keep the strand
    /// tips at a distance (lower alpha cut); Santa's velvet and fur get a soft pile sheen at grazing angles.</summary>
    private static Material Tune(BaseMaterial3D m)
    {
        string n = m.ResourceName ?? "";
        if (n.Contains("Card"))
        {
            var c = (BaseMaterial3D)m.Duplicate();
            c.VertexColorUseAsAlbedo = true;
            c.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            c.AlphaScissorThreshold = 0.35f;
            c.CullMode = BaseMaterial3D.CullModeEnum.Back;       // one-sided cards facing out of the coat (surface normals)
            return c;
        }
        if (n.StartsWith("santa_body"))
        {
            var c = (BaseMaterial3D)m.Duplicate();
            c.RimEnabled = true; c.Rim = 0.35f; c.RimTint = 0.55f;
            return c;
        }
        return m;
    }

    /// <summary>True when the scene's brightest sun is dim (Jingle Rally at night): the team gets its lantern glow and the sky shot a moon fill.</summary>
    private bool _night;

    /// <summary>Lighting for the team, so the textures read against a dark sky: the warm glow of the sleigh's carriage lanterns (always, brighter
    /// at night) on the sleigh, Santa and the wheel pair; at night also a cool moonlight fill carried by the sky-shot camera (see UpdateCut).</summary>
    private void AddLights(Node3D sleigh)
    {
        float sun = 0f;
        void Scan(Node n) { if (n is DirectionalLight3D d && d.Visible) sun = MathF.Max(sun, d.LightEnergy); foreach (var c in n.GetChildren()) Scan(c); }
        if (IsInsideTree()) Scan(GetTree().Root);
        _night = sun > 0f && sun < 1.2f;
        float k = _night ? 1f : 0.35f;
        foreach (int sx in new[] { -1, 1 })
            sleigh.AddChild(new OmniLight3D { Name = "Lantern", Position = new Vector3(sx * 0.83f, 1.15f, -1.05f) * _scale, LightColor = new Color(1f, 0.72f, 0.42f),
                LightEnergy = 2.4f * k, OmniRange = 8f * _scale, OmniAttenuation = 1.3f, ShadowEnabled = false, LightCullMask = _layers });
        if (_night)
            sleigh.AddChild(new OmniLight3D { Name = "SleighGlow", Position = new Vector3(0, 2.8f, 0.2f) * _scale, LightColor = new Color(1f, 0.8f, 0.55f),
                LightEnergy = 1.2f, OmniRange = 6f * _scale, OmniAttenuation = 1.2f, ShadowEnabled = false, LightCullMask = _layers });
        Log.Info("santa", $"{_game}: lights for {(_night ? "night" : "day")} (sun {sun:0.00})");
    }

    /// <summary>The moon fill: a narrow cool spot from just above the sky-shot camera along its view, so the side of the team facing the
    /// lens is lit (no silhouettes against the night sky). Only the team and the empty sky lie in its cone.</summary>
    private void MoonFill(Camera3D cam)
    {
        if (!_night || cam.GetNodeOrNull("MoonFill") is not null) return;
        cam.AddChild(new SpotLight3D { Name = "MoonFill", Position = new Vector3(0, 1.5f, 0), LightColor = new Color(0.66f, 0.75f, 1f), LightEnergy = 4f,
            SpotRange = 150f, SpotAngle = 24f, SpotAttenuation = 0.5f, SpotAngleAttenuation = 0.6f, ShadowEnabled = false, LightCullMask = _layers, Layers = _layers });
    }

    private static IEnumerable<GeometryInstance3D> AllGeometry(Node n)
    {
        if (n is GeometryInstance3D g) yield return g;
        foreach (var c in n.GetChildren()) foreach (var x in AllGeometry(c)) yield return x;
    }

    private static StandardMaterial3D Mat(string hex, float emit = 0f)
    {
        var m = new StandardMaterial3D { AlbedoColor = new Color(hex), Roughness = 0.6f };
        if (emit > 0) { m.EmissionEnabled = true; m.Emission = new Color(hex); m.EmissionEnergyMultiplier = emit; }
        return m;
    }

    private static MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 at, StandardMaterial3D mat, Vector3? rotDeg = null)
    {
        var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = at, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        if (rotDeg is { } r) mi.RotationDegrees = r;
        parent.AddChild(mi);
        return mi;
    }

    private static MeshInstance3D Ball(Node3D parent, float r, Vector3 at, StandardMaterial3D mat, Vector3? scale = null)
    {
        var mi = new MeshInstance3D { Mesh = new SphereMesh { Radius = r, Height = 2 * r, RadialSegments = 12, Rings = 6 }, MaterialOverride = mat, Position = at, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        if (scale is { } s) mi.Scale = s;
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>The fallback sleigh: forward is -Z.</summary>
    private Node3D BuildProcedural()
    {
        var root = new Node3D { Name = "ProceduralSleigh" };
        var red = Mat("D7263D"); var gold = Mat("FFC93C", 0.3f); var white = Mat("FFF6E5"); var brown = Mat("7A4B2B"); var dark = Mat("2A2433");
        var skin = Mat("F2C9A0"); var nose = Mat("FF2E2E", 2.5f); var sack = Mat("9B6B3F"); var green = Mat("1F9A5A"); var antler = Mat("D9C29A");
        // sleigh
        Box(root, new Vector3(2.0f, 0.9f, 3.0f), new Vector3(0, 0.9f, 0.6f), red);
        Box(root, new Vector3(2.1f, 0.22f, 3.1f), new Vector3(0, 1.38f, 0.6f), gold);
        Box(root, new Vector3(2.0f, 1.3f, 0.45f), new Vector3(0, 1.25f, -0.95f), red, new Vector3(-20, 0, 0));
        foreach (int sx in new[] { -1, 1 })
        {
            Box(root, new Vector3(0.14f, 0.14f, 3.9f), new Vector3(sx * 0.8f, 0.18f, 0.4f), gold);
            Box(root, new Vector3(0.14f, 0.6f, 0.14f), new Vector3(sx * 0.8f, 0.48f, -1.35f), gold);
            Box(root, new Vector3(0.14f, 0.6f, 0.14f), new Vector3(sx * 0.8f, 0.48f, 1.8f), gold);
            Box(root, new Vector3(0.14f, 0.5f, 0.14f), new Vector3(sx * 0.8f, 0.35f, -1.8f), gold, new Vector3(-50, 0, 0));
        }
        // Santa
        Box(root, new Vector3(1.1f, 1.2f, 0.9f), new Vector3(0, 1.95f, 0.9f), red);
        Box(root, new Vector3(1.15f, 0.2f, 0.95f), new Vector3(0, 1.72f, 0.9f), dark);
        Box(root, new Vector3(0.3f, 0.22f, 0.05f), new Vector3(0, 1.72f, 0.42f), gold);
        Ball(root, 0.36f, new Vector3(0, 2.82f, 0.85f), skin);
        Ball(root, 0.36f, new Vector3(0, 2.6f, 0.62f), white, new Vector3(1, 0.9f, 0.6f));
        Box(root, new Vector3(0.78f, 0.2f, 0.75f), new Vector3(0, 3.1f, 0.85f), white);
        var hat = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.34f, Height = 0.7f, RadialSegments = 12 }, MaterialOverride = red, Position = new Vector3(0, 3.5f, 0.95f), RotationDegrees = new Vector3(25, 0, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(hat);
        Ball(root, 0.13f, new Vector3(0, 3.78f, 1.12f), white);
        foreach (int sx in new[] { -1, 1 }) { Box(root, new Vector3(0.3f, 0.9f, 0.3f), new Vector3(sx * 0.65f, 2.1f, 0.5f), red, new Vector3(50, 0, 0)); Ball(root, 0.15f, new Vector3(sx * 0.65f, 1.85f, 0.15f), dark); }
        // sack of presents
        Ball(root, 0.75f, new Vector3(0, 2.0f, 1.8f), sack, new Vector3(1, 1.1f, 0.9f));
        Box(root, new Vector3(0.45f, 0.45f, 0.45f), new Vector3(-0.25f, 2.75f, 1.7f), green, new Vector3(0, 20, 10));
        Box(root, new Vector3(0.4f, 0.4f, 0.4f), new Vector3(0.3f, 2.7f, 1.9f), gold, new Vector3(0, -15, -8));
        // reins
        foreach (int sx in new[] { -1, 1 }) Box(root, new Vector3(0.04f, 0.04f, 6.6f), new Vector3(sx * 0.45f, 1.7f, -4.1f), gold, new Vector3(-6, 0, 0));
        // reindeer: two pairs, then Rudolph
        void Deer(float x, float z, bool rudolph)
        {
            var d = new Node3D { Position = new Vector3(x, 0, z) };
            root.AddChild(d);
            Box(d, new Vector3(0.6f, 0.65f, 1.5f), new Vector3(0, 1.5f, 0), brown);
            Box(d, new Vector3(0.62f, 0.2f, 0.22f), new Vector3(0, 1.85f, -0.35f), red);
            Ball(d, 0.11f, new Vector3(0, 1.68f, -0.47f), gold);
            Box(d, new Vector3(0.32f, 0.6f, 0.32f), new Vector3(0, 2.05f, -0.75f), brown, new Vector3(-30, 0, 0));
            Box(d, new Vector3(0.4f, 0.38f, 0.6f), new Vector3(0, 2.32f, -1.05f), brown);
            Ball(d, rudolph ? 0.14f : 0.09f, new Vector3(0, 2.25f, -1.38f), rudolph ? nose : dark);
            foreach (int sx in new[] { -1, 1 })
            {
                Box(d, new Vector3(0.06f, 0.5f, 0.06f), new Vector3(sx * 0.16f, 2.72f, -0.98f), antler, new Vector3(0, 0, sx * 25));
                Box(d, new Vector3(0.06f, 0.06f, 0.32f), new Vector3(sx * 0.27f, 2.9f, -0.98f), antler);
                Box(d, new Vector3(0.05f, 0.25f, 0.05f), new Vector3(sx * 0.3f, 3.0f, -1.08f), antler);
            }
            foreach (float lx in new[] { -0.2f, 0.2f })
                foreach (float lz in new[] { -0.55f, 0.55f })
                {
                    var hip = new Node3D { Position = new Vector3(lx, 1.3f, lz) };
                    d.AddChild(hip);
                    Box(hip, new Vector3(0.14f, 0.85f, 0.14f), new Vector3(0, -0.42f, 0), brown);
                    _legs.Add(hip);
                }
            Box(d, new Vector3(0.18f, 0.18f, 0.18f), new Vector3(0, 1.75f, 0.8f), white);   // tail
        }
        Deer(-0.55f, -3.1f, false); Deer(0.55f, -3.1f, false); Deer(-0.55f, -5.5f, false); Deer(0.55f, -5.5f, false); Deer(0, -7.9f, true);
        _trail = new Node3D { Name = "Trail", Position = new Vector3(0, 0.25f, 2.4f) };
        root.AddChild(_trail);
        return root;
    }

    /// <summary>Santa's wrapped parcel with a kraft gift tag (prop_santa_present), else the rally item box, else the plain present, else boxes in code.</summary>
    private static readonly Lazy<GlbMesh?> Present = new(() =>
    {
        string stem = Array.Find(new[] { "prop_santa_present", "wk_gift_box_boost", "prop_present" }, GlbProp.Exists) ?? "";
        var m = stem.Length > 0 ? GlbProp.Load(stem) : null;
        Log.Info("santa", m is null ? "present: procedural box" : $"present: {stem}.glb, {m.Mesh.GetSurfaceCount()} surfaces ({m.TexturedSurfaces} textured), {m.Triangles} tris");
        return m;
    });

    private static readonly Lazy<GlbMesh?> ChuteGlb = new(() => GlbProp.Exists("prop_gift_chute") ? GlbProp.Load("prop_gift_chute", lods: false) : null);
    private static Material[]? _presentMats, _chuteMats;

    /// <summary>Per-instance copies of the mesh's materials that write depth in every pass: a present that fades near a camera goes through
    /// the transparent pass, where without depth writes its own faces do not sort (the inside and snow cap drew over the foil: a white box).</summary>
    private static void DepthAlways(MeshInstance3D mi, ref Material[]? cache)
    {
        int n = mi.Mesh.GetSurfaceCount();
        if (cache is null)
        {
            cache = new Material[n];
            for (int i = 0; i < n; i++)
            {
                var m = mi.Mesh.SurfaceGetMaterial(i);
                if (m is BaseMaterial3D b) { b = (BaseMaterial3D)b.Duplicate(); b.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Always; m = b; }
                cache[i] = m;
            }
        }
        for (int i = 0; i < n && i < cache.Length; i++) if (cache[i] is not null) mi.SetSurfaceOverrideMaterial(i, cache[i]);
    }

    private Gift MakeGift()
    {
        var root = new Node3D { Name = "SantaGift" };
        if (Present.Value is { } gm)
        {
            var size = gm.Bounds.Size;
            float s = 1.3f / Math.Max(0.1f, Math.Max(size.X, Math.Max(size.Y, size.Z)));
            var mi = new MeshInstance3D { Mesh = gm.Mesh, Scale = Vector3.One * s, Position = new Vector3(-gm.Bounds.GetCenter().X * s, -gm.Bounds.Position.Y * s, -gm.Bounds.GetCenter().Z * s) };
            DepthAlways(mi, ref _presentMats);
            root.AddChild(mi);
        }
        else
        {
            var g = Mat("1F9A5A"); var r = Mat("D7263D"); var gold = Mat("FFC93C", 0.4f);
            Box(root, new Vector3(1.1f, 1.0f, 1.1f), new Vector3(0, 0.5f, 0), g);
            Box(root, new Vector3(0.22f, 1.04f, 1.14f), new Vector3(0, 0.5f, 0), r);
            Box(root, new Vector3(1.14f, 1.04f, 0.22f), new Vector3(0, 0.5f, 0), r);
            Box(root, new Vector3(0.5f, 0.22f, 0.22f), new Vector3(0, 1.1f, 0), gold, new Vector3(0, 45, 25));
            Box(root, new Vector3(0.5f, 0.22f, 0.22f), new Vector3(0, 1.1f, 0), gold, new Vector3(0, -45, -25));
        }
        // the ribbon parachute: prop_gift_chute.glb (silk canopy and cords, attach point at its origin) on the lid, else a cone in code
        var chute = new Node3D { Name = "Chute", Position = new Vector3(0, 1.25f, 0) };
        if (ChuteGlb.Value is { } cg)
        {
            var cmi = new MeshInstance3D { Mesh = cg.Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            DepthAlways(cmi, ref _chuteMats);
            chute.AddChild(cmi);
        }
        else
        {
            var cm = Mat("FF9AA5"); cm.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            chute.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.15f, BottomRadius = 1.25f, Height = 0.6f, RadialSegments = 10, CapBottom = false }, MaterialOverride = cm, Position = new Vector3(0, 1.45f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            var sm = Mat("FFF6E5");
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                Box(chute, new Vector3(0.03f, 1.6f, 0.03f), new Vector3(sx * 0.6f, 0.6f, sz * 0.6f), sm, new Vector3(sz * 20, 0, -sx * 20));
        }
        root.AddChild(chute);
        AddChild(root);
        SetLayers(root);
        var gift = new Gift { Root = root, Chute = chute };
        var geos = new List<GeometryInstance3D>();
        void Walk(Node n) { if (n is GeometryInstance3D gi) geos.Add(gi); foreach (var ch in n.GetChildren()) Walk(ch); }
        Walk(root);
        gift.Geos = geos.ToArray();
        return gift;
    }

    private void SetLayers(Node n)
    {
        if (n is VisualInstance3D vi) vi.Layers = _layers;
        foreach (var c in n.GetChildren()) SetLayers(c);
    }

    /// <summary>The render tick of the last update (tests, debug).</summary>
    public float LastTick => _lastTick;
}
