using System.Runtime.CompilerServices;

namespace PartyElephant.Core.Minigames;

/// <summary>
/// One solid block of a tunnel's rock and masonry at kart height: a box in the ground plane, centre (X, Z), heading <see cref="Psi"/> (its long
/// axis along (sin psi, -cos psi)), half extents along and across it. Solid for a kart whose ground is between <see cref="Y0"/> - 1 m and
/// <see cref="Top"/>.
/// </summary>
public readonly record struct RallyRock(float X, float Z, float Psi, float HalfLength, float HalfWidth, float Y0, float Top);

/// <summary>A tunnel bore: arc lengths [<see cref="S0"/>, <see cref="S1"/>] of piece <see cref="Piece"/> are under a roof between walls at the road edges.</summary>
public readonly record struct RallyBore(int Piece, float S0, float S1);

/// <summary>
/// The solid rock of the tunnels (docs/RALLY.md "Solid props and arms"), built in Core from the same numbers the TV builds the tunnels with
/// (<c>RallyTunnels.cs</c>), so a kart meets the rock where it sees it:
/// <list type="bullet">
/// <item>the bore: the lining stands at the road edge, so inside a tunnel run the road edges are walls (<see cref="Bores"/>, JingleRally.WallCollide);</item>
/// <item>a masonry mouth: the headwall (its face 0.62 m in front of the mouth, from the bore's edge to <see cref="WallHalf"/>), the two wing walls
/// (8.2 m at 35 degrees, where the TV puts them) and the rock end of the hill beside them (its face and the skirt that slopes out over the ground,
/// where it stands at kart height);</item>
/// <item>a natural mouth (ice cave, rock adit): the rock face down to the ground beside the bore, the frozen fall round an ice cave, the timber posts
/// of an adit, and the skirt beyond;</item>
/// <item>the flanks of a tunnel hill where some road's drivable ground reaches them (a neighbouring road cuts the hill back to a rock face).</item>
/// </list>
/// Each face is a polyline at kart height turned into boxes 3 m deep into the rock (<see cref="Items"/>), hit like the trunks (JingleRally.RockCollide).
/// The TV's ground under a verge lies <see cref="TerrainDrop"/> under the road (RallyTerrain.Cornice); that is what the hill's skirt is measured
/// against here. A mirrored track gets the plain track's rock mirrored (x and heading negated), like <see cref="RallyObstacles"/>.
/// Read-only after construction (thread safe).
/// </summary>
public sealed class RallyTunnelRock
{
    public const float CellSize = 8f;
    /// <summary>A kart whose ground is this far below a block's base still meets it.</summary>
    public const float BelowReach = 1f;
    /// <summary>Height over the road (m) where a face is measured: a kart's bumper.</summary>
    public const float KartHeight = 0.3f;
    /// <summary>Depth (m) of a block behind its face, into the rock.</summary>
    public const float Depth = 3f;
    /// <summary>The TV's ground under a verge: RallyTerrain.Cornice under the road.</summary>
    public const float TerrainDrop = 1.3f;
    /// <summary>Inside a bore a kart this far beyond the road edge (or nearer) is pushed back in; one further out is in the mouth's rock (see the blocks).</summary>
    public const float BoreReach = 2f;
    /// <summary>Contact passes per step (a corner between two blocks needs more than one).</summary>
    public const int Passes = 3;

    public RallyRock[] Items { get; }
    public RallyBore[] Bores { get; }
    /// <summary>What built each block (debug: "piece 0 entry headwall", "... wing", "... face", "... end", "... flank").</summary>
    public string[] Tags { get; private set; } = [];
    /// <summary>Blocks left out because a road crosses them (debug: what and where).</summary>
    public string[] Dropped { get; private set; } = [];
    /// <summary>Where a road runs through a tunnel's rock as the TV draws it: a mouth's block (headwall, wing wall, the hill's end face, a natural
    /// face, the adit posts) over some road's surface, or the hill cut back by a neighbouring road to less than <see cref="MinHillBeside"/> outside the
    /// bore (the TV would draw its rock face in or at the bore). A track must have none (RallyTrackValidator).</summary>
    public string[] Conflicts { get; private set; } = [];
    /// <summary>The least rock (m) a hill keeps beside its bore's edge where a neighbouring road cuts it back.</summary>
    public const float MinHillBeside = 0.5f;
    /// <summary>The raw blocks of the mouths, before the parts over roads are cut away (debug, drawings).</summary>
    public RallyRock[] MouthBlocks { get; private set; } = [];
    private readonly Dictionary<long, int[]> _cells = new();
    private static readonly int[] None = [];
    public static readonly RallyTunnelRock Empty = new([], []);

    public RallyTunnelRock(RallyRock[] items, RallyBore[] bores)
    {
        Items = items; Bores = bores;
        var lists = new Dictionary<long, List<int>>();
        for (int i = 0; i < items.Length; i++)
        {
            var o = items[i];
            float b = Bound(o) + 2f;
            int x0 = Cell(o.X - b), x1 = Cell(o.X + b), z0 = Cell(o.Z - b), z1 = Cell(o.Z + b);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    long key = Key(cx, cz);
                    if (!lists.TryGetValue(key, out var l)) lists[key] = l = new();
                    l.Add(i);
                }
        }
        foreach (var (k, l) in lists) _cells[k] = l.ToArray();
    }

    public static float Bound(in RallyRock o) => MathF.Sqrt(o.HalfLength * o.HalfLength + o.HalfWidth * o.HalfWidth);
    private static int Cell(float v) => (int)MathF.Floor(v / CellSize);
    private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

    /// <summary>Indices (ascending) of the blocks a kart centred at (x, z) may touch (its bound is under 2 m).</summary>
    public int[] Near(float x, float z) => _cells.TryGetValue(Key(Cell(x), Cell(z)), out var l) ? l : None;

    /// <summary>True when arc length <paramref name="s"/> of piece <paramref name="piece"/> lies in a bore.</summary>
    public bool InBore(int piece, float s)
    {
        foreach (var b in Bores) if (b.Piece == piece && s >= b.S0 && s <= b.S1) return true;
        return false;
    }

    /// <summary>Corner radius of a block (m): nearly square, so blocks side by side along a face leave no notch between them.</summary>
    public const float Corner = 0.02f;

    /// <summary>The block as a contact body (infinite mass, corners rounded by <see cref="Corner"/>).</summary>
    public static KartContact.Body Body(in RallyRock o)
    {
        var b = KartContact.Body.Kinematic(o.HalfLength, o.HalfWidth, o.X, o.Z, o.Psi, 0f, 0f, 0f);
        b.R = Corner; b.Il = MathF.Max(0f, o.HalfLength - Corner); b.Iw = MathF.Max(0f, o.HalfWidth - Corner);
        return b;
    }

    /// <summary>True when a disc of radius <paramref name="r"/> at (x, z) overlaps a block (ignoring the rounded corners) within the height band.</summary>
    public bool Hits(float x, float z, float r, float y0 = float.NegativeInfinity, float y1 = float.PositiveInfinity)
    {
        foreach (var o in Items)
        {
            if (y1 < o.Y0 - BelowReach || y0 > o.Top) continue;
            float fx = MathF.Sin(o.Psi), fz = -MathF.Cos(o.Psi), dx = x - o.X, dz = z - o.Z;
            float a = MathF.Abs(dx * fx + dz * fz) - o.HalfLength, c = MathF.Abs(-dx * fz + dz * fx) - o.HalfWidth;
            float ox = MathF.Max(a, 0f), oz = MathF.Max(c, 0f);
            if (ox * ox + oz * oz < r * r) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the cache: one per baked main model

    private static readonly ConditionalWeakTable<RallyTrackModel, RallyTunnelRock> Cache = new();

    /// <summary>The tunnel rock of the track a main-loop model was baked from (cached per model).</summary>
    public static RallyTunnelRock Of(RallyTrackModel main) => Cache.GetValue(main, Build);

    private static RallyTunnelRock Build(RallyTrackModel main)
    {
        if (main.Data.Id.EndsWith("-mirror", StringComparison.Ordinal))
        {
            var plain = new Gen(new RallyTrackModel(main.Data.Mirrored()));
            plain.Run();
            return new RallyTunnelRock(plain.Out.Select(o => o with { X = -o.X, Psi = -o.Psi }).ToArray(), plain.BoreList.ToArray())
            {
                Tags = plain.Tags.ToArray(), Dropped = plain.Dropped.ToArray(), Conflicts = plain.Conflicts.ToArray(),
                MouthBlocks = plain.Raw.Select(o => o with { X = -o.X, Psi = -o.Psi }).ToArray(),
            };
        }
        var g = new Gen(main);
        g.Run();
        return new RallyTunnelRock(g.Out.ToArray(), g.BoreList.ToArray()) { Tags = g.Tags.ToArray(), Dropped = g.Dropped.ToArray(), Conflicts = g.Conflicts.ToArray(), MouthBlocks = g.Raw.ToArray() };
    }

    // ------------------------------------------------------------------ the TV's tunnel numbers (RallyTunnels.cs)

    /// <summary>Height of the hill's plateau over the road for a ceiling.</summary>
    public static float HillTop(float c) => c * 1.36f;
    /// <summary>Half width of the headwall face (12 m over a 14 m bore, scaled with the bore).</summary>
    public static float WallHalf(float h) => h * 12f / 7f;
    /// <summary>Half width of the frozen fall around an ice-cave mouth at the ground.</summary>
    public static float IceBase(float h) => h + 3.2f;
    /// <summary>The kind of bore a section's trail asks for: "ice" (creek), "adit" (dirt, gravel, snowmobile track) or "" (a masonry tunnel).</summary>
    public static string BoreKind(string trail) => trail == "creek" ? "ice" : trail is "dirt" or "gravel" or "snowmobile" ? "adit" : "";
    public static float Wob(float s, float k) => 0.5f * MathF.Sin(s * 0.17f + k * 2.3f) + 0.3f * MathF.Sin(s * 0.41f + k * 1.1f) + 0.2f * MathF.Sin(s * 1.13f + k * 0.7f);
    /// <summary>The headwall's face (in front of the mouth) and the depth of its core behind it (wkkit_tunnel.py: FRONT -0.5, face blocks 0.12 proud, BACK 2.5).</summary>
    public const float HeadwallFace = 0.62f, HeadwallBack = 2.5f;
    /// <summary>The wing wall (wkkit_tunnel.py wing): runs out 35 degrees off the face from just outside the headwall's corner; plinth 0.7 m each
    /// side of its line, from 0.3 m behind its origin to the pier at its low end (8.2 m).</summary>
    public const float WingAngle = 35f * MathF.PI / 180f, WingFrom = -0.3f, WingTo = 8.2f, WingHalf = 0.7f, WingLength = 8f;

    private static int SectionIndexAt(RallyTrack d, float u)
    {
        for (int i = 0; i < d.Sections.Length; i++) if (u >= d.Sections[i].U0 && u < d.Sections[i].U1) return i;
        return d.Sections.Length - 1;
    }

    private static float IceTop(float d, int sd, float seed, float h, float c)
    {
        float w0 = h + 1.8f, wb = IceBase(h);
        if (d >= wb) return -1f;
        float ph = sd * 1.7f * Math.Min(1f, d / 2f);
        float jag = 0.45f * MathF.Sin(d * 2.1f + seed * 0.37f + ph) + 0.3f * MathF.Sin(d * 5.3f + seed * 0.91f + ph * 0.6f) + 0.15f * MathF.Sin(d * 11.7f + seed + ph);
        float y;
        if (d <= w0) y = c * 0.5f + (c * 0.5f + 1.6f) * MathF.Sqrt(Math.Max(0f, 1f - d * d / (w0 * w0))) + jag;
        else y = (c * 0.5f + jag) * MathF.Pow(1f - (d - w0) / (wb - w0), 0.7f);
        float inner = d < h ? c * 0.5f + c * 0.5f * MathF.Sqrt(Math.Max(0f, 1f - d * d / (h * h))) : 0f;
        return Math.Max(y, d < h ? inner + 0.7f : 0.05f);
    }

    private readonly record struct Road(float X, float Y, float Z, float Half, int Piece, float S, bool Bore, float Reach, float Tx, float Tz);
    private sealed record Run(RallyTrackModel M, float SA, float SB, float C, bool PortalA, bool PortalB, string Kind);

    /// <summary>One cross-section of a hill: road centre, unit tangent and right vector, half width, and the profile on each side.</summary>
    private sealed class Station
    {
        public float Cx, Cy, Cz, Tx, Tz, Rx, Rz, H, S;
        public float[] Dr = [], Yr = [], Dl = [], Yl = [];
        public float Clip(int sd) => sd > 0 ? ClipR : ClipL;
        public float ClipR = 999f, ClipL = 999f;
    }

    private sealed class Gen
    {
        private readonly RallyTrackModel _main;
        public readonly List<RallyRock> Out = new();
        public readonly List<RallyBore> BoreList = new();
        public readonly List<string> Tags = new();
        private string _tag = "";
        /// <summary>Blocks left out because they would stand on a road (where the TV's hill is cut back into a bore by a road that shares it).</summary>
        public readonly List<string> Dropped = new();
        private string _why = "";
        /// <summary>Adds a block; where a road crosses it, only the parts clear of the road (halves along its length, down to 0.8 m).</summary>
        public readonly List<string> Conflicts = new();
        public readonly List<RallyRock> Raw = new();
        private bool _mouth;
        private int _ownPiece = -1;
        private float _ownS;
        private const float OwnReach = 12f;
        private void Emit(in RallyRock r, bool top = true)
        {
            if (top && _mouth)
            {
                Raw.Add(r);
                if (OnRoad(r, true)) Conflicts.Add($"{_tag} over the road ({_why})");
            }
            if (!OnRoad(r)) { Out.Add(r); Tags.Add(_tag); return; }
            if (r.HalfLength < 0.4f) { Dropped.Add(_tag + " on " + _why); return; }
            float fx = MathF.Sin(r.Psi), fz = -MathF.Cos(r.Psi), h = r.HalfLength * 0.5f;
            Emit(r with { X = r.X - fx * h, Z = r.Z - fz * h, HalfLength = h }, false);
            Emit(r with { X = r.X + fx * h, Z = r.Z + fz * h, HalfLength = h }, false);
        }

        /// <summary>True when the block covers some road's surface (bores included) at its height.</summary>
        private bool OnRoad(in RallyRock b, bool others = false)
        {
            float fx = MathF.Sin(b.Psi), fz = -MathF.Cos(b.Psi);
            foreach (var o in RoadsNear(b.X, b.Z, Bound(b) + 12f))
            {
                if (o.Y < b.Y0 - BelowReach - 0.5f || o.Y > b.Top) continue;
                // a conflict is another road (or this road away from this mouth): the mouth's own road meets its blocks at the bore's edge
                if (others && o.Piece == _ownPiece && MathF.Abs(o.S - _ownS) < OwnReach) continue;
                for (float a = -1f; a <= 1.001f; a += 0.5f)          // the samples are 2 m apart: between them too
                    for (float f = -1f; f <= 1.001f; f += 0.125f)
                    {
                        float d = f * (o.Half + (o.Bore ? _boreEdge : -0.05f)), dx = o.X + o.Tx * a - o.Tz * d - b.X, dz = o.Z + o.Tz * a + o.Tx * d - b.Z;
                        if (MathF.Abs(dx * fx + dz * fz) < b.HalfLength - 0.02f && MathF.Abs(-dx * fz + dz * fx) < b.HalfWidth - 0.02f) { _why = $"piece {o.Piece} s {o.S:F0} d {d:F1}"; return true; }
                    }
            }
            return false;
        }
        // how far past a bore's edge a block counts as on it: the hill flanks keep clear of the lining (a kart held at the bore's edge
        // must not touch them); the mouths' blocks start at the edge
        private float _boreEdge = -0.05f;
        private readonly List<Road> _roads = new();
        private readonly Dictionary<long, List<int>> _grid = new();
        private const float GridCell = 24f;

        public Gen(RallyTrackModel main) { _main = main; }

        private static long GKey(float x, float z) => ((long)(int)MathF.Floor(x / GridCell) << 32) ^ (uint)(int)MathF.Floor(z / GridCell);

        private IEnumerable<Road> RoadsNear(float x, float z, float r)
        {
            int x0 = (int)MathF.Floor((x - r) / GridCell), x1 = (int)MathF.Floor((x + r) / GridCell);
            int z0 = (int)MathF.Floor((z - r) / GridCell), z1 = (int)MathF.Floor((z + r) / GridCell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                    if (_grid.TryGetValue(((long)cx << 32) ^ (uint)cz, out var l))
                        foreach (int i in l) yield return _roads[i];
        }

        public void Run()
        {
            // every road sample of every piece (as the TV lists them for the room checks of the hills and the wing walls)
            foreach (var p in _main.Pieces)
                for (int i = 0; i < p.Count; i++)
                {
                    float u = p.U[i];
                    if (!p.HasGroundAtU(u)) continue;
                    int si = SectionIndexAt(p.Data, u);
                    bool bore = p.Data.Sections[si].Ceiling > 0;
                    var sec = p.Data.Sections[si];
                    // how far out a kart can be: the verge limit (an open or walled side: the road edge plus a little)
                    float reach = MathF.Max(sec.LeftEdge == RallyEdge.Verge ? p.VergeLimit(si, p.Half[i]) : p.Half[i] + 0.8f,
                                            sec.RightEdge == RallyEdge.Verge ? p.VergeLimit(si, p.Half[i]) : p.Half[i] + 0.8f);
                    var k = GKey(p.X[i], p.Z[i]);
                    if (!_grid.TryGetValue(k, out var l)) _grid[k] = l = new();
                    l.Add(_roads.Count);
                    _roads.Add(new Road(p.X[i], p.Y[i], p.Z[i], p.Half[i], p.PieceIndex, p.S[i], bore, reach, p.Tx[i], p.Tz[i]));
                }
            var runs = new List<Run>();
            foreach (var p in _main.Pieces) CollectRuns(p, runs);
            foreach (var r in runs)
            {
                BoreList.Add(new RallyBore(r.M.PieceIndex, r.SA, r.SB));
                var stations = Hill(r);
                _mouth = true;
                if (r.PortalA) Mouth(r, r.SA, true, stations.Count > 0 ? stations[0] : null);
                if (r.PortalB) Mouth(r, r.SB, false, stations.Count > 0 ? stations[^1] : null);
                _mouth = false;
                foreach (var st in stations)
                    for (int sd = -1; sd <= 1; sd += 2)
                        if (st.Clip(sd) < st.H + MinHillBeside)
                            Conflicts.Add($"piece {r.M.PieceIndex} {r.SA:F0}..{r.SB:F0} hill {(sd < 0 ? "left" : "right")} at s {st.S:F0}: cut back by a road to {st.Clip(sd) - st.H:F1} m beside the bore (at least {MinHillBeside} m)");
                Flanks(r, stations);
            }
        }

        /// <summary>RallyTunnels.CollectRuns: consecutive tunnel segments of a piece (a run that closes a loop has no portal at the seam).</summary>
        private static void CollectRuns(RallyTrackModel m, List<Run> runs)
        {
            int segs = m.IsOpen ? m.Count - 1 : m.Count;
            int start = -1; float c = 0; string kind = "";
            bool Inside(int i, out RallySection sec)
            {
                float u1 = i + 1 < m.Count ? m.U[i + 1] : m.Data.Points.Length;
                float um = (m.U[i] + u1) * 0.5f;
                sec = m.Data.Sections[SectionIndexAt(m.Data, um)];
                float s0 = m.S[i], s1 = i + 1 < m.Count ? m.S[i + 1] : m.Length;
                return sec.Ceiling > 0 && m.HasGroundAtU(um) && s1 - s0 > 1e-3f;
            }
            for (int i = 0; i <= segs; i++)
            {
                RallySection? sec = null;
                if (i < segs && Inside(i, out var found)) sec = found;
                if (sec is not null)
                {
                    if (start < 0) { start = i; c = sec.Ceiling; kind = BoreKind(sec.Trail); }
                    c = Math.Max(c, sec.Ceiling);
                    continue;
                }
                if (start < 0) continue;
                float sa = m.S[start], sb = i < m.Count ? m.S[i] : m.Length;
                bool closesLoop = !m.IsOpen && i >= segs;
                runs.Add(new Run(m, sa, sb, c, true, !closesLoop, kind));
                start = -1;
            }
        }

        // ------------------------------------------------------------------ the hill (RallyTunnels.BuildMass), its profile at every station

        private float Ground(Station st, int sd, float d) => -TerrainDrop;

        private List<Station> Hill(Run r)
        {
            var m = r.M; float c = r.C;
            bool natural = r.Kind != "";
            float inset = natural ? 0.02f : 1.2f;
            float sA = r.SA + inset, sB = r.SB - inset;
            var stations = new List<Station>();
            if (sB - sA < 1f) return stations;
            int n = Math.Max(2, (int)MathF.Ceiling((sB - sA) / 2.5f));
            float top = HillTop(c);
            const int Slope = 9;
            for (int j = 0; j <= n; j++)
            {
                float s = sA + (sB - sA) * j / n;
                var pl = m.PositionAt(s, 0);
                float h = pl.Half;
                float tl = MathF.Sqrt(pl.Tx * pl.Tx + pl.Tz * pl.Tz);
                var st = new Station { Cx = pl.X, Cy = pl.Y, Cz = pl.Z, Tx = pl.Tx / tl, Tz = pl.Tz / tl, H = h, S = s };
                st.Rx = -st.Tz; st.Rz = st.Tx;
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float covered = 0f, clip = 999f;
                    for (float d = h + 0.5f; d < h + 46f; d += 1f)
                    {
                        float qx = st.Cx + st.Rx * (sd * d), qz = st.Cz + st.Rz * (sd * d);
                        foreach (var o in RoadsNear(qx, qz, 16f))
                        {
                            if (o.Piece == m.PieceIndex && MathF.Abs(o.S - s) < 34f) continue;
                            float dx = qx - o.X, dz = qz - o.Z;
                            float dist = MathF.Sqrt(dx * dx + dz * dz);
                            if (MathF.Abs(o.Y - st.Cy) > top + 2f) continue;
                            if (o.Bore) { if (dist < o.Half + 1.5f) covered = Math.Max(covered, d); }
                            else if (dist < o.Half + 3.2f) clip = Math.Min(clip, d - 1.2f);
                        }
                        if (clip < 900f) break;
                    }
                    float plat = Math.Max(h + 4.5f, WallHalf(h) + 0.6f);
                    if (covered > 0) plat = Math.Max(plat, covered + 4f);
                    var ds = new List<float>(); var ys = new List<float>();
                    float mound = Math.Min(1f, Math.Min(s - sA, sB - s) / 11f);
                    mound = mound * mound * (3f - 2f * mound) * c * (0.85f + 0.2f * Wob(s * 0.21f, sd * 2f + 0.5f));
                    float tp = top + mound;
                    float w0 = Wob(s, sd * 3f) * 0.25f;
                    ds.Add(0); ys.Add(tp + 0.5f + w0);
                    ds.Add(h * 0.55f); ys.Add(tp + 0.42f + w0 * 0.8f);
                    ds.Add(h * 1.05f); ys.Add(tp + 0.25f + Wob(s, sd * 5f) * 0.2f - mound * 0.06f);
                    ds.Add(plat - 1.4f); ys.Add(tp + 0.05f + Wob(s, sd * 7f) * 0.25f - mound * 0.2f);
                    ds.Add(plat); ys.Add(tp - 0.45f + Wob(s, sd * 9f) * 0.2f - mound * 0.3f);
                    float yS = ys[^1] - 1.0f - 0.4f * MathF.Abs(Wob(s * 0.7f, sd * 4f)), dS = plat + 1.0f;
                    float yCliff = yS - (yS - Ground(st, sd, dS)) * (0.42f + 0.12f * Wob(s * 0.5f, sd * 6f));
                    var path = new List<(float D, float Y)> { (dS, yS) };
                    {
                        float yy = yS;
                        for (float d = dS + 0.6f; d < dS + 70f; d += 0.6f)
                        {
                            yy -= 0.6f * (yy > yCliff ? 1.5f : 0.5f);
                            path.Add((d, yy));
                            if (yy < Ground(st, sd, d) - 0.6f) break;
                        }
                    }
                    float limit = Math.Max(clip, h + 0.6f);
                    for (int k = 0; k < Slope; k++)
                    {
                        float f = (k + 1f) / Slope;
                        var (d, y) = path[Math.Min(path.Count - 1, (int)MathF.Round(f * (path.Count - 1)))];
                        if (k == 0) (d, y) = path[0];
                        d += Wob(s * 0.9f, sd * 13f + k) * 0.9f * f;
                        y += Wob(s * 1.3f, sd * 11f + k) * 0.35f * (1f - f * 0.5f);
                        if (k == Slope - 1) { d = Math.Min(d + 1.2f, limit); y = Math.Min(Ground(st, sd, d), y) - 1.4f; }
                        d = Math.Max(d, ds[^1] + 0.3f);
                        y = Math.Min(y, ys[^1] - 0.12f);
                        ds.Add(d); ys.Add(y);
                    }
                    for (int k = 1; k < ds.Count; k++) if (ds[k] > clip) { ds[k] = Math.Max(clip, ds[k - 1] + 0.05f); if (k == ds.Count - 1) ys[k] = Ground(st, sd, ds[k]) - 1.4f; }
                    if (sd > 0) { st.Dr = ds.ToArray(); st.Yr = ys.ToArray(); st.ClipR = clip; } else { st.Dl = ds.ToArray(); st.Yl = ys.ToArray(); st.ClipL = clip; }
                }
                stations.Add(st);
            }
            return stations;
        }

        // ------------------------------------------------------------------ the mouths

        private void Mouth(Run r, float s, bool entry, Station? stn)
        {
            var m = r.M; float c = r.C;
            _ownPiece = m.PieceIndex; _ownS = s;
            var pl = m.PositionAt(s, 0);
            float tl = MathF.Sqrt(pl.Tx * pl.Tx + pl.Tz * pl.Tz);
            float ox = pl.Tx / tl * (entry ? -1 : 1), oz = pl.Tz / tl * (entry ? -1 : 1);
            // the lateral axis: the road's right (the side sd = -1 / +1 as the hill's stations and the ice fall count it)
            float lx = -pl.Tz / tl, lz = pl.Tx / tl;
            float half = pl.Half, topY = pl.Y + HillTop(c) + 1f;
            bool nat = r.Kind != "";
            bool ice = r.Kind == "ice";
            for (int sd = -1; sd <= 1; sd += 2)
            {
                // a point of the mouth frame: lateral d (outward on side sd), forward f (out of the tunnel)
                (float X, float Z) Q(float d, float f) => (pl.X + lx * sd * d + ox * f, pl.Z + lz * sd * d + oz * f);
                var line = new List<(float X, float Z)>();
                // the rock reaches down to the lowest ground beside it (a banked verge falls away on the low side)
                float y0 = SideBase(m, s, sd, half, pl.Y);
                string tag = $"piece {m.PieceIndex} {(entry ? "entry" : "exit")} {(sd < 0 ? "left" : "right")}";
                _tag = tag + " headwall";
                if (!nat)
                {
                    // the headwall: its face from the bore's edge to the end of the face, the core behind it
                    float wh = WallHalf(half);
                    AddBoxQ(Q, half, wh, -Depth, HeadwallFace, y0, topY);
                    // the wing wall, where the TV builds it (no road within its half width + 1.6 m)
                    float sx = half / 7f;
                    float wx = lx * sd * MathF.Cos(WingAngle) + ox * MathF.Sin(WingAngle), wz = lz * sd * MathF.Cos(WingAngle) + oz * MathF.Sin(WingAngle);
                    float wl = MathF.Sqrt(wx * wx + wz * wz); wx /= wl; wz /= wl;
                    var (gx, gz) = Q(wh + 0.35f * sx, 0.15f);
                    bool ok = true;
                    for (float t = 0; t <= WingLength + 1f && ok; t += 1f)
                    {
                        float qx = gx + wx * t, qz = gz + wz * t;
                        foreach (var o in RoadsNear(qx, qz, 16f))
                        {
                            if (o.Piece == m.PieceIndex && MathF.Abs(o.S - s) < 4f) continue;
                            if (MathF.Abs(o.Y - y0) > c * 1.5f) continue;
                            float dx = qx - o.X, dz = qz - o.Z;
                            if (MathF.Sqrt(dx * dx + dz * dz) < o.Half + 1.6f) { ok = false; break; }
                        }
                    }
                    _tag = tag + " wing";
                    if (ok)
                    {
                        float mid = (WingFrom + WingTo) * 0.5f;
                        Emit(new RallyRock(gx + wx * mid, gz + wz * mid, MathF.Atan2(wx, -wz), (WingTo - WingFrom) * 0.5f, WingHalf, y0, topY));
                    }
                    _tag = tag + " end";
                    if (stn is not null) EndFace(r, stn, entry, sd, false, y0, topY);
                    continue;
                }
                // a natural mouth: the rock face down to the ground beside the bore (or the frozen fall round an ice cave), at kart height
                float natBound = ice ? IceBase(half) + 0.5f : half + 0.5f;
                for (float d = half; d <= natBound + 1e-3f; d += 0.25f)
                {
                    float f = NaturalFace(r, s, stn, sd, d, half, c, ice, natBound);
                    line.Add(Q(d, f));
                }
                _tag = tag + " face";
                AddLine(line, ox, oz, y0, topY);
                _tag = tag + " posts";
                if (!ice)
                {
                    // the adit's timber posts and the rocks at their feet (wk_portal_timber: posts at 4.75 of 10.6 m, stretched to the bore + 3 m)
                    float sx = (half * 2f + 3f) / 10.6f, sy = (c + 1.6f) / 7.8f;
                    AddBoxQ(Q, (4.75f - 0.4f) * sx, (4.75f + 1.1f) * sx, -Depth, 0.3f + 0.75f * sy, y0, topY);
                }
                _tag = tag + " end";
                if (stn is not null) EndFace(r, stn, entry, sd, true, y0, topY);
            }
        }

        /// <summary>Forward offset (m, out of the mouth) of a natural mouth's face at kart height, d m from the centre line (d from the bore's edge to
        /// where the skirt takes over): the bulging rock face (RallyTunnels.BuildMass) and, round an ice cave, the frozen fall (IceMouth).</summary>
        private static float NaturalFace(Run r, float s, Station? stn, int sd, float d, float h, float c, bool ice, float natBound)
        {
            float f = 0f;
            float ya = HillTop(c);
            if (stn is not null)
            {
                var dd = sd > 0 ? stn.Dr : stn.Dl; var yy = sd > 0 ? stn.Yr : stn.Yl;
                for (int k = 0; k + 1 < dd.Length; k++)
                    if (d >= dd[k] && d <= dd[k + 1]) { float t = (d - dd[k]) / Math.Max(1e-3f, dd[k + 1] - dd[k]); ya = yy[k] + (yy[k + 1] - yy[k]) * t; break; }
            }
            float sEnd = s;      // the TV seeds the face's bumps and the ice outline with the mouth's arc length
            float low;
            if (ice && IceTop(d, sd, sEnd, h, c) is var it && it >= 0f) low = it;
            else low = Math.Min(0f, -TerrainDrop - 1.5f);
            float lA = Math.Min(low, ya);
            float bump = (0.35f + 0.4f * (0.5f + 0.5f * MathF.Sin(d * 1.3f + sEnd * 0.7f + sd)) + 0.2f * MathF.Sin(d * 3.9f + sEnd)) * Math.Clamp((natBound - d) / 2.5f, 0f, 1f);
            // the lower half of the face: from the middle (bump out) to the foot (flush), crossing kart height
            float midY = (ya + lA) * 0.5f;
            if (KartHeight > lA && KartHeight < midY) f = Math.Max(f, bump * (KartHeight - lA) / (midY - lA));
            else if (KartHeight >= midY && KartHeight < ya) f = Math.Max(f, bump * (ya - KartHeight) / (ya - midY));
            if (ice && d < IceBase(h))
            {
                // the frozen fall: from its foot (0.3 m under the road, 0.75 x the bulge out) up to the middle of the bulge
                float wb = IceBase(h);
                float ba = (0.5f + 1.2f * (1f - d / wb)) * (0.85f + 0.3f * (0.5f + 0.5f * MathF.Sin(d * 3.7f + s * 0.53f + sd * Math.Min(1f, d / 2f))));
                float ta = IceTop(d, sd, s, h, c);
                float yM = -0.3f + (ta + 0.3f) * 0.45f + 0.1f;
                f = Math.Max(f, 0.75f * ba + 0.25f * ba * Math.Clamp((KartHeight + 0.3f) / Math.Max(0.1f, yM + 0.3f), 0f, 1f));
            }
            return f;
        }

        /// <summary>The end of the hill beside a mouth at kart height (RallyTunnels.BuildMass, "the ends of the hill"): beyond the headwall (or the
        /// natural face) the rock face of the end station and the skirt that slopes out over the ground in front of it.</summary>
        private void EndFace(Run r, Station stn, bool entry, int sd, bool nat, float y0, float topY)
        {
            float ox = stn.Tx * (entry ? -1 : 1), oz = stn.Tz * (entry ? -1 : 1);
            var dd = sd > 0 ? stn.Dr : stn.Dl; var yy = sd > 0 ? stn.Yr : stn.Yl;
            bool ice = r.Kind == "ice";
            float wh = nat ? stn.H + 0.5f : WallHalf(stn.H);
            float natBound = ice ? IceBase(stn.H) + 0.5f : stn.H + 0.5f;
            float low = -TerrainDrop - 1.5f, bottom = Math.Min(low, -TerrainDrop - 1.2f);
            float Skirt(int kk)
            {
                float lat = nat ? dd[kk] - natBound : dd[kk] - wh;
                if (lat <= 0f) return 0f;
                float len = Math.Min((yy[kk] - low) * 0.9f, lat * 0.7f);
                // never over a road in front of the hill
                float fx = stn.Cx + stn.Rx * (sd * dd[kk]), fz = stn.Cz + stn.Rz * (sd * dd[kk]);
                for (float t = 1f; t <= len; t += 1f)
                {
                    float qx = fx + ox * t, qz = fz + oz * t;
                    foreach (var o in RoadsNear(qx, qz, 16f))
                    {
                        if (o.Bore) continue;
                        float dx = qx - o.X, dz = qz - o.Z;
                        if (dx * dx + dz * dz < (o.Half + 1.6f) * (o.Half + 1.6f) && MathF.Abs(o.Y - stn.Cy) < 14f) return Math.Max(0f, t - 1.6f);
                    }
                }
                return Math.Max(0f, len);
            }
            // where the face of vertex k meets kart height: the top (at the end station) slopes to the foot `la` out and under the ground
            var line = new List<(float X, float Z)>();
            (float X, float Z) W(float d, float f) => (stn.Cx + stn.Rx * (sd * d) + ox * f, stn.Cz + stn.Rz * (sd * d) + oz * f);
            int first = -1;
            for (int k = 0; k + 1 < dd.Length; k++)
            {
                if (nat ? dd[k + 1] <= natBound : dd[k + 1] <= wh) continue;
                first = k; break;
            }
            if (first < 0) return;
            for (int k = first; k < dd.Length; k++)
            {
                if (yy[k] <= KartHeight)
                {
                    // the hill's top comes down through kart height between the last vertex and this one: the face ends there
                    if (k > first && yy[k - 1] > KartHeight)
                    {
                        float t = (yy[k - 1] - KartHeight) / (yy[k - 1] - yy[k]);
                        line.Add(W(dd[k - 1] + (dd[k] - dd[k - 1]) * t, 0f));
                    }
                    break;
                }
                float d = Math.Max(dd[k], nat ? natBound : stn.H);
                float la = Skirt(k);
                float bY = Math.Min(bottom, yy[k]);
                float f = la * (yy[k] - KartHeight) / Math.Max(0.05f, yy[k] - bY);
                line.Add(W(d, f));
            }
            AddLine(line, ox, oz, y0, topY);
        }

        // ------------------------------------------------------------------ the flanks of the hill

        /// <summary>The sides of a hill at kart height, where some road's drivable ground reaches them (a road beside the tunnel; its approach).</summary>
        private void Flanks(Run r, List<Station> stations)
        {
            if (stations.Count < 2) return;
            _boreEdge = 0.15f;
            float topY = stations.Max(s => s.Cy) + HillTop(r.C) + r.C + 1f;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                _tag = $"piece {r.M.PieceIndex} {r.SA:F0}..{r.SB:F0} flank {(sd < 0 ? "left" : "right")}";
                var pts = new List<(float X, float Z, float Y, bool Reach, bool Valid)>();
                foreach (var st in stations)
                {
                    var dd = sd > 0 ? st.Dr : st.Dl; var yy = sd > 0 ? st.Yr : st.Yl;
                    float df = dd[^1];
                    for (int k = 1; k < dd.Length; k++)
                        if (yy[k] <= KartHeight) { float t = (yy[k - 1] - KartHeight) / Math.Max(1e-3f, yy[k - 1] - yy[k]); df = dd[k - 1] + (dd[k] - dd[k - 1]) * t; break; }
                    // a hill cut back to the bore by a road beside it (the TV's clip) has no flank there: its side is the bore's lining
                    bool cut = df < st.H + 0.5f;
                    if (cut) df = st.H;
                    float x = st.Cx + st.Rx * (sd * df), z = st.Cz + st.Rz * (sd * df);
                    pts.Add((x, z, SideBase(r.M, st.S, sd, st.H, st.Cy), Reachable(r.M.PieceIndex, x + st.Rx * sd * 0.8f, z + st.Rz * sd * 0.8f, st.Cy), !cut));
                }
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    // where the hill is cut back on both stations there is no rock beside the lining; from a cut station to a whole one the hill's
                    // side runs out across the slope (the face where the cut ends)
                    if (!pts[i].Reach && !pts[i + 1].Reach || !pts[i].Valid && !pts[i + 1].Valid) continue;
                    var a = pts[i]; var b = pts[i + 1];
                    // the rock lies toward the bore: the inward side of the segment
                    var st = stations[i];
                    AddSegment(a.X, a.Z, b.X, b.Z, -st.Rx * sd, -st.Rz * sd, Math.Min(a.Y, b.Y), topY);
                }
            }
            _boreEdge = -0.05f;
        }

        /// <summary>True when a point lies on drivable ground (a road or its verge, not a bore) at about the given height.</summary>
        private bool Reachable(int piece, float x, float z, float y)
        {
            foreach (var o in RoadsNear(x, z, 24f))
            {
                if (o.Bore || MathF.Abs(o.Y - y) > 3f) continue;
                float dx = x - o.X, dz = z - o.Z;
                if (dx * dx + dz * dz < (o.Reach + 0.5f) * (o.Reach + 0.5f)) return true;
            }
            return false;
        }

        /// <summary>The lowest drivable ground on side sd of a cross-section: the road centre or the verge (flat past half + 8 m), less half a metre.</summary>
        private static float SideBase(RallyTrackModel m, float s, int sd, float half, float yRoad) => MathF.Min(yRoad, m.PositionAt(s, sd * (half + 8f)).Y) - 0.5f;

        // ------------------------------------------------------------------ blocks

        /// <summary>A block in a mouth frame: lateral [d0, d1], forward [f0, f1].</summary>
        private void AddBoxQ(Func<float, float, (float X, float Z)> q, float d0, float d1, float f0, float f1, float y0, float top)
        {
            if (d1 - d0 < 0.05f || f1 - f0 < 0.05f) return;
            var (cx, cz) = q((d0 + d1) * 0.5f, (f0 + f1) * 0.5f);
            var (ax, az) = q(d1, (f0 + f1) * 0.5f);
            float ux = ax - cx, uz = az - cz, ul = MathF.Sqrt(ux * ux + uz * uz);
            Emit(new RallyRock(cx, cz, MathF.Atan2(ux / ul, -uz / ul), (d1 - d0) * 0.5f, (f1 - f0) * 0.5f, y0, top));
        }

        /// <summary>A face polyline (from the bore outward) as blocks <see cref="Depth"/> deep behind it, away from (ox, oz).</summary>
        private void AddLine(List<(float X, float Z)> line, float ox, float oz, float y0, float top)
        {
            // drop points that add nothing (within 8 cm of the chord), so no block is shorter than its rounded corners need
            var pts = new List<(float X, float Z)>();
            foreach (var p in line)
            {
                if (pts.Count > 0 && Dist(pts[^1], p) < 0.05f) continue;
                pts.Add(p);
            }
            if (pts.Count < 2) return;
            var keep = new List<(float X, float Z)> { pts[0] };
            int a = 0;
            while (a < pts.Count - 1)
            {
                int b = a + 1;
                while (b + 1 < pts.Count && MaxDev(pts, a, b + 1) < 0.08f) b++;
                keep.Add(pts[b]); a = b;
            }
            for (int i = 0; i + 1 < keep.Count; i++)
            {
                var p = keep[i]; var q = keep[i + 1];
                AddSegment(p.X, p.Z, q.X, q.Z, -ox, -oz, y0, top);
            }
        }

        private static float Dist((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        private static float MaxDev(List<(float X, float Z)> p, int a, int b)
        {
            float ex = p[b].X - p[a].X, ez = p[b].Z - p[a].Z, el = MathF.Sqrt(ex * ex + ez * ez);
            if (el < 1e-4f) return 0f;
            float worst = 0f;
            for (int i = a + 1; i < b; i++) worst = MathF.Max(worst, MathF.Abs((p[i].X - p[a].X) * -ez + (p[i].Z - p[a].Z) * ex) / el);
            return worst;
        }

        /// <summary>One face segment A-B as a block reaching <see cref="Depth"/> behind it, toward (inX, inZ). Neighbouring segments meet at their
        /// front corners (the blocks' corners are nearly square, <see cref="Corner"/>), so a kart sliding along the face meets no notch.</summary>
        private void AddSegment(float ax, float az, float bx, float bz, float inX, float inZ, float y0, float top)
        {
            float ex = bx - ax, ez = bz - az, len = MathF.Sqrt(ex * ex + ez * ez);
            if (len < 0.05f) return;
            ex /= len; ez /= len;
            // the normal into the rock
            float nx = -ez, nz = ex;
            if (nx * inX + nz * inZ < 0f) { nx = -nx; nz = -nz; }
            float cx = (ax + bx) * 0.5f + nx * Depth * 0.5f, cz = (az + bz) * 0.5f + nz * Depth * 0.5f;
            Emit(new RallyRock(cx, cz, MathF.Atan2(ex, -ez), len * 0.5f, Depth * 0.5f, y0, top));
        }
    }
}
