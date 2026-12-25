using System.Numerics;

namespace PartyElephant.Core.Minigames;

/// <summary>Result of projecting a world position onto the centreline.</summary>
public struct TrackPos
{
    /// <summary>Sample segment index (hint for the next query).</summary>
    public int Seg;
    public float T;
    /// <summary>Arc length along the centreline (0..Length) of the piece the position was projected on.</summary>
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
/// <para>The main loop is piece 0 (a closed loop). Every shortcut of <see cref="RallyTrack.Routes"/> is a child model of its own
/// (<see cref="Routes"/>, an open spline: <see cref="IsOpen"/>) with a map from its own arc length onto the span of the main loop it replaces
/// (<see cref="MasterS"/>), so progress, checkpoints and ranking stay fair on every road.</para>
/// </summary>
public sealed class RallyTrackModel
{
    public const float SampleSpacing = 2f;
    private const int Fine = 24;
    /// <summary>Length (m) of the stretch after a fork and before a rejoin where a kart may change from one road to the other.</summary>
    public const float MouthLength = 46f;

    public RallyTrack Data { get; }
    public int Count { get; }
    /// <summary>Length of the centreline: the lap for the main loop, the route length for a shortcut.</summary>
    public float Length { get; }
    /// <summary>Arc length of the start line (0 for a shortcut).</summary>
    public float StartS { get; }
    public float GridLength { get; }
    /// <summary>The widest verge limit (m from the centreline) anywhere on the track (without the land beyond it, <see cref="RallyLand"/>, which lies clear of every other road).</summary>
    public float MaxVerge { get; }

    /// <summary>True for a shortcut: an open spline from its first to its last point.</summary>
    public bool IsOpen { get; }
    public RallyTrackModel? Parent { get; }
    public RallyRoute? Route { get; }
    /// <summary>0 = the main loop, 1.. = the shortcuts in file order.</summary>
    public int PieceIndex { get; }
    /// <summary>All pieces (shared by the main model and its shortcuts); index 0 is the main loop.</summary>
    public RallyTrackModel[] Pieces { get; private set; }
    public IEnumerable<RallyTrackModel> Routes => Pieces.Skip(1);
    public string RouteId => Route?.Id ?? "";
    /// <summary>Shortcut: main-loop arc length where it leaves and where it rejoins, and the metres past the start line of the fork.</summary>
    public float FromS { get; }
    public float ToS { get; }
    public float FromRel { get; }
    /// <summary>The elements on this piece.</summary>
    public RallyElementRt[] Elements { get; }
    private readonly RallyElementRt[] _timed;
    private readonly float _ds;

    // sample table
    public readonly float[] X, Y, Z, Tx, Tz, Half, Bank, S, U;
    private readonly float[] _ramp;
    private readonly bool[] _noGround;
    private readonly float[] _rampS0, _rampTan;
    private readonly int[] _section;
    private readonly float[] _curv;      // centreline curvature, + = turning right

    // checkpoints and respawns, as arc length ahead of the start line (for a shortcut: the equivalent progress on the main loop)
    public readonly float[] CheckpointRel;
    public readonly float[] RespawnRel, RespawnLat;
    public readonly float[] RespawnS;

    // the land beyond the verge of every piece (RallyLand; lazy, on the main model)
    private readonly Lazy<(RallyLand.Side Left, RallyLand.Side Right)[]>? _land;
    private RallyLand.Side LandSide(bool right) { var l = Pieces[0]._land!.Value[PieceIndex]; return right ? l.Right : l.Left; }

    // racing line (lazy)
    private float[]? _lineD, _lineCurv, _lineLock, _lineLo, _lineHi, _lineFree;
    private readonly Dictionary<(int, int, int, int), float[]> _profiles = new();

    public RallyTrackModel(RallyTrack track) : this(track, null, null, 0) { }

    private RallyTrackModel(RallyTrack track, RallyTrackModel? parent, RallyRoute? route, int pieceIndex)
    {
        Data = track; Parent = parent; Route = route; PieceIndex = pieceIndex;
        Pieces = [this];
        var pts = track.Points;
        int n = pts.Length;
        bool open = track.Open;
        IsOpen = open;
        int nseg = open ? n - 1 : n;

        // fine centreline: chord-scaled Hermite (cardinal) for x/z, gap-aware Hermite for y
        var gapSeg = new bool[n];
        foreach (var g in track.Gaps)
            for (int i = (int)MathF.Round(g.U0); i < (int)MathF.Round(g.U1); i++) gapSeg[i % n] = true;
        int F = nseg * Fine;
        var fx = new float[F + 1]; var fz = new float[F + 1]; var fy = new float[F + 1];
        var fw = new float[F + 1]; var fb = new float[F + 1]; var fu = new float[F + 1]; var fs = new float[F + 1];
        for (int i = 0; i < nseg; i++)
        {
            int i0 = open ? Math.Max(i - 1, 0) : (i - 1 + n) % n, i1 = i, i2 = open ? i + 1 : (i + 1) % n, i3 = open ? Math.Min(i + 2, n - 1) : (i + 2) % n;
            var p0 = pts[i0]; var p1 = pts[i1]; var p2 = pts[i2]; var p3 = pts[i3];
            float c = Dist(p1, p2);
            var d1 = Dir(p0, p2); var d2 = Dir(p1, p3);
            // vertical tangents (per unit u); one-sided next to a gap (and at the ends of an open road) so the road does not overshoot
            float m1 = gapSeg[i1] ? 0f : (gapSeg[i0] || i0 == i1) ? p2.Y - p1.Y : (p2.Y - p0.Y) * 0.5f;
            float m2 = gapSeg[i1] ? 0f : (gapSeg[i2] || i3 == i2) ? p2.Y - p1.Y : (p3.Y - p1.Y) * 0.5f;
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
        if (open)
        {
            var pl = pts[n - 1];
            fx[F] = pl.X; fz[F] = pl.Z; fy[F] = pl.Y; fw[F] = pl.W; fb[F] = pl.Bank; fu[F] = n - 1;
        }
        else { fx[F] = fx[0]; fz[F] = fz[0]; fy[F] = fy[0]; fw[F] = fw[0]; fb[F] = fb[0]; fu[F] = n; }
        for (int q = 1; q <= F; q++)
            fs[q] = fs[q - 1] + MathF.Sqrt((fx[q] - fx[q - 1]) * (fx[q] - fx[q - 1]) + (fz[q] - fz[q - 1]) * (fz[q] - fz[q - 1]));
        float L = fs[F];
        int M = Math.Max(8, (int)MathF.Round(L / SampleSpacing));
        float ds = L / M;
        _ds = ds;
        int C = open ? M + 1 : M;
        Count = C; Length = L;
        X = new float[C]; Y = new float[C]; Z = new float[C]; Tx = new float[C]; Tz = new float[C];
        Half = new float[C]; Bank = new float[C]; S = new float[C]; U = new float[C];
        int fi = 0;
        for (int k = 0; k < C; k++)
        {
            float s = k * ds;
            while (fi < F - 1 && fs[fi + 1] < s) fi++;
            float span = fs[fi + 1] - fs[fi];
            float t = span > 1e-6f ? Math.Clamp((s - fs[fi]) / span, 0f, 1f) : 0f;
            X[k] = fx[fi] + (fx[fi + 1] - fx[fi]) * t; Z[k] = fz[fi] + (fz[fi + 1] - fz[fi]) * t;
            Y[k] = fy[fi] + (fy[fi + 1] - fy[fi]) * t;
            Half[k] = (fw[fi] + (fw[fi + 1] - fw[fi]) * t) * 0.5f;
            Bank[k] = MathF.Tan(fb[fi] + (fb[fi + 1] - fb[fi]) * t);
            U[k] = fu[fi] + (fu[fi + 1] - fu[fi]) * t;
            S[k] = s;
        }
        for (int k = 0; k < C; k++)
        {
            int a = Pv(k), b = Nx(k);
            float dx = X[b] - X[a], dz = Z[b] - Z[a];
            float l = MathF.Sqrt(dx * dx + dz * dz);
            Tx[k] = dx / l; Tz[k] = dz / l;
        }
        _curv = new float[C];
        for (int k = 0; k < C; k++)
        {
            int a = open ? Math.Max(k - 2, 0) : (k - 2 + C) % C, b = open ? Math.Min(k + 2, C - 1) : (k + 2) % C;
            float h0 = MathF.Atan2(Tx[a], -Tz[a]), h1 = MathF.Atan2(Tx[b], -Tz[b]);
            float span = open ? MathF.Max(b - a, 1) * ds : 4 * ds;
            _curv[k] = Wrap(h1 - h0) / span;
        }

        // sections, ramps, gaps
        _section = new int[C]; _ramp = new float[C]; _noGround = new bool[C];
        for (int k = 0; k < C; k++)
        {
            int si = track.Sections.Length - 1;
            for (int j = 0; j < track.Sections.Length; j++) if (U[k] < track.Sections[j].U1) { si = j; break; }
            _section[k] = si;
            foreach (var g in track.Gaps) if (U[k] > g.U0 && U[k] < g.U1) _noGround[k] = true;
        }
        foreach (var r in track.Ramps)
        {
            float sr0 = SAtU(r.U0), tanP = MathF.Tan(r.Pitch);
            for (int k = 0; k < C; k++)
                if (U[k] >= r.U0 && U[k] <= r.U1) _ramp[k] = tanP * (S[k] - sr0);
        }
        _rampS0 = track.Ramps.Select(r => SAtU(r.U0)).ToArray(); _rampTan = track.Ramps.Select(r => MathF.Tan(r.Pitch)).ToArray();

        MaxVerge = track.Sections.Select(s => s.VergeLimit ?? track.VergeMaxDistance).Append(track.VergeMaxDistance).Max();
        if (parent is null) _land = new(() => RallyLand.Bake(this), LazyThreadSafetyMode.ExecutionAndPublication);
        StartS = SAtU(track.StartU);
        int rows = (36 + track.Grid.Columns - 1) / track.Grid.Columns;
        GridLength = track.Grid.FirstRowGap + rows * track.Grid.RowSpacing;

        if (parent is null)
        {
            CheckpointRel = track.Checkpoints.Select(c => RelToStart(SAtU(c.U))).OrderBy(x => x).ToArray();
            var rs = track.Respawns.Select(r => (Rel: RelToStart(SAtU(r.U)), r.Lateral, S: SAtU(r.U))).OrderBy(x => x.Rel).ToArray();
            RespawnRel = rs.Select(x => x.Rel).ToArray(); RespawnLat = rs.Select(x => x.Lateral).ToArray(); RespawnS = rs.Select(x => x.S).ToArray();
        }
        else
        {
            FromS = parent.SAtU(route!.FromU); ToS = parent.SAtU(route.ToU);
            FromRel = parent.RelToStart(FromS);
            CheckpointRel = track.Checkpoints.Select(c => MasterRel(SAtU(c.U))).OrderBy(x => x).ToArray();
            var rs = track.Respawns.Select(r => (Rel: MasterRel(SAtU(r.U)), r.Lateral, S: SAtU(r.U))).OrderBy(x => x.Rel).ToArray();
            RespawnRel = rs.Select(x => x.Rel).ToArray(); RespawnLat = rs.Select(x => x.Lateral).ToArray(); RespawnS = rs.Select(x => x.S).ToArray();
        }

        // elements of this piece
        var elems = new List<RallyElementRt>();
        for (int i = 0; i < track.Elements.Length; i++)
        {
            var e = track.Elements[i];
            if (e.Route != RouteId || !RallyElementKinds.ByName.ContainsKey(e.Kind)) continue;
            elems.Add(RallyElementRt.Build(this, e, i));
        }
        Elements = elems.ToArray();
        _timed = Elements.Where(e => RallyElementKinds.IsTimedGround(e.Kind)).ToArray();

        // shortcuts are children of the main model
        if (parent is null && track.Routes.Length > 0)
        {
            var list = new RallyTrackModel[track.Routes.Length + 1];
            list[0] = this;
            for (int i = 0; i < track.Routes.Length; i++)
            {
                var r = track.Routes[i];
                var synth = new RallyTrack
                {
                    Id = track.Id + "/" + r.Id, Open = true, Points = r.Points, Sections = r.Sections, SurfaceZones = r.SurfaceZones, Ramps = r.Ramps, Gaps = r.Gaps,
                    Checkpoints = r.Checkpoints, Respawns = r.Respawns, ItemBoxes = r.ItemBoxes, Elements = track.Elements, Grid = track.Grid,
                    VergeMaxDistance = track.VergeMaxDistance,
                };
                list[i + 1] = new RallyTrackModel(synth, this, r, i + 1);
            }
            foreach (var p in list) p.Pieces = list;
        }
    }

    private int Nx(int k) => IsOpen ? Math.Min(k + 1, Count - 1) : (k + 1) % Count;
    private int Pv(int k) => IsOpen ? Math.Max(k - 1, 0) : (k - 1 + Count) % Count;
    private int Ix(int k) => IsOpen ? Math.Clamp(k, 0, Count - 1) : ((k % Count) + Count) % Count;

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

    public float WrapS(float s)
    {
        if (IsOpen) return Math.Clamp(s, 0f, Length);
        s %= Length; return s < 0 ? s + Length : s;
    }

    /// <summary>Arc length ahead of the start line (0..Length).</summary>
    public float RelToStart(float s) => WrapS(s - StartS);

    /// <summary>Shortcut: arc length on this road to the equivalent arc length on the main loop (the span it replaces, stretched evenly). Main loop: identity.</summary>
    public float MasterS(float s) => Parent is null ? s : FromS + Math.Clamp(s / Length, 0f, 1f) * (ToS - FromS);

    /// <summary>Main-loop arc length of a point on <paramref name="piece"/> (the road the kart is on: 0 = this loop, a shortcut = projected onto that
    /// shortcut and mapped with <see cref="MasterS"/>), wrapped to 0..Length. For the race order on the TV: projected onto the main loop, a kart on a
    /// shortcut jumped to whatever main-loop stretch lay nearest.</summary>
    public float ProgressS(RallyTrackModel piece, float x, float z, float y = float.NaN)
    {
        if (piece.Parent is null || piece.Length <= 1f) return Project(x, z, -1, y).S;
        return WrapS(piece.MasterS(piece.Project(x, z, -1, y).S));
    }

    /// <summary>Inverse of <see cref="MasterS"/> (clamped to this road).</summary>
    public float LocalS(float masterS) => Parent is null ? masterS : Math.Clamp((masterS - FromS) / MathF.Max(ToS - FromS, 1e-3f), 0f, 1f) * Length;

    /// <summary>Metres past the start line on the main loop that correspond to arc length <paramref name="s"/> of this road.</summary>
    public float MasterRel(float s) => Parent is null ? RelToStart(s) : FromRel + Math.Clamp(s / Length, 0f, 1f) * (ToS - FromS);

    /// <summary>Arc length at control-point position u.</summary>
    public float SAtU(float u)
    {
        u = Math.Clamp(u, 0, IsOpen ? Data.Points.Length - 1 : Data.Points.Length);
        if (u >= U[^1])
        {
            float span = (IsOpen ? Data.Points.Length - 1 : Data.Points.Length) - U[^1];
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

    /// <summary>Nearest point on the centreline. <paramref name="hint"/> = previous Seg (fast local search), or -1. <paramref name="y"/>: when
    /// finite and there is no usable hint, stretches of road more than 3.5 m above or below it are avoided (roads crossing at different heights).</summary>
    public TrackPos Project(float x, float z, int hint = -1, float y = float.NaN)
    {
        TrackPos best = default;
        if (hint >= 0)
        {
            best = Search(x, z, hint - 3, 14);
            if (best.Dist <= MathF.Max(best.Half + 14f, MaxVerge + RallyLand.Width + 2f)) return best;
        }
        // global search on a coarse grid, then refine
        bool useY = float.IsFinite(y);
        int bestK = 0; float bd = float.MaxValue;
        for (int k = 0; k < Count; k += 3)
        {
            float dx = X[k] - x, dz = Z[k] - z, d = dx * dx + dz * dz;
            if (useY) { float dy = MathF.Abs(Y[k] - y); if (dy > 3.5f) d += 4000f + dy * dy; }
            if (d < bd) { bd = d; bestK = k; }
        }
        return Search(x, z, bestK - 6, 14);
    }

    private TrackPos Search(float x, float z, int from, int count)
    {
        float bd = float.MaxValue; int bk = 0; float bt = 0;
        for (int c = 0; c < count; c++)
        {
            int k = IsOpen ? Math.Clamp(from + c, 0, Count - 2) : ((from + c) % Count + Count) % Count, k2 = Nx(k);
            float ax = X[k], az = Z[k], bx = X[k2] - ax, bz = Z[k2] - az;
            float l2 = bx * bx + bz * bz;
            float t = l2 > 1e-9f ? Math.Clamp(((x - ax) * bx + (z - az) * bz) / l2, 0f, 1f) : 0f;
            float px = ax + bx * t - x, pz = az + bz * t - z, d = px * px + pz * pz;
            if (d < bd) { bd = d; bk = k; bt = t; }
        }
        // The inverse of PositionAt (centre point plus d along the normal of the interpolated tangent), so S, T and D are continuous at any
        // lateral offset: a polyline projection jumps (inside a bend) or stalls (outside it) at every sample when d != 0, and the ground
        // height read with them made a grounded kart's height jitter by centimetres every couple of metres on a hill (docs/RALLY.md).
        // The segment owns the point when f(0) = (P - A).T_A >= 0 >= f(1) = (P - B).T_B; f(t) = (P - C(t)).T(t) is solved on it.
        float f0 = 0f, b = -1f, a2 = 0f;
        for (int it = 0; it < 4; it++)
        {
            int kb = Nx(bk);
            float ex = X[kb] - X[bk], ez = Z[kb] - Z[bk], wx = x - X[bk], wz = z - Z[bk], gx = Tx[kb] - Tx[bk], gz = Tz[kb] - Tz[bk];
            f0 = wx * Tx[bk] + wz * Tz[bk];
            float f1 = (x - X[kb]) * Tx[kb] + (z - Z[kb]) * Tz[kb];
            bool canPrev = IsOpen ? bk > 0 : true, canNext = IsOpen ? bk < Count - 2 : true;
            if (f0 < 0f && canPrev && it < 3) { bk = Pv(bk); continue; }
            if (f1 > 0f && canNext && it < 3) { bk = Nx(bk); continue; }
            b = wx * gx + wz * gz - (ex * Tx[bk] + ez * Tz[bk]);
            a2 = -(ex * gx + ez * gz);
            break;
        }
        float disc = MathF.Max(0f, b * b - 4f * a2 * f0), den = -b + MathF.Sqrt(disc);
        bt = den > 1e-9f ? Math.Clamp(2f * f0 / den, 0f, 1f) : (f0 > 0f ? 1f : 0f);
        int k1 = Nx(bk);
        var p = new TrackPos { Seg = bk, T = bt };
        float sx = Tx[bk] + (Tx[k1] - Tx[bk]) * bt, sz = Tz[bk] + (Tz[k1] - Tz[bk]) * bt, sl = MathF.Sqrt(sx * sx + sz * sz);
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
        if (a > p.Half)
        {
            if (EdgeAt(p, p.D > 0) != RallyEdge.Verge) return RallySurface.DeepSnow;
            return a > VergeLimit(p.Section, p.Half) && LandSide(p.D > 0).Ice[p.Seg] ? RallySurface.Ice : RallySurface.Verge;      // the ice past a frozen shore
        }
        float lat = p.D / p.Half;
        var zones = Data.SurfaceZones;
        for (int i = zones.Length - 1; i >= 0; i--)
        {
            var z = zones[i];
            if (p.U >= z.U0 && p.U <= z.U1 && lat >= z.LatMin && lat <= z.LatMax) return z.Surface;
        }
        var sf = Data.Sections[p.Section].Surface;
        // a shortcut's trail starts past its mouths: where it lies on top of the main road the ground is the road's asphalt, so the surface
        // does not depend on which of the two pieces a kart is counted on
        if (sf == RallySurface.Trail && IsOpen && (p.S < MouthLength || p.S > Length - MouthLength)) return RallySurface.Road;
        return sf;
    }

    /// <summary>Lateral limits (negative left, positive right) of what a kart centre may reach: the wall position, or ±infinity for an open side.</summary>
    public (float Left, float Right) WallLimits(in TrackPos p)
    {
        var s = Data.Sections[p.Section];
        float l = s.LeftEdge switch { RallyEdge.Wall => -p.Half, RallyEdge.Shoulder => -(p.Half + s.ShoulderWidth), RallyEdge.Verge => -BankFace(p, false), _ => float.NegativeInfinity };
        float r = s.RightEdge switch { RallyEdge.Wall => p.Half, RallyEdge.Shoulder => p.Half + s.ShoulderWidth, RallyEdge.Verge => BankFace(p, true), _ => float.PositiveInfinity };
        return (l, r);
    }

    /// <summary>The face of the snow bank at the end of the land beside the position (m from the centreline), or infinity: no bank, the kart is not near
    /// it, or it is already well past it (a kart from another road is not pulled through).</summary>
    private float BankFace(in TrackPos p, bool right)
    {
        float d = right ? p.D : -p.D;
        if (d <= p.Half || !LandSide(right).Bank[p.Seg]) return float.PositiveInfinity;
        foreach (var g in Data.Gaps) if (p.U > g.U0 && p.U < g.U1) return float.PositiveInfinity;
        float face = GroundLimit(p, right) - RallyLand.BankInset;
        return d > face + RallyLand.BankThickness ? float.PositiveInfinity : face;
    }

    /// <summary>Distance from the centreline (m) where the verge of section <paramref name="section"/> ends, at a road half width of
    /// <paramref name="half"/>: the section's <c>vergeLimit</c> or the track's <c>vergeMaxDistance</c>, and never less than the road edge plus <see cref="RallyVerge.MinWidth"/>.</summary>
    public float VergeLimit(int section, float half) =>
        MathF.Max(Data.Sections[section].VergeLimit ?? Data.VergeMaxDistance, half + RallyVerge.MinWidth);

    /// <summary>Metres of land (<see cref="RallyLand"/>) past the verge limit at sample <paramref name="k"/> on side <paramref name="sgn"/> (-1 left, 1 right).</summary>
    public float LandAt(int k, int sgn) => LandSide(sgn > 0).Land[Ix(k)];
    /// <summary>A snow bank ends the ground of the stretch from sample <paramref name="k"/> on side <paramref name="sgn"/> (<see cref="RallyLand"/>).</summary>
    public bool BankAt(int k, int sgn) => LandSide(sgn > 0).Bank[Ix(k)];
    /// <summary>The bank of <see cref="BankAt"/> is drawn (not one that is another deck's side, <see cref="RallyLand.Side.Hidden"/>).</summary>
    public bool BankDrawnAt(int k, int sgn) => BankAt(k, sgn) && !LandSide(sgn > 0).Hidden[Ix(k)];
    /// <summary>The land past the verge at sample <paramref name="k"/> on side <paramref name="sgn"/> is ice (a frozen shore).</summary>
    public bool IceAt(int k, int sgn) => LandSide(sgn > 0).Ice[Ix(k)];

    /// <summary><see cref="LandAt"/> at arc length <paramref name="s"/> (interpolated between the samples, as <see cref="PositionAt"/>).</summary>
    public float LandAtS(float s, int sgn)
    {
        s = WrapS(s);
        int a = Math.Min(IsOpen ? Count - 2 : Count - 1, (int)(s / _ds)), b = Nx(a);
        float sb = b == 0 ? Length : S[b];
        float t = Math.Clamp((s - S[a]) / (sb - S[a]), 0f, 1f);
        float la = LandAt(a, sgn), lb = LandAt(b, sgn);
        return la + (lb - la) * t;
    }

    /// <summary>Where the drivable ground beside a verge ends at sample <paramref name="k"/> on side <paramref name="sgn"/>: the verge limit plus the land.
    /// The renderers draw the verge strip to here.</summary>
    public float GroundLimitAt(int k, int sgn) => VergeLimit(_section[Ix(k)], Half[Ix(k)]) + LandAt(k, sgn);

    /// <summary>Where the drivable ground beside a verge ends at the position (m from the centreline) on the right or the left: the verge limit plus
    /// the land, interpolated between the samples. Past it the kart is out of bounds (<see cref="OutOfBounds"/>).</summary>
    public float GroundLimit(in TrackPos p, bool right)
    {
        var l = LandSide(right).Land;
        float a = l[p.Seg], b = l[Nx(p.Seg)];
        return VergeLimit(p.Section, p.Half) + a + (b - a) * p.T;
    }

    /// <summary>True when the position is past the end of the drivable ground beside a verge (the verge and the land beyond it): out of bounds.
    /// A kart that drives (or comes down) there is picked up and put back on the road at once; it does not fall through the snow. A gap, an
    /// open edge or an open trapdoor is a real drop, not this.</summary>
    public bool OutOfBounds(in TrackPos p)
    {
        foreach (var g in Data.Gaps) if (p.U > g.U0 && p.U < g.U1) return false;
        if (MathF.Abs(p.D) <= p.Half) return false;
        bool right = p.D > 0;
        if (EdgeAt(p, right) != RallyEdge.Verge) return false;
        return MathF.Abs(p.D) > GroundLimit(p, right);
    }

    /// <summary>Lateral extent (m from the centreline, left negative) of the drivable ground on both sides: the road edge for a wall, the
    /// verge limit plus the land beyond it for a verge (GroundLimit), -/+infinity for an open edge. Meant for the renderers.</summary>
    public (float Left, float Right) GroundExtent(in TrackPos p)
    {
        var s = Data.Sections[p.Section];
        float gl = GroundLimit(p, false), gr = GroundLimit(p, true), half = p.Half;
        float V(RallyEdge e, float sign) => e switch
        {
            RallyEdge.Verge => sign * (sign < 0 ? gl : gr),
            RallyEdge.Wall => sign * half,
            RallyEdge.Shoulder => sign * (half + s.ShoulderWidth),
            _ => sign * float.PositiveInfinity,
        };
        return (V(s.LeftEdge, -1f), V(s.RightEdge, 1f));
    }

    /// <summary>Whether there is ground at the position (not in a gap, not beyond an open edge, not past the end of a verge and its land: out of bounds). Static ground only; see <see cref="HasGroundAt"/> for the timed elements.</summary>
    public bool HasGround(in TrackPos p)
    {
        foreach (var g in Data.Gaps) if (p.U > g.U0 && p.U < g.U1) return false;
        var s = Data.Sections[p.Section];
        if (p.D > p.Half + 0.8f && s.RightEdge == RallyEdge.Open) return false;
        if (p.D < -(p.Half + 0.8f) && s.LeftEdge == RallyEdge.Open) return false;
        if (p.D > p.Half && s.RightEdge == RallyEdge.Verge && p.D > GroundLimit(p, true)) return false;        // past the verge and the land: out of bounds
        if (p.D < -p.Half && s.LeftEdge == RallyEdge.Verge && -p.D > GroundLimit(p, false)) return false;
        return true;
    }

    /// <summary>Ground at time <paramref name="t"/> (seconds): the static ground, plus a lowered drawbridge or a moving platform inside its gap, minus an open trapdoor.</summary>
    public bool HasGroundAt(in TrackPos p, float t)
    {
        bool g = HasGround(p);
        if (_timed.Length == 0) return g;
        foreach (var e in _timed)
        {
            if (p.S < e.S0 - 0.01f || p.S > e.S1 + 0.01f) continue;
            float lat = p.D / MathF.Max(p.Half, 0.01f);
            switch (e.Kind)
            {
                case RallyElementKind.Drawbridge:
                    if (!g && MathF.Abs(p.D) <= p.Half && e.DeckDown(t)) g = true;
                    break;
                case RallyElementKind.MovingPlatform:
                    if (!g && MathF.Abs(p.D) <= p.Half && MathF.Abs(p.S - e.PlatformCentre(t)) <= e.Length * 0.5f) g = true;
                    break;
                case RallyElementKind.Trapdoor:
                    if (g && lat >= e.LatMin && lat <= e.LatMax && e.TrapOpen(t)) g = false;
                    break;
            }
        }
        return g;
    }

    /// <summary>Velocity (m/s, along the road) of the moving platform under the position, 0 when there is none.</summary>
    public float PlatformVelocityAt(in TrackPos p, float t)
    {
        foreach (var e in _timed)
            if (e.Kind == RallyElementKind.MovingPlatform && p.S >= e.S0 - 0.01f && p.S <= e.S1 + 0.01f && MathF.Abs(p.S - e.PlatformCentre(t)) <= e.Length * 0.5f)
                return e.PlatformVelocity(t);
        return 0f;
    }

    /// <summary>Height of the roof above the road (m) at the position, 0 = open sky.</summary>
    public float CeilingAt(in TrackPos p) => Data.Sections[p.Section].Ceiling;

    /// <summary>Centreline curvature (1/m, + = turning right) of sample k.</summary>
    public float CurvatureAt(int k) => _curv[k];

    public int SectionAt(int k) => _section[k];

    /// <summary>Ground height under the position (valid when <see cref="HasGround"/>).</summary>
    public float GroundHeight(in TrackPos p)
    {
        int a = p.Seg, b = Nx(a);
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
        int a = p.Seg, b = Nx(a);
        return Y[a] + (Y[b] - Y[a]) * p.T;
    }

    /// <summary>Slope of the ground along the direction of travel (rise over run), including the ramps.</summary>
    public float Slope(in TrackPos p)
    {
        int a = p.Seg, b = Nx(a);
        RampAt(p.U, p.S, out float rs);
        return (Y[b] - Y[a]) / _ds + rs;
    }

    /// <summary>Slope of the road itself (rise over run) without the jump ramps: the part that pulls on a kart (uphill slows, downhill speeds up).</summary>
    public float RoadSlope(in TrackPos p)
    {
        int a = p.Seg, b = Nx(a);
        return (Y[b] - Y[a]) / _ds;
    }

    /// <summary>Test hook (<c>--rally-ground-old</c>): the pre-fix drawn height, which kept banking the verge past half + 8 m while the sim ground goes flat there.</summary>
    public static bool LegacyUnclampedBank;

    /// <summary>Centre line position, height, tangent and edges at arc length s plus lateral offset d (m, + right).</summary>
    public TrackPlace PositionAt(float s, float d)
    {
        s = WrapS(s);
        int a = Math.Min(IsOpen ? Count - 2 : Count - 1, (int)(s / _ds)), b = Nx(a);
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
        // the same clamp as GroundHeight: past half + 8 m the ground is flat, so the drawn verge is exactly the surface the karts drive on
        res.Y = Y[a] + (Y[b] - Y[a]) * t + bank * (LegacyUnclampedBank ? d : Math.Clamp(d, -res.Half - 8f, res.Half + 8f)) + ramp;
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

    /// <summary>Respawn position (arc length and lateral m, on this road) for a kart whose progress is <paramref name="rel"/> metres past the start line;
    /// null when no respawn of this road lies at or before it.</summary>
    public (float S, float D)? RespawnOrNull(float rel)
    {
        int best = -1;
        for (int i = 0; i < RespawnRel.Length; i++) if (RespawnRel[i] <= rel) best = i;
        if (best < 0) return null;
        var p = PositionAt(RespawnS[best], 0);
        return (RespawnS[best], RespawnLat[best] * p.Half);
    }

    public (float S, float D) RespawnFor(float rel) => RespawnOrNull(rel) ?? (StartS, 0f);

    public float RespawnRelFor(float rel)
    {
        int best = -1;
        for (int i = 0; i < RespawnRel.Length; i++) if (RespawnRel[i] <= rel) best = i;
        return best < 0 ? 0f : RespawnRel[best];
    }

    // ---------------- racing line and speed profiles (bots) ----------------

    private void Interp(float s, out int a, out int b, out float t)
    {
        float f = WrapS(s) / _ds;
        int a0 = (int)f;
        if (IsOpen) { a = Math.Min(a0, Count - 2); b = a + 1; t = Math.Clamp(f - a, 0f, 1f); }
        else { a = a0 % Count; b = (a + 1) % Count; t = f - MathF.Floor(f); }
    }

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
                for (int j = -6; j <= 8; j++) jump[Ix(k + j)] = true;
        var forced = new bool[M];
        for (int k = 0; k < M; k++) if (jump[k]) { lo[k] = 0; hi[k] = 0; forced[k] = true; }
        // pads, rings and timed ground: aim through the middle of the element
        foreach (var e in Elements)
        {
            bool aim = e.Kind is RallyElementKind.LaunchPad or RallyElementKind.BoostRing;
            bool straight = e.Kind is RallyElementKind.MovingPlatform or RallyElementKind.Drawbridge or RallyElementKind.Trapdoor;
            if (!aim && !straight) continue;
            for (int k = 0; k < M; k++)
                if (S[k] >= e.S0 - 14f && S[k] <= e.S1 + 10f)
                { lo[k] = hi[k] = aim ? Math.Clamp(e.LatMid * Half[k], -(Half[k] - 1.5f), Half[k] - 1.5f) : 0f; forced[k] = true; }
        }
        if (IsOpen) for (int k = 0; k < M; k++) if (k < 5 || k > M - 6) { lo[k] = 0; hi[k] = 0; forced[k] = true; }
        var d = new float[M];
        var px = new float[M]; var pz = new float[M];
        for (int it = 0; it < 4000; it++)
        {
            for (int k = 0; k < M; k++)
            {
                int a = Pv(k), b = Nx(k);
                float ax = X[a] - Tz[a] * d[a], az = Z[a] + Tx[a] * d[a];
                float bx = X[b] - Tz[b] * d[b], bz = Z[b] + Tx[b] * d[b];
                float mx = (ax + bx) * 0.5f - X[k], mz = (az + bz) * 0.5f - Z[k];
                float target = mx * -Tz[k] + mz * Tx[k];
                d[k] = Math.Clamp(d[k] + (target - d[k]) * 1.7f, lo[k], hi[k]);
            }
        }
        // turn the offsets into a path and measure its curvature
        for (int k = 0; k < M; k++) { px[k] = X[k] - Tz[k] * d[k]; pz[k] = Z[k] + Tx[k] * d[k]; }
        // slippery ground (ice, icing, oil) on the racing line or anywhere across the band: a lane or a pass there slides off, so the bots keep to the line
        for (int k = 0; k < M; k++)
        {
            for (int q = 0; q <= 6 && !forced[k]; q++)
            {
                float dq = q == 6 ? d[k] : lo[k] + (hi[k] - lo[k]) * q / 5f;
                if (SurfaceAt(Project(X[k] - Tz[k] * dq, Z[k] + Tx[k] * dq, k)) is RallySurface.Ice or RallySurface.Icing or RallySurface.Oil) forced[k] = true;
            }
        }
        // how free a bot is to leave the line: 0 on and next to a forced stretch (jumps, pads, rings, timed ground, the open ends, slippery
        // ground), 1 from 48 m away
        var gap = new float[M];
        for (int k = 0; k < M; k++) gap[k] = forced[k] ? 0f : 1e6f;
        for (int round = 0; round < 2; round++)
        {
            for (int k = 0; k < M; k++) { int a = Pv(k); if (a != k) gap[k] = MathF.Min(gap[k], gap[a] + _ds); }
            for (int k = M - 1; k >= 0; k--) { int b = Nx(k); if (b != k) gap[k] = MathF.Min(gap[k], gap[b] + _ds); }
        }
        var free = new float[M];
        for (int k = 0; k < M; k++) free[k] = Math.Clamp((gap[k] - 8f) / 40f, 0f, 1f);
        var curv = new float[M];
        for (int k = 0; k < M; k++)
        {
            int a = Ix(k - 2), b = Ix(k + 2);
            float h0 = MathF.Atan2(px[k] - px[a], -(pz[k] - pz[a])), h1 = MathF.Atan2(px[b] - px[k], -(pz[b] - pz[k]));
            float len = (Dist2(px[a], pz[a], px[k], pz[k]) + Dist2(px[k], pz[k], px[b], pz[b])) * 0.5f;
            curv[k] = Wrap(h1 - h0) / MathF.Max(len, 0.5f);
        }
        // smooth a little
        var sm = new float[M];
        for (int k = 0; k < M; k++) { float acc = 0; for (int j = -2; j <= 2; j++) acc += curv[Ix(k + j)]; sm[k] = acc / 5f; }
        _lineLo = lo; _lineHi = hi; _lineFree = free;
        _lineD = d; _lineCurv = sm; _lineLock = lck;
    }

    private static float Dist2(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>Lateral offset (m, + right) of the racing line at arc length s.</summary>
    public float LineOffset(float s)
    {
        EnsureLine();
        Interp(s, out int a, out int b, out float t);
        return _lineD![a] + (_lineD[b] - _lineD[a]) * t;
    }

    /// <summary>
    /// Where a bot may put its own line at s: the lateral band (m, + right) the racing line was kept inside (clear of walls and open edges),
    /// and how free it is to leave the racing line there (0 on and near a stretch that must be driven exactly: jumps, pads, rings, timed ground; 1 elsewhere).
    /// </summary>
    public (float Lo, float Hi, float Free) LineBand(float s)
    {
        EnsureLine();
        Interp(s, out int a, out int b, out float t);
        return (_lineLo![a] + (_lineLo[b] - _lineLo[a]) * t, _lineHi![a] + (_lineHi[b] - _lineHi[a]) * t, MathF.Min(_lineFree![a], _lineFree[b]));
    }

    /// <summary>Signed curvature (1/m, + right) of the racing line at s.</summary>
    public float LineCurvature(float s)
    {
        EnsureLine();
        Interp(s, out int a, out int b, out float t);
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
    /// surface grip, limited by braking and acceleration reach (hills pull on both). aLat = usable lateral acceleration (m/s²).
    /// </summary>
    public float[] SpeedProfile(float aLat, float vTop, float aBrake = 16f, float aAccel = 7f)
    {
        // keyed on the exact inputs: a rounded key would hand one caller the profile another computed for slightly different numbers, so a race would
        // depend on which game in the process asked first (callers quantise their inputs, which keeps the cache small)
        var key = (BitConverter.SingleToInt32Bits(aLat), BitConverter.SingleToInt32Bits(vTop), BitConverter.SingleToInt32Bits(aBrake), BitConverter.SingleToInt32Bits(aAccel));
        lock (_profiles)
        {
            if (_profiles.TryGetValue(key, out var cached)) return cached;
            EnsureLine();
            int M = Count; float ds = _ds;
            var v = new float[M];
            var slope = new float[M];
            for (int k = 0; k < M; k++)
            {
                var tp = Project(X[k] - Tz[k] * _lineD![k], Z[k] + Tx[k] * _lineD[k], k);
                float grip = SurfaceGrip(SurfaceAt(tp));
                float kap = MathF.Abs(_lineCurv![k]);
                float vc = kap < 1e-4f ? vTop : MathF.Sqrt(aLat * grip / kap);
                var sec = Data.Sections[_section[k]];
                if (sec.RightEdge == RallyEdge.Open || sec.LeftEdge == RallyEdge.Open) vc *= 0.9f;
                v[k] = MathF.Min(vTop * SurfaceCap(SurfaceAt(tp)), vc);
                int kb = Nx(k), ka = Pv(k);
                slope[k] = _noGround[k] || _ramp[k] > 0 ? 0f : (Y[kb] - Y[ka]) / MathF.Max((kb - ka) * ds + (kb == ka ? 1f : 0f), 1f);
                slope[k] = Math.Clamp(slope[k], -0.45f, 0.45f);
            }
            float pull = JingleRally.Gravity * JingleRally.SlopePull;
            float AccelAt(int k) => Math.Clamp(aAccel - pull * slope[k], 2f, aAccel * 2f);
            float BrakeAt(int k) => Math.Clamp(aBrake + pull * slope[k], 6f, aBrake * 1.6f);
            if (IsOpen)
            {
                for (int round = 0; round < 3; round++)
                {
                    for (int k = M - 2; k >= 0; k--) v[k] = MathF.Min(v[k], MathF.Sqrt(v[k + 1] * v[k + 1] + 2 * BrakeAt(k) * ds));
                    for (int k = 0; k < M - 1; k++) v[k + 1] = MathF.Min(v[k + 1], MathF.Sqrt(v[k] * v[k] + 2 * AccelAt(k) * ds));
                }
            }
            else
            {
                for (int round = 0; round < 3; round++)
                {
                    for (int k = M * 2; k >= 0; k--)
                    {
                        int i = k % M, j = (k + 1) % M;
                        v[i] = MathF.Min(v[i], MathF.Sqrt(v[j] * v[j] + 2 * BrakeAt(i) * ds));
                    }
                    for (int k = 0; k < M * 2; k++)
                    {
                        int i = k % M, j = (k + 1) % M;
                        v[j] = MathF.Min(v[j], MathF.Sqrt(v[i] * v[i] + 2 * AccelAt(i) * ds));
                    }
                }
            }
            _profiles[key] = v;
            return v;
        }
    }

    public float ProfileAt(float[] profile, float s)
    {
        Interp(s, out int a, out int b, out float t);
        return profile[a] + (profile[b] - profile[a]) * t;
    }

    // surface physics (shared with the simulation)
    public static float SurfaceGrip(RallySurface s) => s switch
    {
        RallySurface.Road => 1f, RallySurface.Snow => 0.72f, RallySurface.DeepSnow => 0.62f,
        RallySurface.Ice => 0.28f, RallySurface.Icing => 0.4f, RallySurface.Boost => 1f, RallySurface.Verge => RallyVerge.Grip,
        RallySurface.Mud => 0.55f, RallySurface.Slush => 0.5f, RallySurface.Oil => 0.18f, RallySurface.Jelly => 0.45f, RallySurface.Trail => 0.86f, _ => 1f,
    };

    public static float SurfaceCap(RallySurface s) => s switch
    {
        RallySurface.Snow => 0.8f, RallySurface.DeepSnow => 0.5f, RallySurface.Icing => 0.95f, RallySurface.Verge => RallyVerge.SpeedCap,
        RallySurface.Mud => 0.58f, RallySurface.Slush => 0.72f, RallySurface.Jelly => 0.5f, RallySurface.Trail => 0.95f, _ => 1f,
    };

    /// <summary>Extra drag (1/s, velocity is multiplied by 1 - drag * dt) of the soft surfaces; the verge and deep snow keep their own in the simulation.</summary>
    public static float SurfaceDrag(RallySurface s) => s switch
    {
        RallySurface.Mud => 0.55f, RallySurface.Slush => 0.3f, RallySurface.Jelly => 0.9f, _ => 0f,
    };

    public Vector2 CentrePoint(float s)
    {
        var p = PositionAt(s, 0);
        return new Vector2(p.X, p.Z);
    }
}
