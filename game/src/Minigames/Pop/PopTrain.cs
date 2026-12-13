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
            var body = GlbPart(stem, "Body", null, Transform3D.Identity, art, "Body");
            var far = GlbPart(stem + "_lod", null, null, Transform3D.Identity, art, "Far");
            if (body is null || far is null) { rig.Root.QueueFree(); foreach (var r in rigs) r.Root.QueueFree(); return false; }
            Near(body);
            far.VisibilityRangeBegin = TrainLodDist; far.VisibilityRangeBeginMargin = 6f;
            far.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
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
        var smoke = rigs.Count > 0 && rigs[0].HasSmoke ? BuildTrainSmoke(R) : null;
        float omega = MathF.Abs(e.Data.V("omega", 0.16f));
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
                if (c == 0 && smoke is not null) smoke(f.Ck, rig.Root.Transform * rig.Smoke);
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

    /// <summary>Soft grey puffs rising from the chimney and left behind as the train runs (world space). Returns the per-frame emitter.</summary>
    private Action<float, Vector3> BuildTrainSmoke(float R)
    {
        const int N = 18;
        const float Life = 2.6f, Every = Life / N;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.9f, 0.9f, 0.92f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, VertexColorUseAsAlbedo = true,
            Roughness = 1f, DisableReceiveShadows = true,
        };
        var mm = AddMulti(_geo, "TrainSmoke", new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 }, mat, N, false);
        mm.CustomAabb = new Aabb(new Vector3(-R - 12, -2, -R - 12), new Vector3(2 * R + 24, 24, 2 * R + 24));
        var born = new float[N]; var at = new Vector3[N]; var drift = new Vector3[N];
        Array.Fill(born, -999f);
        float last = 0f; int next = 0; float nextAt = 0f;
        return (ck, stack) =>
        {
            if (ck < last - 0.5f) { Array.Fill(born, -999f); nextAt = ck; }
            last = ck;
            while (nextAt <= ck)
            {
                born[next] = nextAt; at[next] = stack;
                float h = PopNoise.Hash(next * 1.7f, nextAt);
                drift[next] = new Vector3(h - 0.5f, 0, PopNoise.Hash(nextAt, next * 0.9f) - 0.5f) * 0.9f;
                next = (next + 1) % N; nextAt += Every;
                if (ck - nextAt > Life) nextAt = ck - Life;
            }
            for (int i = 0; i < N; i++)
            {
                float t = ck - born[i];
                if (t < 0f || t >= Life) { mm.Multimesh.SetInstanceTransform(i, Mg.Hidden); continue; }
                float k = t / Life;
                var p = at[i] + new Vector3(0, 0.25f + 3.2f * k - 0.9f * k * k, 0) + drift[i] * (0.4f + 2.2f * k);
                float s = 0.55f + 2.1f * MathF.Sqrt(k);
                mm.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new Vector3(s, s * 0.85f, s)), p));
                float alpha = MathF.Min(1f, t * 8f) * (1f - k) * (1f - k) * 0.62f;
                float shade = 0.82f + 0.12f * k;
                mm.Multimesh.SetInstanceColor(i, new Color(shade, shade, shade * 1.02f, alpha));
            }
        };
    }
}
