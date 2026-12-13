using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The landscape round the arena, out to the horizon, all of it cheap and fogged:
/// <list type="bullet">
/// <item>a snow plain from the rim outward (the arena terrain's own snow material), a low drifted berm beyond the rim, then rolling fields;</item>
/// <item>forest belts of firs (the fir glb's LOD model, MultiMeshes per sector, no shadows) on the near fields;</item>
/// <item>a small village on a rise north-west of the hill: lit cottages with smoke curling from the chimneys;</item>
/// <item>two ranges of mountains: forested foothills and, behind them, high snowy peaks (one polar heightfield, pop_mountain shader:
/// rock where it is steep, snow where it is not, fir speckle on the lower slopes).</item>
/// </list>
/// Nothing here is reachable: the rim stays the arena's wall. Visual only.
/// </summary>
public sealed partial class PopArenaScene
{
    private const float PlainEnd = 640f, HillsStart = 520f, HillsEnd = 1650f;
    /// <summary>Where the village sits (azimuth from -Z toward +X, distance).</summary>
    private const float VillageAz = -0.62f, VillageDist = 205f;

    /// <summary>Height of the snow plain beyond the rim (0 at the rim, a berm, rolling fields, the rise under the village).</summary>
    private float PlainH(float x, float z)
    {
        float r = MathF.Sqrt(x * x + z * z), t = r - Radius;
        if (t <= 0f) return 0f;
        float berm = 1.4f * Mathf.SmoothStep(0f, 9f, t) * (1f - 0.55f * Mathf.SmoothStep(14f, 40f, t)) * (0.7f + 0.6f * PopNoise.Fbm(x * 0.03f, z * 0.03f));
        float roll = 9f * (PopNoise.Fbm(x * 0.0065f + 3f, z * 0.0065f + 1f) - 0.35f) * Mathf.SmoothStep(25f, 160f, t);
        float rise = 28f * Mathf.SmoothStep(220f, PlainEnd, r);
        var v = new Vector2(MathF.Sin(VillageAz), -MathF.Cos(VillageAz)) * VillageDist;
        float dv = new Vector2(x, z).DistanceTo(v);
        float knoll = 7f * MathF.Exp(-dv * dv / (70f * 70f));
        return MathF.Max(0f, berm + roll + rise + knoll);
    }

    private void BuildBackdrop()
    {
        BuildPlain();
        BuildMountains();
        BuildForestBelts();
        BuildVillage();
    }

    // ---------------- the snow plain
    private void BuildPlain()
    {
        float R = Radius;
        // polar rings from just inside the terrain's edge (tucked under it) out to the foot of the hills, spacing growing with distance
        var rings = new List<float>();
        for (float r = R + 0.6f, s = 1.2f; r < PlainEnd + 40f; r += s, s = MathF.Min(s * 1.1f, 28f)) rings.Add(r);
        const int Seg = 256;
        int nr = rings.Count;
        var verts = new Vector3[nr * Seg];
        var norms = new Vector3[nr * Seg];
        var cols = new Color[nr * Seg];
        for (int j = 0; j < nr; j++)
            for (int i = 0; i < Seg; i++)
            {
                float a = MathF.Tau * i / Seg, r = rings[j];
                float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
                float y = j == 0 ? -0.06f : PlainH(x, z);
                verts[j * Seg + i] = new Vector3(x, y, z);
                const float e = 1.5f;
                float hx = PlainH(x + e, z) - PlainH(x - e, z), hz = PlainH(x, z + e) - PlainH(x, z - e);
                norms[j * Seg + i] = new Vector3(-hx, 2f * e, -hz).Normalized();
                cols[j * Seg + i] = new Color(0, 0, 0, 1);
            }
        var idx = new List<int>(nr * Seg * 6);
        for (int j = 0; j < nr - 1; j++)
            for (int i = 0; i < Seg; i++)
            {
                int i1 = (i + 1) % Seg;
                int a = j * Seg + i, b = j * Seg + i1, c = (j + 1) * Seg + i, d = (j + 1) * Seg + i1;
                idx.Add(a); idx.Add(c); idx.Add(b); idx.Add(b); idx.Add(c); idx.Add(d);
            }
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts;
        arr[(int)Mesh.ArrayType.Normal] = norms;
        arr[(int)Mesh.ArrayType.Color] = cols;
        arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        var mat = PbrLib.Terrain();
        var mi = AddMi(_geo, "SnowPlain", mesh, mat, shadow: false);
        Log.Info("pop", $"  snow plain: {nr} rings x {Seg}, {idx.Count / 3} triangles");
    }

    // ---------------- the mountains: forested foothills in front of high snowy peaks
    private void BuildMountains()
    {
        var rings = new List<float>();
        for (float r = HillsStart, s = 14f; r < HillsEnd; r += s, s = MathF.Min(s * 1.06f, 60f)) rings.Add(r);
        const int Seg = 384;
        int nr = rings.Count;
        var verts = new Vector3[nr * Seg];
        var cols = new Color[nr * Seg];
        float H(float x, float z, out float forest)
        {
            float r = MathF.Sqrt(x * x + z * z);
            float a = MathF.Atan2(x, -z);
            // foothills: a forested band of rounded ridges
            float fh = Mathf.SmoothStep(HillsStart, 700f, r) * (1f - 0.6f * Mathf.SmoothStep(850f, 1000f, r));
            float foot = fh * (25f + 70f * PopNoise.Fbm(x * 0.004f + 7f, z * 0.004f));
            // high range: ridged noise, taller in the north (behind the hill) and the north-east, lower in the south
            float hr = Mathf.SmoothStep(980f, 1350f, r) * (1f - 0.3f * Mathf.SmoothStep(1550f, HillsEnd, r));
            float ridge = 1f - MathF.Abs(PopNoise.Fbm(x * 0.0019f + 2f, z * 0.0019f + 5f) * 2f - 1f);
            ridge = ridge * ridge;
            float bias = 0.65f + 0.35f * MathF.Cos(a - 0.35f);
            float high = hr * (70f + 240f * ridge * bias + 45f * PopNoise.Fbm(x * 0.008f, z * 0.008f));
            forest = fh * Math.Clamp(1.2f - (foot + high * 0.5f) / 120f, 0f, 1f);
            float plain = 28f * Mathf.SmoothStep(220f, PlainEnd, r);
            return MathF.Max(foot, high) + plain - 6f * (1f - Mathf.SmoothStep(HillsStart, HillsStart + 60f, r));
        }
        for (int j = 0; j < nr; j++)
            for (int i = 0; i < Seg; i++)
            {
                float a = MathF.Tau * i / Seg, r = rings[j];
                float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
                float y = H(x, z, out float forest);
                verts[j * Seg + i] = new Vector3(x, y, z);
                cols[j * Seg + i] = new Color(forest, 0, 0, 1);
            }
        var norms = new Vector3[nr * Seg];
        for (int j = 0; j < nr; j++)
            for (int i = 0; i < Seg; i++)
            {
                var pa = verts[j * Seg + (i + 1) % Seg] - verts[j * Seg + (i + Seg - 1) % Seg];
                var pr = verts[Math.Min(j + 1, nr - 1) * Seg + i] - verts[Math.Max(j - 1, 0) * Seg + i];
                var n = pr.Cross(pa).Normalized();
                if (n.Y < 0) n = -n;
                norms[j * Seg + i] = n;
            }
        var idx = new List<int>(nr * Seg * 6);
        for (int j = 0; j < nr - 1; j++)
            for (int i = 0; i < Seg; i++)
            {
                int i1 = (i + 1) % Seg;
                int a = j * Seg + i, b = j * Seg + i1, c = (j + 1) * Seg + i, d = (j + 1) * Seg + i1;
                idx.Add(a); idx.Add(c); idx.Add(b); idx.Add(b); idx.Add(c); idx.Add(d);
            }
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts;
        arr[(int)Mesh.ArrayType.Normal] = norms;
        arr[(int)Mesh.ArrayType.Color] = cols;
        arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        var mat = new ShaderMaterial { Shader = Mg.Shader("pop_mountain") };
        if (PbrLib.Tex("rock030", "color") is { } rk) mat.SetShaderParameter("rock_a", rk);
        if (PbrLib.Tex("snow006", "color") is { } sn) mat.SetShaderParameter("snow_a", sn);
        mat.SetShaderParameter("sun_dir", SunDir);
        var mi = AddMi(_geo, "Mountains", mesh, mat, shadow: false);
        mi.CustomAabb = new Aabb(new Vector3(-HillsEnd, -20, -HillsEnd), new Vector3(2 * HillsEnd, 600, 2 * HillsEnd));
        Log.Info("pop", $"  mountains: {nr} rings x {Seg}, {idx.Count / 3} triangles");
    }

    // ---------------- fir belts on the near fields
    private void BuildForestBelts()
    {
        var far = ModelRegistry.CreateGlb("firTree", 0, lod: true) ?? ModelRegistry.CreateGlb("firTree", 0);
        if (far is null) return;
        MeshInstance3D? src = null;
        foreach (var n in far.FindChildren("*", "MeshInstance3D", true, false)) { src = (MeshInstance3D)n; break; }
        if (src?.Mesh is null) { far.Free(); return; }
        var mesh = src.Mesh;
        var local = Transform3D.Identity;      // the alias placement (ground line on the origin, height): every node from the glb root down
        for (Node? p = src; p is not null; p = p == far ? null : p.GetParent()) if (p is Node3D p3) local = p3.Transform * local;
        var mat = src.MaterialOverride;
        far.Free();
        float R = Radius;
        var v = new Vector2(MathF.Sin(VillageAz), -MathF.Cos(VillageAz)) * VillageDist;
        var bins = new Dictionary<int, List<Transform3D>>();
        var tints = new Dictionary<int, List<Color>>();
        var rng = new RandomNumberGenerator { Seed = 0xF1A5 };
        int count = 0;
        for (int k = 0; k < 2600 && count < 900; k++)
        {
            float a = rng.Randf() * MathF.Tau;
            float r = R + 14f + MathF.Pow(rng.Randf(), 0.8f) * 330f;
            float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
            // belts and clumps: a noise mask, denser further out; clear fields round the village and a gap toward the main camera's view
            float m = PopNoise.Fbm(x * 0.012f + 4f, z * 0.012f - 2f);
            if (m < 0.5f - 0.08f * Mathf.SmoothStep(80f, 300f, r - R)) continue;
            if (new Vector2(x, z).DistanceTo(v) < 48f) continue;
            float y = PlainH(x, z) - 0.3f;
            float s = 1.0f + rng.Randf() * 1.1f + 0.5f * Mathf.SmoothStep(60f, 300f, r - R);
            var xf = new Transform3D(new Basis(Vector3.Up, rng.Randf() * MathF.Tau).Scaled(Vector3.One * s), new Vector3(x, y, z)) * local;
            int sec = (int)((a / MathF.Tau) * 10f) % 10 + (r - R < 120f ? 0 : 100);
            if (!bins.TryGetValue(sec, out var list)) { bins[sec] = list = new(); tints[sec] = new(); }
            list.Add(xf);
            float tone = 0.8f + rng.Randf() * 0.3f;
            tints[sec].Add(new Color(tone, tone, tone));
            count++;
        }
        var holder = new Node3D { Name = "ForestBelts" };
        _geo.AddChild(holder);
        foreach (var (sec, list) in bins)
        {
            var mmi = StaticMulti(holder, $"Firs{sec}", mesh, list, tints[sec], GeometryInstance3D.ShadowCastingSetting.Off);
            if (mat is not null) mmi.MaterialOverride = mat;
        }
        Log.Info("pop", $"  forest belts: {count} firs in {bins.Count} sectors");
    }

    // ---------------- the village: lit cottages on a rise, chimney smoke
    private void BuildVillage()
    {
        if (ModelRegistry.Variants("cottage") == 0) return;
        var c = new Vector2(MathF.Sin(VillageAz), -MathF.Cos(VillageAz)) * VillageDist;
        var holder = new Node3D { Name = "Village" };
        _geo.AddChild(holder);
        var rng = new RandomNumberGenerator { Seed = 0x5EED };
        var chimneys = new List<Vector3>();
        // a loose cluster along a lane that winds up the knoll, roofs facing every way
        int n = 11;
        var spots = new List<Vector2>();
        for (int k = 0; k < 60 && spots.Count < n; k++)
        {
            var p = c + new Vector2(rng.RandfRange(-46f, 46f), rng.RandfRange(-30f, 30f));
            bool ok = true;
            foreach (var q in spots) if (q.DistanceTo(p) < 13f) { ok = false; break; }
            if (ok) spots.Add(p);
        }
        foreach (var p in spots)
        {
            float yaw = MathF.Atan2(p.X, -p.Y) + MathF.PI + rng.RandfRange(-0.6f, 0.6f);
            float s = rng.RandfRange(1.15f, 1.45f);
            var node = ModelRegistry.CreateGlb("cottage", 0);
            if (node is null) break;
            node.Name = "Cottage";
            var basePos = new Vector3(p.X, PlainH(p.X, p.Y) - 0.3f, p.Y);
            node.Transform = new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * s), basePos) * node.Transform;
            holder.AddChild(node);
            foreach (var mn in node.FindChildren("*", "MeshInstance3D", true, false))
                ((MeshInstance3D)mn).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            // the chimney's mouth in the art (deco_cottage_lit: the stack at x 1.4..2.1, z -1.2..-0.4, top 5.3 m)
            var top = basePos + new Basis(Vector3.Up, yaw) * (new Vector3(1.72f, 5.45f, -0.8f) * s);
            chimneys.Add(top);
            DrawStats++;
        }
        // one warm light for the whole cluster (the windows glow on their own)
        holder.AddChild(new OmniLight3D { Name = "VillageGlow", Position = new Vector3(c.X, PlainH(c.X, c.Y) + 9f, c.Y), LightColor = new Color("FFB061"), LightEnergy = 1.6f, OmniRange = 60f, ShadowEnabled = false });
        if (chimneys.Count == 0) return;
        var smoke = TrainFx(holder, "ChimneySmoke", "smoke_tyre", 140, 11f, new Vector3(0.35f, 0.45f, 0.15f), 0.6f, 0.25f, 4.5f, 1.0f, 1.2f, new Color(0.92f, 0.93f, 0.97f, 0.85f), 0.5f);
        smoke.Lifetime = 11f;
        var srng = new RandomNumberGenerator { Seed = 0xC0A1 };
        var next = new float[chimneys.Count];
        for (int i = 0; i < next.Length; i++) next[i] = srng.RandfRange(0f, 1.5f);
        const uint Flags = (uint)(GpuParticles3D.EmitFlags.Position | GpuParticles3D.EmitFlags.RotationScale | GpuParticles3D.EmitFlags.Velocity |
                                  GpuParticles3D.EmitFlags.Color | GpuParticles3D.EmitFlags.Custom);
        float clock = 0f;
        _updaters.Add((f, age, dt) =>
        {
            clock += (float)dt;
            for (int i = 0; i < chimneys.Count; i++)
            {
                if (clock < next[i]) continue;
                next[i] = clock + srng.RandfRange(0.9f, 1.4f);
                var pos = chimneys[i] + new Vector3(srng.RandfRange(-0.2f, 0.2f), 0, srng.RandfRange(-0.2f, 0.2f));
                var vel = new Vector3(srng.RandfRange(-0.1f, 0.1f), srng.RandfRange(0.9f, 1.3f), srng.RandfRange(-0.1f, 0.1f));
                smoke.EmitParticle(new Transform3D(Basis.Identity.Scaled(Vector3.One * srng.RandfRange(2.2f, 3.0f)), pos), vel,
                    new Color(0.82f, 0.82f, 0.86f, 0.8f), new Color(srng.RandfRange(0, Mathf.Tau), 0.06f, 0, srng.RandfRange(0.85f, 1.1f)), Flags);
            }
        });
        Log.Info("pop", $"  village: {spots.Count} cottages, {chimneys.Count} chimneys");
    }
}
