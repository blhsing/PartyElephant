using System;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>Ground surface kinds the view reports per kart (<see cref="PopKartRig.Surface"/>).</summary>
public static class PopSurface
{
    public const int Snow = 0, Ice = 1, Slush = 2, Deep = 3;
}

/// <summary>
/// The four wheels of ONE kart rig and what they throw up: turning, rolling wheels (roll by speed / radius, front wheels steer by yaw rate, spin up on boost
/// and in drifts, coast in the air, stop when falling), powder rooster tails behind the rear wheels scaled by speed and slip, side spray in drifts, snow
/// thrown by the front wheels when ramming or driving the snowplow, landing bursts, ice glitter and dark slush by surface (on the asphalt only a light road
/// spray, tyre smoke in a drift and dark skid marks), and tyre tracks for the
/// <see cref="PopTrackLayer"/>. Spray is LOD'd by camera distance and shares a per-frame particle budget through <see cref="PopFx.TrySpray"/>.
/// </summary>
internal sealed class PopWheelRig
{
    /// <summary>Within <see cref="WheelsNear"/> m (plus hysteresis) the textured near car with turning wheels is drawn, beyond it the flat _lod car (one draw).</summary>
    public const float WheelsNear = 70f, SprayFar = 105f, TracksNear = 42f;

    private readonly KartWheelModel _m;
    private readonly Node3D _root;
    private readonly Node3D[] _pivot = new Node3D[4];
    private readonly MeshInstance3D[] _tyre = new MeshInstance3D[4];
    private readonly MeshInstance3D?[] _hull = new MeshInstance3D?[4];
    private readonly Vector3[] _hub = new Vector3[4];
    private readonly float[] _radius = new float[4], _width = new float[4], _side = new float[4];
    private readonly float[] _spin = new float[4];
    private readonly bool _plow;
    private float _onGround;
    private float _spinVel, _steer, _prevYaw, _lastVy, _accTail, _accSide, _accPlow, _accGlitter;
    private int _prevState = -1;
    private float _prevSpd = -1f, _decelF;
    private bool _init;
    private static readonly Random Rnd = new(4242);

    /// <summary>Wheel meshes exist and are currently shown (near the camera).</summary>
    public bool Shown { get; private set; }
    public bool HasMeshes => _m.HasWheels;
    public Mesh BodyMesh => _m.HasWheels ? _m.Body : _m.Far;
    public Mesh? HullMesh => _m.Outline;
    public Mesh BakedBody => _m.Far;
    public Mesh? BakedHull => _m.Outline;

    public PopWheelRig(Node3D root, KartWheelModel model, Material paint, Material hullMat, int car, Action<MeshInstance3D> initParams)
    {
        _root = root; _m = model; _plow = car == 2;
        if (model.HasWheels)
        {
            for (int i = 0; i < 4; i++)
            {
                var w = model.Wheels[i];
                _hub[i] = w.Hub; _radius[i] = w.Radius; _width[i] = w.Width; _side[i] = w.Side;
                _pivot[i] = new Node3D { Name = "Wheel" + w.Name, Position = w.Hub, Visible = false };
                _tyre[i] = new MeshInstance3D { Name = "Tyre", Mesh = w.Tyre, MaterialOverride = model.NeedsOverride ? paint : null, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                initParams(_tyre[i]);
                _pivot[i].AddChild(_tyre[i]);
                if (w.Outline is not null)
                {
                    _hull[i] = new MeshInstance3D { Name = "Hull", Mesh = w.Outline, MaterialOverride = hullMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                    _tyre[i].AddChild(_hull[i]!);
                }
                root.AddChild(_pivot[i]);
            }
        }
        else
        {
            float hw = model.HalfWidth * 0.85f, hl = model.HalfLength * 0.55f;
            _hub[0] = new Vector3(-hw, 0.3f, -hl); _hub[1] = new Vector3(hw, 0.3f, -hl);   // front first, like the glb order FL FR RL RR
            _hub[2] = new Vector3(-hw, 0.3f, hl); _hub[3] = new Vector3(hw, 0.3f, hl);
            for (int i = 0; i < 4; i++) { _radius[i] = 0.3f; _width[i] = 0.25f; _side[i] = 0.125f; }
        }
    }

    public void ForEachTyre(Action<MeshInstance3D> f) { for (int i = 0; i < 4; i++) if (_tyre[i] is not null) f(_tyre[i]); }

    public void SetShown(bool shown)
    {
        if (Shown == shown || !_m.HasWheels) return;
        Shown = shown;
        for (int i = 0; i < 4; i++) _pivot[i].Visible = shown;
    }

    // ------------------------------------------------------------------ rolling and steering

    /// <param name="ground">The drawn ground under a point (x, z, the kart's height) or NaN; the tyres of a grounded kart are put on it
    /// (<see cref="KartFit.WheelLift"/>: the pose's pitch and roll rotate the whole car about its origin). Call after the root is posed.</param>
    public void Animate(in PopKartPose p, float dt, Func<float, float, float, float>? ground = null)
    {
        float yawRate = _init ? Mathf.AngleDifference(_prevYaw, p.Yaw) / Math.Max(dt, 1e-3f) : 0f;
        _prevYaw = p.Yaw; _init = true;
        if (!Shown) return;
        var fwd = new Vector3(Mathf.Sin(p.Yaw), 0, -Mathf.Cos(p.Yaw));
        float v = p.Vel.X * fwd.X + p.Vel.Z * fwd.Z;
        bool grounded = p.State is 0 or 1;
        float r = _m.Radius;
        float target;
        if (grounded)
        {
            target = v / r;
            if (p.Boost) target = target * 1.35f + Mathf.Sign(v == 0 ? 1 : v) * 5f;      // spin up: the tyres claw at the snow
            target = Mathf.Clamp(target, -26f, 26f);                                       // as Rally: 26 rad/s (0.43 rad a frame) keeps the textured rims from strobing
            _spinVel = Mathf.Lerp(_spinVel, target, 1f - Mathf.Exp(-(p.Boost ? 6f : 14f) * dt));
        }
        else if (p.State == 3) _spinVel *= Mathf.Exp(-7f * dt);                        // falling: they stop
        else if (p.State == 2) _spinVel *= Mathf.Exp(-0.25f * dt);                     // air: coasting
        else _spinVel *= Mathf.Exp(-3f * dt);

        float spd = Mathf.Abs(v);
        float want = grounded ? Mathf.Clamp(Mathf.Atan(1.5f * yawRate / Mathf.Max(spd, 2.5f)), -0.5f, 0.5f) : 0f;
        _steer = Mathf.Lerp(_steer, want, 1f - Mathf.Exp(-14f * dt));

        float stretch = p.Boost ? 1.07f : 1f;
        for (int i = 0; i < 4; i++)
        {
            bool front = _hub[i].Z < 0;
            float sv = _spinVel * (!front && p.State == 1 ? 1.25f : 1f);                // the rear wheels spin more in a drift
            float step = Mathf.Clamp(sv * dt * (_radius[i] > 0 ? r / _radius[i] : 1f), -0.3f, 0.3f);   // under a quarter spoke a frame: never reads as frozen at a low frame rate
            _spin[i] = Mathf.Wrap(_spin[i] + step, -Mathf.Pi * 2, Mathf.Pi * 2);
            _tyre[i].Rotation = new Vector3(-_spin[i], 0, 0);
            _pivot[i].Position = new Vector3(_hub[i].X, _hub[i].Y, _hub[i].Z * stretch);
            _pivot[i].Rotation = front ? new Vector3(0, -_steer, 0) : Vector3.Zero;
        }
        _onGround = Mathf.MoveToward(_onGround, grounded && ground is not null ? 1f : 0f, dt * 8f);
        if (_onGround <= 0 || ground is null) return;
        var rt = _root.Transform;
        var inv = rt.Basis.Inverse();
        // the ground under each hub, and its normal fitted through the four
        Span<System.Numerics.Vector3> contact = stackalloc System.Numerics.Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            var h = rt * _pivot[i].Position;
            contact[i] = new(h.X, ground(h.X, h.Z, rt.Origin.Y), h.Z);
        }
        var n = KartFit.GroundNormal(contact);
        for (int i = 0; i < 4; i++)
        {
            var hub = rt * _pivot[i].Position;
            var axle = rt.Basis * (_pivot[i].Basis * Vector3.Right);
            float g = contact[i].Y;
            if (float.IsNaN(g)) continue;
            float lift = _onGround * KartFit.WheelLift(new(hub.X, hub.Y, hub.Z), new(axle.X, axle.Y, axle.Z), _radius[i], g, n, _side[i]);
            _pivot[i].Position += inv * new Vector3(0, lift, 0);
        }
    }

    // ------------------------------------------------------------------ spray and tracks

    private static float R(float a, float b) => a + (b - a) * Rnd.NextSingle();

    private static Color SprayColour(int surface, Color light, float shade, bool road = false) => road ? new Color(0.66f, 0.68f, 0.71f) * light * shade : surface switch
    {
        PopSurface.Slush => new Color(0.50f, 0.47f, 0.43f) * light * shade,
        PopSurface.Ice => new Color(0.86f, 0.94f, 1f) * light * shade,
        _ => new Color(0.97f, 0.985f, 1f) * light * shade,
    };

    /// <summary>Spray and tracks for this frame. <paramref name="surface"/>: <see cref="PopSurface"/>.</summary>
    public void Emit(in PopKartPose p, int rigId, PopFx? fx, PopTrackLayer? tracks, int surface, float camDist, float dt, double age, float stretch, bool hard = false, bool moving = false)
    {
        bool grounded = p.State is 0 or 1;
        if (p.State == 2) _lastVy = p.Vel.Y;
        bool landed = _prevState == 2 && grounded;
        _prevState = p.State;
        var fwd = new Vector3(Mathf.Sin(p.Yaw), 0, -Mathf.Cos(p.Yaw));
        var right = new Vector3(Mathf.Cos(p.Yaw), 0, Mathf.Sin(p.Yaw));
        var vel = new Vector3(p.Vel.X, 0, p.Vel.Z);
        float spd = vel.Length();
        float lat = vel.Dot(right);
        float slip = spd > 2f ? Mathf.Clamp(Mathf.Abs(lat) / spd * 2.2f, 0f, 1f) : 0f;
        if (p.State == 1) slip = Math.Max(slip, 0.55f);
        bool asph = hard && surface == PopSurface.Snow;                         // plowed asphalt, wood decks, platforms: a road, not snow
        var up = _root.GlobalBasis.Y;

        // ---- tracks and skid marks
        // braking: deceleration of the (interpolated) speed, low-passed; a lock-up is anything above ~8 m/s^2
        float decel = dt > 1e-4f && _prevSpd >= 0f ? (_prevSpd - spd) / dt : 0f;
        _prevSpd = spd;
        _decelF += (Mathf.Clamp(decel, -5f, 60f) - _decelF) * Math.Min(1f, dt * 14f);
        float brakeI = grounded && spd > 4f ? Mathf.Clamp((_decelF - 8f) / 14f, 0f, 1f) : 0f;
        float slipI = grounded && spd > 3f ? Mathf.Clamp((Mathf.Abs(lat) / spd - 0.17f) / 0.45f, 0f, 1f) : 0f;
        if (p.State == 1 && grounded) slipI = Math.Max(slipI, 0.65f);
        float skid = Math.Max(slipI, brakeI);
        bool markable = hard || surface == PopSurface.Ice;
        if (tracks is not null && camDist < TracksNear)
        {
            for (int i = 0; i < 4; i++)
            {
                var c = _root.ToGlobal(new Vector3(_hub[i].X, 0f, _hub[i].Z * stretch));
                float w = Math.Max(_width[i], 0.18f);
                if (markable)
                {
                    // a slide loads the rear wheels and the outer front one; a lock-up marks all four
                    bool loaded = brakeI > 0.01f || i >= 2 || Mathf.Sign(_hub[i].X) == Mathf.Sign(lat == 0 ? 1 : lat);
                    float s = loaded ? skid * (hard ? 1f : 0.9f) : 0f;
                    int kind = hard ? PopTrackLayer.Rubber : PopTrackLayer.Scuff;
                    tracks.Feed(rigId * 4 + i, c, up, w * (hard ? 1.0f : 1.15f), kind, age, grounded && s >= 0.05f, Mathf.Clamp(s, 0f, 1f) * (hard ? 1f : 0.95f), moving ? 0.07f : 1f);
                    continue;
                }
                float strength = Mathf.Clamp(spd / 7f, 0.2f, 1f) * (slip > 0.35f ? 1.25f : 1f);
                tracks.Feed(rigId * 4 + i, c, up, w * (slip > 0.35f ? 1.35f : 1.05f), surface, age, grounded && spd > 1.5f, strength);
            }
        }

        if (fx is null || camDist > SprayFar) return;
        float q = camDist < 32f ? 1f : camDist < 62f ? 0.6f : 0.3f;
        float surfK = surface switch { PopSurface.Ice => 0.3f, PopSurface.Slush => 0.75f, PopSurface.Deep => 1.8f, _ => hard ? 0.2f : 1f };
        float sizeK = surface == PopSurface.Deep ? 1.45f : 1f;
        var light = fx.SnowLight;
        var pr = fx.Particles;

        if (landed)
        {
            float impact = Mathf.Clamp(-_lastVy, 0f, 22f);
            if (impact > 2.5f)
            {
                for (int i = 0; i < 4; i++)
                {
                    var c = _root.ToGlobal(new Vector3(_hub[i].X, 0.05f, _hub[i].Z * stretch));
                    int n = fx.TrySpray((int)((3 + impact * 0.5f) * q * (asph ? 0.4f : 1f)));
                    for (int k = 0; k < n; k++)
                    {
                        float a = R(0, Mathf.Tau);
                        var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        float sp = R(1.8f, 3.2f + impact * 0.22f);
                        pr.Emit(MgParticles.Shape.Puff, c + d * 0.2f, d * sp + Vector3.Up * R(0.8f, 1.8f + impact * 0.1f), SprayColour(surface, light, R(0.88f, 1f), asph),
                            R(0.5f, 0.9f), 0.18f * sizeK, R(0.6f, 1.0f) * sizeK, 2.6f, 2.2f, 0, asph ? 0.3f : 0.7f);
                    }
                }
                if (impact > 7f && camDist < 70f) pr.Emit(MgParticles.Shape.GroundRing, _root.GlobalPosition + Vector3.Up * 0.06f, Vector3.Zero, SprayColour(surface, light, 1f, asph), 0.55f, 0.8f, 4.5f, alpha: 0.5f);
            }
        }

        if (!grounded || spd < 3.5f) { _accTail = _accSide = _accPlow = _accGlitter = 0; return; }

        float boost = p.Boost ? 1.6f : 1f;
        // rooster tails: the rear wheels
        _accTail += Math.Min(80f, (6f + 1.7f * spd) * (1f + 1.9f * slip)) * surfK * q * boost * dt;
        var back = -vel / spd;
        while (_accTail >= 1f)
        {
            _accTail -= 1f;
            if (fx.TrySpray(1) == 0) { _accTail = 0; break; }
            int w = Rnd.Next(2, 4);                                              // RL or RR
            var c = _root.ToGlobal(new Vector3(_hub[w].X, 0.08f, _hub[w].Z * stretch + 0.05f));
            var v = back * (spd * R(0.12f, 0.38f)) + Vector3.Up * R(1.6f, 3.0f + spd * 0.06f) + right * R(-1f, 1f) * (0.5f + slip * 2.5f);
            if (surface == PopSurface.Slush) EmitSlush(pr, c, v, light);
            else if (asph)                                                      // a light, low road spray: fine mist off the damp asphalt
                pr.Emit(MgParticles.Shape.Puff, c + back * 0.1f, v * 0.55f + Vector3.Down * 0.6f, SprayColour(surface, light, R(0.9f, 1f), true), R(0.3f, 0.55f),
                    R(0.1f, 0.16f), R(0.4f, 0.7f), 1.2f, 2.4f, 0, 0.22f);
            else if (Rnd.Next(3) == 0)
                pr.Emit(MgParticles.Shape.Drop, c, v * 1.9f + Vector3.Up * 1.5f, SprayColour(surface, light, 1f), R(0.35f, 0.6f), 0.1f, 0.05f, 9f, 0.4f, 0, 0.95f);
            else
                pr.Emit(MgParticles.Shape.Puff, c + back * 0.1f, v, SprayColour(surface, light, R(0.84f, 1f)), R(0.45f, 0.9f) * (surface == PopSurface.Deep ? 1.3f : 1f),
                    R(0.14f, 0.24f) * sizeK, R(0.55f, 1.05f) * sizeK, 3.2f, 1.8f, 0, surface == PopSurface.Ice ? 0.3f : 0.66f);
        }

        // drift: the wheels on the side the kart slides toward plough a fan of snow out and up
        if (slip > 0.3f)
        {
            float side = Mathf.Sign(lat == 0 ? 1 : lat);
            _accSide += (10f + spd * 1.1f) * slip * (asph ? 0.55f : surfK) * q * dt;
            while (_accSide >= 1f)
            {
                _accSide -= 1f;
                if (fx.TrySpray(1) == 0) { _accSide = 0; break; }
                int w = Rnd.Next(0, 4);
                if (Mathf.Sign(_hub[w].X) != side) w ^= 1;                                // the wheel of the same axle on the sliding side
                var c = _root.ToGlobal(new Vector3(_hub[w].X + side * 0.1f, 0.1f, _hub[w].Z * stretch));
                var v = right * side * R(1.5f, 3.2f + spd * 0.08f) + back * (spd * R(0.05f, 0.2f)) + Vector3.Up * R(1.2f, 2.6f);
                if (surface == PopSurface.Slush) EmitSlush(pr, c, v, light);
                else if (asph)                                                  // tyre smoke: pale grey, slow, it hangs and spreads
                    pr.Emit(MgParticles.Shape.Puff, c, v * 0.3f + Vector3.Up * 0.4f, new Color(0.80f, 0.80f, 0.82f) * light * R(0.9f, 1f), R(0.7f, 1.2f),
                        R(0.2f, 0.3f), R(1.0f, 1.6f), -0.2f, 2.8f, 0, 0.3f);
                else pr.Emit(MgParticles.Shape.Puff, c, v, SprayColour(surface, light, R(0.86f, 1f)), R(0.35f, 0.7f), 0.1f * sizeK, R(0.4f, 0.75f) * sizeK, 3.4f, 1.9f, 0, 0.6f);
                if (slip > 0.55f && R(0, 1) < 0.25f) KartFireSmoke.Of(pr).Tyre(c, v * 0.35f, slip);
            }
        }

        // plough: the front wheels shove snow aside and ahead
        if ((p.Ram || _plow) && spd > 6f && !asph)
        {
            _accPlow += (14f + spd * 0.7f) * q * surfK * (p.Ram ? 1.4f : 1f) * dt;
            while (_accPlow >= 1f)
            {
                _accPlow -= 1f;
                if (fx.TrySpray(1) == 0) { _accPlow = 0; break; }
                int w = Rnd.Next(0, 2);
                float side = Mathf.Sign(_hub[w].X == 0 ? 1 : _hub[w].X);
                var c = _root.ToGlobal(new Vector3(_hub[w].X + side * 0.2f, 0.12f, _hub[w].Z * stretch - 0.25f));
                var v = right * side * R(2.2f, 4.5f) + fwd * (spd * R(0.2f, 0.45f)) + Vector3.Up * R(1.6f, 3.4f);
                pr.Emit(MgParticles.Shape.Puff, c, v, SprayColour(surface, light, R(0.88f, 1f)), R(0.4f, 0.8f), 0.14f * sizeK, R(0.55f, 0.95f) * sizeK, 3.6f, 1.6f, 0, 0.65f);
            }
        }

        // glitter on ice
        if (surface == PopSurface.Ice && camDist < 70f)
        {
            _accGlitter += (6f + spd * 0.5f) * q * dt;
            while (_accGlitter >= 1f)
            {
                _accGlitter -= 1f;
                if (fx.TrySpray(1) == 0) { _accGlitter = 0; break; }
                int w = Rnd.Next(2, 4);
                var c = _root.ToGlobal(new Vector3(_hub[w].X, 0.1f, _hub[w].Z * stretch));
                pr.Emit(MgParticles.Shape.Sparkle, c, back * (spd * 0.12f) + Vector3.Up * R(0.8f, 2.2f) + right * R(-1f, 1f), new Color(0.85f, 0.95f, 1f), R(0.25f, 0.5f), 0.16f, 0.02f, 5f, 0.8f, R(-6, 6));
            }
        }
    }

    private static void EmitSlush(MgParticles pr, Vector3 c, Vector3 v, Color light)
    {
        // heavy, dark and brown-grey: clumps that arc and drop, a little mist
        if (Rnd.Next(3) != 0)
            pr.Emit(MgParticles.Shape.Drop, c, v * 1.5f + Vector3.Up * 0.8f, new Color(0.30f, 0.27f, 0.24f) * light, R(0.4f, 0.7f), 0.14f, 0.1f, 11f, 0.3f, 0, 0.95f);
        else
            pr.Emit(MgParticles.Shape.Puff, c, v * 0.7f, new Color(0.52f, 0.49f, 0.45f) * light, R(0.4f, 0.7f), 0.16f, R(0.5f, 0.8f), 4.5f, 2.2f, 0, 0.6f);
    }
}
