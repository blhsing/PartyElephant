using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Keeps kart spray, smoke and puffs from hiding the karts: the particle materials (rally_spray, mg_particles) that include
/// <c>kart_see_through.gdshaderinc</c> are registered here, and the view hands over the karts every frame. A sprite in the line of
/// sight from any camera to one of those karts thins out to about a fifth, and soft puffs are capped at <see cref="PuffAlpha"/>.
/// </summary>
public static class KartSeeThrough
{
    public const int Max = 16;
    /// <summary>Most opaque a soft puff or drop may be in the kart games: spray and smoke stay semi-transparent.</summary>
    public const float PuffAlpha = 0.6f;
    private static readonly List<ShaderMaterial> Mats = new();
    private static readonly Vector4[] Karts = new Vector4[Max];
    private static readonly List<(float D, Vector3 P)> Pick = new();

    public static void Register(MgParticles p)
    {
        if (p.MaterialOverride is ShaderMaterial m)
        {
            m.SetShaderParameter("puff_alpha", PuffAlpha);
            m.SetShaderParameter("near_fade", 1f);       // puffs thin out near every lens (the chase camera rides in the spray)
            var nf = m.GetShaderParameter("near_full");
            if (nf.VariantType != Variant.Type.Float || (float)nf < 7f) m.SetShaderParameter("near_full", 7f);
            Register(m);
        }
    }

    public static void Register(ShaderMaterial m)
    {
        if (!Mats.Contains(m)) Mats.Add(m);
    }

    /// <summary>The karts to keep visible (centre of the body), the nearest <see cref="Max"/> to <paramref name="cam"/> are used.</summary>
    public static void Update(IEnumerable<Vector3> karts, Vector3 cam, float radius = 1.5f)
    {
        Pick.Clear();
        foreach (var k in karts) Pick.Add(((k - cam).LengthSquared(), k));
        Pick.Sort((a, b) => a.D.CompareTo(b.D));
        int n = Math.Min(Max, Pick.Count);
        for (int i = 0; i < Max; i++) Karts[i] = i < n ? new Vector4(Pick[i].P.X, Pick[i].P.Y, Pick[i].P.Z, radius) : Vector4.Zero;
        for (int i = Mats.Count - 1; i >= 0; i--)
        {
            var m = Mats[i];
            if (!GodotObject.IsInstanceValid(m)) { Mats.RemoveAt(i); continue; }
            m.SetShaderParameter("see_karts", Karts);
            m.SetShaderParameter("see_n", n);
        }
    }

    /// <summary>A view going away: its materials leave the list.</summary>
    public static void Clear() => Mats.Clear();
}
