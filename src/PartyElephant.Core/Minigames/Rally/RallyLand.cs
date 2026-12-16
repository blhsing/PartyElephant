namespace PartyElephant.Core.Minigames;

/// <summary>
/// The land beyond the verge: where the scenery shows open snow beside the road, the drivable ground does not end at the verge limit. A kart
/// that runs wide drives on (at the verge's off-road pace, <see cref="RallySurface.Verge"/>) for up to <see cref="Width"/> metres more, and only
/// past that, out of bounds, is it picked up and put back on the road (<see cref="RallyTrackModel.OutOfBounds"/>; no fall through the snow).
/// The user: "going off the track is like falling off the cliff when there's clearly land".
/// <para>Per sample and side of the main loop (shortcuts have none), metres of land past <see cref="RallyTrackModel.VergeLimit"/>. None where the
/// ground really ends or is not open snow: open edges, walls and shoulders, tunnels and their hills, frozen lake shores, unpaved trails, the
/// bridges, near a gap (its ravine), near another road (any height), a landmark or an element, and on the inside of a bend (a cut across the
/// land must not pay). Tapered at both ends. The renderers draw the verge strip out to the land's end (<see cref="RallyTrackModel.GroundLimitAt"/>)
/// and the TV's and the phone's terrain drop their cornice there, so what is drawn is what is driven on.</para>
/// A mirrored track gets the plain track's land, sides swapped (the phone mirrors the plain list). Read-only once baked (thread safe).
/// </summary>
public static class RallyLand
{
    /// <summary>The most land (m) past the verge limit.</summary>
    public const float Width = 10f;
    /// <summary>No land this far (m along the road) either side of a gap (its ravine), a tunnel (its hill and rock) or a bridge.</summary>
    public const float GapClear = 34f, TunnelClear = 40f;
    /// <summary>The inside of a bend tighter than this radius (m) has no land.</summary>
    public const float InsideRadius = 260f;
    /// <summary>Land ends this far (m) short of another road's widest possible ground, a landmark or an element.</summary>
    public const float Clear = 3f;
    /// <summary>The land narrows by this much (m) per metre along the road toward a place without land.</summary>
    public const float Taper = 0.5f;

    private static readonly HashSet<string> BridgeKinds = ["trestleBridge", "stoneArchBridge"];

    /// <summary>The land of every piece of the main model (index = piece index): (left, right) metres per sample.</summary>
    public static (float[] Left, float[] Right)[] Bake(RallyTrackModel main)
    {
        if (main.Data.Id.EndsWith("-mirror", StringComparison.Ordinal))
        {
            // the plain track's land, sides swapped: identical numbers to the phone's mirrored copy of the plain list
            var plain = Compute(new RallyTrackModel(main.Data.Mirrored()));
            return plain.Select(p => (p.Right, p.Left)).ToArray();
        }
        return Compute(main);
    }

    private static (float[] Left, float[] Right)[] Compute(RallyTrackModel main)
    {
        var pieces = main.Pieces;
        var res = new (float[], float[])[pieces.Length];
        for (int p = 0; p < pieces.Length; p++) res[p] = (new float[pieces[p].Count], new float[pieces[p].Count]);
        var m = pieces[0];
        int n = m.Count;
        float ds = m.Length / n;

        // what land may not reach: other roads (with the most ground they could have), landmarks, elements
        var grid = new Dictionary<long, List<(int P, int J)>>();
        float reachMax = 0;
        for (int p = 0; p < pieces.Length; p++)
        {
            var q = pieces[p];
            for (int j = 0; j < q.Count; j++)
            {
                long key = Key(q.X[j], q.Z[j]);
                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new();
                l.Add((p, j));
                reachMax = MathF.Max(reachMax, q.VergeLimit(q.SectionAt(j), q.Half[j]) + Width);
            }
        }
        var zones = RallyObstacles.LandmarkFootprints(main);
        // the landmarks the obstacle zones leave out (a windmill, the reindeer team): a circle of their own size
        foreach (var l in main.Data.Landmarks)
            if (l.Kind is "gingerbreadWindmill" or "reindeerTeam") zones.Add((l.X, l.Z, MathF.Max(5f, 0.4f * l.Height)));
        var spots = new List<(float X, float Z, float R)>();
        foreach (var q in pieces)
            foreach (var e in q.Elements)
            {
                spots.Add((e.CenterX, e.CenterZ, 6f));
                if (e.Critter is { } c) spots.AddRange(RallyCritters.Footprint(c));
            }

        // stretches with no land at all: gaps, tunnels and bridges with a clear margin along the road
        var none = new bool[n];
        for (int k = 0; k < n; k++)
        {
            var sec = m.Data.Sections[m.SectionAt(k)];
            if (!m.HasGroundAtU(m.U[k])) MarkAround(none, k, GapClear / ds, n);
            if (sec.Ceiling > 0) MarkAround(none, k, TunnelClear / ds, n);
            if (sec.Dressing.Any(d => BridgeKinds.Contains(d.Kind))) MarkAround(none, k, 0, n);
        }
        // the bridge dressing marks whole sections; spread it by the clear margin too
        var bridge = (bool[])none.Clone();
        for (int k = 0; k < n; k++)
            if (m.Data.Sections[m.SectionAt(k)].Dressing.Any(d => BridgeKinds.Contains(d.Kind))) MarkAround(bridge, k, GapClear / ds, n);
        none = bridge;

        var raw = new float[2][] { new float[n], new float[n] };
        var cand = new List<(int P, int J)>();
        int win = Math.Max(1, (int)MathF.Round(16f / ds));
        for (int k = 0; k < n; k++)
        {
            if (none[k]) continue;
            int si = m.SectionAt(k);
            var sec = m.Data.Sections[si];
            if (sec.Trail != "" || sec.VergeGround == "frozen") continue;
            // the bend over +-16 m: its tightest curvature
            float cMax = 0f, cMin = 0f;
            for (int j = -win; j <= win; j++) { float c = m.CurvatureAt(((k + j) % n + n) % n); cMax = MathF.Max(cMax, c); cMin = MathF.Min(cMin, c); }
            float half = m.Half[k], lim = m.VergeLimit(si, half);
            for (int side = 0; side < 2; side++)
            {
                int sgn = side == 0 ? -1 : 1;
                if ((sgn < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge) continue;
                // + curvature = turning right: the right side is the inside
                float inside = sgn > 0 ? cMax : -cMin;
                if (inside > 1f / InsideRadius) continue;
                float got = 0f;
                for (float d = lim + 1f; d <= lim + Width + 0.01f; d += 1f)
                {
                    var q = m.PositionAt(m.S[k], sgn * d);
                    if (Blocked(pieces, grid, cand, zones, spots, q.X, q.Z, k, m.S[k], reachMax)) break;
                    got = d - lim;
                }
                raw[side][k] = got <= 1.5f ? 0f : got;
            }
        }
        // taper: never more than the neighbours' land plus Taper per metre along the road, so the strip's end is a slope, not a step
        int span = (int)MathF.Ceiling(Width / Taper / ds);
        for (int side = 0; side < 2; side++)
        {
            var o = side == 0 ? res[0].Item1 : res[0].Item2;
            for (int k = 0; k < n; k++)
            {
                float v = raw[side][k];
                for (int j = 1; j <= span && v > 0; j++)
                {
                    float lim = j * ds * Taper;
                    v = MathF.Min(v, raw[side][(k + j) % n] + lim);
                    v = MathF.Min(v, raw[side][((k - j) % n + n) % n] + lim);
                }
                o[k] = v < 0.5f ? 0f : MathF.Round(v, 2);      // centimetres: the phone reads the same number from the track JSON
            }
        }
        return res;
    }

    private static void MarkAround(bool[] a, int k, float samples, int n)
    {
        int r = (int)MathF.Ceiling(samples);
        for (int j = -r; j <= r; j++) a[((k + j) % n + n) % n] = true;
    }

    private const float Cell = 24f;
    private static long Key(float x, float z) => ((long)(int)MathF.Floor(x / Cell) << 32) ^ (uint)(int)MathF.Floor(z / Cell);

    /// <summary>True when (x, z), a spot of the land of main-loop sample <paramref name="k"/> (at arc length <paramref name="s"/>), comes within
    /// <see cref="Clear"/> of another road's widest possible ground, a landmark or an element.</summary>
    private static bool Blocked(RallyTrackModel[] pieces, Dictionary<long, List<(int P, int J)>> grid, List<(int P, int J)> cand,
        List<(float X, float Z, float R)> zones, List<(float X, float Z, float R)> spots, float x, float z, int k, float s, float reachMax)
    {
        foreach (var (zx, zz, zr) in zones) { float dx = x - zx, dz = z - zz; if (dx * dx + dz * dz < (zr + Clear) * (zr + Clear)) return true; }
        foreach (var (zx, zz, zr) in spots) { float dx = x - zx, dz = z - zz; if (dx * dx + dz * dz < (zr + Clear) * (zr + Clear)) return true; }
        var main = pieces[0];
        int cx = (int)MathF.Floor(x / Cell), cz = (int)MathF.Floor(z / Cell), r = (int)MathF.Ceiling((reachMax + Clear) / Cell);
        for (int gx = -r; gx <= r; gx++)
            for (int gz = -r; gz <= r; gz++)
            {
                if (!grid.TryGetValue(((long)(cx + gx) << 32) ^ (uint)(cz + gz), out var l)) continue;
                foreach (var (p, j) in l)
                {
                    var o = pieces[p];
                    // the stretch this land belongs to is not "another road"
                    if (p == 0 && MathF.Min(main.WrapS(o.S[j] - s), main.WrapS(s - o.S[j])) < 60f) continue;
                    float reach = (p == 0 ? o.VergeLimit(o.SectionAt(j), o.Half[j]) + Width : o.VergeLimit(o.SectionAt(j), o.Half[j])) + Clear;
                    float dx = x - o.X[j], dz = z - o.Z[j];
                    if (dx * dx + dz * dz < reach * reach) return true;
                }
            }
        return false;
    }
}
