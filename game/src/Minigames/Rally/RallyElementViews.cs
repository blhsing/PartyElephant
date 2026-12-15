using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The moving elements of the track (conveyors, discs, platforms, drawbridges, trapdoors, blades, arms, cannons, icicles, gift boxes,
/// launch pads, boost rings) as scene nodes, animated by <see cref="UpdateElements"/> from the element clock of the sim
/// (<c>tick / 60</c>, the same number <see cref="RallyElementRt"/> evaluates), so what the TV shows is what the kart collides with.
/// Every piece is built in a local frame (+Z = the direction of travel, -X = the right-hand side) from primitives; a glb of the registry
/// (<c>elem_*</c>, see <c>RallyProps</c>) replaces the primitive of the same name without code changes.
/// </summary>
public sealed partial class RallyTrackScene
{
    private readonly List<Action<float>> _elementUpdaters = new();

    private sealed class GiftSlot { public Vector3 C; public float Respawn; public float GoneAt = -1e9f; }
    private readonly List<GiftSlot> _gifts = new();
    private float _elemT;

    /// <summary>A kart at <paramref name="kartPos"/> opened a gift (the sim's "gift" event): the nearest gift box vanishes until the sim
    /// respawns it. Returns the box centre, or null when none is near.</summary>
    public Vector3? TakeGift(Vector3 kartPos)
    {
        GiftSlot? best = null; float bd = 8f * 8f;
        foreach (var g in _gifts)
        {
            float d = new Vector2(g.C.X - kartPos.X, g.C.Z - kartPos.Z).LengthSquared();
            if (d < bd && _elemT - g.GoneAt >= g.Respawn) { bd = d; best = g; }
        }
        if (best is null) return null;
        best.GoneAt = _elemT;
        return best.C;
    }

    /// <summary>Scale of a taken box: gone in a blink, back with a little pop once it respawns.</summary>
    private static float GiftScale(float since, float respawn)
    {
        if (since < 0f) return 1f;
        if (since < respawn) return 1f - Mg.Smooth(Math.Clamp(since / 0.1f, 0f, 1f));
        float g = Math.Clamp((since - respawn) / 0.45f, 0f, 1f);
        return g >= 1f ? 1f : Mg.Smooth(g) * (1f + 0.25f * MathF.Sin(MathF.PI * g));
    }
    public int ElementCount { get; private set; }

    private static readonly Color StripeY = new("FFC93C"), StripeK = new("2A2140"), Candy = new("F2364B");

    /// <summary>Advances every element visual to the sim's element clock (seconds).</summary>
    public void UpdateElements(float t)
    {
        _elemT = t;
        foreach (var u in _elementUpdaters) u(t);
    }

    private static Basis Fwd(float tx, float tz) => new(Vector3.Up, MathF.Atan2(tx, tz));

    private MeshInstance3D Holder(string name, Mesh mesh, Material? mat = null, bool shadow = true)
    {
        var n = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = mat ?? RallyProps.WorldMat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        Root.AddChild(n);
        return n;
    }

    /// <summary>A moving part: the registry glb when it exists, otherwise the primitive mesh the caller builds.</summary>
    private MeshInstance3D Part(string prop, Func<MgMesh> fallback, string name)
    {
        var p = RallyProps.Get(prop);
        if (p.FromGlb)
        {
            var n = new MeshInstance3D { Name = name, Mesh = p.Near };
            Root.AddChild(n);
            return n;
        }
        return Holder(name, fallback().Build());
    }

    private void BuildElementViews()
    {
        foreach (var piece in Model.Pieces)
            foreach (var e in piece.Elements)
            {
                try { BuildElement(piece, e); ElementCount++; }
                catch (Exception ex) { Log.Warn("rally", $"element {e.Data.Id} ({e.Kind}) could not be drawn: {ex.Message}"); }
            }
    }

    private void BuildElement(RallyTrackModel m, RallyElementRt e)
    {
        var up = Vector3.Up;
        float half = e.Half;
        float w = Math.Max(2f, (e.LatMax - e.LatMin) * half);
        float len = Math.Max(1.5f, e.S1 - e.S0);
        var centre = new Vector3(e.CenterX, e.CenterY, e.CenterZ);
        var fwdB = Fwd(e.Tx, e.Tz);
        string nm = $"{e.Kind}_{e.Data.Id}";
        switch (e.Kind)
        {
            case RallyElementKind.LaunchPad: BuildPad(m, e, w); break;
            case RallyElementKind.BoostRing: BuildRing(e, centre, fwdB); break;
            case RallyElementKind.Conveyor: BuildConveyor(m, e, w, nm); break;
            case RallyElementKind.RotatingDisc:
            {
                var node = Part("elem_disc", () => DiscMesh(e.Radius), nm);
                node.Position = centre + up * 0.1f;
                if (RallyProps.Get("elem_disc").FromGlb) node.Scale = new Vector3(e.Radius / 8f, 1f, e.Radius / 8f);
                float om = e.Omega;
                _elementUpdaters.Add(t => node.Rotation = new Vector3(0, -om * t, 0));
                // a ring of lamps and bunting posts round the rim, static
                var rim = M(Layer.Decor, centre);
                var bulbs = M(Layer.Twinkle, centre);
                for (int k = 0; k < 24; k++)
                {
                    float a = k * Mathf.Tau / 24f;
                    var p = centre + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * (e.Radius + 0.5f);
                    rim.Box(new Vector3(0.5f, 0.35f, 0.9f), p + up * 0.05f, k % 2 == 0 ? StripeY : StripeK, new Vector3(0, -Mathf.RadToDeg(a), 0));
                    bulbs.Sphere(0.16f, p + up * 0.5f, Fairy[k % Fairy.Length], null, 6);
                }
                break;
            }
            case RallyElementKind.MovingPlatform: BuildPlatform(m, e, w, len, nm); break;
            case RallyElementKind.Drawbridge: BuildDrawbridge(m, e, w, len, nm); break;
            case RallyElementKind.Trapdoor: BuildTrapdoor(m, e, w, len, nm); break;
            case RallyElementKind.SpinBlade:
            case RallyElementKind.SwingArm: BuildArms(e, centre, nm); break;
            case RallyElementKind.SnowballCannon: BuildCannon(e, nm); break;
            case RallyElementKind.Icicle: BuildIcicle(e, centre, nm); break;
            case RallyElementKind.GiftBox: BuildGift(e, centre, nm); break;
            default: if (e.Critter is not null) BuildCritter(m, e, nm); break;     // RallyCritterViews.cs
        }
    }

    // ------------------------------------------------------------------ launch pad and boost ring

    private void BuildPad(RallyTrackModel m, RallyElementRt e, float w)
    {
        var up = Vector3.Up;
        float len = Math.Max(2f, e.S1 - e.S0);
        var art = RallyProps.Get("elem_launch_pad");
        if (art.FromGlb) { Put("elem_launch_pad", new Vector3(e.CenterX, e.CenterY, e.CenterZ), MathF.Atan2(e.Tx, e.Tz), 1f, null, w / Math.Max(1f, art.Size.X)); return; }
        var mesh = M(Layer.Decor, new Vector3(e.CenterX, e.CenterY, e.CenterZ));
        var glow = M(Layer.Glow, new Vector3(e.CenterX, e.CenterY, e.CenterZ));
        int n = Math.Max(2, (int)MathF.Round(len / 1.4f));
        for (int k = 0; k < n; k++)
        {
            float s0 = e.S0 + len * k / n, s1 = e.S0 + len * (k + 1) / n;
            var col = k % 2 == 0 ? StripeY : StripeK;
            float hh = 0.16f + 0.14f * (k + 1f) / n;
            mesh.Quad(P(m, s0, e.LatMin * e.Half) + up * hh, P(m, s0, e.LatMax * e.Half) + up * hh, P(m, s1, e.LatMax * e.Half) + up * hh, P(m, s1, e.LatMin * e.Half) + up * hh, col, false, up);
        }
        // glowing chevrons down the middle, candy posts and bulbs along both sides
        var mid = (e.LatMin + e.LatMax) * 0.5f * e.Half;
        int chev = Math.Max(1, (int)(len / 3f));
        for (int k = 0; k < chev; k++)
        {
            float sc = e.S0 + len * (k + 0.5f) / chev;
            glow.Tri(P(m, sc + 1.0f, mid) + up * 0.38f, P(m, sc - 0.8f, mid - w * 0.28f) + up * 0.34f, P(m, sc - 0.8f, mid + w * 0.28f) + up * 0.34f, new Color("FFF2B0"), true, up);
        }
        foreach (float latEdge in new[] { e.LatMin * e.Half, e.LatMax * e.Half })
            for (int k = 0; k <= Math.Max(1, (int)(len / 2.4f)); k++)
            {
                float s = e.S0 + len * k / Math.Max(1, (int)(len / 2.4f));
                var p = P(m, s, latEdge) + up * 0.4f;
                mesh.Cyl(0.1f, 0.1f, 0.8f, p + up * 0.4f, k % 2 == 0 ? Candy : Mg.Snow, 6);
                M(Layer.Twinkle, p).Sphere(0.14f, p + up * 0.95f, Fairy[(k + (latEdge > 0 ? 3 : 0)) % Fairy.Length], null, 6);
            }
    }

    private void BuildRing(RallyElementRt e, Vector3 centre, Basis fwd)
    {
        var up = Vector3.Up;
        var pos = centre + up * Math.Max(e.Height, 3f);
        var art = RallyProps.Get("prop_boost_ring");
        float sc = e.Radius / Math.Max(0.5f, art.Size.X * 0.5f);
        if (art.FromGlb)
        {
            var node = new MeshInstance3D { Name = $"ring_{e.Data.Id}", Mesh = art.Near, Position = pos, Basis = fwd.Scaled(Vector3.One * sc), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            Root.AddChild(node);
            _elementUpdaters.Add(t => node.Basis = new Basis(fwd.Y, MathF.Atan2(e.Tx, e.Tz)).Rotated(new Vector3(e.Tx, 0, e.Tz).Normalized(), t * 0.8f).Scaled(Vector3.One * sc * (1f + 0.02f * MathF.Sin(t * 4f))));
        }
        else
        {
            var mesh = new MgMesh().Torus(e.Radius - 0.35f, e.Radius + 0.35f, Vector3.Zero, Mg.Gold, new Vector3(90, 0, 0), 28, 10);
            var node = Holder($"ring_{e.Data.Id}", mesh.Build());
            node.Position = pos; node.Basis = fwd;
            var halo = Mg.Mat("rally_glow", ("energy", 1.6f), ("pulse", 0.5f));
            var hm = new MgMesh().Torus(e.Radius - 0.1f, e.Radius + 0.1f, Vector3.Zero, new Color("FFF1B0"), new Vector3(90, 0, 0), 28, 6);
            var hn = new MeshInstance3D { Mesh = hm.Build(), MaterialOverride = halo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            node.AddChild(hn);
        }
        // sparkles round the ring: a necklace of glowing beads (static) and a pylon either side so it reads as a gate from far
        var bulbs = M(Layer.Twinkle, pos);
        var right = new Vector3(-e.Tz, 0, e.Tx);
        for (int k = 0; k < 28; k++)
        {
            float a = k * Mathf.Tau / 28f;
            bulbs.Sphere(0.2f, pos + right * MathF.Cos(a) * (e.Radius + 0.55f) + up * MathF.Sin(a) * (e.Radius + 0.55f), Fairy[k % Fairy.Length], null, 6);
        }
        AddSite(pos, new Color("FFE08A"), 18f, 1.6f);
    }

    // ------------------------------------------------------------------ conveyor

    private void BuildConveyor(RallyTrackModel m, RallyElementRt e, float w, string name)
    {
        var up = Vector3.Up;
        float latA = e.LatMin * e.Half, latB = e.LatMax * e.Half;
        float len = Math.Max(2f, e.S1 - e.S0);
        // over an unpaved shortcut the "belt" is a tailwind: spindrift streaming over the trail, no belt, rails or bulbs
        float uMid = (e.Data.U0 + e.Data.U1) * 0.5f;
        bool wind = m.Data.Sections.Any(sc => sc.Trail != "" && uMid >= sc.U0 && uMid <= sc.U1);
        var mat = Mg.Mat(wind ? "rally_wind" : "rally_belt", ("speed", e.Speed), ("cross_speed", e.Cross), ("width", latB - latA));
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>(); var nrm = new List<Vector3>();
        int n = Math.Max(2, (int)MathF.Ceiling(len / 2f));
        for (int k = 0; k <= n; k++)
        {
            float s = e.S0 + len * k / n;
            foreach (float lat in new[] { latA, latB })
            {
                verts.Add(P(m, s, lat) + up * (wind ? 0.12f : 0.09f)); uvs.Add(new Vector2(lat - latA, s - e.S0)); nrm.Add(up);
            }
        }
        for (int k = 0; k < n; k++) { int a = k * 2; idx.AddRange([a, a + 2, a + 1, a + 1, a + 2, a + 3]); }
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts.ToArray(); arr[(int)Mesh.ArrayType.Normal] = nrm.ToArray(); arr[(int)Mesh.ArrayType.TexUV] = uvs.ToArray(); arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh(); mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        var node = Holder(name, mesh, mat, shadow: false);
        _elementUpdaters.Add(t => mat.SetShaderParameter("clock", t));
        if (wind) return;
        // side rails with rollers and lamps
        var decor = M(Layer.Decor, new Vector3(e.CenterX, e.CenterY, e.CenterZ));
        var bulbs = M(Layer.Twinkle, new Vector3(e.CenterX, e.CenterY, e.CenterZ));
        foreach (float lat in new[] { latA - 0.35f, latB + 0.35f })
        {
            int rn = Math.Max(2, (int)(len / 1.2f));
            for (int k = 0; k < rn; k++)
            {
                float s0 = e.S0 + len * k / rn, s1 = e.S0 + len * (k + 1) / rn;
                decor.Quad(P(m, s0, lat - 0.3f) + up * 0.28f, P(m, s0, lat + 0.3f) + up * 0.28f, P(m, s1, lat + 0.3f) + up * 0.28f, P(m, s1, lat - 0.3f) + up * 0.28f, k % 2 == 0 ? new Color("8E96A8") : new Color("707890"), false, up);
                if (k % 4 == 0) bulbs.Sphere(0.12f, P(m, s0, lat) + up * 0.45f, Fairy[(k / 4) % Fairy.Length], null, 6);
            }
        }
        _ = node;
    }

    // ------------------------------------------------------------------ disc, platform, bridge, trapdoor

    private MgMesh DiscMesh(float r)
    {
        var mesh = new MgMesh();
        int wedges = 16;
        for (int k = 0; k < wedges; k++)
            mesh.Wedge(0.9f, r, k * Mathf.Tau / wedges, (k + 1) * Mathf.Tau / wedges, 0.34f, k % 2 == 0 ? new Color("F6A04D") : new Color("FFF1DC"), 4);
        mesh.Cyl(r + 0.25f, r + 0.25f, 0.5f, new Vector3(0, -0.12f, 0), new Color("8E96A8"), 40, null, false);
        mesh.Cyl(1.3f, 1.5f, 0.7f, new Vector3(0, 0.25f, 0), Mg.Gold, 16);
        for (int k = 0; k < 8; k++) { float a = k * Mathf.Tau / 8f; mesh.Box(new Vector3(0.28f, 0.3f, r - 1.4f), new Vector3(MathF.Cos(a) * (r + 0.9f) / 2, 0.22f, MathF.Sin(a) * (r + 0.9f) / 2), Mg.Red, new Vector3(0, -Mathf.RadToDeg(a) + 90, 0)); }
        return mesh;
    }

    private void BuildPlatform(RallyTrackModel m, RallyElementRt e, float w, float zoneLen, string name)
    {
        var up = Vector3.Up;
        float plLen = e.Length;
        var node = Part("elem_platform", () =>
        {
            var mm = new MgMesh();
            int bands = Math.Max(2, (int)(plLen / 1.2f));
            for (int k = 0; k < bands; k++) mm.Box(new Vector3(w, 0.6f, plLen / bands + 0.01f), new Vector3(0, -0.3f, -plLen / 2 + plLen * (k + 0.5f) / bands), k % 2 == 0 ? StripeY : StripeK);
            mm.Box(new Vector3(w + 0.5f, 0.3f, 0.5f), new Vector3(0, -0.45f, plLen / 2), new Color("8E96A8")); mm.Box(new Vector3(w + 0.5f, 0.3f, 0.5f), new Vector3(0, -0.45f, -plLen / 2), new Color("8E96A8"));
            return mm;
        }, name);
        if (RallyProps.Get("elem_platform") is { FromGlb: true } pa) node.Scale = new Vector3(w / Math.Max(1f, pa.Size.X), 1f, plLen / Math.Max(1f, pa.Size.Z));
        // the rail it rides on (a long beam under the gap), static
        var deck = M(Layer.Decor, new Vector3(e.CenterX, e.CenterY, e.CenterZ));
        float latMid = (e.LatMin + e.LatMax) * 0.5f * e.Half;
        var a = P(m, e.S0, latMid) - up * 1.2f; var b = P(m, e.S1, latMid) - up * 1.2f;
        Brace(deck, a, b);
        Brace(deck, a + new Vector3(0, -0.5f, 0), b + new Vector3(0, -0.5f, 0));
        var bulbs = M(Layer.Twinkle, a);
        for (int k = 0; k <= 6; k++) bulbs.Sphere(0.18f, a.Lerp(b, k / 6f) + up * 0.4f, Fairy[k % Fairy.Length], null, 6);
        _elementUpdaters.Add(t =>
        {
            float sc = e.PlatformCentre(t);
            var p = m.PositionAt(sc, latMid);
            var q = m.PositionAt(sc + 1f, latMid);
            node.Position = new Vector3(p.X, p.Y, p.Z);
            node.Basis = Fwd(p.Tx, p.Tz);
            _ = q;
        });
    }

    private float Ease(float x) => x * x * (3 - 2 * x);

    private void BuildDrawbridge(RallyTrackModel m, RallyElementRt e, float w, float len, string name)
    {
        var up = Vector3.Up;
        float latMid = (e.LatMin + e.LatMax) * 0.5f * e.Half;
        var hinge = P(m, e.S1, latMid);
        var pl = m.PositionAt(e.S1, latMid);
        var node = Part("elem_drawbridge", () =>
        {
            var mm = new MgMesh();
            int planks = Math.Max(3, (int)(len / 1.4f));
            for (int k = 0; k < planks; k++)
                mm.Box(new Vector3(w, 0.8f, len / planks - 0.04f), new Vector3(0, -0.4f, -len * (k + 0.5f) / planks), k % 2 == 0 ? new Color("F0D9A8") : new Color("E3C58C"));
            mm.Box(new Vector3(0.5f, 0.7f, len), new Vector3(w / 2 - 0.1f, 0.2f, -len / 2), Icing);
            mm.Box(new Vector3(0.5f, 0.7f, len), new Vector3(-w / 2 + 0.1f, 0.2f, -len / 2), Icing);
            for (int k = 0; k < planks; k += 2) { mm.Sphere(0.25f, new Vector3(w / 2 - 0.1f, 0.65f, -len * (k + 0.5f) / planks), Candy, null, 6); mm.Sphere(0.25f, new Vector3(-w / 2 + 0.1f, 0.65f, -len * (k + 0.5f) / planks), Candy, null, 6); }
            return mm;
        }, name);
        node.Position = hinge;
        var fwdB = Fwd(pl.Tx, pl.Tz);
        // towers either side of the free end with lamps and the chains
        var decor = M(Layer.Decor, hinge);
        var lampMat = Mg.Mat("rally_glow", ("energy", 3.0f));
        var lamps = new List<MeshInstance3D>();
        var chainMesh = new List<(MeshInstance3D Node, Vector3 Top, float Side)>();
        foreach (int sd in new[] { -1, 1 })
        {
            var tp = P(m, e.S0 - 1.4f, latMid + sd * (w / 2 + 1.1f));
            decor.Box(new Vector3(1.6f, 6.4f, 1.6f), tp + up * 3.2f, Gingerbread, new Vector3(0, Mathf.RadToDeg(MathF.Atan2(pl.Tx, pl.Tz)), 0));
            decor.Box(new Vector3(2f, 0.5f, 2f), tp + up * 6.5f, Icing, new Vector3(0, Mathf.RadToDeg(MathF.Atan2(pl.Tx, pl.Tz)), 0));
            var lamp = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.45f, Height = 0.9f, RadialSegments = 10, Rings = 5 }, MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("402010") }, Position = tp + up * 7.1f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            Root.AddChild(lamp); lamps.Add(lamp);
            // chain: a thin box from the tower top to the leaf free end, re-aimed each frame
            var ch = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.1f, 0.1f, 1f) }, MaterialOverride = RallyProps.WorldMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            Root.AddChild(ch);
            chainMesh.Add((ch, tp + up * 6.6f, sd));
        }
        _elementUpdaters.Add(t =>
        {
            float c = RallyElementRt.Cycle(t, e.Period, e.Phase);
            // the sim removes the road at the instant the deck goes up: the leaf follows within 0.28 s on each side of that instant
            float lift = 0;
            float secs = c * e.Period;
            float down = e.Down * e.Period;
            const float tr = 0.28f;
            if (secs < down - tr) lift = 0;
            else if (secs < down + tr) lift = Ease((secs - (down - tr)) / (2 * tr));
            else if (secs < e.Period - tr) lift = 1;
            else lift = 1 - Ease((secs - (e.Period - tr)) / tr);
            // the leaf is "down" while the sim lets karts cross: before it lifts it is flat; the transition is centred on the switch
            float ang = lift * 1.22f;
            node.Basis = fwdB * new Basis(Vector3.Right, ang);
            var free = hinge + fwdB * new Vector3(0, MathF.Sin(ang) * len, -MathF.Cos(ang) * len);
            foreach (var (ch, top, side) in chainMesh)
            {
                var from = top; var to = free + fwdB * new Vector3(side * (w / 2 - 0.2f), 0.4f, 0);
                var d = to - from; float l = d.Length(); if (l < 0.1f) continue;
                var z = d / l; var x = z.Cross(up); if (x.LengthSquared() < 1e-4f) x = Vector3.Right; x = x.Normalized(); var y = z.Cross(x);
                ch.Transform = new Transform3D(new Basis(x, y, z).Scaled(new Vector3(1, 1, l)), (from + to) / 2);
            }
            float warn = e.DeckLiftsIn(t);
            bool blink = warn > 0 && warn < 1.4f && ((int)(t * 6f) % 2 == 0);
            bool upNow = !e.DeckDown(t);
            foreach (var l in lamps) ((StandardMaterial3D)l.MaterialOverride!).AlbedoColor = (blink || upNow) ? new Color(5f, 0.45f, 0.2f) : new Color("402010");
        });
        AddSite(hinge + up * 7f, new Color("FF7A3C"), 14f, 1.2f);
        _ = lampMat;
    }

    private void BuildTrapdoor(RallyTrackModel m, RallyElementRt e, float w, float len, string name)
    {
        var up = Vector3.Up;
        float latA = e.LatMin * e.Half, latB = e.LatMax * e.Half, latMid = (latA + latB) / 2;
        var pl = m.PositionAt((e.S0 + e.S1) / 2, latMid);
        var fwdB = Fwd(pl.Tx, pl.Tz);
        var centre = new Vector3(pl.X, pl.Y, pl.Z);
        // two leaves hinged at the lateral edges (local +X is the left side)
        var leaves = new List<(MeshInstance3D Node, int Side)>();
        foreach (int sd in new[] { -1, 1 })
        {
            var leaf = Part("elem_trapdoor", () =>
            {
                var mm = new MgMesh();
                int planks = Math.Max(2, (int)(len / 1.2f));
                for (int k = 0; k < planks; k++) mm.Box(new Vector3(w / 2, 0.4f, len / planks - 0.04f), new Vector3(-sd * w / 4, -0.2f, -len / 2 + len * (k + 0.5f) / planks), k % 2 == 0 ? new Color("8E5A3C") : new Color("A56F4A"));
                mm.Box(new Vector3(w / 2, 0.14f, 0.3f), new Vector3(-sd * w / 4, 0.0f, -len / 2 + 0.2f), StripeY); mm.Box(new Vector3(w / 2, 0.14f, 0.3f), new Vector3(-sd * w / 4, 0.0f, len / 2 - 0.2f), StripeY);
                return mm;
            }, $"{name}_{sd}");
            leaf.Position = centre + fwdB * new Vector3(sd * w / 2, 0, 0);
            leaves.Add((leaf, sd));
        }
        // the hatch frame: rim and lamps (static)
        var decor = M(Layer.Decor, centre);
        foreach (int sd in new[] { -1, 1 }) decor.Box(new Vector3(0.7f, 0.5f, len + 1f), centre + fwdB * new Vector3(sd * (w / 2 + 0.35f), 0.1f, 0), new Color("5B3A2A"), new Vector3(0, Mathf.RadToDeg(MathF.Atan2(pl.Tx, pl.Tz)), 0));
        var lampMats = new List<StandardMaterial3D>();
        foreach (int sd in new[] { -1, 1 })
        {
            var lamp = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.35f, Height = 0.7f, RadialSegments = 8, Rings = 4 }, Position = centre + fwdB * new Vector3(sd * (w / 2 + 0.6f), 1.3f, -len / 2 - 0.4f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            var mt = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("402010") };
            lamp.MaterialOverride = mt; Root.AddChild(lamp); lampMats.Add(mt);
        }
        _elementUpdaters.Add(t =>
        {
            float secs = RallyElementRt.Cycle(t, e.Period, e.Phase) * e.Period;
            float oP = e.Open * e.Period;
            const float tr = 0.18f;
            // the sim opens the floor at the start of each cycle and shuts it at oP: the leaves swing within +-tr of those instants
            float k;
            if (secs < tr) k = Ease((secs + tr) / (2 * tr));
            else if (secs > e.Period - tr) k = Ease((secs - (e.Period - tr)) / (2 * tr));
            else if (secs < oP - tr) k = 1f;
            else if (secs < oP + tr) k = 1f - Ease((secs - (oP - tr)) / (2 * tr));
            else k = 0f;
            foreach (var (leaf, sd) in leaves) leaf.Basis = fwdB * new Basis(new Vector3(0, 0, 1), sd * k * 1.45f);
            float warnIn = e.TrapOpensIn(t);
            bool blink = (warnIn > 0 && warnIn < e.Warn && ((int)(t * 7f) % 2 == 0)) || e.TrapOpen(t);
            foreach (var mt in lampMats) mt.AlbedoColor = blink ? new Color(5f, 0.4f, 0.2f) : new Color("402010");
        });
    }

    // ------------------------------------------------------------------ blades and arms

    private void BuildArms(RallyElementRt e, Vector3 centre, string name)
    {
        var up = Vector3.Up;
        bool swing = e.Kind == RallyElementKind.SwingArm;
        float L = e.Length, th = e.Thick;
        var node = new Node3D { Name = name };
        Root.AddChild(node);
        // the post and hub (static part, drawn into the chunks)
        var decor = M(Layer.Decor, centre);
        decor.Cyl(th + 0.35f, th + 0.6f, 1.5f, centre + up * 0.75f, swing ? Mg.Red : new Color("8E96A8"), 14);
        decor.Cyl(th + 0.5f, th + 0.5f, 0.3f, centre + up * 1.5f, Mg.Gold, 14);
        for (int a = 0; a < e.Arms; a++)
        {
            var arm = Part(swing ? "elem_swing_arm" : "elem_blade_arm", () => swing ? SleeveMesh(L, th) : CaneMesh(L, th), $"{name}_{a}");
            Root.RemoveChild(arm); node.AddChild(arm);
            arm.Position = new Vector3(0, 1.1f, 0);
            arm.Rotation = new Vector3(0, Mathf.Pi - a * Mathf.Tau / Math.Max(1, e.Arms), 0);          // local +Z is the arm's direction at angle 0 (north = -Z world): turned half round
        }
        node.Position = centre;
        _elementUpdaters.Add(t =>
        {
            float ang = e.Heading + e.ArmAngle(t);
            node.Rotation = new Vector3(0, -ang, 0);
        });
        if (!swing)
        {
            var warnMat = Mg.Mat("rally_glow", ("energy", 2.0f), ("pulse", 0.6f));
            var ring = new MeshInstance3D { Mesh = new MgMesh().Torus(L - 0.15f, L + 0.15f, Vector3.Zero, new Color("FFC93C", 1f) , null, 36, 4).Build(), MaterialOverride = warnMat, Position = centre + up * 0.1f, Scale = new Vector3(1, 0.02f, 1), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            Root.AddChild(ring);
        }
        AddSite(centre + up * 3f, swing ? new Color("FFC0B0") : new Color("FFD9A0"), 12f, 1.0f);
    }

    /// <summary>A striped candy cane lying along +Z with a hooked tip (origin at the hub).</summary>
    private MgMesh CaneMesh(float L, float th)
    {
        var mm = new MgMesh();
        int segs = Math.Max(6, (int)(L / 0.7f));
        for (int k = 0; k < segs; k++)
            mm.Cyl(th * 0.55f, th * 0.55f, L / segs * 1.02f, new Vector3(0, 0, L * (k + 0.5f) / segs), k % 2 == 0 ? Candy : Mg.Snow, 8, new Vector3(90, 0, 0));
        mm.Sphere(th * 0.75f, new Vector3(0, 0, L), Mg.Gold, null, 8);
        for (int k = 0; k < 4; k++) { float a = Mathf.Pi * (k + 0.5f) / 4f; mm.Sphere(th * 0.58f, new Vector3(0, MathF.Sin(a) * th * 1.6f, L + MathF.Cos(a) * th * 1.6f), k % 2 == 0 ? Mg.Snow : Candy, null, 6); }
        return mm;
    }

    /// <summary>Santa's sleeve: a red tube with a fur cuff and a big mitten at the end (+Z), a thumb and a bow.</summary>
    private MgMesh SleeveMesh(float L, float th)
    {
        var mm = new MgMesh();
        mm.Cyl(th * 0.62f, th * 0.82f, L - 1.4f, new Vector3(0, 0, (L - 1.4f) / 2), Mg.Red, 12, new Vector3(90, 0, 0));
        mm.Cyl(th * 0.9f, th * 0.9f, 0.7f, new Vector3(0, 0, L - 1.5f), Mg.Snow, 12, new Vector3(90, 0, 0));
        mm.Sphere(th * 0.95f, new Vector3(0, 0, L - 0.3f), new Color("F4F6FA"), new Vector3(0.8f, 0.9f, 1.1f), 12);
        mm.Sphere(th * 0.35f, new Vector3(th * 0.7f, 0.1f, L - 0.6f), new Color("F4F6FA"), null, 8);
        for (int k = 0; k < 3; k++) mm.Box(new Vector3(0.12f, 0.12f, 0.9f), new Vector3((k - 1) * 0.28f, 0, L + 0.5f), new Color("E4E8F0"));
        return mm;
    }

    // ------------------------------------------------------------------ cannon, icicle, gift box

    private void BuildCannon(RallyElementRt e, string name)
    {
        var up = Vector3.Up;
        var (mx, mz, dx, dz) = e.Muzzle();
        var pos = new Vector3(mx, e.CenterY, mz);
        var node = Part("elem_cannon", () =>
        {
            var mm = new MgMesh();
            mm.Cyl(0.55f, 0.65f, 2.6f, new Vector3(0, 1.45f, 0.6f), new Color("3A4A6A"), 12, new Vector3(90, 0, 0));
            mm.Cyl(0.75f, 0.75f, 0.35f, new Vector3(0, 1.45f, 1.9f), Mg.Gold, 12, new Vector3(90, 0, 0));
            mm.Sphere(0.7f, new Vector3(0, 1.45f, -0.9f), new Color("3A4A6A"), null, 10);
            mm.Box(new Vector3(1.6f, 0.4f, 2f), new Vector3(0, 0.75f, 0), Mg.WoodDark);
            foreach (int sd in new[] { -1, 1 }) { mm.Cyl(0.7f, 0.7f, 0.3f, new Vector3(sd * 0.95f, 0.7f, 0), Mg.Wood, 12, new Vector3(0, 0, 90)); mm.Cyl(0.18f, 0.18f, 0.34f, new Vector3(sd * 0.95f, 0.7f, 0), Mg.Gold, 8, new Vector3(0, 0, 90)); }
            mm.Cyl(0.5f, 0.5f, 0.1f, new Vector3(0.0f, 2.3f, -0.9f), Candy, 8);
            return mm;
        }, name);
        node.Position = pos;
        node.Basis = Fwd(dx, dz);
        // packed snow: a grainy blue-white noise albedo with a bump map, never a plain white sphere
        var grain = new FastNoiseLite { Frequency = 0.09f, NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Seed = 7 };
        var ballMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("D6E4F2"), Roughness = 0.82f,
            AlbedoTexture = new NoiseTexture2D { Noise = grain, Width = 128, Height = 128, Seamless = true, ColorRamp = new Gradient { Colors = new[] { new Color("B9CCE0"), new Color("F2F7FC") }, Offsets = new[] { 0f, 1f } } },
            NormalEnabled = true, NormalScale = 0.8f,
            NormalTexture = new NoiseTexture2D { Noise = grain, Width = 128, Height = 128, Seamless = true, AsNormalMap = true, BumpStrength = 4f },
            Uv1Scale = new Vector3(3, 2, 1),
        };
        var ball = new MeshInstance3D { Name = name + "_ball", Mesh = new SphereMesh { Radius = e.Radius, Height = e.Radius * 2, RadialSegments = 14, Rings = 7 }, MaterialOverride = ballMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        var shadow = new MeshInstance3D { Name = name + "_ballShadow", Mesh = Mg.GroundQuad(1f), MaterialOverride = Mg.Flat(new Color(Mg.Ink, 0.55f), soft: 0.5f), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        Root.AddChild(ball); Root.AddChild(shadow);
        _elementUpdaters.Add(t =>
        {
            if (e.Ball(t, out float bx, out float bz, out float age))
            {
                ball.Visible = true; shadow.Visible = true;
                ball.Position = new Vector3(bx, e.CenterY + e.Radius + 0.2f, bz);
                ball.Rotation = new Vector3(age * 8f, 0, 0);
                shadow.Position = new Vector3(bx, e.CenterY + 0.08f, bz);
                shadow.Scale = new Vector3(e.Radius * 3f, 1, e.Radius * 3f);
            }
            else { ball.Visible = false; shadow.Visible = false; }
        });
        M(Layer.Decor, pos).Box(new Vector3(0.12f, 2.0f, 0.12f), pos + up * 1f - new Vector3(dx, 0, dz) * 1.4f, Mg.WoodDark);
    }

    private void BuildIcicle(RallyElementRt e, Vector3 centre, string name)
    {
        var up = Vector3.Up;
        float hang = 7.5f, r = e.Radius * 0.45f;
        var node = Part("elem_icicle", () =>
        {
            var mm = new MgMesh();
            mm.Cyl(r, r * 0.12f, 3.4f, new Vector3(0, -1.7f, 0), new Color("B8E6FF"), 8);
            mm.Cyl(r * 0.55f, r * 0.05f, 4.2f, new Vector3(r * 0.9f, -2.1f, 0.2f), new Color("D2F0FF"), 6);
            mm.Cyl(r * 0.45f, r * 0.04f, 3.0f, new Vector3(-r * 0.8f, -1.5f, -0.2f), new Color("CBEBFF"), 6);
            return mm;
        }, name);
        var warnMat = Mg.Mat("rally_glow", ("energy", 1.8f), ("pulse", 0.0f));
        var warn = new MeshInstance3D { Name = name + "_warn", Mesh = new MgMesh().Torus(0.85f, 1.0f, Vector3.Zero, new Color("FF5A5A"), null, 32, 4).Build(), MaterialOverride = warnMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        Root.AddChild(warn);
        // a frosty crystal cluster fixed to the ceiling / a cloud of snow above where it hangs
        M(Layer.Decor, centre).Sphere(r * 1.6f, centre + up * (hang + 0.2f), new Color("E8F4FF"), new Vector3(1.2f, 0.6f, 1.2f), 8);
        _elementUpdaters.Add(t =>
        {
            int st = e.IcicleState(t, out float f);
            float secs = RallyElementRt.Cycle(t, e.Period, e.Phase) * e.Period;
            float y;
            float scale = 1f;
            if (st == 1) { y = hang + 0.0f; scale = 1f; }
            else if (st == 2) { y = hang - (hang - 0.4f) * f * f; }
            else
            {
                y = hang;
                float grow = Math.Clamp((secs - (e.Period - 0.7f)) / 0.7f, 0f, 1f);
                if (secs < e.Warn + 0.3f + 0.35f) grow = 0f;                  // shattered: nothing hangs for a moment
                scale = secs >= e.Warn + 0.65f ? Math.Max(grow, secs < e.Period - 0.7f ? 0f : grow) : 0f;
            }
            node.Visible = scale > 0.02f;
            float shake = st == 1 ? MathF.Sin(t * 60f) * 0.04f * f : 0f;
            node.Position = new Vector3(centre.X + shake, centre.Y + y, centre.Z);
            node.Scale = new Vector3(1, 1, 1) * Math.Max(0.01f, scale);
            warn.Visible = st == 1;
            if (st == 1)
            {
                warn.Position = centre + up * 0.1f;
                float rr = e.Radius * (0.4f + 0.6f * f);
                warn.Scale = new Vector3(rr, 0.05f, rr);
            }
        });
        AddSite(centre + up * 5f, new Color("BFE6FF"), 12f, 0.9f);
    }

    private void BuildGift(RallyElementRt e, Vector3 centre, string name)
    {
        var up = Vector3.Up;
        var cols = new[] { Mg.Red, Mg.Gold, Mg.Pine, Mg.Ice, Mg.Pink };
        var c = cols[e.Index % cols.Length];
        var art = RallyProps.Get(e.Index % 3 == 0 ? "wk_gift_box_spin" : e.Index % 3 == 1 ? "wk_gift_box_boost" : "wk_gift_box_sticky");
        MeshInstance3D node;
        float baseScale = 1f;
        float bottom;      // the model's lowest point below its origin (m, after scaling)
        if (art.FromGlb)
        {
            node = new MeshInstance3D { Name = name, Mesh = art.Near }; Root.AddChild(node);
            float sc = 2.2f / Math.Max(0.5f, art.Height);
            node.Scale = Vector3.One * sc;
            baseScale = sc;
            bottom = art.Bounds.Position.Y * sc;
        }
        else
        {
            var mm = new MgMesh().Gift(new Vector3(0, -1.0f, 0), new Vector3(2f, 2f, 2f), c, Mg.Snow);
            node = Holder(name, mm.Build());
            bottom = -2.0f;
        }
        // the box sits just above the road and hovers a few centimetres (never sinks into it)
        float baseY = centre.Y + 0.08f - bottom;
        node.Position = new Vector3(centre.X, baseY, centre.Z);
        int idx = e.Index;
        var slot = new GiftSlot { C = centre, Respawn = e.Data.V("respawn", JingleRally.GiftRespawnSeconds) };
        _gifts.Add(slot);
        _elementUpdaters.Add(t =>
        {
            float s = GiftScale(t - slot.GoneAt, slot.Respawn);
            node.Visible = s > 0.01f;
            if (!node.Visible) return;
            node.Scale = Vector3.One * (baseScale * s);
            node.Position = new Vector3(centre.X, baseY + (0.5f + 0.5f * MathF.Sin(t * 2.2f + idx)) * 0.08f + bottom * (1f - s), centre.Z);
            node.Rotation = new Vector3(0, t * 1.1f + idx, 0);
        });
        M(Layer.Glow, centre).Sphere(0.18f, centre + up * 0.15f, new Color("FFE08A"), null, 6);
        AddSite(centre + up * 2f, c.Lightened(0.3f), 10f, 0.9f);
    }
}
