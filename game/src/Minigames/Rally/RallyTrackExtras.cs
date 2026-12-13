using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Additive part of <see cref="RallyTrackScene"/>: the tunnel colour styles (the section's <c>lights</c> hint: warm workshop hall, cool hall,
/// dark oven chute; the tunnels themselves are built in <c>RallyTunnels.cs</c>), and the fork signs in front of every shortcut. The shortcut roads themselves are built by <c>BuildPiece</c> like the main road.
/// </summary>
public sealed partial class RallyTrackScene
{
    private static readonly Color MudC = new("7A5A3C"), SlushC = new("B7C4CF"), OilA = new("2B2438"), OilB = new("3A3050"), JellyA = new("FF6E8A"), JellyB = new("FF93A8"),
        PlateC = new("FFC93C"), HazardC = new("E8505B"), MetalC = new("9AA3B5");

    private void BuildExtras()
    {
        BuildAllTunnels();
        foreach (var route in Model.Routes) BuildForkSign(route);
    }

    private readonly record struct TunnelStyle(Color Wall, Color WallB, Color Roof, Color Rib, Color Strip, bool Lamps, Color Lamp);

    private static TunnelStyle StyleOf(string lights, string sectionId) => lights switch
    {
        "warm" when sectionId == "works" => new TunnelStyle(new Color("F4E3C6"), new Color("E7CFA4"), new Color("D9B98A"), new Color("A9683A"), new Color("FFD58A"), true, new Color("FFC878")),
        "warm" => new TunnelStyle(new Color("5A3B30"), new Color("4B3027"), new Color("3A241E"), new Color("2A1A16"), new Color("FF9A3C"), true, new Color("FF8A2B")),
        "cool" => new TunnelStyle(new Color("9A4A3A"), new Color("8A4032"), new Color("6E3A33"), new Color("B8B2A8"), new Color("9EDCFF"), true, new Color("B8E6FF")),
        "dark" => new TunnelStyle(new Color("30283F"), new Color("282236"), new Color("201B2E"), new Color("3E3454"), new Color("6C5AD8"), false, new Color("8E7AFF")),
        _ => new TunnelStyle(new Color("5E5873"), new Color("524C66"), new Color("423C58"), new Color("7A7199"), new Color("FFE9B5"), true, new Color("FFE9B5")),
    };

    /// <summary>The mouth of an adit on a dirt shortcut: the art set's timber portal when its glb is there, otherwise two log posts, a cap log with
    /// a snow load, diagonal braces and a hanging lantern.</summary>
    private void TimberPortal(RallyTrackModel m, float s, float half, float c, bool flip)
    {
        var up = Vector3.Up;
        var pl = m.PositionAt(s, 0);
        var fwd = new Vector3(pl.Tx, 0, pl.Tz) * (flip ? -1 : 1);
        var right = new Vector3(-pl.Tz, 0, pl.Tx);
        var centre = new Vector3(pl.X, pl.Y, pl.Z) + fwd * 0.3f;
        var art = RallyProps.Get("wk_portal_timber");
        if (art.FromGlb)
        {
            float sx = (half * 2 + 3f) / Math.Max(1f, art.Size.X), sy = (c + 1.6f) / Math.Max(1f, art.Size.Y);
            Put("wk_portal_timber", centre, Mathf.Atan2(-fwd.X, -fwd.Z) + Mathf.Pi, sy, null, sx / sy);
            AddSite(centre + fwd * 1.5f + up * (c - 1f), new Color("FFB35C"), 12f, 1.4f);
            return;
        }
        var mesh = M(Layer.Decor, centre);
        mesh.Surf = RallySurfaces.Planks;
        float yawDeg = Mathf.RadToDeg(Mathf.Atan2(-right.Z, right.X));
        var log = new Color("6A4B34");
        foreach (int sd in new[] { -1, 1 })
        {
            var p = centre + right * sd * (half + 0.5f);
            mesh.Cyl(0.36f, 0.42f, c + 0.6f, p + up * ((c + 0.6f) / 2), log, 10);
            var brace0 = p + up * (c - 1.4f); var brace1 = centre + right * sd * (half - 1.1f) + up * (c + 0.1f);
            Brace(mesh, brace0, brace1);
        }
        mesh.Cyl(0.4f, 0.4f, half * 2 + 2.4f, centre + up * (c + 0.45f), log.Darkened(0.1f), 10, new Vector3(0, yawDeg, 90));
        mesh.Surf = RallySurfaces.Snow;
        mesh.Sphere(1f, centre + up * (c + 0.85f), new Color("F1F6FF"), new Vector3(half + 1.1f, 0.28f, 0.55f), 12);
        mesh.Surf = 0;
        var lp = centre + up * (c - 0.5f) + fwd * 0.5f;
        M(Layer.Twinkle, lp).Sphere(0.24f, lp, new Color("FFB35C"), new Vector3(1, 1.3f, 1), 8);
        AddSite(lp + fwd * 0.6f, new Color("FFB35C"), 12f, 1.4f);
    }

    // ------------------------------------------------------------------ fork signs

    private readonly List<(Label3D Label, string Zh, string En)> _signLabels = new();

    private void BuildForkSign(RallyTrackModel route)
    {
        var r = route.Route;
        if (r is null) return;
        var main = Model;
        float sFork = main.SAtU(r.FromU);
        var up = Vector3.Up;
        // a board on two posts a little before the fork, on the side the shortcut leaves on
        float sSign = sFork - 26f;
        var routeStart = route.PositionAt(0, 0);
        var mainAtFork = main.PositionAt(sFork, 0);
        float lateral = (routeStart.X - mainAtFork.X) * (-mainAtFork.Tz) + (routeStart.Z - mainAtFork.Z) * mainAtFork.Tx;
        var routeEnd = route.PositionAt(Math.Min(route.Length, 60f), 0);
        float latEnd = (routeEnd.X - mainAtFork.X) * (-mainAtFork.Tz) + (routeEnd.Z - mainAtFork.Z) * mainAtFork.Tx;
        int sgn = latEnd >= 0 ? 1 : -1;
        var pl = main.PositionAt(sSign, 0);
        var basePos = P(main, sSign, sgn * (pl.Half + 2.6f));
        var tan = new Vector3(pl.Tx, 0, pl.Tz);
        var col = r.Kind switch { "jump" => new Color("38B6FF"), "factory" => new Color("FF8A1F"), "tunnel" => new Color("8A5CF6"), _ => new Color("27B36A") };
        string signArt = r.Kind switch { "jump" => "wk_sign_fork_floe_hop", "factory" => "wk_sign_fork_molasses_mill", "tunnel" => "wk_sign_fork_oven_express", _ => "wk_sign_fork_chute" };
        // an unpaved shortcut is announced by a hand-painted board on a rough post, not a workshop sign
        bool trail = Array.Exists(route.Data.Sections, x => x.Trail != "");
        if (trail && RallyProps.HasArt("wk_trail_sign")) signArt = "wk_trail_sign";
        var art = RallyProps.Get(signArt);
        float yaw = Mathf.Atan2(-tan.X, -tan.Z) + Mathf.Pi;          // the board faces the oncoming karts
        if (art.FromGlb) { Put(signArt, basePos, Mathf.Atan2(-tan.X, -tan.Z), 1f); }
        else
        {
            var mesh = M(Layer.Decor, basePos);
            var side = new Vector3(-tan.Z, 0, tan.X);
            foreach (float o in new[] { -1.7f, 1.7f }) mesh.Cyl(0.12f, 0.14f, 5f, basePos + side * o + up * 2.5f, Mg.WoodDark, 6);
            var bc = basePos + up * 3.9f;
            float yd = Mathf.RadToDeg(Mathf.Atan2(-side.Z, side.X));
            mesh.Box(new Vector3(4.2f, 2.2f, 0.28f), bc, col, new Vector3(0, yd, 0));
            mesh.Box(new Vector3(4.5f, 0.3f, 0.4f), bc + up * 1.2f, Mg.Snow, new Vector3(0, yd, 0));
            // arrow: a triangle pointing toward the side the shortcut leaves on
            var face = -tan * 0.18f;
            var ac = bc + face * 0.2f;
            var dir = side * sgn;
            M(Layer.Glow, basePos).Quad(ac + dir * 1.3f + face, ac - dir * 0.2f + up * 0.7f + face, ac - dir * 0.2f - up * 0.7f + face, ac + dir * 1.3f + face, new Color("FFF6E5"), true, null);
            mesh.Box(new Vector3(1.4f, 0.4f, 0.2f), ac - dir * 0.9f + face, new Color("FFF6E5"), new Vector3(0, yd, 0));
        }
        var lbl = new Label3D
        {
            Text = r.NameEn, Font = Mg.Font, FontSize = 64, PixelSize = 0.009f, Modulate = Colors.White, OutlineSize = 10, OutlineModulate = Mg.Ink,
            Position = basePos + up * (signArt == "wk_trail_sign" ? art.Height + 0.45f : 4.6f) - tan * 0.35f, Rotation = new Vector3(0, yaw, 0), NoDepthTest = false, Shaded = false, DoubleSided = true,
        };
        Root.AddChild(lbl);
        _signLabels.Add((lbl, r.NameZh, r.NameEn));
        AddSite(basePos + up * 5.6f, col.Lightened(0.3f), 12f, 1.0f);
    }

    /// <summary>Signs follow the language setting (call when the language changes or once per scene).</summary>
    public void UpdateLanguage()
    {
        foreach (var (l, zh, en) in _signLabels) l.Text = I18n.Pick(en, zh);
    }
}
