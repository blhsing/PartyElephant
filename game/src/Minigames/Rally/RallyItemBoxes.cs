using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The item boxes of the track: wrapped presents (Blender models <c>rally_itembox_0..6</c> and the red / white <c>rally_itembox_risky</c> of the
/// shortcuts, assets-src/rally/rally_itembox_kit.py) standing on the road. Each box is seated at the road height of its spot and tilted to the road
/// surface (slope, bank and ramps, the normal taken from the track model around the spot), with a soft contact shadow under it; the only idle
/// motion is a slow turn about that normal, so the base never leaves the road. The sim says which boxes are down (<see cref="ApplyBoxDown"/>,
/// <c>RallyFrame.Ib</c>): a taken box bulges and shrinks away with a burst of sparkles, and pops back with a little overshoot and a sparkle.
/// Box order (as in <c>Ib</c>): the main loop's boxes, then each shortcut piece's boxes, in file order. The phone does the same (rallyboxes.js).
/// </summary>
public sealed partial class RallyTrackScene
{
    /// <summary>Wrapping styles of the item boxes: body, ribbon, bow, pattern (0 plain, 1 candy stripes, 2 polka dots, 3 snowflake band). The
    /// colours are those of the Blender models (same order); the primitive box below only stands in when the glb files are missing.</summary>
    private static readonly (string Body, string Ribbon, string Bow, int Pattern)[] BoxStyles =
    {
        ("D93A3A", "E8B23A", "F4C44C", 0),   // red with gold stars
        ("2E9B57", "D8262C", "E8352F", 0),   // green with holly, red ribbon
        ("2F6FD0", "E4EAF4", "FFFFFF", 3),   // blue with silver snowflakes
        ("8E4FC9", "FF9EC8", "FFB3D6", 2),   // purple with pink dots
        ("F4F0E6", "C9202B", "D8362F", 1),   // candy stripes
        ("F08A2A", "2B6CC4", "3A83E0", 2),   // orange with blue dots
        ("1FA8A0", "E8B23A", "F4C44C", 1),   // teal stripes
    };
    private const int RiskyStyle = 7;
    /// <summary>Seconds of the take (bulge, then gone) and of the pop back in; the slow turn about the road normal (rad/s).</summary>
    private const float BoxTake = 0.2f, BoxPop = 0.5f, BoxSpin = 0.5f;

    private sealed class ItemBoxSpot
    {
        public Vector3 Ground;          // on the road, under the centre of the box
        public Basis Frame;             // Y = road normal, Z = along the road
        public int Style;
        public bool Down;
        public double Changed = -1e9;
    }

    private ItemBoxSpot[] _boxSpots = [];
    private readonly List<(MultiMeshInstance3D Mm, List<int> Ids)> _boxGroups = new();
    private MultiMeshInstance3D? _boxShadows;
    private bool _boxStateSeen;

    private void BuildItemBoxes()
    {
        var spots = new List<ItemBoxSpot>();
        var risky = new List<bool>();
        foreach (var piece in Model.Pieces)
            foreach (var b in piece.Data.ItemBoxes)
            {
                float s = piece.SAtU(b.U);
                float d = b.Lateral * piece.PositionAt(s, 0).Half;
                var c = piece.PositionAt(s, d);
                // the road normal around the spot (slope, bank, ramps): cross of the lateral and the forward differences
                const float e = 0.6f;
                Vector3 At(float ds, float dd) { var p = piece.PositionAt(s + ds, d + dd); return new Vector3(p.X, p.Y, p.Z); }
                var fwd = At(e, 0) - At(-e, 0);
                var right = At(0, e) - At(0, -e);
                var n = right.Cross(fwd).Normalized();
                if (n.Y < 0) n = -n;
                if (!n.IsFinite() || n.Y < 0.5f) n = Vector3.Up;
                var z = (fwd - n * fwd.Dot(n)).Normalized();
                if (!z.IsFinite() || z.LengthSquared() < 0.5f) z = n.Cross(Vector3.Right).Normalized();
                var x = n.Cross(z);
                int i = spots.Count;
                spots.Add(new ItemBoxSpot
                {
                    Ground = new Vector3(c.X, c.Y, c.Z),
                    Frame = new Basis(x, n, z),
                    Style = b.Risky ? RiskyStyle : (i * 5 + (int)(b.U * 13f)) % BoxStyles.Length,
                });
                risky.Add(b.Risky);
            }
        if (spots.Count == 0) return;
        _boxSpots = spots.ToArray();
        BoxRisky = risky.ToArray();
        BoxPos = new Vector3[_boxSpots.Length];
        for (int i = 0; i < _boxSpots.Length; i++) BoxPos[i] = _boxSpots[i].Ground + _boxSpots[i].Frame.Y * 0.46f;     // the centre of the box

        var groups = new List<int>[RiskyStyle + 1];
        for (int i = 0; i < _boxSpots.Length; i++) (groups[_boxSpots[i].Style] ??= new()).Add(i);
        for (int g = 0; g < groups.Length; g++)
        {
            if (groups[g] is not { Count: > 0 } ids) continue;
            var mesh = BoxModel(g);
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = ids.Count };
            for (int k = 0; k < ids.Count; k++) mm.SetInstanceColor(k, Colors.White);
            var inst = new MultiMeshInstance3D
            {
                Name = "ItemBoxes" + g, Multimesh = mm,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                CustomAabb = new Aabb(new Vector3(-5000, -5000, -5000), new Vector3(10000, 10000, 10000)),
            };
            _boxGroups.Add((inst, ids));
            Root.AddChild(inst);
            Boxes ??= inst;
        }
        // contact shadows: a soft dark disc on the road under every box (the sun's shadow alone is too faint in the snow light)
        _boxShadows = Mg.Multi(Mg.GroundQuad(), _boxSpots.Length, Mg.Flat(new Color(Mg.Ink, 0.62f), soft: 0.75f), "ItemBoxShadows");
        Root.AddChild(_boxShadows);
        AnimateBoxes(0);
    }

    /// <summary>The Blender model of a wrapping style (origin on the ground), or the primitive stand-in when the glb is not there.</summary>
    private static Mesh BoxModel(int style)
    {
        string stem = style == RiskyStyle ? "rally_itembox_risky" : "rally_itembox_" + style;
        var p = RallyProps.Get(stem);
        if (p.FromGlb) return p.Near;
        var mesh = BoxMesh(BoxStyles[style == RiskyStyle ? 0 : style], style == RiskyStyle).Build();
        mesh.SurfaceSetMaterial(0, Mg.Mat("mg_toon", ("shade_value", 0.9f), ("emission", new Color(0.1f, 0.08f, 0.05f))));
        return mesh;
    }

    /// <summary>The old code-built present (stand-in only), resting on its origin.</summary>
    private static MgMesh BoxMesh((string Body, string Ribbon, string Bow, int Pattern) st, bool risky)
    {
        var body = new Color(risky ? "F2364B" : st.Body); var rib = new Color(risky ? "FFFFFF" : st.Ribbon); var bow = new Color(risky ? "FFFFFF" : st.Bow);
        var up = new Vector3(0, 0.45f, 0);
        var mesh = new MgMesh();
        mesh.Box(new Vector3(0.9f, 0.9f, 0.9f), up, body);
        mesh.Box(new Vector3(0.96f, 0.2f, 0.96f), up + new Vector3(0, 0.36f, 0), body.Darkened(0.12f));
        mesh.Box(new Vector3(0.96f, 0.96f, 0.18f), up, rib);
        mesh.Box(new Vector3(0.18f, 0.96f, 0.96f), up, rib);
        mesh.Sphere(0.17f, up + new Vector3(0.17f, 0.6f, 0), bow, new Vector3(1.1f, 0.75f, 0.55f), 8);
        mesh.Sphere(0.17f, up + new Vector3(-0.17f, 0.6f, 0), bow, new Vector3(1.1f, 0.75f, 0.55f), 8);
        mesh.Sphere(0.1f, up + new Vector3(0, 0.56f, 0), bow.Darkened(0.2f), null, 6);
        return mesh;
    }

    /// <summary>
    /// Box state from the sim (call every frame with the latest frame's <c>Ib</c>): box b is down when bit b % 30 of word b / 30 is set; null = every
    /// box is up. A change starts the take or the pop-in (with sparkles from <paramref name="fx"/> near the camera); the first call only sets the state.
    /// </summary>
    public void ApplyBoxDown(int[]? downWords, double time, MgParticles? fx = null)
    {
        if (_boxSpots.Length == 0) return;
        var cam = fx is null ? null : Root.GetViewport()?.GetCamera3D();
        for (int i = 0; i < _boxSpots.Length; i++)
        {
            int w = i / 30;
            bool down = downWords is not null && w < downWords.Length && ((downWords[w] >> (i % 30)) & 1) != 0;
            var sp = _boxSpots[i];
            if (down == sp.Down && _boxStateSeen) continue;
            sp.Down = down;
            if (!_boxStateSeen) { sp.Changed = -1e9; continue; }
            sp.Changed = time;
            if (fx is null || cam is null || (cam.GlobalPosition - sp.Ground).LengthSquared() > 110f * 110f) continue;
            var c = sp.Ground + sp.Frame.Y * 0.55f;
            var col = sp.Style == RiskyStyle ? Colors.White : new Color(BoxStyles[sp.Style].Ribbon);
            if (down)
            {
                fx.Sparks(c, Mg.Gold, 12, 4.5f, 0.22f, 0.55f);
                fx.Sparks(c, col, 8, 3.2f, 0.18f, 0.45f);
                fx.Puff(sp.Ground + sp.Frame.Y * 0.3f, 0.7f, 5, new Color("F2FBFF"));
            }
            else fx.Sparks(c + sp.Frame.Y * 0.2f, Mg.Gold, 9, 2.2f, 0.16f, 0.55f);
        }
        _boxStateSeen = true;
    }

    /// <summary>Scale of a box at a time since its last change: the take (a bulge, then nothing) or the pop back in (ease-out-back).</summary>
    private static float BoxScale(bool down, float since)
    {
        if (down)
        {
            const float bulge = 0.07f;
            return since < bulge ? 1f + 0.18f * Math.Max(0f, since) / bulge : Math.Max(0f, 1.18f * (1f - (since - bulge) / (BoxTake - bulge)));
        }
        if (since >= BoxPop) return 1f;
        float q = Math.Max(0f, since) / BoxPop, u = q - 1f;
        const float c1 = 1.9f, c3 = c1 + 1f;
        return Math.Max(0f, 1f + c3 * u * u * u + c1 * u * u);
    }

    /// <summary>Places the boxes for this frame (call every frame): seated on the road, turned slowly about the road normal, scaled by the take / pop-in.</summary>
    public void AnimateBoxes(double time)
    {
        if (_boxSpots.Length == 0) return;
        foreach (var (mm, ids) in _boxGroups)
            for (int k = 0; k < ids.Count; k++)
            {
                int i = ids[k];
                var sp = _boxSpots[i];
                float s = BoxScale(sp.Down, (float)(time - sp.Changed));
                if (s < 0.01f) { mm.Multimesh.SetInstanceTransform(k, Mg.Hidden); continue; }
                var basis = sp.Frame * new Basis(Vector3.Up, (float)time * BoxSpin + i * 1.3f) * Basis.FromScale(Vector3.One * s);
                mm.Multimesh.SetInstanceTransform(k, new Transform3D(basis, sp.Ground - sp.Frame.Y * 0.01f));     // a centimetre into the road: no gap on a curved surface
            }
        if (_boxShadows is null) return;
        for (int i = 0; i < _boxSpots.Length; i++)
        {
            var sp = _boxSpots[i];
            float s = BoxScale(sp.Down, (float)(time - sp.Changed));
            if (s < 0.01f) { _boxShadows.Multimesh.SetInstanceTransform(i, Mg.Hidden); continue; }
            _boxShadows.Multimesh.SetInstanceTransform(i, new Transform3D(sp.Frame * Basis.FromScale(new Vector3(1.75f * s, 1f, 1.75f * s)), sp.Ground + sp.Frame.Y * 0.035f));
        }
    }
}
