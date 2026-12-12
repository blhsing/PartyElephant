using System.Numerics;

namespace PartyElephant.Core.Minigames;

/// <summary>Result of projecting a world position onto the centreline.</summary>
public struct TrackPos
{
    /// <summary>Sample segment index (hint for the next query).</summary>
    public int Seg;
    public float T;
    /// <summary>Arc length along the centreline (0..Length).</summary>
    public float S;
    public float U;
    /// <summary>Signed lateral offset in metres, positive = right of the direction of travel.</summary>
    public float D;
    public float Half;
    /// <summary>Tangent (forward) and right normal at the projection.</summary>
    public float Tx, Tz, Nx, Nz;
    public int Section;
    public float Bank;
    /// <summary>Distance to the centreline point (|D| unless the point is past a segment end).</summary>
    public float Dist;
}

/// <summary>A point placed on the track by arc length and lateral offset.</summary>
public struct TrackPlace
{
    public float X, Y, Z, Tx, Tz, Half, Curvature;
    public bool HasGround;
    public RallyEdge LeftEdge, RightEdge;
}

/// <summary>
/// A <see cref="RallyTrack"/> baked into a dense sample table (every ~2 m) with the queries the simulation needs:
/// projection, lateral offset, off-track test, surfaces, walls, ground height, ramps and gaps, grid and respawn
/// placement, plus the racing line and speed profiles used by the bots. Built once; read-only afterwards (thread safe).
/// </summary>
public sealed class RallyTrackModel
{
    public const float SampleSpacing = 2f;
    private const int Fine = 24;

    public RallyTrack Data { get; }
    public int Count { get; }
    public float Length { get; }
    /// <summary>Arc length of the start line.</summary>
    public float StartS { get; }
    public float GridLength { get; }
    /// <summary>The widest verge limit (m from the centreline) anywhere on the track.</summary>
    public float MaxVerge { get; }

    // sample table
    public readonly float[] X, Y, Z, Tx, Tz, Half, Bank, S, U;
    private readonly float[] _ramp;
    private readonly bool[] _noGround;
    private readonly float[] _rampS0, _rampTan;
    private readonly int[] _section;
    private readonly float[] _curv;      // centreline curvature, + = turning right

    // checkpoints and respawns, as arc length ahead of the start line
    public readonly float[] CheckpointRel;
    public readonly float[] RespawnRel, RespawnLat;
    public readonly float[] RespawnS;

    // racing line (lazy)
    private float[]? _lineD, _lineCurv, _lineLock;
    private readonly Dictionary<(int, int, int, int), float[]> _profiles = new();

    public RallyTrackModel(RallyTrack track)
    {
        Data = track;
        var pts = track.Points;
        int n = pts.Length;

        // fine centreline: chord-scaled Hermite (cardinal) for x/z, gap-aware Hermite for y
        var gapSeg = new bool[n];
        foreach (var g in track.Gaps)
            for (int i = (int)MathF.Round(g.U0); i < (int)MathF.Round(g.U1); i++) gapSeg[i % n] = true;
        int F = n * Fine;
        var fx = new float[F + 1]; var fz = new float[F + 1]; var fy = new float[F + 1];
        var fw = new float[F + 1]; var fb = new float[F + 1]; var fu = new float[F + 1]; var fs = new float[F + 1];
        for (int i = 0; i < n; i++)
        {
            int i0 = (i - 1 + n) % n, i1 = i, i2 = (i + 1) % n, i3 = (i + 2) % n;
            var p0 = pts[i0]; var p1 = pts[i1]; var p2 = pts[i2]; var p3 = pts[i3];
            float c = Dist(p1, p2);
            var d1 = Dir(p0, p2); var d2 = Dir(p1, p3);
            // vertical tangents (per unit u); one-sided next to a gap so the road does not overshoot into it
            float m1 = gapSeg[i1] ? 0f : gapSeg[i0] ? p2.Y - p1.Y : (p2.Y - p0.Y) * 0.5f;
            float m2 = gapSeg[i1] ? 0f : gapSeg[i2] ? p2.Y - p1.Y : (p3.Y - p1.Y) * 0.5f;
            for (int k = 0; k < Fine; k++)
            {
                float t = k / (float)Fine;
                float h00 = 2 * t * t * t - 3 * t * t + 1, h10 = t * t * t - 2 * t * t + t, h01 = -2 * t * t * t + 3 * t * t, h11 = t * t * t - t * t;
                int q = i * Fine + k;
                fx[q] = h00 * p1.X + h10 * d1.X * c + h01 * p2.X + h11 * d2.X * c;
                fz[q] = h00 * p1.Z + h10 * d1.Y * c + h01 * p2.Z + h11 * d2.Y * c;
                fy[q] = h00 * p1.Y + h10 * m1 + h01 * p2.Y + h11 * m2;
                float sm = t * t * (3 - 2 * t);
                fw[q] = p1.W + (p2.W - p1.W) * sm;
                fb[q] = p1.Bank + (p2.Bank - p1.Bank) * sm;
                fu[q] = i + t;
            }
        }
        fx[F] = fx[0]; fz[F] = fz[0]; fy[F] = fy[0]; fw[F] = fw[0]; fb[F] = fb[0]; fu[F] = n;
        for (int q = 1; q <= F; q++)
            fs[q] = fs[q - 1] + MathF.Sqrt((fx[q] - fx[q - 1]) * (fx[q] - fx[q - 1]) + (fz[q] - fz[q - 1]) * (fz[q] - fz[q - 1]));
        float L = fs[F];
        int M = Math.Max(8, (int)MathF.Round(L / SampleSpacing));
        float ds = L / M;
        Count = M; Length = L;
        X = new float[M]; Y = new float[M]; Z = new float[M]; Tx = new float[M]; Tz = new float[M];
        Half = new float[M]; Bank = new float[M]; S = new float[M]; U = new float[M];
        int fi = 0;
        for (int k = 0; k < M; k++)
        {
            float s = k * ds;
            while (fi < F - 1 && fs[fi + 1] < s) fi++;
            float span = fs[fi + 1] - fs[fi];
            float t = span > 1e-6f ? (s - fs[fi]) / span : 0f;
            X[k] = fx[fi] + (fx[fi + 1] - fx[fi]) * t; Z[k] = fz[fi] + (fz[fi + 1] - fz[fi]) * t;
            Y[k] = fy[fi] + (fy[fi + 1] - fy[fi]) * t;
            Half[k] = (fw[fi] + (fw[fi + 1] - fw[fi]) * t) * 0.5f;
            Bank[k] = MathF.Tan(fb[fi] + (fb[fi + 1] - fb[fi]) * t);
            U[k] = fu[fi] + (fu[fi + 1] - fu[fi]) * t;
            S[k] = s;
        }
        for (int k = 0; k < M; k++)
        {
            int a = (k - 1 + M) % M, b = (k + 1) % M;
            float dx = X[b] - X[a], dz = Z[b] - Z[a];
            float l = MathF.Sqrt(dx * dx + dz * dz);
            Tx[k] = dx / l; Tz[k] = dz / l;
        }
        _curv = new float[M];
        for (int k = 0; k < M; k++)
        {
            int a = (k - 2 + M) % M, b = (k + 2) % M;
            float h0 = MathF.Atan2(Tx[a], -Tz[a]), h1 = MathF.Atan2(Tx[b], -Tz[b]);
            _curv[k] = Wrap(h1 - h0) / (4 * ds);
        }

        // sections, ramps, gaps
        _section = new int[M]; _ramp = new float[M]; _noGround = new bool[M];
        for (int k = 0; k < M; k++)
        {
            int si = track.Sections.Length - 1;
            for (int j = 0; j < track.Sections.Length; j++) if (U[k] < track.Sections[j].U1) { si = j; break; }
            _section[k] = si;
            foreach (var g in track.Gaps) if (U[k] > g.U0 && U[k] < g.U1) _noGround[k] = true;
        }
        foreach (var r in track.Ramps)
        {
            float sr0 = SAtU(r.U0), tanP = MathF.Tan(r.Pitch);
            for (int k = 0; k < M; k++)
                if (U[k] >= r.U0 && U[k] <= r.U1) _ramp[k] = tanP * (S[k] - sr0);
        }
        _rampS0 = track.Ramps.Select(r => SAtU(r.U0)).ToArray(); _rampTan = track.Ramps.Select(r => MathF.Tan(r.Pitch)).ToArray();

        MaxVerge = track.Sections.Select(s => s.VergeLimit ?? track.VergeMaxDistance).Append(track.VergeMaxDistance).Max();
        StartS = SAtU(track.StartU);
        int rows = (36 + track.Grid.Columns - 1) / track.Grid.Columns;
        GridLength = track.Grid.FirstRowGap + rows * track.Grid.RowSpacing;
        CheckpointRel = track.Checkpoints.Select(c => RelToStart(SAtU(c.U))).OrderBy(x => x).ToArray();
        var rs = track.Respawns.Select(r => (Rel: RelToStart(SAtU(r.U)), r.Lateral, S: SAtU(r.U))).OrderBy(x => x.Rel).ToArray();
        RespawnRel = rs.Select(x => x.Rel).ToArray(); RespawnLat = rs.Select(x => x.Lateral).ToArray(); RespawnS = rs.Select(x => x.S).ToArray();
    }

    private static (float X, float Y) Dir(RallyPoint a, RallyPoint b)
    {
        float dx = b.X - a.X, dz = b.Z - a.Z, l = MathF.Sqrt(dx * dx + dz * dz);
        return l < 1e-6f ? (0, 0) : (dx / l, dz / l);
    }

    private static float Dist(RallyPoint a, RallyPoint b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    public static float Wrap(float a)
    {
        a %= MathF.Tau;
        if (a > MathF.PI) a -= MathF.Tau; else if (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    // ---------------- arc length helpers ----------------

    public float WrapS(float s) { s %= Length; return s < 0 ? s + Length : s; }

    /// <summary>Arc length ahead of the start line (0..Length).</summary>
    public float RelToStart(float s) => WrapS(s - StartS);

    /// <summary>Arc length at control-point position u.</summary>
    public float SAtU(float u)
    {
        u = Math.Clamp(u, 0, Data.Points.Length);
        if (u >= U[^1])
        {
            float span = Data.Points.Length - U[^1];
            return span <= 1e-6f ? S[^1] : S[^1] + (Length - S[^1]) * ((u - U[^1]) / span);
        }
        int lo = 0, hi = Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (U[mid] <= u) lo = mid; else hi = mid; }
        float t = (u - U[lo]) / MathF.Max(1e-6f, U[lo + 1] - U[lo]);
        return S[lo] + (S[lo + 1] - S[lo]) * t;
    }

    public bool HasGroundAtU(float u)
    {
        foreach (var g in Data.Gaps) if (u > g.U0 && u < g.U1) return false;
        return true;
    }

    // ---------------- projection and queries ----------------

    /// <summary>Nearest point on the centreline. <paramref name="hint"/> = previous Seg (fast local search), or -1.</summary>
    public TrackPos Project(float x, float z, int hint = -1)
    {
        TrackPos best = default;
        if (hint >= 0)
        {
            best = Search(x, z, hint - 3, 14);
            if (best.Dist <= MathF.Max(best.Half + 14f, MaxVerge + 2f)) return best;
        }
        // global search on a coarse grid, then refine
        int bestK = 0; float bd = float.MaxValue;
        for (int k = 0; k < Count; k += 3)
        {
            float dx = X[k] - x, dz = Z[k] - z, d = dx * dx + dz * dz;
            if (d < bd) { bd = d; bestK = k; }
        }
        return Search(x, z, bestK - 6, 14);
    }

    private TrackPos Search(float x, float z, int from, int count)
    {
        float bd = float.MaxValue; int bk = 0; float bt = 0;
        for (int c = 0; c < count; c++)
        {
            int k = ((from + c) % Count + Count) % Count, k2 = (k + 1) % Count;
            float ax = X[k], az = Z[k], bx = X[k2] - ax, bz = Z[k2] - az;
            float l2 = bx * bx + bz * bz;
            float t = l2 > 1e-9f ? Math.Clamp(((x - ax) * bx + (z - az) * bz) / l2, 0f, 1f) : 0f;
            float px = ax + bx * t - x, pz = az + bz * t - z, d = px * px + pz * pz;
            if (d < bd) { bd = d; bk = k; bt = t; }
        }
        int k1 = (bk + 1) % Count;
        var p = new TrackPos { Seg = bk, T = bt };
        float sx = X[k1] - X[bk], sz = Z[k1] - Z[bk], sl = MathF.Sqrt(sx * sx + sz * sz);
        sx /= sl; sz /= sl;
        p.Tx = sx; p.Tz = sz; p.Nx = -sz; p.Nz = sx;
        float cx = X[bk] + (X[k1] - X[bk]) * bt, cz = Z[bk] + (Z[k1] - Z[bk]) * bt;
        p.D = (x - cx) * p.Nx + (z - cz) * p.Nz;
        p.Dist = MathF.Sqrt(bd);
        float s1 = k1 == 0 ? Length : S[k1];
        p.S = S[bk] + (s1 - S[bk]) * bt;
        float u1 = k1 == 0 ? Data.Points.Length : U[k1];
        p.U = U[bk] + (u1 - U[bk]) * bt;
        p.Half = Half[bk] + (Half[k1] - Half[bk]) * bt;
        p.Bank = Bank[bk] + (Bank[k1] - Bank[bk]) * bt;
        p.Section = _section[bk];
        return p;
    }

    public RallySection SectionOf(in TrackPos p) => Data.Sections[p.Section];

    /// <summary>True when the position is outside the road surface (on a shoulder or past the edge).</summary>
    public bool IsOffTrack(in TrackPos p) => MathF.Abs(p.D) > p.Half;

    public RallyEdge EdgeAt(in TrackPos p, bool right)
    {
        var s = Data.Sections[p.Section];
        return right ? s.RightEdge : s.LeftEdge;
    }

    /// <summary>Surface under the position: shoulder snow when off the road, else the zone or section surface.</summary>
    public RallySurface SurfaceAt(in TrackPos p)
    {
        float a = MathF.Abs(p.D);
        if (a > p.Half) return EdgeAt(p, p.D > 0) == RallyEdge.Verge ? RallySurface.Verge : RallySurface.DeepSnow;
        float lat = p.D / p.Half;
        var zones = Data.SurfaceZones;
        for (int i = zones.Length - 1; i >= 0; i--)
        {
            var z = zones[i];
            if (p.U >= z.U0 && p.U <= z.U1 && lat >= z.LatMin && lat <= z.LatMax) return z.Surface;
        }
        return Data.Sections[p.Section].Surface;
    }

    /// <summary>Lateral limits (negative left, positive right) of what a kart centre may reach: the wall position, or ±infinity for an open side.</summary>
    public (float Left, float Right) WallLimits(in TrackPos p)
    {
        var s = Data.Sections[p.Section];
        float l = s.LeftEdge switch { RallyEdge.Wall => -p.Half, RallyEdge.Shoulder => -(p.Half + s.ShoulderWidth), _ => float.NegativeInfinity };
        float r = s.RightEdge switch { RallyEdge.Wall => p.Half, RallyEdge.Shoulder => p.Half + s.ShoulderWidth, _ => float.PositiveInfinity };
        return (l, r);
    }

    /// <summary>Distance from the centreline (m) where the verge of section <paramref name="section"/> ends, at a road half width of
    /// <paramref name="half"/>: the section's <c>vergeLimit</c> or the track's <c>vergeMaxDistance</c>, and never less than the road edge plus <see cref="RallyVerge.MinWidth"/>.</summary>
    public float VergeLimit(int section, float half) =>
        MathF.Max(Data.Sections[section].VergeLimit ?? Data.VergeMaxDistance, half + RallyVerge.MinWidth);

    /// <summary>Lateral extent (m from the centreline, left negative) of the drivable ground on both sides: the road edge for a wall, the
    /// verge limit for a verge, -/+infinity for an open edge. Meant for the renderers.</summary>
    public (float Left, float Right) GroundExtent(in TrackPos p)
    {
        var s = Data.Sections[p.Section];
        int sectionIx = p.Section; float half = p.Half;
        float V(RallyEdge e, float sign) => e switch
        {
            RallyEdge.Verge => sign * VergeLimit(sectionIx, half),
            RallyEdge.Wall => sign * half,
            RallyEdge.Shoulder => sign * (half + s.ShoulderWidth),
            _ => sign * float.PositiveInfinity,
        };
        return (V(s.LeftEdge, -1f), V(s.RightEdge, 1f));
    }

    /// <summary>Whether there is ground at the position (not in a gap, not beyond an open edge, not past the end of a verge).</summary>
    public bool HasGround(in TrackPos p)
    {
        foreach (var g in Data.Gaps) if (p.U > g.U0 && p.U < g.U1) return false;
        var s = Data.Sections[p.Section];
        if (p.D > p.Half + 0.8f && s.RightEdge == RallyEdge.Open) return false;
        if (p.D < -(p.Half + 0.8f) && s.LeftEdge == RallyEdge.Open) return false;
        if (p.D > p.Half && s.RightEdge == RallyEdge.Verge && p.D > VergeLimit(p.Section, p.Half)) return false;
        if (p.D < -p.Half && s.LeftEdge == RallyEdge.Verge && -p.D > VergeLimit(p.Section, p.Half)) return false;
        return true;
    }

    /// <summary>Centreline curvature (1/m, + = turning right) of sample k.</summary>
    public float CurvatureAt(int k) => _curv[k];

    public int SectionAt(int k) => _section[k];

    /// <summary>Ground height under the position (valid when <see cref="HasGround"/>).</summary>
    public float GroundHeight(in TrackPos p)
    {
        int a = p.Seg, b = (a + 1) % Count;
        float y = Y[a] + (Y[b] - Y[a]) * p.T;
        float bank = Bank[a] + (Bank[b] - Bank[a]) * p.T;
        float ramp = RampAt(p.U, p.S, out _);
        float d = Math.Clamp(p.D, -p.Half - 8f, p.Half + 8f);
        return y + bank * d + ramp;
    }

    private float RampAt(float u, float s, out float slope)
    {
        var rs = Data.Ramps;
        for (int i = 0; i < rs.Length; i++)
            if (u >= rs[i].U0 && u <= rs[i].U1) { slope = _rampTan[i]; return _rampTan[i] * (s - _rampS0[i]); }
        slope = 0f;
        return 0f;
    }

    /// <summary>Height of the centreline (no ramp) at arc length <paramref name="s"/>, used as the reference for "fell".</summary>
    public float BaseHeight(in TrackPos p)
    {
        int a = p.Seg, b = (a + 1) % Count;
        return Y[a] + (Y[b] - Y[a]) * p.T;
    }

    /// <summary>Slope of the ground along the direction of travel (rise over run).</summary>
    public float Slope(in TrackPos p)
    {
        int a = p.Seg, b = (a + 1) % Count;
        RampAt(p.U, p.S, out float rs);
        return (Y[b] - Y[a]) / (Length / Count) + rs;
    }

    /// <summary>Centre line position, height, tangent and edges at arc length s plus lateral offset d (m, + right).</summary>
    public TrackPlace PositionAt(float s, float d)
    {
        s = WrapS(s);
        int a = Math.Min(Count - 1, (int)(s / (Length / Count))), b = (a + 1) % Count;
        float sb = b == 0 ? Length : S[b];
        float t = Math.Clamp((s - S[a]) / (sb - S[a]), 0f, 1f);
        float cx = X[a] + (X[b] - X[a]) * t, cz = Z[a] + (Z[b] - Z[a]) * t;
        float tx = Tx[a] + (Tx[b] - Tx[a]) * t, tz = Tz[a] + (Tz[b] - Tz[a]) * t;
        float tl = MathF.Sqrt(tx * tx + tz * tz); tx /= tl; tz /= tl;
        var res = new TrackPlace
        {
            X = cx - tz * d, Z = cz + tx * d, Tx = tx, Tz = tz,
            Half = Half[a] + (Half[b] - Half[a]) * t,
            Curvature = _curv[a] + (_curv[b] - _curv[a]) * t,
            HasGround = true,
        };
        var sec = Data.Sections[_section[a]];
        res.LeftEdge = sec.LeftEdge; res.RightEdge = sec.RightEdge;
        float bank = Bank[a] + (Bank[b] - Bank[a]) * t;
        float uu = U[a] + ((b == 0 ? Data.Points.Length : U[b]) - U[a]) * t;
        float ramp = RampAt(uu, s, out _);
        res.HasGround = HasGroundAtU(uu);
        res.Y = Y[a] + (Y[b] - Y[a]) * t + bank * d + ramp;
        return res;
    }

    /// <summary>Grid slot 0 = pole. Returns arc length and lateral offset (m).</summary>
    public (float S, float D) GridSlot(int slot)
    {
        var g = Data.Grid;
        int row = slot / g.Columns, col = slot % g.Columns;
        float lat = (col - (g.Columns - 1) / 2f) * g.ColumnSpacing;
        float stagger = (col % 2 == 1) ? g.RowSpacing * 0.5f : 0f;
        float back = g.FirstRowGap + row * g.RowSpacing + stagger;
        return (WrapS(StartS - back), lat);
    }

    /// <summary>Respawn position (arc length and lateral m) for a kart whose progress is <paramref name="rel"/> metres past the start line.</summary>
    public (float S, float D) RespawnFor(float rel)
    {
        int best = -1;
        for (int i = 0; i < RespawnRel.Length; i++) if (RespawnRel[i] <= rel) best = i;
        if (best < 0) return (StartS, 0f);
        var p = PositionAt(RespawnS[best], 0);
        return (RespawnS[best], RespawnLat[best] * p.Half);
    }

    public float RespawnRelFor(float rel)
    {
        int best = -1;
        for (int i = 0; i < RespawnRel.Length; i++) if (RespawnRel[i] <= rel) best = i;
        return best < 0 ? 0f : RespawnRel[best];
    }

    // ---------------- racing line and speed profiles (bots) ----------------

    private void EnsureLine()
    {
        if (_lineD != null) return;
        int M = Count;
        var lo = new float[M]; var hi = new float[M]; var lck = new float[M];
        for (int k = 0; k < M; k++)
        {
            var sec = Data.Sections[_section[k]];
            float mr = sec.RightEdge == RallyEdge.Open ? 4.8f : 2.6f, ml = sec.LeftEdge == RallyEdge.Open ? 4.8f : 2.6f;
            lo[k] = -(Half[k] - ml); hi[k] = Half[k] - mr;
            if (lo[k] > hi[k]) lo[k] = hi[k] = 0;
        }
        // jumps (ramp, gap, landing) must be taken straight
        var jump = new bool[M];
        for (int k = 0; k < M; k++)
            if (_ramp[k] > 0 || _noGround[k])
                for (int j = -6; j <= 8; j++) jump[(k + j + M) % M] = true;
        for (int k = 0; k < M; k++) if (jump[k]) { lo[k] = 0; hi[k] = 0; }
        var d = new float[M];
        var px = new float[M]; var pz = new float[M];
        for (int it = 0; it < 4000; it++)
        {
            for (int k = 0; k < M; k++)
            {
                int a = (k - 1 + M) % M, b = (k + 1) % M;
                float ax = X[a] - Tz[a] * d[a], az = Z[a] + Tx[a] * d[a];
                float bx = X[b] - Tz[b] * d[b], bz = Z[b] + Tx[b] * d[b];
                float mx = (ax + bx) * 0.5f - X[k], mz = (az + bz) * 0.5f - Z[k];
                float target = mx * -Tz[k] + mz * Tx[k];
                d[k] = Math.Clamp(d[k] + (target - d[k]) * 1.7f, lo[k], hi[k]);
            }
        }
        // turn the offsets into a path and measure its curvature
        for (int k = 0; k < M; k++) { px[k] = X[k] - Tz[k] * d[k]; pz[k] = Z[k] + Tx[k] * d[k]; }
        var curv = new float[M];
        for (int k = 0; k < M; k++)
        {
            int a = (k - 2 + M) % M, b = (k + 2) % M, c = (k - 1 + M) % M, e = (k + 1) % M;
            float h0 = MathF.Atan2(px[k] - px[a], -(pz[k] - pz[a])), h1 = MathF.Atan2(px[b] - px[k], -(pz[b] - pz[k]));
            float len = (Dist2(px[a], pz[a], px[k], pz[k]) + Dist2(px[k], pz[k], px[b], pz[b])) * 0.5f;
            curv[k] = Wrap(h1 - h0) / MathF.Max(len, 0.5f);
            _ = c; _ = e;
        }
        // smooth a little
        var sm = new float[M];
        for (int k = 0; k < M; k++) { float acc = 0; for (int j = -2; j <= 2; j++) acc += curv[(k + j + M) % M]; sm[k] = acc / 5f; }
        _lineD = d; _lineCurv = sm; _lineLock = lck;
    }

    private static float Dist2(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>Lateral offset (m, + right) of the racing line at arc length s.</summary>
    public float LineOffset(float s)
    {
        EnsureLine();
        float f = WrapS(s) / (Length / Count);
        int a = (int)f % Count, b = (a + 1) % Count; float t = f - MathF.Floor(f);
        return _lineD![a] + (_lineD[b] - _lineD[a]) * t;
    }

    /// <summary>Signed curvature (1/m, + right) of the racing line at s.</summary>
    public float LineCurvature(float s)
    {
        EnsureLine();
        float f = WrapS(s) / (Length / Count);
        int a = (int)f % Count, b = (a + 1) % Count; float t = f - MathF.Floor(f);
        return _lineCurv![a] + (_lineCurv[b] - _lineCurv[a]) * t;
    }

    /// <summary>World position of the racing line at s.</summary>
    public (float X, float Z) LinePoint(float s)
    {
        var p = PositionAt(s, LineOffset(s));
        return (p.X, p.Z);
    }

    /// <summary>
    /// Target speed (m/s) along the racing line for every sample: corner speed from the line's curvature and the
    /// surface grip, limited by braking and acceleration reach. aLat = usable lateral acceleration (m/s²).
    /// </summary>
    public float[] SpeedProfile(float aLat, float vTop, float aBrake = 16f, float aAccel = 7f)
    {
        var key = ((int)MathF.Round(aLat * 10), (int)MathF.Round(vTop * 10), (int)MathF.Round(aBrake), (int)MathF.Round(aAccel));
        lock (_profiles)
        {
            if (_profiles.TryGetValue(key, out var cached)) return cached;
            EnsureLine();
            int M = Count; float ds = Length / M;
            var v = new float[M];
            for (int k = 0; k < M; k++)
            {
                var tp = Project(X[k] - Tz[k] * _lineD![k], Z[k] + Tx[k] * _lineD[k], k);
                float grip = SurfaceGrip(SurfaceAt(tp));
                float kap = MathF.Abs(_lineCurv![k]);
                float vc = kap < 1e-4f ? vTop : MathF.Sqrt(aLat * grip / kap);
                var sec = Data.Sections[_section[k]];
                if (sec.RightEdge == RallyEdge.Open || sec.LeftEdge == RallyEdge.Open) vc *= 0.9f;
                v[k] = MathF.Min(vTop * SurfaceCap(SurfaceAt(tp)), vc);
            }
            for (int round = 0; round < 3; round++)
            {
                for (int k = M * 2; k >= 0; k--)
                {
                    int i = k % M, j = (k + 1) % M;
                    v[i] = MathF.Min(v[i], MathF.Sqrt(v[j] * v[j] + 2 * aBrake * ds));
                }
                for (int k = 0; k < M * 2; k++)
                {
                    int i = k % M, j = (k + 1) % M;
                    v[j] = MathF.Min(v[j], MathF.Sqrt(v[i] * v[i] + 2 * aAccel * ds));
                }
            }
            _profiles[key] = v;
            return v;
        }
    }

    public float ProfileAt(float[] profile, float s)
    {
        float f = WrapS(s) / (Length / Count);
        int a = (int)f % Count, b = (a + 1) % Count; float t = f - MathF.Floor(f);
        return profile[a] + (profile[b] - profile[a]) * t;
    }

    // surface physics (shared with the simulation)
    public static float SurfaceGrip(RallySurface s) => s switch
    {
        RallySurface.Road => 1f, RallySurface.Snow => 0.72f, RallySurface.DeepSnow => 0.62f,
        RallySurface.Ice => 0.28f, RallySurface.Icing => 0.4f, RallySurface.Boost => 1f, RallySurface.Verge => RallyVerge.Grip, _ => 1f,
    };

    public static float SurfaceCap(RallySurface s) => s switch
    {
        RallySurface.Snow => 0.8f, RallySurface.DeepSnow => 0.5f, RallySurface.Icing => 0.95f, RallySurface.Verge => RallyVerge.SpeedCap, _ => 1f,
    };

    public Vector2 CentrePoint(float s)
    {
        var p = PositionAt(s, 0);
        return new Vector2(p.X, p.Z);
    }
}
