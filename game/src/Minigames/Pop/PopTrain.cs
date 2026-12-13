using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The holiday steam train on the ring track, from the textured Blender art (<c>assets-src/rally/rally_real_train.py</c>): car 0 is the 2-6-0
/// locomotive, car 1 the tender, then gift wagons and lit coaches alternate. Each car sits on the rail top at the car centre the sim moves
/// (<see cref="JinglePop.TrainCarAngles"/>, one 7 m slot per car), so the visual matches the hit footprint. The wheelsets turn with the distance
/// travelled, the loco's coupling rods, connecting rods and crossheads follow the crank pins (quartered: right side 90 degrees ahead), and the
/// chimney puffs smoke. Beyond <see cref="TrainLodDist"/> each car swaps to its far model (<c>*_lod</c>, flat materials, static gear).
/// Shadows: only the far model casts them (a ShadowsOnly copy while the detailed car is shown), one flat surface per car instead of
/// every textured surface and moving part. Smoke and steam are flipbook billboards (see <see cref="BuildTrainSmoke"/>).
/// Visual only: the sim's path, timing and collision are untouched.
/// </summary>
public sealed partial class PopArenaScene
{
    private const float TrainRailTop = 0.44f, TrainLodDist = 70f;
    private static readonly string[] TrainStems = ["globe_train_loco", "globe_train_tender", "globe_train_gifts", "globe_train_coach"];

    private static string TrainStem(int car) => car switch { 0 => TrainStems[0], 1 => TrainStems[1], _ => car % 2 == 0 ? TrainStems[2] : TrainStems[3] };

    private sealed class TrainRig
    {
        public Node3D Root = null!;
        public readonly List<(MeshInstance3D N, Transform3D Home, float Radius)> Wheels = new();
        public readonly List<TrainSide> Sides = new();
        public Vector3 Smoke;
        public bool HasSmoke;
    }

    /// <summary>One side of the loco's motion: the coupling rod, connecting rod and crosshead, all in the glb's space.</summary>
    private sealed class TrainSide
    {
        public MeshInstance3D Rod = null!, Main = null!, Cross = null!;
        public Transform3D RodRest, MainRest, CrossRest;
        public Vector3 Axle;          // middle driver's axle centre
        public float Crank, Phase0, Length, Radius;
    }

    /// <summary>Builds the art train (false when the glbs are missing: the caller keeps the procedural stand-in).</summary>
    private bool BuildGlbTrain(PopElementRt e, float R, int cars, float dir)
    {
        foreach (var s in TrainStems) if (!GlbProp.Exists(s) || !GlbProp.Exists(s + "_lod")) return false;
        var artBasis = new Basis(Vector3.Up, MathF.PI);       // the art faces +Z, scene cars face -Z
        var rigs = new List<TrainRig>();
        for (int c = 0; c < cars; c++)
        {
            string stem = TrainStem(c);
            var rig = new TrainRig { Root = new Node3D { Name = $"TrainCar{c}" } };
            _geo.AddChild(rig.Root);
            var art = new Node3D { Name = "Art", Basis = artBasis };
            rig.Root.AddChild(art);
            // the detailed body (and all moving parts) cast no shadow: the far model, one flat surface, is the car's shadow at every distance
            var body = GlbPart(stem, "Body", null, Transform3D.Identity, art, "Body", false);
            var far = GlbPart(stem + "_lod", null, null, Transform3D.Identity, art, "Far");
            if (body is null || far is null) { rig.Root.QueueFree(); foreach (var r in rigs) r.Root.QueueFree(); return false; }
            Near(body);
            far.VisibilityRangeBegin = TrainLodDist; far.VisibilityRangeBeginMargin = 6f;
            far.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            var shadow = new MeshInstance3D { Name = "Shadow", Mesh = far.Mesh, Transform = far.Transform, Layers = PopLayers.World,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly, VisibilityRangeEnd = TrainLodDist };
            art.AddChild(shadow);
            DrawStats++;
            for (int k = 1; k <= 4; k++)        // every car has four wheelsets
            {
                var w = GlbPart(stem, "Wheel_" + k, null, Transform3D.Identity, art, "Wheel_" + k, false);
                if (w is null) break;
                Near(w);
                // the axle centre height above the rail top is the wheel's rolling radius
                rig.Wheels.Add((w, w.Transform, MathF.Max(0.2f, w.Transform.Origin.Y)));
            }
            if (c == 0)
            {
                var axle = rig.Wheels.Count >= 3 ? rig.Wheels[2].Home.Origin : Vector3.Zero;
                float rDrv = rig.Wheels.Count >= 3 ? rig.Wheels[2].Radius : 0.8f;
                foreach (var side in new[] { "L", "R" })
                {
                    var rod = GlbPart(stem, "Rod_" + side, null, Transform3D.Identity, art, "Rod_" + side, false);
                    var main = GlbPart(stem, "MainRod_" + side, null, Transform3D.Identity, art, "MainRod_" + side, false);
                    var cross = GlbPart(stem, "Cross_" + side, null, Transform3D.Identity, art, "Cross_" + side, false);
                    if (rod is null || main is null || cross is null) continue;
                    Near(rod); Near(main); Near(cross);
                    var p0 = rod.Transform.Origin; var c0 = cross.Transform.Origin;
                    rig.Sides.Add(new TrainSide
                    {
                        Rod = rod, Main = main, Cross = cross, RodRest = rod.Transform, MainRest = main.Transform, CrossRest = cross.Transform, Axle = axle,
                        Crank = new Vector2(p0.Y - axle.Y, p0.Z - axle.Z).Length(), Phase0 = MathF.Atan2(p0.Z - axle.Z, p0.Y - axle.Y),
                        Length = new Vector2(c0.Y - p0.Y, c0.Z - p0.Z).Length(), Radius = rDrv,
                    });
                }
                if (GlbEmpty(stem, "Smoke") is { } sm) { rig.Smoke = artBasis * sm; rig.HasSmoke = true; }
            }
            rigs.Add(rig);
        }
        MeasureTrain(rigs.Select(r => r.Root));      // the swept envelope nothing may reach into (PopTrainClearance.cs)
        float omega = MathF.Abs(e.Data.V("omega", 0.16f));
        var smoke = rigs.Count > 0 && rigs[0].HasSmoke ? BuildTrainSmoke(rigs[0].Smoke, artBasis, omega * R) : null;
        float rDrive = rigs.Count > 0 && rigs[0].Wheels.Count >= 3 ? rigs[0].Wheels[2].Radius : 0.8f;
        _updaters.Add((f, age, dt) =>
        {
            var ang = JinglePop.TrainCarAngles(e.Data, f.Ck);
            float dist = omega * R * f.Ck;                      // metres the train has rolled
            for (int c = 0; c < rigs.Count && c < ang.Length; c++)
            {
                float a = ang[c];
                var pos = new Vector3(MathF.Sin(a) * R, TrainRailTop, -MathF.Cos(a) * R);
                float yaw = MathF.Atan2(-MathF.Cos(a), -MathF.Sin(a)) + (dir < 0 ? MathF.PI : 0f);
                var rig = rigs[c];
                rig.Root.Transform = new Transform3D(new Basis(Vector3.Up, yaw), pos);
                foreach (var (n, rest, rad) in rig.Wheels) n.Transform = rest * new Transform3D(new Basis(Vector3.Right, dist / rad), Vector3.Zero);
                foreach (var s in rig.Sides) PoseSide(s, dist / s.Radius);
                if (c == 0 && smoke is not null) smoke(f.Ck, (float)dt, rig.Root.Transform, dist, rDrive);
            }
        });
        Log.Info("pop", $"  train: {cars} art cars ({string.Join(", ", TrainStems)})");
        return true;

        static void Near(GeometryInstance3D g)
        {
            g.VisibilityRangeEnd = TrainLodDist; g.VisibilityRangeEndMargin = 6f;
            g.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        }
    }

    /// <summary>The crank pin at wheel angle <paramref name="phi"/>; the crosshead slides on its guide ahead of it; the connecting rod spans both.</summary>
    private static void PoseSide(TrainSide s, float phi)
    {
        float th = phi + s.Phase0;
        var p0 = s.RodRest.Origin;
        var pin = new Vector3(p0.X, s.Axle.Y + s.Crank * MathF.Cos(th), s.Axle.Z + s.Crank * MathF.Sin(th));
        s.Rod.Transform = new Transform3D(s.RodRest.Basis, pin);
        var c0 = s.CrossRest.Origin;
        float dy = c0.Y - pin.Y;
        float cz = pin.Z + MathF.Sqrt(MathF.Max(0.01f, s.Length * s.Length - dy * dy));
        s.Cross.Transform = new Transform3D(s.CrossRest.Basis, new Vector3(c0.X, c0.Y, cz));
        s.Main.Transform = new Transform3D(new Basis(Vector3.Right, MathF.Atan2(-dy, cz - pin.Z)), new Vector3(s.MainRest.Origin.X, pin.Y, pin.Z));
    }

    /// <summary>Position of a named empty of a glb (in the glb's space), null when absent.</summary>
    private static Vector3? GlbEmpty(string stem, string name)
    {
        string path = GlbProp.Dir + stem + ".glb";
        if (!ResourceLoader.Exists(path)) return null;
        var root = ResourceLoader.Load<PackedScene>(path)?.Instantiate<Node3D>();
        if (root is null) return null;
        Vector3? hit = null;
        void Walk(Node n, Transform3D t)
        {
            if (n is Node3D n3) t *= n3.Transform;
            if (n.Name.ToString() == name) { hit = t.Origin; return; }
            foreach (var ch in n.GetChildren()) { Walk(ch, t); if (hit is not null) return; }
        }
        Walk(root, Transform3D.Identity);
        root.Free();
        return hit;
    }

    /// <summary>One flipbook smoke billboard pool of the train (kart smoke sheets and shader, plus an age tint and fade-out: <c>train_smoke.gdshader</c>).</summary>
    private GpuParticles3D TrainFx(Node parent, string name, string sheet, int pool, float life, Vector3 gravity, float drag, float spin, float grow, float soft,
        float intensity, Color ageTint, float fadeOut)
    {
        var pm = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + "kart_fx_process.gdshader") };
        pm.SetShaderParameter("gravity", gravity);
        pm.SetShaderParameter("drag", drag);
        pm.SetShaderParameter("spin", spin);
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + "train_smoke.gdshader") };
        mat.SetShaderParameter("sheet", GD.Load<Texture2D>("res://assets/minigames/fx/" + sheet + ".png"));
        mat.SetShaderParameter("grow", grow);
        mat.SetShaderParameter("soft", soft);
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("max_alpha", KartSeeThrough.PuffAlpha);   // a steam loco plume reads denser than kart smoke (0.35), still see-through
        mat.SetShaderParameter("age_tint", ageTint);
        mat.SetShaderParameter("fade_out", fadeOut);
        KartSeeThrough.Register(mat);
        var p = new GpuParticles3D
        {
            Name = name, Amount = pool, Lifetime = life, Emitting = false, LocalCoords = false,
            DrawOrder = GpuParticles3D.DrawOrderEnum.ViewDepth,
            VisibilityAabb = new Aabb(new Vector3(-400, -50, -400), new Vector3(800, 200, 800)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ProcessMaterial = pm, DrawPass1 = new QuadMesh { Size = Vector2.One, Material = mat }, Layers = PopLayers.World,
        };
        parent.AddChild(p);
        DrawStats++;
        return p;
    }

    /// <summary>
    /// The loco's smoke and steam (world space, so it trails behind the moving train): a chuff of coal smoke out of the chimney on every
    /// exhaust beat (four per driver turn), dark grey at the stack, billowing, drifting back and downwind, turning into white steam as it
    /// thins out; now and then the drain cocks hiss white steam sideways out of both cylinders. Returns the per-frame emitter
    /// (clock, dt, loco transform, metres rolled, driver radius).
    /// </summary>
    private Action<float, float, Transform3D, float, float> BuildTrainSmoke(Vector3 stack, Basis artBasis, float speed)
    {
        var holder = new Node3D { Name = "TrainSmoke" };
        _geo.AddChild(holder);
        var wind = new Vector3(0.55f, 0f, 0.3f);
        // the sheets start as a small core in the middle of the quad and fill it as they grow: quads are emitted ~3x the visible puff
        //                       name            sheet         pool life  gravity (buoyancy + wind)            drag  spin grow  soft  int   age tint (to steam white)                fade
        var coal = TrainFx(holder, "TrainChimney", "smoke_tyre", 160, 4.0f, new Vector3(0, 0.9f, 0) + wind, 1.1f, 0.45f, 3.6f, 0.9f, 1.7f, new Color(0.95f, 0.95f, 0.97f, 0.9f), 0.45f);
        var steam = TrainFx(holder, "TrainSteam", "smoke_tyre", 120, 1.2f, new Vector3(0, 0.7f, 0) + wind * 0.5f, 3.2f, 0.9f, 3.2f, 0.5f, 1.6f, new Color(1, 1, 1, 0), 0.5f);
        var rng = new RandomNumberGenerator { Seed = 0x7A1E };
        float R(float a, float b) => rng.RandfRange(a, b);
        Vector3 Jit(float s) => new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)) * s;
        const uint Flags = (uint)(GpuParticles3D.EmitFlags.Position | GpuParticles3D.EmitFlags.RotationScale | GpuParticles3D.EmitFlags.Velocity |
                                  GpuParticles3D.EmitFlags.Color | GpuParticles3D.EmitFlags.Custom);
        void Put(GpuParticles3D p, Vector3 pos, float size, Vector3 vel, Color col, float lifeSpeed, float age0 = 0.06f) =>
            p.EmitParticle(new Transform3D(Basis.Identity.Scaled(Vector3.One * size), pos), vel, col, new Color(R(0, Mathf.Tau), age0, 0, lifeSpeed), Flags);
        // drain cocks: low at the front of each cylinder, glb space (the art faces +Z)
        var cocks = new[] { artBasis * new Vector3(1.95f, 0.78f, 2.95f), artBasis * new Vector3(-1.95f, 0.78f, 2.95f) };
        float lastBeat = float.NaN, idle = 0f, hissAt = 3f, hissEnd = -1f, hissAcc = 0f;
        return (ck, dt, loco, dist, rDrv) =>
        {
            var fwd = -loco.Basis.Z;
            var trainVel = fwd * speed;
            var top = loco * stack;
            float beat = dist / (MathF.Tau * rDrv) * 4f;            // exhaust beats: four per driver turn
            bool moving = !float.IsNaN(lastBeat) && beat > lastBeat + 1e-4f;
            int beats = moving ? Math.Min(3, (int)MathF.Floor(beat) - (int)MathF.Floor(lastBeat)) : 0;
            if (float.IsNaN(lastBeat) || beat < lastBeat - 1f) beats = 0;
            lastBeat = beat;
            idle += dt;
            for (int i = 0; i < beats; i++)
            {
                idle = 0f;
                // a chuff: one dense dark core and a lighter shoulder, shot up with a little of the train's speed (the air is still: it falls behind)
                float shade = R(0.26f, 0.36f);
                Put(coal, top + Vector3.Up * 0.15f + Jit(0.1f), R(2.0f, 2.5f), trainVel * 0.15f + Vector3.Up * R(3.2f, 4.2f) + Jit(0.45f),
                    new Color(shade, shade * 0.98f, shade * 0.96f, R(0.62f, 0.8f)), R(0.9f, 1.15f));
                if (rng.Randf() < 0.6f)
                    Put(coal, top + Vector3.Up * 0.45f + Jit(0.2f), R(1.7f, 2.2f), trainVel * 0.25f + Vector3.Up * R(2.4f, 3.2f) + Jit(0.6f),
                        new Color(shade + 0.18f, shade + 0.18f, shade + 0.19f, R(0.4f, 0.55f)), R(1.0f, 1.3f));
            }
            if (idle > 0.35f)
            {
                // standing (before the start): a lazy wisp
                idle = 0f;
                Put(coal, top + Vector3.Up * 0.15f + Jit(0.08f), R(1.4f, 1.8f), Vector3.Up * R(1.2f, 1.8f) + Jit(0.2f), new Color(0.45f, 0.45f, 0.46f, 0.45f), R(0.8f, 1f));
            }
            // drain-cock hiss: now and then, both sides at once for ~0.8 s
            if (ck < hissAt - 30f) { hissAt = ck + 3f; hissEnd = -1f; }
            if (ck >= hissAt) { hissEnd = ck + R(0.6f, 0.95f); hissAt = ck + R(6f, 11f); }
            if (ck < hissEnd)
            {
                hissAcc += dt * 26f;
                for (; hissAcc >= 1f; hissAcc -= 1f)
                    foreach (var c in cocks)
                    {
                        var p = loco * c;
                        var outw = (loco.Basis * new Vector3(MathF.Sign(c.X), 0, 0)).Normalized();
                        Put(steam, p + Jit(0.06f), R(0.6f, 0.85f), trainVel * 0.5f + outw * R(3.5f, 5f) + fwd * R(0.4f, 1.2f) + Vector3.Down * R(0.1f, 0.5f) + Jit(0.4f),
                            new Color(0.97f, 0.97f, 1f, R(0.45f, 0.65f)), R(0.9f, 1.25f));
                    }
            }
            else hissAcc = 0f;
        };
    }
}
