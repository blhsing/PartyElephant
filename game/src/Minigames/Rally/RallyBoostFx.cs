using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Boost effects of Jingle Rally karts, drawn from the Blender-rendered sheet <c>fx/boost_fx.png</c> (assets-src/fx/fx_boost.py) with the
/// <c>rally_boost_fx</c> shader: turbo flames streaming back from the tailpipe, wind streaks along the kart, a flash and shock burst when a strip,
/// ring or pad fires, glowing chevron sparks, and a snow rooster tail. Every source has its own colour ramp (<see cref="Src"/>; the sheet holds
/// temperatures). CPU-simulated sprites in one multimesh (one draw call per render layer); nothing is drawn when the sheet is missing.
/// </summary>
public sealed partial class RallyBoostFx : MultiMeshInstance3D
{
    public enum Src { Generic = 0, Strip = 1, Ring = 2, Pad = 3, Drift1 = 4, Drift2 = 5, Drift3 = 6, Cocoa = 7, Sugar = 8, Slingshot = 9 }
    public enum Kind { Flame = 0, Burst = 1, Streak = 2, Chevron = 3, Spray = 4, Steam = 5 }

    /// <summary>Colour ramps (core, mid, edge) and strength per <see cref="Src"/>: astra's palettes (fx_boost.py reply).</summary>
    public static readonly (string Core, string Mid, string Edge, float Strength)[] Palettes =
    [
        ("FFFFFF", "B3DEFF", "607FCA", 0.76f),  // generic: frost white
        ("F7FFDA", "91FF49", "00AD73", 0.88f),  // strip: electric lime, emerald fringe (the road chevrons)
        ("F1FFFF", "45F3FF", "4761FF", 0.89f),  // ring: icy cyan, blue-violet shock
        ("FFFAFF", "C999FF", "7433FF", 0.94f),  // pad: lavender and violet
        ("E5F8FF", "49AAFF", "1645D9", 0.74f),  // drift 1: cold blue
        ("FFFFDE", "FFD238", "FF740E", 0.85f),  // drift 2: molten gold
        ("FFF2CB", "FF5035", "CD073F", 0.97f),  // drift 3: white-hot scarlet
        ("FFF5D6", "FFAB56", "B84423", 0.85f),  // cocoa: cream, caramel, toasted cocoa
        ("FFF4FC", "FF79CE", "AE24DD", 0.90f),  // sugar: candy pink, raspberry-violet
        ("F5FFFE", "63FFD3", "008CAB", 0.82f),  // slingshot: mint, deep turquoise
    ];

    private struct P
    {
        public Vector3 Pos, Vel, Axis;
        public float Life, Max, W0, W1, L0, L1, Alpha, Drag;
        public int Kind, Pal;
        public Color Col;
        public float Frame;
        public bool OneFrame;
    }

    private const string SheetPath = "res://assets/minigames/fx/boost_fx.png";
    private static Texture2D? _sheet;
    private static bool _tried;
    private readonly P[] _p;
    private readonly float[] _buf;
    private int _n;
    private readonly RandomNumberGenerator _rng = new() { Seed = 777 };

    public static Texture2D? Sheet
    {
        get
        {
            if (!_tried) { _tried = true; if (ResourceLoader.Exists(SheetPath)) _sheet = GD.Load<Texture2D>(SheetPath); }
            return _sheet;
        }
    }

    public static bool Available => Sheet is not null;

    public RallyBoostFx(uint layers, int capacity = 1400)
    {
        Name = "RallyBoostFx";
        Layers = layers;
        _p = new P[capacity];
        _buf = new float[capacity * 20];
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = capacity, VisibleInstanceCount = 0,
        };
        var m = Mg.Mat("rally_boost_fx");
        if (Sheet is { } s) m.SetShaderParameter("sheet", s);
        var core = new Vector3[12]; var mid = new Vector3[12]; var edge = new Vector3[12];
        for (int i = 0; i < 12; i++)
        {
            var p = Palettes[Math.Min(i, Palettes.Length - 1)];
            static Vector3 V(string h) { var c = new Color(h).SrgbToLinear(); return new Vector3(c.R, c.G, c.B); }
            core[i] = V(p.Core); mid[i] = V(p.Mid); edge[i] = V(p.Edge);
        }
        m.SetShaderParameter("pal_core", core); m.SetShaderParameter("pal_mid", mid); m.SetShaderParameter("pal_edge", edge);
        MaterialOverride = m;
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(new Vector3(-5000, -5000, -5000), new Vector3(10000, 10000, 10000));
    }

    public float R(float a, float b) => _rng.RandfRange(a, b);

    /// <summary>One sprite. <paramref name="axis"/>: the flow direction (aligned kinds stream along it from <paramref name="pos"/>).</summary>
    public void Emit(Kind kind, Src src, Vector3 pos, Vector3 vel, Vector3 axis, float w0, float w1, float l0, float l1, float life, float alpha = 1f, Color? col = null, float drag = 0f)
    {
        if (_n >= _p.Length || Sheet is null) return;
        _p[_n++] = new P
        {
            Pos = pos, Vel = vel, Axis = axis.LengthSquared() > 1e-6f ? axis.Normalized() : Vector3.Up, Life = 0, Max = life, W0 = w0, W1 = w1, L0 = l0, L1 = l1,
            Alpha = alpha, Kind = (int)kind, Pal = (int)src, Col = (col ?? Colors.White).SrgbToLinear(), Drag = drag,
        };
    }

    /// <summary>The turbo plume locked to the pipe for this frame only: <paramref name="frame"/> 0..15 of the sheet (0-2 ignition, 3-10 the
    /// sustained loop, 11-15 the release), <paramref name="width"/> x <paramref name="length"/> metres streaming along <paramref name="back"/>.</summary>
    public void Plume(Src src, Vector3 exhaust, Vector3 back, float width, float length, float frame, float alpha)
    {
        if (_n >= _p.Length || Sheet is null) return;
        _p[_n++] = new P
        {
            Pos = exhaust, Axis = back.Normalized(), Life = 0, Max = 1e-4f, W0 = width, W1 = width, L0 = length, L1 = length, Alpha = alpha, Kind = (int)Kind.Flame,
            Pal = (int)src, Col = Colors.White, Frame = Mathf.Clamp(frame, 0, 15) / 15f, OneFrame = true,
        };
    }

    /// <summary>Cocoa steam curling off the plume.</summary>
    public void Steam(Src src, Vector3 at, Vector3 kartVel, Vector3 back)
    {
        Emit(Kind.Steam, src, at, kartVel * 0.6f + back * R(1f, 2f) + Vector3.Up * R(0.6f, 1.2f), back * 0.5f + Vector3.Up, 0.7f, 1.1f, 1.3f, 2.0f, R(0.42f, 0.55f), 0.8f, new Color("FFF6EA"), 1.4f);
    }

    /// <summary>A wind streak riding along the kart (in its frame of motion) beside <paramref name="at"/>.</summary>
    public void Streak(Src src, Vector3 at, Vector3 kartVel, Vector3 fwd, float power)
    {
        Emit(Kind.Streak, src, at, kartVel * 0.9f, -fwd, R(0.55f, 0.85f), 0.45f, 1.7f * power, 3.2f * power, R(0.12f, 0.2f), 0.85f * Mathf.Min(1f, power));
    }

    /// <summary>The hit flash and shock burst (camera facing).</summary>
    public void Burst(Src src, Vector3 at, Vector3 kartVel, float size)
    {
        Emit(Kind.Burst, src, at, kartVel * 0.15f, Vector3.Up, size, size * 1.08f, 1f, 1f, R(0.18f, 0.22f), 1f);
    }

    /// <summary>Glowing chevron sparks kicked off a strip or pad, flying up and back.</summary>
    public void Chevrons(Src src, Vector3 at, Vector3 kartVel, Vector3 fwd, int n)
    {
        var side = fwd.Cross(Vector3.Up).Normalized();
        for (int i = 0; i < n; i++)
        {
            var v = kartVel * R(0.2f, 0.5f) + Vector3.Up * R(2.5f, 5f) + side * R(-3f, 3f) - fwd * R(0f, 2f);
            Emit(Kind.Chevron, src, at + side * R(-1.4f, 1.4f), v, Vector3.Up, R(0.27f, 0.45f), 0.15f, 1f, 1f, R(0.24f, 0.36f), 1f, null, 1.5f);
        }
    }

    /// <summary>A snow rooster tail thrown up behind a tyre.</summary>
    public void Spray(Vector3 at, Vector3 kartVel, Vector3 back, float power)
    {
        Emit(Kind.Spray, Src.Generic, at, kartVel * 0.55f + back * R(1.5f, 3f) + Vector3.Up * R(0.5f, 1.2f), back * 0.6f + Vector3.Up, 0.85f * power, 1.1f * power,
            1.5f * power, 2.0f * power, R(0.28f, 0.36f), 0.85f, new Color("F4F8FF"), 1.2f);
    }

    /// <summary>Moves the sprites and uploads them; the view calls it after it posted this frame's plumes (so they sit on the pipes).</summary>
    public void Step(double delta)
    {
        float dt = (float)delta;
        int w = 0;
        for (int i = 0; i < _n; i++)
        {
            ref var p = ref _p[i];
            if (p.OneFrame) { if (p.Life > 0) continue; p.Life = 1f; }
            else { p.Life += dt; if (p.Life >= p.Max) continue; }
            if (p.Kind == (int)Kind.Chevron) p.Vel.Y -= 9f * dt;
            if (p.Drag > 0) p.Vel *= Mathf.Max(0, 1 - p.Drag * dt);
            p.Pos += p.Vel * dt;
            float t = p.OneFrame ? 0.5f : p.Life / p.Max;
            float wd = Mathf.Lerp(p.W0, p.W1, t), ln = Mathf.Lerp(p.L0, p.L1, t);
            float a = p.OneFrame ? p.Alpha : p.Alpha * Mathf.Min(1f, (1 - t) * 4f) * Mathf.Min(1f, t * 12f + 0.3f);
            // basis: column 0 = a vector across the axis (length = width), column 1 = the axis x length, column 2 = their normal (tiny)
            var ax = p.Axis * ln;
            var across = p.Axis.Cross(Mathf.Abs(p.Axis.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
            var c0 = across * wd; var c2 = across.Cross(p.Axis) * 0.01f;
            int o = w * 20;
            _buf[o] = c0.X; _buf[o + 1] = ax.X; _buf[o + 2] = c2.X; _buf[o + 3] = p.Pos.X;
            _buf[o + 4] = c0.Y; _buf[o + 5] = ax.Y; _buf[o + 6] = c2.Y; _buf[o + 7] = p.Pos.Y;
            _buf[o + 8] = c0.Z; _buf[o + 9] = ax.Z; _buf[o + 10] = c2.Z; _buf[o + 11] = p.Pos.Z;
            _buf[o + 12] = p.Col.R; _buf[o + 13] = p.Col.G; _buf[o + 14] = p.Col.B; _buf[o + 15] = 1f;
            _buf[o + 16] = p.Kind; _buf[o + 17] = p.OneFrame ? p.Frame : t; _buf[o + 18] = a * Palettes[Math.Min(p.Pal, Palettes.Length - 1)].Strength; _buf[o + 19] = p.Pal;
            if (w != i) _p[w] = p;
            w++;
        }
        _n = w;
        if (w > 0) Multimesh.Buffer = _buf;
        Multimesh.VisibleInstanceCount = w;
    }
}
