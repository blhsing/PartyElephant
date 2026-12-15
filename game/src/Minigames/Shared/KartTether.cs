using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The Tow Hook talent's tether (Jingle Rally and Jingle Pop): a candy-striped rope from the tower's nose to the hooked kart, with a steel hook
/// biting the far end. The rope sags a little and shivers while it pulls; it grows out from the tower when it is thrown (<see cref="Shoot"/>).
/// Built from a chain of short cylinders (one shared mesh), so it costs a dozen draw calls at most and needs no per-frame mesh building.
/// </summary>
public sealed partial class KartTether : Node3D
{
    private const int Segs = 14;
    private static Mesh? _seg, _hook;
    private static Material? _ropeA, _ropeB, _hookMat;
    private readonly MeshInstance3D[] _parts = new MeshInstance3D[Segs];
    private readonly MeshInstance3D _hookMi;
    private double _shotAt = -1;
    private float _alpha = -1;

    /// <summary>Rope and hook thickness scale (1 = Jingle Pop; Jingle Rally tows over up to 60 m and is watched from further away).</summary>
    public float Thick { get; init; } = 1f;

    public KartTether(uint layers)
    {
        Name = "KartTether";
        _seg ??= new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.055f, Height = 1f, RadialSegments = 6, Rings = 1 };
        _ropeA ??= new StandardMaterial3D { AlbedoColor = new Color("F4EFE6"), Roughness = 0.8f, EmissionEnabled = true, Emission = new Color("FFF6E5"), EmissionEnergyMultiplier = 0.25f };
        _ropeB ??= new StandardMaterial3D { AlbedoColor = new Color("E0453A"), Roughness = 0.8f, EmissionEnabled = true, Emission = new Color("F2364B"), EmissionEnergyMultiplier = 0.25f };
        _hookMat ??= new StandardMaterial3D { AlbedoColor = new Color("C9D3E6"), Metallic = 0.9f, Roughness = 0.25f, EmissionEnabled = true, Emission = new Color("FFC93C"), EmissionEnergyMultiplier = 0.15f };
        if (_hook is null)
        {
            // a J-hook: shank, curl and point, along -Z (it bites forward)
            var m = new MgMesh();
            var steel = new Color(1, 1, 1);
            m.Cyl(0.07f, 0.07f, 0.5f, new Vector3(0, 0, 0.1f), steel, 8, new Vector3(90, 0, 0));
            m.Torus(0.05f, 0.2f, new Vector3(0, -0.2f, -0.15f), steel, new Vector3(0, 0, 90), 14, 6);
            m.Cyl(0.0f, 0.07f, 0.2f, new Vector3(0, -0.34f, 0.02f), steel, 8, new Vector3(-90, 0, 0));
            m.Torus(0.03f, 0.09f, new Vector3(0, 0, 0.38f), steel, new Vector3(0, 0, 90), 10, 5);
            _hook = m.Build();
        }
        for (int i = 0; i < Segs; i++)
        {
            _parts[i] = new MeshInstance3D { Mesh = _seg, MaterialOverride = i % 2 == 0 ? _ropeA : _ropeB, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers };
            AddChild(_parts[i]);
        }
        _hookMi = new MeshInstance3D { Mesh = _hook, MaterialOverride = _hookMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers, Scale = Vector3.One * 1.4f };
        AddChild(_hookMi);
        if (RallyGlb.Exists("tl_tow_hook"))
        {
            // astra's forged steel hook (assets-src/rally/tl_tow_hook.py: origin at the eye, hanging down), turned to bite forward (-Z)
            _hookMi.Mesh = null;
            _hookMi.AddChild(new MeshInstance3D
            {
                Mesh = RallyProps.Get("tl_tow_hook").Near, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers,
                Rotation = new Vector3(Mathf.Pi / 2, 0, 0), Position = new Vector3(0, 0, 0.38f), Scale = Vector3.One * 0.75f,
            });
        }
        TopLevel = true;
    }

    /// <summary>Starts the throw: the rope reaches the target over a fifth of a second from <paramref name="now"/>.</summary>
    public void Shoot(double now) => _shotAt = now;

    /// <summary>Lays the rope from <paramref name="a"/> (the tower) to <paramref name="b"/> (the hooked kart). <paramref name="taut"/> 0..1: less sag
    /// the harder it pulls; <paramref name="alpha"/> fades it in and out.</summary>
    public void Lay(Vector3 a, Vector3 b, float taut, double now, float alpha = 1f)
    {
        float reach = _shotAt < 0 ? 1f : Mathf.Clamp((float)(now - _shotAt) / 0.2f, 0f, 1f);
        var d = b - a;
        float len = d.Length();
        if (len < 0.05f) { Visible = false; return; }
        Visible = alpha > 0.02f;
        var end = a + d * reach;
        float sag = Mathf.Lerp(0.18f, 0.05f, taut) * Math.Min(len, 30f) * 0.1f + 0.05f;
        var side = d.Cross(Vector3.Up).Normalized();
        float shiver = 0.05f * taut;
        Vector3 P(float t)
        {
            var p = a.Lerp(end, t);
            float bell = 4f * t * (1f - t);
            p += Vector3.Down * sag * bell * reach;
            p += side * (shiver * bell * Mathf.Sin((float)now * 47f + t * 9f));
            return p;
        }
        var prev = P(0);
        for (int i = 0; i < Segs; i++)
        {
            var next = P((i + 1f) / Segs);
            var mid = (prev + next) / 2;
            var dir = next - prev;
            float l = dir.Length();
            var mi = _parts[i];
            if (l < 1e-4f) { mi.Visible = false; prev = next; continue; }
            mi.Visible = true;
            var y = dir / l;
            var x = Mathf.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : y.Cross(Vector3.Up).Normalized();
            var z = x.Cross(y).Normalized();
            mi.GlobalTransform = new Transform3D(new Basis(x * Thick, y * (l * 1.04f), z * Thick), mid);
            prev = next;
        }
        // the hook at the far end, pointing along the rope
        var fw = (end - P(0.92f)).Normalized();
        if (fw.LengthSquared() < 0.5f) fw = d / len;
        var right = Mathf.Abs(fw.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : fw.Cross(Vector3.Up).Normalized();
        var upv = right.Cross(fw).Normalized();
        _hookMi.GlobalTransform = new Transform3D(new Basis(right, upv, -fw).Scaled(Vector3.One * (1.4f * Mathf.Sqrt(Thick))), end);
        if (!Mathf.IsEqualApprox(alpha, _alpha))
        {
            _alpha = alpha;
            float tr = 1f - Mathf.Clamp(alpha, 0f, 1f);
            foreach (var p in _parts) p.Transparency = tr;
            _hookMi.Transparency = tr;
        }
    }
}
