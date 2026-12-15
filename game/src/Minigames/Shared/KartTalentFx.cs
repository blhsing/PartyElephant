using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The kart talents' 3D pieces and sounds shared by Jingle Pop and Jingle Rally (KartTalents: 0 Sugar Rush, 1 Group Hug, 2 Ice Rink, 3 Tow Hook,
/// 4 Soot Cloud, 5 Switcheroo): the group-hug hearts and the soot cloud over a kart (status bits 4 and 8), the ice rink patch, the sound of each
/// talent, and the talent read-out of a split-screen cell HUD. The tow tether is <see cref="KartTether"/>.
/// </summary>
public static class KartTalentFx
{
    private static readonly Dictionary<string, Material> Mats = new();

    private static Material Shared(string key, Func<Material> make)
    {
        if (!Mats.TryGetValue(key, out var m) || !GodotObject.IsInstanceValid(m)) Mats[key] = m = make();
        return m;
    }

    /// <summary>The sound of a talent when it is used (KartTalents order).</summary>
    public static void TalentSfx(int talent)
    {
        var (id, db, pitch) = talent switch
        {
            0 => ("speed_up", -6f, 1.25f), 1 => ("cheer_small", -8f, 1.1f), 2 => ("danger_freeze", -6f, 1f), 3 => ("glider_out", -6f, 0.8f),
            4 => ("crowd_ooh", -12f, 0.9f), 5 => ("steal_whoosh", -6f, 1.2f), _ => ("dash_whoosh", -6f, 1f),
        };
        Mg.Sfx(id, db, pitch, 0.12);
    }

    /// <summary>Group Hug (status bit 4): three little pink hearts in a ring, to circle over the driver (spin it about Y).</summary>
    public static MeshInstance3D Hearts()
    {
        if (RallyGlb.Exists("tl_heart"))
        {
            // three of astra's glossy heart ornaments (assets-src/rally/tl_heart.py) on a ring; the parent spins them
            var ring = new MeshInstance3D { Name = "Hearts", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            var heart = RallyProps.Get("tl_heart").Near;
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.Tau / 3;
                ring.AddChild(new MeshInstance3D
                {
                    Mesh = heart, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(Mathf.Sin(a) * 0.75f, 0.1f * i, Mathf.Cos(a) * 0.75f),
                    Rotation = new Vector3(0, a + Mathf.Pi, 0), Scale = Vector3.One * 0.85f,
                });
            }
            return ring;
        }
        var m = new MgMesh();
        var pink = new Color("FF4F7B");
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.Tau / 3;
            var c = new Vector3(Mathf.Sin(a) * 0.75f, 0.1f * i, Mathf.Cos(a) * 0.75f);
            var side = new Vector3(Mathf.Cos(a), 0, -Mathf.Sin(a)) * 0.075f;
            m.Sphere(0.09f, c + side + new Vector3(0, 0.05f, 0), pink, null, 10);
            m.Sphere(0.09f, c - side + new Vector3(0, 0.05f, 0), pink, null, 10);
            m.Cyl(0.15f, 0.0f, 0.2f, c - new Vector3(0, 0.07f, 0), pink, 10);
        }
        var mat = Shared("hearts", () => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.35f, EmissionEnabled = true, Emission = new Color("FF6F91"), EmissionEnergyMultiplier = 0.5f });
        return new MeshInstance3D { Name = "Hearts", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>Soot Cloud (status bit 8): a few loose grey puffs around the driver, a third opaque so the kart still shows through.</summary>
    public static MeshInstance3D Soot()
    {
        var m = new MgMesh();
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6 + (i % 2) * 0.3f;
            m.Sphere(0.32f + 0.08f * (i % 3), new Vector3(Mathf.Sin(a) * 0.9f, 0.25f * (i % 3) - 0.1f, Mathf.Cos(a) * 0.9f), new Color(0.24f, 0.22f, 0.22f), null, 10);
        }
        var mat = Shared("soot", () => new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1, 1, 1, 0.3f), DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        });
        return new MeshInstance3D { Name = "Soot", Mesh = m.Build(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private static T NearFade<T>(T m) where T : BaseMaterial3D
    {
        m.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
        m.DistanceFadeMinDistance = PopProjectileLayer.FadeNear; m.DistanceFadeMaxDistance = PopProjectileLayer.FadeFar;
        return m;
    }

    /// <summary>An ice rink patch under <paramref name="parent"/>: clear ice with the natural outline (PopIceShapes.Patch, unit radius scaled to
    /// <paramref name="radius"/>) and a feathered frost rim on top. Returns the two parts (ice, rim) on render layers <paramref name="layers"/>.</summary>
    public static (MeshInstance3D Ice, MeshInstance3D Rim) Rink(Node3D parent, uint layers, float radius)
    {
        var ice = new MeshInstance3D
        {
            Name = "RinkIce", Layers = layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = PopIceShapes.Patch(PopIceShapes.RinkSeed, new Color(0.72f, 0.88f, 1f, 0.82f), new Color(0.93f, 0.97f, 1f, 0.95f), 0.12f),
            MaterialOverride = Shared("rink", () =>
            {
                var m = NearFade((StandardMaterial3D)PbrLib.Mat("frozenPondIcePlate", world: true).Duplicate());
                m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha; m.AlbedoColor = Colors.White; m.VertexColorUseAsAlbedo = true; m.VertexColorIsSrgb = true; m.Roughness = 0.04f;
                m.CullMode = BaseMaterial3D.CullModeEnum.Disabled; return m;
            }),
            Scale = new Vector3(radius, 1f, radius),
        };
        // the feathered frost rim on top (untextured white: the ice photo under it is too dark to frost)
        var rim = new MeshInstance3D
        {
            Name = "RinkFrost", Layers = layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, 0.012f, 0),
            Mesh = PopIceShapes.Patch(PopIceShapes.RinkSeed, new Color(1f, 1f, 1f, 0f), new Color(0.93f, 0.97f, 1f, 0.9f), 0.12f),
            MaterialOverride = Shared("rinkfrost", () =>
            {
                var m = NearFade(new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = 0.6f, VertexColorUseAsAlbedo = true });
                m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha; m.CullMode = BaseMaterial3D.CullModeEnum.Disabled; m.VertexColorIsSrgb = true; return m;
            }),
            Scale = new Vector3(radius, 1f, radius),
        };
        parent.AddChild(ice); parent.AddChild(rim);
        return (ice, rim);
    }

    /// <summary>The top of the cell talent read-out in the cell HUD's own (scaled by <paramref name="k"/>) units: 14, or below the Playing
    /// screen's round card (the game title and round, top left of the screen, about 11 % of its height) for the cell in the screen's top-left corner.</summary>
    public static float CellTop(Control hud, float k, float min = 14)
    {
        var at = hud.GetGlobalRect().Position;
        if (at.X > 40 || at.Y > 40) return min;
        float card = hud.GetViewportRect().Size.Y * 0.12f;
        return Math.Max(min, (card - at.Y) / k + 6);
    }

    /// <summary>
    /// Split-screen cell HUD read-out of the player's talent (top left): its disc with the recharge ring, its name, and "Ready" or the seconds
    /// left under it. <paramref name="cooldown"/> = recharge seconds left (0 = ready), out of KartTalents.CooldownSeconds.
    /// </summary>
    public static void DrawCellTalent(CanvasItem ci, Vector2 topLeft, int talent, float cooldown, double time)
    {
        var font = Mg.Font;
        float ready = 1f - Mathf.Clamp(cooldown / Core.Minigames.KartTalents.CooldownSeconds, 0f, 1f);
        bool isReady = cooldown <= 0.05f;
        float pulse = isReady ? 1f + 0.06f * Mathf.Sin((float)time * 6f) : 1f;
        var c = topLeft + new Vector2(44, 44);
        ci.DrawCircle(c, 42, new Color(Mg.Ink, 0.55f), true, -1, true);
        Ui.TalentArt.Ring(ci, c, 37, ready, 6);
        Ui.TalentArt.Disc(ci, talent, c, 30 * pulse, 1f, !isReady);
        string name = Ui.TalentArt.Name(talent);
        float x = c.X + 52;
        ci.DrawStringOutline(font, new Vector2(x, c.Y - 4), name, HorizontalAlignment.Left, -1, 32, 6, new Color(Mg.Ink, 0.9f));
        ci.DrawString(font, new Vector2(x, c.Y - 4), name, HorizontalAlignment.Left, -1, 32, isReady ? Mg.Gold : Mg.Cream);
        string sub = isReady ? I18n.T("mgScenes.rally.talentReady") : I18n.T("common.seconds", ("n", Mathf.CeilToInt(cooldown)));
        ci.DrawStringOutline(font, new Vector2(x, c.Y + 28), sub, HorizontalAlignment.Left, -1, 26, 5, new Color(Mg.Ink, 0.9f));
        ci.DrawString(font, new Vector2(x, c.Y + 28), sub, HorizontalAlignment.Left, -1, 26, isReady ? Mg.Pine.Lightened(0.35f) : Mg.Frost);
    }
}
