using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// Name to model registry for scenes whose art comes from the art helpers (Blender, glb): <c>Create("christmasTree")</c> returns
/// <c>res://assets/minigames/pop/models/christmasTree.glb</c> when that file exists, otherwise the registered procedural fallback (a tasteful
/// coloured, shaped stand-in: a layered fir, a gabled house ...), and for a name with neither a shaped placeholder box in a material taken
/// from the name (never a plain white cube). Dropping a glb of the right name into the folder replaces the stand-in without a code change.
/// glb conventions: Y up, origin on the ground at the centre, front toward -Z, sizes in metres as in docs/POP_PROPS.md.
/// </summary>
public static class ModelRegistry
{
    public const string Dir = "res://assets/minigames/pop/models/";
    private static readonly Dictionary<string, Func<Node3D>> Fallbacks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, PackedScene?> Scenes = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Reported = new();
    public static int FromGlb, FromFallback;

    /// <summary>Registers (or replaces) the procedural stand-in of a model name.</summary>
    public static void Register(string name, Func<Node3D> build) => Fallbacks[name] = build;

    public static bool HasGlb(string name) => Scene(name) is not null;

    private static PackedScene? Scene(string name)
    {
        if (Scenes.TryGetValue(name, out var s)) return s;
        string path = Dir + name + ".glb";
        PackedScene? ps = null;
        try { if (ResourceLoader.Exists(path)) ps = ResourceLoader.Load<PackedScene>(path); }
        catch (Exception e) { Log.Warn("pop", $"model {name}: {e.Message}"); }
        return Scenes[name] = ps;
    }

    /// <summary>A fresh instance of the model (the glb, else the registered fallback, else a coloured placeholder).</summary>
    public static Node3D Create(string name)
    {
        if (Scene(name) is { } ps)
        {
            FromGlb++;
            return ps.Instantiate<Node3D>();
        }
        FromFallback++;
        if (Fallbacks.TryGetValue(name, out var fb))
        {
            var n = fb();
            n.Name = name;
            return n;
        }
        if (Reported.Add(name)) Log.Warn("pop", $"model '{name}': no glb and no fallback registered, using a placeholder");
        return Placeholder(name);
    }

    /// <summary>A neutral, tasteful stand-in: a rounded tinted block whose colour comes from the name's hash (a muted festive palette).</summary>
    public static Node3D Placeholder(string name)
    {
        string[] pal = ["B0463A", "3E7C5A", "C79A3B", "5878A8", "8C5E8A", "A9623A"];
        uint h = 2166136261; foreach (char c in name) { h ^= c; h *= 16777619; }
        var col = new Color(pal[h % pal.Length]);
        var root = new Node3D { Name = name };
        var mesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2, 2, 2) },
            Position = new Vector3(0, 1, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = col, Roughness = 0.45f, ClearcoatEnabled = true, Clearcoat = 0.5f },
        };
        root.AddChild(mesh);
        return root;
    }
}
