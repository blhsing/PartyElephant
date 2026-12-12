using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The ground of a rally track: rolling snow hills that are pushed down around every road (a cornice drop beyond the end of the verge, so
/// the sim's "ground ends here" is a real edge), dipped into a ravine under every gap, flattened at frozen lakes and rising to a wall of
/// mountains at the rim. <see cref="Height"/> is the one truth used by the mesh, the props and the supports under raised roads, so a tree
/// never floats and a pylon always reaches the snow. Pure data (no scene nodes), deterministic.
/// </summary>
public sealed class RallyTerrain
{
    public const float Cell = 6f;
    public const float Cornice = 1.3f;

    private struct Sample { public float X, Y, Z, Lim, Half; public byte Kind; public bool Ground; }
    private readonly List<Sample> _s = new();
    private readonly Dictionary<long, List<int>> _grid = new();
    private const float GridCell = 24f;

    private struct Pit { public float Cx, Cz, Tx, Tz, HL, HW, Floor; }
    private readonly List<Pit> _pits = new();

    public float MinX, MaxX, MinZ, MaxZ;
    public float Rim { get; }
    private readonly int _seed;
    private readonly float _cx, _cz, _rx, _rz;

    public const byte KSnow = 0, KGrass = 1, KFrozen = 2, KRock = 3;

    public RallyTerrain(RallyTrackModel main, int seed, float rim = 260f)
    {
        _seed = seed; Rim = rim;
        MinX = MinZ = float.MaxValue; MaxX = MaxZ = float.MinValue;
        foreach (var piece in main.Pieces)
        {
            for (int i = 0; i < piece.Count; i++)
            {
                int sec = piece.SectionAt(i);
                float lim = piece.VergeLimit(sec, piece.Half[i]);
                var sc = piece.Data.Sections[sec];
                byte kind = sc.VergeGround switch { "grass" => KGrass, "frozen" => KFrozen, "rock" => KRock, _ => KSnow };
                bool ground = piece.HasGroundAtU(piece.U[i]);
                var smp = new Sample { X = piece.X[i], Y = piece.Y[i], Z = piece.Z[i], Lim = lim, Half = piece.Half[i], Kind = kind, Ground = ground };
                _s.Add(smp);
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
                _pits.Add(new Pit { Cx = (pa.X + pb.X) / 2, Cz = (pa.Z + pb.Z) / 2, Tx = tx, Tz = tz, HL = len / 2, HW = Math.Max(pa.Half, pb.Half) + 7.5f, Floor = Math.Min(pa.Y, pb.Y) - 24f });
            }
        }
        for (int i = 0; i < _s.Count; i++) { var k = Key(_s[i].X, _s[i].Z); if (!_grid.TryGetValue(k, out var l)) _grid[k] = l = new(); l.Add(i); }
        _cx = (MinX + MaxX) / 2; _cz = (MinZ + MaxZ) / 2; _rx = (MaxX - MinX) / 2 + rim; _rz = (MaxZ - MinZ) / 2 + rim;
    }

    private static long Key(float x, float z) => ((long)(int)MathF.Floor(x / GridCell) << 32) ^ (uint)(int)MathF.Floor(z / GridCell);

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
        hills += Mg.Smooth((rimT - 0.35f) / 0.65f) * (30f + 70f * ridge);
        float h = hills;
        kind = KSnow; lakeW = 0;
        float best = float.MaxValue;
        int cx = (int)MathF.Floor(x / GridCell), cz = (int)MathF.Floor(z / GridCell);
        float lake = 0, lakeY = 0;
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
                    float e = Math.Max(0, d - s.Lim);
                    float cap = s.Y - Cornice + 0.38f * e;
                    if (cap < h) h = cap;
                    if (d < best) { best = d; kind = s.Kind; }
                    if (s.Kind == KFrozen)
                    {
                        float w = 1f - Mg.Smooth((d - 6f) / 40f);
                        if (w > lake) { lake = w; lakeY = s.Y - Cornice - 0.2f; }
                    }
                }
            }
        if (lake > 0) { h = Mathf.Lerp(h, lakeY, lake); lakeW = lake; }
        // ravines under the gaps
        foreach (var p in _pits)
        {
            float dx = x - p.Cx, dz = z - p.Cz;
            float al = Math.Abs(dx * p.Tx + dz * p.Tz) - p.HL, ac = Math.Abs(-dx * p.Tz + dz * p.Tx) - p.HW;
            float out2 = MathF.Sqrt(Math.Max(al, 0) * Math.Max(al, 0) + Math.Max(ac, 0) * Math.Max(ac, 0));
            float f = 1f - Mg.Smooth(out2 / 11f);
            if (f > 0) h = Mathf.Lerp(h, Math.Min(h, p.Floor + 6f * Noise(x * 0.3f, z * 0.3f, _seed)), f);
        }
        return h;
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

    /// <summary>Colour of the snow here (multiplies the snow shader's own look): lake blue, grass, rock, ravine shade. Alpha is the roughness code (1 matt, low glossy).</summary>
    public Color Tint(float x, float z, float height, byte kind, float lakeW)
    {
        var c = kind switch
        {
            KGrass => new Color(0.80f, 0.90f, 0.78f),
            KRock => new Color(0.74f, 0.76f, 0.84f),
            _ => new Color(1f, 1f, 1f),
        };
        float a = 1f;
        if (lakeW > 0.01f) { c = c.Lerp(new Color(0.70f, 0.88f, 1.0f), Math.Clamp(lakeW * 1.3f, 0, 1)); a = 1f - 0.8f * lakeW; }
        // mountains: grey rock showing through above the snow line
        float rockiness = Mg.Smooth((height - 24f) / 40f);
        c = c.Lerp(new Color(0.62f, 0.65f, 0.78f), rockiness * 0.7f);
        // ravines: blue-violet shade
        foreach (var p in _pits)
        {
            float dx = x - p.Cx, dz = z - p.Cz;
            float al = Math.Abs(dx * p.Tx + dz * p.Tz) - p.HL, ac = Math.Abs(-dx * p.Tz + dz * p.Tx) - p.HW;
            float out2 = MathF.Sqrt(Math.Max(al, 0) * Math.Max(al, 0) + Math.Max(ac, 0) * Math.Max(ac, 0));
            float f = 1f - Mg.Smooth(out2 / 12f);
            if (f > 0) c = c.Lerp(new Color(0.34f, 0.38f, 0.66f), f * 0.9f);
        }
        return new Color(c.R, c.G, c.B, a);
    }

    // ------------------------------------------------------------------ mesh

    /// <summary>The terrain as one mesh (snow shader, vertex colour = tint).</summary>
    public ArrayMesh BuildMesh()
    {
        float x0 = MinX - Rim, z0 = MinZ - Rim;
        int nx = (int)MathF.Ceiling((MaxX - MinX + 2 * Rim) / Cell) + 1, nz = (int)MathF.Ceiling((MaxZ - MinZ + 2 * Rim) / Cell) + 1;
        var h = new float[nx * nz]; var col = new Color[nx * nz];
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                float x = x0 + i * Cell, z = z0 + j * Cell;
                float y = Height(x, z, out byte kind, out float lake);
                h[j * nx + i] = y;
                var t = Tint(x, z, y, kind, lake);
                col[j * nx + i] = new Color(t.R, t.G, t.B, t.A).SrgbToLinear() with { A = t.A };
            }
        var verts = new Vector3[nx * nz]; var norms = new Vector3[nx * nz];
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                verts[j * nx + i] = new Vector3(x0 + i * Cell, h[j * nx + i], z0 + j * Cell);
                float hl = h[j * nx + Math.Max(0, i - 1)], hr = h[j * nx + Math.Min(nx - 1, i + 1)];
                float hd = h[Math.Max(0, j - 1) * nx + i], hu = h[Math.Min(nz - 1, j + 1) * nx + i];
                norms[j * nx + i] = new Vector3(hl - hr, 2 * Cell, hd - hu).Normalized();
            }
        var idx = new List<int>((nx - 1) * (nz - 1) * 6);
        for (int j = 0; j < nz - 1; j++)
            for (int i = 0; i < nx - 1; i++)
            {
                int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
                idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(b); idx.Add(d); idx.Add(c);
            }
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts; arr[(int)Mesh.ArrayType.Normal] = norms; arr[(int)Mesh.ArrayType.Color] = col; arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return mesh;
    }
}
