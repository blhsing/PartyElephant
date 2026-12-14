using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Review scene for the Pop prop registry (not part of the game flow): the named models side by side on snow, in the size and orientation the arena
/// uses (front = -Z faces the camera). Run:
/// <code>tools\godot\run.ps1 -EngineArgs "res://src/Minigames/Pop/PopModelGallery.tscn" -GameArgs "--win --gal=firTree,snowman,rally:prop_cottage --shot=C:\tmp\g.png --shot-at=2 --quit-at=3"</code>
/// <c>rally:stem</c> shows a raw glb (as loaded by <see cref="GlbProp"/>); <c>pop:eggnog</c> the Eggnog Slick spill (<see cref="PopEggnog"/>); <c>--gal-probe</c> logs the glb
/// node trees; <c>--gal-yaw=deg</c> turns the camera round; <c>--gal-pitch=deg</c> (with <c>--gal-dist=m</c>) looks down at the ground centre from that elevation.
/// </summary>
public partial class PopModelGallery : Node3D
{
    public override void _Ready()
    {
        PopArenaModels.RegisterAll();
        var names = (Args.Value("gal") ?? "firTree,pine,snowman,giftStack,candyCane,boulder").Split(',');
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("B9A9B4"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("C9D3E8"), AmbientLightEnergy = 0.55f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-42, -35, 0), LightColor = new Color("FFE7C8"), LightEnergy = 1.3f, ShadowEnabled = true });
        var ground = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(400, 400) }, MaterialOverride = PbrLib.Mat("packedSnowGround") };
        AddChild(ground);
        float x = 0, maxH = 1;
        var items = new List<(Node3D N, float W)>();
        foreach (var raw in names)
        {
            string nm = raw.Trim();
            Node3D n;
            if (nm == "pop:eggnog")
            {
                n = new Node3D { Name = "EggnogSlick" };
                var (pud, _) = PopEggnog.Create(n, 1);
                pud.SetInstanceShaderParameter("fade", 1f);
            }
            else if (nm.StartsWith("rally:"))
            {
                string stem = nm[6..];
                if (Args.Has("gal-probe")) GlbProp.Probe(stem);
                string? part = null; if (stem.Contains('/')) { part = stem[(stem.IndexOf('/') + 1)..]; stem = stem[..stem.IndexOf('/')]; }
                var g = GlbProp.Load(stem, part);
                n = new Node3D { Name = stem };
                if (g is not null) { n.AddChild(new MeshInstance3D { Mesh = g.Mesh }); Log.Info("props", $"gallery {stem}: {g.Vertices} verts, {g.Triangles} tris, {g.Mesh.GetSurfaceCount()} surfaces ({g.TexturedSurfaces} textured), bounds {g.Bounds.Position} + {g.Bounds.Size}"); }
            }
            else
            {
                n = ModelRegistry.Create(nm);
                if (Args.Has("gal-probe") && ModelRegistry.AliasOf(nm) is { } al) GlbProp.Probe(al);
            }
            var bb = Bounds(n, Transform3D.Identity);
            float w = Math.Max(1.5f, Math.Max(bb.Size.X, bb.Size.Z));
            maxH = Math.Max(maxH, bb.Size.Y);
            items.Add((n, w));
            Log.Info("props", $"gallery {nm}: size {bb.Size.X:0.00} x {bb.Size.Y:0.00} x {bb.Size.Z:0.00} (min y {bb.Position.Y:0.00}), glb={ModelRegistry.HasGlb(nm)}");
        }
        float total = 0; foreach (var it in items) total += it.W + 1.5f;
        x = -total / 2f;
        foreach (var it in items)
        {
            it.N.Position = new Vector3(x + it.W / 2f, 0, 0);
            AddChild(it.N);
            x += it.W + 1.5f;
        }
        float dist = Math.Max(total * 0.75f, maxH * 1.6f) + 4f;
        float yaw = Mathf.DegToRad((float)(Args.Seconds("gal-yaw") ?? 0));
        var cam = new Camera3D { Fov = 50, Far = 900, Current = true };
        AddChild(cam);
        var target = new Vector3(0, maxH * 0.45f, 0);
        cam.Position = target + new Basis(Vector3.Up, yaw) * new Vector3(0, maxH * 0.35f + dist * 0.18f, dist);
        if (Args.Seconds("gal-top") is { } top) cam.Position = target + new Basis(Vector3.Up, yaw) * new Vector3(0, (float)top, 0.01f);
        if (Args.Seconds("gal-pitch") is { } pitch)
        {
            float d = (float)(Args.Seconds("gal-dist") ?? dist), pr = Mathf.DegToRad((float)pitch);
            target = new Vector3(0, 0, 0);
            cam.Position = target + new Basis(Vector3.Up, yaw) * new Vector3(0, MathF.Sin(pr) * d, MathF.Cos(pr) * d);
        }
        cam.LookAt(target, Vector3.Up);
    }

    private static Aabb Bounds(Node n, Transform3D parent)
    {
        var t = parent; if (n is Node3D n3) t = parent * n3.Transform;
        Aabb? bb = null;
        if (n is VisualInstance3D v) bb = t * v.GetAabb();
        foreach (var c in n.GetChildren()) { var cb = Bounds(c, t); if (cb.Size != Vector3.Zero) bb = bb is null ? cb : bb.Value.Merge(cb); }
        return bb ?? new Aabb();
    }
}
