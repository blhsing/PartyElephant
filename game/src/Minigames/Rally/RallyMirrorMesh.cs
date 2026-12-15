using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Left-right mirrored copies of meshes (local x negated, normals and tangents with it, triangle winding reversed so the faces still point
/// out). The mirrored track variant negates x everywhere; one-off landmark art that was fitted to the road's plan (Santa's pieces on Santa's
/// Workshop Run, re-laid onto the road in Blender) must be mirrored with it or it no longer fits the mirrored road.
/// </summary>
public static class RallyMirrorMesh
{
    public static ArrayMesh Mirror(Mesh src)
    {
        var mesh = new ArrayMesh();
        for (int s = 0; s < src.GetSurfaceCount(); s++)
        {
            var arrays = src.SurfaceGetArrays(s);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int i = 0; i < verts.Length; i++) verts[i].X = -verts[i].X;
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            if (arrays[(int)Mesh.ArrayType.Normal].VariantType != Variant.Type.Nil)
            {
                var nrm = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                for (int i = 0; i < nrm.Length; i++) nrm[i].X = -nrm[i].X;
                arrays[(int)Mesh.ArrayType.Normal] = nrm;
            }
            if (arrays[(int)Mesh.ArrayType.Tangent].VariantType != Variant.Type.Nil)
            {
                // x negated, and the bitangent's handedness flips with the mirror (the UVs stay the same)
                var tan = arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array();
                for (int i = 0; i + 3 < tan.Length; i += 4) { tan[i] = -tan[i]; tan[i + 3] = -tan[i + 3]; }
                arrays[(int)Mesh.ArrayType.Tangent] = tan;
            }
            int[] idx;
            if (arrays[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil) idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            else { idx = new int[verts.Length]; for (int i = 0; i < idx.Length; i++) idx[i] = i; }
            for (int i = 0; i + 2 < idx.Length; i += 3) (idx[i + 1], idx[i + 2]) = (idx[i + 2], idx[i + 1]);
            arrays[(int)Mesh.ArrayType.Index] = idx;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
        }
        return mesh;
    }

    /// <summary>A mirrored copy of a registered prop under <c>{name}_mirror</c> (registered once).</summary>
    public static RallyProp Prop(string name)
    {
        string key = name + "_mirror";
        if (Made.TryGetValue(key, out var have)) return have;
        var pa = RallyProps.Get(name);
        if (!pa.FromGlb) return pa;
        var b = pa.Bounds;
        var p = new RallyProp
        {
            Name = key, Near = Mirror(pa.Near), Far = pa.Far is null ? null : Mirror(pa.Far), HasLod = pa.HasLod, FromGlb = true,
            Bounds = new Aabb(new Vector3(-(b.Position.X + b.Size.X), b.Position.Y, b.Position.Z), b.Size),
        };
        RallyProps.Register(key, p);
        Made[key] = p;
        return p;
    }

    private static readonly System.Collections.Generic.Dictionary<string, RallyProp> Made = new();

    /// <summary>The name to place: <paramref name="name"/>, or its mirrored copy on the mirrored track.</summary>
    public static string Name(string name, bool mirrored) => mirrored && Prop(name).FromGlb ? name + "_mirror" : name;

    /// <summary>A part's pivot transform mirrored with its mesh (S * T * S, S = diag(-1, 1, 1)).</summary>
    public static Transform3D Pivot(Transform3D t)
    {
        var s = new Basis(new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1));
        return new Transform3D(s * t.Basis * s, new Vector3(-t.Origin.X, t.Origin.Y, t.Origin.Z));
    }
}
