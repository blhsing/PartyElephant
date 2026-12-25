using System;
using System.Collections.Generic;
using PartyElephant.Core.Minigames;

// Plain (Godot-free) height field of the Jingle Rally ground; the unit tests compile this file too (tests\PartyElephant.Tests links
// game\src\Minigames\Rally\Logic\*.cs), so the "no snow above the road" rule is tested on the very numbers the TV draws.
namespace PartyElephant.Game.Minigames;

/// <summary>
/// The ground of a rally track: rolling snow hills that are pushed down around every road (a cornice drop beyond the end of the verge, so
/// the sim's "ground ends here" is a real edge), dipped into a ravine under every gap, flattened at frozen lakes and rising to a wall of
/// mountains at the rim. <see cref="Height"/> is the one truth used by the mesh, the props and the supports under raised roads, so a tree
/// never floats and a pylon always reaches the snow. <see cref="GridHeight"/> is the drawn mesh (4 m cells). Pure data, deterministic.
/// </summary>
public sealed class RallyTerrainField
{
    public const float Cell = 4f;
    public const float Cornice = 1.3f;
    public const byte KSnow = 0, KGrass = 1, KFrozen = 2, KRock = 3;

    private struct Sample { public float X, Y, Z, Lim, LimL, LimR, Half, Tx, Tz, Bank; public byte Kind; public bool Ground; }
    private struct Pit { public float Cx, Cz, Tx, Tz, HL, HW, Floor; }

    private readonly bool _legacy, _noEmbank;
    private readonly List<Sample> _s = new();
    private readonly Dictionary<long, List<int>> _grid = new();
    private const float GridCell = 24f;
    private readonly List<Pit> _pits = new();

    public float MinX, MaxX, MinZ, MaxZ;
    public float Rim { get; }
    private readonly int _seed;
    private readonly float _cx, _cz, _rx, _rz;

    /// <param name="legacy"><c>--rally-ground-old</c>: the pre-fix ground (unbanked reference, no clamp under the roads).</param>
    /// <param name="noEmbank"><c>--rally-old-supports</c>: no embankments under raised roads.</param>
    public RallyTerrainField(RallyTrackModel main, int seed, float rim = 260f, bool legacy = false, bool noEmbank = false)
    {
        _seed = seed; Rim = rim; _legacy = legacy; _noEmbank = noEmbank;
        MinX = MinZ = float.MaxValue; MaxX = MaxZ = float.MinValue;
        foreach (var piece in main.Pieces)
        {
            for (int i = 0; i < piece.Count; i++)
            {
                int sec = piece.SectionAt(i);
                float lim = piece.VergeLimit(sec, piece.Half[i]);
                // the drivable ground beside a verge ends at the land's end (RallyLand): the cornice drops there, on each side its own
                float limL = piece.GroundLimitAt(i, -1), limR = piece.GroundLimitAt(i, 1);
                var sc = piece.Data.Sections[sec];
                byte kind = sc.VergeGround switch { "grass" => KGrass, "frozen" => KFrozen, "rock" => KRock, _ => KSnow };
                bool ground = piece.HasGroundAtU(piece.U[i]);
                var smp = new Sample { X = piece.X[i], Y = piece.Y[i], Z = piece.Z[i], Lim = MathF.Max(limL, limR), LimL = limL, LimR = limR, Half = piece.Half[i], Tx = piece.Tx[i], Tz = piece.Tz[i], Bank = piece.Bank[i], Kind = kind, Ground = ground };
                _s.Add(smp);
                // the box of the drawn grid stays the verge's (the land lies well inside the rim)
                MinX = Math.Min(MinX, smp.X - lim); MaxX = Math.Max(MaxX, smp.X + lim);
                MinZ = Math.Min(MinZ, smp.Z - lim); MaxZ = Math.Max(MaxZ, smp.Z + lim);
            }
            foreach (var g in piece.Data.Gaps)
            {
                float sa = piece.SAtU(g.U0), sb = piece.SAtU(g.U1);
                var pa = piece.PositionAt(sa, 0); var pb = piece.PositionAt(sb, 0);
                float len = MathF.Sqrt((pb.X - pa.X) * (pb.X - pa.X) + (pb.Z - pa.Z) * (pb.Z - pa.Z));
                if (len < 0.5f) continue;
                float tx = (pb.X - pa.X) / len, tz = (pb.Z - pa.Z) / len;
                _pits.Add(new Pit { Cx = (pa.X + pb.X) / 2, Cz = (pa.Z + pb.Z) / 2, Tx = tx, Tz = tz, HL = len / 2, HW = PitHalf(piece, sa, sb, Math.Max(pa.Half, pb.Half)), Floor = Math.Min(pa.Y, pb.Y) - 24f });
            }
        }
        for (int i = 0; i < _s.Count; i++) { var k = Key(_s[i].X, _s[i].Z); if (!_grid.TryGetValue(k, out var l)) _grid[k] = l = new(); l.Add(i); }
        _cx = (MinX + MaxX) / 2; _cz = (MinZ + MaxZ) / 2; _rx = (MaxX - MinX) / 2 + rim; _rz = (MaxZ - MinZ) / 2 + rim;
    }

    /// <summary>Half width of the ravine under a gap: as wide as the ground on both sides of it (the land too), so a kart that comes to the gap out on the
    /// land falls into a hole it sees, not through the snow beside it.</summary>
    private static float PitHalf(RallyTrackModel p, float sa, float sb, float half)
    {
        float w = half + 7.5f;
        for (int i = 0; i < p.Count; i++)
        {
            float a = Math.Abs(p.S[i] - sa), b = Math.Abs(p.S[i] - sb);
            if (Math.Min(a, b) > 4f || !p.HasGroundAtU(p.U[i])) continue;
            w = MathF.Max(w, MathF.Max(p.GroundLimitAt(i, -1), p.GroundLimitAt(i, 1)) + 1f);
        }
        return w;
    }

    /// <summary>The height of the sim's ground (the banked plane, flat past half + 8 m) at a world position, seen from sample <paramref name="s"/>.</summary>
    private float RefY(in Sample s, float x, float z)
    {
        float lat = -(x - s.X) * s.Tz + (z - s.Z) * s.Tx;
        return _legacy ? s.Y : s.Y + s.Bank * Math.Clamp(lat, -s.Half - 8f, s.Half + 8f);
    }

    private static long Key(float x, float z) => ((long)(int)MathF.Floor(x / GridCell) << 32) ^ (uint)(int)MathF.Floor(z / GridCell);

    private static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3 - 2 * t); }
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    // ------------------------------------------------------------------ noise

    private static float H2(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
        }
    }

    private static float Noise(float x, float z, int seed)
    {
        int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
        float fx = x - ix, fz = z - iz;
        fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
        float a = H2(ix, iz, seed), b = H2(ix + 1, iz, seed), c = H2(ix, iz + 1, seed), d = H2(ix + 1, iz + 1, seed);
        return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz;
    }

    private float Fbm(float x, float z, float scale, int oct)
    {
        float s = 0, amp = 0.5f, f = scale, tot = 0;
        for (int o = 0; o < oct; o++) { s += Noise(x * f, z * f, _seed + o * 17) * amp; tot += amp; amp *= 0.5f; f *= 2.05f; }
        return s / tot;
    }

    // ------------------------------------------------------------------ height

    /// <summary>Distance beyond the rim box (0 inside).</summary>
    private float RimDist(float x, float z)
    {
        float dx = Math.Max(0, Math.Abs(x - _cx) - (_rx - Rim)), dz = Math.Max(0, Math.Abs(z - _cz) - (_rz - Rim));
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Terrain height at the world position.</summary>
    public float Height(float x, float z) => Height(x, z, out _, out _);

    public float Height(float x, float z, out byte kind, out float lakeW)
    {
        float rimD = RimDist(x, z);
        float rimT = Math.Clamp(rimD / Rim, 0, 1);
        float hills = 1.5f + 7.5f * (Fbm(x, z, 0.012f, 4) - 0.4f);
        // mountains at the rim
        float ridge = 1f - MathF.Abs(2f * Fbm(x + 300, z - 200, 0.006f, 3) - 1f);
        hills += Smooth((rimT - 0.35f) / 0.65f) * (30f + 70f * ridge);
        float h = hills;
        kind = KSnow; lakeW = 0;
        float best = float.MaxValue, bestE = float.MaxValue;
        bool capped = false;
        float drive = float.MaxValue;          // 0.3 m under the lowest drivable surface that covers this point: no embankment may rise above it
        int cx = (int)MathF.Floor(x / GridCell), cz = (int)MathF.Floor(z / GridCell);
        float lake = 0, lakeY = 0;
        var emb = new List<(float Y, int I)>(4);
        for (int gx = -3; gx <= 3; gx++)
            for (int gz = -3; gz <= 3; gz++)
            {
                if (!_grid.TryGetValue(((long)(cx + gx) << 32) ^ (uint)(cz + gz), out var list)) continue;
                foreach (int i in list)
                {
                    var s = _s[i];
                    float dx = x - s.X, dz = z - s.Z;
                    float d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d > s.Lim + 40f) continue;
                    float sLim = -dx * s.Tz + dz * s.Tx < 0f ? s.LimL : s.LimR;      // the side the point is on: its verge and land
                    float e = Math.Max(0, d - sLim);
                    float ry = RefY(s, x, z);                   // the drivable surface here: banked plane, then flat; the snow stays below it
                    float cap = ry - Cornice + 0.38f * e;
                    if (cap < h) { h = cap; capped = true; }
                    if (s.Ground && d <= sLim + 6f) drive = Math.Min(drive, ry - 0.35f + 0.2f * e);      // and just past its edge (the 4 m mesh reaches in)
                    if (s.Ground && d <= sLim + 60f)
                    {
                        // embankment: the ground climbs to the road edge in a rounded 1 : 1.6 slope, so a raised road sits on solid snow, not on legs
                        float ey = ry - Cornice - 0.62f * e - 0.0035f * e * e;
                        if (ey > h - 0.02f) emb.Add((ey, i));
                    }
                    if (e < bestE) bestE = e;
                    if (d < best) { best = d; kind = s.Kind; }
                    if (s.Kind == KFrozen)
                    {
                        float w = 1f - Smooth((d - 6f) / 40f);
                        if (w > lake) { lake = w; lakeY = s.Y - Cornice - 0.2f; }
                    }
                }
            }
        if (emb.Count > 0 && !_noEmbank)
        {
            float best2 = float.MinValue;
            foreach (var (ey, i) in emb)
            {
                if (ey <= best2) continue;
                // not where another, lower road passes under this one: that crossing is a bridge
                var s = _s[i]; bool under = false;
                for (int gx = -2; gx <= 2 && !under; gx++)
                    for (int gz = -2; gz <= 2 && !under; gz++)
                    {
                        if (!_grid.TryGetValue(((long)(cx + gx) << 32) ^ (uint)(cz + gz), out var l2)) continue;
                        foreach (int j in l2)
                        {
                            var o = _s[j];
                            if (o.Y > s.Y - 2.5f || !o.Ground) continue;
                            float ddx = x - o.X, ddz = z - o.Z;
                            if (ddx * ddx + ddz * ddz < (o.Lim + 2f) * (o.Lim + 2f)) { under = true; break; }
                        }
                    }
                if (!under) best2 = ey;
            }
            if (best2 > h) { h = Math.Min(best2, Math.Max(h, drive)); capped = true; }
        }
        if (lake > 0) { h = Lerp(h, lakeY, lake); lakeW = lake; }
        h += Relief(x, z, bestE, capped, lake);
        if (drive < float.MaxValue && !_legacy) h = Math.Min(h, drive);      // whatever else shaped the ground (a flat lake, the relief): never above a drivable surface
        // ravines under the gaps
        foreach (var p in _pits)
        {
            float dx = x - p.Cx, dz = z - p.Cz;
            float al = Math.Abs(dx * p.Tx + dz * p.Tz) - p.HL, ac = Math.Abs(-dx * p.Tz + dz * p.Tx) - p.HW;
            float out2 = MathF.Sqrt(Math.Max(al, 0) * Math.Max(al, 0) + Math.Max(ac, 0) * Math.Max(ac, 0));
            float f = 1f - Smooth(out2 / 11f);
            if (f > 0) h = Lerp(h, Math.Min(h, p.Floor + 6f * Noise(x * 0.3f, z * 0.3f, _seed)), f);
        }
        return h;
    }

    // wind blows along (0.8, 0.6): drifts are long in that direction
    private const float WX = 0.8f, WZ = 0.6f;

    /// <summary>
    /// Snow relief on top of the hills: gentle undulations (1 m), wind-sculpted drift ridges with sharp crests (0.7 m), small lumps (0.25 m)
    /// and a rounded bank along every road that sits low enough to be reached by the ground. Fades to nothing at the road edge (the cornice
    /// stays crisp) and on the frozen lake.
    /// </summary>
    private float Relief(float x, float z, float eRoad, bool capped, float lake)
    {
        float u = x * WX + z * WZ, v = -x * WZ + z * WX;               // u along the wind, v across it
        float big = (Fbm(x + 71, z - 33, 0.018f, 3) - 0.5f) * 2.6f;
        float rn = Noise(u * 0.035f, v * 0.16f, _seed + 91);
        float ridge = (1f - MathF.Abs(2f * rn - 1f)); ridge *= ridge;
        float drift = (ridge - 0.35f) * 1.5f * (0.4f + 0.6f * Noise(u * 0.01f, v * 0.02f, _seed + 5));
        float lump = (Fbm(x - 12, z + 47, 0.13f, 2) - 0.5f) * 0.9f;
        float w = Smooth(eRoad / 7f) * (1f - lake * 0.85f);
        float r = (big + drift + lump) * w;
        if (capped)
        {
            // a soft bank rolling along the road edge, a few metres beyond the verge
            float t = (eRoad - 3.2f) / 2.4f;
            r += 0.85f * MathF.Exp(-t * t) * (0.7f + 0.6f * Noise(u * 0.08f, v * 0.08f, _seed + 9)) * (1f - lake);
        }
        return r;
    }

    /// <summary>True when the position is inside (or just at the lip of) a ravine under a gap: nothing should be placed there.</summary>
    public bool InPit(float x, float z, float margin = 3f)
    {
        foreach (var p in _pits)
        {
            float dx = x - p.Cx, dz = z - p.Cz;
            if (Math.Abs(dx * p.Tx + dz * p.Tz) < p.HL + margin + 5f && Math.Abs(-dx * p.Tz + dz * p.Tx) < p.HW + margin + 5f) return true;
        }
        return false;
    }

    /// <summary>How deep in a ravine's shade the position is (0 outside, up to 1 at the bottom): the tint darkens it.</summary>
    public float PitShade(float x, float z)
    {
        float best = 0;
        foreach (var p in _pits)
        {
            float dx = x - p.Cx, dz = z - p.Cz;
            float al = Math.Abs(dx * p.Tx + dz * p.Tz) - p.HL, ac = Math.Abs(-dx * p.Tz + dz * p.Tx) - p.HW;
            float out2 = MathF.Sqrt(Math.Max(al, 0) * Math.Max(al, 0) + Math.Max(ac, 0) * Math.Max(ac, 0));
            best = Math.Max(best, 1f - Smooth(out2 / 12f));
        }
        return best;
    }

    // ------------------------------------------------------------------ the drawn grid

    /// <summary>Origin and size of the drawn grid (<see cref="Cell"/> m vertices over the track's box plus the rim).</summary>
    public (float X0, float Z0, int Nx, int Nz) GridBox()
    {
        float x0 = MinX - Rim, z0 = MinZ - Rim;
        int nx = (int)MathF.Ceiling((MaxX - MinX + 2 * Rim) / Cell) + 1, nz = (int)MathF.Ceiling((MaxZ - MinZ + 2 * Rim) / Cell) + 1;
        return (x0, z0, nx, nz);
    }

    /// <summary>The height of the drawn mesh at (x, z) computed from <see cref="Height"/> at the corners of its grid cell (the two triangles
    /// p-q-r and q-t-r the mesh builder emits); NaN outside the grid. The same as <c>RallyTerrain.MeshHeight</c> without building the mesh.</summary>
    public float GridHeight(float x, float z)
    {
        var (x0, z0, nx, nz) = GridBox();
        float gx = (x - x0) / Cell, gz = (z - z0) / Cell;
        int i = (int)MathF.Floor(gx), j = (int)MathF.Floor(gz);
        if (i < 0 || j < 0 || i >= nx - 1 || j >= nz - 1) return float.NaN;
        float fx = gx - i, fz = gz - j;
        float Hc(int a, int b)
        {
            long key = ((long)a << 32) ^ (uint)b;
            if (_corners.TryGetValue(key, out float h)) return h;
            return _corners[key] = Height(x0 + a * Cell, z0 + b * Cell);
        }
        float hp = Hc(i, j), hq = Hc(i + 1, j), hr = Hc(i, j + 1), ht = Hc(i + 1, j + 1);
        return fx + fz <= 1f ? hp + fx * (hq - hp) + fz * (hr - hp) : ht + (1 - fx) * (hr - ht) + (1 - fz) * (hq - ht);
    }

    private readonly Dictionary<long, float> _corners = new();

    /// <summary>The deepest drop (m) under a road's edge that a snow skirt closes; deeper is a bridge, a ravine's lip or a deck over a lower road.</summary>
    public const float SkirtMax = 8f;
    /// <summary>How far (m) a skirt reaches into the drawn terrain, so the 4 m mesh between its columns never shows a slit under it.</summary>
    public const float SkirtSink = 0.7f;

    /// <summary>
    /// The bottom of the snow skirt that closes the drop under a verge's cornice: a road edge whose slab bottom (<paramref name="slabY"/>) is above the
    /// drawn terrain mesh at its foot (x, z) showed a band of the gingerbread slab and a slit of sky between the road and the snow, on raised
    /// stretches like Yeti Ridge whose embankment falls away from the edge. NaN when none is needed (the terrain reaches the slab) or the drop is
    /// deeper than <see cref="SkirtMax"/> (the road spans open air there).
    /// </summary>
    public float SkirtBottom(float x, float z, float slabY)
    {
        float g = GridHeight(x, z);
        if (float.IsNaN(g) || g >= slabY - 0.02f || slabY - g > SkirtMax) return float.NaN;
        return g - SkirtSink;
    }

    /// <summary>
    /// The skirt of one segment of a road edge, from the cornice foot (slab bottoms <paramref name="slab0"/>, <paramref name="slab1"/>) down to a straight
    /// bottom edge between the outer points (x0, z0) and (x1, z1): the terrain is sampled at nine points along it (the 4 m mesh bends between the
    /// segment's ends), and the bottom runs <see cref="SkirtSink"/> under the lowest of them, so no slit opens anywhere along the segment. False when the
    /// terrain reaches the slab all along (no skirt) or the edge spans open air (a bridge or a ravine's lip: deeper than <see cref="SkirtMax"/>).
    /// </summary>
    public bool SkirtEdge(float x0, float z0, float slab0, float x1, float z1, float slab1, out float bottom0, out float bottom1)
    {
        bottom0 = slab0; bottom1 = slab1;
        float low = float.MaxValue;
        bool need = false;
        for (int k = 0; k <= 8; k++)
        {
            float f = k / 8f, g = GridHeight(x0 + (x1 - x0) * f, z0 + (z1 - z0) * f), slab = slab0 + (slab1 - slab0) * f;
            if (float.IsNaN(g)) continue;
            if (slab - g > SkirtMax) return false;
            if (g < slab - 0.02f) need = true;
            low = MathF.Min(low, g);
        }
        if (!need) return false;
        bottom0 = MathF.Min(slab0, low - SkirtSink); bottom1 = MathF.Min(slab1, low - SkirtSink);
        return true;
    }

    /// <summary>How far (m) the flat far plane lies under the lowest drivable surface.</summary>
    public const float FarPlaneMargin = 1.5f;

    /// <summary>
    /// Height of the flat snow plane drawn beyond the terrain mesh (so the horizon is never bare): <see cref="FarPlaneMargin"/> under the
    /// lowest road or drivable verge of any piece, and never above -0.2 m. It used to lie at -0.2 m everywhere, so a road at height 0 banked
    /// into a hairpin (Santa's Workshop Run, Penguin Point: the inside lane 1.9 m down, its verge 3.4 m) ran under a sheet of snow that
    /// buried the karts to their seats.
    /// </summary>
    public static float FarPlaneY(RallyTrackModel main)
    {
        float lo = -0.2f;
        foreach (var p in main.Pieces)
            for (float s = 0; s < p.Length; s += 2f)
            {
                var c = p.PositionAt(s, 0);
                if (!c.HasGround) continue;
                float lim = p.VergeLimit(p.SectionAt(Math.Min(p.Count - 1, (int)(s / p.Length * p.Count))), c.Half);
                foreach (float d in new[] { -lim, -c.Half, 0f, c.Half, lim })
                    lo = MathF.Min(lo, p.PositionAt(s, d).Y - FarPlaneMargin);
            }
        return lo;
    }
}
