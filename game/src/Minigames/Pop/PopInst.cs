using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>N animated copies of one registered model drawn as one MultiMesh per material (draw calls independent of N).</summary>
public sealed partial class PopArenaScene
{
    private sealed class InstSet
    {
        public readonly List<MultiMeshInstance3D> Parts = new();
        public readonly List<Transform3D> Local = new();
        public readonly List<string> Names = new();
        public string? TintOnly;
        public int Count;
        public void Set(int i, Transform3D t, Color? tint = null)
        {
            for (int k = 0; k < Parts.Count; k++)
            {
                Parts[k].Multimesh.SetInstanceTransform(i, t * Local[k]);
                if (tint is { } c) Parts[k].Multimesh.SetInstanceColor(i, TintOnly is null || Names[k].StartsWith(TintOnly) ? c : Colors.White);
            }
        }
        public void Hide(int i) { foreach (var p in Parts) p.Multimesh.SetInstanceTransform(i, Mg.Hidden); }
    }

    private InstSet MakeInst(string model, int count, string name, bool shadow = true, Node? holder = null, string? tintOnly = null)
    {
        var set = new InstSet { Count = count, TintOnly = tintOnly };
        var src = ModelRegistry.Create(model);
        foreach (var mi in Descend(src).OfType<MeshInstance3D>())
        {
            var local = mi.Transform; var parent = mi.GetParent() as Node3D;
            while (parent is not null && parent != src) { local = parent.Transform * local; parent = parent.GetParent() as Node3D; }
            var mm = AddMulti(holder ?? _geo, $"{name}_{set.Parts.Count}", mi.Mesh, mi.MaterialOverride ?? mi.GetActiveMaterial(0)!, count, shadow);
            set.Parts.Add(mm); set.Local.Add(local); set.Names.Add(mi.Name.ToString());
        }
        src.Free();
        return set;
    }
}
