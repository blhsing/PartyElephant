using System;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Jingle Pop's Tow Hook tether (Pop's own copy of the shared <see cref="KartTether"/>, with astra's art): a laid hemp rope (CC0-derived
/// <c>pop/fx/pop_rope_*</c> maps, U once round the rope, V every 0.24 m) from the tower's nose to the hooked kart, with the forged iron
/// <c>pop_tow_hook</c> biting the far end. The rope sags a little and shivers while it pulls and grows out from the tower when thrown
/// (<see cref="Shoot"/>). A chain of short textured cylinders sharing one mesh; falls back to the shared tether's look when the art is missing.
/// </summary>
public sealed partial class PopTether : Node3D
{
    private const int Segs = 14;
    private const float RopeR = 0.06f, TexRepeat = 0.24f;
    private static Mesh? _seg;
    private static StandardMaterial3D? _rope;
    private readonly MeshInstance3D[] _parts = new MeshInstance3D[Segs];
    private readonly Node3D _hook;
    private double _shotAt = -1;
    private float _alpha = -1;

    /// <summary>True when the rope maps and the hook model are installed (else the caller uses the shared KartTether).</summary>
    public static bool Available => ResourceLoader.Exists(PopFxArt.Dir + "pop_rope_d.png") && GlbProp.Exists("pop_tow_hook");

    public PopTether(uint layers)
    {
        Name = "PopTether";
        _seg ??= new CylinderMesh { TopRadius = RopeR, BottomRadius = RopeR, Height = 1f, RadialSegments = 8, Rings = 1 };
        if (_rope is null || !GodotObject.IsInstanceValid(_rope))
        {
            _rope = new StandardMaterial3D
            {
                AlbedoTexture = PopFxArt.Tex("pop_rope_d"), NormalEnabled = true, NormalTexture = PopFxArt.Tex("pop_rope_n"),
                RoughnessTexture = PopFxArt.Tex("pop_rope_orm"), RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Green, Roughness = 1f,
                AOEnabled = true, AOTexture = PopFxArt.Tex("pop_rope_orm"), AOTextureChannel = BaseMaterial3D.TextureChannel.Red,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            };
        }
        for (int i = 0; i < Segs; i++)
        {
            _parts[i] = new MeshInstance3D { Mesh = _seg, MaterialOverride = _rope, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers };
            AddChild(_parts[i]);
        }
        _hook = new Node3D { Name = "Hook" };
        AddChild(_hook);
        if (GlbProp.Load("pop_tow_hook") is { } g)
        {
            // the hook model stands upright (eye up, rope attachment 0.158 m above its centre): hang it from the eye, curl biting forward (-Z)
            _hook.AddChild(new MeshInstance3D
            {
                Mesh = g.Mesh, Layers = layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Rotation = new Vector3(Mathf.Pi / 2, 0, 0), Position = new Vector3(0, 0, -0.158f * 1.6f), Scale = Vector3.One * 1.6f,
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
            mi.GlobalTransform = new Transform3D(new Basis(x, y * (l * 1.04f), z), mid);
            prev = next;
        }
        // the lay of the rope keeps its 0.24 m repeat however long the tether is
        _rope!.Uv1Scale = new Vector3(1f, Math.Max(1f, len / Segs / TexRepeat), 1f);
        var fw = (end - P(0.92f)).Normalized();
        if (fw.LengthSquared() < 0.5f) fw = d / len;
        var right = Mathf.Abs(fw.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : fw.Cross(Vector3.Up).Normalized();
        var upv = right.Cross(fw).Normalized();
        _hook.GlobalTransform = new Transform3D(new Basis(right, upv, -fw), end);
        if (!Mathf.IsEqualApprox(alpha, _alpha))
        {
            _alpha = alpha;
            float tr = 1f - Mathf.Clamp(alpha, 0f, 1f);
            foreach (var p in _parts) p.Transparency = tr;
            foreach (var c in _hook.GetChildren()) if (c is GeometryInstance3D gi) gi.Transparency = tr;
        }
    }
}
