using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The Snow Globe on the TV: a lit PBR landscape built from the same <see cref="PopArenaModel"/> the sim drives on (terrain heightfield, ledges, bridge,
/// lift, landmarks, dressing, every element animated from the element clock Ck), the glass dome on a walnut mantelpiece with a living room behind it,
/// item boxes, the closing cocoa and the Shake. Partial class: PopTerrain (ground), PopEnvironment (light, dome, room), PopLandmarks (big props, dressing),
/// PopElementsScene (animated elements, boxes), PopZoneFx (cocoa, warning ring, hand), PopArenaModels (procedural stand-ins registered in ModelRegistry).
/// All meshes are on <see cref="PopLayers.World"/>.
/// </summary>
public sealed partial class PopArenaScene
{
    public Node3D Root { get; } = new() { Name = "PopArena" };
    public PopArenaModel Model { get; }
    public float Radius { get; }
    public Godot.Environment Env { get; private set; } = null!;
    public DirectionalLight3D Sun { get; private set; } = null!;
    public Snowfall Snow { get; private set; } = null!;
    public int DrawStats { get; private set; }
    public IReadOnlyList<Vector3> CameraSpots => _spots;
    public IReadOnlyList<(string Name, Vector3 Pos)> Landmarks => _landmarks;
    public double BuildMs { get; private set; }

    private readonly Node3D _geo = new() { Name = "Geo" };
    private readonly List<Vector3> _spots = new();
    private readonly List<(string, Vector3)> _landmarks = new();
    private readonly List<Action<PopFrame, double, double>> _updaters = new();
    private readonly int _players;
    private float _shakeAmt;
    private double _clock;

    public PopArenaScene(PopArenaModel model, int players)
    {
        double t0 = Log.Now;
        Model = model; _players = players; Radius = model.Radius;
        PopArenaModels.RegisterAll();
        Root.AddChild(_geo);
        double ts = Log.Now;
        void Stage(string n) { double t = Log.Now; Log.Info("pop", $"  stage {n}: {(t - ts) * 1000:0} ms, mesh nodes so far {DrawStats}"); ts = t; }
        BuildEnvironment(); Stage("environment");
        BuildTerrain(); Stage("terrain");
        BuildLandmarks(); Stage("landmarks");
        BuildDressing(); Stage("dressing");
        BuildElements(); Stage("elements");
        BuildBoxes(); Stage("boxes"); FreeModelCache();
        BuildZoneFx(); Stage("zone");
        BuildCameraSpots(); Stage("spots");
        Snow = new Snowfall(Radius > 70 ? 6500 : 4800, 700, 80f) { Layers = PopLayers.World };
        Root.AddChild(Snow);
        BuildMs = (Log.Now - t0) * 1000;
        Log.Info("pop", $"arena scene for {players} players (radius {Radius:0}): {BuildMs:0} ms, {DrawStats} mesh nodes, {_updaters.Count} animated parts");
    }

    public void ApplyTo(Camera3D cam)
    {
        cam.Environment = Env;
        cam.Far = Math.Max(cam.Far, Radius * 4f + 120f);
    }

    private static MeshInstance3D Mi(string name, Mesh mesh, Material mat, bool shadow = true) => new()
    {
        Name = name, Mesh = mesh, MaterialOverride = mat,
        CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        Layers = PopLayers.World,
    };

    private MeshInstance3D AddMi(Node parent, string name, Mesh mesh, Material mat, bool shadow = true)
    {
        var m = Mi(name, mesh, mat, shadow);
        parent.AddChild(m);
        DrawStats++;
        return m;
    }

    private MultiMeshInstance3D AddMulti(Node parent, string name, Mesh mesh, Material mat, int count, bool shadow = true)
    {
        var mm = Mg.Multi(mesh, count, mat, name);
        mm.Layers = PopLayers.World;
        mm.CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        parent.AddChild(mm);
        DrawStats++;
        return mm;
    }

    // ---- the contract the view calls ----

    public void Update(PopFrame f, double age, double dt)
    {
        _clock = f.Ck;
        foreach (var u in _updaters) u(f, age, dt);
    }

    public Vector3 ElementPos(int index)
    {
        if (index < 0 || index >= Model.Elements.Length) return Vector3.Zero;
        var e = Model.Elements[index];
        return new Vector3(e.X, e.Y + ReliefAt(e.X, e.Z), e.Z);
    }

    public void OnEvent(FrameEvent e, Vector3 worldPos)
    {
        switch (e.K)
        {
            case "plateCrack": if (e.V is { } c) _plateCrack[(int)c < _plateCrack.Length ? (int)c : 0]++; break;
            case "drum": if (e.V is { } d) _drumKick[(int)d] = _clock; break;
            case "pad": if (e.V is { } p) _drumKick[(int)p] = _clock; break;
            case "gift": _giftOpenAt = _clock; _giftPos = worldPos; break;
            case "shake": _shakeAmt = 1f; break;
            case "bang": break;
        }
    }

    private void BuildCameraSpots()
    {
        float R = Radius;
        int n = R > 70 ? 14 : 10;
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Tau * i / n;
            float r = R * 0.82f;
            _spots.Add(new Vector3(MathF.Sin(a) * r, 7f + (i % 3) * 2.5f + HeightAt(MathF.Sin(a) * r, -MathF.Cos(a) * r), -MathF.Cos(a) * r));
        }
        int m = 8;
        for (int i = 0; i < m; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / m;
            float r = R * 0.45f;
            _spots.Add(new Vector3(MathF.Sin(a) * r, 9f + HeightAt(MathF.Sin(a) * r, -MathF.Cos(a) * r), -MathF.Cos(a) * r));
        }
        _spots.Add(new Vector3(0, 16, 12));
        _spots.Add(new Vector3(-14, 8, 20));
        _spots.Add(new Vector3(14, 8, -20));
        foreach (var f in Model.Floors)
            if (f.Y >= 4f && f.Support is "terrain" or "rock" or "stack" or "ice") _spots.Add(new Vector3(f.X, f.Y + 5.5f, f.Z + 7f));
    }
}
