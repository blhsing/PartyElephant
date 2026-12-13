using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Effects of the Jingle Pop scene on one render layer: THE balloon pop (a flash and talc "bang", torn latex shreds in the balloon's colour that tumble and fall,
/// a whipping string, confetti and sparkles), a stolen balloon flying to the thief, the knock-out poof, puffs and sparkles. Particles go through one
/// <see cref="MgParticles"/> (one draw call); shreds, strings and flying balloons are small MultiMeshes simulated here on the CPU.
/// </summary>
public sealed partial class PopFx : Node3D
{
    private struct Shred { public Vector3 Pos, Vel, Axis; public float Ang, AngVel, Life, Max, Size; public Color Col; }
    private struct Whip { public Vector3 Pos, Vel, Axis; public float Ang, AngVel, Life, Max, Len; }
    private struct Flyer { public Vector3 A, B, Mid; public float T, Dur; public Color Col; public Vector3 Last; }

    private readonly MgParticles _p;
    private readonly MultiMeshInstance3D _shredMm, _whipMm, _flyMm;
    private readonly List<Shred> _shreds = new();
    private readonly List<Whip> _whips = new();
    private readonly List<Flyer> _fly = new();
    private readonly RandomNumberGenerator _rng = new();
    private const int MaxShreds = 560, MaxWhips = 48, MaxFly = 12;
    private static readonly Color[] Party = [new("F2364B"), new("FFC93C"), new("27B36A"), new("38B6FF"), new("FF6FA3"), new("8A5CF6"), new("FF8A1F"), new("FFFFFF")];

    public MgParticles Particles => _p;
    public int Alive => _p.Alive + _shreds.Count + _whips.Count + _fly.Count;
    /// <summary>Raised when a stolen balloon reaches the thief (the thief's rig inflates its new balloon).</summary>
    public event Action<Vector3>? FlightArrived;

    public PopFx(uint layer, int capacity = 3000)
    {
        Name = "PopFx_" + layer;
        _rng.Seed = 7711;
        _p = new MgParticles(capacity) { Layers = layer };
        NearFade(_p);
        KartSeeThrough.Register(_p);
        AddChild(_p);
        var latex = Mg.Mat("pop_balloon");
        var shredLatex = Mg.Mat("pop_balloon", ("centre_y", 0f));
        _shredMm = Mg.Multi(PopBalloonMeshes.Shard, MaxShreds, shredLatex, "Shreds");
        _shredMm.Layers = layer;
        _shredMm.Multimesh.VisibleInstanceCount = 0;
        var cream = PopBalloonBatch.NearFade(new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("EDE6D8") });
        _whipMm = Mg.Multi(PopBalloonMeshes.String, MaxWhips, cream, "Whips");
        _whipMm.Layers = layer; _whipMm.Multimesh.VisibleInstanceCount = 0;
        _flyMm = Mg.Multi(PopBalloonMeshes.Balloon, MaxFly, latex, "FlyingBalloons");
        _flyMm.Layers = layer; _flyMm.Multimesh.VisibleInstanceCount = 0;
        AddChild(_shredMm); AddChild(_whipMm); AddChild(_flyMm);
    }

    /// <summary>Turns on the near-camera fade of a particle layer (mg_particles <c>near_fade</c>): confetti, talc, sparkles and snow spray thin out inside about
    /// <see cref="PopBalloonBatch.FadeFar"/> m and are gone before 0.8 m, so a pop or a rooster tail right at the lens never fills the frame.</summary>
    public static void NearFade(MgParticles p)
    {
        if (p.MaterialOverride is not ShaderMaterial m) return;
        m.SetShaderParameter("near_fade", 1f);
        m.SetShaderParameter("near_full", PopBalloonBatch.FadeFar + 0.2f);
    }

    private float R(float a, float b) => _rng.RandfRange(a, b);
    private Vector3 RandDir() => _p.RandDir();

    /// <summary>The pop.</summary>
    public void Burst(Vector3 pos, Color colour, bool big = false)
    {
        float k = big ? 1.4f : 1f;
        // flash and shock ring, talc-dust bang
        _p.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, Colors.White, 0.18f, 0.5f * k, 2.6f * k);
        _p.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, colour.Lightened(0.55f), 0.28f, 0.4f * k, 3.2f * k, alpha: 0.9f);
        _p.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, Colors.White, 0.18f, 0.2f * k, 1.8f * k, alpha: 0.8f);
        for (int i = 0; i < (big ? 9 : 6); i++)
        {
            var d = RandDir();
            _p.Emit(MgParticles.Shape.Puff, pos + d * 0.2f, d * R(1.2f, 3.2f) * k, new Color(0.97f, 0.96f, 0.93f), R(0.35f, 0.6f), 0.35f * k, 0.95f * k, -0.2f, 3f, 0, 0.55f);
        }
        // torn latex
        int n = big ? 22 : 16;
        for (int i = 0; i < n && _shreds.Count < MaxShreds; i++)
        {
            var d = RandDir(); d.Y = d.Y * 0.8f + 0.25f;
            _shreds.Add(new Shred
            {
                Pos = pos + d * 0.25f, Vel = d.Normalized() * R(3.5f, 8f) * k, Axis = RandDir(), Ang = R(0, Mathf.Tau), AngVel = R(-16, 16),
                Life = 0, Max = R(0.8f, 1.3f), Size = R(0.8f, 1.7f) * (big ? 1.15f : 1f), Col = colour,
            });
        }
        // the string whips away
        int w = big ? 2 : 1;
        for (int i = 0; i < w && _whips.Count < MaxWhips; i++)
            _whips.Add(new Whip { Pos = pos + Vector3.Down * 0.5f, Vel = new Vector3(R(-2, 2), R(1.5f, 4f), R(-2, 2)), Axis = RandDir(), Ang = R(0, Mathf.Tau), AngVel = R(-9, 9), Max = R(0.8f, 1.1f), Len = R(0.8f, 1.3f) });
        // confetti and sparkle
        int conf = big ? 36 : 26;
        for (int i = 0; i < conf; i++)
        {
            var d = RandDir(); d.Y = Mathf.Abs(d.Y) * 0.7f + 0.2f;
            _p.Emit(MgParticles.Shape.Confetti, pos, d.Normalized() * R(2.5f, 6.5f) * k, Party[_rng.RandiRange(0, Party.Length - 1)], R(1.1f, 1.9f), R(0.12f, 0.2f), R(0.09f, 0.14f), 5.5f, 1.8f, R(-14, 14));
        }
        for (int i = 0; i < 4; i++)
            _p.Emit(MgParticles.Shape.Sparkle, pos + RandDir() * 0.4f, RandDir() * 1.5f + Vector3.Up, Mg.Gold, R(0.35f, 0.7f), 0.3f * k, 0.05f, 1.5f, 1f, 3f);
    }

    /// <summary>A balloon flies from <paramref name="from"/> to <paramref name="to"/> in an arc with a sparkling trail.</summary>
    public void StealFlight(Vector3 from, Vector3 to, Color colour)
    {
        if (_fly.Count >= MaxFly) return;
        var mid = (from + to) * 0.5f + Vector3.Up * (2.5f + (to - from).Length() * 0.25f);
        _fly.Add(new Flyer { A = from, B = to, Mid = mid, T = 0, Dur = Mathf.Clamp(0.55f + (to - from).Length() * 0.03f, 0.6f, 1.2f), Col = colour, Last = from });
        _p.Emit(MgParticles.Shape.Ring, from, Vector3.Zero, colour.Lightened(0.4f), 0.25f, 0.3f, 1.6f, alpha: 0.8f);
    }

    /// <summary>The last balloon is gone: a big pop, a poof of snow, stars and a shock ring on the ground.</summary>
    public void KnockOut(Vector3 pos, Color colour)
    {
        Burst(pos + Vector3.Up * 1.2f, colour, big: true);
        Puff(pos + Vector3.Up * 0.5f, 1.6f);
        KartFireSmoke.Of(_p).Crash(pos + Vector3.Up * 0.6f, 16f);
        for (int i = 0; i < 8; i++)
        {
            var d = RandDir(); d.Y = Mathf.Abs(d.Y) * 0.9f + 0.3f;
            _p.Emit(MgParticles.Shape.Star, pos + Vector3.Up * 1f, d.Normalized() * R(2.5f, 5f), Mg.Gold, R(0.6f, 1f), 0.4f, 0.1f, 5f, 1.4f, R(-9, 9));
        }
        _p.Emit(MgParticles.Shape.GroundRing, pos + Vector3.Up * 0.08f, Vector3.Zero, Colors.White, 0.6f, 0.8f, 6f, alpha: 0.6f);
    }

    public void Puff(Vector3 pos, float scale = 1f) => _p.Puff(pos, scale, 6, new Color("F2F8FF") * SnowLight);

    /// <summary>Colour the scene lights white snow with (sun colour x energy plus ambient, normalised to about 1): the view sets it from its environment. Spray and puffs are tinted by it.</summary>
    public Color SnowLight { get; set; } = new Color(0.9f, 0.93f, 1f);
    /// <summary>Spray particles allowed per frame over all rigs (reset every frame) and the share of the particle capacity spray may fill.</summary>
    public int SprayPerFrame { get; set; } = 110;
    private int _sprayLeft = 110;
    /// <summary>Asks for <paramref name="n"/> spray particles; returns how many may be emitted now.</summary>
    public int TrySpray(int n)
    {
        if (_p.Alive > 2300) return 0;
        int g = Math.Min(n, _sprayLeft); _sprayLeft -= g; return g;
    }
    public void Sparkles(Vector3 pos, Color c, int n) => _p.Sparks(pos, c, n, 3f, 0.2f, 0.5f);
    public void Confetti(Vector3 pos, int n) => _p.Confetti(pos, n, 6f, 0.6f);

    public override void _Process(double delta)
    {
        float dt = (float)Math.Min(delta, 0.05);
        _sprayLeft = SprayPerFrame;
        // shreds
        var mm = _shredMm.Multimesh;
        int w = 0;
        for (int i = 0; i < _shreds.Count; i++)
        {
            var s = _shreds[i];
            s.Life += dt;
            if (s.Life >= s.Max) continue;
            s.Vel.Y -= 9.5f * dt; s.Vel *= Mathf.Max(0, 1f - 1.6f * dt);
            s.Pos += s.Vel * dt; s.Ang += s.AngVel * dt;
            float t = s.Life / s.Max;
            float sc = s.Size * (t > 0.7f ? 1f - (t - 0.7f) / 0.3f : 1f);
            var basis = new Basis(s.Axis.Normalized(), s.Ang).Scaled(Vector3.One * Math.Max(sc, 0.01f));
            mm.SetInstanceTransform(w, new Transform3D(basis, s.Pos));
            mm.SetInstanceColor(w, s.Col.SrgbToLinear());
            _shreds[w] = s;
            w++;
        }
        if (w < _shreds.Count) _shreds.RemoveRange(w, _shreds.Count - w);
        mm.VisibleInstanceCount = w;
        // string whips
        var wm = _whipMm.Multimesh;
        w = 0;
        for (int i = 0; i < _whips.Count; i++)
        {
            var s = _whips[i];
            s.Life += dt;
            if (s.Life >= s.Max) continue;
            s.Vel.Y -= 8f * dt;
            s.Pos += s.Vel * dt; s.Ang += s.AngVel * dt;
            var ax = new Basis(s.Axis.Normalized(), s.Ang);
            var y = ax * Vector3.Up;
            float fade = s.Life / s.Max > 0.75f ? (1f - (s.Life / s.Max - 0.75f) / 0.25f) : 1f;
            wm.SetInstanceTransform(w, new Transform3D(new Basis(ax.X, y * s.Len * fade, ax.Z), s.Pos));
            _whips[w] = s;
            w++;
        }
        if (w < _whips.Count) _whips.RemoveRange(w, _whips.Count - w);
        wm.VisibleInstanceCount = w;
        // flying balloons
        var fm = _flyMm.Multimesh;
        w = 0;
        for (int i = 0; i < _fly.Count; i++)
        {
            var f = _fly[i];
            f.T += dt;
            float u = Mathf.Clamp(f.T / f.Dur, 0, 1);
            float e = u * u * (3 - 2 * u);
            var p = f.A.Lerp(f.Mid, e).Lerp(f.Mid.Lerp(f.B, e), e);
            var dir = (p - f.Last);
            f.Last = p;
            float sc = 0.55f + 0.45f * Mathf.Min(1f, u * 3f);
            var up = Vector3.Up;
            var basis = new Basis(Vector3.Right * sc, up * sc, Vector3.Back * sc).Rotated(Vector3.Back, Mathf.Sin(f.T * 9f) * 0.25f);
            fm.SetInstanceTransform(w, new Transform3D(basis, p - up * 0.4f));
            fm.SetInstanceColor(w, f.Col.SrgbToLinear());
            _p.Emit(MgParticles.Shape.Sparkle, p, -dir.Normalized() * 0.5f + RandDir() * 0.3f, f.Col.Lightened(0.4f), 0.35f, 0.28f, 0.04f, 0.5f, 1f, 2f);
            if (u >= 1f)
            {
                _p.Emit(MgParticles.Shape.Ring, f.B, Vector3.Zero, Colors.White, 0.25f, 0.3f, 1.8f, alpha: 0.8f);
                for (int s2 = 0; s2 < 8; s2++) _p.Emit(MgParticles.Shape.Sparkle, f.B, RandDir() * R(1f, 3f), Mg.Gold, R(0.3f, 0.6f), 0.28f, 0.04f, 2f, 1f, 3f);
                FlightArrived?.Invoke(f.B);
                continue;
            }
            _fly[w] = f;
            w++;
        }
        if (w < _fly.Count) _fly.RemoveRange(w, _fly.Count - w);
        fm.VisibleInstanceCount = w;
    }
}
