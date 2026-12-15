using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The critters of Critter Country (Core <see cref="RallyCritters"/>: reindeer, penguins and toy soldiers crossing, the snowman's snowballs, the
/// bauble gate, the present-throwing elf, the yeti's snow slide) drawn from the same pure functions of the element clock the sim collides with,
/// plus each being's knock from the frame (<see cref="RallyFrame.Cr"/>: a kart, an item or another knocked being threw it, JingleRally.CritterPhysics.cs).
/// The models are the Blender-made <c>critter_*</c> glbs (assets-src/rally/build_critter_cast.py), each a flat set of rigid parts with their pivots;
/// <c>critter_anims.json</c> gives the logical chain (shin under leg, head under neck...) and the clips: idle, walk (by distance walked, so feet do
/// not skate), the wind-ups, the choreographed hit reactions (a penguin belly-slides, soldiers scatter like skittles and lose their hats, the
/// snowman's head pops off) and the recovery. Herds swap to a low model beyond <see cref="CritterNear"/> m and everything is culled beyond
/// <see cref="CritterFar"/> m. No crossing warnings: the critters simply cross. The timed effects of a reaction (powder, dizzy stars, confetti,
/// chips) are queued in <see cref="CritterFxQueue"/> for the view's particles and sounds.
/// </summary>
public sealed partial class RallyTrackScene
{
    private const float CritterNear = 55f, CritterFar = 260f;
    /// <summary>Drawn height (m) of each kind: larger than life so a being reads at race distance; the sim's hit circles and heights (RallyCritters.BeingRadius, BeingTop) match.</summary>
    private static float CritterHeight(string rig) => rig switch
    {
        "reindeer" => 2.86f, "penguin" => 1.84f, "soldier" => 2.52f, "snowman" => 3.3f, "elf" => 1.75f, "yeti" => 3.32f, _ => 1f,
    };

    private static Dictionary<string, CritterRigData>? _rigs;
    private static Dictionary<string, CritterRigData> Rigs
    {
        get
        {
            if (_rigs is not null) return _rigs;
            try
            {
                using var f = FileAccess.Open(RallyGlb.Dir + "critter_anims.json", FileAccess.ModeFlags.Read);
                _rigs = f is null ? new() : CritterRigData.Parse(f.GetAsText());
            }
            catch (Exception e) { Log.Warn("rally", $"critter_anims.json: {e.Message}"); _rigs = new(); }
            return _rigs;
        }
    }

    // ------------------------------------------------------------------ knocks from the frame and effects to the view

    private readonly Dictionary<(int P, int E, int B), RallyCritKnock> _knocks = new();
    private float _knockAt;

    /// <summary>The knocked beings of the current frame (<see cref="RallyFrame.Cr"/>) and its clock (s): poses follow them until the next frame.</summary>
    public void SetCritterKnocks(RallyCritKnock[]? cr, float frameClock)
    {
        _knocks.Clear();
        if (cr is not null) foreach (var k in cr) _knocks[(k.P, k.E, k.B)] = k;
        _knockAt = frameClock;
    }

    /// <summary>A timed effect of a critter's reaction for the view to draw and sound: where, what (the action of critter_anims.json: powder, stars,
    /// confetti, chips, release, catch...), which critter kind.</summary>
    public readonly record struct CritterFxEvent(Vector3 Pos, string Action, RallyElementKind Kind, Vector3 Dir);
    public readonly List<CritterFxEvent> CritterFxQueue = new();

    // ------------------------------------------------------------------ a rigged model

    /// <summary>A posed model: the root (placed and turned per being), each rigid part with the rig data, and the far model.</summary>
    private sealed class CritterRig
    {
        public Node3D Root = null!;
        public CritterRigData? Data;
        public string Name = "";
        public readonly Dictionary<string, MeshInstance3D> Parts = new();
        public readonly Dictionary<string, Transform3D> Pose = new();
        public float Scale = 1f;
        public float LastHit = -1f;            // the knock's seconds at the last frame (effects fire as it passes their times)
        public int Seed;

        /// <summary>Poses every part for clip <paramref name="clip"/> at <paramref name="t"/> s (2nd clip blended in by <paramref name="w"/>), with the loose parts
        /// flying off while <paramref name="hit"/> &gt;= 0 (seconds into the hit reaction).</summary>
        public void Apply(string clip, float t, float hit = -1f, Vector3 away = default, string? clip2 = null, float t2 = 0f, float w = 0f)
        {
            if (Data is null || !Data.Clips.TryGetValue(clip, out var c)) return;
            CritterRigData.Clip? c2 = clip2 is not null && w > 0.001f && Data.Clips.TryGetValue(clip2, out var cc) ? cc : null;
            float ct = CritterRigData.ClipTime(c, t), ct2 = c2 is null ? 0f : CritterRigData.ClipTime(c2, t2);
            Span<float> v = stackalloc float[6]; Span<float> v2 = stackalloc float[6];
            var root = Local(c, "root", ct, c2, ct2, w, v, v2, true, Vector3.Zero);
            foreach (var p in Data.Order)
            {
                var (px, py, pz) = Data.Parts[p];
                var pivot = new Vector3(px, py, pz);
                Transform3D parent;
                if (Data.Chains.TryGetValue(p, out var pn) && Pose.TryGetValue(pn, out var pp))
                {
                    var (qx, qy, qz) = Data.Parts[pn];
                    parent = pp; pivot -= new Vector3(qx, qy, qz);
                }
                else parent = root;
                var x = parent * Local(c, p, ct, c2, ct2, w, v, v2, false, pivot);
                if (hit >= 0f && Data.Loose.Contains(p)) x = Loose(p, x, hit, away);
                Pose[p] = x;
                if (Parts.TryGetValue(p, out var node)) node.Transform = x;
            }
        }

        private static Transform3D Local(CritterRigData.Clip c, string track, float t, CritterRigData.Clip? c2, float t2, float w, Span<float> v, Span<float> v2, bool root, Vector3 pivot)
        {
            int n = root ? 6 : 3;
            for (int i = 0; i < 6; i++) v[i] = 0f;
            CritterRigData.Sample(c, track, t, v);
            if (c2 is not null)
            {
                for (int i = 0; i < 6; i++) v2[i] = 0f;
                CritterRigData.Sample(c2, track, t2, v2);
                for (int i = 0; i < n; i++) v[i] += (v2[i] - v[i]) * w;
            }
            int r = root ? 3 : 0;
            var b = new Basis(Vector3.Back, v[r + 2]) * new Basis(Vector3.Up, v[r + 1]) * new Basis(Vector3.Right, v[r]);
            return new Transform3D(b, root ? new Vector3(v[0], v[1], v[2]) : pivot);
        }

        /// <summary>A loose part (a hat, a rifle, the snowman's head, a present's lid) between its release and catch: thrown up and away, spinning,
        /// it lands and rolls, then is pulled back onto its pivot in the last 0.25 s before the catch.</summary>
        private Transform3D Loose(string p, Transform3D attached, float hit, Vector3 away)
        {
            float rel = Data!.Release(p), cat = Data.Catch(p);
            if (rel < 0f || hit < rel) return attached;
            if (cat < 0f) cat = 99f;
            if (hit >= cat) return attached;
            float tau = hit - rel;
            float h = Seed * 0.37f + p.Length;
            var side = new Vector3(MathF.Sin(h), 0f, MathF.Cos(h)) * 0.35f;
            var dir = (away + side).Normalized();
            float vy = 3.4f, g = 11f, up = vy * tau - g * tau * tau;
            float floor = -attached.Origin.Y + 0.15f;
            float tl = (vy + MathF.Sqrt(vy * vy + 4f * g * MathF.Max(0f, -floor))) / (2f * g);
            float flyT = MathF.Min(tau, tl);
            float roll = MathF.Max(0f, tau - tl);
            var off = dir * (2.2f * flyT + 0.8f * (1f - MathF.Exp(-roll * 2f))) + Vector3.Up * MathF.Max(floor, up);
            float spin = 9f * flyT + 3f * (1f - MathF.Exp(-roll * 2f));
            var axis = new Vector3(dir.Z, 0f, -dir.X);
            if (axis.LengthSquared() < 1e-4f) axis = Vector3.Right;
            var t = new Transform3D(new Basis(axis.Normalized(), spin) * attached.Basis, attached.Origin + off);
            float back = Math.Clamp((hit - (cat - 0.25f)) / 0.25f, 0f, 1f);
            if (back <= 0f) return t;
            back = Mg.Smooth(back);
            return new Transform3D(t.Basis.Slerp(attached.Basis, back), t.Origin.Lerp(attached.Origin, back));
        }
    }

    private CritterRig CritterModel(string prop, string? lod, string rigName)
    {
        var rig = new CritterRig { Root = new Node3D { Name = prop }, Name = rigName };
        Rigs.TryGetValue(rigName, out rig.Data);
        Root.AddChild(rig.Root);
        var names = rig.Data is null ? Array.Empty<string>() : new List<string>(rig.Data.Parts.Keys).ToArray();
        var pm = RallyProps.GetParts(prop, names);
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
            Log.Error("rally", $"critter model {prop}.glb did not load (missing, or a stale import cache: run tools\\godot\\import.ps1): drawn as a red stand-in capsule");
            var n = new MeshInstance3D { Mesh = new MgMesh().Capsule(0.45f, 1.6f, new Vector3(0, 0.8f, 0), Mg.Red).Build(), MaterialOverride = RallyProps.WorldMat };
            Near(n); n.VisibilityRangeEnd = CritterFar; rig.Root.AddChild(n);
            return rig;
        }
        if (pm.Static is not null) { var n = new MeshInstance3D { Name = "Static", Mesh = pm.Static }; Near(n); rig.Root.AddChild(n); }
        foreach (var (pn, (mesh, pivot, _)) in pm.Parts)
        {
            var n = new MeshInstance3D { Name = pn, Mesh = mesh, Transform = pivot };
            Near(n); rig.Root.AddChild(n);
            rig.Parts[pn] = n;
        }
        float h = pm.Bounds.Size.Y;
        float want = CritterHeight(rigName);
        rig.Scale = want > 1.01f && h > 0.2f ? want / h : 1f;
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
    /// node at the origin (the yeti's snow slide), which Godot's visibility range would measure from the world origin: never culled by distance.</summary>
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

    /// <summary>The ground under a world point near the critter (a knocked being off its route).</summary>
    private static (float Lat, float Along) CritterLocal(RallyCritter c, float x, float z) { float dx = x - c.Ox, dz = z - c.Oz; return (dx * c.Nx + dz * c.Nz, dx * c.Tx + dz * c.Tz); }

    /// <summary>Called from <see cref="BuildElement"/> for a critter element.</summary>
    private void BuildCritter(RallyTrackModel m, RallyElementRt e, string name)
    {
        var c = e.Critter!;
        var ground = CritterGroundOf(m, c);
        var key = (m.PieceIndex, e.Index);
        switch (c.Kind)
        {
            case RallyElementKind.ReindeerCrossing:
            case RallyElementKind.PenguinParade:
            case RallyElementKind.ToySoldiers: BuildHerd(c, ground, name, key); break;
            case RallyElementKind.SnowmanRoller: BuildSnowman(c, ground, name, key); break;
            case RallyElementKind.ElfThrower: BuildElf(c, ground, name, key); break;
            case RallyElementKind.Yeti: BuildYeti(m, c, ground, name, key); break;
            case RallyElementKind.PendulumGate: BuildBaubleGate(c, ground, name, key); break;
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

    /// <summary>The knock of a being now (seconds since the hit at the render clock), or null when it is calm on its route.</summary>
    private RallyCritKnock? KnockOf((int P, int E) key, int b, float t)
    {
        if (!_knocks.TryGetValue((key.P, key.E, b), out var k)) return null;
        return k with { S = k.S + MathF.Max(0f, t - _knockAt) };
    }

    /// <summary>Places a rig for a being: on its route plus its knock (lifted while it flies, tumbled about the knock's axis), facing its heading
    /// (or the way back to its route while it walks back), and plays the clip: the hit reaction, the recovery, then the given calm clip. Returns the
    /// world position. Fires the reaction's timed effects as the knock passes them.</summary>
    private Vector3 PoseBeing(CritterRig rig, RallyCritter c, Func<float, float, float> ground, float x, float z, float heading, RallyCritKnock? kn,
        string calm, float calmT, float extraY = 0f, float tumbleCap = 99f, float tumbleFade = -1f, string? calm2 = null, float calm2T = 0f, float calmW = 0f)
    {
        float px = x, pz = z, lift = 0f, tumble = 0f, th = 0f;
        string clip = calm; float ct = calmT; float hit = -1f;
        string? c2 = calm2; float t2 = calm2T, w = calmW;
        var d = rig.Data;
        float hitLen = d is not null && d.Clips.TryGetValue("hit", out var hc) ? hc.Length : 1.5f;
        float recLen = d is not null && d.Clips.TryGetValue("recover", out var rc) ? rc.Length : 0.5f;
        if (kn is { } k)
        {
            px += k.Dx; pz += k.Dz; lift = k.Dy; th = k.Th;
            float fade = tumbleFade > 0f ? Math.Clamp(1f - (k.S - tumbleFade) / 0.3f, 0f, 1f) : 1f;
            tumble = Math.Clamp(k.Ta, -tumbleCap, tumbleCap) * fade;
            if (k.S < hitLen && k.Bk == 0) { clip = "hit"; ct = k.S; hit = k.S; c2 = null; }
            else if (k.S < hitLen + recLen) { clip = "recover"; ct = MathF.Max(0f, k.S - hitLen); c2 = null; }
            else if (k.Bk == 1 && k.Dx * k.Dx + k.Dz * k.Dz > 0.01f)
            {
                // walking back onto its route: the walk cycle, facing the way back
                heading = MathF.Atan2(-k.Dx, k.Dz);
                clip = "walk"; ct = WalkTime(rig, k.S * 3f); c2 = null;
            }
            // the reaction's timed effects, once each as the knock passes them (a new knock starts them again)
            if (d is not null && k.S < hitLen + 0.2f)
            {
                if (rig.LastHit > k.S) rig.LastHit = -1f;
                foreach (var (et, act, part) in d.Effects)
                    if (et > rig.LastHit && et <= k.S && k.S - et < 0.5f)
                    {
                        var at = new Vector3(px, ground(CritterLocal(c, px, pz).Lat, CritterLocal(c, px, pz).Along) + lift, pz);
                        if (part is not null && d.Parts.TryGetValue(part, out var pp)) at.Y += pp.Y * rig.Scale; else at.Y += 0.6f * rig.Scale;
                        CritterFxQueue.Add(new CritterFxEvent(at, act, c.Kind, new Vector3(-MathF.Cos(th), 0f, -MathF.Sin(th))));
                    }
                rig.LastHit = k.S;
            }
        }
        else rig.LastHit = -1f;
        var (lat, along) = CritterLocal(c, px, pz);
        float gy = ground(lat, along);
        rig.Root.Position = new Vector3(px, gy + lift + extraY, pz);
        // the tumble about the knock's horizontal axis (the sim's axis is (sin th, -cos th) = the push turned left: about its opposite the top tips the
        // way the push went, it falls away from what hit it), then the facing and the drawn size
        var axis = new Vector3(-MathF.Sin(th), 0f, MathF.Cos(th));
        var bas = new Basis(Vector3.Up, CritterYaw(heading)).Scaled(Vector3.One * rig.Scale);
        if (MathF.Abs(tumble) > 1e-3f) bas = new Basis(axis, tumble) * bas;
        rig.Root.Basis = bas;
        // the direction the loose parts fly: away from the hit, in the model's own space
        var away = bas.Inverse() * new Vector3(-MathF.Cos(th), 0f, -MathF.Sin(th));
        away.Y = 0f;
        rig.Apply(clip, ct, hit, away.LengthSquared() > 1e-4f ? away.Normalized() : Vector3.Back, c2, t2, w);
        return rig.Root.Position;
    }

    /// <summary>The walk cycle's clip time for <paramref name="dist"/> metres walked at drawn scale <paramref name="scale"/> (feet do not skate).</summary>
    private static float WalkTime(CritterRig rig, float dist)
    {
        if (rig.Data is null || !rig.Data.Clips.TryGetValue("walk", out var w) || w.Stride <= 0.01f) return dist;
        return dist / (w.Stride * rig.Scale) * w.Length;
    }

    // ------------------------------------------------------------------ herds

    private void BuildHerd(RallyCritter c, Func<float, float, float> ground, string name, (int, int) key)
    {
        var (prop, lod, rigName) = c.Kind switch
        {
            RallyElementKind.ReindeerCrossing => ("critter_reindeer", "critter_reindeer_lod", "reindeer"),
            RallyElementKind.PenguinParade => ("critter_penguin", "critter_penguin_lod", "penguin"),
            _ => ("critter_toy_soldier", "critter_toy_soldier_lod", "soldier"),
        };
        int n = RallyCritters.BeingCount(c);
        var rigs = new CritterRig[n];
        for (int b = 0; b < n; b++) { rigs[b] = CritterModel(prop, lod, rigName); rigs[b].Root.Name = $"{name}_{b}"; rigs[b].Seed = c.Index * 13 + b; }
        var beings = new CritterBeing[n];
        var kind = c.Kind;
        // the reindeer rear within 35 degrees (the authored rear stays readable), a penguin's tumble gives way to its belly slide after 0.4 s
        float cap = kind == RallyElementKind.ReindeerCrossing ? 0.61f : 99f, fade = kind == RallyElementKind.PenguinParade ? 0.4f : -1f;
        _elementUpdaters.Add(t =>
        {
            int cnt = RallyCritters.Beings(c, t, beings);
            for (int b = 0; b < cnt; b++)
            {
                var be = beings[b];
                var rig = rigs[b];
                // walking: the walk cycle by distance; gathering (the sim's telegraph) and resting: the idle loop, each being on its own clock
                string clip = be.State == 2 ? "walk" : "idle";
                float ct = be.State == 2 ? WalkTime(rig, be.Gait) + b * 0.13f : t + b * 0.77f;
                PoseBeing(rig, c, ground, be.X, be.Z, be.Heading, KnockOf(key, b, t), clip, ct, 0f, cap, fade);
            }
        });
    }

    // ------------------------------------------------------------------ snowman and snowball

    private void BuildSnowman(RallyCritter c, Func<float, float, float> ground, string name, (int, int) key)
    {
        var rig = CritterModel("critter_snowman", "critter_snowman_lod", "snowman");
        rig.Root.Name = name; rig.Seed = c.Index;
        var ballArt = RallyProps.Get("critter_snowball");
        float ballScale = ballArt.FromGlb ? c.Radius / MathF.Max(0.3f, ballArt.Size.X * 0.5f) : 1f;
        var ball = CritterMesh(name + "_ball", ballArt.FromGlb ? ballArt.Near : new SphereMesh { Radius = c.Radius, Height = 2f * c.Radius }, ballArt.FromGlb ? null : RallyProps.WorldMat);
        var shadow = CritterMesh(name + "_ballShadow", Mg.GroundQuad(1f), Mg.Flat(new Color(Mg.Ink, 0.5f), soft: 0.5f), false);
        var beings = new CritterBeing[1];
        // roll axis: the ball runs from the snowman's side across (and slanted along) the road
        var dir = new Vector3(-c.Side * c.Nx + c.Slant * c.Tx, 0, -c.Side * c.Nz + c.Slant * c.Tz).Normalized();
        var axis = Vector3.Up.Cross(dir).Normalized();
        float startLat = c.Side * (c.Half + RallyCritters.BallStartOut);
        float warnLen = rig.Data?.Clips.GetValueOrDefault("warn")?.Length ?? 1f;
        _elementUpdaters.Add(t =>
        {
            RallyCritters.Beings(c, t, beings);
            var be = beings[0];
            // the wind-up clip across the sim's telegraph (its push lands as the ball leaves), the idle loop otherwise
            string clip = be.State == 1 ? "warn" : "idle";
            float ct = be.State == 1 ? Math.Clamp(be.Gait / MathF.Max(0.1f, c.Warn), 0f, 1f) * warnLen : t;
            PoseBeing(rig, c, ground, be.X, be.Z, be.Heading, KnockOf(key, 0, t), clip, ct, 0f, 0.35f);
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

    private void BuildElf(RallyCritter c, Func<float, float, float> ground, string name, (int, int) key)
    {
        var rig = CritterModel("critter_elf", "critter_elf_lod", "elf");
        rig.Root.Name = name; rig.Seed = c.Index;
        var present = CritterModel("critter_present", null, "present");
        present.Root.Name = name + "_present"; present.Seed = c.Index + 5;
        var giftArt = RallyProps.Get("critter_present");
        // the present is drawn about 1.5 m across (the sim's hit circle is wider: the burst)
        float giftScale = giftArt.FromGlb ? 1.5f / MathF.Max(0.3f, giftArt.Size.X) : 1f;
        present.Scale = giftScale;
        float giftBottom = giftArt.FromGlb ? giftArt.Bounds.Position.Y * giftScale : 0f;
        present.Root.Visible = false;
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
        float warnLen = rig.Data?.Clips.GetValueOrDefault("warn")?.Length ?? 1f;
        _elementUpdaters.Add(t =>
        {
            RallyCritters.Beings(c, t, beings);
            var be = beings[0];
            float gy0 = ground(be.Lat, 0f);
            int ps = RallyCritters.Present(c, t, out float lat, out float along, out float f);
            // the throw clip across the telegraph (the present leaves the hand at its release), a hop of glee when it lands, the idle loop otherwise
            string clip = be.State == 1 ? "warn" : "idle";
            float ct = be.State == 1 ? Math.Clamp(be.Gait / MathF.Max(0.1f, c.Warn), 0f, 1f) * warnLen : t;
            float hop = be.State == 2 ? 0.25f * MathF.Sin(MathF.PI * Math.Clamp(be.Gait / 0.5f, 0f, 1f)) : 0f;
            PoseBeing(rig, c, ground, be.X, be.Z, be.Heading, KnockOf(key, 0, t), clip, ct, hop);
            var (tx, tz) = c.World(lat, along);
            float ty = ground(lat, along);
            var pk = KnockOf(key, 1, t);
            if (ps == 1)
            {
                // the arc from the elf's hand to the lane it aims at
                var from = new Vector3(be.X, gy0 + hand, be.Z);
                var to = new Vector3(tx, ty - giftBottom, tz);
                var p = from.Lerp(to, f) + Vector3.Up * (4.5f * 4f * f * (1f - f));
                present.Root.Visible = true;
                present.Root.Position = p;
                present.Root.Basis = new Basis(Vector3.Up, f * 7f).Rotated(Vector3.Right, f * 4f).Scaled(Vector3.One * giftScale);
                present.Apply("idle", t);
            }
            else if (ps is 2 or 3 || pk is not null)
            {
                // on the road; a kart that hits it sends it flying (its lid and bow pop off, confetti), else it bursts open after its moment
                float s = ps == 3 && pk is null ? 1f + 0.8f * f : 1f;
                present.Root.Visible = ps == 2 || pk is not null || f < 0.85f;
                present.Scale = giftScale * s;
                PoseBeing(present, c, ground, tx, tz, be.Heading + 0.4f, pk, "idle", t, -giftBottom * s);
            }
            else present.Root.Visible = false;
        });
    }

    // ------------------------------------------------------------------ the yeti and its snow slide

    private void BuildYeti(RallyTrackModel m, RallyCritter c, Func<float, float, float> ground, string name, (int, int) key)
    {
        var rig = CritterModel("critter_yeti", "critter_yeti_lod", "yeti");
        rig.Root.Name = name; rig.Seed = c.Index;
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
        float lastCov = -1f;
        var beings = new CritterBeing[1];
        float warnLen = rig.Data?.Clips.GetValueOrDefault("warn")?.Length ?? 1f;
        _elementUpdaters.Add(t =>
        {
            RallyCritters.Beings(c, t, beings);
            var be = beings[0];
            // the roar across the telegraph (it rears up and slams the snow down), the idle loop otherwise
            string clip = be.State == 1 ? "warn" : "idle";
            float ct = be.State == 1 ? Math.Clamp(be.Gait / MathF.Max(0.1f, c.Warn), 0f, 1f) * warnLen : t;
            var pos = PoseBeing(rig, c, ground, be.X, be.Z, be.Heading, KnockOf(key, 0, t), clip, ct, 0f, 0.31f);
            rig.Root.Position = new Vector3(pos.X, MathF.Max(pos.Y, by + 0.35f), pos.Z);
            float cov = RallyCritters.SnowCover(c, t);
            if (MathF.Abs(cov - lastCov) > 0.004f || (cov <= 0f) != (lastCov <= 0f))
            {
                lastCov = cov;
                band.Visible = cov > 0f;
                if (cov > 0f) BuildSnowBand(m, c, cov, band, -1f, 0.32f);
            }
        });
    }

    /// <summary>Thickness (m) of the yeti's snow slide over the road, where the karts drive through it.</summary>
    private const float SlideSkin = 0.03f;

    /// <summary>The snow slide's mesh over the element's stretch of road: from the yeti's edge to <paramref name="cov"/> of the width in, a soft
    /// mound up to <paramref name="depth"/> m deep that thins to nothing at its inner edge. With <paramref name="lineWidth"/> &gt; 0: only a thin line at the
    /// inner edge.</summary>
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

    private void BuildBaubleGate(RallyCritter c, Func<float, float, float> ground, string name, (int, int) key)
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
                // the post is modelled about 1 m tall: stretched to the beam, thickened to a 0.6 m pole
                var n = CritterMesh($"{name}_post{sd}", postArt.Near);
                float hh = (c.Oy + c.BeamHeight + 0.2f - gy) / MathF.Max(0.2f, postTop), ww = 0.6f / MathF.Max(0.05f, postArt.Size.X);
                n.Transform = new Transform3D(new Basis(Vector3.Up, yawRoad).Scaled(new Vector3(ww, hh, ww)), p);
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
        // the swinging part: a rope and the glass bauble on its ring, turned about the road's direction at the pivot (and knocked off its swing by a
        // kart: the sim's knock is a sideways displacement on a spring, drawn as the rope's extra angle and a wild twist)
        var swing = new Node3D { Name = name + "_swing", Position = pivot };
        Root.AddChild(swing);
        var baubleArt = RallyProps.Get("critter_bauble");
        float bs = baubleArt.FromGlb ? c.Radius / MathF.Max(0.3f, baubleArt.Size.X * 0.5f) : 1f;
        float ring = baubleArt.FromGlb ? baubleArt.Bounds.End.Y * bs : 0f;           // the ring's top above the bauble's centre
        float rope = MathF.Max(0.5f, c.Length - ring);
        var ropeNode = new MeshInstance3D { Name = "Rope", Mesh = new MgMesh().Cyl(0.06f, 0.06f, rope, new Vector3(0, -rope * 0.5f, 0), new Color("D9C9A0"), 6).Build(), MaterialOverride = RallyProps.WorldMat, VisibilityRangeEnd = CritterFar };
        swing.AddChild(ropeNode);
        var rig = CritterModel("critter_bauble", "critter_bauble_lod", "bauble");
        rig.Root.Name = name + "_bauble"; rig.Seed = c.Index;
        rig.Scale = bs;
        Root.RemoveChild(rig.Root);
        swing.AddChild(rig.Root);
        var shadow = CritterMesh(name + "_shadow", Mg.GroundQuad(1f), Mg.Flat(new Color(Mg.Ink, 0.45f), soft: 0.6f), false);
        var axis = t3.Normalized();
        _elementUpdaters.Add(t =>
        {
            float th = RallyCritters.PendulumAngle(c, t);
            var kn = KnockOf(key, 0, t);
            float hit = -1f;
            if (kn is { } k)
            {
                // the knock's sideways displacement as an extra rope angle, its push along the road as a tilt of the swing plane
                float dl = k.Dx * c.Nx + k.Dz * c.Nz, da = k.Dx * c.Tx + k.Dz * c.Tz;
                th += MathF.Atan2(dl, c.Length);
                swing.Basis = new Basis(axis, -th) * new Basis(new Vector3(c.Nx, 0f, c.Nz), MathF.Atan2(da, c.Length));
                if (k.S < (rig.Data?.Clips.GetValueOrDefault("hit")?.Length ?? 2f)) hit = k.S;
            }
            else swing.Basis = new Basis(axis, -th);                    // + swings toward the right of the road (the sim's lateral)
            rig.Root.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * bs), new Vector3(0, -c.Length, 0));
            if (hit >= 0f) rig.Apply("hit", hit); else rig.Apply("idle", t);
            var bp = rig.Root.GlobalPosition;
            var (lat, along) = CritterLocal(c, bp.X, bp.Z);
            float gy = ground(lat, along);
            shadow.Position = new Vector3(bp.X, gy + 0.06f, bp.Z);
            float sz = c.Radius * 2.4f * Math.Clamp(1.6f - (bp.Y - gy - c.Radius) / 6f, 0.4f, 1.2f);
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
