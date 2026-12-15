using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The critters of Critter Country (Core <see cref="RallyCritters"/>: reindeer and penguin crossings, the snowman's snowballs, the bauble
/// gate, toy soldiers, the present-throwing elf, the yeti's snow slide) drawn from the same pure functions of the element clock the sim
/// collides with, so a being is where its hit circle is. The models are the Blender-made <c>critter_*</c> glbs with moving parts
/// (legs, heads, arms, flippers, the windmill's sails), posed procedurally from each being's state and gait. Herds swap to a low-vertex
/// model beyond <see cref="CritterNear"/> m and everything is culled beyond <see cref="CritterFar"/> m (Godot visibility ranges, per camera).
/// The glb materials are the prop material, so the camera's occlusion dither makes a critter between the camera and the kart see-through.
/// </summary>
public sealed partial class RallyTrackScene
{
    private const float CritterNear = 55f, CritterFar = 260f;
    /// <summary>Model scale of the herds (the glbs are life size: a 2 m reindeer, a 1 m penguin, a 1.8 m soldier), matched by the sim's numbers.</summary>
    private static float HerdScale(RallyElementKind k) => k switch { RallyElementKind.ReindeerCrossing => 1.35f, RallyElementKind.PenguinParade => 1.7f, _ => 1.4f };
    /// <summary>The snowman and the elf stand on the verge (only their snowball and present hit), drawn larger to read from the road.</summary>
    private const float SnowmanScale = 1.3f, ElfScale = 1.45f;

    /// <summary>A posed model: the root (placed and turned per being), each moving part with its rest pivot, and the far model.</summary>
    private sealed class CritterRig
    {
        public Node3D Root = null!;
        public readonly Dictionary<string, (MeshInstance3D Node, Transform3D Pivot)> Parts = new();
        public void Pose(string part, Basis b)
        {
            if (Parts.TryGetValue(part, out var p)) p.Node.Transform = p.Pivot * new Transform3D(b, Vector3.Zero);
        }
        public void Pose(string part, Vector3 axis, float angle) => Pose(part, new Basis(axis, angle));
    }

    private CritterRig CritterModel(string prop, string? lod, params string[] parts)
    {
        var rig = new CritterRig { Root = new Node3D { Name = prop } };
        Root.AddChild(rig.Root);
        var pm = RallyProps.GetParts(prop, parts);
        var lp = lod is null ? null : RallyProps.Get(lod);
        bool hasLod = lp is { FromGlb: true };
        float nearEnd = hasLod ? CritterNear : CritterFar;
        void Near(MeshInstance3D n)
        {
            n.VisibilityRangeEnd = nearEnd; n.VisibilityRangeEndMargin = 6f;
            n.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            n.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        }
        if (pm is null)
        {
            // the art is missing: a stand-in capsule so the hazard is still seen
            var n = new MeshInstance3D { Mesh = new MgMesh().Capsule(0.45f, 1.6f, new Vector3(0, 0.8f, 0), Mg.Red).Build(), MaterialOverride = RallyProps.WorldMat };
            Near(n); n.VisibilityRangeEnd = CritterFar; rig.Root.AddChild(n);
            return rig;
        }
        if (pm.Static is not null) { var n = new MeshInstance3D { Name = "Body", Mesh = pm.Static }; Near(n); rig.Root.AddChild(n); }
        foreach (var (pn, (mesh, pivot, _)) in pm.Parts)
        {
            var n = new MeshInstance3D { Name = pn, Mesh = mesh, Transform = pivot };
            Near(n); rig.Root.AddChild(n);
            rig.Parts[pn] = (n, pivot);
        }
        if (hasLod)
        {
            var far = new MeshInstance3D { Name = "Far", Mesh = lp!.Near, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            far.VisibilityRangeBegin = CritterNear; far.VisibilityRangeBeginMargin = 6f; far.VisibilityRangeEnd = CritterFar;
            far.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            rig.Root.AddChild(far);
        }
        return rig;
    }

    /// <summary>A plain mesh node culled beyond <see cref="CritterFar"/> m. <paramref name="worldSpace"/>: the mesh is built in world coordinates on a
    /// node at the origin (the yeti's snow slide, a crossing's road band), which Godot's visibility range would measure from the world origin and
    /// hide near critters far from it: never culled by distance.</summary>
    private MeshInstance3D CritterMesh(string name, Mesh mesh, Material? mat = null, bool shadow = true, bool worldSpace = false)
    {
        var n = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = mat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        if (!worldSpace) n.VisibilityRangeEnd = CritterFar;
        Root.AddChild(n);
        return n;
    }

    /// <summary>Godot yaw of a model whose front is +Z for a sim heading (facing (sin h, -cos h)).</summary>
    private static float CritterYaw(float heading) => Mathf.Pi - heading;

    /// <summary>The ground a being stands on: the sim's ground on the road and its verge, the terrain beyond; looked up in 0.25 m steps.</summary>
    private Func<float, float, float> CritterGroundOf(RallyTrackModel m, RallyCritter c)
    {
        var cache = new Dictionary<(int, int), float>();
        return (lat, along) =>
        {
            var key = ((int)MathF.Round(lat * 4f), (int)MathF.Round(along * 4f));
            if (cache.TryGetValue(key, out float y)) return y;
            var (x, z) = c.World(key.Item1 / 4f, key.Item2 / 4f);
            var tp = m.Project(x, z, -1, c.Oy);
            y = MathF.Abs(tp.D) < tp.Half + 7.5f && m.HasGround(tp) ? m.GroundHeight(tp) : Terrain.Height(x, z);
            cache[key] = y;
            return y;
        };
    }

    /// <summary>Called from <see cref="BuildElement"/> for a critter element.</summary>
    private void BuildCritter(RallyTrackModel m, RallyElementRt e, string name)
    {
        var c = e.Critter!;
        var ground = CritterGroundOf(m, c);
        switch (c.Kind)
        {
            case RallyElementKind.ReindeerCrossing:
            case RallyElementKind.PenguinParade:
            case RallyElementKind.ToySoldiers: BuildHerd(c, ground, name); break;
            case RallyElementKind.SnowmanRoller: BuildSnowman(c, ground, name); break;
            case RallyElementKind.ElfThrower: BuildElf(c, ground, name); break;
            case RallyElementKind.Yeti: BuildYeti(m, c, ground, name); break;
            case RallyElementKind.PendulumGate: BuildBaubleGate(c, ground, name); break;
        }
    }

    /// <summary>Keeps the dressing off the critters' banks (the sim's solid props already do, see <see cref="RallyCritters.Footprint"/>).</summary>
    private void AddCritterZones()
    {
        foreach (var piece in Model.Pieces)
            foreach (var e in piece.Elements)
                if (e.Critter is { } c)
                    foreach (var (x, z, r) in RallyCritters.Footprint(c)) _zones.Add((new Vector3(x, c.Oy - 50f, z), r));
    }

    // ------------------------------------------------------------------ herds

    private void BuildHerd(RallyCritter c, Func<float, float, float> ground, string name)
    {
        var (prop, lod, parts) = c.Kind switch
        {
            RallyElementKind.ReindeerCrossing => ("critter_reindeer", "critter_reindeer_lod", new[] { "Head", "Leg_FL", "Leg_FR", "Leg_RL", "Leg_RR", "Tail" }),
            RallyElementKind.PenguinParade => ("critter_penguin", "critter_penguin_lod", new[] { "Head", "Flipper_L", "Flipper_R" }),
            _ => ("critter_toy_soldier", "critter_toy_soldier_lod", new[] { "Leg_L", "Leg_R", "Arm_L", "Arm_R" }),
        };
        int n = RallyCritters.BeingCount(c);
        var rigs = new CritterRig[n];
        for (int b = 0; b < n; b++) { rigs[b] = CritterModel(prop, lod, parts); rigs[b].Root.Name = $"{name}_{b}"; }
        var beings = new CritterBeing[n];
        var warn = CrossingWarning(c, ground, name);
        var kind = c.Kind;
        // drawn larger than life so a herd reads at race distance; the sim's hit circles and heights (RallyCritters.BeingRadius, BeingTop) match
        float scale = HerdScale(kind);
        _elementUpdaters.Add(t =>
        {
            int cnt = RallyCritters.Beings(c, t, beings);
            for (int b = 0; b < cnt; b++)
            {
                var be = beings[b];
                var rig = rigs[b];
                float gy = ground(be.Lat, be.Along);
                float bob = 0f, roll = 0f;
                float wob = t * 7f + b * 1.7f;                                  // per-being clock offset: a herd does not move in step
                switch (kind)
                {
                    case RallyElementKind.ReindeerCrossing:
                    {
                        float ph = be.Gait / 1.7f * Mathf.Tau + b;
                        float sw = be.State == 2 ? 0.55f * MathF.Sin(ph) : 0f;
                        float paw = be.State == 1 ? 0.7f * MathF.Max(0f, MathF.Sin(wob * 1.3f)) : 0f;
                        rig.Pose("Leg_FL", Vector3.Right, sw - paw);
                        rig.Pose("Leg_RR", Vector3.Right, sw);
                        rig.Pose("Leg_FR", Vector3.Right, -sw);
                        rig.Pose("Leg_RL", Vector3.Right, -sw);
                        // resting: graze (nose down); telegraph: head up and tossing; walking: a nod with the stride
                        float head = be.State == 0 ? 0.65f + 0.08f * MathF.Sin(t * 1.3f + b) : be.State == 1 ? -0.25f + 0.12f * MathF.Sin(wob * 2f) : 0.12f * MathF.Sin(ph * 2f);
                        rig.Pose("Head", Vector3.Right, head);
                        rig.Pose("Tail", Vector3.Right, -0.3f + 0.25f * MathF.Sin(t * 9f + b));
                        bob = be.State == 2 ? 0.06f * MathF.Abs(MathF.Sin(ph)) : 0f;
                        break;
                    }
                    case RallyElementKind.PenguinParade:
                    {
                        float ph = be.Gait / 0.55f * Mathf.Tau + b;
                        roll = be.State == 2 ? 0.16f * MathF.Sin(ph) : be.State == 1 ? 0.06f * MathF.Sin(wob) : 0f;
                        float flap = be.State == 1 ? 0.25f + 0.75f * MathF.Abs(MathF.Sin(wob * 2f)) : be.State == 2 ? 0.35f : 0.05f;
                        rig.Pose("Flipper_L", Vector3.Back, flap);
                        rig.Pose("Flipper_R", Vector3.Back, -flap);
                        rig.Pose("Head", Vector3.Up, be.State == 0 ? 0.5f * MathF.Sin(t * 0.9f + b) : 0f);
                        bob = be.State == 2 ? 0.04f * MathF.Abs(MathF.Sin(ph)) : 0f;
                        break;
                    }
                    default:
                    {
                        // march: legs and the free arm swing with the stride; telegraph: marking time on the spot; resting: at attention
                        float ph = be.State == 2 ? be.Gait / 1.1f * Mathf.Tau : be.State == 1 ? wob * 1.2f : 0f;
                        float sw = be.State == 0 ? 0f : 0.5f * MathF.Sin(ph);
                        rig.Pose("Leg_L", Vector3.Right, sw);
                        rig.Pose("Leg_R", Vector3.Right, -sw);
                        rig.Pose("Arm_L", Vector3.Right, -0.8f * sw);
                        rig.Pose("Arm_R", Vector3.Right, 0f);
                        bob = be.State == 0 ? 0f : 0.04f * MathF.Abs(MathF.Sin(ph));
                        break;
                    }
                }
                rig.Root.Position = new Vector3(be.X, gy + bob, be.Z);
                rig.Root.Basis = (new Basis(Vector3.Up, CritterYaw(be.Heading)) * new Basis(Vector3.Back, roll)).Scaled(Vector3.One * scale);
            }
            int st = RallyCritters.Phase(c, t, out _);
            warn.Set(st != 0, t);
        });
    }

    /// <summary>The warning kit of a herd crossing (lit while it gathers and crosses, see <see cref="HerdWarning.Set"/>): a yellow crossing painted
    /// on the road that glows amber and blinks, tall diamond signs with the herd's silhouette and two lamps that flash in turn like a level crossing at
    /// both edges of the crossing, and the same signs 45 m before it.</summary>
    private sealed class HerdWarning
    {
        public readonly List<MeshInstance3D> LampsA = new(), LampsB = new();
        public MeshInstance3D? Band;
        public void Set(bool on, float t)
        {
            bool odd = (int)(t * 2.6f) % 2 == 1;
            foreach (var l in LampsA) l.Visible = on && !odd;
            foreach (var l in LampsB) l.Visible = on && odd;
            if (Band is not null) Band.Visible = on && (int)(t * 5.2f) % 2 == 0;
        }
    }

    private HerdWarning CrossingWarning(RallyCritter c, Func<float, float, float> ground, string name)
    {
        var w = new HerdWarning();
        var glow = Mg.Mat("rally_glow", ("energy", 2.6f), ("pulse", 0.0f));
        var glowRed = Mg.Mat("rally_glow", ("energy", 2.8f), ("pulse", 0.0f));
        var lampMesh = new MgMesh().Sphere(0.3f, Vector3.Zero, Mg.Tangerine, null, 10).Build();
        var redMesh = new MgMesh().Sphere(0.3f, Vector3.Zero, new Color("FF3B2E"), null, 10).Build();
        var up = Vector3.Up;
        var fw = new Vector3(c.Tx, 0, c.Tz); var rt = new Vector3(c.Nx, 0, c.Nz);
        float bw = RallyCritters.BeingRadius(c.Kind) + 1.4f;            // half the painted band along the road: the herd's file plus a margin
        Vector3 G(float lat, float along, float lift) { var (x, z) = c.World(lat, along); return new Vector3(x, ground(lat, along) + lift, z); }

        // ---- the painted crossing: two yellow stop lines across the road and zebra bars between them (road paint), and the same shapes glowing on top
        var paint = new Color("FFC21A") with { A = 0.7f };
        var band = new MgMesh();
        void Strip(float l0, float l1, float a0, float a1, float lift, Color col, MgMesh mesh, MgMesh? road)
        {
            // split across the road in 1 m steps so the paint follows the road's bank and crown
            int n = Math.Max(1, (int)MathF.Ceiling((l1 - l0) / 1f));
            for (int i = 0; i < n; i++)
            {
                float la = l0 + (l1 - l0) * i / n, lb = l0 + (l1 - l0) * (i + 1) / n;
                var p0 = G(la, a0, lift); var p1 = G(lb, a0, lift); var p2 = G(lb, a1, lift); var p3 = G(la, a1, lift);
                mesh.Quad(p0, p1, p2, p3, col, false, up);
                road?.Quad(p0 + up * -0.008f, p1 + up * -0.008f, p2 + up * -0.008f, p3 + up * -0.008f, col, false, up);
            }
        }
        float h = c.Half - 0.4f;
        var roadPaint = M(Layer.Road, G(0, 0, 0));
        Strip(-h, h, -bw, -bw + 0.45f, 0.034f, paint, band, roadPaint);
        Strip(-h, h, bw - 0.45f, bw, 0.034f, paint, band, roadPaint);
        for (float l = -h + 0.3f; l + 0.7f <= h; l += 1.5f) Strip(l, l + 0.7f, -bw + 0.8f, bw - 0.8f, 0.034f, paint, band, roadPaint);
        w.Band = CritterMesh($"{name}_band", band.Build(), glow, false, worldSpace: true);
        w.Band.Visible = false;

        // ---- the signs: at the crossing (both edges, facing the karts coming) and 45 m before it
        foreach (float along in new[] { -bw - 2.5f, -45f })
            foreach (int sd in new[] { -1, 1 })
            {
                float lat = sd * (c.Half + 1.6f);
                var basePos = G(lat, along, 0f);
                var face = new Basis(rt, up, -fw);                     // the board faces the karts coming (local +Z back down the road)
                var deco = M(Layer.Decor, basePos);
                float top = along < -20f ? 3.4f : 3.9f;
                deco.Cyl(0.09f, 0.11f, top, basePos + up * (top * 0.5f), new Color("2A2140"), 8);
                var sign = new Transform3D(face, basePos + up * top);
                SignBoard(deco, sign, c.Kind, along < -20f ? 1.0f : 1.15f);
                // two lamps over the board, flashing in turn
                for (int k = 0; k < 2; k++)
                {
                    var lamp = CritterMesh($"{name}_lamp", k == 0 ? redMesh : lampMesh, k == 0 ? glowRed : glow, false);
                    lamp.Position = sign * new Vector3(k == 0 ? -0.5f : 0.5f, 1.45f, 0.12f);
                    lamp.Visible = false;
                    (k == 0 ? w.LampsA : w.LampsB).Add(lamp);
                    deco.Box(new Vector3(0.5f, 0.5f, 0.08f), sign * new Vector3(k == 0 ? -0.5f : 0.5f, 1.45f, -0.02f), new Color("1C1830"), null);
                }
            }
        return w;
    }

    /// <summary>A yellow diamond warning sign (black rim, the herd's black silhouette) in the frame <paramref name="at"/> (board in its XY plane,
    /// facing +Z), <paramref name="size"/> x 1.6 m across the flats.</summary>
    private static void SignBoard(MgMesh mesh, Transform3D at, RallyElementKind kind, float size)
    {
        var black = new Color("16131F"); var yellow = new Color("FFC21A");
        float s = size;
        void Part(Vector3 boxSize, float x, float y, float rotZ, Color col, float z = 0.05f)
        {
            var t = at * new Transform3D(new Basis(Vector3.Back, Mathf.DegToRad(rotZ)), new Vector3(x * s, y * s, z));
            mesh.Add(new BoxMesh { Size = boxSize * new Vector3(s, s, 1) }, t, col);
        }
        void Blob(float rx, float ry, float x, float y, Color col, float z = 0.05f)
        {
            var t = at * new Transform3D(Basis.FromScale(new Vector3(rx * s, ry * s, 0.015f)), new Vector3(x * s, y * s, z));
            mesh.Add(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 14, Rings = 7 }, t, col);
        }
        Part(new Vector3(1.72f, 1.72f, 0.05f), 0, 0, 45, black, 0f);
        Part(new Vector3(1.56f, 1.56f, 0.06f), 0, 0, 45, yellow, 0.01f);
        switch (kind)
        {
            case RallyElementKind.ReindeerCrossing:         // a leaping reindeer, facing left
                Blob(0.34f, 0.15f, 0.06f, -0.02f, black);
                Part(new Vector3(0.11f, 0.30f, 0.02f), -0.24f, 0.12f, -35, black);
                Blob(0.13f, 0.065f, -0.36f, 0.25f, black);
                Part(new Vector3(0.06f, 0.34f, 0.02f), -0.20f, -0.26f, -32, black);
                Part(new Vector3(0.06f, 0.34f, 0.02f), -0.10f, -0.27f, -18, black);
                Part(new Vector3(0.06f, 0.34f, 0.02f), 0.24f, -0.25f, 38, black);
                Part(new Vector3(0.06f, 0.34f, 0.02f), 0.33f, -0.22f, 52, black);
                Part(new Vector3(0.035f, 0.26f, 0.02f), -0.34f, 0.42f, 22, black);
                Part(new Vector3(0.035f, 0.13f, 0.02f), -0.42f, 0.47f, 70, black);
                Part(new Vector3(0.035f, 0.24f, 0.02f), -0.26f, 0.42f, -18, black);
                Part(new Vector3(0.035f, 0.12f, 0.02f), -0.20f, 0.49f, -62, black);
                Blob(0.06f, 0.04f, 0.40f, 0.07f, black);
                break;
            case RallyElementKind.PenguinParade:            // a penguin, side on, waddling left
                Blob(0.19f, 0.34f, 0.02f, -0.05f, black);
                Blob(0.13f, 0.13f, -0.02f, 0.35f, black);
                Part(new Vector3(0.13f, 0.045f, 0.02f), -0.18f, 0.33f, -8, black);
                Part(new Vector3(0.07f, 0.30f, 0.02f), 0.16f, 0.0f, 28, black);
                Part(new Vector3(0.16f, 0.05f, 0.02f), -0.06f, -0.40f, 0, black);
                Part(new Vector3(0.16f, 0.05f, 0.02f), 0.10f, -0.40f, 0, black);
                break;
            default:                                        // a toy soldier marching left, rifle on the shoulder
                Part(new Vector3(0.19f, 0.25f, 0.02f), 0.0f, 0.47f, 0, black);
                Blob(0.09f, 0.09f, 0.0f, 0.28f, black);
                Part(new Vector3(0.25f, 0.34f, 0.02f), 0.0f, 0.04f, 0, black);
                Part(new Vector3(0.08f, 0.32f, 0.02f), -0.07f, -0.29f, -16, black);
                Part(new Vector3(0.08f, 0.32f, 0.02f), 0.08f, -0.29f, 14, black);
                Part(new Vector3(0.035f, 0.62f, 0.02f), 0.18f, 0.18f, -8, black);
                Part(new Vector3(0.07f, 0.24f, 0.02f), -0.17f, 0.02f, 22, black);
                break;
        }
    }

    // ------------------------------------------------------------------ snowman and snowball

    private void BuildSnowman(RallyCritter c, Func<float, float, float> ground, string name)
    {
        var rig = CritterModel("critter_snowman", null, "Head", "Arm_L", "Arm_R");
        rig.Root.Name = name;
        var ballArt = RallyProps.Get("critter_snowball");
        float ballScale = ballArt.FromGlb ? c.Radius / MathF.Max(0.3f, ballArt.Size.X * 0.5f) : 1f;
        var ball = CritterMesh(name + "_ball", ballArt.FromGlb ? ballArt.Near : new SphereMesh { Radius = c.Radius, Height = 2f * c.Radius }, ballArt.FromGlb ? null : RallyProps.WorldMat);
        var shadow = CritterMesh(name + "_ballShadow", Mg.GroundQuad(1f), Mg.Flat(new Color(Mg.Ink, 0.5f), soft: 0.5f), false);
        var beings = new CritterBeing[1];
        // roll axis: the ball runs from the snowman's side across (and slanted along) the road
        var dir = new Vector3(-c.Side * c.Nx + c.Slant * c.Tx, 0, -c.Side * c.Nz + c.Slant * c.Tz).Normalized();
        var axis = Vector3.Up.Cross(dir).Normalized();
        float startLat = c.Side * (c.Half + RallyCritters.BallStartOut);
        _elementUpdaters.Add(t =>
        {
            RallyCritters.Beings(c, t, beings);
            var be = beings[0];
            rig.Root.Position = new Vector3(be.X, ground(be.Lat, 0f), be.Z);
            // wind-up: arms up and leaning back; the push: arms forward and leaning in; then back to rest
            float lean = 0f, raise = 0f, push = 0f;
            if (be.State == 1) { float f = Math.Clamp(be.Gait / c.Warn, 0f, 1f); raise = 1.1f * Mg.Smooth(f); lean = -0.12f * f; }
            else if (be.State == 2) { float f = Math.Clamp(be.Gait / 0.45f, 0f, 1f); raise = 1.1f * (1f - f); push = 1.1f * MathF.Sin(MathF.PI * f); lean = 0.15f * MathF.Sin(MathF.PI * f); }
            rig.Root.Basis = new Basis(Vector3.Up, CritterYaw(be.Heading)) * new Basis(Vector3.Right, lean) * Basis.FromScale(Vector3.One * SnowmanScale);
            rig.Pose("Arm_L", new Basis(Vector3.Back, raise) * new Basis(Vector3.Up, -push));
            rig.Pose("Arm_R", new Basis(Vector3.Back, -raise) * new Basis(Vector3.Up, push));
            rig.Pose("Head", Vector3.Right, be.State == 1 ? -0.15f : 0f);
            if (RallyCritters.Snowball(c, t, out float lat, out float along, out float rolled))
            {
                var (x, z) = c.World(lat, along);
                float gy = ground(lat, along);
                ball.Visible = shadow.Visible = true;
                ball.Position = new Vector3(x, gy + c.Radius, z);
                ball.Basis = new Basis(axis, rolled / c.Radius).Scaled(Vector3.One * ballScale);
                shadow.Position = new Vector3(x, gy + 0.06f, z);
                shadow.Scale = new Vector3(c.Radius * 2.6f, 1, c.Radius * 2.6f);
            }
            else if (be.State == 1)
            {
                // the next ball is packed on the bank in front of the snowman while it winds up
                float g = Math.Clamp(be.Gait / c.Warn, 0.05f, 1f);
                var (x, z) = c.World(startLat, 0f);
                float gy = ground(startLat, 0f);
                ball.Visible = true; shadow.Visible = false;
                ball.Position = new Vector3(x, gy + c.Radius * g, z);
                ball.Basis = Basis.Identity.Scaled(Vector3.One * ballScale * g);
            }
            else ball.Visible = shadow.Visible = false;
        });
    }

    // ------------------------------------------------------------------ the elf and its presents

    private void BuildElf(RallyCritter c, Func<float, float, float> ground, string name)
    {
        var rig = CritterModel("critter_elf", null, "Head", "Arm_L", "Arm_R");
        rig.Root.Name = name;
        var giftArt = RallyProps.Get("wk_gift_box_spin");
        float giftScale = giftArt.FromGlb ? 1.0f / MathF.Max(0.3f, giftArt.Height) : 1f;
        var present = CritterMesh(name + "_present", giftArt.FromGlb ? giftArt.Near : new MgMesh().Gift(new Vector3(0, 0.5f, 0), Vector3.One, Mg.Red, Mg.Gold).Build(), giftArt.FromGlb ? null : RallyProps.WorldMat);
        float giftBottom = giftArt.FromGlb ? giftArt.Bounds.Position.Y * giftScale : 0f;
        var warnMat = Mg.Mat("rally_glow", ("energy", 1.8f), ("pulse", 0.0f));
        var ring = CritterMesh(name + "_target", new MgMesh().Torus(0.85f, 1.0f, Vector3.Zero, new Color("FF5A5A"), null, 32, 4).Build(), warnMat, false);
        ring.Visible = present.Visible = false;
        // a pile of presents beside the elf (static, in the chunks)
        float pileLat = c.Side * (c.Half + RallyCritters.ElfOut + 1.6f);
        var (px, pz) = c.World(pileLat, 1.2f);
        var pile = new Vector3(px, ground(pileLat, 1.2f), pz);
        var deco = M(Layer.Decor, pile);
        Color[] cols = [Mg.Red, Mg.Pine, Mg.Gold, Mg.Ice, Mg.Pink];
        for (int k = 0; k < 5; k++)
            deco.Gift(pile + new Vector3((k % 3 - 1) * 0.7f, (k / 3) * 0.6f, (k % 2) * 0.5f), Vector3.One * (0.6f - 0.06f * k), cols[k], Mg.Snow, k * 23f);
        var beings = new CritterBeing[1];
        float hand = RallyCritters.ElfHand;
        _elementUpdaters.Add(t =>
        {
            RallyCritters.Beings(c, t, beings);
            var be = beings[0];
            float gy0 = ground(be.Lat, 0f);
            int ps = RallyCritters.Present(c, t, out float lat, out float along, out float f);
            // wind-up during the warning (arm back over the head), the throw as the present leaves, a hop of glee when it lands
            float arm = 0f, hop = 0f;
            if (be.State == 1) arm = ps == 1 ? 2.4f - 3.0f * Math.Min(1f, f * 3f) : 2.4f * Mg.Smooth(Math.Clamp(be.Gait / MathF.Max(0.2f, c.Warn - 0.95f), 0f, 1f));
            else if (be.State == 2) { arm = -0.6f; hop = 0.25f * MathF.Sin(MathF.PI * Math.Clamp(be.Gait / 0.5f, 0f, 1f)); }
            rig.Root.Position = new Vector3(be.X, gy0 + hop, be.Z);
            rig.Root.Basis = new Basis(Vector3.Up, CritterYaw(be.Heading)) * Basis.FromScale(Vector3.One * ElfScale);
            rig.Pose("Arm_R", Vector3.Right, arm);
            rig.Pose("Arm_L", Vector3.Back, 0.3f + 0.1f * MathF.Sin(t * 3f));
            rig.Pose("Head", Vector3.Right, be.State == 1 ? -0.2f : 0f);
            var (tx, tz) = c.World(lat, along);
            float ty = ground(lat, along);
            if (ps == 1)
            {
                // the arc from the elf's hand to the lane it aims at; the landing spot glows red
                var from = new Vector3(be.X, gy0 + hand, be.Z);
                var to = new Vector3(tx, ty - giftBottom, tz);
                var p = from.Lerp(to, f) + Vector3.Up * (4.5f * 4f * f * (1f - f));
                present.Visible = true;
                present.Position = p;
                present.Basis = new Basis(Vector3.Up, f * 7f).Rotated(Vector3.Right, f * 4f).Scaled(Vector3.One * giftScale);
                ring.Visible = true;
                ring.Position = new Vector3(tx, ty + 0.08f, tz);
                float rr = c.Radius * (0.5f + 0.5f * f);
                ring.Scale = new Vector3(rr, 0.05f, rr);
            }
            else if (ps == 2 || ps == 3)
            {
                float s = ps == 3 ? 1f + 0.8f * f : 1f;                     // bursts open after its moment on the road
                present.Visible = ps == 2 || f < 0.85f;
                present.Position = new Vector3(tx, ty - giftBottom * s, tz);
                present.Basis = Basis.Identity.Scaled(Vector3.One * giftScale * s);
                ring.Visible = false;
            }
            else ring.Visible = present.Visible = false;
        });
    }

    // ------------------------------------------------------------------ the yeti and its snow slide

    private void BuildYeti(RallyTrackModel m, RallyCritter c, Func<float, float, float> ground, string name)
    {
        var rig = CritterModel("critter_yeti", null, "Head", "Arm_L", "Arm_R");
        rig.Root.Name = name;
        // the yeti's boulder (it stands on it, above the snow it pushes down)
        float lat0 = c.Side * (c.Half + RallyCritters.YetiOut);
        var (bx, bz) = c.World(lat0, 0f);
        float by = ground(lat0, 0f);
        M(Layer.Decor, new Vector3(bx, by, bz)).Sphere(2.2f, new Vector3(bx, by - 0.6f, bz), new Color("8E96A8"), new Vector3(1.3f, 0.55f, 1.1f), 10)
            .Sphere(1.6f, new Vector3(bx, by + 0.1f, bz), new Color("F2F7FC"), new Vector3(1.4f, 0.25f, 1.2f), 10);
        // the slide: a band of snow on the road, rebuilt while it grows and melts (only then)
        var grain = new FastNoiseLite { Frequency = 0.09f, NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Seed = 11 };
        var snowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("E8F1FA"), Roughness = 0.85f,
            AlbedoTexture = new NoiseTexture2D { Noise = grain, Width = 128, Height = 128, Seamless = true, ColorRamp = new Gradient { Colors = new[] { new Color("C9DAEC"), new Color("F7FBFF") }, Offsets = new[] { 0f, 1f } } },
            NormalEnabled = true, NormalScale = 0.7f,
            NormalTexture = new NoiseTexture2D { Noise = grain, Width = 128, Height = 128, Seamless = true, AsNormalMap = true, BumpStrength = 5f },
            Uv1Scale = new Vector3(0.4f, 0.4f, 1),
        };
        var band = CritterMesh(name + "_snow", new ArrayMesh(), snowMat, false, worldSpace: true);
        var warnMat = Mg.Mat("rally_glow", ("energy", 1.6f), ("pulse", 0.0f));
        var edge = CritterMesh(name + "_edge", new ArrayMesh(), warnMat, false, worldSpace: true);
        float lastCov = -1f;
        BuildSnowBand(m, c, c.Cover, edge, 0.35f, 0.015f);            // where the slide will reach: a glowing line, shown while the yeti roars
        edge.Visible = false;
        var beings = new CritterBeing[1];
        _elementUpdaters.Add(t =>
        {
            RallyCritters.Beings(c, t, beings);
            var be = beings[0];
            float rise = 0f, armsUp = 0f, armsFwd = 0f, head = 0f;
            if (be.State == 1) { float f = Mg.Smooth(Math.Clamp(be.Gait / c.Warn, 0f, 1f)); rise = 0.25f * f; armsUp = 2.3f * f; head = -0.45f * f + 0.08f * MathF.Sin(t * 30f) * f; }
            else if (be.State == 2 && be.Gait < RallyCritters.YetiSlide) { float f = be.Gait / RallyCritters.YetiSlide; armsUp = 2.3f * (1f - f); armsFwd = 1.3f * MathF.Sin(MathF.PI * f); rise = 0.25f * (1f - f); }
            rig.Root.Position = new Vector3(be.X, by + 0.35f + rise, be.Z);
            rig.Root.Basis = new Basis(Vector3.Up, CritterYaw(be.Heading)) * new Basis(Vector3.Right, be.State == 1 ? -0.1f : 0f);
            rig.Pose("Arm_L", new Basis(Vector3.Back, armsUp) * new Basis(Vector3.Right, -armsFwd));
            rig.Pose("Arm_R", new Basis(Vector3.Back, -armsUp) * new Basis(Vector3.Right, -armsFwd));
            rig.Pose("Head", Vector3.Right, head + 0.05f * MathF.Sin(t * 1.4f));
            edge.Visible = be.State == 1 && (int)(t * 5f) % 2 == 0;
            float cov = RallyCritters.SnowCover(c, t);
            if (MathF.Abs(cov - lastCov) > 0.004f || (cov <= 0f) != (lastCov <= 0f))
            {
                lastCov = cov;
                band.Visible = cov > 0f;
                if (cov > 0f) BuildSnowBand(m, c, cov, band, -1f, 0.32f);
            }
        });
    }

    /// <summary>The snow slide's mesh over the element's stretch of road: from the yeti's edge to <paramref name="cov"/> of the width in, a soft
    /// mound up to <paramref name="depth"/> m deep that thins to nothing at its inner edge. With <paramref name="lineWidth"/> &gt; 0: only a thin line at the
    /// inner edge (the warning).</summary>
    /// <summary>Thickness (m) of the yeti's snow slide over the road, where the karts drive through it.</summary>
    private const float SlideSkin = 0.03f;

    private static void BuildSnowBand(RallyTrackModel m, RallyCritter c, float cov, MeshInstance3D node, float lineWidth, float depth)
    {
        var verts = new List<Vector3>(); var nrm = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        int rows = 0;
        const int Across = 7;
        float len = c.S1 - c.S0;
        int steps = Math.Max(2, (int)MathF.Ceiling(len / 1.2f));
        for (int i = 0; i <= steps; i++)
        {
            float s = c.S0 + len * i / steps;
            var pl = m.PositionAt(s, 0);
            float half = pl.Half;
            float edgeL = c.Side * (half + 0.6f), inner = c.Side * half * (1f - 2f * cov);
            // the ends of the band taper in, so the slide is a tongue, not a box
            float endF = MathF.Min(1f, MathF.Min(i, steps - i) / 2.5f);
            float innerT = edgeL + (inner - edgeL) * (0.55f + 0.45f * endF);
            float a0 = lineWidth > 0f ? innerT - c.Side * lineWidth * 0.5f : edgeL, a1 = lineWidth > 0f ? innerT + c.Side * lineWidth * 0.5f : innerT;
            for (int j = 0; j <= Across; j++)
            {
                float f = j / (float)Across;
                float d = a0 + (a1 - a0) * f;
                var p = m.PositionAt(s, d);
                float h = lineWidth > 0f ? depth : depth * endF * MathF.Sqrt(MathF.Max(0f, 1f - f * f)) * (0.85f + 0.15f * MathF.Sin(s * 1.7f + j));
                // the karts drive through the slide at the road's height (it only slows them): over the road it is a skin a few centimetres
                // thick, so the tyres stay in sight; it heaps up only past the kerb (a mound over the road buried the karts to their seats)
                float onRoad = Mg.Smooth(Math.Clamp((MathF.Abs(d) - half - 0.15f) / 0.45f, 0f, 1f));
                h = MathF.Min(h, SlideSkin + onRoad * depth);
                verts.Add(new Vector3(p.X, p.Y + 0.035f + h, p.Z));   // just over the surface-zone paint (up to 3.1 cm)
                nrm.Add(Vector3.Up);
                uvs.Add(new Vector2(d, s));
            }
            rows++;
        }
        int w = Across + 1;
        for (int i = 0; i + 1 < rows; i++)
            for (int j = 0; j < Across; j++)
            {
                int a = i * w + j, b = a + 1, cc = a + w, dd = cc + 1;
                // wind so the faces point up whichever side the yeti is on
                if (c.Side > 0) { idx.Add(a); idx.Add(cc); idx.Add(b); idx.Add(b); idx.Add(cc); idx.Add(dd); }
                else { idx.Add(a); idx.Add(b); idx.Add(cc); idx.Add(b); idx.Add(dd); idx.Add(cc); }
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = nrm.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        if (lineWidth <= 0f) mesh.RegenNormalMaps();
        node.Mesh = mesh;
    }

    // ------------------------------------------------------------------ the bauble gate

    private void BuildBaubleGate(RallyCritter c, Func<float, float, float> ground, string name)
    {
        var up = Vector3.Up;
        var t3 = new Vector3(c.Tx, 0, c.Tz);
        float postLat = c.Half + RallyCritters.GatePostOut;
        var postArt = RallyProps.Get("critter_gate_post");
        float postTop = postArt.FromGlb ? postArt.Height : c.BeamHeight;
        float yawRoad = MathF.Atan2(c.Tx, c.Tz);
        var posts = new List<Vector3>();
        foreach (int sd in new[] { -1, 1 })
        {
            var (x, z) = c.World(sd * postLat, 0f);
            float gy = ground(sd * postLat, 0f);
            var p = new Vector3(x, gy, z);
            posts.Add(p);
            if (postArt.FromGlb)
            {
                var n = CritterMesh($"{name}_post{sd}", postArt.Near);
                n.Position = p; n.Rotation = new Vector3(0, yawRoad, 0);
                n.Scale = Vector3.One * (c.Oy + c.BeamHeight + 0.2f - gy) / MathF.Max(1f, postTop);
            }
            else M(Layer.Decor, p).Cyl(0.35f, 0.45f, c.Oy + c.BeamHeight - gy, p + up * (c.Oy + c.BeamHeight - gy) * 0.5f, Mg.Red, 12);
        }
        // the beam across the road: candy stripes, at the pivot's height
        var pivot = new Vector3(c.Ox, c.Oy + c.BeamHeight, c.Oz);
        var beam = new MgMesh();
        int segs = 18;
        var a = new Vector3(posts[0].X, pivot.Y, posts[0].Z) - pivot;
        float span = a.Length();
        for (int k = 0; k < segs; k++)
        {
            float x = ((k + 0.5f) / segs * 2f - 1f) * span;
            beam.Cyl(0.28f, 0.28f, 2f * span / segs * 1.02f, new Vector3(x, 0, 0), k % 2 == 0 ? Mg.Red : Mg.Snow, 10, new Vector3(0, 0, 90));
        }
        beam.Sphere(0.45f, Vector3.Zero, Mg.Gold, null, 10);
        var beamNode = CritterMesh(name + "_beam", beam.Build(), RallyProps.WorldMat);
        beamNode.Position = pivot;
        beamNode.Basis = new Basis(up, MathF.Atan2(-a.Z, a.X));          // local +X along the beam
        // the swinging part: a rope and the glass bauble on its hook, turned about the road's direction at the pivot
        var swing = new Node3D { Name = name + "_swing", Position = pivot };
        Root.AddChild(swing);
        var baubleArt = RallyProps.Get("critter_bauble");
        float bs = baubleArt.FromGlb ? c.Radius / MathF.Max(0.3f, baubleArt.Size.X * 0.5f) : 1f;
        float hookToCentre = baubleArt.FromGlb ? -(baubleArt.Bounds.Position.Y + baubleArt.Size.X * 0.5f) * bs : 0f;
        float rope = MathF.Max(0.5f, c.Length - hookToCentre);
        var ropeNode = new MeshInstance3D { Name = "Rope", Mesh = new MgMesh().Cyl(0.06f, 0.06f, rope, new Vector3(0, -rope * 0.5f, 0), new Color("D9C9A0"), 6).Build(), MaterialOverride = RallyProps.WorldMat, VisibilityRangeEnd = CritterFar };
        swing.AddChild(ropeNode);
        var bauble = baubleArt.FromGlb
            ? new MeshInstance3D { Name = "Bauble", Mesh = baubleArt.Near, Position = new Vector3(0, -rope, 0), Scale = Vector3.One * bs }
            : new MeshInstance3D { Name = "Bauble", Mesh = new SphereMesh { Radius = c.Radius, Height = 2f * c.Radius }, MaterialOverride = RallyProps.WorldMat, Position = new Vector3(0, -c.Length, 0) };
        bauble.VisibilityRangeEnd = CritterFar; bauble.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        swing.AddChild(bauble);
        var shadow = CritterMesh(name + "_shadow", Mg.GroundQuad(1f), Mg.Flat(new Color(Mg.Ink, 0.45f), soft: 0.6f), false);
        var axis = t3.Normalized();
        _elementUpdaters.Add(t =>
        {
            float th = RallyCritters.PendulumAngle(c, t);
            swing.Basis = new Basis(axis, -th);                         // + swings toward the right of the road (the sim's lateral)
            var (lat, hgt, _) = RallyCritters.Bauble(c, t);
            var (x, z) = c.World(lat, 0f);
            float gy = ground(lat, 0f);
            shadow.Position = new Vector3(x, gy + 0.06f, z);
            float sz = c.Radius * 2.4f * Math.Clamp(1.6f - (hgt - c.Radius) / 6f, 0.4f, 1.2f);
            shadow.Scale = new Vector3(sz, 1, sz);
        });
        AddSite(pivot - up * 1f, new Color("FFD9A0"), 14f, 1.0f);
    }

    // ------------------------------------------------------------------ the gingerbread windmill (landmark)

    /// <summary>The windmill landmark beside the Elf Workshop: a static tower and sails turning slowly about the hub.</summary>
    private bool BuildWindmill(RallyLandmark l)
    {
        var pm = RallyProps.GetParts("critter_windmill", "Sails");
        if (pm is null || !pm.Parts.TryGetValue("Sails", out var sails)) return false;
        var root = new Node3D { Name = "Windmill_" + l.Id, Position = new Vector3(l.X, Terrain.Height(l.X, l.Z) - 0.3f, l.Z), Rotation = new Vector3(0, -l.Heading + Mathf.Pi, 0) };
        Root.AddChild(root);
        if (pm.Static is not null) root.AddChild(new MeshInstance3D { Name = "Tower", Mesh = pm.Static, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        var sn = new MeshInstance3D { Name = "Sails", Mesh = sails.Mesh, Transform = sails.Pivot, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        root.AddChild(sn);
        var piv = sails.Pivot;
        _elementUpdaters.Add(t => sn.Transform = piv * new Transform3D(new Basis(Vector3.Back, -0.45f * t), Vector3.Zero));
        _zones.Add((new Vector3(l.X, root.Position.Y - 2f, l.Z), 7f));
        AddSite(root.Position + Vector3.Up * 6f, new Color("FFD28A"), 16f, 1.2f);
        return true;
    }
}
