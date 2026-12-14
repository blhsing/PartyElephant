using System;
using System.Numerics;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Santa's belt ramp (<c>wk_santa_belt_ramp.glb</c>, the leather deck the road climbs to the buckle jump on Santa's Workshop Run) was modelled on
/// the first layout of the track: its deck follows <c>wkkit_santa.road(y)</c>, a profile 4 m above the landmark origin rising to a lip 19.45 m up.
/// The track was re-laid out since (the landmark moved and turned, the ramp is now u94..95 at 0.28 rad), so the deck as modelled stood up to
/// 2.3 m above the road the karts drive on and up to 3.6 m below it: karts on the ramp and the landing were drawn buried in it.
/// The TV drapes the deck onto the sim's ground: every vertex moves up or down by the difference between the sim's ground under it and the
/// art's road at its place along the belt, so the deck's own relief (welts, stitches, bevels) rides on the real road and the mirrored track works
/// the same way. Godot-free: the tests drape the same file.
/// </summary>
public static class SantaBeltDrape
{
    /// <summary>The deck sits this far above the road ribbon under it (no depth fighting with the road; a tyre "sinks" 1.2 cm).</summary>
    public const float Above = 0.012f;

    private static readonly float LipStart = -16f * (88f - 87.16f);

    /// <summary>The road the art was modelled on (<c>assets-src/rally/wkkit_santa.py</c> <c>road</c>): metres above the landmark origin at Blender
    /// Y = <paramref name="yb"/> (glb local -Z; + toward the landing). The void u88..89 (0 &lt; y &lt; 13) is bridged linearly.</summary>
    public static float ArtRoad(float yb)
    {
        if (yb < -78) return 4;
        if (yb < -16)
        {
            float t = (yb + 78) / 15.5f;
            return 4 + 2.75f * t - 1.375f * t * Sq(MathF.Max(0, 1 - t)) + 1.375f * Sq(MathF.Max(0, t - 3)) * (4 - t);
        }
        if (yb <= 0)
        {
            float t = (yb + 16) / 16;
            return 15 + 1.375f * t * Sq(1 - t) + MathF.Max(0, yb - LipStart) * MathF.Tan(0.32f);
        }
        if (yb < 13) return ArtRoad(0) + (15 - ArtRoad(0)) * yb / 13f;
        if (yb <= 29) return 15;
        if (yb <= 45)
        {
            float t = (yb - 29) / 16;
            return 15 + 1.162f * t * t * (1 - t);
        }
        ReadOnlySpan<(float A, float H, float P)> knots = [(45, 15, -1.162f), (60, 12.676f, -2.608f), (78.667f, 9.784f, -2.892f), (97.333f, 6.892f, -2.892f), (116, 4, -1.885f)];
        for (int i = 0; i + 1 < knots.Length; i++)
        {
            var (a, h, p) = knots[i]; var (b, k, q) = knots[i + 1];
            if (yb <= b)
            {
                float t = (yb - a) / (b - a);
                return h + (k - h) * t * t * (3 - 2 * t) + t * (1 - t) * (p * (1 - t) - q * t);
            }
        }
        return 4;
    }

    private static float Sq(float v) => v * v;

    /// <summary>
    /// Height offsets (m, + up) for the belt's vertices <paramref name="local"/> (glb space) placed at <paramref name="origin"/> turned by
    /// <paramref name="yaw"/> about Y (Godot's <c>Basis(Vector3.Up, yaw)</c>) on track <paramref name="m"/>: the sim's ground under each vertex
    /// minus the art's road there, plus <see cref="Above"/>. A vertex past the road's verge or over a gap takes the offset of the centre line at
    /// its place along the belt.
    /// </summary>
    public static float[] Offsets(RallyTrackModel m, Vector3 origin, float yaw, ReadOnlySpan<Vector3> local)
    {
        var rot = Matrix4x4.CreateRotationY(yaw);
        // the centre line: offset and projection hint every half metre along the belt (Blender Y -80..120)
        const float y0 = -80f, step = 0.5f;
        int n = (int)((120f - y0) / step) + 1;
        var off = new float[n]; var seg = new int[n];
        int hint = -1;
        for (int i = 0; i < n; i++)
        {
            float yb = y0 + i * step;
            var w = Vector3.Transform(new Vector3(0, 0, -yb), rot) + origin;
            float art = origin.Y + ArtRoad(yb);
            var tp = m.Project(w.X, w.Z, hint, hint < 0 ? art : float.NaN);
            hint = tp.Seg; seg[i] = tp.Seg;
            off[i] = m.HasGround(tp) && tp.Dist < tp.Half + 2f ? m.GroundHeight(tp) - art + Above : float.NaN;
        }
        // fill the stretches without ground (the jump's gap, past the road's ends) from the nearest centre point that has it
        for (int i = 0; i < n; i++)
        {
            if (!float.IsNaN(off[i])) continue;
            int a = i - 1, b = i + 1;
            while (a >= 0 && float.IsNaN(off[a])) a--;
            while (b < n && float.IsNaN(off[b])) b++;
            off[i] = a < 0 && b >= n ? 0f : a < 0 ? off[b] : b >= n ? off[a] : (i - a <= b - i ? off[a] : off[b]);
        }
        var res = new float[local.Length];
        for (int v = 0; v < local.Length; v++)
        {
            float yb = -local[v].Z;
            int i = Math.Clamp((int)MathF.Round((yb - y0) / step), 0, n - 1);
            var w = Vector3.Transform(local[v], rot) + origin;
            var tp = m.Project(w.X, w.Z, seg[i]);
            float o = off[i];
            if (m.HasGround(tp) && Math.Abs(tp.D) < tp.Half + 10f)
                o = m.GroundHeight(tp) - (origin.Y + ArtRoad(yb)) + Above;
            res[v] = o;
        }
        return res;
    }
}
