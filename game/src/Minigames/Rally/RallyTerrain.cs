using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The drawn ground of a rally track: the mesh and tint of <see cref="RallyTerrainField"/> (the Godot-free height field in Logic/, which
/// the unit tests check against the roads). <see cref="Height"/> is the one truth used by the mesh, the props and the supports under
/// raised roads, so a tree never floats and a pylon always reaches the snow.
/// </summary>
public sealed class RallyTerrain
{
    public const float Cell = RallyTerrainField.Cell;
    public const float Cornice = RallyTerrainField.Cornice;
    public const byte KSnow = RallyTerrainField.KSnow, KGrass = RallyTerrainField.KGrass, KFrozen = RallyTerrainField.KFrozen, KRock = RallyTerrainField.KRock;

    public RallyTerrainField Field { get; }
    public float MinX => Field.MinX;
    public float MaxX => Field.MaxX;
    public float MinZ => Field.MinZ;
    public float MaxZ => Field.MaxZ;
    public float Rim => Field.Rim;

    public RallyTerrain(RallyTrackModel main, int seed, float rim = 260f) =>
        Field = new RallyTerrainField(main, seed, rim, legacy: Args.Has("rally-ground-old"), noEmbank: Args.Has("rally-old-supports"));

    /// <summary>Terrain height at the world position.</summary>
    public float Height(float x, float z) => Field.Height(x, z);
    public float Height(float x, float z, out byte kind, out float lakeW) => Field.Height(x, z, out kind, out lakeW);

    /// <summary>True when the position is inside (or just at the lip of) a ravine under a gap: nothing should be placed there.</summary>
    public bool InPit(float x, float z, float margin = 3f) => Field.InPit(x, z, margin);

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
        float f = Field.PitShade(x, z);
        if (f > 0) c = c.Lerp(new Color(0.34f, 0.38f, 0.66f), f * 0.9f);
        return new Color(c.R, c.G, c.B, a);
    }

    // ------------------------------------------------------------------ mesh

    private float[]? _gh; private int _gnx, _gnz; private float _gx0, _gz0;

    /// <summary>The height of the drawn terrain mesh (the triangle under the point of the 4 m grid, not the smooth <see cref="Height"/>); NaN before the mesh is built or outside it.</summary>
    public float MeshHeight(float x, float z)
    {
        if (_gh is null) return float.NaN;
        float gx = (x - _gx0) / Cell, gz = (z - _gz0) / Cell;
        int i = (int)MathF.Floor(gx), j = (int)MathF.Floor(gz);
        if (i < 0 || j < 0 || i >= _gnx - 1 || j >= _gnz - 1) return float.NaN;
        float fx = gx - i, fz = gz - j;
        float hp = _gh[j * _gnx + i], hq = _gh[j * _gnx + i + 1], hr = _gh[(j + 1) * _gnx + i], ht = _gh[(j + 1) * _gnx + i + 1];
        return fx + fz <= 1f ? hp + fx * (hq - hp) + fz * (hr - hp) : ht + (1 - fx) * (hr - ht) + (1 - fz) * (hq - ht);
    }

    /// <summary>The terrain as 128 m chunks (frustum culling), snow shader: vertex colour = tint, UV.x = ambient occlusion of the hollows.</summary>
    public List<(ArrayMesh Mesh, Vector3 Centre)> BuildChunks()
    {
        float x0 = MinX - Rim, z0 = MinZ - Rim;
        int nx = (int)MathF.Ceiling((MaxX - MinX + 2 * Rim) / Cell) + 1, nz = (int)MathF.Ceiling((MaxZ - MinZ + 2 * Rim) / Cell) + 1;
        var h = new float[nx * nz]; var col = new Color[nx * nz];
        _gh = h; _gnx = nx; _gnz = nz; _gx0 = x0; _gz0 = z0;
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                float x = x0 + i * Cell, z = z0 + j * Cell;
                float y = Height(x, z, out byte kind, out float lake);
                h[j * nx + i] = y;
                var t = Tint(x, z, y, kind, lake);
                col[j * nx + i] = new Color(t.R, t.G, t.B, t.A).SrgbToLinear() with { A = t.A };
            }
        var verts = new Vector3[nx * nz]; var norms = new Vector3[nx * nz]; var uvs = new Vector2[nx * nz];
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                verts[j * nx + i] = new Vector3(x0 + i * Cell, h[j * nx + i], z0 + j * Cell);
                float hl = h[j * nx + Math.Max(0, i - 1)], hr = h[j * nx + Math.Min(nx - 1, i + 1)];
                float hd = h[Math.Max(0, j - 1) * nx + i], hu = h[Math.Min(nz - 1, j + 1) * nx + i];
                norms[j * nx + i] = new Vector3(hl - hr, 2 * Cell, hd - hu).Normalized();
                float concave = (hl + hr + hd + hu) * 0.25f - h[j * nx + i];
                uvs[j * nx + i] = new Vector2(1f - Math.Clamp(concave * 0.3f, 0f, 0.4f), 0);
            }
        var chunks = new List<(ArrayMesh, Vector3)>();
        const int C = 32;
        for (int cj = 0; cj < nz - 1; cj += C)
            for (int ci = 0; ci < nx - 1; ci += C)
            {
                int ei = Math.Min(ci + C, nx - 1), ej = Math.Min(cj + C, nz - 1);
                int w = ei - ci + 1, hh = ej - cj + 1;
                var v = new Vector3[w * hh]; var n = new Vector3[w * hh]; var c = new Color[w * hh]; var u = new Vector2[w * hh];
                for (int j = 0; j < hh; j++)
                    for (int i = 0; i < w; i++)
                    {
                        int src = (cj + j) * nx + ci + i, dst = j * w + i;
                        v[dst] = verts[src]; n[dst] = norms[src]; c[dst] = col[src]; u[dst] = uvs[src];
                    }
                var idx = new List<int>((w - 1) * (hh - 1) * 6);
                for (int j = 0; j < hh - 1; j++)
                    for (int i = 0; i < w - 1; i++)
                    {
                        int p = j * w + i, q = p + 1, r = p + w, t = r + 1;
                        idx.Add(p); idx.Add(q); idx.Add(r); idx.Add(q); idx.Add(t); idx.Add(r);
                    }
                var arr = new Godot.Collections.Array();
                arr.Resize((int)Mesh.ArrayType.Max);
                arr[(int)Mesh.ArrayType.Vertex] = v; arr[(int)Mesh.ArrayType.Normal] = n; arr[(int)Mesh.ArrayType.Color] = c; arr[(int)Mesh.ArrayType.TexUV] = u; arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
                var mesh = new ArrayMesh();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
                chunks.Add((mesh, v[w * hh / 2]));
            }
        return chunks;
    }
}
