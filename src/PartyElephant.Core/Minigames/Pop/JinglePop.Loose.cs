namespace PartyElephant.Core.Minigames;

// Jingle Pop's loose objects (docs/POP.md "Loose objects"): the small physical things an item leaves on the floor are bodies karts, other bodies and
// thrown items shove by their masses (the shared LooseBodies, as Rally's logs and presents): the Eggnog Slick's knocked-over bottle (a light capsule
// that skids and rolls away; the puddle stays where it was spilt), and the Present Bomb and the Jack-in-the-Box while they sit unarmed (once armed
// they stay where they lie). Friction by the floor under them (the cracked ice rinks hardly hold anything), sleep at rest; the pose rides on the
// item's wire record (PopProj Bx, By, Bz, Ba, Br). Deterministic: a pool of slots taken in order, pairs after the karts' own.
public partial class JinglePop
{
    /// <summary>Slots of the pool (more objects than this at once: the rest stay put, as before).</summary>
    public const int LooseCapacity = 32;
    /// <summary>The bottle as drawn (wk_eggnog_bottle x <see cref="BottleScale"/>, lying along its X): where it lies in the spill's space, and its
    /// collider (a capsule 2.8 m long and 0.62 m thick at that scale), mass 0.08 (a kart is 1).</summary>
    public const float BottleScale = 1.4f, BottleOffX = 0.8f, BottleOffZ = -0.35f, BottleTurn = -20f * MathF.PI / 180f;
    public static readonly LooseShape BottleShape = new(0.99f * BottleScale - 0.31f, 0f, 0.31f, 0.62f, 0.08f, 0.8f, 0.15f, 0.3f, true);
    /// <summary>The art's origin lies this far behind the bottle's collider centre along its axis (the glb runs from -1.2 to 0.78 m along X).</summary>
    public const float BottleAxisOffset = -0.21f * BottleScale;
    public static readonly LooseShape BombShape = new(0.5f, 0.5f, 0.08f, 1.1f, 0.4f, 0.9f, 0.9f, 0.25f, false);
    public static readonly LooseShape JackShape = new(0.45f, 0.45f, 0.08f, 1.0f, 0.5f, 0.9f, 0.9f, 0.25f, false);

    private LooseBodies _pl = new(LooseCapacity);
    private readonly List<(int A, int B)> _plPairs = new();
    private int[] _plSlot = [], _plOfSlot = [];
    private int _plSlots;
    /// <summary>The pool of loose bodies (tests and tools).</summary>
    public LooseBodies Loose => _pl;

    private void LooseInit()
    {
        _pl = new LooseBodies(LooseCapacity);
        _plSlot = new int[LooseCapacity]; Array.Fill(_plSlot, -1);
        _plOfSlot = new int[LooseCapacity];
        _cb = new KartContact.Body[N + _trainCars + _armCount + _m.Scenery.Items.Length + LooseCapacity];
    }

    /// <summary>The Art yaw (Godot, about +Y) of a spill's bottle: the spill's own heading (the owner's id x 2.4, as the TV and phone turn it) and the
    /// bottle's turn in it.</summary>
    private static float SpillYaw(int ownerId) => -((ownerId * 2.4f) % MathF.Tau);

    /// <summary>A new item on the floor: its body (the bottle beside a spill; the bomb or the jack-in-the-box itself).</summary>
    private void LooseSpawn(Proj p)
    {
        if (p.Type == TySlick)
        {
            float py = SpillYaw(p.Owner < 0 ? -1 : P[p.Owner].PlayerId), c = MathF.Cos(py), s = MathF.Sin(py);
            float ox = p.X + c * BottleOffX + s * BottleOffZ, oz = p.Z - s * BottleOffX + c * BottleOffZ;     // Godot Basis(Up, yaw) * offset
            float yaw = py + BottleTurn, ax = MathF.Cos(yaw), az = -MathF.Sin(yaw);
            p.Body = _pl.Spawn(BottleShape, ox + ax * BottleAxisOffset, p.Y, oz + az * BottleAxisOffset, MathF.PI / 2f - yaw, p);
        }
        else if (p.Type is TyBomb or TyJack) p.Body = _pl.Spawn(p.Type == TyBomb ? BombShape : JackShape, p.X, p.Y, p.Z, 0f, p);
        if (p.Body >= 0) _pl.S[p.Body].YOff = 0f;
    }

    /// <summary>The item left the floor (or armed): its body goes (an armed trap stays where it lies).</summary>
    private void LooseDespawn(Proj p)
    {
        if (p.Body < 0) return;
        _pl.Despawn(p.Body);
        p.Body = -1;
    }

    private bool LooseGround(int i, LooseBodies.State b, out float gy, out float friction)
    {
        var g = _m.GroundAt(b.X, b.Z, b.Y + 0.6f, _dyn);
        gy = 0f; friction = 0f;
        if (!g.Has) return false;
        gy = g.Y;
        friction = RallyLooseProps.GroundFriction(_m.SurfaceAt(b.X, b.Z, g.Y, g));
        return true;
    }

    /// <summary>One substep of the awake bodies (before the contacts). A body with no floor under it (into a pit, off the rim) is gone: the bottle
    /// with it, a bomb blows where it fell, a jack-in-the-box is lost.</summary>
    private void LooseStep(float dt)
    {
        if (_pl.Awake.Count == 0) return;
        _pl.Step(dt, 22f, LooseGround, i =>
        {
            var p = (Proj)_pl.S[i].Tag!;
            _pl.Despawn(i); p.Body = -1;
            if (p.Type != TySlick) p.Life = p.Age;
        });
    }

    /// <summary>The karts and the bodies, the bodies among themselves and against the scenery, for the contact solver (indices from <paramref name="first"/>).</summary>
    private int LoosePairs(int first)
    {
        _plPairs.Clear(); _plSlots = 0;
        var live = _pl.Near(0f, 0f);
        if (live.Length == 0) return 0;
        // the scenery (solids, raised ground, the dressing) holds a body as it holds a kart; a light body caught against it (a bottle squeezed
        // between a kart and a wall) slips out from under the kart instead of pinning it: it holds no kart this substep
        if (_plWedged.Length != LooseCapacity) _plWedged = new bool[LooseCapacity];
        foreach (int p in live) _plWedged[p] = LooseScenery(p) && _pl.Shapes[p].Mass < LooseSqueezeMass;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is not (KS.Alive or KS.Gremlin)) continue;
            foreach (int p in live)
            {
                if (_plWedged[p]) continue;
                var b = _pl.S[p]; var d = _pl.Shapes[p];
                float dy = k.Y - b.Y;
                if (dy < -1f || dy > d.Height) continue;
                float dx = k.X - b.X, dz = k.Z - b.Z, br = d.Bound + _cb[i].Bound;
                if (dx * dx + dz * dz >= br * br) continue;
                _plPairs.Add((i, LooseSlot(p, first)));
            }
        }
        foreach (int p in _pl.Awake)
        {
            var b = _pl.S[p]; var d = _pl.Shapes[p];
            foreach (int q in live)
            {
                if (q == p || (q < p && _pl.S[q].Awake)) continue;
                var c = _pl.S[q]; float dx = c.X - b.X, dz = c.Z - b.Z, br = d.Bound + _pl.Shapes[q].Bound;
                if (MathF.Abs(c.Y - b.Y) > 1.5f || dx * dx + dz * dz >= br * br) continue;
                _plPairs.Add((LooseSlot(p, first), LooseSlot(q, first)));
            }
        }
        return _plSlots;
    }

    private bool[] _plWedged = [];
    /// <summary>A body lighter than this (kart units) caught against the scenery holds no kart (it squirts out).</summary>
    public const float LooseSqueezeMass = 0.3f;

    /// <summary>Body <paramref name="p"/> against the scenery round it: pushed out of anything it overlaps; true when it touched any.</summary>
    private bool LooseScenery(int p)
    {
        var b = _pl.S[p]; var d = _pl.Shapes[p];
        var items = _m.Scenery.Items;
        bool any = false;
        foreach (int n in _m.Scenery.Near(b.X, b.Z))
        {
            ref readonly var it = ref items[n];
            if (it.Solid >= 0) continue;                    // the moving and breakable solids: left to the karts
            float dx = b.X - it.X, dz = b.Z - it.Z, br = it.Bound + d.Bound + 0.05f;
            if (dx * dx + dz * dz >= br * br || !_m.Scenery.Stops(it, b.Y, b.X, b.Z, b.X, b.Z)) continue;
            var body = PopScenery.Body(it, it.X, it.Z, it.Psi, 0f);
            var me = _pl.Body(p); me.R += 0.05f; me.Bound += 0.05f;
            if (!KartContact.Manifold(me, body, out float nx, out float nz, out float depth, out _, out _)) continue;
            if (depth > 0.05f) _pl.PushOut(p, nx, nz, depth - 0.05f);
            any = true;
        }
        return any;
    }

    private int LooseSlot(int p, int first)
    {
        if (_plSlot[p] >= 0) return first + _plSlot[p];
        _plSlot[p] = _plSlots; _plOfSlot[_plSlots] = p;
        _cb[first + _plSlots] = _pl.Body(p);
        return first + _plSlots++;
    }

    private void LooseAfterSolve(Span<KartContact.Body> cb, int first)
    {
        for (int s = 0; s < _plSlots; s++)
        {
            int p = _plOfSlot[s];
            _plSlot[p] = -1;
            _pl.Take(p, cb[first + s]);
        }
        _plSlots = 0;
    }

    /// <summary>Once per tick, after the items moved: a bomb or a jack-in-the-box follows its body (its trigger is where it lies) until it arms;
    /// thrown things (snowballs, cannon balls, the fruitcake) shove the bodies they run into by their masses.</summary>
    private void LooseTick()
    {
        foreach (var p in _projs)
        {
            if (p.Body >= 0 && p.Type is TyBomb or TyJack)
            {
                var b = _pl.S[p.Body];
                p.X = b.X; p.Z = b.Z; p.Y = b.Y;
                if ((p.Type == TyBomb && p.Age > 36) || (p.Type == TyJack && p.Age >= 60)) LooseDespawn(p);       // armed: it stays where it lies
            }
            else if (p.Type is TySnowball or TyCannon or TyFruitcake && _pl.Awake.Count + _pl.Near(0f, 0f).Length > 0)
            {
                float m = p.Type == TySnowball ? 0.05f : p.Type == TyCannon ? 1f : 0.6f;
                var body = KartContact.Body.Circle(p.Type == TySnowball ? 0.3f : 0.6f, m, p.X, p.Z, p.Vx, p.Vz);
                _pl.Touch(ref body, p.Y, 0f, 1.5f);
            }
        }
    }

    /// <summary>The body pose on an item's wire record: the bottle's collider centre and art yaw (and its roll), a bomb's or a jack's yaw.</summary>
    private PopProj WithBody(Proj p, PopProj w)
    {
        if (p.Body < 0) return w;
        var b = _pl.S[p.Body];
        float yaw = MathF.PI / 2f - b.Psi;
        return p.Type == TySlick
            ? w with { Bx = R2(b.X), By = R2(b.Y), Bz = R2(b.Z), Ba = R3(yaw), Br = R2(b.Roll) }
            : w with { Ba = R3(yaw) };
    }
}
