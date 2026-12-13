using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Realistic kart fire and smoke for Jingle Rally and Jingle Pop (and the snow puff of Santa's landed presents): GPU particles drawn as
/// soft billboards with an 8 x 8 flipbook rendered from Blender Mantaflow simulations (<c>assets/minigames/fx/*.png</c>, built by
/// <c>assets-src/fx/build_flipbooks.py</c>). Fire is premultiplied, unshaded and HDR (adds where it glows, covers where its smoke has formed);
/// smoke is lit by the scene (wrapped diffuse, a little back light) and tinted per particle.
/// One <see cref="GpuParticles3D"/> per effect (one draw each, a fixed pool), fed only by <see cref="GpuParticles3D.EmitParticle"/>;
/// a per-effect rate cap and a camera distance cut keep 36 karts inside the budget.
/// Usage: <c>KartFireSmoke.Of(fx).Boost(...)</c> where <c>fx</c> is the view's <see cref="MgParticles"/> (its render layers are copied).
/// </summary>
public sealed partial class KartFireSmoke : Node3D
{
    private const string Dir = "res://assets/minigames/fx/";

    private enum K { Flame, Burst, Exhaust, Dark, Tyre, Snow, Glitter }

    private sealed class Fx
    {
        public GpuParticles3D P = null!;
        public float Far;             // no new particles beyond this camera distance (m)
        public int Cap;               // max particles per 0.1 s
        public int Used;
    }

    private readonly Fx[] _fx = new Fx[7];
    private readonly RandomNumberGenerator _rng = new();
    private double _window;

    /// <summary>The fire and smoke of <paramref name="host"/>'s view (created on first use, child of the host, same render layers).</summary>
    public static KartFireSmoke Of(GeometryInstance3D host)
    {
        if (host.GetNodeOrNull<KartFireSmoke>("KartFireSmoke") is { } k) return k;
        k = new KartFireSmoke(host.Layers) { Name = "KartFireSmoke" };
        host.AddChild(k);
        return k;
    }

    public KartFireSmoke() : this(1) { }

    private KartFireSmoke(uint layers)
    {
        TopLevel = true;
        _rng.Randomize();
        //                   sheet          fire   pool life  gravity                drag spin grow soft  int   far  cap
        _fx[(int)K.Flame] = Make("fire_boost", true, 300, 0.2f, new Vector3(0, 0.8f, 0), 3.5f, 2f, 1.15f, 0.25f, 1.15f, 95, 14, layers);
        _fx[(int)K.Burst] = Make("fire_burst", true, 120, 0.9f, new Vector3(0, 1.4f, 0), 1.2f, 1f, 1.6f, 0.5f, 1.3f, 140, 8, layers);
        _fx[(int)K.Exhaust] = Make("smoke_light", false, 300, 1.3f, new Vector3(0, 0.6f, 0), 1.6f, 1.2f, 2.6f, 0.4f, 0.5f, 70, 16, layers);
        _fx[(int)K.Dark] = Make("smoke_dark", false, 300, 2.2f, new Vector3(0, 1.3f, 0), 0.9f, 0.6f, 2.8f, 0.8f, 0.6f, 160, 14, layers);
        _fx[(int)K.Tyre] = Make("smoke_tyre", false, 300, 1.4f, new Vector3(0, 0.35f, 0), 1.4f, 0.8f, 2.6f, 0.7f, 0.5f, 90, 12, layers);
        _fx[(int)K.Snow] = Make("smoke_tyre", false, 200, 1.7f, new Vector3(0, -0.15f, 0), 2.4f, 0.5f, 2.6f, 0.6f, 0.95f, 220, 24, layers);
        ((ShaderMaterial)((QuadMesh)_fx[(int)K.Snow].P.DrawPass1).Material).SetShaderParameter("max_alpha", 0.6f);   // present landings stay a visible powder burst
        _fx[(int)K.Glitter] = Make("glitter", true, 700, 1.5f, new Vector3(0, -0.5f, 0), 0.7f, 0.4f, 0.6f, 0.1f, 3.2f, 600, 40, layers);
    }

    private Fx Make(string sheet, bool fire, int pool, float life, Vector3 gravity, float drag, float spin, float grow, float soft, float intensity, float far, int cap, uint layers)
    {
        var pm = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + "kart_fx_process.gdshader") };
        pm.SetShaderParameter("gravity", gravity);
        pm.SetShaderParameter("drag", drag);
        pm.SetShaderParameter("spin", spin);
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + (fire ? "kart_fx_fire.gdshader" : "kart_fx_smoke.gdshader")) };
        mat.SetShaderParameter("sheet", GD.Load<Texture2D>(Dir + sheet + ".png"));
        mat.SetShaderParameter("grow", grow);
        mat.SetShaderParameter("soft", soft);
        mat.SetShaderParameter("intensity", intensity);
        KartSeeThrough.Register(mat);       // smoke and puffs in front of a kart thin out
        var p = new GpuParticles3D
        {
            Name = sheet + (fire ? "_fire" : "_smoke"),
            Amount = pool,
            Lifetime = life,
            Emitting = false,
            LocalCoords = false,
            DrawOrder = GpuParticles3D.DrawOrderEnum.ViewDepth,
            VisibilityAabb = new Aabb(new Vector3(-3000, -600, -3000), new Vector3(6000, 1800, 6000)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ProcessMaterial = pm,
            DrawPass1 = new QuadMesh { Size = Vector2.One, Material = mat },
            Layers = layers,
        };
        AddChild(p);
        return new Fx { P = p, Far = far, Cap = cap };
    }

    public override void _Process(double delta)
    {
        _window += delta;
        if (_window < 0.1) return;
        _window = 0;
        foreach (var f in _fx) f.Used = 0;
    }

    private float R(float a, float b) => _rng.RandfRange(a, b);

    // debug: --fx-snap=DIR saves the TV picture a moment after a boost flame, crash or burnout near the camera (up to 5 each, 2 s apart)
    private static readonly string? SnapDir = Args.Value("fx-snap");
    private readonly System.Collections.Generic.Dictionary<string, int> _snaps = new();
    private static double _lastSnap = -10;

    private void Snap(string what, Vector3 pos, double delay)
    {
        if (SnapDir is null || Log.Now - _lastSnap < 2.0) return;
        var cam = GetViewport()?.GetCamera3D();
        if (cam is null || !cam.IsPositionInFrustum(pos)) return;
        float d = cam.GlobalPosition.DistanceTo(pos);
        if (d > 22f) return;
        _snaps.TryGetValue(what, out int n);
        if (n >= 5) return;
        _snaps[what] = n + 1; _lastSnap = Log.Now;
        GetTree().CreateTimer(delay).Timeout += () =>
        {
            string file = System.IO.Path.Combine(SnapDir, $"fx_{what}_{n}.png");
            Screenshot.Instance.SaveTo(file);
            Log.Info("fx", $"snap {file} ({d:0.0} m from the camera)");
        };
    }

    private bool Ok(K kind, Vector3 pos)
    {
        var f = _fx[(int)kind];
        if (f.Used >= f.Cap) return false;
        var cam = GetViewport()?.GetCamera3D();
        if (cam is not null && cam.GlobalPosition.DistanceSquaredTo(pos) > f.Far * f.Far) return false;
        return true;
    }

    private void Put(K kind, Vector3 pos, float size, Vector3 vel, Color col, float lifeSpeed = 1f)
    {
        var f = _fx[(int)kind];
        f.Used++;
        var xf = new Transform3D(Basis.Identity.Scaled(Vector3.One * size), pos);
        f.P.EmitParticle(xf, vel, col, new Color(R(0, Mathf.Tau), 0, 0, lifeSpeed),
            (uint)(GpuParticles3D.EmitFlags.Position | GpuParticles3D.EmitFlags.RotationScale | GpuParticles3D.EmitFlags.Velocity |
                   GpuParticles3D.EmitFlags.Color | GpuParticles3D.EmitFlags.Custom));
    }

    // ------------------------------------------------------------------ effects

    /// <summary>Boost exhaust flame (blue-white core burning into orange): call every ~0.03 s while boosting. <paramref name="back"/> = -forward.</summary>
    public void Boost(Vector3 exhaust, Vector3 back, Vector3 kartVel, float power = 1f)
    {
        if (!Ok(K.Flame, exhaust)) return;
        Snap("boost", exhaust, 0.25);
        Put(K.Flame, exhaust + back * R(0.05f, 0.15f), R(0.3f, 0.42f) * power, kartVel + back * R(2.5f, 4f) * power + RandDir() * 0.3f,
            new Color(1, 1, 1, 0.8f), R(0.9f, 1.2f));
        if (_rng.Randf() < 0.12f && Ok(K.Exhaust, exhaust))
            Put(K.Exhaust, exhaust + back * 0.6f, R(0.2f, 0.3f), kartVel * 0.6f + back * R(1.5f, 2.5f) + Vector3.Up * R(0.2f, 0.5f), new Color(0.82f, 0.82f, 0.84f, 0.3f), R(0.9f, 1.3f));
    }

    /// <summary>A backfire pop: a short orange fireball out of the pipe and a grey puff.</summary>
    public void Backfire(Vector3 exhaust, Vector3 back, Vector3 kartVel)
    {
        if (!Ok(K.Burst, exhaust)) return;
        Put(K.Burst, exhaust + back * 0.2f, R(0.35f, 0.5f), kartVel * 0.8f + back * R(2.5f, 4f), new Color(1, 1, 1, 1), 2.6f);
        for (int i = 0; i < 2 && Ok(K.Exhaust, exhaust); i++)
            Put(K.Exhaust, exhaust + back * 0.5f, R(0.35f, 0.5f), kartVel * 0.6f + back * R(1.5f, 3f) + Vector3.Up * R(0.3f, 0.8f), new Color(0.55f, 0.54f, 0.53f, 0.6f));
    }

    /// <summary>Light exhaust smoke (idle revs, a cold engine): one thin pale puff.</summary>
    public void Exhaust(Vector3 exhaust, Vector3 vel)
    {
        if (!Ok(K.Exhaust, exhaust)) return;
        Put(K.Exhaust, exhaust, R(0.22f, 0.32f), vel + RandDir() * 0.2f, new Color(0.86f, 0.87f, 0.9f, 0.4f), R(0.9f, 1.2f));
    }

    /// <summary>A crash: a burst of thick dark smoke, with a fireball when <paramref name="impact"/> (m/s) is 14 or more.</summary>
    public void Crash(Vector3 pos, float impact)
    {
        Snap(impact >= 14f ? "crash_fire" : "crash", pos, 0.35);
        int n = 2 + (int)Math.Min(impact / 6f, 3);
        for (int i = 0; i < n && Ok(K.Dark, pos); i++)
        {
            var d = RandDir(); d.Y = Math.Abs(d.Y) * 0.6f + 0.4f;
            Put(K.Dark, pos + d * R(0.1f, 0.5f), R(0.5f, 0.8f), d * R(0.8f, 2.2f), new Color(0.3f, 0.29f, 0.28f, 0.55f), R(0.8f, 1.2f));
        }
        if (impact >= 18f) Fireball(pos + Vector3.Up * 0.4f, 0.55f + Math.Min(impact - 18f, 12f) / 30f);
    }

    /// <summary>One puff of dark smoke from a damaged kart (call a few times a second while it smokes).</summary>
    public void Damage(Vector3 pos, Vector3 vel)
    {
        if (!Ok(K.Dark, pos)) return;
        Put(K.Dark, pos, R(0.45f, 0.7f), vel + Vector3.Up * R(0.6f, 1.2f), new Color(0.2f, 0.19f, 0.18f, 0.8f), R(1f, 1.4f));
    }

    /// <summary>Burnout / hard drift tyre smoke: a dense white puff rolling low off the wheel.</summary>
    public void Tyre(Vector3 wheel, Vector3 vel, float amount = 1f)
    {
        if (!Ok(K.Tyre, wheel)) return;
        Snap("tyre", wheel, 0.5);
        Put(K.Tyre, wheel + Vector3.Up * 0.15f, R(0.3f, 0.45f) * (0.7f + 0.3f * amount), vel + RandDir() * 0.4f + Vector3.Up * R(0.2f, 0.6f),
            new Color(0.93f, 0.93f, 0.95f, Math.Clamp(0.25f + 0.2f * amount, 0, 1)), R(0.9f, 1.2f));
    }

    /// <summary>A small explosion fireball rolling up into smoke (size 1 = about 2.5 m across).</summary>
    public void Fireball(Vector3 pos, float size = 1f)
    {
        if (!Ok(K.Burst, pos)) return;
        Put(K.Burst, pos, 2.4f * size, Vector3.Up * 1.2f, new Color(1, 1, 1, 1), 1f);
        for (int i = 0; i < 3 && Ok(K.Burst, pos); i++)
            Put(K.Burst, pos + RandDir() * 0.6f * size, R(1.2f, 1.7f) * size, RandDir() * 2.5f * size + Vector3.Up, new Color(1, 1, 1, 1), R(1.1f, 1.5f));
        for (int i = 0; i < 4 && Ok(K.Dark, pos); i++)
            Put(K.Dark, pos + RandDir() * 0.5f, R(1.1f, 1.5f) * size, RandDir() * 1.2f + Vector3.Up * 1.8f, new Color(0.18f, 0.17f, 0.16f, 0.85f), R(0.7f, 0.9f));
    }

    /// <summary>A powder-snow burst on the ground (a landed present): a ring of white puffs rolling outward and a central plume.</summary>
    public void SnowPuff(Vector3 ground, float size = 1f, Color? tint = null)
    {
        var c = tint ?? new Color(0.96f, 0.98f, 1f, 0.95f);
        int n = 9;
        for (int i = 0; i < n && Ok(K.Snow, ground); i++)
        {
            float a = Mathf.Tau * i / n + R(-0.2f, 0.2f);
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Put(K.Snow, ground + d * 0.4f * size + Vector3.Up * 0.25f * size, R(0.8f, 1.1f) * size, d * R(3f, 4.5f) * size + Vector3.Up * R(0.3f, 0.9f), c, R(0.9f, 1.2f));
        }
        if (Ok(K.Snow, ground)) Put(K.Snow, ground + Vector3.Up * 0.6f * size, 1.6f * size, Vector3.Up * 1.6f * size, c, 0.9f);
    }

    /// <summary>One glitter flake (Santa's sparkle trail, a falling present): a specular glint that flashes, twinkles and dies out, tinted
    /// by <paramref name="col"/> (HDR: it blooms). Seen from far away: <paramref name="size"/> is in metres.</summary>
    public void Glitter(Vector3 pos, Vector3 vel, Color col, float size = 0.5f)
    {
        if (!Ok(K.Glitter, pos)) return;
        Put(K.Glitter, pos, size * R(0.7f, 1.3f), vel, col, R(0.8f, 1.3f));
    }

    private Vector3 RandDir()
    {
        var v = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1));
        return v.LengthSquared() > 1e-4f ? v.Normalized() : Vector3.Up;
    }
}
