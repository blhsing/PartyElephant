namespace PartyElephant.Core.Minigames;

/// <summary>The kinds of solid dressing the arena places round its rim, behind the hill and at the pond (<see cref="PopDecor"/>).</summary>
public enum PopDecorKind { Fir, Pine, Boulder, GiftStack, Snowman, CandyCane, Cottage, Bakery }

/// <summary>
/// One placed prop. <see cref="Yaw"/>, <see cref="Scale"/>, <see cref="Shade"/> and <see cref="Lantern"/> are how the TV draws it (yaw about +Y as
/// in Godot, uniform scale; boulders are stretched by the scale along their own axes, see <see cref="PopDecor.BoulderSize"/>). The collider: a disc
/// of radius <see cref="R"/> (the trunk of a tree, the bottom ball of a snowman) when R &gt; 0, else a box of half extents <see cref="Hx"/> (along
/// the model's x) and <see cref="Hz"/> (its z) turned by Yaw; from below the ground up to <see cref="Top"/>. <see cref="Y"/>: the sim ground under it.
/// </summary>
public readonly record struct PopDecorItem(PopDecorKind Kind, float X, float Z, float Yaw, float Scale, float Shade, bool Lantern, float Y, float Hx, float Hz, float R, float Top);

/// <summary>
/// Where the arena's dressing stands, worked out from the arena model alone (deterministic, the same for every game of the same player-count
/// band): the firs, boulders, gift stacks and snowmen round the rim (with the hanging lanterns in some firs), the cottages and the gingerbread
/// bakery at the rim of the bigger rings, the pines behind the hill plateau and the decorated trees at the pond shore. Everything here is solid
/// for the sim (<see cref="PopScenery"/> items): trees by their trunk only, the rest by its footprint. The TV draws exactly these
/// (PopLandmarks.cs BuildDressing, PopArenaScene.Glb.cs BuildRimHouses); the phone gets the list from the arena JSON (tools/pop-phone, the
/// <c>decor</c> table per player-count band) and draws and collides with the same items.
/// </summary>
public static class PopDecor
{
    /// <summary>Glb heights the TV scales its models to (ModelRegistry.Aliases): the large and medium firs, snowman, present stack, decorated tree.</summary>
    public const float FirHeight = 8.4f, PineHeight = 5.4f, SnowmanHeight = 3.4f, GiftHeight = 2.5f, CaneHeight = 3.4f;
    /// <summary>The TV's fixed scales of the gift stacks, snowmen and pond trees.</summary>
    public const float GiftScale = 1.1f, SnowmanScale = 1.15f, CaneScale = 1.2f;
    /// <summary>The fitted boulder model (ModelRegistry "boulder": x, height, z in metres) and the stretch the rim applies per unit of scale.</summary>
    public static readonly (float X, float Y, float Z) BoulderFit = (2.1f, 1.45f, 2.0f), BoulderStretch = (1.6f, 1.1f, 1.4f);
    /// <summary>How much of a tree's height its trunk collider reaches (the canopy is not solid; the trunk runs up through it).</summary>
    public const float TrunkReach = 0.85f;

    /// <summary>The straight run-up kept clear before the foot of a ramp (m).</summary>
    public const float RampRunUp = 10f;

    /// <summary>The TV's noise hash (PopNoise.Hash): a fraction in [0, 1) of two numbers.</summary>
    public static float Hash(float x, float z)
    {
        float h = MathF.Sin(x * 127.1f + z * 311.7f) * 43758.5453f;
        return h - MathF.Floor(h);
    }

    /// <summary>Half extents (x, z) and height of a boulder of scale <paramref name="sc"/> (the box of the drawn rock less its rounded flanks).</summary>
    public static (float Hx, float Hz, float H) BoulderSize(float sc)
        => (BoulderFit.X * 0.5f * BoulderStretch.X * sc * 0.8f, BoulderFit.Z * 0.5f * BoulderStretch.Z * sc * 0.8f, BoulderFit.Y * BoulderStretch.Y * sc);

    /// <summary>A gap narrower than this (m) between a prop and another obstacle would wedge a kart (a kart is about 1.7 m wide and 2.4 m
    /// long): such a prop is left out. A prop overlapping the other obstacle (part of the same lump) is kept.</summary>
    public const float WedgeGap = 2.4f;

    /// <summary>The dressing of the arena, clear of <paramref name="others"/> (the rest of the scenery: solids, raised ground, landmark footprints).</summary>
    public static PopDecorItem[] Build(PopArenaModel m, IReadOnlyList<PopScenery.Item> others)
    {
        var l = new List<PopDecorItem>();
        float R = m.Radius;
        bool NearTrack(float x, float z, float reach) => PopDecor.NearTrack(m, x, z, reach);
        var spots = SpotCandidates(m);
        bool NearSpot(float x, float z)
        {
            foreach (var (sx, sz) in spots)
            {
                float dx = x - sx, dz = z - sz;
                if (dx * dx + dz * dz < 9f) return true;
                float len2 = sx * sx + sz * sz;
                if (len2 < 1f) continue;
                float t = Math.Clamp((dx * -sx + dz * -sz) / len2, 0f, 1f);
                float cx = sx * (1f - t) - x, cz = sz * (1f - t) - z;
                if (cx * cx + cz * cz < 9f) return true;
            }
            return false;
        }
        float Ground(float x, float z) { var g = m.GroundAt(x, z, 1000f, null); return g.Has ? g.Y : 0f; }

        // cottages and the bakery at the rim of the bigger rings, facing the arena (their placement boxes: half width, half depth)
        var houses = new List<(float X, float Z, float Yaw, float Hx, float Hz)>();
        if (R >= 50f)
        {
            int n = R > 70f ? 11 : 6;
            for (int k = 0; k < n; k++)
            {
                float a = MathF.Tau * (k + 0.3f + 0.25f * Hash(k, 4.2f)) / n;
                bool bakery = k == 2 && R > 70f;
                float depth = bakery ? 7.6f : 5.6f, half = bakery ? 5.4f : 3.5f;
                float r = R - depth * 0.5f - 1.6f;
                float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
                // keep the floors, elements, landmarks and the camera cones free (test the corners too)
                bool bad = NearHard(m, x, z, half) || NearSpot(x, z) || InFootprint(m, x, z) || NearTrack(x, z, MathF.Max(half, depth * 0.5f));
                float sx = MathF.Cos(a), sz = MathF.Sin(a);
                for (int c = -1; c <= 1 && !bad; c += 2) { float qx = x + sx * c * half, qz = z + sz * c * half; bad = NearHard(m, qx, qz, 1.5f) || InFootprint(m, qx, qz) || NearSpot(qx, qz); }
                if (bad) continue;
                float yaw = MathF.PI - a, y = Ground(x, z);
                houses.Add((x, z, yaw, half, depth * 0.5f));
                // the drawn models: the cottage glb is 6.8 x 5.5 m and 6.8 m tall, the bakery at half scale 10.5 x 7.5 m and 7 m tall
                l.Add(bakery ? new PopDecorItem(PopDecorKind.Bakery, x, z, yaw, 0.5f, 1f, false, y, 5.25f, 3.75f, 0f, y + 7f)
                             : new PopDecorItem(PopDecorKind.Cottage, x, z, yaw, 1f, 1f, false, y, 3.4f, 2.75f, 0f, y + 6.8f));
            }
        }
        bool NearHouse(float x, float z, float pad)
        {
            foreach (var h in houses)
            {
                // the point in the house's frame (Godot yaw about +Y: local x = dx cos - dz sin, local z = dx sin + dz cos)
                float dx = x - h.X, dz = z - h.Z, c = MathF.Cos(h.Yaw), s = MathF.Sin(h.Yaw);
                if (MathF.Abs(dx * c - dz * s) < h.Hx + pad && MathF.Abs(dx * s + dz * c) < h.Hz + pad) return true;
            }
            return false;
        }

        // the rim: firs (some with a lantern), boulders, gift stacks and snowmen
        var rnd = new Random(77);
        float spacing = R > 70 ? 2.9f : 3.1f;
        int count = (int)(MathF.Tau * (R - 1.4f) / spacing);
        for (int i = 0; i < count; i++)
        {
            float a = MathF.Tau * (i + (float)rnd.NextDouble() * 0.6f) / count;
            float r = R - 0.9f - (float)rnd.NextDouble() * 1.3f;
            float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
            if (NearHard(m, x, z, 4f) || NearSpot(x, z) || NearHouse(x, z, 2.2f)) continue;
            float sc = 0.8f + 0.75f * (float)rnd.NextDouble();
            int kind = rnd.Next(10);
            PopDecorItem d;
            if (kind < 6)
            {
                float yaw = (float)rnd.NextDouble() * MathF.Tau;
                float g = 0.85f + 0.3f * (float)rnd.NextDouble();
                bool lantern = rnd.NextDouble() < 0.25f;
                d = new PopDecorItem(PopDecorKind.Fir, x, z, yaw, sc, g, lantern, 0f, 0f, 0f, Math.Clamp(0.36f * sc, 0.3f, 0.6f), FirHeight * sc * TrunkReach);
            }
            else if (kind < 8)
            {
                float yaw = (float)rnd.NextDouble() * 6f;
                var (hx, hz, h) = BoulderSize(sc);
                d = new PopDecorItem(PopDecorKind.Boulder, x, z, yaw, sc, 1f, false, 0f, hx, hz, 0f, h);
            }
            else if (kind == 8)
            {
                // the present glb fitted to 2.5 m is 1.62 x 1.71 m; the stack is drawn at 1.1
                float yaw = (float)rnd.NextDouble() * 6f;
                d = new PopDecorItem(PopDecorKind.GiftStack, x, z, yaw, GiftScale, 1f, false, 0f, 0.81f * GiftScale, 0.85f * GiftScale, 0f, GiftHeight * GiftScale);
            }
            else
                // the snowman's bottom ball (0.84 m at the glb's 3.4 m, drawn at 1.15) and its powder skirt
                d = new PopDecorItem(PopDecorKind.Snowman, x, z, MathF.Atan2(-x, -z) + MathF.PI, SnowmanScale, 1f, false, 0f, 0f, 0f, 0.82f * SnowmanScale, SnowmanHeight * SnowmanScale);
            // the toy train's corridor stays clear of the whole prop (a fir's canopy overhangs about 2.4 m x scale, the rest about 1.6 m)
            if (NearTrack(x, z, (kind < 6 ? 2.4f : 1.6f) * sc)) continue;
            float y = Ground(x, z);
            l.Add(d with { X = x, Z = z, Y = y, Top = y + d.Top });
        }

        // pines behind the hill: a row along its back, moved on back past the train's corridor when it runs there (their canopies clear of
        // the train, a trunk between the hill's foot and the track would wedge the karts); none where that leaves the arena
        foreach (var f in m.Floors.Where(f => f.Id == "hillPlateau"))
            for (int k = 0; k < 7; k++)
            {
                float x = f.X + (k - 3) * 3.4f + 0.7f * MathF.Sin(k * 2.3f), z = f.Z - f.Hz - 1.6f - 0.9f * Hash(k, 5.5f);
                float psc = 0.9f + 0.5f * Hash(k, 8.8f);
                for (int s = 0; s < 60 && (InFootprint(m, x, z) || NearTrack(x, z, 1.5f * 1.4f)); s++) z -= 0.5f;
                if (InFootprint(m, x, z) || NearTrack(x, z, 1.5f * 1.4f) || x * x + z * z > (R - 2.5f) * (R - 2.5f) || NearHard(m, x, z, 1f) || NearSpot(x, z)) continue;
                float sc = psc, y = Ground(x, z);
                l.Add(new PopDecorItem(PopDecorKind.Pine, x, z, k * 1.7f, sc, 1f, false, y, 0f, 0f, Math.Clamp(0.32f * sc, 0.3f, 0.6f), y + PineHeight * sc * TrunkReach));
            }

        // decorated trees at the pond shore (markers, never a barrier line)
        if (m.Zones.Any(z => z.Id == "pond"))
            for (int k = 0; k < 11; k++)
            {
                float a = MathF.Tau * (k + 0.6f * Hash(k, 2.2f)) / 11f;
                float r = 31.6f + 1.2f * Hash(k, 3.1f);
                float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
                if (NearHard(m, x, z, 1f) || InFootprint(m, x, z) || NearSpot(x, z) || NearTrack(x, z, 1.6f * CaneScale)) continue;
                float y = Ground(x, z);
                l.Add(new PopDecorItem(PopDecorKind.CandyCane, x, z, a + 1.2f, CaneScale, 1f, false, y, 0f, 0f, 0.3f, y + CaneHeight * CaneScale * TrunkReach));
            }
        // no prop leaves a slot narrower than a kart against the rest of the scenery (a kart there would be pinched between the two), and none
        // stands by an item box (or the circle a turning one rides)
        // (to the millimetre: the phone gets the list as short JSON numbers)
        return l.Select(Mm).Where(d => !Wedges(d, others) && !NearBox(m, d)).ToArray();
    }

    /// <summary>Room (m) kept between the train's track bed (its half width and 0.4 m) and the reach of a prop: the TV's NearTrack rule.</summary>
    public const float TrackClear = 3f;

    /// <summary>True when a prop reaching <paramref name="reach"/> m from (x, z) comes within <see cref="TrackClear"/> of the train's track bed
    /// (PopTerrain.NearTrack on the TV: nothing stands in the train's corridor, and the TV leaves out anything reaching its envelope).</summary>
    public static bool NearTrack(PopArenaModel m, float x, float z, float reach)
    {
        foreach (var e in m.Elements)
        {
            if (e.Code != PopEl.Train) continue;
            float rr = MathF.Sqrt(x * x + z * z);
            if (MathF.Abs(rr - e.Data.V("radius", 58f)) < e.Data.V("width", 5f) * 0.5f + 0.4f + TrackClear + reach) return true;
        }
        return false;
    }

    private static float Mm(float v) => MathF.Round(v * 1000f) / 1000f;
    private static PopDecorItem Mm(PopDecorItem d) => d with { X = Mm(d.X), Z = Mm(d.Z), Yaw = Mm(d.Yaw), Scale = Mm(d.Scale), Shade = Mm(d.Shade), Y = Mm(d.Y), Hx = Mm(d.Hx), Hz = Mm(d.Hz), R = Mm(d.R), Top = Mm(d.Top) };

    /// <summary>Room (m) kept between a prop's collider and an item box.</summary>
    public const float BoxClear = 2.5f;

    /// <summary>True when the prop's collider comes within <see cref="BoxClear"/> of an item box or of the circle a turning box rides.</summary>
    public static bool NearBox(PopArenaModel m, in PopDecorItem d)
    {
        float e = d.R > 0f ? d.R : MathF.Sqrt(d.Hx * d.Hx + d.Hz * d.Hz), reach = e + BoxClear;
        foreach (var b in m.Boxes)
        {
            if (b.Spin != 0f)
            {
                if (MathF.Abs(MathF.Sqrt(d.X * d.X + d.Z * d.Z) - MathF.Sqrt(b.X * b.X + b.Z * b.Z)) < reach) return true;
                continue;
            }
            float dx = d.X - b.X, dz = d.Z - b.Z;
            if (dx * dx + dz * dz < reach * reach) return true;
        }
        return false;
    }

    /// <summary>True when the prop stands closer than <see cref="WedgeGap"/> to an item that stops a kart on the prop's ground, without touching it.</summary>
    public static bool Wedges(in PopDecorItem d, IReadOnlyList<PopScenery.Item> others)
    {
        var it = PopScenery.ItemOf(d, d.Y - 50f);
        var a = PopScenery.Body(it, it.X, it.Z, it.Psi, 0f);
        var grown = a; grown.R += WedgeGap; grown.Bound += WedgeGap;
        foreach (var o in others)
        {
            if (o.Ground ? o.Top <= d.Y + PopArenaModel.StepUp : o.Top < d.Y + 0.3f || o.Y0 > d.Y + PopScenery.KartTop) continue;
            var b = PopScenery.Body(o, o.X, o.Z, o.Psi, 0f);
            if (KartContact.Manifold(grown, b, out _, out _, out float depth, out _, out _) && depth < WedgeGap) return true;
        }
        return false;
    }

    /// <summary>The TV's camera spot candidates (PopArenaScene.PlanCameraSpots, x and z): the dressing keeps out of the near cone of every one
    /// (the TV keeps a subset of them, so its kept spots are always clear).</summary>
    public static List<(float X, float Z)> SpotCandidates(PopArenaModel m)
    {
        float R = m.Radius;
        var l = new List<(float, float)>();
        int n = R > 70 ? 14 : 10;
        for (int i = 0; i < n; i++) { float a = MathF.Tau * i / n, r = R * 0.82f; l.Add((MathF.Sin(a) * r, -MathF.Cos(a) * r)); }
        for (int i = 0; i < 8; i++) { float a = MathF.Tau * (i + 0.5f) / 8, r = R * 0.45f; l.Add((MathF.Sin(a) * r, -MathF.Cos(a) * r)); }
        l.Add((0f, 12f)); l.Add((-14f, 20f)); l.Add((14f, -20f));
        foreach (var f in m.Floors)
            if (f.Y >= 4f && f.Support is "terrain" or "rock" or "stack" or "ice") l.Add((f.X, f.Z + 7f));
        return l;
    }

    /// <summary>The lane past the end of a boost strip kept clear (m): a boosted kart is not fired into a tree.</summary>
    public const float StripRunOut = 20f;

    /// <summary>Raised or hard ground, a ramp or spiral path (and the run-up to a ramp), the lane a boost strip fires karts along, an element
    /// or the elf workshop within <paramref name="pad"/> of the point (dressing keeps off them: nothing solid stands on a driving line).</summary>
    public static bool NearHard(PopArenaModel m, float x, float z, float pad)
    {
        foreach (var f in m.Floors)
            if ((f.Y > 1f || f.Support is "ice" or "rock" or "stack") && PopGeom.Contains(f, x, z, pad)) return true;
        foreach (var r in m.Ramps)
        {
            float s = MathF.Sin(r.Heading), c = MathF.Cos(r.Heading), dx = x - r.X, dz = z - r.Z;
            float v = dx * s - dz * c, u = dx * c + dz * s;
            if (v >= -pad - RampRunUp && v <= r.Length + pad && MathF.Abs(u) <= r.Width * 0.5f + pad) return true;
        }
        foreach (var sp in m.Spirals)
        {
            float dx = x - sp.Cx, dz = z - sp.Cz;
            if (MathF.Abs(MathF.Sqrt(dx * dx + dz * dz) - sp.Radius) <= sp.Width * 0.5f + pad) return true;
        }
        foreach (var e in m.Elements)
        {
            float dx = x - e.X, dz = z - e.Z;
            if (dx * dx + dz * dz < (pad + 6f) * (pad + 6f)) return true;
            if (e.Code != PopEl.Boost) continue;
            var d = e.Data;
            float dir = d.V("dir", 1f), s = MathF.Sin(d.Heading), c = MathF.Cos(d.Heading);
            float v = (dx * s - dz * c) * (dir < 0f ? -1f : 1f), u = dx * c + dz * s;
            if (MathF.Abs(u) <= d.Hx + pad && v >= -d.Hz - pad && v <= d.Hz + (dir != 0f ? StripRunOut : 0f) + pad) return true;
        }
        foreach (var l in m.Data.Landmarks) { if (l.Kind is "elfWorkshop") { float dx = x - l.X, dz = z - l.Z; if (dx * dx + dz * dz < 18f * 18f) return true; } }
        return false;
    }

    /// <summary>The point is on (or within about 2 m of) an element, the train's track, a surface zone other than ice or deep snow, or a solid.</summary>
    public static bool InFootprint(PopArenaModel m, float x, float z)
    {
        foreach (var e in m.Elements)
        {
            var d = e.Data;
            if (e.Code is PopEl.Boost or PopEl.Slow or PopEl.Conveyor or PopEl.Press or PopEl.Pad or PopEl.Drum or PopEl.Switch or PopEl.Gift or PopEl.Disc || e.Kind == "trapdoor")
            { if (PopGeom.Contains(d, x, z, 2.2f)) return true; }
            else if (e.Code == PopEl.Train) { float rr = MathF.Sqrt(x * x + z * z); if (MathF.Abs(rr - d.V("radius", 58f)) < 4.2f) return true; }
            else if (e.Code is PopEl.Cannon or PopEl.Blade or PopEl.Arm)
            { float dx = x - e.X, dz = z - e.Z; if (dx * dx + dz * dz < 9f) return true; }
        }
        foreach (var z0 in m.Zones) if (z0.Surface is not (RallySurface.Ice or RallySurface.DeepSnow) && PopGeom.Contains(z0, x, z, 2.2f)) return true;
        foreach (var s in m.Solids) if (s.Shape != "disc" || s.R > 0.5f) { if (PopGeom.Contains(s, x, z, 2f)) return true; }
        return false;
    }
}
