using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Additive part of <see cref="RallyTrackScene"/>: the shortcut routes (road ribbons from their own baked pieces), tunnel roofs and walls
/// (sections with a ceiling) and PLACEHOLDER boxes for the track elements (docs/RALLY_PROPS.md lists the real props). The placeholders are
/// static: the phone/TV animate nothing yet, the sim is authoritative (ElementClock gives the time for later animation).
/// </summary>
public sealed partial class RallyTrackScene
{
    private static readonly Color MudC = new("7A5A3C"), SlushC = new("B7C4CF"), OilA = new("2B2438"), OilB = new("3A3050"), JellyA = new("FF6E8A"), JellyB = new("FF93A8"),
        RouteA = new("6E6590"), RouteB = new("7A7199"), TunnelWall = new("4A4260"), TunnelRoof = new("3A334E"), PlateC = new("FFC93C"), HazardC = new("E8505B"), MetalC = new("9AA3B5");

    private void BuildExtras()
    {
        foreach (var piece in Model.Pieces)
        {
            if (piece.Parent is not null) BuildRouteRibbon(piece);
            BuildTunnels(piece);
            BuildElementBoxes(piece);
        }
    }

    private static Vector3 Pt(RallyTrackModel m, float s, float d)
    {
        var p = m.PositionAt(s, d);
        return new Vector3(p.X, p.Y, p.Z);
    }

    private static RallySurface SurfaceOfU(RallyTrack d, float u, float lat)
    {
        for (int i = d.SurfaceZones.Length - 1; i >= 0; i--)
        {
            var z = d.SurfaceZones[i];
            if (u >= z.U0 && u <= z.U1 && lat >= z.LatMin && lat <= z.LatMax) return z.Surface;
        }
        foreach (var sec in d.Sections) if (u >= sec.U0 && u < sec.U1) return sec.Surface;
        return RallySurface.Road;
    }

    private static Color ColourOf(RallySurface s, int k, float s0, Color road) => s switch
    {
        RallySurface.Mud => MudC,
        RallySurface.Slush => SlushC,
        RallySurface.Oil => k % 2 == 0 ? OilA : OilB,
        RallySurface.Jelly => k % 2 == 0 ? JellyA : JellyB,
        _ => s == RallySurface.Road ? road : Surf(s, k, s0),
    };

    /// <summary>A shortcut: a narrower ribbon between its mouths, with cream edges (a verge, no walls), gaps left open.</summary>
    private void BuildRouteRibbon(RallyTrackModel r)
    {
        var up = Vector3.Up;
        for (int i = 0; i + 1 < r.Count; i++)
        {
            float s0 = r.S[i], s1 = r.S[i + 1];
            if (s1 - s0 < 1e-3f) continue;
            float sm = (s0 + s1) * 0.5f, um = (r.U[i] + r.U[i + 1]) * 0.5f;
            if (!r.HasGroundAtU(um)) continue;
            float h0 = r.PositionAt(s0, 0).Half, h1 = r.PositionAt(s1, 0).Half;
            float[] b = [-1f, -0.9f, 0f, 0.9f, 1f];
            for (int j = 0; j < b.Length - 1; j++)
            {
                float lm = (b[j] + b[j + 1]) * 0.5f;
                var surf = SurfaceOfU(r.Data, um, lm);
                var col = ColourOf(surf, i + j, sm, (i % 2 == 0) ? RouteA : RouteB);
                if (surf == RallySurface.Road && j is 0 or 3) col = EdgeCream;
                _road.Quad(Pt(r, s0, b[j] * h0), Pt(r, s0, b[j + 1] * h0), Pt(r, s1, b[j + 1] * h1), Pt(r, s1, b[j] * h1), col, false, up);
            }
        }
    }

    /// <summary>Roof slab and side walls over every stretch of a piece whose section has a ceiling.</summary>
    private void BuildTunnels(RallyTrackModel m)
    {
        for (int i = 0; i + 1 < m.Count; i++)
        {
            float um = (m.U[i] + m.U[i + 1]) * 0.5f;
            RallySection? sec = null;
            foreach (var s in m.Data.Sections) if (um >= s.U0 && um < s.U1) { sec = s; break; }
            if (sec is null || sec.Ceiling <= 0 || !m.HasGroundAtU(um)) continue;
            float s0 = m.S[i], s1 = m.S[i + 1];
            if (s1 - s0 < 1e-3f) continue;
            float h0 = m.PositionAt(s0, 0).Half, h1 = m.PositionAt(s1, 0).Half, c = sec.Ceiling;
            var cu = new Vector3(0, c, 0);
            _walls.Quad(Pt(m, s0, -h0) + cu, Pt(m, s0, h0) + cu, Pt(m, s1, h1) + cu, Pt(m, s1, -h1) + cu, TunnelRoof, true, Vector3.Down);
            _walls.Quad(Pt(m, s0, -h0), Pt(m, s0, -h0) + cu, Pt(m, s1, -h1) + cu, Pt(m, s1, -h1), TunnelWall, true, null);
            _walls.Quad(Pt(m, s0, h0) + cu, Pt(m, s0, h0), Pt(m, s1, h1), Pt(m, s1, h1) + cu, TunnelWall, true, null);
        }
    }

    private void BuildElementBoxes(RallyTrackModel m)
    {
        foreach (var e in m.Elements)
        {
            var rotY = new Vector3(0, -Mathf.RadToDeg(e.Heading), 0);
            var c = new Vector3(e.CenterX, e.CenterY, e.CenterZ);
            float w = Math.Max(2f, e.LatMax - e.LatMin), len = Math.Max(2f, e.S1 - e.S0);
            var lateral = new Vector3(-e.Tz, 0, e.Tx) * (e.LatMin + e.LatMax) * 0.5f;
            switch (e.Kind)
            {
                case RallyElementKind.LaunchPad:
                case RallyElementKind.Conveyor:
                case RallyElementKind.MovingPlatform:
                case RallyElementKind.Drawbridge:
                case RallyElementKind.Trapdoor:
                    _decor.Box(new Vector3(w, 0.18f, len), c + lateral + Vector3.Up * 0.12f, e.Kind == RallyElementKind.LaunchPad ? BoostB : e.Kind == RallyElementKind.Conveyor ? MetalC : PlateC, rotY);
                    break;
                case RallyElementKind.BoostRing:
                    _decor.Cyl(e.Radius + 0.4f, e.Radius + 0.4f, 0.5f, c + Vector3.Up * Math.Max(e.Height, 3f), PlateC, 18, new Vector3(90, rotY.Y, 0), false);
                    break;
                case RallyElementKind.RotatingDisc:
                    _decor.Cyl(e.Radius, e.Radius, 0.3f, c + Vector3.Up * 0.12f, MetalC, 28);
                    break;
                case RallyElementKind.SpinBlade:
                case RallyElementKind.SwingArm:
                    _decor.Cyl(0.5f, 0.6f, 3.2f, c + Vector3.Up * 1.6f, MetalC, 12);
                    _decor.Box(new Vector3(0.7f, 0.7f, Math.Max(3f, e.Reach * 2f)), c + Vector3.Up * 3.2f, HazardC, rotY);
                    break;
                case RallyElementKind.SnowballCannon:
                    {
                        var (mx, mz, _, _) = e.Muzzle();
                        _decor.Cyl(1.0f, 1.3f, 1.8f, new Vector3(mx, e.CenterY + 0.9f, mz), HazardC, 14);
                        break;
                    }
                case RallyElementKind.Icicle:
                    _decor.Cyl(0.05f, 0.7f, 3.2f, c + Vector3.Up * 6f, IceA, 10, new Vector3(180, 0, 0));
                    break;
                case RallyElementKind.GiftBox:
                    _decor.Box(new Vector3(2.2f, 2.2f, 2.2f), c + Vector3.Up * 1.1f, HazardC, rotY);
                    break;
            }
        }
    }
}
