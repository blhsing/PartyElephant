using System.Runtime.CompilerServices;

namespace PartyElephant.Core.Minigames;

/// <summary>What a roadside obstacle is (the renderers pick the model; the sim only uses the collider).</summary>
/// <remarks><see cref="Present"/> spots are placed with the rest but are loose bodies (<see cref="RallyObstacles.Presents"/>, <see cref="RallyLooseProps"/>),
/// never in <see cref="RallyObstacles.Items"/>. <see cref="TrailFence"/> (one circle of a split-rail fence bay; Variant = the circle's place 0..4 along
/// the bay, 2 the middle) and <see cref="TrailMarker"/> are the fixed trail props of <see cref="RallyTrailProps"/> (the TV draws those from that list).
/// <see cref="CritterFixture"/> (<see cref="RallyObstacles.CritterFixtures"/>) is the fixed part of a critter the critter views draw: the bauble gate's
/// two posts (Variant 0), the yeti's boulder (1) and the elf's present pile (2); the critters themselves are dynamic bodies (JingleRally.CritterPhysics).</remarks>
public enum RallyObstacleKind : byte { Fir, SmallFir, CandyCane, LampPost, Lantern, BannerPole, Snowman, GiftPile, Present, LandmarkTrunk, ElementPost, TrailFence, TrailMarker, CritterFixture }

/// <summary>
/// One solid prop beside a road: a trunk (or post, snowman, present pile) the karts hit like a wall. (X, Z) is the centre, <see cref="Y"/> the ground
/// it stands on, <see cref="R"/> the collider radius and <see cref="Top"/> the top of the collider (a kart above it passes over: canopies are not
/// solid). <see cref="Height"/> and <see cref="Yaw"/> are for the renderers (the drawn height in metres; yaw about +Y in the Godot sense).
/// <see cref="Variant"/>: the model variant (firs: family * 8 + index; family 0 large, 1 medium, 2 small).
/// </summary>
public readonly record struct RallyObstacle(RallyObstacleKind Kind, int Variant, float X, float Y, float Z, float R, float Top, float Height, float Yaw, int Piece);

/// <summary>
/// The solid roadside props of a rally track, placed deterministically in Core so the sim, the TV and the phone use the same positions
/// (docs/RALLY.md "Solid props"). Built from the track's <c>dressing[]</c> hints plus the ambient layer every road gets (the same hints the TV
/// dresses with): trees (firs, small firs, candy-cane trees), lamp posts, lanterns, banner poles, snowmen and present piles. Only props that stand
/// on ground a kart can reach are placed here: on the verge, within its limit. The TV dresses everything beyond the drivable ground itself.
/// Every obstacle keeps clear of every road (and of the stretch near it), of gaps, elements, landmarks and other obstacles (2.4 m between
/// colliders, so a kart is never wedged). A mirrored track gets the plain track's obstacles mirrored (x negated), so the phone mirrors the list.
/// Read-only after construction (thread safe).
/// </summary>
public sealed class RallyObstacles
{
    public const float CellSize = 8f;
    /// <summary>A kart whose ground is this far below an obstacle's base still meets it (a kart in a dip beside it).</summary>
    public const float BelowReach = 1f;
    /// <summary>Free gap (m) left between two colliders so a kart never gets wedged between them.</summary>
    public const float Gap = 2.4f;

    public RallyObstacle[] Items { get; }
    /// <summary>The single presents placed with the props: loose bodies (<see cref="RallyLooseProps"/>), not colliders of this list.</summary>
    public RallyObstacle[] Presents { get; }
    private readonly Dictionary<long, int[]> _cells = new();
    private static readonly int[] None = [];
    public static readonly RallyObstacles Empty = new([]);

    public RallyObstacles(RallyObstacle[] items, RallyObstacle[]? presents = null)
    {
        Items = items;
        Presents = presents ?? [];
        var lists = new Dictionary<long, List<int>>();
        for (int i = 0; i < items.Length; i++)
        {
            var o = items[i];
            int x0 = Cell(o.X - o.R - 2f), x1 = Cell(o.X + o.R + 2f), z0 = Cell(o.Z - o.R - 2f), z1 = Cell(o.Z + o.R + 2f);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    long key = Key(cx, cz);
                    if (!lists.TryGetValue(key, out var l)) lists[key] = l = new();
                    l.Add(i);
                }
        }
        foreach (var (k, l) in lists) _cells[k] = l.ToArray();
    }

    private static int Cell(float v) => (int)MathF.Floor(v / CellSize);
    private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

    /// <summary>Indices (ascending) of the obstacles a kart centred at (x, z) may touch (its bound is under 2 m).</summary>
    public int[] Near(float x, float z) => _cells.TryGetValue(Key(Cell(x), Cell(z)), out var l) ? l : None;

    /// <summary>True when a disc of radius <paramref name="r"/> at (x, z) overlaps an obstacle collider within the given height band.</summary>
    public bool Hits(float x, float z, float r, float y0 = float.NegativeInfinity, float y1 = float.PositiveInfinity)
    {
        foreach (var o in Items)
        {
            float dx = x - o.X, dz = z - o.Z, rr = r + o.R;
            if (dx * dx + dz * dz < rr * rr && y1 >= o.Y - BelowReach && y0 <= o.Top) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the cache: one list per baked main model

    private static readonly ConditionalWeakTable<RallyTrackModel, RallyObstacles> Cache = new();

    /// <summary>The obstacles of the track a main-loop model was baked from (cached per model).</summary>
    public static RallyObstacles Of(RallyTrackModel main) => Cache.GetValue(main, Build);

    private static RallyObstacles Build(RallyTrackModel main)
    {
        RallyObstacle[] all;
        if (main.Data.Id.EndsWith("-mirror", StringComparison.Ordinal))
        {
            // the plain track's list, mirrored: identical numbers to the phone's mirrored copy of the plain list
            var plainModel = new RallyTrackModel(main.Data.Mirrored());
            var plain = Generate(plainModel).Concat(TrailSolids(plainModel)).ToArray();
            all = new RallyObstacle[plain.Length];
            for (int i = 0; i < plain.Length; i++)
            {
                var o = plain[i];
                all[i] = o with { X = -o.X, Yaw = o.Kind is RallyObstacleKind.TrailFence or RallyObstacleKind.Present ? RallyTrailProps.MirrorYaw(o.Yaw) : -o.Yaw };
            }
        }
        else all = Generate(main).Concat(TrailSolids(main)).ToArray();
        return new RallyObstacles(all.Where(o => o.Kind != RallyObstacleKind.Present).ToArray(), all.Where(o => o.Kind == RallyObstacleKind.Present).ToArray());
    }

    /// <summary>The fixed trail props on drivable ground (<see cref="RallyTrailProps"/>): a split-rail fence bay is five circles along its rails (0.3 m,
    /// 1 m apart: a kart cannot slip between them), a marker pole one circle. Reeds are soft; logs and stones are loose bodies.</summary>
    private static IEnumerable<RallyObstacle> TrailSolids(RallyTrackModel main)
    {
        foreach (var t in RallyTrailProps.Of(main))
        {
            if (!OnAnyDrivable(main, t.X, t.Y, t.Z, 2.5f)) continue;
            if (t.Kind == RallyTrailKind.Marker)
                yield return new RallyObstacle(RallyObstacleKind.TrailMarker, 0, t.X, t.Y, t.Z, 0.2f, t.Y + 1.85f * t.Scale, 1.85f * t.Scale, t.Yaw, t.Piece);
            else if (t.Kind == RallyTrailKind.Fence)
            {
                float ax = MathF.Cos(t.Yaw), az = -MathF.Sin(t.Yaw);
                for (int c = 0; c < 5; c++)
                {
                    float off = (c - 2) * 1f * t.Scale;
                    yield return new RallyObstacle(RallyObstacleKind.TrailFence, c, t.X + ax * off, t.Y, t.Z + az * off, 0.3f, t.Y + 1.22f, 1.22f, t.Yaw, t.Piece);
                }
            }
        }
    }

    // ------------------------------------------------------------------ placement

    private static readonly HashSet<string> SolidKinds = ["treeLine", "boughs", "candyCanes", "lampPosts", "lanterns", "flags", "snowmen", "giftStacks"];

    /// <summary>Kinds of dressing that are solid props: the TV leaves the spots on drivable ground to this list (it draws <see cref="Of"/> there).</summary>
    public static bool IsSolidKind(string kind) => SolidKinds.Contains(kind) || kind == "cottages";

    /// <summary>True when a spot <paramref name="lat"/> m from the centreline on side <paramref name="sgn"/> (-1 left, +1 right) at arc length
    /// <paramref name="s"/> of a piece lies on ground a kart can reach (or within <paramref name="margin"/> m of it): the verge, a shoulder or the road.</summary>
    public static bool OnDrivable(RallyTrackModel m, float s, int sgn, float lat, float margin = 1.5f)
    {
        var tp = m.Project(m.PositionAt(s, 0).X, m.PositionAt(s, 0).Z);
        var (l, r) = m.GroundExtent(tp);
        float ext = sgn < 0 ? -l : r;
        if (float.IsPositiveInfinity(ext)) ext = tp.Half + 0.8f;      // an open edge: the ground ends just past the road
        return lat <= ext + margin;
    }

    /// <summary>How far (m) beyond the ground a kart can reach the TV keeps a drawn decor prop of this dressing kind that has no collider: a kart at the
    /// edge reaches about 1 m past it, plus the prop's own drawn radius (a 3.6 m snowman is 1.3 m round, a cottage 4 m). Closer spots are the sim's
    /// solid props (<see cref="Of"/>) or stay empty, so no big drawn prop near drivable ground is a ghost (validator rule 28).</summary>
    public static float DrawClear(string kind) => kind switch
    {
        "snowmen" => 2.5f, "giftStacks" => 2.3f, "cottages" => 5.2f, "candyCanes" => 2f, _ => 1.5f,
    };

    /// <summary>True when the point lies on (or within <paramref name="margin"/> m of) ground a kart can reach on any road piece at about that height.</summary>
    public static bool OnAnyDrivable(RallyTrackModel main, float x, float y, float z, float margin = 1.5f)
    {
        foreach (var q in main.Pieces)
        {
            var tp = q.Project(x, z, -1, y);
            if (tp.Dist > MathF.Abs(tp.D) + 0.5f || MathF.Abs(q.GroundHeight(tp) - y) > 2.5f) continue;     // past the end of an open road, or another level
            if (OnDrivable(q, tp.S, tp.D < 0 ? -1 : 1, MathF.Abs(tp.D), margin)) return true;
        }
        return false;
    }

    private static int SeedOf(string id)
    {
        while (id.EndsWith("-mirror", StringComparison.Ordinal)) id = id[..^7];
        int h = 17;
        foreach (char c in id) h = unchecked(h * 31 + c);
        return h & 0x7FFFFFFF;
    }

    private static RallyDressing H(string kind, float offset, float depth, float density, float spacing = 0, string side = "both", float hMin = 0, float hMax = 0) =>
        new() { Kind = kind, Offset = offset, Depth = depth, Density = density, Spacing = spacing, Side = side, From = 0, To = 1, HeightMin = hMin, HeightMax = hMax };

    /// <summary>The ambient layer of every section (the TV's ambient hints, solid kinds only); a kind the section's data has is left to the data.</summary>
    /// <summary>Kinds a hidden trail does not get (RallyTrackScene.NotOnTrails: festive dressing belongs to the paved road).</summary>
    private static readonly HashSet<string> NotOnTrails = ["lights", "lampPosts", "flags", "bunting", "giftStacks", "candyCanes", "cottages", "crowd", "garland", "snowmen"];
    /// <summary>Free band (m) beyond a trail's edge: its logs, stones, markers and split-rail fence (up to 3.1 m out, RallyTrackScene.BuildTrailProps).</summary>
    public const float TrailClear = 3.6f;

    private static IEnumerable<RallyDressing> Ambient(RallySection sec)
    {
        var have = new HashSet<string>(sec.Dressing.Select(d => d.Kind));
        if (sec.Ceiling > 0) yield break;
        if (!have.Contains("lampPosts")) yield return H("lampPosts", 2.2f, 0.5f, 1f, 22f);
        if (!have.Contains("treeLine")) { yield return H("treeLine", 7f, 16f, 0.75f, 0, "both", 5f, 10f); yield return H("treeLine", 24f, 50f, 0.55f, 0, "both", 8f, 17f); }
        if (!have.Contains("boughs")) yield return H("boughs", 4.2f, 5f, 1f, 9f);
        if (!have.Contains("giftStacks")) yield return H("giftStacks", 3.6f, 7f, 0.55f);
        if (!have.Contains("snowmen")) yield return H("snowmen", 4f, 8f, 0.5f);
        if (!have.Contains("candyCanes")) yield return H("candyCanes", 3.8f, 6f, 0.6f);
        if (!have.Contains("flags")) yield return H("flags", 3f, 1f, 1f, 48f);
    }

    private sealed class Ctx
    {
        public RallyTrackModel Main = null!;
        public readonly List<RallyObstacle> Out = new();
        public readonly List<(float X, float Z, float R)> Zones = new();
        public readonly Dictionary<long, List<(float X, float Y, float Z, float Half, float Reach)>> Roads = new();
    }

    private static long RoadKey(float x, float z) => ((long)(int)MathF.Floor(x / 24f) << 32) ^ (uint)(int)MathF.Floor(z / 24f);

    private static RallyObstacle[] Generate(RallyTrackModel main)
    {
        var c = new Ctx { Main = main };
        foreach (var p in main.Pieces)
            for (int i = 0; i < p.Count; i++)
            {
                if (!p.HasGroundAtU(p.U[i])) continue;
                float reach = p.VergeLimit(p.SectionAt(i), p.Half[i]) + 1.2f;
                long k = RoadKey(p.X[i], p.Z[i]);
                if (!c.Roads.TryGetValue(k, out var l)) c.Roads[k] = l = new();
                l.Add((p.X[i], p.Y[i], p.Z[i], p.Half[i], reach));
            }
        LandmarkZones(c);
        int seed = SeedOf(main.Data.Id);
        foreach (var piece in main.Pieces)
        {
            var d = piece.Data;
            for (int si = 0; si < d.Sections.Length; si++)
            {
                var sec = d.Sections[si];
                if (sec.Ceiling > 0) continue;
                float sA = piece.SAtU(sec.U0), sB = piece.SAtU(si == d.Sections.Length - 1 ? d.Points.Length : sec.U1);
                if (sB < sA) sB = piece.Length;
                var all = sec.Dressing.ToList();
                all.AddRange(Ambient(sec));
                if (sec.Trail != "") all.RemoveAll(x => NotOnTrails.Contains(x.Kind));     // a hidden trail: trees only (as the TV dresses it)
                for (int di = 0; di < all.Count; di++)
                {
                    var hint = all[di];
                    if (!SolidKinds.Contains(hint.Kind)) continue;
                    float a = sA + (sB - sA) * Math.Clamp(hint.From, 0, 1), b = sA + (sB - sA) * Math.Clamp(hint.To, 0, 1);
                    // one stream per physical side, so the mirrored track (sides swapped in the data) would draw the same numbers per side
                    foreach (int sgn in hint.Side == "left" ? new[] { -1 } : hint.Side == "right" ? new[] { 1 } : new[] { -1, 1 })
                    {
                        var rng = new Random(unchecked(seed * 31 + piece.PieceIndex * 7919 + si * 131 + di * 17 + (sgn > 0 ? 7 : 0)));
                        Band(c, piece, si, sec, hint, sgn, a, b, rng);
                    }
                }
            }
        }
        // the giant Christmas tree landmark: its trunk is solid too (the TV draws it, 3.4 m at the foot)
        foreach (var l in main.Data.Landmarks)
            if (l.Kind == "christmasTree")
                c.Out.Add(new RallyObstacle(RallyObstacleKind.LandmarkTrunk, 0, l.X, l.Y - 40f, l.Z, 3.4f, l.Y + l.Height * 0.18f, l.Height, 0f, -1));
        c.Out.AddRange(CritterFixtures(main));
        // the hub posts of the blades and swinging arms (the static part; the TV and the phone draw them with the element, the arms collide in
        // JingleRally.ArmCollide)
        foreach (var piece in main.Pieces)
            foreach (var e in piece.Elements)
                if (e.Kind is RallyElementKind.SpinBlade or RallyElementKind.SwingArm)
                    c.Out.Add(new RallyObstacle(RallyObstacleKind.ElementPost, 0, e.CenterX, e.CenterY, e.CenterZ, e.PostRadius, e.CenterY + 1.65f, 1.65f, 0f, piece.PieceIndex));
        return c.Out.ToArray();
    }

    /// <summary>The fixed parts of the critters, as the critter views draw them (RallyCritterViews): the bauble gate's posts (0.45 m, up to the beam), the
    /// yeti's boulder (2 m round, 1 m high: the yeti stands on it) and the elf's pile of presents (1.2 m, 1.5 m high). Before these were drawn with no
    /// collider and a kart on the verge drove through them.</summary>
    public static IEnumerable<RallyObstacle> CritterFixtures(RallyTrackModel main)
    {
        foreach (var piece in main.Pieces)
            foreach (var e in piece.Elements)
            {
                if (e.Critter is not { } c) continue;
                RallyObstacle At(int variant, float lat, float along, float r, float height)
                {
                    var (x, z) = c.World(lat, along);
                    float y = piece.PositionAt(e.Smid + along, lat).Y;
                    return new RallyObstacle(RallyObstacleKind.CritterFixture, variant, x, y, z, r, y + height, height, 0f, piece.PieceIndex);
                }
                switch (c.Kind)
                {
                    case RallyElementKind.PendulumGate:
                        foreach (int sd in new[] { -1, 1 }) yield return At(0, sd * (c.Half + RallyCritters.GatePostOut), 0f, 0.45f, c.Oy + c.BeamHeight + 0.5f - piece.PositionAt(e.Smid, sd * (c.Half + RallyCritters.GatePostOut)).Y);
                        break;
                    case RallyElementKind.Yeti: yield return At(1, c.Side * (c.Half + RallyCritters.YetiOut), 0f, 2f, 1f); break;
                    case RallyElementKind.ElfThrower: yield return At(2, c.Side * (c.Half + RallyCritters.ElfOut + 1.6f), 1.2f, 1.2f, 1.5f); break;
                }
            }
    }

    // the TV's landmark footprints (RallyLandmarks): nothing stands inside them
    private static readonly (string Stem, float X0, float Z0, float W, float D)[] SantaPieces =
    [
        ("body", -15.71f, -15.10f, 31.47f, 27.87f), ("boots", -15.45f, -9.01f, 30.91f, 19.59f), ("chimney", -15.59f, -121.12f, 28.53f, 82.27f),
        ("sack", -15.42f, 52.85f, 30.84f, 32.36f), ("sleeve", -15.35f, 2.32f, 26.23f, 41.92f), ("wave", 10.51f, 0.24f, 15.22f, 12.58f), ("belt", -9.00f, -45.00f, 19.63f, 123.00f),
    ];

    /// <summary>The landmarks' footprints as circles (x, z, radius): nothing stands inside them, and the land beyond the verge (<see cref="RallyLand"/>) stops short of them.</summary>
    public static List<(float X, float Z, float R)> LandmarkFootprints(RallyTrackModel main)
    {
        var c = new Ctx { Main = main };
        LandmarkZones(c);
        return c.Zones;
    }

    private static void LandmarkZones(Ctx c)
    {
        var main = c.Main;
        foreach (var l in main.Data.Landmarks)
        {
            switch (l.Kind)
            {
                case "santa":
                {
                    float yaw = -l.Heading + MathF.PI, cs = MathF.Cos(yaw), sn = MathF.Sin(yaw);
                    foreach (var (_, x0, z0, w, d) in SantaPieces)
                    {
                        float r = MathF.Max(3f, MathF.Min(w, d) * 0.5f);
                        int nx = Math.Max(1, (int)MathF.Ceiling(w / (r * 1.4f))), nz = Math.Max(1, (int)MathF.Ceiling(d / (r * 1.4f)));
                        for (int i = 0; i < nx; i++)
                            for (int j = 0; j < nz; j++)
                            {
                                float lx = x0 + (i + 0.5f) * w / nx, lz = z0 + (j + 0.5f) * d / nz;
                                // Godot Basis(Up, yaw) * (lx, 0, lz)
                                c.Zones.Add((l.X + cs * lx + sn * lz, l.Z - sn * lx + cs * lz, r * 1.05f));
                            }
                    }
                    break;
                }
                case "christmasTree": c.Zones.Add((l.X, l.Z, 14f)); break;
                case "rocketSleigh": c.Zones.Add((l.X, l.Z, 13f)); break;
                case "lakeLodge": c.Zones.Add((l.X, l.Z, 12f)); break;
                case "gingerbreadVillage": c.Zones.Add((l.X, l.Z, 14f)); break;
                case "frozenWaterfall": c.Zones.Add((l.X, l.Z, 12f)); break;
                case "workshop":
                {
                    float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                    for (int i = 0; i < main.Count; i++)
                    {
                        float u = main.U[i];
                        if (u < 7f || u > 51f) continue;
                        x0 = Math.Min(x0, main.X[i]); x1 = Math.Max(x1, main.X[i]); z0 = Math.Min(z0, main.Z[i]); z1 = Math.Max(z1, main.Z[i]);
                    }
                    if (x0 > x1) break;
                    float hx = (x1 - x0) / 2 + 16f, hz = (z1 - z0) / 2 + 16f;
                    c.Zones.Add(((x0 + x1) / 2, (z0 + z1) / 2, MathF.Sqrt(hx * hx + hz * hz) * 0.95f));
                    break;
                }
            }
        }
    }

    private static float UAtS(RallyTrackModel m, float s)
    {
        s = m.WrapS(s);
        int lo = 0, hi = m.Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (m.S[mid] <= s) lo = mid; else hi = mid; }
        float span = m.S[lo + 1] - m.S[lo];
        float t = span > 1e-6f ? (s - m.S[lo]) / span : 0;
        return m.U[lo] + (m.U[lo + 1] - m.U[lo]) * Math.Clamp(t, 0, 1);
    }

    private static float Rand(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    /// <summary>One band of a hint along [a, b] of a piece on one side (the TV's stepping: by spacing, or by the area the density asks for).</summary>
    private static void Band(Ctx c, RallyTrackModel m, int si, RallySection sec, RallyDressing h, int sgn, float a, float b, Random rng)
    {
        if (b - a < 4) return;
        if ((sgn < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge) return;       // only the verge is drivable ground beyond the road
        string kind = h.Kind;
        float offset = Math.Max(h.Offset, Math.Max(h.ClearMargin, 2.5f));
        float depth = Math.Max(h.Depth, 0.5f), dens = Math.Clamp(h.Density, 0.05f, 1f), spacing = h.Spacing;
        float rate = kind switch { "treeLine" => 1f / 55f, "snowmen" => 1f / 90f, "giftStacks" => 1f / 120f, "candyCanes" => 1f / 90f, "boughs" => 1f / 30f, _ => 1f / 60f };
        float step = spacing > 0 ? spacing : Math.Max(1.2f, 1f / Math.Max(1e-3f, rate * dens * depth));
        int rows = spacing > 0 && depth > 6 ? Math.Max(1, (int)MathF.Round(depth / 7f)) : 1;
        for (float s = a + (float)rng.NextDouble() * step; s < b; s += step)
            for (int row = 0; row < rows; row++)
            {
                float ss = s + (rows > 1 ? Rand(rng, -step * 0.45f, step * 0.45f) : 0);
                if (spacing <= 0) ss += Rand(rng, -step * 0.4f, step * 0.4f);
                float dist = offset + (rows > 1 ? depth * (row + (float)rng.NextDouble() * 0.8f) / rows : spacing > 0 ? 0 : (float)rng.NextDouble() * depth);
                // the prop's own draws come first, so the stream does not depend on whether the spot is taken
                var (k, variant, height, yawRnd) = Pick(kind, h, rng);
                if (ss < a || ss > b) continue;
                Place(c, m, si, sgn, ss, dist, k, variant, height, yawRnd);
            }
    }

    private static (RallyObstacleKind Kind, int Variant, float Height, float Yaw) Pick(string kind, RallyDressing h, Random rng)
    {
        float lo(float d) => h.HeightMin > 0 ? h.HeightMin : d;
        float hi(float d) => h.HeightMax > 0 ? Math.Max(h.HeightMax, h.HeightMin) : d;
        float yaw = Rand(rng, 0, MathF.Tau);
        switch (kind)
        {
            case "treeLine":
            {
                int fam = rng.NextDouble() < 0.4 ? 0 : rng.NextDouble() < 0.6 ? 1 : 2;
                int idx = rng.Next(fam == 2 ? 4 : 5);
                return (RallyObstacleKind.Fir, fam * 8 + idx, Rand(rng, lo(8f), hi(15f)), yaw);
            }
            case "boughs": return (RallyObstacleKind.SmallFir, rng.NextDouble() < 0.5 ? 1 : 0, Rand(rng, lo(1.4f), hi(2.4f)) * 0.8f, yaw);
            case "candyCanes": return (RallyObstacleKind.CandyCane, 0, Rand(rng, lo(5f), hi(9f)), yaw);
            case "snowmen": return (RallyObstacleKind.Snowman, 0, Rand(rng, lo(2.4f), hi(3.6f)), float.NaN);
            case "giftStacks":
            {
                bool pile = rng.NextDouble() < 0.62;
                float ht = Rand(rng, lo(0.9f), hi(1.4f));
                return pile ? (RallyObstacleKind.GiftPile, 0, ht, yaw) : (RallyObstacleKind.Present, 0, MathF.Max(0.7f, ht * 0.55f), yaw);
            }
            case "lampPosts": return (RallyObstacleKind.LampPost, 0, h.HeightMin > 0 ? (h.HeightMin + Math.Max(h.HeightMax, h.HeightMin)) * 0.5f : 5.2f, float.NaN);
            case "lanterns": return (RallyObstacleKind.Lantern, 0, h.HeightMin > 0 ? h.HeightMin : 2.85f, yaw);
            default: return (RallyObstacleKind.BannerPole, 0, h.HeightMin > 0 ? (h.HeightMin + Math.Max(h.HeightMax, h.HeightMin)) * 0.5f : 6.9f, float.NaN);
        }
    }

    /// <summary>Collider radius and height of a prop of the given drawn height (measured from the art: a fir's trunk, a post, a snowman's bottom ball, a pile's footprint).</summary>
    public static (float R, float H) Collider(RallyObstacleKind k, float height) => k switch
    {
        RallyObstacleKind.Fir => (Math.Clamp(0.035f * height + 0.1f, 0.3f, 0.6f), MathF.Min(height, 4f)),
        RallyObstacleKind.SmallFir => (0.3f, height),
        RallyObstacleKind.CandyCane => (Math.Clamp(0.05f * height, 0.3f, 0.5f), MathF.Min(height, 4f)),
        RallyObstacleKind.LampPost => (0.3f, height),
        RallyObstacleKind.Lantern => (0.25f, height),
        RallyObstacleKind.BannerPole => (0.3f, MathF.Min(height, 4f)),
        RallyObstacleKind.Snowman => (0.36f * height, height),
        RallyObstacleKind.GiftPile => (0.66f * height, height),
        RallyObstacleKind.Present => (0.62f * height, height),
        _ => (3.4f, height),
    };

    private static void Place(Ctx c, RallyTrackModel m, int si, int sgn, float s, float dist, RallyObstacleKind kind, int variant, float height, float yawRnd)
    {
        float u = UAtS(m, s);
        if (!m.HasGroundAtU(u) || !m.HasGroundAtU(UAtS(m, s - 8f)) || !m.HasGroundAtU(UAtS(m, s + 8f))) return;
        var pl = m.PositionAt(s, 0);
        float half = pl.Half, lat = half + dist, lim = m.VergeLimit(si, half) + m.LandAtS(s, sgn);      // the verge and the land beyond it (RallyLand)
        var (r, ch) = Collider(kind, height);
        if (lat > lim - 0.8f - r) return;                                    // beyond the drivable verge: the TV's
        if (m.Data.Sections[si].Trail != "" && dist < TrailClear + r) return;   // a trail's own logs, stones and fences line its edge
        var p = m.PositionAt(s, sgn * lat);
        var tp = m.Project(p.X, p.Z, -1, p.Y);
        if (!m.HasGround(tp)) return;
        float y = m.GroundHeight(tp);
        if (lat > m.VergeLimit(si, half) - 0.8f - r && !OnAnyDrivable(c.Main, p.X, y, p.Z, 0f)) return;      // out on the land, near where its edge moves
        // clear of every road: the stretch near any road on the same deck, and other levels' roads (slab below, air above)
        int cx = (int)MathF.Floor(p.X / 24f), cz = (int)MathF.Floor(p.Z / 24f);
        for (int gx = -2; gx <= 2; gx++)
            for (int gz = -2; gz <= 2; gz++)
            {
                if (!c.Roads.TryGetValue(((long)(cx + gx) << 32) ^ (uint)(cz + gz), out var l)) continue;
                foreach (var q in l)
                {
                    float dx = p.X - q.X, dz = p.Z - q.Z, d2 = dx * dx + dz * dz;
                    if (MathF.Abs(q.Y - y) < 2.5f)
                    {
                        float near = MathF.Max(q.Reach - 5.5f, q.Half + 1.5f) + r;
                        if (d2 < near * near) return;
                    }
                    else if (d2 < (q.Reach + r) * (q.Reach + r) && y < q.Y + 6.5f && y + height > q.Y - 1.6f) return;
                }
            }
        foreach (var (zx, zz, zr) in c.Zones) { float dx = p.X - zx, dz = p.Z - zz; if (dx * dx + dz * dz < (zr + r) * (zr + r)) return; }
        foreach (var piece in c.Main.Pieces)
            foreach (var e in piece.Elements)
            {
                float dx = p.X - e.CenterX, dz = p.Z - e.CenterZ;
                if (dx * dx + dz * dz < 36f) return;
                // a critter's banks (RallyCritters.Footprint): the herd's queue, the snowman, the elf, the yeti, the gate's posts
                if (e.Critter is not null && dx * dx + dz * dz < 60f * 60f)
                    foreach (var (fx, fz, fr) in RallyCritters.Footprint(e.Critter)) { float ex = p.X - fx, ez = p.Z - fz; if (ex * ex + ez * ez < (fr + r) * (fr + r)) return; }
            }
        foreach (var o in c.Out) { float dx = p.X - o.X, dz = p.Z - o.Z, need = o.R + r + Gap; if (dx * dx + dz * dz < need * need && MathF.Abs(o.Y - y) < 4f) return; }
        float yaw = yawRnd;
        if (float.IsNaN(yaw))
        {
            // faces the road: local +Z toward it
            float tx = -pl.Tz * -sgn, tz = pl.Tx * -sgn;
            yaw = MathF.Atan2(tx, tz);
        }
        c.Out.Add(new RallyObstacle(kind, variant, p.X, y, p.Z, r, y + ch, height, yaw, m.PieceIndex));
    }
}
