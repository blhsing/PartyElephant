using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>A warm light source of the scenery (lamp posts, cottage windows, tunnel lamps): the atmosphere keeps the nearest few as real lights.</summary>
public readonly record struct LightSite(Vector3 Pos, Color Color, float Range, float Energy);

/// <summary>
/// The <c>dressing[]</c> hints of the track data turned into scenery. Every hint is a band along a stretch of a section, on one or both
/// sides, at an offset from the road edge, with a density or a spacing; the kind says what goes there (tree lines, string lights,
/// snow banks, lamp posts, cottages, wreaths and garlands, present piles, rocks, the ice shore, banners, crowds, snowmen, candy canes,
/// lanterns, boughs, bushes, cliff lips). Placement is deterministic (the track id is the seed), instanced (one
/// <see cref="MultiMeshInstance3D"/> per prop per 96 m cell, with a near model and a cheap far model switched by visibility range),
/// follows the terrain, and never puts anything on the road (<c>clearMargin</c>) or through another road (multi-level crossings).
/// Props that belong beside the road (lights, lamp posts, crowds, presents...) stand on the verge of a raised road instead of floating
/// above the ground far below. Models come from <see cref="RallyProps"/> (glb when present, primitive stand-in otherwise).
/// </summary>
public sealed partial class RallyTrackScene
{
    public List<LightSite> Sites { get; } = new();
    public int PropCount { get; private set; }
    public int DressingBands { get; private set; }
    private const float CellSize = 96f;
    private readonly Dictionary<(string, int, int), List<(Transform3D T, Color C)>> _inst = new();
    /// <summary>Near and line-of-sight fade of the instanced dressing (see <see cref="RallyFade"/>).</summary>
    public readonly RallyFade Fade = new();
    private readonly List<(Vector3 C, float R)> _zones = new();            // landmark footprints: nothing is planted inside
    private readonly Dictionary<long, List<(float X, float Y, float Z, float Reach)>> _roadGrid = new();
    private readonly List<(MeshInstance3D Node, string Name)> _singles = new();

    internal void AddSite(Vector3 pos, Color c, float range, float energy)
    {
        Sites.Add(new LightSite(pos, c, range, energy));
    }

    private static readonly string[] Firs = ["deco_fir_large", "deco_fir_medium", "deco_fir_small"];
    /// <summary>Variants of each fir size (the art set has two more shapes and a lit one per size).</summary>
    private static readonly string[][] FirVariants =
    [
        ["deco_fir_large", "wk_fir_large_b", "wk_fir_large_c", "wk_fir_large_lit", "deco_fir_large"],
        ["deco_fir_medium", "wk_fir_medium_b", "wk_fir_medium_c", "wk_fir_medium_lit", "deco_fir_medium"],
        ["deco_fir_small", "wk_fir_small_b", "wk_fir_small_c", "deco_fir_small"],
    ];
    private static readonly Color[] Fairy = [new("FF4B5C"), new("FFC93C"), new("46E08A"), new("5CC8FF"), new("FF8AC2"), new("FFF2C2")];

    // ------------------------------------------------------------------ every solid thing placed (a coarse 8 m grid for camera placement)

    private readonly Dictionary<(int, int), List<Vector4>> _solids = new();
    private void AddSolid(Vector3 p, float r)
    {
        var key = ((int)MathF.Floor(p.X / 8f), (int)MathF.Floor(p.Z / 8f));
        if (!_solids.TryGetValue(key, out var l)) _solids[key] = l = new();
        l.Add(new Vector4(p.X, p.Y, p.Z, r));
    }

    /// <summary>True when any placed prop, crowd member, pole or string of bunting lies within <paramref name="margin"/> m of the point (and within 5 m above or below it).</summary>
    public bool NearSolid(Vector3 p, float margin)
    {
        int cx = (int)MathF.Floor(p.X / 8f), cz = (int)MathF.Floor(p.Z / 8f), reach = (int)MathF.Ceiling((margin + 3f) / 8f);
        for (int x = cx - reach; x <= cx + reach; x++)
            for (int z = cz - reach; z <= cz + reach; z++)
                if (_solids.TryGetValue((x, z), out var l))
                    foreach (var s in l)
                    {
                        float dx = s.X - p.X, dz = s.Z - p.Z;
                        float rr = margin + s.W;
                        if (dx * dx + dz * dz < rr * rr && MathF.Abs(s.Y - p.Y) < 6f) return true;
                    }
        return false;
    }

    /// <summary>True when a lens at <paramref name="cam"/> looking at <paramref name="target"/> has no prop within <paramref name="margin"/> m of the camera or of the first <paramref name="reach"/> m of its line of sight.</summary>
    public bool LineBlocked(Vector3 cam, Vector3 target, float margin, float reach = 18f)
    {
        var d = target - cam; float len = d.Length();
        if (len < 0.1f) return NearSolid(cam, margin);
        d /= len;
        for (float t = 0; t <= Math.Min(reach, len); t += 1.5f)
        {
            var q = cam + d * t;
            if (NearSolid(q, t < 3f ? margin : margin * 0.8f)) return true;
        }
        return false;
    }

    private void Put(string prop, Vector3 pos, float yaw, float scale, Color? tint = null, float? sx = null)
    {
        if (!_inMound)
        {
            var info = RallyProps.Get(prop);
            float ph = info.Height * scale;
            if (prop != "fx_snow_mound" && ph >= 0.7f) AddSolid(pos, Math.Max(0.35f, info.Radius * scale * 0.7f));
            if (ph >= 1.4f && !_mustDraw && InRailCone(pos, info.Radius * scale)) { ConeSkipped++; return; }
            if (ph >= 1.8f) Occluders.Add((pos, info.Radius * scale, ph));
        }
        var key = (prop, (int)MathF.Floor(pos.X / CellSize), (int)MathF.Floor(pos.Z / CellSize));
        if (!_inst.TryGetValue(key, out var list)) _inst[key] = list = new();
        var basis = new Basis(Vector3.Up, yaw).Scaled(new Vector3((sx ?? 1f) * scale, scale, scale));
        list.Add((new Transform3D(basis, pos), tint ?? Colors.White));
        PropCount++;
        if (prop is "fx_snow_mound" or "deco_snowbank_long" or "deco_snowbank_corner" or "deco_snow_rock" or "deco_frozen_pond")
        {
            var li = RallyProps.Get(prop);
            LowSnow.Add((pos, Math.Max(0.3f, li.Radius * scale * 0.8f), li.Height * scale, prop));
        }
        // powder piled against the foot of upright props: a soft rounded drift, bigger for bigger props
        if (!_inMound && (!_putOnDeck || LegacyGround) && MoundProps.Contains(prop))
        {
            var p = RallyProps.Get(prop);
            float r = prop switch
            {
                "deco_lamp_post" or "deco_lantern" or "deco_banner_pole" => 0.9f,
                _ when prop.Contains("_fir_") => Math.Clamp(p.Radius * scale * 0.38f, 0.8f, 2.6f),
                _ => Math.Clamp(p.Radius * scale * 0.55f, 0.7f, 3.4f),
            };
            if (!LegacyGround) r = Math.Min(r, (_putBeyond - 0.2f) / 1.1f);        // a foot drift never reaches into the verge
            if (r < 0.45f) return;
            _inMound = true;
            Put("fx_snow_mound", pos + new Vector3(0, -0.06f, 0), yaw * 1.7f + pos.X, r, null, 1.1f);
            _inMound = false;
        }
    }

    private bool _inMound, _putOnDeck, _mustDraw;
    private float _putBeyond = 99f;
    private static readonly bool LegacyGround = Args.Has("rally-ground-old");

    /// <summary>Snow-coloured low props (mounds, banks, snow rocks, ponds): footprint radius and height, for the ground diagnostic.</summary>
    public readonly List<(Vector3 Pos, float R, float H, string Name)> LowSnow = new();

    /// <summary>The highest top of a low snow prop whose footprint overlaps a disc of radius <paramref name="r"/> at the position (NaN when none).</summary>
    public float LowSnowTop(Vector3 p, float r, out string name)
    {
        float top = float.NaN; name = "";
        foreach (var (q, qr, qh, n) in LowSnow)
        {
            float dx = p.X - q.X, dz = p.Z - q.Z, rr = qr + r;
            if (dx * dx + dz * dz > rr * rr || MathF.Abs(q.Y - p.Y) > 1.5f) continue;       // props on another level (a road above or below) do not count
            float t = q.Y + qh;
            if (float.IsNaN(top) || t > top) { top = t; name = n; }
        }
        return top;
    }

    /// <summary>An art prop with a full transform (tunnel garland segments, bows, wall lanterns): instanced like the rest, but no camera solid and no snow mound.</summary>
    internal void PutRaw(string prop, Transform3D t)
    {
        var key = (prop, (int)MathF.Floor(t.Origin.X / CellSize), (int)MathF.Floor(t.Origin.Z / CellSize));
        if (!_inst.TryGetValue(key, out var list)) _inst[key] = list = new();
        list.Add((t, Colors.White));
        PropCount++;
    }

    private static readonly HashSet<string> MoundProps = ["deco_fir_large", "deco_fir_medium", "deco_fir_small", "wk_fir_large_b", "wk_fir_large_c", "wk_fir_large_lit", "wk_fir_medium_b", "wk_fir_medium_c", "wk_fir_medium_lit", "wk_fir_small_b", "wk_fir_small_c", "deco_lamp_post", "deco_lantern", "deco_cottage_lit", "prop_cottage", "deco_present_pile", "prop_present", "prop_snowman", "deco_banner_pole", "prop_candy_cane_tree", "deco_snow_rock"];

    // ------------------------------------------------------------------ road index (for "is another road in the way")

    private void IndexRoads()
    {
        foreach (var piece in Model.Pieces)
            for (int i = 0; i < piece.Count; i++)
            {
                if (!piece.HasGroundAtU(piece.U[i])) continue;
                int sec = piece.SectionAt(i);
                float reach = piece.VergeLimit(sec, piece.Half[i]) + 1.2f;
                long k = ((long)(int)MathF.Floor(piece.X[i] / 24f) << 32) ^ (uint)(int)MathF.Floor(piece.Z[i] / 24f);
                if (!_roadGrid.TryGetValue(k, out var l)) _roadGrid[k] = l = new();
                l.Add((piece.X[i], piece.Y[i], piece.Z[i], reach));
            }
    }

    /// <summary>True when a prop of this radius and height standing at (x, yBase, z) would be on a road (any piece) or inside a landmark.</summary>
    private bool Blocked(float x, float z, float yBase, float height, float radius, bool skipSameDeck, float deckY)
    {
        if (Terrain.InPit(x, z, 0)) return true;
        foreach (var (c, r) in _zones) { float dx = x - c.X, dz = z - c.Z; if (dx * dx + dz * dz < (r + radius) * (r + radius) && yBase < c.Y + 90) return true; }
        if (Obstacles.Hits(x, z, radius * 0.6f + 0.4f, yBase, yBase + height)) return true;      // the sim's solid props stand there
        int cx = (int)MathF.Floor(x / 24f), cz = (int)MathF.Floor(z / 24f);
        for (int gx = -2; gx <= 2; gx++)
            for (int gz = -2; gz <= 2; gz++)
            {
                if (!_roadGrid.TryGetValue(((long)(cx + gx) << 32) ^ (uint)(cz + gz), out var l)) continue;
                foreach (var s in l)
                {
                    float dx = x - s.X, dz = z - s.Z;
                    float need = s.Reach + radius;
                    if (dx * dx + dz * dz > need * need) continue;
                    if (skipSameDeck && Math.Abs(s.Y - deckY) < 2.5f) { if (dx * dx + dz * dz < (s.Reach - 5.5f) * (s.Reach - 5.5f)) return true; continue; }
                    // another level: in the way only when the vertical ranges meet (the road has 1.3 m of slab below and 6 m of air above)
                    if (yBase < s.Y + 6.5f && yBase + height > s.Y - 1.6f) return true;
                }
            }
        return false;
    }

    // ------------------------------------------------------------------ the main loop

    private static readonly HashSet<string> Roadside = ["lights", "lampPosts", "crowd", "flags", "bunting", "garland", "boughs", "giftStacks", "candyCanes", "snowmen", "snowBank", "lanterns", "cliffLip"];

    private static string? SurfaceArtName(RallySurface s) => s switch
    {
        RallySurface.Icing => "wk_surface_icing", RallySurface.Jelly => "wk_surface_jelly", RallySurface.Mud => "wk_surface_mud",
        RallySurface.Oil => "wk_surface_oil", RallySurface.Slush => "wk_surface_slush", _ => null,
    };

    /// <summary>Laid-on 8 x 8 m patches of the art set (icing, jelly, mud, oil, slush) over every surface zone and section of that kind, in lane-wide tiles.</summary>
    private void PlaceSurfaceArt(RallyTrackModel piece)
    {
        var d = piece.Data;
        var spans = new List<(float U0, float U1, float L0, float L1, string Art)>();
        foreach (var z in d.SurfaceZones) if (SurfaceArtName(z.Surface) is { } an) spans.Add((z.U0, z.U1, z.LatMin, z.LatMax, an));
        for (int si = 0; si < d.Sections.Length; si++)
        {
            var sec = d.Sections[si];
            if (SurfaceArtName(sec.Surface) is { } an) spans.Add((sec.U0, si == d.Sections.Length - 1 ? d.Points.Length : sec.U1, -1f, 1f, an));
        }
        int tiles = 0;
        foreach (var (u0, u1, l0, l1, art) in spans)
        {
            float sA = piece.SAtU(u0), sB = piece.SAtU(Math.Min(u1, d.Points.Length));
            if (sB < sA) sB = piece.Length;
            for (float s = sA + 4f; s < sB - 1f && tiles < 900; s += 8f)
            {
                if (!piece.HasGroundAtU(UAtS(piece, s))) continue;
                var pl = piece.PositionAt(s, 0);
                float half = pl.Half, width = (l1 - l0) * half;
                if (width < 1f) continue;
                int across = Math.Max(1, (int)MathF.Ceiling(width / 8f));
                float tileW = width / across, yaw = MathF.Atan2(pl.Tx, pl.Tz);
                for (int j = 0; j < across; j++)
                {
                    var q = piece.PositionAt(s, l0 * half + (j + 0.5f) * tileW);
                    Put(art, new Vector3(q.X, q.Y + 0.045f, q.Z), yaw, 1f, null, tileW / 8f);
                    tiles++;
                }
            }
        }
        if (tiles > 0) Log.Info("rally", $"surface art: {tiles} patch tiles");
    }

    private void BuildDressing()
    {
        IndexRoads();
        foreach (var piece in Model.Pieces)
        {
            PlaceSurfaceArt(piece);
            var d = piece.Data;
            for (int si = 0; si < d.Sections.Length; si++)
            {
                var sec = d.Sections[si];
                float sA = piece.SAtU(sec.U0), sB = piece.SAtU(si == d.Sections.Length - 1 ? d.Points.Length : sec.U1);
                if (sB < sA) sB = piece.Length;
                // the generic festive layer: every road gets lamp posts with string lights, rows of firs, forest clumps beyond, cottages, presents,
                // snowmen, candy canes and bushes, whatever the track data hints (kinds a section already hints are left to the data)
                var all = sec.Dressing.ToList();
                all.AddRange(Ambient(sec, si));
                for (int di = 0; di < all.Count; di++)
                {
                    var hint = all[di];
                    int seed = unchecked(Seed * 31 + piece.PieceIndex * 7919 + si * 131 + di * 17);
                    var rng = new Random(seed);
                    float a = sA + (sB - sA) * Math.Clamp(hint.From, 0, 1), b = sA + (sB - sA) * Math.Clamp(hint.To, 0, 1);
                    foreach (int sgn in hint.Side == "left" ? new[] { -1 } : hint.Side == "right" ? new[] { 1 } : new[] { -1, 1 })
                    {
                        DressBand(piece, si, sec, hint, sgn, a, b, rng);
                        DressingBands++;
                    }
                }
            }
        }
        PlaceObstacles();
        FlushInstances();
    }

    private static RallyDressing H(string kind, float offset, float depth, float density, float spacing = 0, string side = "both", float from = 0, float to = 1, float hMin = 0, float hMax = 0) =>
        new() { Kind = kind, Offset = offset, Depth = depth, Density = density, Spacing = spacing, Side = side, From = from, To = to, HeightMin = hMin, HeightMax = hMax };

    /// <summary>Hints added to every section so that no view of the road shows bare snow; skips a kind the section's own data already has.</summary>
    private IEnumerable<RallyDressing> Ambient(RallySection sec, int si)
    {
        var have = new HashSet<string>(sec.Dressing.Select(d => d.Kind));
        if (sec.Ceiling > 0) yield break;                        // tunnels dress their own inside
        if (!have.Contains("lampPosts")) yield return H("lampPosts", 2.2f, 0.5f, 1f, 22f);
        if (!have.Contains("lights")) yield return H("lights", 2.6f, 0.5f, 1f, 11f, "both", 0, 1, 3.6f, 4.2f);
        if (!have.Contains("treeLine"))
        {
            yield return H("treeLine", 7f, 16f, 0.75f, 0, "both", 0, 1, 5f, 10f);          // the near rows, varied sizes
            yield return H("treeLine", 24f, 50f, 0.55f, 0, "both", 0, 1, 8f, 17f);         // the forest behind
        }
        if (!have.Contains("boughs")) yield return H("boughs", 4.2f, 5f, 1f, 9f);
        if (!have.Contains("cottages")) yield return H("cottages", 11f, 14f, 0.28f);
        if (!have.Contains("giftStacks")) yield return H("giftStacks", 3.6f, 7f, 0.55f);
        if (!have.Contains("snowmen")) yield return H("snowmen", 4f, 8f, 0.5f);
        if (!have.Contains("candyCanes")) yield return H("candyCanes", 3.8f, 6f, 0.6f);
        if (!have.Contains("bushes")) yield return H("bushes", 3.2f, 6f, 0.7f);
        if (!have.Contains("rocks")) yield return H("rocks", 9f, 30f, 0.4f);
        if (!have.Contains("flags")) yield return H("flags", 3f, 1f, 1f, 48f);
        if (!have.Contains("crowd") && si == 0) yield return H("crowd", 3.2f, 4f, 0.8f, 0, "both", 0, 0.45f);
    }

    private float Rand(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    /// <summary>One band: a prop kind along [a, b] of a road piece on one side.</summary>
    private void DressBand(RallyTrackModel m, int si, RallySection sec, RallyDressing h, int sgn, float a, float b, Random rng)
    {
        string kind = h.Kind;
        float len = b - a;
        if (len < 4) return;
        if (kind is "frozenWaterfall" or "iceCaveMouth" or "trestleBridge" or "stoneArchBridge") { PlaceFeature(m, si, h, kind, sgn, a, b, rng); return; }
        bool roadside = Roadside.Contains(kind);
        bool low = kind is "snowBank" or "bushes" or "rocks" or "iceShore" or "cliffLip";
        float margin = low ? Math.Min(h.ClearMargin, 1.2f) : Math.Max(h.ClearMargin, 2.5f);
        float offset = Math.Max(h.Offset, margin);
        float depth = Math.Max(h.Depth, 0.5f);
        float dens = Math.Clamp(h.Density, 0.05f, 1f);
        float hMin = h.HeightMin, hMax = Math.Max(h.HeightMax, h.HeightMin);
        float spacing = h.Spacing;

        // stepping along the road: by spacing when given, otherwise by the area the density asks for
        float rate = kind switch
        {
            "treeLine" => 1f / 55f, "crowd" => 1f / 1.5f, "rocks" => 1f / 120f, "bushes" => 1f / 12f, "cottages" => 1f / 260f, "snowmen" => 1f / 90f,
            "giftStacks" => 1f / 120f, "candyCanes" => 1f / 90f, "snowBank" => 1f / 40f, "iceShore" => 1f / 150f, "cliffLip" => 1f / 30f, "boughs" => 1f / 30f, _ => 1f / 60f,
        };
        float step = spacing > 0 ? spacing : Math.Max(1.2f, 1f / Math.Max(1e-3f, rate * dens * depth));
        if (kind == "crowd") step = 1.0f / Math.Max(0.1f, dens);
        int rows = spacing > 0 && depth > 6 ? Math.Max(1, (int)MathF.Round(depth / 7f)) : 1;
        if (kind == "crowd") rows = Math.Max(1, (int)MathF.Round(depth / 1.3f));
        if (spacing <= 0 && kind != "crowd") rows = 1;

        for (float s = a + (float)rng.NextDouble() * step; s < b; s += step)
        {
            int rowCount = rows;
            for (int row = 0; row < rowCount; row++)
            {
                float ss = s + (rowCount > 1 ? Rand(rng, -step * 0.45f, step * 0.45f) : 0);
                if (spacing <= 0 && kind != "crowd") ss += Rand(rng, -step * 0.4f, step * 0.4f);
                if (ss < a || ss > b) continue;
                float u = UAtS(m, ss);
                if (!m.HasGroundAtU(u)) continue;
                float dist = offset + (rowCount > 1 ? depth * (row + (float)rng.NextDouble() * 0.8f) / rowCount : (spacing > 0 ? 0 : (float)rng.NextDouble() * depth));
                if (kind == "crowd") dist = offset + (row + (float)rng.NextDouble()) * 1.3f;
                Place(m, si, sec, h, kind, sgn, ss, dist, roadside, low, hMin, hMax, spacing, rng, row);
            }
        }
    }

    /// <summary>One-off art pieces of a section: a waterfall beside the road, a cave mouth, a timber trestle or a stone arch under the road (placed once, from the first side).</summary>
    private void PlaceFeature(RallyTrackModel m, int si, RallyDressing h, string kind, int sgn, float a, float b, Random rng)
    {
        bool first = h.Side != "both" || sgn == -1;
        if (!first) return;
        switch (kind)
        {
            case "frozenWaterfall":
            {
                float s = a + (b - a) * 0.5f;
                if (!m.HasGroundAtU(UAtS(m, s))) return;
                if (!Spot(m, si, s, sgn, Math.Max(h.Offset, 10f) + 6f, false, out var pos, out float tx, out float tz, out _, out _, out _)) return;
                var toRoad = new Vector3(tz * sgn, 0, -tx * sgn);
                var p = RallyProps.Get("wk_frozen_waterfall");
                Put("wk_frozen_waterfall", pos, MathF.Atan2(toRoad.X, toRoad.Z), 1.15f);
                _zones.Add((pos, Math.Max(p.Size.X, p.Size.Z) * 0.55f));
                break;
            }
            case "iceCaveMouth":
            {
                var pl = m.PositionAt(a, 0);
                var p = RallyProps.Get("wk_ice_cave_mouth");
                Put("wk_ice_cave_mouth", new Vector3(pl.X, pl.Y, pl.Z), MathF.Atan2(pl.Tx, pl.Tz), 1f, null, Math.Clamp(pl.Half * 2f / Math.Max(1f, p.Size.X * 0.55f), 0.8f, 1.5f));
                break;
            }
            case "trestleBridge":
            case "stoneArchBridge":
            {
                float s = (a + b) * 0.5f;
                var pl = m.PositionAt(s, 0);
                string name = kind == "trestleBridge" ? "wk_trestle_bridge" : "wk_stone_arch_bridge";
                var p = RallyProps.Get(name);
                Put(name, new Vector3(pl.X, pl.Y - 0.12f, pl.Z), MathF.Atan2(pl.Tx, pl.Tz), 1f, null, Math.Clamp(pl.Half * 2f / 12f, 0.9f, 1.4f));
                _bridgeSpans.Add((m.PieceIndex, a, b));
                break;
            }
        }
    }

    /// <summary>Position and orientation of a spot beside the road: <paramref name="dist"/> metres beyond the road edge.</summary>
    private bool Spot(RallyTrackModel m, int si, float s, int sgn, float dist, bool roadside, out Vector3 pos, out float tx, out float tz, out bool onDeck, out float roadY, out float half)
    {
        var pl = m.PositionAt(s, 0);
        tx = pl.Tx; tz = pl.Tz; half = pl.Half; roadY = pl.Y;
        float lim = m.VergeLimit(si, half);
        float lat = half + dist;
        var p = m.PositionAt(s, sgn * lat);
        pos = new Vector3(p.X, p.Y, p.Z);
        onDeck = lat <= lim - 0.5f;
        if (!onDeck)
        {
            float th = Terrain.Height(p.X, p.Z);
            if (roadside && roadY - th > 2.2f)
            {
                lat = Math.Max(half + 1.4f, lim - 1.3f - (dist % 2.3f) * 0.2f);
                p = m.PositionAt(s, sgn * lat);
                pos = new Vector3(p.X, p.Y, p.Z);
                onDeck = true;
            }
            else pos = new Vector3(p.X, th, p.Z);
        }
        return true;
    }

    private void Place(RallyTrackModel m, int si, RallySection sec, RallyDressing h, string kind, int sgn, float s, float dist, bool roadside, bool low, float hMin, float hMax, float spacing, Random rng, int row)
    {
        if (!Spot(m, si, s, sgn, dist, roadside, out var pos, out float tx, out float tz, out bool onDeck, out float roadY, out float half)) return;
        float yawAlong = MathF.Atan2(-tz, tx);                         // local +X along the road
        var toRoad = new Vector3(-tz * -sgn, 0, tx * -sgn);            // unit vector from the prop to the road (the right normal is (-tz, tx))
        float yawFace = MathF.Atan2(toRoad.X, toRoad.Z);               // local +Z toward the road
        float yawRnd = Rand(rng, 0, Mathf.Tau);
        _putOnDeck = onDeck;
        _putBeyond = onDeck ? -1f : half + dist - m.VergeLimit(si, half);      // how far the spot is past the end of the drivable verge
        // solid props on ground a kart can reach are the sim's (RallyObstacles, drawn by PlaceObstacles): leave those spots to it
        if (RallyObstacles.IsSolidKind(kind))
        {
            if (RallyObstacles.OnAnyDrivable(Model, pos.X, pos.Y, pos.Z)) return;
        }
        // snow-coloured low shapes (banks, rocks, ponds, lips) never lie on the drivable ground: a kart would plough through them
        if (onDeck && !LegacyGround && kind is "snowBank" or "rocks" or "iceShore" or "cliffLip") return;

        float ScaleFor(RallyProp p, float defMin, float defMax)
        {
            float lo = hMin > 0 ? hMin : defMin, hi = hMax > 0 ? hMax : defMax;
            return Math.Max(0.2f, Rand(rng, lo, hi) / Math.Max(0.3f, p.Height));
        }
        bool Free(RallyProp p, float scale, float? yb = null)
        {
            float r = p.Radius * scale * 0.8f;
            return !Blocked(pos.X, pos.Z, yb ?? pos.Y, p.Height * scale, r, onDeck, roadY);
        }
        Color Var(float amp = 0.12f) { float v = 1f - Rand(rng, 0, amp * 2f); return new Color(v, v * Rand(rng, 0.98f, 1f), v * Rand(rng, 0.97f, 1f)); }

        switch (kind)
        {
            case "treeLine":
            {
                var fam = FirVariants[rng.NextDouble() < 0.4 ? 0 : rng.NextDouble() < 0.6 ? 1 : 2];
                string name = fam[rng.Next(fam.Length)];
                var p = RallyProps.Get(name);
                float sc = ScaleFor(p, 8f, 15f);
                if (!Free(p, sc)) return;
                Put(name, pos, yawRnd, sc, Var(0.15f));
                break;
            }
            case "boughs":
            {
                var p = RallyProps.Get("deco_fir_small");
                float sc = ScaleFor(p, 1.4f, 2.4f) * 0.8f;
                if (!Free(p, sc)) return;
                Put("deco_fir_small", pos, yawRnd, sc, Var(0.12f));
                if (rng.NextDouble() < 0.5 && RallyProps.Get("deco_wreath_big") is { } w) Put("deco_wreath_big", pos + new Vector3(0, 0, 0), yawFace, Rand(rng, 0.7f, 1.1f));
                break;
            }
            case "lampPosts":
            {
                var p = RallyProps.Get("deco_lamp_post");
                float sc = hMin > 0 ? (hMin + hMax) * 0.5f / Math.Max(0.3f, p.Height) : 1.15f;
                if (!Free(p, sc)) return;
                Put("deco_lamp_post", pos, yawFace, sc);
                if (row == 0 && (int)(s / Math.Max(1, spacing)) % 2 == 0) AddSite(pos + new Vector3(0, 4.4f * sc, 0), new Color("FFD28A"), 16f, 1.6f);
                M(Layer.Glow, pos).Sphere(0.34f * sc, pos + new Vector3(0, 4.35f * sc, 0), new Color("FFE7B0"), null, 8);
                break;
            }
            case "lanterns":
            {
                var p = RallyProps.Get("deco_lantern");
                float sc = hMin > 0 ? hMin / Math.Max(0.3f, p.Height) : 1.4f;
                if (!Free(p, sc)) return;
                Put("deco_lantern", pos, yawRnd, sc);
                var gp = pos + new Vector3(0, p.Height * sc * 0.82f, 0);
                if (!p.FromGlb) M(Layer.Twinkle, pos).Sphere(0.26f, gp, new Color("FFB74D"), null, 8);   // the glb lantern has its own glowing panes
                if ((int)(s / Math.Max(1, spacing)) % 3 == 0) AddSite(gp, new Color("FFB35C"), 11f, 1.1f);
                break;
            }
            case "cottages":
            {
                string name = rng.NextDouble() < 0.7 ? "deco_cottage_lit" : "prop_cottage";
                var p = RallyProps.Get(name);
                float sc = ScaleFor(p, 1.0f, 1.5f);
                if (!Free(p, sc)) return;
                Put(name, pos, yawFace, sc, Var(0.06f));
                AddSite(pos + new Vector3(0, 2.2f * sc, 0) + toRoad * 2.5f * sc, new Color("FFC27A"), 15f, 1.8f);
                break;
            }
            case "giftStacks":
            {
                string name = rng.NextDouble() < 0.62 ? "deco_present_pile" : "prop_present";
                var p = RallyProps.Get(name);
                float sc = ScaleFor(p, 0.9f, 1.4f) * (name == "prop_present" ? 0.55f : 1f);
                if (!Free(p, sc)) return;
                Put(name, pos, yawRnd, sc, Var(0.08f));
                break;
            }
            case "candyCanes":
            {
                var p = RallyProps.Get("prop_candy_cane_tree");
                float sc = ScaleFor(p, 5f, 9f);
                if (!Free(p, sc)) return;
                Put("prop_candy_cane_tree", pos, yawRnd, sc, Var(0.05f));
                break;
            }
            case "snowmen":
            {
                var p = RallyProps.Get("prop_snowman");
                float sc = ScaleFor(p, 2.4f, 3.6f);
                if (!Free(p, sc)) return;
                Put("prop_snowman", pos, yawFace, sc);
                break;
            }
            case "rocks":
            {
                var p = RallyProps.Get("deco_snow_rock");
                float sc = ScaleFor(p, 1.4f, 4.5f);
                if (!Free(p, sc)) return;
                Put("deco_snow_rock", pos - new Vector3(0, 0.15f * sc, 0), yawRnd, sc, Var(0.2f), Rand(rng, 0.8f, 1.5f));
                break;
            }
            case "snowBank":
            {
                var p = RallyProps.Get(rng.NextDouble() < 0.12 ? "deco_snowbank_corner" : "deco_snowbank_long");
                float sc = hMax > 0 ? Rand(rng, hMin > 0 ? hMin : 0.4f, hMax) / Math.Max(0.3f, p.Height) : Rand(rng, 0.8f, 1.6f);
                if (!Free(p, sc * 0.6f)) return;
                Put(p.Name, pos - new Vector3(0, 0.1f, 0), yawAlong + (rng.NextDouble() < 0.5 ? 0 : Mathf.Pi) + Rand(rng, -0.25f, 0.25f), sc, Var(0.04f));
                break;
            }
            case "cliffFace":
            {
                // a wall of rock facing the road: 16 m wide pieces, the base on the ground, scaled to the height the hint asks for
                var p = RallyProps.Get(rng.NextDouble() < 0.18 ? "wk_cliff_face_corner" : "wk_cliff_face");
                float sc = hMax > 0 ? Rand(rng, hMin > 0 ? hMin : hMax * 0.8f, hMax) / Math.Max(0.3f, p.Height) : Rand(rng, 0.9f, 1.6f);
                if (!Free(p, sc * 0.35f)) return;
                Put(p.Name, pos - new Vector3(0, 0.4f, 0), yawFace, sc, Var(0.05f), 1.02f);
                break;
            }
            case "cliffLip":
            {
                // a rim of snow and rock along the road edge before a drop; low enough to drive past
                bool bank = rng.NextDouble() < 0.7;
                var p = RallyProps.Get(bank ? "deco_snowbank_long" : "deco_snow_rock");
                float sc = bank ? Rand(rng, 0.9f, 1.5f) : Rand(rng, 0.9f, 1.8f);
                if (!Free(p, sc * 0.5f)) return;
                Put(p.Name, pos, yawAlong + Rand(rng, -0.2f, 0.2f), sc, Var(0.05f));
                break;
            }
            case "iceShore":
            {
                float r = (float)rng.NextDouble();
                string name = r < 0.45 ? "deco_frozen_pond" : r < 0.7 ? "deco_ice_sculpture" : r < 0.88 ? "deco_snowbank_long" : "deco_snow_rock";
                var p = RallyProps.Get(name);
                float sc = name == "deco_frozen_pond" ? Rand(rng, 1.4f, 2.8f) : Rand(rng, 0.9f, 1.8f);
                if (!Free(p, sc * 0.5f)) return;
                float lift = name == "deco_frozen_pond" ? 0.04f : 0f;
                Put(name, pos + new Vector3(0, lift, 0), yawRnd, sc, Var(0.05f));
                break;
            }
            case "bushes":
            {
                // a spreading evergreen shrub: the textured small fir squashed wide and low
                string shrub = rng.NextDouble() < 0.5 ? "wk_fir_small_b" : "wk_fir_small_c";
                var p = RallyProps.Get(shrub);
                float sc = Rand(rng, 0.38f, 0.62f);
                if (!Free(p, sc * 1.2f)) return;
                Put(shrub, pos, yawRnd, sc, Var(0.15f), Rand(rng, 1.9f, 2.5f));
                break;
            }
            case "crowd":
            {
                // the art set has six spectators in their own colours (parka, knit hat, scarf, mittens): pick one, only a slight shade per
                // instance; the stand-in primitive still takes a party colour
                string who = RallyProps.CrowdVariants[rng.Next(RallyProps.CrowdVariants.Length)];
                var p = RallyProps.Get(who);
                if (!p.FromGlb) { who = "crowd_person"; p = RallyProps.Get(who); }
                float sc = Rand(rng, 0.85f, 1.15f);
                var tint = p.FromGlb ? Var(0.08f) : Mg.Lin(Mg.Party[rng.Next(Mg.Party.Length)].Lightened(0.05f));
                if (!Free(p, sc)) return;
                Put(who, pos + new Vector3(Rand(rng, -0.25f, 0.25f), 0, Rand(rng, -0.25f, 0.25f)), yawFace + Rand(rng, -0.4f, 0.4f), sc, tint);
                break;
            }
            case "flags":
            {
                var p = RallyProps.Get("deco_banner_pole");
                float sc = hMin > 0 ? (hMin + hMax) * 0.5f / Math.Max(0.3f, p.Height) : 0.8f;
                if (!Free(p, sc * 0.4f)) return;
                Put("deco_banner_pole", pos, yawFace, sc);
                break;
            }
            case "garland":
            {
                var p = RallyProps.Get("deco_garland_lights");
                float sx = spacing > 0 ? Math.Clamp(spacing / Math.Max(2f, p.Size.X), 0.7f, 1.5f) : 1f;
                if (!Free(p, 0.6f)) return;
                Put("deco_garland_lights", pos, yawAlong, 1f, null, sx);
                break;
            }
            case "bunting":
            case "lights":
                StringBetween(m, si, kind, sgn, s, dist, roadside, spacing > 0 ? spacing : 8f, hMin > 0 ? hMin : 3.2f, hMax > 0 ? hMax : 3.6f, rng);
                break;
        }
    }

    // ------------------------------------------------------------------ the sim's solid props

    /// <summary>The sim's solid roadside props (Core <see cref="RallyObstacles"/>): drawn exactly where their colliders are.</summary>
    public RallyObstacles Obstacles => _obstacles ??= RallyObstacles.Of(Model);
    private RallyObstacles? _obstacles;
    public int ObstaclesDrawn { get; private set; }

    /// <summary>Draws every <see cref="Obstacles"/> item with the model its kind and variant name, scaled to its height (the colliders were measured
    /// from these models: a fir's trunk, a post, a snowman's bottom ball, a pile's footprint). Never skipped for a camera rail: the kart hits it.</summary>
    private void PlaceObstacles()
    {
        var items = Obstacles.Items;
        _mustDraw = true; _putOnDeck = true; _putBeyond = -1f;
        for (int i = 0; i < items.Length; i++)
        {
            var o = items[i];
            var pos = new Vector3(o.X, o.Y, o.Z);
            var rng = new Random(unchecked(Seed * 17 + i * 7919));
            Color Var(float amp) { float v = 1f - Rand(rng, 0, amp * 2f); return new Color(v, v * Rand(rng, 0.98f, 1f), v * Rand(rng, 0.97f, 1f)); }
            float Sc(string name) => o.Height / Math.Max(0.3f, RallyProps.Get(name).Height);
            switch (o.Kind)
            {
                case RallyObstacleKind.Fir:
                {
                    var fam = FirVariants[Math.Clamp(o.Variant / 8, 0, 2)];
                    string name = fam[Math.Clamp(o.Variant % 8, 0, fam.Length - 1)];
                    Put(name, pos, o.Yaw, Sc(name), Var(0.15f));
                    break;
                }
                case RallyObstacleKind.SmallFir:
                    Put("deco_fir_small", pos, o.Yaw, Sc("deco_fir_small"), Var(0.12f));
                    if (o.Variant == 1) Put("deco_wreath_big", pos, o.Yaw, Rand(rng, 0.7f, 1.1f));
                    break;
                case RallyObstacleKind.CandyCane: Put("prop_candy_cane_tree", pos, o.Yaw, Sc("prop_candy_cane_tree"), Var(0.05f)); break;
                case RallyObstacleKind.LampPost:
                {
                    float sc = Sc("deco_lamp_post");
                    Put("deco_lamp_post", pos, o.Yaw, sc);
                    if (i % 2 == 0) AddSite(pos + new Vector3(0, 4.4f * sc, 0), new Color("FFD28A"), 16f, 1.6f);
                    M(Layer.Glow, pos).Sphere(0.34f * sc, pos + new Vector3(0, 4.35f * sc, 0), new Color("FFE7B0"), null, 8);
                    break;
                }
                case RallyObstacleKind.Lantern:
                {
                    var p = RallyProps.Get("deco_lantern");
                    float sc = Sc("deco_lantern");
                    Put("deco_lantern", pos, o.Yaw, sc);
                    var gp = pos + new Vector3(0, p.Height * sc * 0.82f, 0);
                    if (!p.FromGlb) M(Layer.Twinkle, pos).Sphere(0.26f, gp, new Color("FFB74D"), null, 8);
                    if (i % 3 == 0) AddSite(gp, new Color("FFB35C"), 11f, 1.1f);
                    break;
                }
                case RallyObstacleKind.BannerPole: Put("deco_banner_pole", pos, o.Yaw, Sc("deco_banner_pole")); break;
                case RallyObstacleKind.Snowman: Put("prop_snowman", pos, o.Yaw, Sc("prop_snowman")); break;
                case RallyObstacleKind.GiftPile: Put("deco_present_pile", pos, o.Yaw, Sc("deco_present_pile"), Var(0.08f)); break;
                case RallyObstacleKind.Present: Put("prop_present", pos, o.Yaw, Sc("prop_present"), Var(0.08f)); break;
                default: continue;                    // a landmark's trunk: the landmark draws it
            }
            ObstaclesDrawn++;
        }
        _mustDraw = false;
        Log.Info("rally", $"solid props: {ObstaclesDrawn} drawn of {items.Length} (sim colliders)");
    }

    // ------------------------------------------------------------------ string lights and bunting between poles

    private void StringBetween(RallyTrackModel m, int si, string kind, int sgn, float s, float dist, bool roadside, float span, float h0, float h1, Random rng)
    {
        if (!Spot(m, si, s, sgn, dist, roadside, out var a, out _, out _, out bool onA, out float ry, out _)) return;
        if (!Spot(m, si, s + span, sgn, dist, roadside, out var b, out _, out _, out bool onB, out _, out _)) return;
        float u0 = UAtS(m, s), u1 = UAtS(m, s + span);
        if (!m.HasGroundAtU(u0) || !m.HasGroundAtU(u1) || Math.Abs(a.Y - b.Y) > 3f) return;
        if (Blocked(a.X, a.Z, a.Y, h1, 0.4f, onA, ry) || Blocked(b.X, b.Z, b.Y, h1, 0.4f, onB, ry)) return;
        var up = Vector3.Up;
        float top = Rand(rng, h0, h1);
        var decor = M(Layer.Decor, a);
        foreach (var p in new[] { a, b }) AddSolid(p, 0.3f);
        for (float st = 0.15f; st < 0.9f; st += 0.15f) { var q = a.Lerp(b, st); AddSolid(new Vector3(q.X, Mathf.Lerp(a.Y, b.Y, st), q.Z), 0.5f); }
        // two slim poles with a bauble on top (the pole at the end of the previous span is the same)
        foreach (var p in new[] { a, b })
            decor.Cyl(0.05f, 0.08f, top, p + up * (top / 2), Mg.WoodDark, 5).Sphere(0.16f, p + up * top, Mg.Gold, null, 6);
        // the string: a catenary sagging 0.7 m, bulbs every 0.65 m (kind lights) or pennants (kind bunting)
        int n = Math.Max(4, (int)(span / 0.65f));
        Vector3 Pt(float t) { var q = a.Lerp(b, t); q.Y = Mathf.Lerp(a.Y, b.Y, t) + top - 0.7f * 4f * t * (1 - t); return q; }
        var wire = M(Layer.Decor, a);
        var bulbs = M(Layer.Twinkle, a);
        for (int k = 0; k < n; k++)
        {
            var p0 = Pt(k / (float)n); var p1 = Pt((k + 1) / (float)n);
            var mid = (p0 + p1) / 2; var d = p1 - p0; float len = d.Length();
            if (len < 0.01f) continue;
            var z = d / len; var x = z.Cross(up).Normalized(); var y = z.Cross(x);
            wire.Add(new BoxMesh { Size = new Vector3(0.03f, 0.03f, len) }, new Transform3D(new Basis(x, y, z), mid), new Color("1E2A22"));
            if (kind == "lights")
            {
                var c = Fairy[(k + (int)(s * 0.3f)) % Fairy.Length];
                Bulb(bulbs, mid - up * 0.1f, 0.09f, c);
            }
            else if (k % 2 == 0)
            {
                var c = Mg.Party[(k / 2 + (int)s) % 6];
                var flagTop0 = p0; var flagTop1 = p1 + (p0 - p1) * 0.0f;
                wire.Tri(flagTop0, flagTop1, (flagTop0 + flagTop1) / 2 - up * 0.55f, c, true);
            }
        }
        if ((int)(s / Math.Max(1f, span)) % 4 == 0 && kind == "lights") AddSite(Pt(0.5f) - up * 0.4f, new Color("FFD9A0"), 14f, 1.2f);
        PropCount += n;
    }

    private static void Bulb(MgMesh m, Vector3 p, float r, Color c)
    {
        // a small diamond: 8 triangles
        var t = p + Vector3.Up * r * 1.3f; var bt = p - Vector3.Up * r * 1.1f;
        var a = p + new Vector3(r, 0, 0); var b2 = p + new Vector3(0, 0, r); var c2 = p - new Vector3(r, 0, 0); var d = p - new Vector3(0, 0, r);
        m.Tri(t, a, b2, c).Tri(t, b2, c2, c).Tri(t, c2, d, c).Tri(t, d, a, c).Tri(bt, b2, a, c).Tri(bt, c2, b2, c).Tri(bt, d, c2, c).Tri(bt, a, d, c);
    }

    // ------------------------------------------------------------------ turning the instance lists into multimeshes

    private void FlushInstances()
    {
        var holder = new Node3D { Name = "Props" };
        Root.AddChild(holder);
        int nodes = 0, farNodes = 0;
        foreach (var ((name, cx, cz), list) in _inst)
        {
            var prop = RallyProps.Get(name);
            float h = prop.Height;
            bool big = h >= 4f || prop.Radius >= 4f;
            bool landmark = h >= 16f || prop.Radius >= 9f;          // landmarks and bridges: the real model all the way, no far stand-in
            bool lodModel = prop.HasLod;                              // firs: a 300 vertex model takes over early
            bool crowd = name.StartsWith("crowd_person");
            float nearEnd = landmark ? 900f : lodModel ? (crowd ? 45f : h >= 7f ? 52f : h >= 4f ? 40f : 30f) : crowd ? 70f : big ? 210f : h >= 1.5f ? 120f : h >= 0.7f ? 85f : 60f;
            var fadeMms = new List<MultiMeshInstance3D>(2);
            var nodeNear = Multi(prop.Near, list, $"{name}_{cx}_{cz}", shadow: big && h < 12f);
            fadeMms.Add(nodeNear);
            nodeNear.VisibilityRangeEnd = lodModel ? nearEnd : landmark ? 0f : nearEnd;
            nodeNear.VisibilityRangeEndMargin = 12f;
            holder.AddChild(nodeNear);
            nodes++;
            if (prop.Far is not null && lodModel)
            {
                var far = Multi(prop.Far, list, $"{name}_{cx}_{cz}_far", shadow: false);
                far.VisibilityRangeBegin = nearEnd - 8f; far.VisibilityRangeBeginMargin = 14f;
                far.VisibilityRangeEnd = 420f; far.VisibilityRangeEndMargin = 50f;
                holder.AddChild(far);
                fadeMms.Add(far);
                farNodes++;
            }
            if (!landmark && name != "fx_snow_mound")
            {
                var xfs = new Transform3D[list.Count];
                for (int i = 0; i < xfs.Length; i++) xfs[i] = list[i].T;
                Fade.Add(fadeMms, xfs, prop.Radius, prop.Height);
            }
        }
        // near models stop at nearEnd (the far ones take over); props without a far model stay up to nearEnd + 120
        _inst.Clear();
        Log.Info("rally", $"dressing: {PropCount} props in {nodes} near + {farNodes} far multimeshes, {Sites.Count} light sites");
    }

    private static MultiMeshInstance3D Multi(Mesh mesh, List<(Transform3D T, Color C)> list, string name, bool shadow)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = list.Count };
        var bb = new Aabb(list[0].T.Origin, Vector3.Zero);
        for (int i = 0; i < list.Count; i++)
        {
            mm.SetInstanceTransform(i, list[i].T);
            mm.SetInstanceColor(i, list[i].C);
            bb = bb.Expand(list[i].T.Origin);
        }
        var inst = new MultiMeshInstance3D
        {
            Name = name, Multimesh = mm,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = bb.Grow(26f),
        };
        return inst;
    }
}
