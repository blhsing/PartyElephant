using System;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The train loop's railway, built in code with CC0 photo textures (<c>pop/textures</c>, ambientCG): a crushed-stone ballast bed with sloped
/// shoulders and a light snow dusting (<c>pop_ballast.gdshader</c>, gravel022), treated wooden sleepers every 0.6 m (wood035, each one a little
/// different), two flat-bottom steel rails swept round the ring (foot, web, head; rusty sides from rust009, a polished running top), fishplates with
/// bolts at the rail joints, and a tie plate with four spikes under each rail on every sleeper. The rail top sits at <see cref="TrainRailTop"/>
/// with the rails at R +- 1.55 m, where the train art's wheels run. Visual only: the sim's track is the ring of radius R and width 5.
/// </summary>
public sealed partial class PopArenaScene
{
    private const float RailGauge = 1.55f, RailH = 0.22f, SleeperSpacing = 0.6f, SleeperLen = 4.6f, SleeperW = 0.26f, SleeperH = 0.17f, TiePlateH = 0.03f;

    /// <summary>The rail cross-section (lateral offset from the rail centre, height above the rail base), left foot round to the right foot.
    /// The segment from index 7 to 8 is the running top.</summary>
    private static readonly Vector2[] RailProfile =
    [
        new(-0.105f, 0f), new(-0.105f, 0.02f), new(-0.026f, 0.05f), new(-0.024f, 0.148f), new(-0.052f, 0.165f), new(-0.054f, 0.205f), new(-0.046f, 0.217f),
        new(-0.036f, 0.22f), new(0.036f, 0.22f),
        new(0.046f, 0.217f), new(0.054f, 0.205f), new(0.052f, 0.165f), new(0.024f, 0.148f), new(0.026f, 0.05f), new(0.105f, 0.02f), new(0.105f, 0f),
    ];
    private const int RailTopSeg = 7;

    /// <summary>A small mesh writer with UVs and tangents (normal-mapped photo textures need them; MgMesh only carries colours).</summary>
    private sealed class UvMesh
    {
        public readonly SurfaceTool St = new();
        private int _n;
        public UvMesh() => St.Begin(Mesh.PrimitiveType.Triangles);

        /// <summary>One flat quad a-b-c-d (in order round its edge) facing <paramref name="n"/>, with UVs ua..ud.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Color col)
        {
            // Godot's front faces wind clockwise seen from the front: flip when a-b-c turns the other way round the normal
            bool flip = (b - a).Cross(c - a).Dot(n) > 0;
            var lc = col.SrgbToLinear();
            void V(Vector3 p, Vector2 uv) { St.SetNormal(n); St.SetUV(uv); St.SetColor(lc); St.AddVertex(p); }
            V(a, ua); V(b, ub); V(c, uc); V(d, ud);
            if (flip) { St.AddIndex(_n); St.AddIndex(_n + 2); St.AddIndex(_n + 1); St.AddIndex(_n); St.AddIndex(_n + 3); St.AddIndex(_n + 2); }
            else { St.AddIndex(_n); St.AddIndex(_n + 1); St.AddIndex(_n + 2); St.AddIndex(_n); St.AddIndex(_n + 2); St.AddIndex(_n + 3); }
            _n += 4;
        }

        /// <summary>A box of half-extents <paramref name="h"/> on axes ax (length), ay (up), az (across) round <paramref name="c"/>; UV u runs along ax.</summary>
        public void Box(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Vector3 h, Color col, float uvScale, Vector2 uvOfs)
        {
            Vector3 X = ax * h.X, Y = ay * h.Y, Z = az * h.Z;
            float lx = 2 * h.X * uvScale, ly = 2 * h.Y * uvScale, lz = 2 * h.Z * uvScale;
            Vector2 o = uvOfs;
            // top, bottom, the two long sides, the two ends
            Quad(c + Y - X - Z, c + Y + X - Z, c + Y + X + Z, c + Y - X + Z, ay, o, o + new Vector2(lx, 0), o + new Vector2(lx, lz), o + new Vector2(0, lz), col);
            Quad(c - Y - X - Z, c - Y + X - Z, c - Y + X + Z, c - Y - X + Z, -ay, o, o + new Vector2(lx, 0), o + new Vector2(lx, lz), o + new Vector2(0, lz), col);
            Quad(c - Z - X - Y, c - Z + X - Y, c - Z + X + Y, c - Z - X + Y, -az, o, o + new Vector2(lx, 0), o + new Vector2(lx, ly), o + new Vector2(0, ly), col);
            Quad(c + Z - X - Y, c + Z + X - Y, c + Z + X + Y, c + Z - X + Y, az, o, o + new Vector2(lx, 0), o + new Vector2(lx, ly), o + new Vector2(0, ly), col);
            Quad(c - X - Z - Y, c - X + Z - Y, c - X + Z + Y, c - X - Z + Y, -ax, o, o + new Vector2(lz, 0), o + new Vector2(lz, ly), o + new Vector2(0, ly), col);
            Quad(c + X - Z - Y, c + X + Z - Y, c + X + Z + Y, c + X - Z + Y, ax, o, o + new Vector2(lz, 0), o + new Vector2(lz, ly), o + new Vector2(0, ly), col);
        }

        public ArrayMesh Build() { St.GenerateTangents(); return St.Commit(); }
    }

    private static Vector3 Ring(float a, float r, float y) => new(MathF.Sin(a) * r, y, -MathF.Cos(a) * r);
    private static Vector3 Out(float a) => new(MathF.Sin(a), 0, -MathF.Cos(a));
    private static Vector3 Along(float a) => new(MathF.Cos(a), 0, MathF.Sin(a));

    private static StandardMaterial3D RailTexMat(string id, Color tint, float rough, float metal, float uvScale, float normal = 1f)
    {
        var m = new StandardMaterial3D
        {
            ResourceName = id, AlbedoColor = tint, Roughness = rough, Metallic = metal, VertexColorUseAsAlbedo = true,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic, Uv1Scale = new Vector3(uvScale, uvScale, 1f),
        };
        if (PbrLib.Tex(id, "color") is { } a) m.AlbedoTexture = a;
        if (PbrLib.Tex(id, "normal") is { } n) { m.NormalEnabled = true; m.NormalTexture = n; m.NormalScale = normal; }
        if (PbrLib.Tex(id, "rough") is { } r) { m.RoughnessTexture = r; m.RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Red; }
        return m;
    }

    /// <summary>Builds the whole railway of the ring of radius <paramref name="R"/> (one mesh per material).</summary>
    private void BuildRailway(float R)
    {
        float railBase = TrainRailTop - RailH, plateTop = railBase, sleeperTop = plateTop - TiePlateH, sleeperMid = sleeperTop - SleeperH * 0.5f;
        float crib = sleeperTop - 0.035f;          // the gravel between the sleepers lies just below their tops
        var rnd = new Random(5817);

        // ballast bed: a flat crown a little wider than the sleepers, sloped shoulders down to the ground; vertex alpha = snow on the stones
        var bal = new MgMesh();
        float c = SleeperLen * 0.5f + 0.35f;
        var prof = new[] { new Vector2(R - c - 0.95f, -0.03f), new Vector2(R - c - 0.45f, crib * 0.55f), new Vector2(R - c, crib), new Vector2(R - c + 0.6f, crib),
            new Vector2(R + c - 0.6f, crib), new Vector2(R + c, crib), new Vector2(R + c + 0.45f, crib * 0.55f), new Vector2(R + c + 0.95f, -0.03f) };
        var snow = new[] { 0.85f, 0.7f, 0.42f, 0.22f, 0.22f, 0.42f, 0.7f, 0.85f };
        var cols = new Color[prof.Length];
        for (int k = 0; k < prof.Length; k++) cols[k] = new Color(1f, 1f, 1f, snow[k]);
        bal.Lathe(prof, Vector3.Zero, Colors.White, 480, cols, flip: true);
        var bm = new ShaderMaterial { Shader = Mg.Shader("pop_ballast") };
        void Set(string u, string id, string kind) { if (PbrLib.Tex(id, kind) is { } t) bm.SetShaderParameter(u, t); }
        Set("grav_a", "gravel022", "color"); Set("grav_n", "gravel022", "normal"); Set("grav_r", "gravel022", "rough"); Set("snow_a", "snow010a", "color");
        AddMi(_geo, "TrackBallast", bal.Build(), bm, false);

        // sleepers: treated timber, each a little turned, shifted and toned (creosote brown to sun-greyed), some with checked ends
        var sl = new UvMesh();
        var plates = new UvMesh();
        int ns = (int)MathF.Round(MathF.Tau * R / SleeperSpacing);
        for (int i = 0; i < ns; i++)
        {
            float a = MathF.Tau * i / ns + ((float)rnd.NextDouble() - 0.5f) * 0.0016f;
            float yaw = ((float)rnd.NextDouble() - 0.5f) * 0.035f;
            var ax = Out(a).Rotated(Vector3.Up, yaw); var az = Along(a).Rotated(Vector3.Up, yaw);
            float shift = ((float)rnd.NextDouble() - 0.5f) * 0.1f, len = SleeperLen * 0.5f + ((float)rnd.NextDouble() - 0.5f) * 0.08f;
            float dip = (float)rnd.NextDouble() * 0.012f;
            float tone = 0.72f + (float)rnd.NextDouble() * 0.4f;
            bool grey = rnd.NextDouble() < 0.12;
            var col = grey ? new Color(0.98f * tone, 0.95f * tone, 0.9f * tone) : new Color(0.78f * tone, 0.66f * tone, 0.56f * tone);
            var centre = Ring(a, R + shift, sleeperMid - dip);
            sl.Box(centre, ax, Vector3.Up, az, new Vector3(len, SleeperH * 0.5f, SleeperW * 0.5f), col, 0.6f, new Vector2((float)rnd.NextDouble(), (float)rnd.NextDouble()));
            // a tie plate and four spikes under each rail
            foreach (float sg in new[] { -1f, 1f })
            {
                var pc = Ring(a, R + sg * RailGauge, plateTop - TiePlateH * 0.5f - dip * 0.5f);
                var pa = Out(a); var pz = Along(a);
                float rust = 0.75f + (float)rnd.NextDouble() * 0.3f;
                plates.Box(pc, pa, Vector3.Up, pz, new Vector3(0.2f, TiePlateH * 0.5f, 0.13f), new Color(0.55f * rust, 0.48f * rust, 0.44f * rust), 2f, Vector2.Zero);
                foreach (float su in new[] { -0.145f, 0.145f })
                    foreach (float sv in new[] { -0.07f, 0.07f })
                    {
                        if (rnd.NextDouble() < 0.06) continue;      // the odd spike pulled
                        var sp = pc + pa * su + pz * sv + Vector3.Up * (TiePlateH * 0.5f + 0.022f);
                        plates.Box(sp, pa, Vector3.Up, pz, new Vector3(0.026f, 0.022f, 0.02f), new Color(0.42f, 0.38f, 0.36f), 4f, Vector2.Zero);
                    }
            }
        }
        AddMi(_geo, "TrackSleepers", sl.Build(), RailTexMat("wood035", new Color(0.88f, 0.8f, 0.72f), 0.85f, 0f, 1f, 1.2f), true);

        // rails: the profile swept round both rings; sides and foot rusty, the running top polished bright by the wheels
        var body = new UvMesh();
        var top = new UvMesh();
        int segs = 900;
        foreach (float sg in new[] { -1f, 1f })
        {
            float rc = R + sg * RailGauge;
            float per = 0f;
            var vAt = new float[RailProfile.Length];
            for (int k = 1; k < RailProfile.Length; k++) { per += (RailProfile[k] - RailProfile[k - 1]).Length(); vAt[k] = per; }
            for (int s = 0; s < segs; s++)
            {
                float a0 = MathF.Tau * s / segs, a1 = MathF.Tau * (s + 1) / segs, u0 = a0 * rc * 0.5f, u1 = a1 * rc * 0.5f;
                for (int k = 0; k < RailProfile.Length - 1; k++)
                {
                    Vector2 p = RailProfile[k], q = RailProfile[k + 1];
                    var e = q - p; var n2 = new Vector2(-e.Y, e.X).Normalized();     // outward: the profile runs up the left side, over the top, down the right
                    float am = (a0 + a1) * 0.5f;
                    var n = (Out(am) * n2.X + Vector3.Up * n2.Y).Normalized();
                    Vector3 P(float a, Vector2 v) => Ring(a, rc + v.X, railBase + v.Y);
                    var target = k == RailTopSeg ? top : body;
                    float v0 = vAt[k] * 2.5f, v1 = vAt[k + 1] * 2.5f;
                    target.Quad(P(a0, p), P(a1, p), P(a1, q), P(a0, q), n, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1), Colors.White);
                }
            }
            // fishplates at the joints (every 12 m of rail): a bar each side of the web with four bolts
            int joints = (int)MathF.Round(MathF.Tau * rc / 12f);
            for (int j = 0; j < joints; j++)
            {
                float a = MathF.Tau * (j + (sg > 0 ? 0.5f : 0f)) / joints;
                foreach (float side in new[] { -1f, 1f })
                {
                    var fc = Ring(a, rc + side * 0.042f, railBase + 0.1f);
                    plates.Box(fc, Along(a), Vector3.Up, Out(a), new Vector3(0.36f, 0.042f, 0.012f), new Color(0.5f, 0.44f, 0.4f), 2f, Vector2.Zero);
                    for (int b = 0; b < 4; b++)
                    {
                        float off = (b - 1.5f) * 0.17f;
                        var bc = fc + Along(a) * off + Out(a) * side * 0.022f;
                        plates.Box(bc, Along(a), Vector3.Up, Out(a), new Vector3(0.018f, 0.018f, 0.012f), new Color(0.4f, 0.37f, 0.35f), 4f, Vector2.Zero);
                    }
                }
            }
        }
        var rustMat = RailTexMat("rust009", new Color(0.5f, 0.42f, 0.38f), 0.8f, 0.3f, 1f, 1f);
        AddMi(_geo, "TrackRails", body.Build(), rustMat, true);
        AddMi(_geo, "TrackRailIron", plates.Build(), RailTexMat("rust009", new Color(0.46f, 0.41f, 0.38f), 0.75f, 0.4f, 1f, 0.8f), true);
        var shine = new StandardMaterial3D
        {
            ResourceName = "railRunningTop", AlbedoColor = new Color(0.78f, 0.79f, 0.8f), Metallic = 1f, Roughness = 0.2f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
        if (PbrLib.Tex("metal032", "normal") is { } mn) { shine.NormalEnabled = true; shine.NormalTexture = mn; shine.NormalScale = 0.25f; shine.Uv1Scale = new Vector3(1f, 0.2f, 1f); }
        AddMi(_geo, "TrackRailTops", top.Build(), shine, false);
    }
}
