namespace PartyElephant.Core.Minigames;

/// <summary>
/// How far the renderers (TV <c>RallyTrackScene.BuildPiece</c>, phone <c>rally3d.js addPiece</c>) draw the flat verge strip of each road
/// piece. The sim's verge reaches <see cref="RallyTrackModel.VergeLimit"/> (default 18 m) from the centreline, and the land beyond it <see cref="RallyTrackModel.GroundLimitAt"/>, at the road's own height; where
/// a shortcut runs beside the main loop toward its fork or rejoin (or two stretches of a loop pass close at different heights) that flat
/// strip lay over the other road a little above it: a slab of snow the karts on the lower road drove under. The drawn strip stops
/// <see cref="Gap"/> before any other road (kerb included) or lower verge less than <see cref="Clearance"/> below it; higher than that it
/// is a deck over a crossing and stays. Visual only: the sim's verge is unchanged.
/// </summary>
public static class RallyVergeDraw
{
    /// <summary>A verge this far (m) or more above another road is a deck over a crossing (the bridges), not a slab in the way.</summary>
    public const float Clearance = 5f;
    /// <summary>The drawn verge ends this far (m) before the other road's edge (its 0.45 m cornice stays clear of the kerb).</summary>
    public const float Gap = 1.0f;
    /// <summary>A verge up to this much (m) below another road is cut too (it would show through the road or flicker with it).</summary>
    public const float Below = 0.3f;
    /// <summary>The drawn cornice reaches this far (m) past the verge's end.</summary>
    public const float Cornice = 0.45f;
    /// <summary>Stretches of the same piece closer than this along the road (m) are the same stretch.</summary>
    private const float SameStretch = 30f;
    private const float Step = 0.5f;
    private const float Cell = 24f;

    private sealed class Index
    {
        public readonly RallyTrackModel[] All;
        public readonly Dictionary<long, List<(int P, int J)>> Grid = new();
        public float Reach;
        public Index(RallyTrackModel any)
        {
            All = any.Pieces;
            for (int p = 0; p < All.Length; p++)
            {
                var m = All[p];
                for (int j = 0; j < m.Count; j++)
                {
                    long k = Key(m.X[j], m.Z[j]);
                    if (!Grid.TryGetValue(k, out var l)) Grid[k] = l = new();
                    l.Add((p, j));
                    Reach = MathF.Max(Reach, MathF.Max(m.GroundLimitAt(j, -1), m.GroundLimitAt(j, 1)));
                }
            }
        }

        /// <summary>Samples within <paramref name="r"/> of (x, z), not of the stretch around (<paramref name="self"/>, <paramref name="s"/>).</summary>
        public void Near(float x, float z, float r, int self, float s, List<(int P, int J)> outList)
        {
            outList.Clear();
            int cx = (int)MathF.Floor(x / Cell), cz = (int)MathF.Floor(z / Cell), n = (int)MathF.Ceiling(r / Cell);
            for (int gx = -n; gx <= n; gx++)
                for (int gz = -n; gz <= n; gz++)
                {
                    if (!Grid.TryGetValue(((long)(cx + gx) << 32) ^ (uint)(cz + gz), out var l)) continue;
                    foreach (var (p, j) in l)
                    {
                        var o = All[p];
                        if (p == self && MathF.Min(o.WrapS(o.S[j] - s), o.WrapS(s - o.S[j])) < SameStretch) continue;
                        float dx = o.X[j] - x, dz = o.Z[j] - z;
                        if (dx * dx + dz * dz <= r * r) outList.Add((p, j));
                    }
                }
        }
    }

    /// <summary>Drawn extent per sample of <paramref name="piece"/>, metres from the centreline on each side (never less than the road's half
    /// width): the verge limit where nothing is in the way. Only meaningful on verge edges.</summary>
    public static (float[] Left, float[] Right) Of(RallyTrackModel piece) => Of(piece, new Index(piece));

    /// <summary><see cref="Of(RallyTrackModel)"/> for every piece of the track (index = piece index).</summary>
    public static (float[] Left, float[] Right)[] All(RallyTrackModel main)
    {
        var ix = new Index(main);
        return main.Pieces.Select(p => Of(p, ix)).ToArray();
    }

    private static (float[] Left, float[] Right) Of(RallyTrackModel piece, Index ix)
    {
        int self = Array.IndexOf(ix.All, piece);
        var left = new float[piece.Count]; var right = new float[piece.Count];
        var cand = new List<(int P, int J)>();
        for (int i = 0; i < piece.Count; i++)
        {
            int sec = piece.SectionAt(i);
            // the strip is drawn to the end of the drivable ground: the verge and the land beyond it (RallyLand)
            float half = piece.Half[i], limL = piece.GroundLimitAt(i, -1), limR = piece.GroundLimitAt(i, 1), lim = MathF.Max(limL, limR);
            left[i] = limL; right[i] = limR;
            ix.Near(piece.X[i], piece.Z[i], lim + ix.Reach + 2f, self, piece.S[i], cand);
            if (cand.Count == 0) continue;
            for (int side = -1; side <= 1; side += 2)
            {
                for (float d = half + Step * 0.5f; d <= (side < 0 ? limL : limR) + Cornice + Step; d += Step)
                {
                    var q = piece.PositionAt(piece.S[i], side * d);
                    if (!InTheWay(ix.All, cand, q.X, q.Y, q.Z)) continue;
                    float cut = MathF.Max(half, d - Gap);
                    if (side < 0) left[i] = MathF.Min(left[i], cut); else right[i] = MathF.Min(right[i], cut);
                    break;
                }
            }
        }
        // a quad between two samples reaches as far as its wider end: each sample also takes its neighbours' cut
        var l2 = (float[])left.Clone(); var r2 = (float[])right.Clone();
        for (int i = 0; i < piece.Count; i++)
        {
            int a = i - 1, b = i + 1;
            if (piece.IsOpen) { a = Math.Max(a, 0); b = Math.Min(b, piece.Count - 1); }
            else { a = (a + piece.Count) % piece.Count; b %= piece.Count; }
            left[i] = MathF.Max(piece.Half[i], MathF.Min(l2[i], MathF.Min(l2[a], l2[b])));
            right[i] = MathF.Max(piece.Half[i], MathF.Min(r2[i], MathF.Min(r2[a], r2[b])));
        }
        return (left, right);
    }

    /// <summary>True when another road (with its kerb) lies at (x, z) a little below or level with <paramref name="y"/>, or another verge lies
    /// clearly below it, by less than <see cref="Clearance"/>.</summary>
    private static bool InTheWay(RallyTrackModel[] all, List<(int P, int J)> cand, float x, float y, float z)
    {
        foreach (var (p, j) in cand)
        {
            var o = all[p];
            float dx = x - o.X[j], dz = z - o.Z[j];
            float along = dx * o.Tx[j] + dz * o.Tz[j];
            if (along < -1.05f || along > 1.05f) continue;
            float lat = -dx * o.Tz[j] + dz * o.Tx[j];
            int sec = o.SectionAt(j);
            var sc = o.Data.Sections[sec];
            float half = o.Half[j];
            bool road = MathF.Abs(lat) <= half + Gap;
            var edge = lat < 0 ? sc.LeftEdge : sc.RightEdge;
            bool verge = !road && edge == RallyEdge.Verge && sc.Ceiling <= 0 && MathF.Abs(lat) <= o.GroundLimitAt(j, lat < 0 ? -1 : 1);
            if (!road && !verge) continue;
            var g = o.PositionAt(o.S[j] + along, lat);
            if (!g.HasGround) continue;
            float dy = y - g.Y;
            if (road ? dy > -Below && dy < Clearance : dy > Below && dy < Clearance) return true;
        }
        return false;
    }

    private static long Key(float x, float z) => ((long)(int)MathF.Floor(x / Cell) << 32) ^ (uint)(int)MathF.Floor(z / Cell);

    /// <summary>
    /// The check behind the tests: points across every road (kerbs included, every metre) over which the drawn verge strip of another
    /// stretch (with its cornice) lies higher by less than <see cref="Clearance"/>. <paramref name="useCuts"/> false = the full verges (what
    /// the renderers drew before). Worst first.
    /// </summary>
    public static List<(float Excess, string Where)> SnowOverRoad(RallyTrackModel main, bool useCuts = true)
    {
        var ix = new Index(main);
        var all = ix.All;
        var ext = all.Select(p => useCuts ? Of(p, ix) : (Full(p, -1), Full(p, 1))).ToArray();
        var res = new List<(float, string)>();
        var cand = new List<(int P, int J)>();
        for (int a = 0; a < all.Length; a++)
        {
            var A = all[a];
            for (float s = 0; s < A.Length; s += 1f)
            {
                var c = A.PositionAt(s, 0);
                if (!c.HasGround) continue;
                ix.Near(c.X, c.Z, c.Half + ix.Reach + 4f, a, s, cand);
                if (cand.Count == 0) continue;
                for (float f = -1f; f <= 1.001f; f += 0.125f)
                {
                    var q = A.PositionAt(s, f * c.Half);
                    float worst = 0; string what = "";
                    foreach (var (p, j) in cand)
                    {
                        var B = all[p];
                        float dx = q.X - B.X[j], dz = q.Z - B.Z[j];
                        float along = dx * B.Tx[j] + dz * B.Tz[j];
                        if (along < -1.05f || along > 1.05f) continue;
                        float lat = -dx * B.Tz[j] + dz * B.Tx[j];
                        var sc = B.Data.Sections[B.SectionAt(j)];
                        if (MathF.Abs(lat) <= B.Half[j] || sc.Ceiling > 0 || (lat < 0 ? sc.LeftEdge : sc.RightEdge) != RallyEdge.Verge) continue;
                        var (L, R) = ext[p];
                        var e = lat < 0 ? L : R;
                        int jb = B.IsOpen ? Math.Min(j + 1, B.Count - 1) : (j + 1) % B.Count, ja = B.IsOpen ? Math.Max(j - 1, 0) : (j - 1 + B.Count) % B.Count;
                        if (MathF.Abs(lat) > MathF.Max(e[j], MathF.Max(e[ja], e[jb])) + Cornice) continue;
                        var g = B.PositionAt(B.S[j] + along, lat);
                        if (!g.HasGround) continue;
                        float ex = g.Y - q.Y;
                        if (ex > 0.02f && ex < Clearance && ex > worst)
                        {
                            worst = ex;
                            what = $"{(A.RouteId == "" ? "main" : A.RouteId)} s={s:0} d={f * c.Half:0.0} under the verge of {(B.RouteId == "" ? "main" : B.RouteId)} s={B.S[j] + along:0} d={lat:0.0}";
                        }
                    }
                    if (worst > 0) res.Add((worst, what));
                }
            }
        }
        res.Sort((x, y) => y.Item1.CompareTo(x.Item1));
        return res;
    }

    private static float[] Full(RallyTrackModel p, int sgn)
    {
        var f = new float[p.Count];
        for (int i = 0; i < p.Count; i++) f[i] = p.GroundLimitAt(i, sgn);
        return f;
    }
}
