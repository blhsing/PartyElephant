using System.Runtime.CompilerServices;

namespace PartyElephant.Core.Minigames;

/// <summary>What a loose prop is: <see cref="Log"/> a fallen spruce log (wk_trail_log), <see cref="Stones"/> a cluster of field stones
/// (wk_trail_stones), <see cref="Present"/> a single wrapped present on the verge (prop_present).</summary>
public enum RallyLooseKind : byte { Log, Stones, Present }

/// <summary>
/// One loose prop at rest on its spot (docs/RALLY.md "Loose props"). (X, Y, Z) is the centre of its collider on the ground, <see cref="Yaw"/> the
/// Godot yaw of its art (local +X, a log's long axis, points along (cos yaw, -sin yaw) in x, z); the art's origin is <see cref="AxisOffset"/> m
/// behind the centre along that axis. The collider is a rounded box in the ground plane (<see cref="KartContact"/>): inner half length
/// <see cref="HalfLength"/> along the axis, inner half width <see cref="HalfWidth"/>, corner radius <see cref="Radius"/> (a log is a capsule:
/// half width 0), <see cref="Height"/> m tall. <see cref="Mass"/> is in kart units (a Dasher weighs 1). <see cref="Scale"/> is the art's scale,
/// <see cref="Piece"/> the road piece whose ground it rests on, <see cref="Variant"/> a look index for the renderers.
/// </summary>
public readonly record struct RallyLooseProp(RallyLooseKind Kind, int Variant, float X, float Y, float Z, float Yaw, float Scale, int Piece,
    float HalfLength, float HalfWidth, float Radius, float Height, float Mass, float AxisOffset)
{
    /// <summary>Sim heading of the long axis (0 = north/-Z, + clockwise; <see cref="KartContact.Body"/>'s forward (sin psi, -cos psi)).</summary>
    public float Psi => RallyLooseProps.PsiOfYaw(Yaw);
    /// <summary>Bounding radius of the footprint.</summary>
    public float Bound => MathF.Sqrt(HalfLength * HalfLength + HalfWidth * HalfWidth) + Radius;
}

/// <summary>
/// The loose props of a track: things lying on or beside the drivable ground that a kart, a critter, a rolling snowball or a thrown item shoves
/// about (JingleRally.Props.cs): the fallen logs and field stones along the dirt, gravel, snowmobile and creek shortcuts
/// (<see cref="RallyTrailProps"/>) and the single presents on the verges (the <see cref="RallyObstacleKind.Present"/> spots of
/// <see cref="RallyObstacles"/>; present piles stay fixed). Fixed props (trees, posts, fences, piles, snowmen, rock) are <see cref="RallyObstacles"/>.
/// A small fixed set per track, in a fixed order (trail props first, then presents): the order of the wire (<c>RallyFrame.Lp</c>).
/// Read-only after construction (thread safe).
/// </summary>
public sealed class RallyLooseProps
{
    /// <summary>A prop never strays further than this from its spot while it is in reach of the karts (its grid reach); one that does is put back once it stops.</summary>
    public const float Reach = 20f;
    public const float CellSize = 8f;

    public RallyLooseProp[] Items { get; }
    private readonly Dictionary<long, int[]> _cells = new();
    private static readonly int[] None = [];
    public static readonly RallyLooseProps Empty = new([]);

    public RallyLooseProps(RallyLooseProp[] items)
    {
        Items = items;
        var lists = new Dictionary<long, List<int>>();
        for (int i = 0; i < items.Length; i++)
        {
            var o = items[i];
            float r = o.Bound + Reach + 2f;
            int x0 = Cell(o.X - r), x1 = Cell(o.X + r), z0 = Cell(o.Z - r), z1 = Cell(o.Z + r);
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

    /// <summary>Indices (ascending) of the props whose spot is within <see cref="Reach"/> (plus their size and 2 m) of the point.</summary>
    public int[] Near(float x, float z) => _cells.TryGetValue(Key(Cell(x), Cell(z)), out var l) ? l : None;

    /// <summary>Sim heading of an art yaw (see <see cref="RallyLooseProp.Psi"/>) and back.</summary>
    public static float PsiOfYaw(float yaw) => RallyTrackModel.Wrap(MathF.PI / 2f - yaw);
    public static float YawOfPsi(float psi) => RallyTrackModel.Wrap(MathF.PI / 2f - psi);

    // ------------------------------------------------------------------ the physical numbers per kind

    /// <summary>Sliding friction share by the ground under the prop (times <see cref="JingleRally.Gravity"/>): asphalt grips, packed snow less, the
    /// soft verge and deep snow plough, ice, icing and oil hardly hold anything.</summary>
    public static float GroundFriction(RallySurface s) => s switch
    {
        RallySurface.Ice or RallySurface.Icing or RallySurface.Oil => 0.1f,
        RallySurface.Snow => 0.45f,
        RallySurface.DeepSnow or RallySurface.Verge => 0.8f,
        RallySurface.Mud => 0.9f,
        RallySurface.Slush => 0.65f,
        RallySurface.Jelly => 1.2f,
        RallySurface.Trail => 0.6f,
        _ => 0.55f,                 // road (asphalt), boost
    };

    /// <summary>Friction factors of a kind along its long axis and across it: a log slides along its length but rolls across it.</summary>
    public static (float Along, float Across) KindFriction(RallyLooseKind k) => k switch
    {
        RallyLooseKind.Log => (1f, 0.3f),
        RallyLooseKind.Stones => (1.3f, 1.3f),
        _ => (0.9f, 0.9f),
    };

    /// <summary>The shared body shape (<see cref="LooseBodies"/>) of a prop: its collider, mass, friction factors and bounce; a log rolls.</summary>
    public static LooseShape ShapeOf(RallyLooseProp p)
    {
        var (along, across) = KindFriction(p.Kind);
        return new LooseShape(p.HalfLength, p.HalfWidth, p.Radius, p.Height, p.Mass, along, across, Bounce(p.Kind), p.Kind == RallyLooseKind.Log);
    }

    /// <summary>Restitution of a contact with a loose prop (a dull knock: logs and stones barely bounce).</summary>
    public static float Bounce(RallyLooseKind k) => k == RallyLooseKind.Present ? 0.25f : 0.12f;

    /// <summary>A log of art scale <paramref name="scale"/> at the art origin (x, y, z) turned by <paramref name="yaw"/>; the collider is measured from
    /// wk_trail_log.glb (the trunk 0.34 m thick from -2.0 to 2.2 m along X, a torn root plate to -2.56 m, 0.64 m tall without it).</summary>
    public static RallyLooseProp Log(float x, float y, float z, float yaw, float scale, int piece, int variant = 0)
    {
        float off = -0.1f * scale, ax = MathF.Cos(yaw), az = -MathF.Sin(yaw);
        return new RallyLooseProp(RallyLooseKind.Log, variant, x + ax * off, y, z + az * off, yaw, scale, piece,
            1.95f * scale, 0f, 0.4f * scale, 0.75f * scale, 3f * scale * scale * scale, off);
    }

    /// <summary>A cluster of field stones (wk_trail_stones.glb: 1.8 x 1.3 m, 0.5 m tall).</summary>
    public static RallyLooseProp Stones(float x, float y, float z, float yaw, float scale, int piece, int variant = 0) =>
        new(RallyLooseKind.Stones, variant, x, y, z, yaw, scale, piece, 0.6f * scale, 0.34f * scale, 0.3f * scale, 0.5f * scale, 1.0f * scale * scale * scale, 0f);

    /// <summary>A single present of drawn height <paramref name="height"/> (the old fixed collider: radius 0.62 x height).</summary>
    public static RallyLooseProp Present(float x, float y, float z, float yaw, float height, int piece, int variant = 0)
    {
        float half = 0.6f * height, r = 0.06f;
        return new RallyLooseProp(RallyLooseKind.Present, variant, x, y, z, yaw, height, piece, half - r, half - r, r, height, 0.25f, 0f);
    }

    // ------------------------------------------------------------------ the list per track

    private static readonly ConditionalWeakTable<RallyTrackModel, RallyLooseProps> Cache = new();

    /// <summary>The loose props of the track a main-loop model was baked from (cached per model; a mirrored model gets the plain list mirrored,
    /// through <see cref="RallyTrailProps"/> and <see cref="RallyObstacles"/>, which mirror theirs).</summary>
    public static RallyLooseProps Of(RallyTrackModel main) => Cache.GetValue(main, Build);

    private static RallyLooseProps Build(RallyTrackModel main)
    {
        var list = new List<RallyLooseProp>();
        foreach (var t in RallyTrailProps.Of(main))
        {
            if (t.Kind == RallyTrailKind.Log) list.Add(Log(t.X, t.Y, t.Z, t.Yaw, t.Scale, t.Piece, list.Count % 3));
            else if (t.Kind == RallyTrailKind.Stones) list.Add(Stones(t.X, t.Y, t.Z, t.Yaw, t.Scale, t.Piece, list.Count % 3));
        }
        foreach (var o in RallyObstacles.Of(main).Presents) list.Add(Present(o.X, o.Y, o.Z, o.Yaw, o.Height, o.Piece, o.Variant));
        // a spot that reaches into a fixed solid (the Sugar lane's log lay 0.34 m into the adit's hill) is moved out of it, so the prop rests clear
        // of everything fixed and the first touch does not throw it out of the rock
        var obs = RallyObstacles.Of(main); var rock = RallyTunnelRock.Of(main);
        for (int i = 0; i < list.Count; i++) list[i] = Clear(list[i], obs, rock);
        return new RallyLooseProps(list.ToArray());
    }

    /// <summary>The collider body of a prop at rest on its spot (unit mass; for overlap tests).</summary>
    public static KartContact.Body BodyAt(in RallyLooseProp p, float x, float z, float psi) => new()
    {
        X = x, Z = z, Fx = MathF.Sin(psi), Fz = -MathF.Cos(psi), InvM = 1f, R = p.Radius, Il = p.HalfLength, Iw = p.HalfWidth, Bound = p.Bound,
    };

    private static RallyLooseProp Clear(RallyLooseProp p, RallyObstacles obs, RallyTunnelRock rock)
    {
        float x = p.X, z = p.Z;
        for (int pass = 0; pass < 4; pass++)
        {
            bool any = false;
            var me = BodyAt(p, x, z, p.Psi);
            foreach (var o in obs.Items)
            {
                if (MathF.Abs(o.Y - p.Y) > 2.5f || (o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z) > (o.R + p.Bound) * (o.R + p.Bound)) continue;
                if (KartContact.Manifold(me, KartContact.Body.Circle(o.R, 1f, o.X, o.Z, 0f, 0f), out float nx, out float nz, out float depth, out _, out _))
                { x += nx * (depth + 0.02f); z += nz * (depth + 0.02f); me = BodyAt(p, x, z, p.Psi); any = true; }
            }
            foreach (var o in rock.Items)
            {
                if (p.Y + p.Height < o.Y0 - RallyTunnelRock.BelowReach || p.Y > o.Top) continue;
                float br = RallyTunnelRock.Bound(o) + p.Bound;
                if ((o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z) > br * br) continue;
                if (KartContact.Manifold(me, RallyTunnelRock.Body(o), out float nx, out float nz, out float depth, out _, out _))
                { x += nx * (depth + 0.02f); z += nz * (depth + 0.02f); me = BodyAt(p, x, z, p.Psi); any = true; }
            }
            if (!any) break;
        }
        return p with { X = x, Z = z };
    }

    // ------------------------------------------------------------------ validator: no ghost on drivable ground

    /// <summary>
    /// The validator rule "no ghost prop" (docs/RALLY_TRACK.md): every prop Core places beside a road (the trail props) that overlaps ground a kart
    /// can reach must be solid (a <see cref="RallyObstacles"/> collider), loose (a <see cref="RallyLooseProps"/> body) or soft vegetation
    /// (<see cref="RallyTrailProps.IsSoft"/>). Returns one line per ghost (empty = the rule holds).
    /// </summary>
    public static List<string> Ghosts(RallyTrackModel main)
    {
        var bad = new List<string>();
        var obs = RallyObstacles.Of(main);
        var loose = Of(main);
        foreach (var t in RallyTrailProps.Of(main))
        {
            if (RallyTrailProps.IsSoft(t.Kind)) continue;
            if (!RallyObstacles.OnAnyDrivable(main, t.X, t.Y, t.Z, 0.5f)) continue;
            bool solid = t.Kind switch
            {
                RallyTrailKind.Log or RallyTrailKind.Stones => loose.Items.Any(l => (l.Kind == RallyLooseKind.Log) == (t.Kind == RallyTrailKind.Log)
                    && (l.X - t.X) * (l.X - t.X) + (l.Z - t.Z) * (l.Z - t.Z) < 0.8f * 0.8f),
                _ => obs.Hits(t.X, t.Z, 0.05f, t.Y, t.Y + 0.5f),
            };
            if (!solid) bad.Add($"{RallyTrailProps.Art(t.Kind)} at ({t.X:F1}, {t.Z:F1}) on piece {t.Piece} lies on drivable ground without a collider");
        }
        // the critters' fixed parts the critter views draw (gate posts, the yeti's boulder, the elf's presents) are colliders wherever a kart can reach
        foreach (var f in RallyObstacles.CritterFixtures(main))
        {
            if (!RallyObstacles.OnAnyDrivable(main, f.X, f.Y, f.Z, f.R + 1f)) continue;
            if (!obs.Items.Any(o => o.Kind == RallyObstacleKind.CritterFixture && MathF.Abs(o.X - f.X) < 0.01f && MathF.Abs(o.Z - f.Z) < 0.01f))
                bad.Add($"critter fixture {f.Variant} at ({f.X:F1}, {f.Z:F1}) is drawn on drivable ground without a collider");
        }
        // and every critter being is a body (JingleRally.CritterPhysics: none is passable but when knocked flat)
        foreach (var p in main.Pieces)
            foreach (var e in p.Elements)
                if (e.Critter is { } c && !(JingleRally.PhysOf(c.Kind).Mass > 0f && JingleRally.PhysOf(c.Kind).Radius > 0.3f))
                    bad.Add($"critter {c.Kind} at u {e.Data.U0:F1} has no body");
        // and a loose prop rests clear of every fixed solid on its spot
        var rock = RallyTunnelRock.Of(main);
        foreach (var l in loose.Items)
        {
            var me = BodyAt(l, l.X, l.Z, l.Psi);
            foreach (var o in obs.Items)
                if (MathF.Abs(o.Y - l.Y) < 2.5f && KartContact.Manifold(me, KartContact.Body.Circle(o.R, 1f, o.X, o.Z, 0f, 0f), out _, out _, out float dep, out _, out _) && dep > 0.03f)
                    bad.Add($"loose {l.Kind} at ({l.X:F1}, {l.Z:F1}) lies {dep:F2} m inside a {o.Kind}");
            foreach (var o in rock.Items)
                if (!(l.Y + l.Height < o.Y0 - RallyTunnelRock.BelowReach || l.Y > o.Top) && KartContact.Manifold(me, RallyTunnelRock.Body(o), out _, out _, out float dep, out _, out _) && dep > 0.03f)
                    bad.Add($"loose {l.Kind} at ({l.X:F1}, {l.Z:F1}) lies {dep:F2} m inside the tunnel rock");
        }
        return bad;
    }
}
