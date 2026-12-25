namespace PartyElephant.Core.Minigames;

/// <summary>
/// The drivable land beside the road, on every piece (the main loop and the shortcuts) and both sides. The user: "the kart should continue to drive
/// on the land and get reset to the track if it's out of bound", and later "driving on the side of the track sometimes still falls off the
/// surface". Baked per sample and side:
/// <list type="bullet">
/// <item><see cref="Side.Land"/>: metres the ground goes on past <see cref="RallyTrackModel.VergeLimit"/> (negative where it is pulled in, so the edge
/// never steps). It aims at <see cref="Room"/> m beside the road edge. Past an unblocked end the kart is out of bounds: picked up and put back;</item>
/// <item><see cref="Side.Bank"/>: something ends the land early (another road's ground, the middle between two stretches, the centre of a bend, a tunnel,
/// a landmark). A snow bank stands there: solid (<see cref="RallyTrackModel.WallLimits"/>) and drawn by the TV and the phone, so the kart slides along
/// it instead of vanishing into a pick-up. None where the ground hands over to another piece's (a shortcut's mouth);</item>
/// <item><see cref="Side.Ice"/>: the land past a frozen shore's verge is ice (<see cref="RallySurface.Ice"/>), except on the inside of a bend, where
/// full speed over ice would beat the road: that stays the slow verge.</item>
/// </list>
/// Real drops stay: gaps, open edges, trapdoors. A mirrored track gets the plain track's land, sides swapped (the phone mirrors the plain list).
/// Read-only once baked (thread safe).
/// </summary>
public static class RallyLand
{
    /// <summary>The ground beside the road the land aims at (m from the road edge), and the least it adds to a wide verge.</summary>
    public const float Room = 20f, Extra = 10f;
    /// <summary>The most land (m) past a verge limit: a verge is at least <see cref="RallyVerge.MinWidth"/> wide.</summary>
    public const float Width = Room - RallyVerge.MinWidth;
    /// <summary>The ground's edge moves by at most this much (m) per metre along the road.</summary>
    public const float Taper = 0.4f;
    /// <summary>A frozen shore on the inside of a bend tighter than this radius (m) is not ice.</summary>
    public const float InsideRadius = 260f;
    /// <summary>The snow bank: a kart is stopped this far (m) before the ground's end, the bank is this high (m), and a kart further than
    /// <see cref="BankThickness"/> past its face is not pulled back through it (it came from elsewhere).</summary>
    public const float BankInset = 1.2f, BankHeight = 1.1f, BankThickness = 1.2f;

    /// <summary>One side of one piece, per sample.</summary>
    public sealed class Side(int n)
    {
        public readonly float[] Land = new float[n];
        public readonly bool[] Bank = new bool[n], Ice = new bool[n];
        /// <summary>Banks that are not drawn: the side of another road's deck, a step higher, stops the kart there (a shortcut coming in at a mouth).</summary>
        public readonly bool[] Hidden = new bool[n];
        /// <summary>Something stands right behind the edge (bake only).</summary>
        internal readonly bool[] Stopped = new bool[n];
    }

    /// <summary>The land of every piece of the main model (index = piece index).</summary>
    public static (Side Left, Side Right)[] Bake(RallyTrackModel main)
    {
        int turns = 0;      // a track mirrored twice is the plain one (RallyObstacles builds the mirror's props from it)
        for (string id = main.Data.Id; id.EndsWith("-mirror", StringComparison.Ordinal); id = id[..^7]) turns++;
        if (turns % 2 == 1)
            // the plain track's land, sides swapped: identical numbers to the phone's mirrored copy of the plain list
            return Compute(new RallyTrackModel(main.Data.Mirrored())).Select(p => (p.Right, p.Left)).ToArray();
        return Compute(main);
    }

    private const float Cell = 24f;
    private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

    private static (Side Left, Side Right)[] Compute(RallyTrackModel main)
    {
        var pieces = main.Pieces;
        var res = pieces.Select(p => (Left: new Side(p.Count), Right: new Side(p.Count))).ToArray();
        var grid = new Dictionary<long, List<(int P, int J)>>();
        for (int p = 0; p < pieces.Length; p++)
            for (int j = 0; j < pieces[p].Count; j++)
            {
                long key = Key((int)MathF.Floor(pieces[p].X[j] / Cell), (int)MathF.Floor(pieces[p].Z[j] / Cell));
                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new();
                l.Add((p, j));
            }
        var zones = RallyObstacles.LandmarkFootprints(main);
        foreach (var l in main.Data.Landmarks)
            if (l.Kind is "gingerbreadWindmill" or "reindeerTeam") zones.Add((l.X, l.Z, MathF.Max(5f, 0.4f * l.Height)));

        for (int p = 0; p < pieces.Length; p++)
        {
            var m = pieces[p];
            int n = m.Count;
            float ds = m.Length / (m.IsOpen ? n - 1 : n);
            int Ix(int k) => m.IsOpen ? Math.Clamp(k, 0, n - 1) : ((k % n) + n) % n;
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var side = sgn < 0 ? res[p].Left : res[p].Right;
                var near = new List<(int P, int J)>(); var marks = new List<(float X, float Z, float R)>();
                var reach = new float[n]; var want = new float[n]; var free = new bool[n]; var stopped = new bool[n]; var level = new bool[n];
                for (int k = 0; k < n; k++)
                {
                    var sec = m.Data.Sections[m.SectionAt(k)];
                    float half = m.Half[k], lim = m.VergeLimit(m.SectionAt(k), half);
                    want[k] = MathF.Max(lim + Extra, half + Room);
                    want[k] = MathF.Min(want[k], lim + Width);
                    // a gap is the ravine across the whole width: it does not narrow the ground before and after it
                    free[k] = !m.HasGroundAtU(m.U[k]) || (sgn < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge;
                    if (free[k]) { reach[k] = want[k]; continue; }
                    reach[k] = lim;
                    if (sec.Ceiling > 0) continue;
                    var (stepAt, lev) = StepOf(pieces, grid, p, k, sgn, half, lim);
                    level[k] = lev;
                    if (stepAt is { } step) { reach[k] = step; stopped[k] = true; continue; }
                    near.Clear();
                    foreach (var (op, j) in Near(grid, m.X[k], m.Z[k], 2f * want[k] + 6f))
                    {
                        var o = pieces[op];
                        float dx = o.X[j] - m.X[k], dz = o.Z[j] - m.Z[k];
                        if (sgn * (-dx * m.Tz[k] + dz * m.Tx[k]) > -30f && dx * dx + dz * dz < (2f * want[k] + 6f) * (2f * want[k] + 6f)) near.Add((op, j));
                    }
                    marks.Clear();
                    foreach (var z in zones) { float dx = z.X - m.X[k], dz = z.Z - m.Z[k], r = z.R + want[k] + 1f; if (dx * dx + dz * dz < r * r) marks.Add(z); }
                    for (float d = lim + 0.5f; d <= want[k] + 0.01f; d += 0.5f)
                    {
                        if (Blocked(pieces, near, marks, p, k, sgn, d)) { stopped[k] = true; break; }
                        reach[k] = d;
                    }
                }
                int span = (int)MathF.Ceiling(28f / Taper / ds);
                for (int k = 0; k < n; k++)
                {
                    var sec = m.Data.Sections[m.SectionAt(k)];
                    float half = m.Half[k], lim = m.VergeLimit(m.SectionAt(k), half), g = reach[k];
                    if ((sgn < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge) continue;
                    // the edge narrows gradually toward a narrow place; not across a stretch where another road lies level beside this one (a mouth:
                    // the ground is that road's there, and wide again right after it)
                    for (int dir = -1; dir <= 1 && !level[k]; dir += 2)
                        for (int j = 1; j <= span && !level[Ix(k + dir * j)]; j++)
                            g = MathF.Min(g, reach[Ix(k + dir * j)] + j * ds * Taper);
                    g = MathF.Max(g, half + LeastRoom);
                    side.Land[k] = MathF.Round(g - lim, 1);
                    g = lim + side.Land[k];
                    side.Bank[k] = !free[k] && sec.Ceiling <= 0 && (stopped[k] || g < want[k] - 1.5f || g < half + 15f);
                    if (stopped[k]) side.Stopped[k] = true;
                    if (sec.VergeGround == "frozen")
                    {
                        float inside = 0f;
                        for (int j = -8; j <= 8; j++) inside = MathF.Max(inside, sgn * m.CurvatureAt(Ix(k + j)));
                        side.Ice[k] = inside <= 1f / InsideRadius;
                    }
                }
            }
        }
        // a few metres of bank on their own, far out, are only a wobble of the edge
        foreach (var (p, r) in pieces.Zip(res))
            foreach (int sgn in new[] { -1, 1 })
            {
                var b = (sgn < 0 ? r.Left : r.Right).Bank;
                for (int k = 0; k < b.Length; k++)
                {
                    if (!b[k]) continue;
                    int e = k; bool far = true;
                    while (e < b.Length && b[e]) { far &= !(sgn < 0 ? r.Left : r.Right).Stopped[e] && p.VergeLimit(p.SectionAt(e), p.Half[e]) + (sgn < 0 ? r.Left : r.Right).Land[e] >= p.Half[e] + 15f; e++; }
                    if (e - k < 6 && far) for (int j = k; j < e; j++) b[j] = false;
                    k = e;
                }
            }
        // no bank where another piece's ground (as wide as it came out above) takes over
        for (int p = 0; p < pieces.Length && pieces.Length > 1; p++)
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var side = sgn < 0 ? res[p].Left : res[p].Right;
                for (int k = 0; k < side.Bank.Length; k++)
                    if (side.Bank[k] && HandsOver(pieces, res, grid, p, k, sgn, pieces[p].VergeLimit(pieces[p].SectionAt(k), pieces[p].Half[k]) + side.Land[k])) side.Bank[k] = false;
            }
        return res;
    }

    private static IEnumerable<(int P, int J)> Near(Dictionary<long, List<(int P, int J)>> grid, float x, float z, float r)
    {
        int cx = (int)MathF.Floor(x / Cell), cz = (int)MathF.Floor(z / Cell), c = (int)MathF.Ceiling(r / Cell);
        for (int gx = -c; gx <= c; gx++)
            for (int gz = -c; gz <= c; gz++)
                if (grid.TryGetValue(Key(cx + gx, cz + gz), out var l))
                    foreach (var e in l) yield return e;
    }

    /// <summary>Arc distance along a piece between two samples.</summary>
    private static float Along(RallyTrackModel m, int a, int b)
    {
        float d = MathF.Abs(m.S[a] - m.S[b]);
        return m.IsOpen ? d : MathF.Min(d, m.Length - d);
    }

    /// <summary>True when the spot <paramref name="d"/> m beside sample <paramref name="k"/> belongs to something else: a landmark, past the centre of the
    /// bend, or nearer to another stretch (or another road's ground) than to this one, at any height: land never becomes a deck over another road.</summary>
    private static bool Blocked(RallyTrackModel[] pieces, List<(int P, int J)> near, List<(float X, float Z, float R)> zones, int p, int k, int sgn, float d)
    {
        var m = pieces[p];
        float x = m.X[k] - m.Tz[k] * sgn * d, z = m.Z[k] + m.Tx[k] * sgn * d, room = d - m.Half[k];
        if (sgn * m.CurvatureAt(k) * d > 0.8f) return true;
        foreach (var (zx, zz, zr) in zones) { float dx = x - zx, dz = z - zz; if (dx * dx + dz * dz < (zr + 0.5f) * (zr + 0.5f)) return true; }
        foreach (var (op, j) in near)
        {
            var o = pieces[op];
            float dx = x - o.X[j], dz = z - o.Z[j], dist = dx * dx + dz * dz;
            if (dist > 1800f) continue;
            dist = MathF.Sqrt(dist);
            if (op == p && Along(m, j, k) < 90f)
            {
                // the same bend: past its centre another part of the road is nearer
                if (dist < d - 0.3f) return true;
                continue;
            }
            float theirs = MathF.Max(o.VergeLimit(o.SectionAt(j), o.Half[j]), o.Half[j] + room);
            if (dist < theirs + 0.5f) return true;
        }
        return false;
    }

    /// <summary>The ground beside the road is never pulled in to less than this (m): the bank of a road that splits off a step higher or lower.</summary>
    private const float LeastRoom = 2.2f;

    /// <summary>Where another piece's road lies in this one's verge a step higher or lower (a shortcut just past its mouth, before the two are a verge
    /// apart): the ground ends just before it (null: none). Level: another road lies there at this one's height (its mouth).</summary>
    private static (float? Step, bool Level) StepOf(RallyTrackModel[] pieces, Dictionary<long, List<(int P, int J)>> grid, int p, int k, int sgn, float half, float lim)
    {
        var m = pieces[p];
        if (pieces.Length < 2) return (null, false);
        bool level = false;
        List<(int P, int J)>? near = null;
        for (float d = half + 0.5f; d <= lim; d += 0.5f)
        {
            var q = m.PositionAt(m.S[k], sgn * d);
            near ??= Near(grid, m.X[k], m.Z[k], lim + 14f).Where(e => e.P != p).ToList();
            foreach (var (op, j) in near)
            {
                var o = pieces[op];
                float dx = q.X - o.X[j], dz = q.Z - o.Z[j], along = dx * o.Tx[j] + dz * o.Tz[j], lat = -dx * o.Tz[j] + dz * o.Tx[j];
                if (MathF.Abs(along) > 1.1f || MathF.Abs(lat) > o.Half[j] + 0.6f || !o.HasGroundAtU(o.U[j])) continue;
                float dy = MathF.Abs(o.PositionAt(o.S[j], lat).Y - q.Y);
                if (dy > 0.6f && dy < RallyTrackValidator.MinBridgeHeight) return (MathF.Max(d - 0.5f, half + LeastRoom), level);
                level |= dy <= 0.6f;
            }
        }
        return (null, level);
    }

    /// <summary>True when the ground of another piece takes over at the end of this one's (level with it: a mouth).</summary>
    private static bool HandsOver(RallyTrackModel[] pieces, (Side Left, Side Right)[] land, Dictionary<long, List<(int P, int J)>> grid, int p, int k, int sgn, float g)
    {
        var m = pieces[p];
        // the bank's face would stand on another road that the kart takes there: nearly level (JingleRally.OntoHigherPiece) or a step below. A road higher
        // than a step up is a deck beside the ground: the bank stands at its foot, and just a step higher that deck's own side is the stop
        for (float d = g - BankInset; d < g; d += BankInset)
        {
            var q = m.PositionAt(m.S[k], sgn * d);
            foreach (var (op, j) in Near(grid, q.X, q.Z, 14f))
            {
                if (op == p) continue;
                var o = pieces[op];
                float dx = q.X - o.X[j], dz = q.Z - o.Z[j], lat = -dx * o.Tz[j] + dz * o.Tx[j];
                if (MathF.Abs(dx * o.Tx[j] + dz * o.Tz[j]) > 1.1f || MathF.Abs(lat) > o.Half[j] || !o.HasGroundAtU(o.U[j])) continue;
                if (o.PositionAt(o.S[j], lat).Y - q.Y is > -1.4f and < 0.75f and var dy)
                {
                    if (dy < 0.3f) return true;
                    (sgn < 0 ? land[p].Left : land[p].Right).Hidden[k] = true;
                    return false;
                }
            }
        }
        for (float d = g; d <= g + 0.81f; d += 0.8f)      // at the edge and just past it
        {
            bool level = false;
            var q = m.PositionAt(m.S[k], sgn * d);
            foreach (var (op, j) in Near(grid, q.X, q.Z, 24f))
            {
                if (op == p) continue;
                var o = pieces[op];
                float dx = q.X - o.X[j], dz = q.Z - o.Z[j], along = dx * o.Tx[j] + dz * o.Tz[j], lat = -dx * o.Tz[j] + dz * o.Tx[j];
                if (MathF.Abs(along) > 1.1f || !o.HasGroundAtU(o.U[j])) continue;
                float dy = MathF.Abs(o.PositionAt(o.S[j], lat).Y - q.Y), a = MathF.Abs(lat);
                if (a <= o.VergeLimit(o.SectionAt(j), o.Half[j]) + (lat < 0 ? land[op].Left : land[op].Right).Land[j] - 0.2f && dy <= 0.6f) { level = true; break; }
            }
            if (!level) return false;
        }
        return true;
    }
}
