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
    /// <summary>A prop below these (m/s, rad/s) for <see cref="PropSleepSeconds"/> sleeps (<see cref="LooseBodies"/>).</summary>
    public const float PropSleepSpeed = LooseBodies.SleepSpeed, PropSleepSpin = LooseBodies.SleepSpin, PropSleepSeconds = LooseBodies.SleepSeconds;

    private RallyLooseProps _loose = RallyLooseProps.Empty;
    /// <summary>The loose props of this race (their spots; <see cref="LoosePose"/> says where each is now).</summary>
    public RallyLooseProps Loose => _loose;

    /// <summary>The bodies (the shared <see cref="LooseBodies"/>: motion, friction, sleep, wire); each state's Tag is its road piece.</summary>
    private LooseBodies _lbs = new([], []);
    private LooseBodies.State[] _lb => _lbs.S;
    private static RallyTrackModel PieceOf(LooseBodies.State b) => (RallyTrackModel)b.Tag!;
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
        _lbs = new LooseBodies(items.Select(RallyLooseProps.ShapeOf).ToArray(), items.Select(d => (d.X, d.Y, d.Z, d.Psi)).ToArray(), RallyLooseProps.Reach);
        for (int p = 0; p < items.Length; p++)
        {
            var d = items[p]; var b = _lb[p];
            b.Tag = d.Piece >= 0 && d.Piece < _pieces.Length ? _pieces[d.Piece] : _m;
            float g = PropGround(b);
            b.YOff = float.IsNaN(g) ? 0f : d.Y - g;
        }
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
        // the road piece under the new place (the nearest one with ground there)
        float best = float.MaxValue;
        foreach (var q in _pieces)
        {
            var tq = q.Project(x, z, -1, b.Y);
            if (q.HasGroundAt(tq, _t) && tq.Dist < best) { best = tq.Dist; b.Tag = q; }
        }
        float g = PropGround(b);
        if (!float.IsNaN(g)) b.Y = g + b.YOff;
        _lbs.Placed(p);
        b.Moved = true; b.Rest = 0;
    }

    private float PropGround(LooseBodies.State b)
    {
        var m = PieceOf(b);
        var tp = m.Project(b.X, b.Z, b.Seg, b.Y);
        b.Seg = tp.Seg;
        if (!m.HasGroundAt(tp, _t)) return float.NaN;
        return m.GroundHeight(tp);
    }

    /// <summary>The ground under a prop for <see cref="LooseBodies.Step"/>: its road piece's ground and the friction share of the surface there.</summary>
    private bool PropGroundFn(int p, LooseBodies.State b, out float gy, out float friction)
    {
        var m = PieceOf(b);
        var tp = m.Project(b.X, b.Z, b.Seg, b.Y);
        b.Seg = tp.Seg;
        gy = 0f; friction = 0f;
        if (!m.HasGroundAt(tp, _t)) return false;
        gy = m.GroundHeight(tp);
        friction = RallyLooseProps.GroundFriction(m.SurfaceAt(tp));
        return true;
    }

    private void Wake(int p) => _lbs.Wake(p);
    private KartContact.Body PropBody(int p) => _lbs.Body(p);

    /// <summary>One substep of the awake props (<see cref="LooseBodies.Step"/>): move, ground friction (a log rolls across its length, slides along
    /// it), the ground under them, sleep. A prop with no ground under it (pushed off an edge) goes straight back to its spot.</summary>
    private void PropsStep(float dt)
    {
        if (_lbs.Awake.Count > 0) _lbs.Step(dt, Gravity, PropGroundFn, PropHome);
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
            var near = _lbs.Near(k.X, k.Z);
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
        foreach (int p in _lbs.Awake)
        {
            var b = _lb[p]; var d = items[p];
            foreach (int q in _lbs.Near(b.X, b.Z))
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
            if (_lbs.Take(p, cb[N + s])) PropFixed(p);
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
                if (KartContact.Manifold(me, ob, out float nx, out float nz, out float depth, out _, out _)) { _lbs.PushOut(p, nx, nz, depth); me = PropBody(p); }
            }
            foreach (int n in _rock.Near(lx, lz))
            {
                ref readonly var o = ref _rock.Items[n];
                if (b.Y + d.Height < o.Y0 - RallyTunnelRock.BelowReach || b.Y > o.Top) continue;
                if (KartContact.Manifold(me, RallyTunnelRock.Body(o), out float nx, out float nz, out float depth, out _, out _)) { _lbs.PushOut(p, nx, nz, depth); me = PropBody(p); }
            }
        }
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
            float hx = b.X - d.X, hz = b.Z - d.Z;
            if (_lbs.NearHome(p)) { PropHome(p); continue; }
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
    private void PropHome(int p) => _lbs.Home(p);

    /// <summary>Critters and props, both ways, once per tick: every critter being (where it really is: its route plus its knock, the critter physics'
    /// <c>SlotAt</c> and knock state, read only) against the props round it, as two bodies by their masses (<see cref="PhysOf"/>) through
    /// <see cref="KartContact.ResolvePair"/>. The prop keeps its side of the contact (it is shoved, it turns); the being's side goes through the critter
    /// physics' own hook (<see cref="PushCritters"/> at the contact point, with the prop's velocity and mass), so a rolling log bowls penguins over and a
    /// walking reindeer shoves a present aside. The yeti's snow is not a body.</summary>
    private void PropsCritters()
    {
        if (_lb.Length == 0) return;
        var items = _loose.Items;
        foreach (var cb in CBodies())
        {
            var c = cb.E.Critter!;
            if (c.Kind == RallyElementKind.Yeti) continue;
            for (int s = 0; s < cb.K.Length; s++)
            {
                if (!SlotAt(cb, _t, s, out float bx, out float bz, out float bvx, out float bvz)) continue;
                var kn = cb.K[s];
                var ph = PhysOf(c.Kind, s);
                float x = bx + kn.Dx, z = bz + kn.Dz;
                float bottom = kn.Dy, top = (RallyCritters.IsHerd(c.Kind) ? RallyCritters.BeingTop(c.Kind) : 2.2f) + kn.Dy;
                foreach (int p in _lbs.Near(x, z))
                {
                    var d = items[p]; var b = _lb[p];
                    float above = b.Y - c.Oy;
                    if (bottom - above >= d.Height || top - above <= 0f || MathF.Abs(above) > 6f) continue;
                    float dx = b.X - x, dz = b.Z - z, br = d.Bound + ph.Radius;
                    if (dx * dx + dz * dz >= br * br) continue;
                    var pb = PropBody(p);
                    var being = KartContact.Body.Circle(ph.Radius, ph.Mass, x, z, bvx + kn.Vx, bvz + kn.Vz);
                    float pvx = b.Vx, pvz = b.Vz;
                    if (!KartContact.ResolvePair(ref pb, ref being, out var ct)) continue;
                    if (_lbs.Take(p, pb)) PropFixed(p);
                    // the being's side through the critter physics' hook: the prop (its mass, its speed before the contact) touching it at the contact point
                    PushCritters(ct.Px, ct.Pz, b.Y + 0.3f, 0.05f, pvx, pvz, d.Mass);
                }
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
    internal int PropsTouchBody(ref KartContact.Body body, float y, float bottom, float top) =>
        _lb.Length == 0 ? 0 : _lbs.Touch(ref body, y, bottom, top, PropFixed);

    /// <summary>A thrown item (snowball, curling stone...) against the props: true when it hit one, which takes the item's momentum by the masses.</summary>
    private bool ItemHitsProp(Proj pj)
    {
        if (_lb.Length == 0) return false;
        var items = _loose.Items;
        float m = pj.Type switch { RallyItems.PjSnowball => 0.05f, RallyItems.PjCurling => 0.35f, _ => 0.1f };
        foreach (int p in _lbs.Near(pj.X, pj.Z))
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
    private int[]? LooseWire() => _lbs.Wire();

    // ---------------- dev: the shove showcase ----------------

    /// <summary>Dev only (screenshots: the TV's <c>--rally-propshots</c>): environment variable <c>RALLY_PROP_SHOW</c> = seconds into a race at which the
    /// lightest kart is put on the road at 7 m/s 4.5 m from the first log's free half (the half away from the hill its other end lies against), facing
    /// it, and driven into it for 0.4 s, steering at it against the Sugar lane's conveyor, then coasts (four seconds in all). Unset (every real game): nothing.</summary>
    private static readonly float PropShowAt = float.TryParse(Environment.GetEnvironmentVariable("RALLY_PROP_SHOW"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out float ps) ? ps : -1f;
    private int _showKart = -1, _showUntil;
    private float _showAx, _showAz;

    private void PropShowcase(PlayerInput[] inputs)
    {
        if (PropShowAt < 0f || Practice || _lb.Length == 0) return;
        if (TickNo == (int)(PropShowAt * Hz))
        {
            int p = Array.FindIndex(_loose.Items, x => x.Kind == RallyLooseKind.Log);
            if (p < 0) return;
            var d = _loose.Items[p];
            var m = _pieces[Math.Max(0, d.Piece)];
            float ax = MathF.Sin(d.Psi), az = -MathF.Cos(d.Psi);
            var tc = m.Project(d.X, d.Z, -1, d.Y);
            float rx = -tc.Nx * MathF.Sign(tc.D), rz = -tc.Nz * MathF.Sign(tc.D);            // towards the road
            _showAx = d.X - ax * 0.9f; _showAz = d.Z - az * 0.9f;                              // the free half
            float sx = _showAx + rx * 4.5f, sz = _showAz + rz * 4.5f;
            var tp = m.Project(sx, sz, -1, d.Y);
            float sd = tp.D;
            var pl = m.PositionAt(tp.S, sd);
            _showAx -= rx * 3f; _showAz -= rz * 3f;                                             // aim through it: on into the verge
            float want = MathF.Atan2(_showAx - pl.X, -(_showAz - pl.Z)), road = MathF.Atan2(pl.Tx, -pl.Tz);
            int i = 0;                                                                         // the lightest car (the same shove every run)
            for (int j = 1; j < N; j++) if (_k[j].Car.Weight_ < _k[i].Car.Weight_) i = j;
            if (m.Parent is null) DebugPlace(P[i].PlayerId, m.RelToStart(tp.S), sd, 7f, RallyTrackModel.Wrap(want - road));
            else DebugPlaceOnRoute(P[i].PlayerId, m.RouteId, tp.S, sd, 7f, RallyTrackModel.Wrap(want - road));
            _showKart = i; _showUntil = TickNo + 4 * Hz;
        }
        if (_showKart >= 0 && TickNo < _showUntil)
        {
            var k = _k[_showKart];
            float err = RallyTrackModel.Wrap(MathF.Atan2(_showAx - k.X, -(_showAz - k.Z)) - k.Psi);
            float dx = _showAx - k.X, dz = _showAz - k.Z;
            if (dx * dx + dz * dz < 9f) err *= 0.3f;        // at the log: on, pushing
            bool gas = TickNo < _showUntil - 4 * Hz + 24;          // 0.4 s of gas (it shoves the log), then it coasts
            inputs[_showKart] = new PlayerInput(Math.Clamp(err * 2f, -1f, 1f), 0f, gas ? Buttons.A : Buttons.None, 0f, 0f, 0f, inputs[_showKart].Seq);
        }
    }

    // ---------------- bots ----------------

    /// <summary>The loose props as circles for the bots' look-ahead (<see cref="TrunkAhead"/>): up to three along a log, one for a stone or a present.</summary>
    private int LooseCircles(float x, float z, Span<(float X, float Z, float R, float Y, float Top, int Id)> outC)
    {
        int n = 0;
        if (_lb.Length == 0) return 0;
        var items = _loose.Items;
        foreach (int p in _lbs.Near(x, z))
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
