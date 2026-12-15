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
    /// <summary>Kart paint (KartPaints index 0..35): the body, balloons and gremlin colour. The seat stays the identity (name tag).</summary>
    public int KartPaint { get; }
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
    private MeshInstance3D? _mark;                                   // the target mark on the ground under a kart a talent caught (hug, soot, tow)
    private double _spareAt = -1, _sootSmokeAt;
    private float _punchT, _punchPow, _shieldIn, _mirrorIn, _hollyIn, _heartsIn, _camDist;
    private int _prevFx;
    private bool _prevShield, _prevMirror, _prevHolly;
    private readonly MeshInstance3D?[] _orbit = new MeshInstance3D?[3];
    private bool _disposed;
    private Node3D? _avatarNode => _avatar;

    private static readonly Dictionary<string, Material> MatCache = new();

    public PopKartRig(int id, int seat, string name, string avatarId, int car, uint layer, Node3D parent, bool withAvatar = true, int paint = -1)
    {
        Id = id; Seat = seat; PlayerName = name; Layer = layer; _parent = parent;
        if (paint < 0) paint = seat;      // the kart paint (KartPaints, picked before practice): body, balloons and gremlin; the name tag keeps the seat
        KartPaint = paint;
        BalloonColor = Mg.SlotColor(paint);
        var wm = KartWheelModels.Get(car);
        _model = wm; _car = car;
        Root = new Node3D { Name = "PopKart" + id + (layer == PopLayers.Replay ? "_r" : "") };
        var paintMat = Mg.Mat("pop_kart");
        void InitParams(MeshInstance3D mi)
        {
            mi.SetInstanceShaderParameter("color", Mg.SlotColor(paint));
            mi.SetInstanceShaderParameter("color2", Mg.SlotColor2(paint));
            mi.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(paint));
        }
        _body = new MeshInstance3D { Name = "Body", Mesh = _model.Far, MaterialOverride = _model.NeedsOverride ? paintMat : null, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        InitParams(_body);
        Root.AddChild(_body);
        var hullMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("3A2348") };
        if (_model.Outline is not null)
        {
            _hullMi = new MeshInstance3D { Name = "Hull", Mesh = _model.Outline, MaterialOverride = hullMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _body.AddChild(_hullMi);
        }
        _wheels = new PopWheelRig(Root, wm, paintMat, hullMat, car, InitParams);
        _grem = new PopGremlinVisual(Mg.SlotColor(paint), Mg.SlotColor2(paint), Mg.SlotTone(paint), layer) { Visible = false };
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

    /// <summary>An item lands on the kart: a white flash, the body squashes flat and springs back over about 0.4 s, the kart rocks on its springs
    /// and the balloons whip (stronger with <paramref name="power"/>, 0.3 to 1.6).</summary>
    public void Punch(float power = 1f)
    {
        _punchPow = Math.Clamp(power, 0.3f, 1.6f);
        _punchT = 1f;
        _flashT = Math.Max(_flashT, 0.3f);
        _squash = 1f;
        _bounce.Kick(-0.5f * _punchPow, (Id % 2 == 0 ? 1f : -1f) * 0.45f * _punchPow, (Id % 3 == 0 ? 1f : -1f) * 0.6f * _punchPow);
        Wobble(2.2f * _punchPow);
        _avatar?.SetExpression(Expression.Surprised, 0.8f);
    }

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
        _camDist = camDist;
        if (!grem)
        {
            Paint("flash", flash);
            Paint("ghost", ghost);
            bool sooted = (p.Fx & 8) != 0 && p.State is 0 or 1 or 2;
            Paint("dull", p.State == 5 ? 1f : sooted ? 0.55f : 0f);          // soot greys the paint while it lasts
            Color glow = p.Ram ? new Color(1f, 0.5f, 0.1f) * (0.45f + 0.25f * Mathf.Sin((float)age * 18f)) : p.Boost ? new Color(1f, 0.7f, 0.2f) * 0.3f : Colors.Black;
            Paint("glow", glow);
            float stretch = p.Boost ? 1.07f : 1f;
            // an item hit (Punch): squashed flat at once, then a damped spring back through a stretch
            float sq = 0f;
            if (_punchT > 0f) { _punchT = Math.Max(0f, _punchT - fdt / 0.42f); sq = _punchPow * 0.2f * _punchT * Mathf.Cos((1f - _punchT) * 16f); }
            _body.Scale = new Vector3(1f / Mathf.Sqrt(stretch) * (1f + sq * 0.55f), 1f - sq, stretch * (1f + sq * 0.55f));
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
        // the guards pop in with an overshoot and a burst the moment they go up (also in the replays: the rig sees the flag rise)
        float Pop(ref float t) { t = Math.Min(1f, t + dt * 4.5f); return t < 1f ? Mg.EaseOutBack(t) : 1f; }
        var pos0 = Root.GlobalPosition;
        // shield bubble
        if (p.Shield && alive)
        {
            _shield ??= MakeShield() ?? MakeAura("Shield", 1.75f, new Color(0.45f, 0.85f, 1f), 0.9f);
            if (!_prevShield) { _shieldIn = 0f; Burst(pos0 + Vector3.Up * (h + 0.1f), new Color("9FE0FF"), new Color("E6F8FF"), 4.8f); }
            _shield.Visible = true; _shield.Position = new Vector3(0, h + 0.1f, 0);
            _shield.Scale = Vector3.One * Pop(ref _shieldIn) * (1f + 0.025f * Mathf.Sin((float)age * 5f));
        }
        else if (_shield is not null) _shield.Visible = false;
        _prevShield = p.Shield && alive;
        if (p.Mirror && alive)
        {
            _mirror ??= MakeStar();
            var starAt = new Vector3(0, 3.75f + 0.1f * Mathf.Sin((float)age * 3f), 0.2f);   // above the balloons, which hid it at 2.55 m
            if (!_prevMirror) { _mirrorIn = 0f; Burst(Root.ToGlobal(starAt), new Color("D8E8FF"), Colors.White, 3.6f); }
            _mirror.Visible = true;
            _mirror.Position = starAt;
            _mirror.Rotation = new Vector3(0, (float)age * 2.2f + (1f - Math.Min(1f, _mirrorIn)) * 9f, 0);     // it spins in fast
            _mirror.Scale = Vector3.One * 1.3f * Pop(ref _mirrorIn);
        }
        else if (_mirror is not null) _mirror.Visible = false;
        _prevMirror = p.Mirror && alive;
        if (p.Holly && alive)
        {
            _holly ??= MakeHolly();
            if (!_prevHolly) { _hollyIn = 0f; Burst(pos0 + Vector3.Up * 0.5f, new Color("2FA85A"), new Color("E8344A"), 5.4f, ground: true); }
            _holly.Visible = true; _holly.Position = new Vector3(0, 0.4f, 0);
            _holly.Rotation = new Vector3(0, (float)age * 1.6f, 0);
            _holly.Scale = Vector3.One * Pop(ref _hollyIn);
        }
        else if (_holly is not null) _holly.Visible = false;
        _prevHolly = p.Holly && alive;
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
        UpdateFxBits(p.Fx, alive, age, dt);
        UpdateKey(p, grem, age);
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
    private void UpdateFxBits(int fx, bool alive, double age, float dt)
    {
        float t = (float)age;
        int rose = alive ? fx & ~_prevFx : 0;
        _prevFx = alive ? fx : 0;
        var pos = Root.GlobalPosition;
        // the moment a talent or the magnet catches the kart: a burst in its colour (hearts pink, soot black, the tow hook gold)
        if ((rose & 1) != 0) Burst(pos + Vector3.Up * 0.5f, new Color("8DDB6A"), new Color("F4F1E4"), 6f, ground: true);
        if ((rose & 4) != 0) { _heartsIn = 0f; Burst(pos + Vector3.Up * 1.8f, new Color("FF4F7B"), new Color("FFC2D4"), 4.5f, ground: true); }
        if ((rose & 8) != 0) SootBurst(pos);
        if ((rose & KartTowed) != 0) Burst(pos + Vector3.Up * 1.0f, Mg.Gold, Colors.White, 4f);
        // soot: dark smoke keeps curling off the kart while it lasts (the Blender smoke flipbook; rate-capped per view)
        if (alive && (fx & 8) != 0 && Fx is not null && _camDist < 90f && age - _sootSmokeAt > 0.22)
        {
            _sootSmokeAt = age;
            KartFireSmoke.Of(Fx.Particles).Damage(pos + Vector3.Up * 1.1f + Root.GlobalBasis.X * Fx.Particles.Rand(-0.6f, 0.6f), Vector3.Up * 0.4f);
            if (_soot is not null && _soot.Mesh is null)
            {
                // Pop's soot has no shell: three staggered puffs curl up round the top of the kart instead (astra's direction), the kart stays in view
                float a = (float)age * 2.3f;
                for (int i = 1; i < 3; i++)
                {
                    var d = new Vector3(Mathf.Sin(a + i * 2.1f), 0, Mathf.Cos(a + i * 2.1f));
                    KartFireSmoke.Of(Fx.Particles).Damage(pos + Vector3.Up * (1.4f + 0.3f * i) + d * 1.1f, Vector3.Up * 0.6f + d * 0.3f);
                }
            }
        }
        UpdateMark(fx, alive, t);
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
            // astra's brass hand pump on the deck beside it, its piston working
            if (_pump is null && GlbProp.Exists("pop_balloon_pump"))
            {
                _pump = new Node3D { Name = "Pump", Position = new Vector3(0.62f, 0.55f, 0.35f), Scale = Vector3.One * 1.4f };
                Root.AddChild(_pump);
                PopItemArt.Part(_pump, "pop_balloon_pump", "Barrel", Layer);
                _piston = PopItemArt.Part(_pump, "pop_balloon_pump", "Piston", Layer);
                _pistonRest = _piston?.Position ?? Vector3.Zero;
            }
            if (_pump is not null)
            {
                _pump.Visible = true;
                if (_piston is not null) _piston.Position = _pistonRest + Vector3.Up * 0.07f * (1f + Mathf.Sin(t * 9f));
            }
            _spare.Scale = Vector3.One * BalloonScale * (0.25f + 0.8f * k) * (1f + 0.05f * Mathf.Sin(t * 9f));
        }
        else { _spareAt = -1; if (_spare is not null) _spare.Visible = false; if (_pump is not null) _pump.Visible = false; }

        bool love = alive && (fx & 4) != 0;
        if (love)
        {
            _hearts ??= MakeHearts();
            _hearts.Visible = true;
            _hearts.Position = new Vector3(0, 2.0f + 0.08f * Mathf.Sin(t * 4f), 0);
            _hearts.Rotation = new Vector3(0, t * 2.4f, 0);
            _heartsIn = Math.Min(1f, _heartsIn + dt * 4f);
            _hearts.Scale = Vector3.One * 1.25f * (_heartsIn < 1f ? Mg.EaseOutBack(_heartsIn) : 1f + 0.08f * Mathf.Sin(t * 8f));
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

    private Node3D? _pump, _piston, _key;
    private Vector3 _pistonRest;
    private double _keyUntil = -1, _keyAt = -1;

    /// <summary>The Wind-Up Key was used by this kart: its big brass key shows over the kart for a moment (also in replays of the moment).</summary>
    public void ShowWindKey(double now, double seconds = 1.8) { _keyAt = now; _keyUntil = now + seconds; }

    /// <summary>astra's brass wind-up key (pop_windup_key), turning: over a gremlin that is wound down (state 9), and over the kart that used the
    /// Wind-Up Key (<see cref="ShowWindKey"/>), spinning in fast.</summary>
    private void UpdateKey(in PopKartPose p, bool grem, double age)
    {
        bool wound = p.State == 9, used = age < _keyUntil && p.State is 0 or 1 or 2;
        if (!wound && !used) { if (_key is not null) _key.Visible = false; return; }
        if (_key is null)
        {
            if (GlbProp.Load("pop_windup_key") is not { } g) return;
            _key = new Node3D { Name = "WindKey" };
            Root.AddChild(_key);
            var mi = new MeshInstance3D { Mesh = g.Mesh, Basis = PopItemArt.Turn, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _key.AddChild(mi);
            SetLayers(mi, Layer);
        }
        float t = (float)age;
        _key.Visible = true;
        // a wound-down gremlin carries a smaller key in its back, turning slowly as it runs down; the user's key floats over the balloons
        _key.Position = wound ? new Vector3(0, 1.05f, 0.35f) : new Vector3(0, 4.3f + 0.08f * Mathf.Sin(t * 3f), 0.2f);
        _key.Scale = Vector3.One * (wound ? 0.75f : 1.1f * Math.Max(0.01f, Mg.EaseOutBack(Mathf.Clamp((float)(age - _keyAt) / 0.3f, 0f, 1f))));
        _key.Rotation = wound ? new Vector3(Mathf.Pi / 2, 0, t * 1.2f) : new Vector3(0, t * 6f, 0);
    }

    private MeshInstance3D MakeSprig()
    {
        if (ArtPiece("pop_mistletoe", "Mistletoe", 1.15f) is { } art) return art;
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
        // astra's rendered pull ring (holly sprigs on a green ring), sized so its ring sits at radius 1 like the torus
        if (PopFxArt.Decal("pop_pull_ring") is { } dm)
            return Add(new MeshInstance3D { Name = name, Mesh = new PlaneMesh { Size = Vector2.One * (2f / PopFxArt.DecalRing) }, MaterialOverride = dm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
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

    /// <summary>Status bit of a kart held on a rival's Tow Hook (KartTalents.FxTowed).</summary>
    private const int KartTowed = 4096;

    /// <summary>A status going up on the kart (a guard, a talent landing): a white flash, a ring in its colour (and one along the ground), sparkles
    /// and a little confetti in its two colours. Only within 85 m of the camera.</summary>
    private void Burst(Vector3 at, Color c1, Color c2, float ring, bool ground = false)
    {
        if (Fx is null || _camDist > 85f) return;
        var p = Fx.Particles;
        p.Emit(MgParticles.Shape.Sparkle, at, Vector3.Zero, Colors.White, 0.2f, 0.6f, 2.8f);
        p.Emit(MgParticles.Shape.Ring, at, Vector3.Zero, c1, 0.42f, 0.6f, ring, alpha: 0.9f);
        if (ground) p.Emit(MgParticles.Shape.GroundRing, new Vector3(at.X, Root.GlobalPosition.Y + 0.12f, at.Z), Vector3.Zero, c1, 0.6f, 1f, ring * 1.35f, alpha: 0.85f);
        for (int i = 0; i < 14; i++)
        {
            var d = p.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.8f + 0.2f;
            p.Emit(MgParticles.Shape.Sparkle, at, d.Normalized() * p.Rand(2.5f, 5.5f), i % 2 == 0 ? c1 : c2, p.Rand(0.45f, 0.8f), 0.34f, 0.05f, 3f, 1.2f, 4f);
        }
        for (int i = 0; i < 10; i++)
        {
            var d = p.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.7f + 0.3f;
            p.Emit(MgParticles.Shape.Confetti, at, d.Normalized() * p.Rand(2.5f, 5f), i % 2 == 0 ? c1 : c2, p.Rand(0.9f, 1.4f), 0.2f, 0.14f, 5f, 1.8f, p.Rand(-12, 12));
        }
    }

    /// <summary>Soot Cloud catches the kart: a gust of black smoke (the Blender smoke flipbook) and soot flecks thrown off it.</summary>
    private void SootBurst(Vector3 pos)
    {
        if (Fx is null || _camDist > 85f) return;
        var p = Fx.Particles;
        var smoke = KartFireSmoke.Of(p);
        for (int i = 0; i < 5; i++) { var d = p.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.5f + 0.3f; smoke.Damage(pos + Vector3.Up * 1.0f + d * 0.7f, d * 1.8f); }
        for (int i = 0; i < 16; i++)
        {
            var d = p.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.7f + 0.3f;
            p.Emit(MgParticles.Shape.Dot, pos + Vector3.Up * 1.2f, d.Normalized() * p.Rand(2f, 5f), new Color(0.13f, 0.12f, 0.12f), p.Rand(0.6f, 1f), 0.22f, 0.12f, 6f, 0.8f);
        }
        p.Emit(MgParticles.Shape.GroundRing, pos + Vector3.Up * 0.12f, Vector3.Zero, new Color(0.2f, 0.18f, 0.2f), 0.6f, 1f, 6f, alpha: 0.75f);
    }

    /// <summary>The target mark of a talent that caught the kart: a dashed ring turning on the ground under it, gold on a tow line, pink in a
    /// hug, soot grey (a white edge keeps it readable on dark asphalt and on white snow). The view sees whom a talent caught at a glance.</summary>
    private void UpdateMark(int fx, bool alive, float t)
    {
        Color? c = !alive ? null : (fx & KartTowed) != 0 ? Mg.Gold : (fx & 4) != 0 ? new Color("FF4F7B") : (fx & 8) != 0 ? new Color("3A3440") : null;
        _mark ??= MakeMark();   // made up front (hidden) so its pipeline compiles with the kart, not on the first talent of the match
        if (c is not { } col) { _mark.Visible = false; return; }
        _mark.Visible = true;
        _mark.Position = new Vector3(0, 0.1f, 0);
        _mark.Scale = new Vector3(4.6f, 1f, 4.6f) * (1f + 0.05f * Mathf.Sin(t * 7f));
        string decal = (fx & KartTowed) != 0 ? "pop_mark_tow" : (fx & 4) != 0 ? "pop_mark_hug" : "pop_mark_soot";
        if (PopFxArt.Decal(decal) is { } dm)
        {
            // astra's rendered marks (gold hooks, pink hearts, soot smudges on a ring), turning slowly; the quad is wider so the ring keeps its 2.3 m
            if (_mark.MaterialOverride != dm) _mark.MaterialOverride = dm;
            _mark.Scale = new Vector3(4.6f, 1f, 4.6f) / PopFxArt.DecalRing * (1f + 0.04f * Mathf.Sin(t * 5f));
            _mark.SetInstanceShaderParameter("spin", t * 0.6f);
            _mark.SetInstanceShaderParameter("fade", 1f);
        }
        else _mark.SetInstanceShaderParameter("tint", col.SrgbToLinear());
    }

    private MeshInstance3D MakeMark()
    {
        var mat = (ShaderMaterial)Shared("statusMark", () => new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                shader_type spatial;
                render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
                instance uniform vec4 tint = vec4(1.0);
                void fragment() {
                    vec2 q = UV * 2.0 - 1.0;
                    float r = length(q);
                    float dash = step(0.35, fract(atan(q.y, q.x) / 6.2831853 * 10.0 - TIME * 0.5));
                    float ring = smoothstep(0.72, 0.79, r) * (1.0 - smoothstep(0.92, 0.96, r)) * (0.55 + 0.45 * dash);
                    float edge = smoothstep(0.955, 0.97, r) * (1.0 - smoothstep(0.985, 1.0, r));
                    float fill = 0.14 * (1.0 - smoothstep(0.2, 0.8, r));
                    ALBEDO = mix(tint.rgb, vec3(1.0), edge);
                    ALPHA = clamp(ring * 0.9 + edge * 0.7 + fill, 0.0, 1.0);
                }
                """,
            },
            RenderPriority = 1,
        });
        return Add(new MeshInstance3D { Name = "TargetMark", Mesh = new PlaneMesh { Size = Vector2.One }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>Group Hug hearts and the soot cloud: the shared talent pieces (KartTalentFx), on this rig's layer.</summary>
    private MeshInstance3D MakeHearts()
    {
        // three of astra's velvet hearts circling the kart, facing out (Pop's own; the shared KartTalentFx.Hearts stays Rally's)
        if (GlbProp.Load("pop_heart") is not { } g) return Add(KartTalentFx.Hearts());
        var holder = Add(new MeshInstance3D { Name = "Hearts", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.Tau / 3;
            var h = new MeshInstance3D { Mesh = g.Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(Mathf.Sin(a) * 0.8f, 0.1f * i, Mathf.Cos(a) * 0.8f) };
            h.Basis = new Basis(Vector3.Up, a) * PopItemArt.Turn.Scaled(Vector3.One * 1.1f);
            holder.AddChild(h);
            SetLayers(h, Layer);
        }
        return holder;
    }

    /// <summary>The soot over a sooted kart: Pop draws no shell (the kart stays in full view); the smoke flipbook puffs (UpdateFxBits) carry it.
    /// Without the Pop art the shared KartTalentFx cloud is used.</summary>
    private MeshInstance3D MakeSoot() => PopItemArt.Has("pop_heart") ? Add(new MeshInstance3D { Name = "Soot" }) : Add(KartTalentFx.Soot());

    /// <summary>One of astra's textured status models (PopItemArt) as a mesh node on this rig, turned to face -Z; null when it is missing.</summary>
    private MeshInstance3D? ArtPiece(string stem, string name, float scale)
    {
        if (GlbProp.Load(stem) is not { } g) return null;
        var mi = Add(new MeshInstance3D { Name = name, Mesh = g.Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        mi.SetMeta("art_basis", PopItemArt.Turn.Scaled(Vector3.One * scale));
        mi.Basis = PopItemArt.Turn.Scaled(Vector3.One * scale);
        return mi;
    }

    /// <summary>The Bauble Shield as astra's glass bauble: the etched glass shell (pop_bauble_shield) round the kart and the gold crown and hook on
    /// its top (pop_bauble_cap, origin at the shell's north pole). Null without the art.</summary>
    private MeshInstance3D? MakeShield()
    {
        if (PopFxArt.Shield() is not { } mat) return null;
        var mi = Add(new MeshInstance3D { Name = "Shield", Mesh = new SphereMesh { Radius = 1.75f, Height = 3.5f, RadialSegments = 32, Rings = 16 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (GlbProp.Load("pop_bauble_cap") is { } cap)
        {
            var c = new MeshInstance3D { Name = "Cap", Mesh = cap.Mesh, Position = new Vector3(0, 1.75f, 0), Basis = PopItemArt.Turn, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            mi.AddChild(c);
            SetLayers(c, Layer);
        }
        return mi;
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
        if (ArtPiece("pop_mirror_star", "MirrorStar", 1f) is { } art)
        {
            // astra's star is a near-perfect mirror: with little sky to reflect it rendered black (close-up check). Eased to polished silver
            // with a cool glint of its own silvered maps, as the old star's emission
            PopItemArt.Unmirror(art, 0.55f, 0.18f, new Color("BFD8FF"), 0.55f);
            return art;
        }
        var m = new MgMesh();
        m.Star(0.5f, 0.22f, 0.12f, Vector3.Zero, new Color("EAF2FA"), 5);      // upright (it spins about Y): lying flat it was a sliver from the chase cameras
        var mat = (StandardMaterial3D)Shared("mirrorStar", () => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Metallic = 1f, Roughness = 0.08f, EmissionEnabled = true, Emission = new Color("9FD6FF"), EmissionEnergyMultiplier = 0.9f });
        var mi = Add(new MeshInstance3D { Name = "MirrorStar", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return mi;
    }

    private MeshInstance3D MakeHolly()
    {
        if (ArtPiece("pop_holly_wreath", "Holly", 1f) is { } art) return art;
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
        // the same packed-snow ball as the thrown ones (astra's textured pop_snowball, 0.3 m), else the procedural one (relief, dissolves near the camera)
        if (GlbProp.Load("pop_snowball") is { } g)
            return Add(new MeshInstance3D { Name = "Orbit", Mesh = g.Mesh, Scale = Vector3.One * (0.3f / Math.Max(0.1f, g.Bounds.Size.Y * 0.5f)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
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
