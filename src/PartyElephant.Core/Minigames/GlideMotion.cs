using System.Numerics;

namespace PartyElephant.Core.Minigames;

/// <summary>Motion patterns for Glide Academy swarm elements (gap circles, balls, giants) in the tunnel cross-section.</summary>
public enum GlidePattern
{
    None, SlideH, BobV, Diagonal, ZigZag, Pulse, Orbit, Windmill, Pendulum, SpiralIn, SpiralOut, Figure8, Swirl,
    Bounce, Pincers, Split, Weave, Seek,
}

/// <summary>
/// One motion applied to a swarm. With τ = swarm age (s) and θ = W·τ + Ph, see <see cref="GlideMotion.Apply"/>
/// for the exact formula of each pattern (also documented in PROTOCOL "Minigame frames").
/// </summary>
/// <param name="A">Main amplitude (m; rad for Pendulum; fraction for Pulse; start scale for spirals).</param>
/// <param name="B">Second amplitude (m) / end scale for spirals.</param>
/// <param name="D">Direction angle (rad) for Diagonal, ZigZag, Figure8, Split.</param>
/// <param name="C">Centre / pivot.</param>
public readonly record struct GlideMotionSpec(GlidePattern P, float Ph, float W, float A, float B, float D, Vector2 C);

public static class GlideMotion
{
    /// <summary>Stage table: difficulty time (s) at which each pattern may first appear.</summary>
    public static readonly IReadOnlyDictionary<GlidePattern, float> Unlock = new Dictionary<GlidePattern, float>
    {
        [GlidePattern.SlideH] = 20, [GlidePattern.BobV] = 20,
        [GlidePattern.Diagonal] = 35, [GlidePattern.ZigZag] = 35, [GlidePattern.Pulse] = 35,
        [GlidePattern.Orbit] = 50, [GlidePattern.Windmill] = 50, [GlidePattern.Pendulum] = 50,
        [GlidePattern.SpiralIn] = 65, [GlidePattern.SpiralOut] = 65, [GlidePattern.Figure8] = 65,
        [GlidePattern.Swirl] = 65, [GlidePattern.Bounce] = 65,
        [GlidePattern.Pincers] = 80, [GlidePattern.Split] = 80, [GlidePattern.Weave] = 80, [GlidePattern.Seek] = 80,
    };

    public const float FirstMotionSeconds = 20f;
    public const float ComboSeconds = 50f;          // second motion layered on top from here
    public const float SpeedCapFraction = 0.75f;    // fastest element speed vs glider LatSpeed

    /// <summary>Patterns usable on wall gaps, scatter balls, and giant swarms (giant-only ones move ball 0).</summary>
    public static readonly GlidePattern[] ForWall =
    [
        GlidePattern.SlideH, GlidePattern.BobV, GlidePattern.Diagonal, GlidePattern.ZigZag, GlidePattern.Pulse,
        GlidePattern.Orbit, GlidePattern.Windmill, GlidePattern.Pendulum, GlidePattern.SpiralIn, GlidePattern.SpiralOut,
        GlidePattern.Figure8, GlidePattern.Swirl, GlidePattern.Bounce, GlidePattern.Split,
    ];
    public static readonly GlidePattern[] ForBalls =
    [
        GlidePattern.SlideH, GlidePattern.BobV, GlidePattern.Diagonal, GlidePattern.ZigZag, GlidePattern.Pulse,
        GlidePattern.Orbit, GlidePattern.Windmill, GlidePattern.Pendulum, GlidePattern.SpiralIn, GlidePattern.SpiralOut,
        GlidePattern.Figure8, GlidePattern.Swirl, GlidePattern.Bounce, GlidePattern.Pincers, GlidePattern.Split,
    ];
    public static readonly GlidePattern[] GiantOnly = [GlidePattern.Weave, GlidePattern.Seek];

    public static bool IsGiantOnly(GlidePattern p) => p is GlidePattern.Weave or GlidePattern.Seek;

    public static string Name(GlidePattern p) => p switch
    {
        GlidePattern.SlideH => "slideH", GlidePattern.BobV => "bobV", GlidePattern.Diagonal => "diagonal",
        GlidePattern.ZigZag => "zigzag", GlidePattern.Pulse => "pulse", GlidePattern.Orbit => "orbit",
        GlidePattern.Windmill => "windmill", GlidePattern.Pendulum => "pendulum", GlidePattern.SpiralIn => "spiralIn",
        GlidePattern.SpiralOut => "spiralOut", GlidePattern.Figure8 => "figure8", GlidePattern.Swirl => "swirl",
        GlidePattern.Bounce => "bounce", GlidePattern.Pincers => "pincers", GlidePattern.Split => "split",
        GlidePattern.Weave => "weave", GlidePattern.Seek => "seek", _ => "none",
    };

    /// <summary>Triangle wave in [−1, 1] with the phase of sin.</summary>
    public static float Tri(float th) => 2f / MathF.PI * MathF.Asin(Math.Clamp(MathF.Sin(th), -1f, 1f));

    private static Vector2 Rot(Vector2 v, float a)
    {
        float c = MathF.Cos(a), s = MathF.Sin(a);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    /// <summary>
    /// Applies one motion to element <paramref name="k"/> whose unmoved position is <paramref name="basePos"/>.
    /// <paramref name="tau"/> = swarm age (s), <paramref name="arrive"/> = age (s) at which it reaches the flock.
    /// Seek drifts at W m/s from the base position straight toward C (the flock centroid at spawn) and stops there.
    /// </summary>
    public static Vector2 Apply(in GlideMotionSpec m, int k, Vector2 basePos, Vector2 p, ref float r, float tau, float arrive)
    {
        float th = m.W * tau + m.Ph;
        Vector2 dir = new(MathF.Cos(m.D), MathF.Sin(m.D));
        float e = arrive > 0 ? Math.Clamp(tau / arrive, 0f, 1f) : 1f;
        e = e * e * (3 - 2 * e);
        switch (m.P)
        {
            case GlidePattern.SlideH: return p + new Vector2(m.A * MathF.Sin(th), 0);
            case GlidePattern.BobV: return p + new Vector2(0, m.A * MathF.Sin(th));
            case GlidePattern.Diagonal: return p + dir * (m.A * MathF.Sin(th));
            case GlidePattern.ZigZag: return p + dir * (m.A * Tri(th));
            case GlidePattern.Pulse: r *= 1f + m.A * MathF.Sin(th); return p;
            case GlidePattern.Orbit: return p + new Vector2(MathF.Cos(th), MathF.Sin(th)) * m.A;
            case GlidePattern.Windmill: return m.C + Rot(p - m.C, th);
            case GlidePattern.Pendulum: return m.C + Rot(p - m.C, m.A * MathF.Sin(th));
            case GlidePattern.SpiralIn:
            case GlidePattern.SpiralOut:
                return m.C + Rot(p - m.C, th) * (m.A + (m.B - m.A) * e);
            case GlidePattern.Figure8:
                return p + Rot(new Vector2(MathF.Sin(th), 0.5f * MathF.Sin(2 * th)), m.D) * m.A;
            case GlidePattern.Swirl:
            {
                float a = th + k * 1.7f;
                return p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * m.A;
            }
            case GlidePattern.Bounce: return p + new Vector2(m.A * Tri(th), m.B * Tri(1.37f * th + 1f));
            case GlidePattern.Pincers:
                return p + new Vector2((basePos.X >= 0 ? 1 : -1) * m.A * (1 - e), 0);
            case GlidePattern.Split:
            {
                float side = Vector2.Dot(basePos, dir) >= 0 ? 1 : -1;
                return p + dir * (side * m.A * (0.5f - 0.5f * MathF.Cos(th)));
            }
            case GlidePattern.Weave: return p + new Vector2(m.A * MathF.Sin(th), m.B * MathF.Sin(0.7f * th + 1f));
            case GlidePattern.Seek:
            {
                Vector2 to = m.C - basePos;
                float len = to.Length(), go = MathF.Min(len, m.W * tau);
                return len > 1e-4f ? p + to * (go / len) : p;
            }
            default: return p;
        }
    }

    /// <summary>Rough top element speed (m/s) of a motion, for capping against glider steering speed.</summary>
    public static float PeakSpeed(in GlideMotionSpec m, float tunnelR) => m.P switch
    {
        GlidePattern.Pulse => m.A * MathF.Abs(m.W) * 2f,
        GlidePattern.Windmill => MathF.Abs(m.W) * tunnelR,
        GlidePattern.Pendulum => MathF.Abs(m.A * m.W) * (tunnelR * 2.1f),
        GlidePattern.SpiralIn or GlidePattern.SpiralOut => MathF.Abs(m.W) * tunnelR * MathF.Max(m.A, m.B),
        GlidePattern.Figure8 => MathF.Abs(m.A * m.W) * 1.42f,
        GlidePattern.ZigZag => MathF.Abs(m.A * m.W) * (2f / MathF.PI),
        GlidePattern.Bounce => MathF.Abs(m.W) * (2f / MathF.PI) * MathF.Sqrt(m.A * m.A + 1.88f * m.B * m.B),
        GlidePattern.Weave => MathF.Abs(m.W) * MathF.Sqrt(m.A * m.A + 0.49f * m.B * m.B),
        GlidePattern.Seek => m.W,
        GlidePattern.Pincers => m.A,                     // spread over the approach; small
        _ => MathF.Abs(m.A * m.W),
    };

    /// <summary>Random parameters for a pattern; speed grows with <paramref name="speedScale"/> and is capped so a
    /// glider can follow.</summary>
    public static GlideMotionSpec Make(GlidePattern p, Random rng, float R, float speedScale, float speedCap)
    {
        float U(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        float ph = U(0, MathF.Tau), sgn = rng.Next(2) == 0 ? 1 : -1, d = U(0, MathF.Tau);
        var m = p switch
        {
            GlidePattern.SlideH or GlidePattern.BobV => new GlideMotionSpec(p, ph, 1.2f * speedScale, R * U(0.25f, 0.45f), 0, 0, default),
            GlidePattern.Diagonal or GlidePattern.ZigZag => new GlideMotionSpec(p, ph, 1.2f * speedScale, R * U(0.25f, 0.45f), 0, d, default),
            GlidePattern.Pulse => new GlideMotionSpec(p, ph, 2.0f * speedScale, U(0.2f, 0.35f), 0, 0, default),
            GlidePattern.Orbit => new GlideMotionSpec(p, ph, sgn * 1.0f * speedScale, R * U(0.2f, 0.35f), 0, 0, default),
            GlidePattern.Windmill => new GlideMotionSpec(p, ph, sgn * 0.6f * speedScale, 0, 0, 0, Vector2.Zero),
            GlidePattern.Pendulum => new GlideMotionSpec(p, ph, 1.6f * speedScale, U(0.35f, 0.6f), 0, 0, new Vector2(0, R * 1.1f)),
            GlidePattern.SpiralIn => new GlideMotionSpec(p, ph, sgn * 0.8f * speedScale, 1.25f, 0.6f, 0, Vector2.Zero),
            GlidePattern.SpiralOut => new GlideMotionSpec(p, ph, sgn * 0.8f * speedScale, 0.4f, 1.0f, 0, Vector2.Zero),
            GlidePattern.Figure8 => new GlideMotionSpec(p, ph, 1.0f * speedScale, R * U(0.25f, 0.4f), 0, d, default),
            GlidePattern.Swirl => new GlideMotionSpec(p, ph, sgn * 2.0f * speedScale, U(0.6f, 1.2f), 0, 0, default),
            GlidePattern.Bounce => new GlideMotionSpec(p, ph, 1.1f * speedScale, R * 0.4f, R * 0.3f, 0, default),
            GlidePattern.Pincers => new GlideMotionSpec(p, 0, 0, R * U(0.4f, 0.6f), 0, 0, default),
            GlidePattern.Split => new GlideMotionSpec(p, ph, 1.5f * speedScale, R * U(0.25f, 0.4f), 0, d, default),
            GlidePattern.Weave => new GlideMotionSpec(p, ph, 0.9f * speedScale, R * 0.3f, R * 0.25f, 0, default),
            GlidePattern.Seek => new GlideMotionSpec(p, 0, MathF.Min(2.2f, 1.0f + 0.8f * (speedScale - 1)), 0, 0, 0, default),
            _ => new GlideMotionSpec(GlidePattern.None, 0, 0, 0, 0, 0, default),
        };
        float v = PeakSpeed(m, R);
        if (v > speedCap && v > 0 && m.P is not (GlidePattern.Pincers or GlidePattern.Seek))
            m = m with { W = m.W * speedCap / v };
        else if (m.P == GlidePattern.Seek) m = m with { W = MathF.Min(m.W, speedCap) };
        return m;
    }
}
