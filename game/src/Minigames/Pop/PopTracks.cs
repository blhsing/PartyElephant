using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Fading tyre tracks on the snow for ONE render layer: a ring buffer of ground-aligned strips in a single MultiMesh (one draw call, shader pop_tracks:
/// dark compressed-snow tint, lit by the scene, gone after <see cref="Life"/> seconds). Rigs near the camera feed it a contact point per wheel per frame
/// (<see cref="Feed"/>); a strip is laid every <see cref="SegLen"/> metres. At most <see cref="MaxPerFrame"/> strips per frame.
/// </summary>
public sealed partial class PopTrackLayer : Node3D
{
    public const int Capacity = 8000, Rubber = 4, Scuff = 5;
    public const float SegLen = 0.8f, Life = 20f;
    public int MaxPerFrame = 28;

    private readonly MultiMeshInstance3D _mmi;
    private readonly MultiMesh _mm;
    private readonly ShaderMaterial _mat;
    private int _head, _usedThisFrame, _count;
    private double _now;
    private struct Last { public Vector3 Pos; public bool Valid; }
    private readonly Dictionary<int, Last> _last = new();
    private static ArrayMesh? _quad;
    private const string GrainPath = "res://assets/minigames/rally/textures/lib/rubber_d_3eb9eab6.jpg";   // CC0 rubber albedo: the grain of skid marks and scuffs

    /// <summary>Strips laid down in total (diagnostics).</summary>
    public int Count => Math.Min(_count, Capacity);

    public PopTrackLayer(uint layer)
    {
        Name = "PopTracks_" + layer;
        _mat = Mg.Mat("pop_tracks");
        _mat.SetShaderParameter("life", Life);
        if (ResourceLoader.Exists(GrainPath)) _mat.SetShaderParameter("grain", GD.Load<Texture2D>(GrainPath));
        _mmi = Mg.Multi(Quad(), Capacity, _mat, "Strips", custom: true);
        _mmi.Layers = layer;
        _mm = _mmi.Multimesh;
        for (int i = 0; i < Capacity; i++) _mm.SetInstanceCustomData(i, new Color(-1000, 0, 0, 0));
        AddChild(_mmi);
    }

    private static ArrayMesh Quad()
    {
        if (_quad is not null) return _quad;
        var a = new Godot.Collections.Array(); a.Resize((int)Mesh.ArrayType.Max);
        a[(int)Mesh.ArrayType.Vertex] = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
        a[(int)Mesh.ArrayType.Normal] = new[] { Vector3.Up, Vector3.Up, Vector3.Up, Vector3.Up };
        a[(int)Mesh.ArrayType.TexUV] = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        a[(int)Mesh.ArrayType.Index] = new[] { 0, 2, 1, 0, 3, 2 };
        _quad = new ArrayMesh();
        _quad.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
        return _quad;
    }

    /// <summary>The wheel <paramref name="key"/> (rig id * 4 + wheel) touches the ground at <paramref name="contact"/>. <paramref name="up"/> is the ground normal,
    /// <paramref name="width"/> the strip width, <paramref name="surface"/> 0 snow, 1 ice, 2 slush, 3 deep snow. <paramref name="grounded"/> false lifts the pen.</summary>
    public void Feed(int key, Vector3 contact, Vector3 up, float width, int surface, double age, bool grounded, float strength = 1f, float lifeScale = 1f)
    {
        if (age > _now) _now = age;
        _last.TryGetValue(key, out var last);
        if (!grounded || (surface == Rubber || surface == Scuff || surface == 1) && strength < 0.05f) { if (last.Valid) _last[key] = default; return; }
        if (!last.Valid || (contact - last.Pos).LengthSquared() > 7f * 7f) { _last[key] = new Last { Pos = contact, Valid = true }; return; }
        var d = contact - last.Pos;
        float len = d.Length();
        if (len < SegLen) return;
        if (_usedThisFrame >= MaxPerFrame) return;                // keep the pen where it was: the longer strip is laid next frame
        _usedThisFrame++;
        var fwd = d / len;
        var right = up.Cross(fwd).Normalized();
        var fixedFwd = right.Cross(up).Normalized();
        Color tint = surface switch
        {
            Rubber => new Color(0.025f, 0.025f, 0.03f, 0.9f),
            Scuff => new Color(0.97f, 0.985f, 1.0f, 0.62f),
            1 => new Color(0.74f, 0.84f, 0.95f, 0.22f),
            2 => new Color(0.26f, 0.23f, 0.20f, 0.62f),
            3 => new Color(0.55f, 0.64f, 0.78f, 0.72f),
            _ => new Color(0.46f, 0.55f, 0.70f, 0.55f),
        };
        tint.A *= strength;
        // longer than the step by about 12 percent, so consecutive strips overlap and the outside of a curve has no gaps
        var basis = new Basis(right * width, up, fixedFwd * (len * 1.12f));
        _mm.SetInstanceTransform(_head, new Transform3D(basis, (contact + last.Pos) * 0.5f));
        _mm.SetInstanceColor(_head, tint.SrgbToLinear() with { A = tint.A });
        _mm.SetInstanceCustomData(_head, new Color((float)age, surface >= Rubber ? 1f : 0f, lifeScale, 0));
        _head = (_head + 1) % Capacity;
        _count++;
        _last[key] = new Last { Pos = contact, Valid = true };
    }

    /// <summary>Clears every strip and the clock (a new replay clip starts with a clean road).</summary>
    public void Reset()
    {
        for (int i = 0; i < Capacity; i++) _mm.SetInstanceCustomData(i, new Color(-1000, 0, 0, 0));
        _head = 0; _count = 0; _now = 0; _last.Clear();
    }

    /// <summary>Forgets the pen of a rig (it was removed or teleported).</summary>
    public void Lift(int rigId) { for (int w = 0; w < 4; w++) _last.Remove(rigId * 4 + w); }

    public override void _Process(double delta)
    {
        _usedThisFrame = 0;
        _mat.SetShaderParameter("now", (float)_now);
    }
}
