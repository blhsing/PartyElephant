namespace PartyElephant.Core.Minigames;

/// <summary>
/// The natural outline of Jingle Pop's round ice: a lobed edge, deterministic from a seed (<see cref="Seed"/> of the patch centre); popmodel.js has
/// the same formula (popOutline). Ice surface zones are this shape in the sim too (<see cref="ZoneContains"/>, wobble <see cref="ZoneWobble"/>);
/// the ice plates and the rink item stay sim discs and are only drawn with the small wobble (<see cref="MaxWobble"/>, 9 %), so their drawn area
/// still shows where the disc is.
/// </summary>
public static class PopOutline
{
    public const float MaxWobble = 0.09f;
    /// <summary>Wobble factor of the ice surface zones (radius 0.80..1.20): the sim and both views use the same lobed shape.</summary>
    public const double ZoneK = 0.19;
    public const float ZoneWobble = 0.2f;
    private static readonly int[] Freq = [2, 3, 5, 7, 11];
    private static readonly double[] Amp = [0.42, 0.28, 0.18, 0.12, 0.06];     // sum 1.06: |wobble| <= 0.085 * 1.06 < MaxWobble

    /// <summary>A patch's seed from its centre.</summary>
    public static double Seed(double x, double z) => x * 0.173 + z * 0.311 + 0.5;

    /// <summary>Radius multiplier (0.91..1.09) of the outline at angle <paramref name="a"/> (radians, any convention: it only has to be the same everywhere).</summary>
    public static float Scale(double seed, double a) => ScaleBy(seed, a, 0.085);

    /// <summary>Radius multiplier 1 + amount * (lobes in -1.06..1.06) at angle <paramref name="a"/>.</summary>
    public static float ScaleBy(double seed, double a, double amount)
    {
        double s = 0;
        for (int k = 0; k < Freq.Length; k++)
        {
            double h = Math.Sin(seed * 12.9898 + k * 78.233) * 43758.5453;
            s += Amp[k] * Math.Sin(Freq[k] * a + (h - Math.Floor(h)) * Math.Tau);
        }
        return (float)(1 + amount * s);
    }

    /// <summary>Is (x, z) inside surface zone <paramref name="z0"/>? An ice disc has the lobed zone outline; every other zone is its plain shape.</summary>
    public static bool ZoneContains(PopSurfaceZone z0, float x, float z)
    {
        if (z0.Surface != RallySurface.Ice || z0.Shape != "disc") return PopGeom.Contains(z0, x, z);
        float dx = x - z0.X, dz = z - z0.Z, r = z0.R * ZoneScale(z0.X, z0.Z, MathF.Atan2(dx, -dz));
        return dx * dx + dz * dz <= r * r;
    }

    /// <summary>The ice zone outline's radius multiplier at angle a (0 north, clockwise: x + sin a * r, z - cos a * r).</summary>
    public static float ZoneScale(float cx, float cz, double a) => ScaleBy(Seed(cx, cz), a, ZoneK);
}
