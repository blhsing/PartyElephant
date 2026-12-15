using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>Small deterministic noise and mesh helpers shared by the arena builders.</summary>
public static class PopNoise
{
    public static float Hash(float x, float z)
    {
        float h = MathF.Sin(x * 127.1f + z * 311.7f) * 43758.5453f;
        return h - MathF.Floor(h);
    }
    public static float Hash3(float x, float y, float z)
    {
        float h = MathF.Sin(x * 127.1f + y * 311.7f + z * 74.7f) * 43758.5453f;
        return h - MathF.Floor(h);
    }
    public static float Value(float x, float z)
    {
        float ix = MathF.Floor(x), iz = MathF.Floor(z), fx = x - ix, fz = z - iz;
        fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
        return Mathf.Lerp(Mathf.Lerp(Hash(ix, iz), Hash(ix + 1, iz), fx), Mathf.Lerp(Hash(ix, iz + 1), Hash(ix + 1, iz + 1), fx), fz);
    }
    public static float Value3(Vector3 p)
    {
        float ix = MathF.Floor(p.X), iy = MathF.Floor(p.Y), iz = MathF.Floor(p.Z), fx = p.X - ix, fy = p.Y - iy, fz = p.Z - iz;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        float L(float a, float b, float t) => a + (b - a) * t;
        float x00 = L(Hash3(ix, iy, iz), Hash3(ix + 1, iy, iz), fx), x10 = L(Hash3(ix, iy + 1, iz), Hash3(ix + 1, iy + 1, iz), fx);
        float x01 = L(Hash3(ix, iy, iz + 1), Hash3(ix + 1, iy, iz + 1), fx), x11 = L(Hash3(ix, iy + 1, iz + 1), Hash3(ix + 1, iy + 1, iz + 1), fx);
        return L(L(x00, x10, fy), L(x01, x11, fy), fz);
    }
    public static float Fbm(float x, float z) => Value(x, z) * 0.55f + Value(x * 2.1f + 7.3f, z * 2.1f + 1.7f) * 0.3f + Value(x * 4.3f + 3.1f, z * 4.3f + 9.4f) * 0.15f;
    public static float Fbm3(Vector3 p) => Value3(p) * 0.55f + Value3(p * 2.1f + new Vector3(7.3f, 1.7f, 3.1f)) * 0.3f + Value3(p * 4.3f + new Vector3(3.1f, 9.4f, 2.2f)) * 0.15f;
}

public static class PopMeshUtil
{
    /// <summary>A noise-displaced sphere (rocks, snow puffs, boulders) with smooth normals, vertex colour white. <paramref name="rough"/> displacement amount,
    /// <paramref name="freq"/> noise frequency, <paramref name="flat"/> squash of the bottom (base cut so it sits on the ground).</summary>
    public static ArrayMesh Blob(int seed, int lat, int lon, float rough, float freq, float flatBottom, Color? col = null, float facet = 0f)
    {
        var verts = new Vector3[(lat + 1) * (lon + 1)];
        var cols = new Color[verts.Length];
        var lc = (col ?? Colors.White).SrgbToLinear();
        for (int i = 0; i <= lat; i++)
        {
            float th = MathF.PI * i / lat;
            for (int j = 0; j <= lon; j++)
            {
                float ph = MathF.Tau * (j % lon) / lon;
                var d = new Vector3(MathF.Sin(th) * MathF.Cos(ph), MathF.Cos(th), MathF.Sin(th) * MathF.Sin(ph));
                float n = PopNoise.Fbm3(d * freq + new Vector3(seed * 13.7f, seed * 3.1f, seed * 7.9f));
                float r = 1f + (n - 0.5f) * 2f * rough;
                if (facet > 0) r = MathF.Round(r / facet) * facet * 0.5f + r * 0.5f;
                var p = d * r;
                if (p.Y < 0) p.Y *= flatBottom;
                verts[i * (lon + 1) + j] = p;
                cols[i * (lon + 1) + j] = lc;
            }
        }
        return Grid(verts, cols, lat, lon);
    }

    public static ArrayMesh Grid(Vector3[] verts, Color[] cols, int rows, int colsN)
    {
        var norms = new Vector3[verts.Length];
        var idx = new List<int>();
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < colsN; j++)
            {
                int a = i * (colsN + 1) + j, b = a + 1, c = a + colsN + 1, d = c + 1;
                idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(b); idx.Add(d); idx.Add(c);
            }
        for (int k = 0; k < idx.Count; k += 3)
        {
            var n = (verts[idx[k + 1]] - verts[idx[k]]).Cross(verts[idx[k + 2]] - verts[idx[k]]);
            norms[idx[k]] += n; norms[idx[k + 1]] += n; norms[idx[k + 2]] += n;
        }
        for (int k = 0; k < norms.Length; k++) norms[k] = norms[k].LengthSquared() < 1e-12f ? Vector3.Up : norms[k].Normalized();
        // seam: the last column repeats the first
        for (int i = 0; i <= rows; i++) { var m = (norms[i * (colsN + 1)] + norms[i * (colsN + 1) + colsN]).Normalized(); norms[i * (colsN + 1)] = m; norms[i * (colsN + 1) + colsN] = m; }
        // godot front faces are clockwise: flip our (counter-clockwise from outside) winding
        var flipped = new int[idx.Count];
        for (int k = 0; k < idx.Count; k += 3) { flipped[k] = idx[k]; flipped[k + 1] = idx[k + 2]; flipped[k + 2] = idx[k + 1]; }
        for (int k = 0; k < norms.Length; k++) norms[k] = -norms[k];
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts;
        arr[(int)Mesh.ArrayType.Normal] = norms;
        arr[(int)Mesh.ArrayType.Color] = cols;
        arr[(int)Mesh.ArrayType.Index] = flipped;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return mesh;
    }
}

public sealed partial class PopArenaScene
{
    private float _cell, _ext;
    private int _n;
    private float[] _h = [], _rel = [];
    private readonly List<(float X, float Z, float R, int Plate)> _plateHoles = new();
    private readonly List<PopElementRt> _trapHoles = new();

    private static bool TerrainFloor(PopFloor f) => f.LiftPeriod <= 0f && f.TrapPeriod <= 0f && f.Support is not ("ice" or "bridge" or "cable") && !f.Id.Contains("carousel");

    private static bool RampH(PopRamp r, float x, float z, out float y)
    {
        float s = MathF.Sin(r.Heading), c = MathF.Cos(r.Heading), dx = x - r.X, dz = z - r.Z;
        float v = dx * s - dz * c, u = dx * c + dz * s;
        y = 0;
        if (v < 0f || v > r.Length || MathF.Abs(u) > r.Width * 0.5f) return false;
        y = r.Y0 + (r.Y1 - r.Y0) * (v / r.Length);
        return true;
    }

    private static bool SpiralH(PopSpiral sp, float x, float z, out float y)
    {
        float dx = x - sp.Cx, dz = z - sp.Cz, rho = MathF.Sqrt(dx * dx + dz * dz);
        y = 0;
        if (MathF.Abs(rho - sp.Radius) > sp.Width * 0.5f) return false;
        float ang = MathF.Atan2(dx, -dz);
        float rel = sp.Sweep >= 0 ? PopGeom.Wrap(ang - sp.A0) : PopGeom.Wrap(sp.A0 - ang);
        if (rel < 0) rel += MathF.Tau;
        float f = rel / MathF.Abs(sp.Sweep);
        if (f > 1f) return false;
        y = sp.Y0 + (sp.Y1 - sp.Y0) * f;
        return true;
    }

    /// <summary>The static ground height of the sim at a point (terrain-type floors, ramps and spirals; 0 elsewhere).</summary>
    private float SimH(float x, float z)
    {
        float best = 0f;
        foreach (var f in Model.Floors) if (f.Y > best && TerrainFloor(f) && PopGeom.Contains(f, x, z)) best = f.Y;
        foreach (var r in Model.Ramps) if (RampH(r, x, z, out float y) && y > best) best = y;
        foreach (var s in Model.Spirals) if (SpiralH(s, x, z, out float y) && y > best) best = y;
        return best;
    }

    private bool InFootprint(float x, float z) => PopDecor.InFootprint(Model, x, z);

    /// <summary>True within <paramref name="pad"/> m of the toy train's track bed (its loop of <c>radius</c> ± <c>width</c>/2): dressing, props and puddles keep out.</summary>
    public bool NearTrack(float x, float z, float pad)
    {
        foreach (var e in Model.Elements)
        {
            if (e.Code != PopEl.Train) continue;
            float rr = MathF.Sqrt(x * x + z * z);
            if (MathF.Abs(rr - e.Data.V("radius", 58f)) < e.Data.V("width", 5f) * 0.5f + 0.4f + pad) return true;
        }
        return false;
    }

    private bool InHole(float x, float z, float pad = 0f)
    {
        foreach (var h in _plateHoles) { float dx = x - h.X, dz = z - h.Z; if (dx * dx + dz * dz <= (h.R + pad) * (h.R + pad)) return true; }
        foreach (var t in _trapHoles) if (PopGeom.Contains(t.Data, x, z, pad)) return true;
        return false;
    }

    private (int, int, float, float) Cell(float x, float z)
    {
        float gx = (x + _ext) / _cell, gz = (z + _ext) / _cell;
        int ix = Math.Clamp((int)MathF.Floor(gx), 0, _n - 2), iz = Math.Clamp((int)MathF.Floor(gz), 0, _n - 2);
        return (ix, iz, Math.Clamp(gx - ix, 0, 1), Math.Clamp(gz - iz, 0, 1));
    }

    private float Bilinear(float[] a, float x, float z)
    {
        var (ix, iz, fx, fz) = Cell(x, z);
        float a00 = a[iz * _n + ix], a10 = a[iz * _n + ix + 1], a01 = a[(iz + 1) * _n + ix], a11 = a[(iz + 1) * _n + ix + 1];
        return Mathf.Lerp(Mathf.Lerp(a00, a10, fx), Mathf.Lerp(a01, a11, fx), fz);
    }

    /// <summary>Visual minus sim ground height on flat ground (0 on the asphalt, the ice patches, the carousel and under every element; up to about 0.45 on the
    /// snow banked at the glass).</summary>
    public float ReliefAt(float x, float z) => _rel.Length == 0 ? 0f : Bilinear(_rel, x, z);

    /// <summary>The visual terrain surface height at a point (sim height plus relief).</summary>
    public float HeightAt(float x, float z) => _h.Length == 0 ? 0f : Bilinear(_h, x, z);

    /// <summary>Height of the terrain MESH under a point: the same two triangles per cell the mesh is built from (not the bilinear blend of <see cref="HeightAt"/>).</summary>
    public float MeshHeightAt(float x, float z)
    {
        if (_h.Length == 0) return 0f;
        var (ix, iz, fx, fz) = Cell(x, z);
        float a = _h[iz * _n + ix], b = _h[iz * _n + ix + 1], c = _h[(iz + 1) * _n + ix], d = _h[(iz + 1) * _n + ix + 1];
        return fx + fz <= 1f ? a + fx * (b - a) + fz * (c - a) : d + (1f - fx) * (c - d) + (1f - fz) * (b - d);
    }

    /// <summary>Steepest mesh grade a grounded kart is drawn on (rise over run): the sim's climb limit (<see cref="PopArenaModel.MaxClimbGrade"/>).</summary>
    public const float RideMaxGrade = PopArenaModel.MaxClimbGrade;

    /// <summary>Rise over run of the terrain mesh triangle under a point.</summary>
    public float MeshGradeAt(float x, float z)
    {
        if (_h.Length == 0) return 0f;
        var (ix, iz, fx, fz) = Cell(x, z);
        float a = _h[iz * _n + ix], b = _h[iz * _n + ix + 1], c = _h[(iz + 1) * _n + ix], d = _h[(iz + 1) * _n + ix + 1];
        float gx = fx + fz <= 1f ? b - a : d - c, gz = fx + fz <= 1f ? c - a : d - b;
        return MathF.Sqrt(gx * gx + gz * gz) / _cell;
    }

    /// <summary>How far above the sim ground a grounded kart is drawn so its wheels sit exactly on the visible mesh. Where the sim ground is not the mesh (ice shelves, decks, ramps)
    /// the plain relief is used, and so it is on a mesh face steeper than a kart can climb (the bank of a hill or a ledge the kart stands in front of): a kart pushed against
    /// the side of a hill is drawn at its foot, never up the face.</summary>
    public float RideOffset(float x, float z, float simY)
    {
        if (_h.Length == 0) return 0f;
        float off = MeshHeightAt(x, z) - simY;
        return off > -0.05f && off < 8f && MeshGradeAt(x, z) <= RideMaxGrade ? MathF.Max(0f, off) : ReliefAt(x, z);
    }

    /// <summary>Powder puffs as boxes (x, z half extents, y bottom, y top) for the snow-over-wheels diagnostic.</summary>
    public readonly List<(float X, float Z, float Rot, float Ax, float Az, float Y0, float Y1)> SnowBlobs = new();

    /// <summary>Is the point inside any line-of-sight solid (dressing, drift, ice shelf)?</summary>
    public string SolidInfo(Vector3 p) { foreach (var v in _occ) if (v.Y1 > p.Y + 0.5f && v.Contains(new System.Numerics.Vector3(p.X, p.Y, p.Z))) return $"round={v.Round} c=({v.X:0.0},{v.Z:0.0}) h=({v.Hx:0.0},{v.Hz:0.0}) y={v.Y0:0.0}..{v.Y1:0.0}"; return ""; }

    public bool InsideSolid(Vector3 p, float pad = 0f)
    {
        foreach (var v in _occ) if (v.Y1 > p.Y + 0.5f && v.Contains(new System.Numerics.Vector3(p.X, p.Y, p.Z), pad)) return true;
        return false;
    }

    private void BuildTerrain()
    {
        float R = Radius;
        _cell = R <= 62f ? 1.0f : 1.25f;
        _ext = R + 1.4f;
        _n = (int)MathF.Ceiling(2 * _ext / _cell) + 1;
        _cell = 2 * _ext / (_n - 1);
        int N = _n;
        // ---- holes: trapdoors only (a broken ice plate stays cracked ice on solid ground, PopArenaModel.GroundAt)
        foreach (var e in Model.Elements)
            if (e.Kind == "trapdoor") _trapHoles.Add(e);
        var sim = new float[N * N];
        var flat = new float[N * N];
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                float x = -_ext + i * _cell, z = -_ext + j * _cell;
                sim[j * N + i] = SimH(x, z);
            }
        // flat mask: the vertex and its 5x5 neighbourhood are ground level and free of elements, then blurred twice
        var mask = new float[N * N];
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                float x = -_ext + i * _cell, z = -_ext + j * _cell;
                float rr = MathF.Sqrt(x * x + z * z);
                bool ok = rr < _ext && rr >= 30f && sim[j * N + i] < 0.02f && !InFootprint(x, z);
                if (ok)
                    for (int dj = -2; dj <= 2 && ok; dj++)
                        for (int di = -2; di <= 2; di++)
                        {
                            int a = i + di, b = j + dj;
                            if (a < 0 || b < 0 || a >= N || b >= N) continue;
                            if (sim[b * N + a] > 0.02f) { ok = false; break; }
                        }
                mask[j * N + i] = ok ? 1f : 0f;
            }
        // plateau mask: raised terrain floors away from their edges, ramps, the gingerbread roof and elements (gentle powder relief up there too)
        var pmask = new float[N * N];
        for (int j = 2; j < N - 2; j++)
            for (int i = 2; i < N - 2; i++)
            {
                int k = j * N + i;
                float h0 = sim[k];
                if (h0 < 0.5f) continue;
                float x = -_ext + i * _cell, z = -_ext + j * _cell;
                bool ok = !InFootprint(x, z);
                foreach (var r in Model.Ramps) if (ok && RampH(r, x, z, out _)) ok = false;
                foreach (var sp in Model.Spirals) if (ok && SpiralH(sp, x, z, out _)) ok = false;
                foreach (var f in Model.Floors) if (ok && (f.Material.StartsWith("gingerbread") || !TerrainFloor(f)) && PopGeom.Contains(f, x, z, 1.5f)) ok = false;
                for (int dj = -2; dj <= 2 && ok; dj++)
                    for (int di = -2; di <= 2; di++) if (MathF.Abs(sim[(j + dj) * N + i + di] - h0) > 0.01f) { ok = false; break; }
                pmask[k] = ok ? 1f : 0f;
            }
        for (int pass = 0; pass < 2; pass++)
        {
            var p2 = new float[N * N];
            for (int j = 1; j < N - 1; j++)
                for (int i = 1; i < N - 1; i++)
                {
                    float s = 0;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) s += pmask[(j + dj) * N + i + di];
                    p2[j * N + i] = pmask[j * N + i] > 0 ? s / 9f : 0f;
                }
            pmask = p2;
        }
        for (int pass = 0; pass < 2; pass++)
        {
            var m2 = new float[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float s = 0; int c = 0;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= N || b >= N) continue; s += mask[b * N + a]; c++; }
                    m2[j * N + i] = s / c;
                }
            mask = m2;
        }
        var simV = new float[N * N];
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                float s = 0; int c = 0;
                for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= N || b >= N) continue; s += sim[b * N + a]; c++; }
                { float mean = s / c, sv = sim[j * N + i]; simV[j * N + i] = mean - sv > 0.7f ? sv : MathF.Max(sv, mean); }   // never lift the low foot of a step: karts drive there
            }
        // ---- snow cover: the floors are plowed asphalt; the snow lies banked at the glass, dusts the feet and brows of the raised ground and lies in a few
        // thin wind-blown streaks. Never on an ice patch (the shader keeps the ice clear).
        var snow = new float[N * N];
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int k = j * N + i;
                float x = -_ext + i * _cell, z = -_ext + j * _cell, rr = MathF.Sqrt(x * x + z * z);
                float rim = Mathf.SmoothStep(R - 4.2f, R - 0.9f, rr);
                float dust = 0.24f * Mathf.SmoothStep(0.64f, 0.78f, PopNoise.Fbm(x * 0.06f + 9f, z * 0.06f + 2f));
                float brow = sim[k] > 0.3f ? 0.45f * (1f - pmask[k]) : 0f;
                float foot = sim[k] < 0.02f && simV[k] > 0.05f ? 0.5f : 0f;
                snow[k] = Math.Clamp(Math.Max(Math.Max(rim, dust), Math.Max(brow, foot)), 0f, 1f);
            }
        // blur once: soft edges for the dusting at the hill feet
        {
            var s2 = new float[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float acc = 0; int c = 0;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= N || b >= N) continue; acc += snow[b * N + a]; c++; }
                    s2[j * N + i] = Math.Max(snow[j * N + i] * 0.7f, acc / c);
                }
            snow = s2;
        }
        // ---- relief: only the snow is drifted (dunes, knolls, the bank at the glass); the asphalt is flat
        _rel = new float[N * N]; _h = new float[N * N];
        var knolls = new List<(float X, float Z, float R, float H)>();
        for (int k = 0; k < 34; k++)
        {
            float a = PopNoise.Hash(k, 1.3f) * MathF.Tau, rad = (0.36f + 0.62f * PopNoise.Hash(k, 7.7f)) * R;
            knolls.Add((MathF.Sin(a) * rad, -MathF.Cos(a) * rad, 3.5f + 5f * PopNoise.Hash(k, 3.3f), 0.26f + 0.4f * PopNoise.Hash(k, 9.1f)));
        }
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int k = j * N + i;
                float x = -_ext + i * _cell, z = -_ext + j * _cell, rr = MathF.Sqrt(x * x + z * z);
                // powder relief (Rally's drifted snow field, scaled to kart height): broad dunes, wind-carved crests, the pond banks, knolls
                float dune = 0.07f + 0.27f * PopNoise.Fbm(x * 0.07f, z * 0.07f) + 0.07f * MathF.Sin(x * 0.55f + 2.2f * PopNoise.Value(x * 0.1f, z * 0.1f) * 6f) * PopNoise.Value(x * 0.06f, z * 0.06f)
                    + 0.05f * PopNoise.Value(x * 0.45f + 3f, z * 0.45f);
                float kn = 0;
                foreach (var kl in knolls) { float dx = x - kl.X, dz = z - kl.Z, d2 = dx * dx + dz * dz; if (d2 < kl.R * kl.R * 9) kn += kl.H * MathF.Exp(-d2 / (kl.R * kl.R)); }
                float rimLift = rr > R - 4f ? 0.12f * Mathf.Clamp((rr - (R - 4f)) / 3f, 0, 1) : 0f;
                float sk = Mathf.SmoothStep(0.25f, 0.85f, snow[k]);
                float rel = mask[k] * sk * (dune + kn * 0.9f + rimLift) + pmask[k] * sk * (0.05f + 0.16f * PopNoise.Fbm(x * 0.11f + 4f, z * 0.11f));
                _rel[k] = rel;
                _h[k] = simV[k] + rel;
            }
        // ---- mesh
        // the drawn surface: _h, except under the gingerbread house (its roof deck is the summit, its walls the summit's sides): there the mesh
        // keeps the height of the ground around it (path or plateau), hidden inside the walls, so the 1 m grid's slope from the summit down to the
        // path cannot poke out through the walls. _h (every height query: cameras, karts, placement) is unchanged.
        var vh = _h;
        var summit = Model.Floors.FirstOrDefault(f => f.Id == "hillSummit");
        if (summit is not null && GlbProp.Exists(HillHouseGlb) && Model.Data.Landmarks.Any(l => l.Kind == "gingerbreadHouse"))
        {
            vh = (float[])_h.Clone();
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float x = -_ext + i * _cell, z = -_ext + j * _cell;
                    if (!PopGeom.Contains(summit, x, z, 0.05f)) continue;
                    float below = 0f;
                    foreach (var f in Model.Floors) if (f != summit && f.Y > below && TerrainFloor(f) && PopGeom.Contains(f, x, z)) below = f.Y;
                    foreach (var s in Model.Spirals) if (SpiralH(s, x, z, out float y) && y > below) below = y;
                    vh[j * N + i] = MathF.Min(_h[j * N + i], below);
                }
        }
        var verts = new Vector3[N * N];
        var cols = new Color[N * N];
        var norms = new Vector3[N * N];
        float cellInv = 1f / _cell;
        var fall = Model.Floors.FirstOrDefault(f => f.Id == "fallsShelf");
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int k = j * N + i;
                float x = -_ext + i * _cell, z = -_ext + j * _cell, rr = MathF.Sqrt(x * x + z * z);
                verts[k] = new Vector3(x, vh[k], z);
                float ice = 0;
                foreach (var zn in Model.Zones)
                    if (zn.Surface == RallySurface.Ice && zn.Shape == "disc")
                        ice = MathF.Max(ice, PopIceShapes.Weight(zn, x, z, 1.6f));     // a disc gets its natural lobed outline as a soft ramp (the shader adds the small bays)
                    else if (zn.Surface == RallySurface.Ice)
                        for (int s = 0; s < 5; s++)
                        {
                            float ox = s == 1 ? 0.5f : s == 2 ? -0.5f : 0, oz = s == 3 ? 0.5f : s == 4 ? -0.5f : 0;
                            if (PopGeom.Contains(zn, x + ox * _cell, z + oz * _cell)) ice += 0.2f;
                        }
                float wood = 0, bisc = 0;
                foreach (var r in Model.Ramps) if (r.Material.StartsWith("giftWrap") && RampH(r, x, z, out _)) wood = 1;
                foreach (var f in Model.Floors) if (f.Material.StartsWith("gingerbread") && PopGeom.Contains(f, x, z, 0.3f)) bisc = 1;
                if (fall is not null && PopGeom.Contains(fall, x, z)) ice = MathF.Max(ice, 0.45f);
                cols[k] = new Color(ice, wood, bisc, snow[k]);
                // normal from central differences of the visual surface
                float hl = vh[j * N + Math.Max(i - 1, 0)], hr = vh[j * N + Math.Min(i + 1, N - 1)], hu = vh[Math.Max(j - 1, 0) * N + i], hd = vh[Math.Min(j + 1, N - 1) * N + i];
                norms[k] = new Vector3(hl - hr, 2f * _cell, hu - hd).Normalized();
            }
        // steep faces (hill sides, ledge walls): jitter the vertices sideways so the outline reads as a natural, wind-shaped bank, not a blurred step
        for (int j = 1; j < N - 1; j++)
            for (int i = 1; i < N - 1; i++)
            {
                int k = j * N + i;
                float gx = (vh[k + 1] - vh[k - 1]) / (2f * _cell), gz = (vh[k + N] - vh[k - N]) / (2f * _cell);
                float g = MathF.Sqrt(gx * gx + gz * gz);
                if (g < 0.6f) continue;
                float x = verts[k].X, z = verts[k].Z;
                float n = (PopNoise.Fbm(x * 0.35f + 2f, z * 0.35f) - 0.5f) * 2f;
                float amt = Math.Clamp((g - 0.6f) / 1.2f, 0f, 1f) * 0.42f * _cell;
                verts[k] += new Vector3(-gx / g * n * amt, 0.12f * n * amt, -gz / g * n * amt);
            }
        var idx = new List<int>(N * N * 6);
        for (int j = 0; j < N - 1; j++)
            for (int i = 0; i < N - 1; i++)
            {
                float cx = -_ext + (i + 0.5f) * _cell, cz = -_ext + (j + 0.5f) * _cell;
                if (cx * cx + cz * cz > (_ext + _cell) * (_ext + _cell)) continue;
                if (InHole(cx, cz, 0.15f)) continue;
                int a = j * N + i, b = a + 1, c = a + N, d = c + 1;
                idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(b); idx.Add(d); idx.Add(c);
            }
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts;
        arr[(int)Mesh.ArrayType.Normal] = norms;
        arr[(int)Mesh.ArrayType.Color] = cols;
        arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        var tmat = PbrLib.Terrain();
        tmat.SetShaderParameter("arena_r", R);
        var ti = AddMi(_geo, "Terrain", mesh, tmat);
        ti.CustomAabb = new Aabb(new Vector3(-_ext, -2, -_ext), new Vector3(2 * _ext, 30, 2 * _ext));
        Log.Info("pop", $"terrain: {N}x{N} vertices, {idx.Count / 3} triangles, cell {_cell:0.00} m");

        BuildHolesAndPits();
        BuildIceShelves();
        BuildPuffs();
    }

    private void BuildHolesAndPits()
    {
        // under the broken plates and open trapdoors: dark water and a dark pit
        var pit = new MgMesh();
        var water = new Color("06090F");
        foreach (var h in _plateHoles) pit.Cyl(h.R + 0.5f, h.R + 0.5f, 0.1f, new Vector3(h.X, -0.04f, h.Z), water, 28);
        foreach (var t in _trapHoles)
        {
            var d = t.Data;
            pit.Box(new Vector3(d.Hx * 2 + 0.4f, 0.06f, d.Hz * 2 + 0.4f), new Vector3(d.X, -0.04f, d.Z), new Color("120C08"), new Vector3(0, -Mathf.RadToDeg(d.Heading), 0));
        }
        if (pit.VertexCount == 0) return;
        AddMi(_geo, "Pits", pit.Build(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.05f, Metallic = 0.3f }, shadow: false);
    }

    /// <summary>Glacier shelves grown out of the dome wall: faceted ice slabs with a buttress down to the ground and icicles under them.</summary>
    private void BuildIceShelves()
    {
        var ice = new MgMesh(); var spikes = new MgMesh();
        int seed = 0;
        foreach (var f in Model.Floors)
        {
            if (f.Support != "ice") continue;
            seed++;
            int P = 20;
            var outward = new Vector3(f.X, 0, f.Z).Normalized();
            var top = new Vector3[P]; var bot = new Vector3[P];
            for (int i = 0; i < P; i++)
            {
                float a = MathF.Tau * i / P;
                // a rounded rectangle outline a little bigger than the floor
                float ca = MathF.Cos(a), sa = MathF.Sin(a);
                float ex = MathF.Sign(ca) * MathF.Pow(MathF.Abs(ca), 0.35f), ez = MathF.Sign(sa) * MathF.Pow(MathF.Abs(sa), 0.35f);
                float j = 1f + 0.12f * PopNoise.Hash(i + seed * 31, 2.2f);
                var local = new Vector3(ex * (f.Hx + 0.35f) * j, 0, ez * (f.Hz + 0.35f) * j);
                var w = new Vector3(f.X, f.Y, f.Z) + local;
                top[i] = new Vector3(w.X, f.Y, w.Z);
                var inward = new Vector3(f.X - w.X, 0, f.Z - w.Z).Normalized();
                bool wallSide = local.Normalized().Dot(new Vector3(outward.X, 0, outward.Z)) > 0.55f;
                float depth = 2.0f + 1.8f * PopNoise.Hash(i, seed * 3.3f);
                if (wallSide) bot[i] = new Vector3(w.X + outward.X * 2.2f, 0.15f, w.Z + outward.Z * 2.2f);
                else bot[i] = new Vector3(w.X + inward.X * 1.6f, f.Y - depth, w.Z + inward.Z * 1.6f);
            }
            var c = new Color("FFFFFF");
            var ctop = new Vector3(f.X, f.Y, f.Z);
            for (int i = 0; i < P; i++)
            {
                int j = (i + 1) % P;
                ice.Tri(ctop, top[i], top[j], c, false, Vector3.Up);
                ice.Quad(top[i], bot[i], bot[j], top[j], c, false, (top[i] + top[j]) * 0.5f - ctop);
                var cb = new Vector3(f.X, f.Y - 3.2f, f.Z);
                ice.Tri(cb, bot[j], bot[i], c, false, Vector3.Down);
                // icicles under the front edge
                if (i % 2 == 0 && bot[i].Y > 1f)
                {
                    var tip = bot[i] + new Vector3(0, -(0.9f + 2.2f * PopNoise.Hash(i, seed + 5.5f)), 0);
                    float rr = 0.28f + 0.2f * PopNoise.Hash(i, 4.4f);
                    var o1 = new Vector3(rr, 0, 0); var o2 = new Vector3(-rr * 0.5f, 0, rr * 0.87f); var o3 = new Vector3(-rr * 0.5f, 0, -rr * 0.87f);
                    var b0 = bot[i] + new Vector3(0, 0.25f, 0);
                    spikes.Tri(b0 + o1, tip, b0 + o2, c, false, (b0 + o1 + o2) / 3 - b0 + Vector3.Zero);
                    spikes.Tri(b0 + o2, tip, b0 + o3, c, false, (b0 + o2 + o3) / 3 - b0);
                    spikes.Tri(b0 + o3, tip, b0 + o1, c, false, (b0 + o3 + o1) / 3 - b0);
                }
            }
        }
        if (ice.VertexCount > 0)
        {
            AddMi(_geo, "GlacierShelves", ice.Build(), PbrLib.Mat("glacierBlueIce", true, false));
            var sp = spikes.Build();
            AddMi(_geo, "ShelfIcicles", sp, PbrLib.Mat("clearGlassIcicle", true, false), shadow: false);
        }
    }

    /// <summary>Powdery puffs: noise-displaced soft blobs of powder snow piled against the glass, at the hill feet and around the landmarks.</summary>
    private void BuildPuffs()
    {
        float R = Radius;
        var mesh = PopMeshUtil.Blob(3, 10, 16, 0.18f, 2.2f, 0.25f);
        float halfXz = MathF.Max(mesh.GetAabb().Size.X, mesh.GetAabb().Size.Z) * 0.5f;
        var pts = new List<(Vector3 P, Vector3 S, float Rot)>();
        int rim = (int)(MathF.Tau * R / 3.2f);
        for (int i = 0; i < rim; i++)
        {
            float a = MathF.Tau * i / rim + PopNoise.Hash(i, 1.1f) * 0.05f;
            float sz = 1.4f + 1.6f * PopNoise.Hash(i, 3.3f);
            float r = MathF.Max(R, Model.RimRadius) + 1.2f + sz * 1.5f * halfXz + 0.8f * PopNoise.Hash(i, 2.2f);   // inner edge of the whole puff (its widest side) stays outside the drivable rim   // the whole puff stays outside the drivable rim
            pts.Add((new Vector3(MathF.Sin(a) * r, -0.15f, -MathF.Cos(a) * r), new Vector3(sz * 1.5f, sz * (0.35f + 0.5f * PopNoise.Hash(i, 4.4f)), sz), a));
        }
        if (System.Environment.GetEnvironmentVariable("POP_LEGACY_SNOW") == "1")
        {
            for (int i = 0; i < pts.Count; i++) { var q = pts[i]; float a = MathF.Atan2(q.P.X, -q.P.Z); float r0 = R + 0.2f - 0.8f * PopNoise.Hash(i, 2.2f); pts[i] = (new Vector3(MathF.Sin(a) * r0, q.P.Y, -MathF.Cos(a) * r0), q.S, q.Rot); }
            foreach (var f in Model.Floors)
            {
                if (f.Y < 4f || f.Shape != "rect" || f.Support is "ice") continue;
                for (int s = 0; s < 14; s++)
                {
                    float a = PopNoise.Hash(s, f.X) * MathF.Tau;
                    float ex = MathF.Sign(MathF.Cos(a)) * (f.Hx + 1.2f), ez = MathF.Sign(MathF.Sin(a)) * (f.Hz + 1.2f);
                    float px = f.X + ex * (0.6f + 0.5f * PopNoise.Hash(s, 5.5f)), pz = f.Z + ez * (0.6f + 0.5f * PopNoise.Hash(s, 6.6f));
                    if (SimH(px, pz) > 0.3f || InFootprint(px, pz)) continue;
                    float sz = 1.0f + 1.3f * PopNoise.Hash(s, 8.1f);
                    pts.Add((new Vector3(px, ReliefAt(px, pz) - 0.1f, pz), new Vector3(sz * 1.6f, sz * 0.5f, sz), a));
                }
            }
        }
        if (pts.Count == 0) return;
        SnowBlobs.Clear();
        var lb = mesh.GetAabb();
        foreach (var q in pts)
        {
            var wb = new Transform3D(new Basis(Vector3.Up, q.Rot).Scaled(q.S), q.P + new Vector3(0, q.S.Y * 0.2f, 0)) * lb;
            SnowBlobs.Add((q.P.X, q.P.Z, q.Rot, lb.Size.X * 0.5f * q.S.X, lb.Size.Z * 0.5f * q.S.Z, wb.Position.Y, wb.End.Y));
        }
        // drifts taller than ~1 m are camera solids (no camera behind or inside a powder bank)
        AddInstanceSolids(pts.Select(q => new Transform3D(new Basis(Vector3.Up, q.Rot).Scaled(q.S), q.P + new Vector3(0, q.S.Y * 0.2f, 0))).ToList(), mesh.GetAabb(), SolidShape.Blob);
        var mm = AddMulti(_geo, "PowderPuffs", mesh, PbrLib.Mat("powderSnowDrift", false, false), pts.Count);
        mm.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        for (int i = 0; i < pts.Count; i++)
        {
            var b = new Basis(Vector3.Up, pts[i].Rot).Scaled(pts[i].S);
            mm.Multimesh.SetInstanceTransform(i, new Transform3D(b, pts[i].P + new Vector3(0, pts[i].S.Y * 0.2f, 0)));
            mm.Multimesh.SetInstanceColor(i, Colors.White);
        }
        var fxf = new List<Transform3D>(pts.Count);
        foreach (var q in pts) fxf.Add(new Transform3D(new Basis(Vector3.Up, q.Rot).Scaled(q.S), q.P + new Vector3(0, q.S.Y * 0.2f, 0)));
        _fade.AddInstances([mm], [Transform3D.Identity], fxf, MathF.Max(lb.Size.X, lb.Size.Z) * 0.5f, lb.GetCenter().Y);
    }
}
