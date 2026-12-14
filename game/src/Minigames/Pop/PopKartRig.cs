using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Characters;
using Expression = PartyElephant.Game.Characters.Expression;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// ONE Jingle Pop kart on screen (live or replay copy): the Blender car in lit slot-colour paint, the player's own avatar seated in it (reacting to pops,
/// steals, falls, knock-outs, wins), 3 to 4 latex balloons with string and bobbing physics (rendered through the layer's <see cref="PopBalloonBatch"/>),
/// the status visuals (shield bubble, mirror star, holly wreath, orbiting snowballs, boost flame, ram glow, blinking invulnerability, ghost shimmer),
/// the gremlin form for states 7 to 9, the carry-back balloon for state 4 and a blob shadow. The view fills a <see cref="PopKartPose"/> every frame
/// (from an interpolated frame, or a replay sample for copies) and calls <see cref="Apply"/>.
/// </summary>
public sealed class PopKartRig
{
    private const int MaxB = PopBalloonBatch.PerRig;
    /// <summary>Balloon size (the mesh is 1.0 wide, 1.4 tall: these are about 0.62 x 0.87 m) and string length from the anchor behind the seat.</summary>
    public const float BalloonScale = 0.62f, BalloonString = 1.3f;
    private static readonly Color StringCream = new("EDE6D8");

    public Node3D Root { get; }
    public int Id { get; }
    public int Seat { get; }
    public string PlayerName { get; }
    public uint Layer { get; }
    /// <summary>Optional effects sink for dust, gremlin trails and knock-out smoke (the view sets it; null = none).</summary>
    public PopFx? Fx { get; set; }
    /// <summary>Ground height under the kart for the blob shadow (NaN: estimated from the last grounded frame).</summary>
    public float GroundY { get; set; } = float.NaN;
    /// <summary>Optional layer for fading tyre tracks (the view sets it for live rigs only; null = none).</summary>
    public PopTrackLayer? Tracks { get; set; }
    /// <summary>What the kart drives on, from the view each frame: <see cref="PopSurface"/> 0 snow, 1 ice, 2 slush, 3 deep snow. Colours the spray and the tracks.</summary>
    public int Surface { get; set; }
    /// <summary>The floor under the kart is hard (road, wood, biscuit, platform: rubber skid marks) and whether it moves with the kart (disc, conveyor: marks vanish fast).</summary>
    public bool Hard { get; set; }
    /// <summary>The drawn ground under a point (x, z, the kart's height) or NaN: the tyres follow it (<see cref="KartFit.WheelLift"/>). Null: they stay on the model.</summary>
    public Func<float, float, float, float>? Ground { get; set; }
    public bool Moving { get; set; }
    public AvatarActor? Avatar => _avatar;
    public Color BalloonColor { get; }
    public Vector3 SeatWorldPos => Root.ToGlobal(_model.Seat + new Vector3(0, 0.75f, 0));
    public int BalloonCount => _count;

    private float _dissolve;
    private readonly List<GeometryInstance3D> _geos = new();
    private int _geoCount = -1;
    /// <summary>Dithers the whole kart (body, avatar, balloons) out so it never blocks a camera that looks past it; 0 solid, 1 almost gone.</summary>
    public void SetDissolve(float a)
    {
        a = Mathf.Clamp(a, 0f, 1f);
        if (MathF.Abs(a - _dissolve) < 0.015f && !(a == 0f && _dissolve != 0f)) return;
        _dissolve = a;
        _geos.Clear();
        void Walk(Node n) { if (n is GeometryInstance3D g && g is not GpuParticles3D) _geos.Add(g); foreach (var c in n.GetChildren()) Walk(c); }
        Walk(Root);
        float t = a * 0.92f;
        foreach (var g in _geos) if (GodotObject.IsInstanceValid(g)) g.Transparency = t;
    }
    public event Action<Vector3, Color, int>? BalloonLost;

    private readonly KartWheelModel _model;
    private readonly int _car;
    private readonly PopWheelRig _wheels;
    private readonly MeshInstance3D? _hullMi;
    private readonly Dictionary<string, Variant> _paint = new();
    private readonly Node3D _parent;
    private readonly MeshInstance3D _body, _shadow;
    private readonly BodyBounce _bounce = new();      // the body bobs on its springs over the wheels (landings, bumps, crashes)
    private readonly PopGremlinVisual _grem;
    private readonly AvatarActor? _avatar;
    private readonly PopBalloonBatch _batch;
    private readonly int _slot;
    private readonly Vector3[] _bp = new Vector3[MaxB], _bv = new Vector3[MaxB];
    private readonly float[] _inf = new float[MaxB];
    private int _count;
    private bool _init, _relayer;
    private Vector3 _lastPos, _anchorW;
    private int _prevState = -1;
    private float _squash, _lastGround, _flashT;
    private double _dustAt;
    private MeshInstance3D? _shield, _mirror, _holly, _flame, _rescue, _rescueLine;
    private MeshInstance3D? _sprig, _pull, _spare, _hearts, _soot;   // status bits (PopKartPose.Fx): magnet sprig + pull ring, inflating balloon, hearts, soot
    private double _spareAt = -1;
    private readonly MeshInstance3D?[] _orbit = new MeshInstance3D?[3];
    private bool _disposed;
    private Node3D? _avatarNode => _avatar;

    private static readonly Dictionary<string, Material> MatCache = new();

    public PopKartRig(int id, int seat, string name, string avatarId, int car, uint layer, Node3D parent, bool withAvatar = true)
    {
        Id = id; Seat = seat; PlayerName = name; Layer = layer; _parent = parent;
        BalloonColor = Mg.SlotColor(seat);
        var wm = KartWheelModels.Get(car);
        _model = wm; _car = car;
        Root = new Node3D { Name = "PopKart" + id + (layer == PopLayers.Replay ? "_r" : "") };
        var paint = Mg.Mat("pop_kart");
        void InitParams(MeshInstance3D mi)
        {
            mi.SetInstanceShaderParameter("color", Mg.SlotColor(seat));
            mi.SetInstanceShaderParameter("color2", Mg.SlotColor2(seat));
            mi.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(seat));
        }
        _body = new MeshInstance3D { Name = "Body", Mesh = _model.Far, MaterialOverride = _model.NeedsOverride ? paint : null, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        InitParams(_body);
        Root.AddChild(_body);
        var hullMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("3A2348") };
        if (_model.Outline is not null)
        {
            _hullMi = new MeshInstance3D { Name = "Hull", Mesh = _model.Outline, MaterialOverride = hullMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _body.AddChild(_hullMi);
        }
        _wheels = new PopWheelRig(Root, wm, paint, hullMat, car, InitParams);
        _grem = new PopGremlinVisual(Mg.SlotColor(seat), Mg.SlotColor2(seat), Mg.SlotTone(seat), layer) { Visible = false };
        Root.AddChild(_grem);
        if (withAvatar)
        {
            _avatar = KartAvatarSeat.Seat(Root, avatarId, _model.Seat, 0.8f, 0.5f, id, layer);
            NoShadow(_avatar);
        }
        _shadow = new MeshInstance3D { Name = "Shadow" + id, Mesh = Mg.GroundQuad(), MaterialOverride = Mg.Flat(new Color(0.05f, 0.07f, 0.16f, 0.5f), soft: 0.7f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(Root);
        parent.AddChild(_shadow);
        _batch = PopBalloonBatch.For(parent, layer);
        _slot = _batch.Alloc();
        SetLayers(Root, layer);
        _shadow.Layers = layer;
    }

    public static void SetLayers(Node n, uint layers) => KartAvatarSeat.SetLayers(n, layers);

    private static void NoShadow(Node n)
    {
        if (n is GeometryInstance3D g) g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        foreach (var c in n.GetChildren()) NoShadow(c);
    }

    // ------------------------------------------------------------------ reactions (called by the view on events)

    public void OnPopped() { _squash = 1f; _flashT = 0.35f; _avatar?.React(Situation.Hit); Wobble(2.5f); }
    public void OnSteal(bool thief)
    {
        if (thief) { _avatar?.React(Situation.Taunt); _avatar?.SetExpression(Expression.Smug, 1.4f); Fx?.Sparkles(SeatWorldPos + Vector3.Up * 0.5f, Mg.Gold, 8); }
        else { _avatar?.React(Situation.Hit); Wobble(3f); }
    }
    public void OnKnockedOut() { _avatar?.React(Situation.Eliminated); }
    public void OnWin() { _avatar?.React(Situation.RoundWin); Wobble(1.5f); }
    public void OnFall() { _avatar?.React(Situation.Fall); }
    public void OnItemUse() { _avatar?.SetExpression(Expression.Smug, 0.9f); _avatar?.PlayGesture(Gesture.Point); _relayer = true; }
    public void OnItemPickup() { _avatar?.SetExpression(Expression.Happy, 0.8f); }
    public void OnBlocked() { _avatar?.SetExpression(Expression.Surprised, 0.7f); Wobble(1.2f); }

    /// <summary>Kicks every balloon sideways (a hit, a bump).</summary>
    public void Wobble(float power)
    {
        _bounce.Kick(-power * 0.35f, -power * 0.2f, (Id % 2 == 0 ? 1f : -1f) * power * 0.15f);
        for (int i = 0; i < MaxB; i++) _bv[i] += new Vector3(Mathf.Sin(i * 2.1f + 1f), 0.4f, Mathf.Cos(i * 1.7f)) * power;
    }

    public Vector3 BalloonWorldPos(int index)
    {
        index = Math.Clamp(index, 0, MaxB - 1);
        var d = (_bp[index] - _anchorW);
        d = d.LengthSquared() < 1e-4f ? Vector3.Up : d.Normalized();
        return _bp[index] + d * (0.72f * BalloonScale);
    }

    // ------------------------------------------------------------------ per frame

    public void Apply(in PopKartPose p, double dt, double age, float camDist, bool visible = true)
    {
        if (_disposed) return;
        float fdt = (float)Math.Clamp(dt, 0.0005, 0.05);
        bool show = visible && p.State != 6;
        if (Root.Visible != show) Root.Visible = show;
        _shadow.Visible = show;
        if (!show) { HideBalloons(); _prevState = p.State; return; }

        bool grem = p.State is 7 or 8 or 9;
        var basis = new Basis(Vector3.Up, -p.Yaw) * new Basis(Vector3.Right, p.Pitch) * new Basis(Vector3.Back, p.Roll);
        Root.Transform = new Transform3D(basis, p.Pos);
        bool teleport = _init && (p.Pos - _lastPos).LengthSquared() > 12f * 12f;
        _lastPos = p.Pos;

        // body / gremlin switch
        if (_body.Visible == grem) _body.Visible = !grem;
        if (_grem.Visible != grem) _grem.Visible = grem;
        float flash = 0;
        if (p.Invuln && p.State != 5) flash = Mathf.Sin((float)age * 34f) > 0 ? 0.4f : 0f;
        if (_flashT > 0) { _flashT -= fdt; flash = Math.Max(flash, _flashT * 2.2f); }
        float ghost = p.Ghost && !p.Invuln ? 0.38f : 0f;
        if (!grem)
        {
            Paint("flash", flash);
            Paint("ghost", ghost);
            Paint("dull", p.State == 5 ? 1f : 0f);
            Color glow = p.Ram ? new Color(1f, 0.5f, 0.1f) * (0.45f + 0.25f * Mathf.Sin((float)age * 18f)) : p.Boost ? new Color(1f, 0.7f, 0.2f) * 0.3f : Colors.Black;
            Paint("glow", glow);
            float stretch = p.Boost ? 1.07f : 1f;
            _body.Scale = new Vector3(1f / Mathf.Sqrt(stretch), 1f, stretch);
            _bounce.Step(p.Pos, new Vector3(Mathf.Sin(p.Yaw), 0, -Mathf.Cos(p.Yaw)), dt, teleport || camDist > 110f || p.State is 3 or 5);
            _body.Position = new Vector3(0, _bounce.Heave, 0);
            _body.Rotation = new Vector3(_bounce.Pitch, 0, _bounce.Roll);
        }
        else
        {
            _grem.SetFlash(flash); _grem.SetGhost(ghost);
            _grem.Animate(dt, age, p.State, p.Speed);
            if (p.State == 7 && p.Speed > 12 && Fx is not null && age - _dustAt > 0.07)
            {
                _dustAt = age;
                Fx.Sparkles(p.Pos + Vector3.Up * 0.2f - basis.Z * -0.3f, BalloonColor.Lightened(0.3f), 1);
            }
        }

        // wheels: real turning wheels near the camera, the baked one-mesh body further away
        bool nearWheels = !grem && _wheels.HasMeshes && camDist < PopWheelRig.WheelsNear + (_wheels.Shown ? 8f : 0f);
        if (nearWheels != _wheels.Shown) SwapWheels(nearWheels);
        _wheels.Animate(p, fdt, KartAvatarSeat.FitOld ? null : Ground);
        if (!grem && p.State != 5 && !teleport) _wheels.Emit(p, Id + (Layer == PopLayers.Replay ? 1000 : 0), Fx, Tracks, Surface, camDist, fdt, age, p.Boost ? 1.07f : 1f, Hard, Moving);
        else if (teleport) Tracks?.Lift(Id + (Layer == PopLayers.Replay ? 1000 : 0));

        UpdateAvatar(p, grem, camDist, age);
        UpdateBalloons(p, grem, fdt, age, camDist, teleport);
        UpdateStatus(p, grem, age, fdt);
        UpdateShadow(p);
        if (_relayer && _avatar is not null) { SetLayers(_avatar, Layer); _relayer = false; }
        if (p.Boost && !grem && Fx is not null && age - _dustAt > 0.06)
        {
            _dustAt = age;
            KartFireSmoke.Of(Fx.Particles).Boost(Root.GlobalTransform * _model.Exhaust, basis.Z, new Vector3(p.Vel.X, 0, p.Vel.Z), 0.85f);
        }
        _prevState = p.State;
        _init = true;
    }

    private void Paint(string name, float v)
    {
        if (_paint.TryGetValue(name, out var o) && o.VariantType == Variant.Type.Float && Mathf.IsEqualApprox((float)o, v)) return;
        _paint[name] = v;
        _body.SetInstanceShaderParameter(name, v);
        _wheels.ForEachTyre(t => t.SetInstanceShaderParameter(name, v));
    }

    private void Paint(string name, Color v)
    {
        if (_paint.TryGetValue(name, out var o) && o.VariantType == Variant.Type.Color && ((Color)o).IsEqualApprox(v)) return;
        _paint[name] = v;
        _body.SetInstanceShaderParameter(name, v);
        _wheels.ForEachTyre(t => t.SetInstanceShaderParameter(name, v));
    }

    private void SwapWheels(bool near)
    {
        _wheels.SetShown(near);
        _body.Mesh = near ? _wheels.BodyMesh : _wheels.BakedBody;
        if (_hullMi is not null) _hullMi.Mesh = near ? _wheels.HullMesh : _wheels.BakedHull;
    }

    private void UpdateAvatar(in PopKartPose p, bool grem, float camDist, double age)
    {
        if (_avatar is null) return;
        bool shown = KartAvatarSeat.Lod(_avatar, camDist);
        if (!shown) return;
        if (grem)
        {
            _avatar.Position = new Vector3(0, 0.98f, -0.02f);
            _avatar.Scale = Vector3.One * 0.36f;
        }
        else
        {
            // the shoulders just above the cockpit rim (KartFit.DriverFeet); a primitive kart keeps the old seat
            bool fit = _model.HasWheels && !KartAvatarSeat.FitOld;
            _avatar.Position = new Vector3(_model.Seat.X, (fit ? KartFit.DriverFeet(_car) : _model.Seat.Y - 0.2f) + _bounce.Heave * 0.9f, _model.Seat.Z);
            _avatar.Scale = Vector3.One * (fit ? KartFit.DriverScale : 0.85f);
            float lean = Mathf.Clamp(p.Roll * 0.9f + p.Tier * 0.07f, -0.6f, 0.6f);
            KartAvatarSeat.Lean(_avatar, lean, p.Pitch);
        }
        if (p.State != _prevState)
        {
            int s = p.State;
            bool wasDriving = _prevState is 0 or 1 or 2;
            if (s == 3) _avatar.React(Situation.Fall);
            else if (s == 4) _avatar.React(Situation.Stunned);
            else if (s == 5) _avatar.React(Situation.Eliminated);
            else if (s is 7 or 9) { _avatar.PlayGesture(Gesture.DizzyWobble, loop: true); _avatar.SetExpression(Expression.Dizzy); }
            else if (s == 8) { _avatar.PlayGesture(Gesture.Slump, loop: true); _avatar.SetExpression(Expression.Crying); }
            else if (s is 0 or 1 or 2 && !wasDriving && _prevState != -1) { _avatar.PlayGesture(Gesture.Hold, loop: true); _avatar.SetExpression(Expression.Focused); }
            _relayer = true;
        }
        else if (p.State is 0 or 1 && _avatar.Expression != Expression.Surprised)
        {
            var want = p.Tier != 0 ? Expression.Effort : p.Balloons == 1 ? Expression.Nervous : p.Boost ? Expression.Cheering : Expression.Focused;
            if (_avatar.Expression != want && Mathf.Abs(Mathf.Sin((float)age * 0.9f + Id)) > 0.0f && (Id + (int)(age * 3)) % 7 == 0) _avatar.SetExpression(want);
        }
    }

    // ------------------------------------------------------------------ balloons

    private void HideBalloons()
    {
        if (_slot < 0) return;
        for (int i = 0; i < MaxB; i++) _batch.HideBalloon(_slot + i, 0);
        if (_rescue is not null) _rescue.Visible = false;
        if (_rescueLine is not null) _rescueLine.Visible = false;
    }

    private void UpdateBalloons(in PopKartPose p, bool grem, float dt, double age, float camDist, bool teleport)
    {
        if (_slot < 0) return;
        int n = grem || p.State == 5 ? 0 : Math.Clamp(p.Balloons, 0, MaxB);
        var up = Vector3.Up;
        var s = _model.Seat;
        _anchorW = Root.ToGlobal(new Vector3(0, s.Y + 0.28f, s.Z + 0.34f));
        if (!_init || teleport) { _count = n; for (int i = 0; i < MaxB; i++) { _bp[i] = _anchorW + up * 1.1f; _bv[i] = Vector3.Zero; _inf[i] = i < n ? 1f : 0f; } }
        if (n < _count)
        {
            for (int i = n; i < _count; i++) { _inf[i] = 0; BalloonLost?.Invoke(BalloonWorldPos(i), BalloonColor, i); }
            Wobble(1.6f);
        }
        else if (n > _count)
            for (int i = _count; i < n; i++) { _inf[i] = 0.001f; _bp[i] = _anchorW + up * 0.2f; _bv[i] = up * 2f; }
        _count = n;

        // rest layout: a tight bunch whose centres float about 1.4 m above the driver's head (knots about 1.25 m up the strings)
        float spread = n switch { 1 => 0f, 2 => 0.32f, 3 => 0.37f, _ => 0.44f };
        float L = BalloonString;
        for (int i = 0; i < MaxB; i++)
        {
            if (i >= n) { _batch.HideBalloon(_slot + i, 0); continue; }
            float ang = (float)i / Math.Max(1, n) * Mathf.Tau + 0.5f + (n == 2 ? 1.2f : 0f);
            var off = n == 1 ? Vector3.Zero : new Vector3(Mathf.Sin(ang), 0, Mathf.Cos(ang)) * spread;
            // rotate the fan with the kart so the layout does not swim when it turns
            off = Root.GlobalBasis * off;
            var target = _anchorW + up * (L + 0.1f * Mathf.Sin((float)age * 1.9f + i * 1.7f)) + off;
            // they trail a little behind at speed (capped: a chase camera must still see the kart under them)
            target -= (p.Vel * 0.06f).LimitLength(0.7f);
            target += new Vector3(Mathf.Sin((float)age * 1.3f + i), 0, Mathf.Cos((float)age * 1.1f + i * 2f)) * 0.05f;
            var acc = (target - _bp[i]) * 38f - _bv[i] * 6.5f;
            _bv[i] += acc * dt;
            _bp[i] += _bv[i] * dt;
        }
        // balloons push each other apart
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                var d = _bp[i] - _bp[j]; d.Y = 0;
                float l = d.Length();
                const float gap = 0.95f * BalloonScale;
                if (l < gap && l > 1e-4f) { var push = d / l * (gap - l) * 0.5f; _bp[i] += push; _bp[j] -= push; }
            }
        _squash = Mathf.Max(0, _squash - dt * 3f);
        bool strings = camDist < 160f;
        for (int i = 0; i < MaxB; i++)
        {
            if (i >= n) continue;
            if (_inf[i] < 1f) _inf[i] = Mathf.Min(1f, _inf[i] + dt * 2.2f);
            // keep the string no longer than its length
            var rel = _bp[i] - _anchorW;
            float maxLen = BalloonString + 0.3f;
            if (rel.Length() > maxLen) { _bp[i] = _anchorW + rel.Normalized() * maxLen; rel = _bp[i] - _anchorW; }
            var axis = (rel + up * 0.7f).Normalized();
            float sc = Mg.EaseOutBack(_inf[i]) * (1f + 0.06f * Mathf.Sin((float)age * 3f + i) + 0.12f * _squash * Mathf.Sin((float)age * 40f));
            sc = Math.Max(0.01f, sc) * BalloonScale;
            var x = Mathf.Abs(axis.Y) > 0.97f ? Vector3.Right : up.Cross(axis).Normalized();
            var z = x.Cross(axis).Normalized();
            x = axis.Cross(z).Normalized();
            var basis = new Basis(x * sc, axis * sc, z * sc);
            _batch.SetBalloon(_slot + i, new Transform3D(basis, _bp[i]), BalloonColor);
            if (strings)
            {
                var sag = new Vector3(0, -0.07f, 0) + (-p.Vel * 0.012f);
                _batch.SetString(_slot + i, _anchorW, _bp[i] + axis * 0.02f, sag);
            }
            else _batch.HideBalloon(_slot + i, 0);
        }
    }

    // ------------------------------------------------------------------ status visuals

    private static Material Shared(string key, Func<Material> make)
    {
        if (!MatCache.TryGetValue(key, out var m) || !GodotObject.IsInstanceValid(m)) MatCache[key] = m = make();
        return m;
    }

    private void UpdateStatus(in PopKartPose p, bool grem, double age, float dt)
    {
        float h = grem ? 0.55f : 0.85f;
        bool alive = !grem && p.State is 0 or 1 or 2;
        // shield bubble
        if (p.Shield && alive)
        {
            _shield ??= MakeAura("Shield", 1.75f, new Color(0.45f, 0.85f, 1f), 0.9f);
            _shield.Visible = true; _shield.Position = new Vector3(0, h + 0.1f, 0);
            _shield.Scale = Vector3.One * (1f + 0.025f * Mathf.Sin((float)age * 5f));
        }
        else if (_shield is not null) _shield.Visible = false;
        if (p.Mirror && alive)
        {
            _mirror ??= MakeStar();
            _mirror.Visible = true;
            _mirror.Position = new Vector3(0, 3.75f + 0.1f * Mathf.Sin((float)age * 3f), 0.2f);   // above the balloons, which hid it at 2.55 m
            _mirror.Rotation = new Vector3(0, (float)age * 2.2f, 0);
            _mirror.Scale = Vector3.One * 1.3f;
        }
        else if (_mirror is not null) _mirror.Visible = false;
        if (p.Holly && alive)
        {
            _holly ??= MakeHolly();
            _holly.Visible = true; _holly.Position = new Vector3(0, 0.4f, 0);
            _holly.Rotation = new Vector3(0, (float)age * 1.6f, 0);
        }
        else if (_holly is not null) _holly.Visible = false;
        for (int i = 0; i < 3; i++)
        {
            bool on = alive && i < p.Orbit;
            if (on)
            {
                _orbit[i] ??= MakeSnowball();
                float a = (float)age * 2.6f + i * Mathf.Tau / Math.Max(1, p.Orbit);
                _orbit[i]!.Visible = true;
                _orbit[i]!.Position = new Vector3(Mathf.Sin(a) * 1.7f, 0.95f + 0.1f * Mathf.Sin(a * 2f), Mathf.Cos(a) * 1.7f);
            }
            else if (_orbit[i] is not null) _orbit[i]!.Visible = false;
        }
        // boost flame
        if (p.Boost && alive && Fx is null)
        {
            _flame ??= MakeFlame();
            _flame.Visible = true;
            float fl = 0.8f + 0.35f * Mathf.Sin((float)age * 55f);
            _flame.Position = _model.Exhaust + new Vector3(0, 0, 0.35f * fl);
            _flame.Scale = new Vector3(0.9f, fl, 0.9f);
        }
        else if (_flame is not null) _flame.Visible = false;
        UpdateFxBits(p.Fx, alive, age);
        // the carry-back balloon (state 4)
        if (p.State == 4)
        {
            if (_rescue is null)
            {
                _rescue = new MeshInstance3D { Mesh = PopBalloonMeshes.Balloon, MaterialOverride = Mg.Mat("pop_balloon"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Rescue" };
                _rescue.SetInstanceShaderParameter("tint", new Color("F2364B").SrgbToLinear());
                _rescueLine = new MeshInstance3D { Mesh = PopBalloonMeshes.String, MaterialOverride = PopBalloonBatch.NearFade(new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = StringCream }), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                Root.AddChild(_rescue); Root.AddChild(_rescueLine);
                SetLayers(_rescue, Layer); SetLayers(_rescueLine, Layer);
            }
            _rescue.Visible = true; _rescueLine!.Visible = true;
            float bob = Mathf.Sin((float)age * 4f) * 0.1f;
            _rescue.Position = new Vector3(0, 2.6f + bob, 0.1f);
            _rescue.Scale = Vector3.One * 1.8f;
            _rescueLine.Position = new Vector3(0, 1.4f + bob * 0.5f, 0.1f);
            _rescueLine.Scale = new Vector3(1, 1.3f, 1);
        }
        else if (_rescue is not null) { _rescue.Visible = false; _rescueLine!.Visible = false; }
    }

    /// <summary>The timed effects the sim reports as bits: mistletoe magnet (a sprig over the balloons and a faint green ring pulsing out),
    /// a spare balloon being blown up beside the driver, group-hug hearts and a thin soot cloud. All small and see-through so no kart is hidden.</summary>
    private void UpdateFxBits(int fx, bool alive, double age)
    {
        float t = (float)age;
        bool magnet = alive && (fx & 1) != 0;
        if (magnet)
        {
            _sprig ??= MakeSprig();
            _sprig.Visible = true;
            _sprig.Position = new Vector3(0, 3.85f + 0.06f * Mathf.Sin(t * 2.4f), 0.2f);
            _sprig.Rotation = new Vector3(0, t * 1.2f, 0.12f * Mathf.Sin(t * 1.7f));
            _pull ??= MakeRing("MagnetRing", new Color(0.55f, 0.95f, 0.5f));
            float ph = (t * 0.8f) % 1f;            // a ring every 1.25 s, growing from 1.5 m to 5 m and fading
            _pull.Visible = true;
            _pull.Position = new Vector3(0, 0.12f, 0);
            _pull.Scale = Vector3.One * (1.5f + 3.5f * ph);
            _pull.SetInstanceShaderParameter("fade", 1f - ph);
        }
        else { if (_sprig is not null) _sprig.Visible = false; if (_pull is not null) _pull.Visible = false; }

        bool inflating = alive && (fx & 2) != 0;
        if (inflating)
        {
            if (_spareAt < 0) _spareAt = age;
            if (_spare is null)
            {
                _spare = Add(new MeshInstance3D { Mesh = PopBalloonMeshes.Balloon, MaterialOverride = Mg.Mat("pop_balloon"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Spare" });
                _spare.SetInstanceShaderParameter("tint", BalloonColor.SrgbToLinear());
            }
            float k = Mathf.Clamp((float)(age - _spareAt) / 3f, 0f, 1f);     // the sim blows it up over 3 s
            _spare.Visible = true;
            _spare.Position = new Vector3(0.5f, 1.3f + 0.5f * k, 0.2f);
            _spare.Scale = Vector3.One * BalloonScale * (0.25f + 0.8f * k) * (1f + 0.05f * Mathf.Sin(t * 9f));
        }
        else { _spareAt = -1; if (_spare is not null) _spare.Visible = false; }

        bool love = alive && (fx & 4) != 0;
        if (love)
        {
            _hearts ??= MakeHearts();
            _hearts.Visible = true;
            _hearts.Position = new Vector3(0, 2.0f + 0.08f * Mathf.Sin(t * 4f), 0);
            _hearts.Rotation = new Vector3(0, t * 2.4f, 0);
            _hearts.Scale = Vector3.One * (1f + 0.08f * Mathf.Sin(t * 8f));
        }
        else if (_hearts is not null) _hearts.Visible = false;

        bool soot = alive && (fx & 8) != 0;
        if (soot)
        {
            _soot ??= MakeSoot();
            _soot.Visible = true;
            _soot.Position = new Vector3(0, 1.5f, 0);
            _soot.Rotation = new Vector3(0, -t * 0.9f, 0);
            _soot.Scale = Vector3.One * (1f + 0.1f * Mathf.Sin(t * 2.2f));
        }
        else if (_soot is not null) _soot.Visible = false;
    }

    private MeshInstance3D MakeSprig()
    {
        // mistletoe: a bunch of pale green leaf pairs with white berries, tied with a red ribbon bow on top
        var m = new MgMesh();
        var leaf = new Color("6E9E3A"); var leaf2 = new Color("8DB84E"); var berry = new Color("F4F1E4"); var ribbon = new Color("C8202E");
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6;
            var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            m.Sphere(0.11f, d * 0.2f + new Vector3(0, -0.12f, 0), i % 2 == 0 ? leaf : leaf2, new Vector3(0.55f, 0.35f, 1.6f), 10);
            m.Sphere(0.05f, d * 0.08f + new Vector3(0, -0.2f, 0), berry, null, 8);
        }
        m.Cyl(0.02f, 0.02f, 0.25f, new Vector3(0, 0.02f, 0), new Color("5A7A2A"), 6);
        m.Box(new Vector3(0.24f, 0.08f, 0.06f), new Vector3(0, 0.16f, 0), ribbon);
        m.Sphere(0.045f, new Vector3(0, 0.16f, 0), ribbon, null, 8);
        var mat = (StandardMaterial3D)Shared("sprig", () => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.5f, EmissionEnabled = true, Emission = new Color("2A3A12"), EmissionEnergyMultiplier = 0.6f });
        var mi = Add(new MeshInstance3D { Name = "Mistletoe", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        mi.Scale = Vector3.One * 1.6f;
        return mi;
    }

    private MeshInstance3D MakeRing(string name, Color c)
    {
        var mat = (ShaderMaterial)Shared("pullRing", () =>
        {
            var sh = new Shader { Code = """
                shader_type spatial;
                render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
                uniform vec4 col : source_color = vec4(0.55, 0.95, 0.5, 1.0);
                instance uniform float fade = 1.0;
                void fragment() { ALBEDO = col.rgb; ALPHA = 0.32 * fade * col.a; }
                """ };
            var sm = new ShaderMaterial { Shader = sh };
            sm.SetShaderParameter("col", c);
            return sm;
        });
        return Add(new MeshInstance3D { Name = name, Mesh = new TorusMesh { InnerRadius = 0.94f, OuterRadius = 1f, Rings = 40, RingSegments = 4 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private MeshInstance3D MakeHearts()
    {
        var m = new MgMesh();
        var pink = new Color("FF4F7B");
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.Tau / 3;
            var c = new Vector3(Mathf.Sin(a) * 0.75f, 0.1f * i, Mathf.Cos(a) * 0.75f);
            var side = new Vector3(Mathf.Cos(a), 0, -Mathf.Sin(a)) * 0.075f;
            m.Sphere(0.09f, c + side + new Vector3(0, 0.05f, 0), pink, null, 10);
            m.Sphere(0.09f, c - side + new Vector3(0, 0.05f, 0), pink, null, 10);
            m.Cyl(0.15f, 0.0f, 0.2f, c - new Vector3(0, 0.07f, 0), pink, 10);
        }
        var mat = (StandardMaterial3D)Shared("hearts", () => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.35f, EmissionEnabled = true, Emission = new Color("FF6F91"), EmissionEnergyMultiplier = 0.5f });
        return Add(new MeshInstance3D { Name = "Hearts", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private MeshInstance3D MakeSoot()
    {
        // a few loose grey puffs around the driver: thin (a third opaque), so the kart and its balloons still show through
        var m = new MgMesh();
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6 + (i % 2) * 0.3f;
            m.Sphere(0.32f + 0.08f * (i % 3), new Vector3(Mathf.Sin(a) * 0.9f, 0.25f * (i % 3) - 0.1f, Mathf.Cos(a) * 0.9f), new Color(0.24f, 0.22f, 0.22f), null, 10);
        }
        var mat = (StandardMaterial3D)Shared("soot", () => new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1, 1, 1, 0.3f), DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        });
        return Add(new MeshInstance3D { Name = "Soot", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private MeshInstance3D Add(MeshInstance3D m) { Root.AddChild(m); SetLayers(m, Layer); return m; }

    private MeshInstance3D MakeAura(string name, float r, Color c, float strength)
    {
        var mat = new ShaderMaterial { Shader = Mg.Shader("pop_aura") };
        mat.SetShaderParameter("col", c); mat.SetShaderParameter("strength", strength);
        return Add(new MeshInstance3D { Name = name, Mesh = new SphereMesh { Radius = r, Height = r * 2, RadialSegments = 24, Rings = 12 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private MeshInstance3D MakeStar()
    {
        var m = new MgMesh();
        m.Star(0.5f, 0.22f, 0.12f, Vector3.Zero, new Color("EAF2FA"), 5);      // upright (it spins about Y): lying flat it was a sliver from the chase cameras
        var mat = (StandardMaterial3D)Shared("mirrorStar", () => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Metallic = 1f, Roughness = 0.08f, EmissionEnabled = true, Emission = new Color("9FD6FF"), EmissionEnergyMultiplier = 0.9f });
        var mi = Add(new MeshInstance3D { Name = "MirrorStar", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return mi;
    }

    private MeshInstance3D MakeHolly()
    {
        var m = new MgMesh();
        m.Torus(0.1f, 1.35f, Vector3.Zero, new Color("1E7A3C"), null, 28, 10);
        for (int i = 0; i < 9; i++)
        {
            float a = i * Mathf.Tau / 9;
            m.Sphere(0.09f, new Vector3(Mathf.Sin(a) * 1.25f, 0.08f, Mathf.Cos(a) * 1.25f), new Color("D01F2F"), null, 8);
            m.Sphere(0.09f, new Vector3(Mathf.Sin(a + 0.35f) * 1.25f, 0.08f, Mathf.Cos(a + 0.35f) * 1.25f), new Color("D01F2F"), null, 8);
        }
        var mat = (StandardMaterial3D)Shared("holly", () => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.45f });
        return Add(new MeshInstance3D { Name = "Holly", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private MeshInstance3D MakeSnowball()
    {
        // the same packed-snow ball as the thrown ones (relief, no blown-out white, dissolves near the camera)
        return Add(new MeshInstance3D { Name = "Orbit", Mesh = PopProjectileLayer.SnowballMesh(0.3f), MaterialOverride = PopProjectileLayer.SnowballMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private MeshInstance3D MakeFlame()
    {
        var mat = (Material)Shared("flame", () => new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1f, 0.6f, 0.15f, 0.85f), DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        });
        var mi = new MeshInstance3D { Name = "Flame", Mesh = new CylinderMesh { TopRadius = 0.0f, BottomRadius = 0.26f, Height = 1.0f, RadialSegments = 10, Rings = 1 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        Root.AddChild(mi); SetLayers(mi, Layer);
        mi.RotationDegrees = new Vector3(90, 0, 0);       // the tip points backward (+Z of the kart)
        return mi;
    }

    private void UpdateShadow(in PopKartPose p)
    {
        bool grounded = p.State is 0 or 1 or 5 or 7 or 8 or 9;
        if (float.IsNaN(GroundY))
        {
            if (grounded || !_init) _lastGround = p.Pos.Y; else _lastGround = Math.Min(_lastGround, p.Pos.Y);
        }
        else _lastGround = GroundY;
        float gy = _lastGround;
        float air = Mathf.Clamp(p.Pos.Y - gy, 0, 8);
        bool gone = p.State is 3 || p.State == 6;
        _shadow.Visible = !gone;
        float size = (p.State is 7 or 8 or 9 ? 1.5f : 3.3f) * (1f - air * 0.06f);
        float a = Mathf.Clamp(1f - air * 0.1f, 0.25f, 1f);
        _shadow.Transform = new Transform3D(new Basis(Vector3.Up, -p.Yaw).Scaled(new Vector3(size * 0.62f, 1, size)), new Vector3(p.Pos.X, gy + 0.05f, p.Pos.Z));
        _ = a;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (Tracks is not null && GodotObject.IsInstanceValid(Tracks)) Tracks.Lift(Id + (Layer == PopLayers.Replay ? 1000 : 0));
        if (_slot >= 0 && GodotObject.IsInstanceValid(_batch)) _batch.Release(_slot);
        if (GodotObject.IsInstanceValid(Root)) Root.QueueFree();
        if (GodotObject.IsInstanceValid(_shadow)) _shadow.QueueFree();
    }
}
