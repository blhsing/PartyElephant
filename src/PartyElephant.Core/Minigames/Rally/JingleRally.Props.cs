using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// The loose props (RallyLooseProps: fallen logs, field stones, single presents) as rigid bodies in the ground plane (docs/RALLY.md "Loose props").
// Karts meet them in the kart contact solver (KartContact: rounded boxes, mass and yaw inertia, so the heavier body moves less and an off-centre
// hit turns a log); critters, rolling snowballs and thrown items push them by their mass; ground friction by surface, a log rolling across its
// length far more easily than it slides along it; they come to rest and sleep (a sleeping prop costs nothing but a grid lookup per kart). Moved
// props go back to their spots (RallyLooseProps.Reach, the reset policy in PropsTick). Deterministic: fixed order, no RNG.
public partial class JingleRally
{
    /// <summary>Seconds a moved prop lies still, with no racing kart within <see cref="PropQuietRange"/> of it or its spot, before it is put back.</summary>
    public const float PropQuietSeconds = 6f;
    public const float PropQuietRange = 30f;
    /// <summary>Seconds a moved prop that lies on a road (a log rolled across a lane) stays before it is put back, whoever is watching.</summary>
    public const float PropBlockSeconds = 3f;
    /// <summary>Seconds after which any moved prop at rest is put back (its spot and where it lies clear of karts).</summary>
    public const float PropMaxAwaySeconds = 25f;
    /// <summary>A prop below these (m/s, rad/s) for <see cref="PropSleepSeconds"/> sleeps.</summary>
    public const float PropSleepSpeed = 0.2f, PropSleepSpin = 0.08f, PropSleepSeconds = 0.35f;

    private RallyLooseProps _loose = RallyLooseProps.Empty;
    /// <summary>The loose props of this race (their spots; <see cref="LoosePose"/> says where each is now).</summary>
    public RallyLooseProps Loose => _loose;

    private sealed class LBody
    {
        public float X, Z, Y, Psi, Vx, Vz, W, Roll, YOff;
        public bool Awake, Moved, HasGround = true;
        public int Calm, Rest, Seg = -1;
        public RallyTrackModel M = null!;
    }

    private LBody[] _lb = [];
    private readonly List<int> _awake = new();                 // ascending
    private readonly List<(int A, int B)> _propCand = new();
    private readonly List<(int A, int B)> _allPairs = new();
    private int[] _slotOf = [], _propOfSlot = [];
    private int _slots;
    private int[] _propCd = [];

    private void PropsInit()
    {
        var o = Options;
        _loose = o.NoObstacles || o.NoLooseProps ? RallyLooseProps.Empty : RallyLooseProps.Of(_m);
        var items = _loose.Items;
        _lb = new LBody[items.Length];
        for (int p = 0; p < items.Length; p++)
        {
            var d = items[p];
            var b = new LBody { X = d.X, Z = d.Z, Y = d.Y, Psi = d.Psi, M = d.Piece >= 0 && d.Piece < _pieces.Length ? _pieces[d.Piece] : _m };
            float g = PropGround(b);
            b.YOff = float.IsNaN(g) ? 0f : d.Y - g;
            b.HasGround = !float.IsNaN(g);
            _lb[p] = b;
        }
        _awake.Clear();
        _slotOf = new int[items.Length];
        Array.Fill(_slotOf, -1);
        _propOfSlot = new int[items.Length];
        _propCd = new int[N];
        _cb = new KartContact.Body[N + items.Length]; _cbW = new float[N + items.Length];
    }

    /// <summary>Where loose prop <paramref name="p"/> is now: collider centre, ground height, sim heading, its art yaw, the log's roll about its axis, and
    /// whether it is away from its spot.</summary>
    public (float X, float Y, float Z, float Psi, float Yaw, float Roll, bool Moved, bool Awake) LoosePose(int p)
    {
        var b = _lb[p];
        return (b.X, b.Y, b.Z, b.Psi, RallyLooseProps.YawOfPsi(b.Psi), b.Roll, b.Moved, b.Awake);
    }

    /// <summary>Dev/test only: set a loose prop moving (it wakes up).</summary>
    public void DebugPushProp(int p, float vx, float vz, float w = 0f)
    {
        var b = _lb[p];
        b.Vx = vx; b.Vz = vz; b.W = w;
        Wake(p);
    }

    /// <summary>Dev/test only: put a loose prop somewhere (at rest, moved).</summary>
    public void DebugPlaceProp(int p, float x, float z, float psi)
    {
        var b = _lb[p];
        b.X = x; b.Z = z; b.Psi = psi; b.Vx = b.Vz = b.W = 0f; b.Seg = -1;
        float g = PropGround(b);
        if (!float.IsNaN(g)) b.Y = g + b.YOff;
        b.Moved = true; b.Rest = 0;
    }

    private float PropGround(LBody b)
    {
        var tp = b.M.Project(b.X, b.Z, b.Seg, b.Y);
        b.Seg = tp.Seg;
        if (!b.M.HasGroundAt(tp, _t)) return float.NaN;
        return b.M.GroundHeight(tp);
    }

    private void Wake(int p)
    {
        var b = _lb[p];
        b.Calm = 0; b.Rest = 0; b.Moved = true;
        if (b.Awake) return;
        b.Awake = true;
        int at = _awake.BinarySearch(p);
        if (at < 0) _awake.Insert(~at, p);
    }

    private void Sleep(int p)
    {
        var b = _lb[p];
        b.Awake = false; b.Vx = b.Vz = b.W = 0f; b.Calm = 0;
        int at = _awake.BinarySearch(p);
        if (at >= 0) _awake.RemoveAt(at);
    }

    private static float Toward0(float v, float d) => MathF.Abs(v) <= d ? 0f : v - MathF.Sign(v) * d;

    private KartContact.Body PropBody(int p)
    {
        var d = _loose.Items[p]; var b = _lb[p];
        float l = 2f * (d.HalfLength + d.Radius), w = 2f * (d.HalfWidth + d.Radius);
        return new KartContact.Body
        {
            X = b.X, Z = b.Z, Vx = b.Vx, Vz = b.Vz, W = b.W, Fx = MathF.Sin(b.Psi), Fz = -MathF.Cos(b.Psi),
            InvM = 1f / d.Mass, InvI = 12f / (d.Mass * (l * l + w * w)), R = d.Radius, Il = d.HalfLength, Iw = d.HalfWidth, Bound = d.Bound,
            E = RallyLooseProps.Bounce(d.Kind),
        };
    }

    /// <summary>One substep of the awake props: move, ground friction (a log rolls across its length, slides along it), the ground under them,
    /// sleep. A prop with no ground under it (pushed off an edge) goes straight back to its spot.</summary>
    private void PropsStep(float dt)
    {
        if (_awake.Count == 0) return;
        for (int n = _awake.Count - 1; n >= 0; n--)
        {
            int p = _awake[n];
            var b = _lb[p]; var d = _loose.Items[p];
            b.X += b.Vx * dt; b.Z += b.Vz * dt; b.Psi = RallyTrackModel.Wrap(b.Psi + b.W * dt);
            var tp = b.M.Project(b.X, b.Z, b.Seg, b.Y);
            b.Seg = tp.Seg;
            if (!b.M.HasGroundAt(tp, _t)) { PropHome(p); continue; }
            b.Y = b.M.GroundHeight(tp) + b.YOff;
            float mu = RallyLooseProps.GroundFriction(b.M.SurfaceAt(tp)) * Gravity * dt;
            var (fa, fc) = RallyLooseProps.KindFriction(d.Kind);
            float ax = MathF.Sin(b.Psi), az = -MathF.Cos(b.Psi), rx = -az, rz = ax;
            float va = b.Vx * ax + b.Vz * az, vc = b.Vx * rx + b.Vz * rz;
            if (d.Kind == RallyLooseKind.Log) b.Roll = RallyTrackModel.Wrap(b.Roll + vc * dt / MathF.Max(0.1f, d.Radius));
            va = Toward0(va, mu * fa); vc = Toward0(vc, mu * fc);
            b.Vx = ax * va + rx * vc; b.Vz = az * va + rz * vc;
            b.W = Toward0(b.W, mu * fa * 1.5f / MathF.Max(0.3f, d.HalfLength + d.Radius));
            if (b.Vx * b.Vx + b.Vz * b.Vz < PropSleepSpeed * PropSleepSpeed && MathF.Abs(b.W) < PropSleepSpin)
            {
                if (++b.Calm >= (int)(PropSleepSeconds * Hz * 2)) Sleep(p);
            }
            else b.Calm = 0;
        }
    }

    /// <summary>The kart and prop pairs of this substep (after the kart pairs in <see cref="Collide"/>): every racing kart against the props
    /// around it (a kart above a prop's top, a jump over it, passes), every awake prop against the props around it.</summary>
    private void PropPairs()
    {
        _propCand.Clear();
        _slots = 0;
        if (_lb.Length == 0) return;
        var items = _loose.Items;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is not (KS.Racing or KS.Finished)) continue;
            var near = _loose.Near(k.X, k.Z);
            foreach (int p in near)
            {
                var b = _lb[p]; var d = items[p];
                float dy = k.Y - b.Y;
                if (dy < -1f || dy > d.Height) continue;
                float dx = k.X - b.X, dz = k.Z - b.Z, br = d.Bound + k.B.Shape.Bound;
                if (dx * dx + dz * dz >= br * br) continue;
                _propCand.Add((i, Slot(p)));
            }
        }
        foreach (int p in _awake)
        {
            var b = _lb[p]; var d = items[p];
            foreach (int q in _loose.Near(b.X, b.Z))
            {
                if (q == p || (q < p && _lb[q].Awake)) continue;          // each pair once
                var c = _lb[q]; var e = items[q];
                if (MathF.Abs(c.Y - b.Y) > 1.5f) continue;
                float dx = c.X - b.X, dz = c.Z - b.Z, br = d.Bound + e.Bound;
                if (dx * dx + dz * dz >= br * br) continue;
                _propCand.Add((Slot(p), Slot(q)));
            }
        }
    }

    private int Slot(int p)
    {
        if (_slotOf[p] >= 0) return N + _slotOf[p];
        _slotOf[p] = _slots; _propOfSlot[_slots] = p;
        _cb[N + _slots] = PropBody(p);
        return N + _slots++;
    }

    /// <summary>After the solve: the props take their bodies' new state (a touched prop wakes), are kept out of the fixed solids, and the slots
    /// are cleared for the next substep.</summary>
    private void PropsAfterSolve(Span<KartContact.Body> cb)
    {
        for (int s = 0; s < _slots; s++)
        {
            int p = _propOfSlot[s];
            _slotOf[p] = -1;
            ref var o = ref cb[N + s];
            var b = _lb[p];
            if (o.X == b.X && o.Z == b.Z && o.Vx == b.Vx && o.Vz == b.Vz && o.W == b.W) continue;
            b.X = o.X; b.Z = o.Z; b.Vx = o.Vx; b.Vz = o.Vz; b.W = o.W;
            Wake(p);
            PropFixed(p);
        }
        _slots = 0;
    }

    /// <summary>A prop against the fixed solids (trunks, posts, fences, tunnel rock): pushed out along the normal, its speed into them reflected a little.</summary>
    private void PropFixed(int p)
    {
        var b = _lb[p]; var d = _loose.Items[p];
        var me = PropBody(p);
        float ax = MathF.Sin(b.Psi) * (d.HalfLength + d.Radius), az = -MathF.Cos(b.Psi) * (d.HalfLength + d.Radius);
        for (int look = 0; look < 3; look++)
        {
            float lx = b.X + ax * (look - 1), lz = b.Z + az * (look - 1);
            if (look != 1 && d.HalfLength < 1f) continue;
            foreach (int n in _obs.Near(lx, lz))
            {
                ref readonly var o = ref _obs.Items[n];
                if (b.Y + d.Height < o.Y - RallyObstacles.BelowReach || b.Y > o.Top) continue;
                var ob = KartContact.Body.Circle(o.R, 1f, o.X, o.Z, 0f, 0f);
                if (KartContact.Manifold(me, ob, out float nx, out float nz, out float depth, out _, out _)) { PushOut(b, nx, nz, depth); me = PropBody(p); }
            }
            foreach (int n in _rock.Near(lx, lz))
            {
                ref readonly var o = ref _rock.Items[n];
                if (b.Y + d.Height < o.Y0 - RallyTunnelRock.BelowReach || b.Y > o.Top) continue;
                if (KartContact.Manifold(me, RallyTunnelRock.Body(o), out float nx, out float nz, out float depth, out _, out _)) { PushOut(b, nx, nz, depth); me = PropBody(p); }
            }
        }
    }

    private static void PushOut(LBody b, float nx, float nz, float depth)
    {
        b.X += nx * depth; b.Z += nz * depth;
        float vn = b.Vx * nx + b.Vz * nz;
        if (vn < 0f) { b.Vx -= nx * vn * 1.2f; b.Vz -= nz * vn * 1.2f; b.W *= 0.7f; }
    }

    /// <summary>A kart against a prop in the solver: the haptics and the event (the solver already moved both by their masses).</summary>
    private void PropContact(in KartContact.Contact c)
    {
        if (c.A >= N) return;               // prop against prop
        int i = c.A; var k = _k[i];
        float closing = c.Closing;
        if (k.Drifting && closing > 8f) EndDrift(i, false);
        if (closing < 2.5f || _propCd[i] > 0 || k.State != KS.Racing) return;
        _propCd[i] = 30;
        Haptic(i, Haptics.Bump, Math.Clamp(closing / 12f, 0.2f, 0.8f));
        if (closing >= 4f) Emit("prop", i, R2(closing));
    }

    /// <summary>Mass (kart units) of a critter being when it walks or rolls into a prop (it is not pushed back: its path is a function of the clock).</summary>
    private static float PropCritterMass(RallyElementKind k) => k switch
    {
        RallyElementKind.ReindeerCrossing => 2.5f, RallyElementKind.SnowmanRoller => 4f, RallyElementKind.PendulumGate => 3f,
        RallyElementKind.PenguinParade => 0.3f, RallyElementKind.ToySoldiers => 0.5f, _ => 0.6f,
    };

    /// <summary>Once per tick: critters (reindeer, the rolling snowball, the bauble, penguins...) shove the props in their way; then the reset
    /// policy: a moved prop is put back on its spot once it has lain still <see cref="PropQuietSeconds"/> with nobody near, after
    /// <see cref="PropBlockSeconds"/> when it lies on a road, after <see cref="PropMaxAwaySeconds"/> in any case, and when it strayed past
    /// <see cref="RallyLooseProps.Reach"/> (never while a kart is on its spot or on it).</summary>
    private void PropsTick()
    {
        if (_lb.Length == 0) return;
        for (int i = 0; i < N; i++) if (_propCd[i] > 0) _propCd[i]--;
        PropsCritters();
        var items = _loose.Items;
        for (int p = 0; p < _lb.Length; p++)
        {
            var b = _lb[p];
            if (!b.Moved || b.Awake) continue;
            var d = items[p];
            b.Rest++;
            float hx = b.X - d.X, hz = b.Z - d.Z, dpsi = RallyTrackModel.Wrap(b.Psi - d.Psi);
            if (hx * hx + hz * hz < 0.05f * 0.05f && MathF.Abs(dpsi) < 0.02f) { PropHome(p); continue; }
            if (b.Rest < (int)(PropBlockSeconds * Hz)) continue;
            bool strayed = hx * hx + hz * hz > RallyLooseProps.Reach * RallyLooseProps.Reach;
            bool block = PropOnRoad(p);
            bool quiet = b.Rest >= (int)(PropQuietSeconds * Hz) && !KartWithin(b.X, b.Z, PropQuietRange) && !KartWithin(d.X, d.Z, PropQuietRange);
            bool due = strayed || block || quiet || b.Rest >= (int)(PropMaxAwaySeconds * Hz);
            if (due && !KartWithin(b.X, b.Z, d.Bound + 2.5f) && !KartWithin(d.X, d.Z, d.Bound + 2.5f)) PropHome(p);
        }
    }

    private bool KartWithin(float x, float z, float r)
    {
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is not (KS.Racing or KS.Finished)) continue;
            float dx = k.X - x, dz = k.Z - z;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    /// <summary>True when any part of the prop's long axis lies on a road surface (inside a road's edges) of any piece at its level.</summary>
    public bool PropOnRoad(int p)
    {
        var b = _lb[p]; var d = _loose.Items[p];
        float ax = MathF.Sin(b.Psi), az = -MathF.Cos(b.Psi);
        for (int j = -1; j <= 1; j++)
        {
            float x = b.X + ax * d.HalfLength * j, z = b.Z + az * d.HalfLength * j;
            foreach (var q in _pieces)
            {
                var tp = q.Project(x, z, -1, b.Y);
                if (tp.Dist > MathF.Abs(tp.D) + 0.5f || MathF.Abs(q.GroundHeight(tp) - b.Y + b.YOff) > 1.5f) continue;
                if (MathF.Abs(tp.D) < tp.Half + d.Radius + d.HalfWidth) return true;
            }
        }
        return false;
    }

    /// <summary>Puts a prop back on its spot, at rest.</summary>
    private void PropHome(int p)
    {
        var b = _lb[p]; var d = _loose.Items[p];
        if (b.Awake) Sleep(p);
        b.X = d.X; b.Z = d.Z; b.Y = d.Y; b.Psi = d.Psi; b.Roll = 0f; b.Vx = b.Vz = b.W = 0f;
        b.Moved = false; b.Rest = 0; b.Calm = 0; b.Seg = -1;
    }

    /// <summary>The critters shove the props in their way, by their masses (<see cref="PropCritterMass"/>). The critters themselves keep to their paths
    /// for now (their side of the contact is dropped); see <see cref="PropsTouchBody"/>.</summary>
    private void PropsCritters()
    {
        Span<CritterBody> bodies = stackalloc CritterBody[8];
        foreach (var piece in _pieces)
            foreach (var e in piece.Elements)
            {
                if (e.Critter is not { } c || c.Kind == RallyElementKind.Yeti) continue;
                int n = RallyCritters.Bodies(c, _t, bodies);
                float mc = PropCritterMass(c.Kind);
                for (int j = 0; j < n; j++)
                {
                    var cb = bodies[j];
                    var me = KartContact.Body.Circle(cb.R, mc, cb.X, cb.Z, cb.Vx, cb.Vz);
                    PropsTouchBody(ref me, float.NaN, cb.Bottom, cb.Top);
                }
            }
    }

    /// <summary>
    /// The loose props against any other body (a critter, later a dynamic one): every prop around it whose height band meets
    /// [<paramref name="bottom"/>, <paramref name="top"/>] (metres above the prop's ground; <paramref name="y"/> NaN = any level) is resolved against
    /// <paramref name="body"/> with <see cref="KartContact.ResolvePair"/> (both by their masses: give the body its own InvM, or 0 to make it
    /// unpushable). Touched props wake up; <paramref name="body"/> comes back with its own push, position and velocity. Returns the number of props
    /// touched. Call it once per tick (or substep) per body, after the bodies moved.
    /// </summary>
    internal int PropsTouchBody(ref KartContact.Body body, float y, float bottom, float top)
    {
        if (_lb.Length == 0) return 0;
        var items = _loose.Items;
        int touched = 0;
        foreach (int p in _loose.Near(body.X, body.Z))
        {
            var d = items[p]; var b = _lb[p];
            if (bottom >= d.Height || top <= 0f) continue;
            if (!float.IsNaN(y) && MathF.Abs(y - b.Y) > 1.5f) continue;
            float dx = b.X - body.X, dz = b.Z - body.Z, br = d.Bound + body.Bound;
            if (dx * dx + dz * dz >= br * br) continue;
            var pb = PropBody(p);
            if (!KartContact.ResolvePair(ref pb, ref body, out _)) continue;
            b.X = pb.X; b.Z = pb.Z; b.Vx = pb.Vx; b.Vz = pb.Vz; b.W = pb.W;
            Wake(p);
            PropFixed(p);
            touched++;
        }
        return touched;
    }

    /// <summary>A thrown item (snowball, curling stone...) against the props: true when it hit one, which takes the item's momentum by the masses.</summary>
    private bool ItemHitsProp(Proj pj)
    {
        if (_lb.Length == 0) return false;
        var items = _loose.Items;
        float m = pj.Type switch { RallyItems.PjSnowball => 0.05f, RallyItems.PjCurling => 0.35f, _ => 0.1f };
        foreach (int p in _loose.Near(pj.X, pj.Z))
        {
            var b = _lb[p]; var d = items[p];
            if (pj.Y < b.Y - 0.5f || pj.Y > b.Y + d.Height + 0.3f) continue;
            float dx = b.X - pj.X, dz = b.Z - pj.Z, br = d.Bound + 0.3f;
            if (dx * dx + dz * dz >= br * br) continue;
            if (!KartContact.Manifold(PropBody(p), KartContact.Body.Circle(0.3f, 1f, pj.X, pj.Z, 0f, 0f), out float nx, out float nz, out _, out _, out _)) continue;
            float rel = (b.Vx - pj.Vx) * nx + (b.Vz - pj.Vz) * nz;
            if (rel < 0f)
            {
                float dv = -rel * (1f + RallyLooseProps.Bounce(d.Kind)) * m / (m + d.Mass);
                b.Vx += nx * dv; b.Vz += nz * dv;
                // an off-centre hit turns it
                float rx = pj.X - b.X, rz = pj.Z - b.Z, l = 2f * (d.HalfLength + d.Radius);
                b.W += (rx * nz - rz * nx) * -dv * 12f / MathF.Max(0.5f, l * l);
                Wake(p);
            }
            return true;
        }
        return false;
    }

    /// <summary>The moved props on the wire (<see cref="RallyFrame.Lp"/>): six integers each, [index, dx cm, dz cm, dy cm, art yaw change mrad, roll
    /// crad], the change of the collider centre and of the art's yaw from the spot; null when every prop is on its spot.</summary>
    private int[]? LooseWire()
    {
        List<int>? w = null;
        var items = _loose.Items;
        for (int p = 0; p < _lb.Length; p++)
        {
            var b = _lb[p];
            if (!b.Moved) continue;
            var d = items[p];
            (w ??= new()).Add(p);
            w.Add((int)MathF.Round((b.X - d.X) * 100f));
            w.Add((int)MathF.Round((b.Z - d.Z) * 100f));
            w.Add((int)MathF.Round((b.Y - d.Y) * 100f));
            w.Add((int)MathF.Round(-RallyTrackModel.Wrap(b.Psi - d.Psi) * 1000f));
            w.Add((int)MathF.Round(b.Roll * 100f));
        }
        return w?.ToArray();
    }

    // ---------------- bots ----------------

    /// <summary>The loose props as circles for the bots' look-ahead (<see cref="TrunkAhead"/>): up to three along a log, one for a stone or a present.</summary>
    private int LooseCircles(float x, float z, Span<(float X, float Z, float R, float Y, float Top, int Id)> outC)
    {
        int n = 0;
        if (_lb.Length == 0) return 0;
        var items = _loose.Items;
        foreach (int p in _loose.Near(x, z))
        {
            var b = _lb[p]; var d = items[p];
            float ax = MathF.Sin(b.Psi), az = -MathF.Cos(b.Psi), r = d.Radius + d.HalfWidth;
            int parts = d.HalfLength > 1f ? 3 : 1;
            for (int j = 0; j < parts && n < outC.Length; j++)
            {
                float off = parts == 1 ? 0f : (j - 1) * d.HalfLength;
                outC[n++] = (b.X + ax * off, b.Z + az * off, parts == 1 ? r + d.HalfLength : r + d.HalfLength * 0.35f, b.Y, b.Y + d.Height, 100000 + p * 3 + j);
            }
        }
        return n;
    }
}
