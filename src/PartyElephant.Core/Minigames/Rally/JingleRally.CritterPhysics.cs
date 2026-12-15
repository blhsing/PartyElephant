using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// Critters as dynamic bodies. Every being walks its scripted route (RallyCritters: a pure function of the clock) until something knocks it:
// a kart, an item in play, another knocked being, or anything that calls PushCritters (the shared contact hook: a position, a radius, a mass
// and a velocity). A knocked being leaves its route by a displacement it carries: it is thrown (an impulse by mass: a reindeer barely
// stumbles, a penguin is bowled), flies, tumbles, lands and slides on the snow; after its reaction it gets up and walks back onto its route,
// where the displacement is gone and it sleeps again (no cost). Each knock is deterministic (tick-stepped, no randomness but seeded hashes).
// The TV and the phone get the knocked beings in the frames (RallyFrame.Cr, RallyView.Cr) and play the matching hit and recovery animation.
public partial class JingleRally
{
    /// <summary>Physics numbers of a critter kind (masses relative to a 1.0 kart; <see cref="RallyCars.Mass"/> runs 0.7 to 1.6).</summary>
    public readonly record struct CritterPhys(float Mass, float Radius, float Friction, float Bounce, float Pop, float MaxKnock, float React, float WalkBack, float Spring = 0f);

    /// <summary>Per kind: mass, push radius (m), sliding friction (share of g), bounce on landing, upward share of a knock, the most a knock
    /// throws it (m/s), the reaction time before it gets up (s), the walk back to its route (m/s), and for the bauble the rope's spring (1/s²).</summary>
    public static CritterPhys PhysOf(RallyElementKind k, int slot = 0) => k switch
    {
        RallyElementKind.ReindeerCrossing => new(1.8f, 1.05f, 0.85f, 0.1f, 0.18f, 4.5f, 1.9f, 3.2f),
        RallyElementKind.PenguinParade => new(0.25f, 0.55f, 0.22f, 0.35f, 0.32f, 10f, 2.4f, 3.4f),
        RallyElementKind.ToySoldiers => new(0.35f, 0.55f, 0.45f, 0.4f, 0.5f, 9f, 2.1f, 3.6f),
        RallyElementKind.SnowmanRoller => new(6f, 1.05f, 0.9f, 0.1f, 0.2f, 2.5f, 2.6f, 2.2f),       // a 3.3 m snowman: far heavier than a kart, a hard hit knocks its head off
        RallyElementKind.ElfThrower => slot == 0 ? new(0.4f, 0.45f, 0.5f, 0.35f, 0.5f, 9f, 2.0f, 3.6f) : new(0.3f, 0.9f, 0.4f, 0.4f, 0.65f, 12f, 1.4f, 40f),
        RallyElementKind.Yeti => new(8f, 1.2f, 1.2f, 0f, 0f, 1.2f, 1.4f, 2f),
        RallyElementKind.PendulumGate => new(0.7f, 1.3f, 0f, 0f, 0f, 7f, 2.5f, 0f, 7f),
        _ => new(1f, 1f, 1f, 0f, 0f, 3f, 1f, 2f),
    };

    /// <summary>The knock state of one being. <see cref="Since"/> &lt; 0: calm, on its route.</summary>
    private sealed class Knock
    {
        public float Dx, Dz, Dy, Vx, Vz, Vy, Tumble, Spin, Ax, Az, Since = -1f;
        public int Variant, Cd;
        public bool Back;
    }

    /// <summary>The beings of one critter element that can be knocked: its slots (a herd's animals; the snowman and its ball; the elf and its present;
    /// the yeti; the bauble) with their knock state.</summary>
    private sealed class CritterBodies
    {
        public RallyElementRt E = null!;
        public RallyTrackModel Piece = null!;
        public Knock[] K = [];
        public CritterBeing[] Beings = [];
        public float Limit;          // the farthest (m) a knocked being may lie from the road centre (the verge's end, or its queue if that is further)
        public bool Any;             // a slot is knocked (else the element costs nothing a tick)
    }

    private CritterBodies[]? _cbod;
    /// <summary>Seconds after its reaction by which a knocked being is home whatever happened (it is eased back onto its route after that).</summary>
    public const float RecoverCap = 6f;
    /// <summary>Seconds after a knock in which a being is only shoved (at <see cref="GraceShare"/> of the push) and not knocked again.</summary>
    public const float KnockGrace = 1.25f, GraceShare = 0.35f;
    /// <summary>A being thrown this hard (m/s) counts as knocked (a lighter touch only nudges it on its way).</summary>
    public const float KnockMin = 1.2f;
    private const float CritG = 22f;           // the sim's gravity (Gravity)

    private CritterBodies[] CBodies()
    {
        if (_cbod is not null) return _cbod;
        var list = new List<CritterBodies>();
        foreach (var p in _pieces)
            foreach (var e in p.Elements)
            {
                if (e.Critter is not { } c) continue;
                int slots = RallyCritters.IsHerd(c.Kind) ? Math.Max(1, c.Count) : c.Kind is RallyElementKind.SnowmanRoller or RallyElementKind.ElfThrower ? 2 : 1;
                var cb = new CritterBodies { E = e, Piece = p, K = new Knock[slots], Beings = new CritterBeing[Math.Max(1, RallyCritters.BeingCount(c))] };
                for (int i = 0; i < slots; i++) cb.K[i] = new Knock();
                var pc = p.PositionAt(e.Smid, 0f); int sec = p.Project(pc.X, pc.Z, -1, pc.Y).Section;
                float queue = RallyCritters.IsHerd(c.Kind) ? c.Wait + (Math.Max(1, c.Count) - 1) * c.Spacing : c.Half + RallyCritters.YetiOut;
                cb.Limit = MathF.Max(p.VergeLimit(sec, c.Half) - 0.6f, queue + 1f);
                list.Add(cb);
            }
        return _cbod = list.ToArray();
    }

    /// <summary>Where slot <paramref name="b"/> of the critter is on its route now (before its knock), its route velocity, and whether it can be pushed
    /// at all now (the snowball rolls on regardless; a present only while it lies on the road; nothing in an empty slot).</summary>
    private static bool SlotAt(CritterBodies cb, float t, int b, out float x, out float z, out float vx, out float vz)
    {
        var c = cb.E.Critter!;
        x = z = vx = vz = 0f;
        switch (c.Kind)
        {
            case RallyElementKind.ReindeerCrossing:
            case RallyElementKind.PenguinParade:
            case RallyElementKind.ToySoldiers:
                {
                    int n = RallyCritters.Beings(c, t, cb.Beings);
                    if (b >= n) return false;
                    var be = cb.Beings[b];
                    x = be.X; z = be.Z;
                    if (be.State == 2) { var (cn, _) = RallyCritters.CycleAt(c, t); float v = c.Speed * ((cn & 1) == 0 ? 1f : -1f); vx = c.Nx * v; vz = c.Nz * v; }
                    return true;
                }
            case RallyElementKind.PendulumGate:
                {
                    var (lat, _, vl) = RallyCritters.Bauble(c, t);
                    (x, z) = c.World(lat, 0f); vx = c.Nx * vl; vz = c.Nz * vl;
                    return true;
                }
            case RallyElementKind.ElfThrower when b == 1:
                {
                    int ps = RallyCritters.Present(c, t, out float lat, out float along, out _);
                    if (ps is not (2 or 3) && cb.K[1].Since < 0f) return false;
                    (x, z) = c.World(lat, along);
                    return true;
                }
            case RallyElementKind.SnowmanRoller when b == 1: return false;
            default:
                {
                    RallyCritters.Beings(c, t, cb.Beings);
                    x = cb.Beings[0].X; z = cb.Beings[0].Z;
                    return true;
                }
        }
    }

    /// <summary>
    /// The shared contact hook: something of <paramref name="mass"/> (a kart is about 1) at (x, z), <paramref name="y"/> over the ground, radius
    /// <paramref name="r"/>, moving at (vx, vz), touches whatever critter beings it overlaps on the road near it: each is thrown by the impulse of the
    /// contact (by the two masses) and pushed out of it. Returns how many beings it knocked. Logs, items and karts all come through here.
    /// </summary>
    public int PushCritters(float x, float z, float y, float r, float vx, float vz, float mass, int by = -1)
    {
        var all = CBodies();
        int hit = 0;
        foreach (var cb in all)
        {
            var e = cb.E; var c = e.Critter!;
            float ex = x - c.Ox, ez = z - c.Oz;
            if (ex * ex + ez * ez > (cb.Limit + 16f) * (cb.Limit + 16f) || MathF.Abs(y - c.Oy) > 6f) continue;
            for (int b = 0; b < cb.K.Length; b++)
                if (PushSlot(cb, b, x, z, y - c.Oy, r, vx, vz, mass)) { hit++; if (by >= 0) Emit("knock", by, (int)c.Kind); }
        }
        return hit;
    }

    /// <summary>One contact: true when the being is knocked by it (not just nudged).</summary>
    private bool PushSlot(CritterBodies cb, int b, float x, float z, float above, float r, float vx, float vz, float mass) =>
        PushSlot(cb, b, x, z, above, r, vx, vz, mass, out _, out _, out _, out _);

    /// <summary>The beings that are solid bodies to a kart itself (the kart is moved out of them and takes its side of the impulse): the snowman, the
    /// elf and the yeti, which have no hit body of their own (RallyCritters.Bodies). The phone predicts the same contact (rallycritters.js standingContact).</summary>
    public static bool StandsSolid(RallyElementKind k, int slot) => slot == 0 && k is RallyElementKind.SnowmanRoller or RallyElementKind.ElfThrower or RallyElementKind.Yeti;

    /// <summary>Height (m) of a being's body over its ground: what a kart meets (a herd's animals as the sim's hit bodies; the standing ones as drawn).</summary>
    private static float BeingTopOf(RallyElementKind k, int slot) => RallyCritters.IsHerd(k) ? RallyCritters.BeingTop(k) : k switch
    {
        RallyElementKind.SnowmanRoller => 3.1f, RallyElementKind.Yeti => 3.3f, RallyElementKind.ElfThrower => slot == 0 ? 1.8f : 1.2f, _ => 2.2f,
    };

    /// <summary>One contact, with the pusher's side of it: <paramref name="kSepX"/>/<paramref name="kSepZ"/> how far the pusher is moved out of the being
    /// (its share of the overlap by the masses: a heavy being stays put and the pusher goes round it) and <paramref name="kJx"/>/<paramref name="kJz"/> the
    /// impulse on the pusher (its velocity change times its mass; zero when the being was not hit this time). True when the being is knocked.</summary>
    private bool PushSlot(CritterBodies cb, int b, float x, float z, float above, float r, float vx, float vz, float mass,
        out float kSepX, out float kSepZ, out float kJx, out float kJz)
    {
        kSepX = kSepZ = kJx = kJz = 0f;
        var c = cb.E.Critter!;
        var kn = cb.K[b];
        if (!SlotAt(cb, _t, b, out float bx, out float bz, out float bvx, out float bvz)) return false;
        var ph = PhysOf(c.Kind, b);
        float px = bx + kn.Dx, pz = bz + kn.Dz;
        float top = BeingTopOf(c.Kind, b), bottom = kn.Dy;
        if (c.Kind == RallyElementKind.PendulumGate) { var (_, h, _) = RallyCritters.Bauble(c, _t); bottom = h - c.Radius; top = h + c.Radius; }
        if (above > top + kn.Dy || above + 1.3f < bottom) return false;
        float dx = px - x, dz = pz - z, rr = r + ph.Radius, d2 = dx * dx + dz * dz;
        if (d2 >= rr * rr) return false;
        float d = MathF.Sqrt(d2);
        float nx, nz;
        if (d < 1e-3f) { nx = vx; nz = vz; float l = MathF.Sqrt(nx * nx + nz * nz); if (l < 1e-3f) { nx = c.Nx; nz = c.Nz; } else { nx /= l; nz /= l; } }
        else { nx = dx / d; nz = dz / d; }
        // the two out of each other by their masses: a heavy being stays put and the pusher is moved round it (it cannot pass through)
        float sep = rr - d, mb = ph.Mass, mp = MathF.Max(mass, 0.05f), shareB = mp / (mp + mb);
        kn.Dx += nx * sep * shareB; kn.Dz += nz * sep * shareB;
        kSepX = -nx * sep * (1f - shareB); kSepZ = -nz * sep * (1f - shareB);
        // the impulse along the contact normal by the two masses (restitution 0.3), the being's own velocity = its route's plus its knock's
        float wvx = bvx + kn.Vx, wvz = bvz + kn.Vz;
        float vrel = (vx - wvx) * nx + (vz - wvz) * nz;
        if (vrel <= 0f || kn.Cd > 0) return false;
        float j = 1.3f * vrel / (1f / mp + 1f / mb);
        float dv = MathF.Min(j / mb, ph.MaxKnock);           // past this the being digs into the snow: the rest of the push goes into the ground
        kJx = -nx * j; kJz = -nz * j;
        // the knock carries a little of the pusher's direction of travel too (a kart bowls a penguin ahead of it, not straight sideways)
        float sp = MathF.Sqrt(vx * vx + vz * vz);
        float fx = nx, fz = nz;
        if (sp > 1f) { fx = 0.65f * nx + 0.35f * vx / sp; fz = 0.65f * nz + 0.35f * vz / sp; float l = MathF.Sqrt(fx * fx + fz * fz); fx /= l; fz /= l; }
        // a being knocked moments ago (KnockGrace) is only shoved, at a third of the push, and its reaction is not started again: a stream of karts
        // cannot juggle a penguin round the road for a minute
        if (kn.Since >= 0f && kn.Since < KnockGrace && !kn.Back && ph.Spring == 0f)
        {
            kn.Vx += fx * dv * GraceShare; kn.Vz += fz * dv * GraceShare;
            kn.Cd = 12;
            return false;
        }
        kn.Vx += fx * dv; kn.Vz += fz * dv;
        kn.Cd = 12;
        if (dv < KnockMin && kn.Since < 0f) { kn.Since = ph.React * 0.6f; kn.Back = false; return false; }    // a nudge: it steps aside and walks back
        if (ph.Spring > 0f) { kn.Since = 0f; kn.Back = false; return true; }                                   // the bauble swings wildly on its rope
        kn.Vy = MathF.Max(kn.Vy, MathF.Min(7f, ph.Pop * dv));
        kn.Spin = dv / MathF.Max(0.4f, ph.Radius) * (0.8f + 0.4f * Hash01(c.Index, b, TickNo));
        kn.Ax = -fz; kn.Az = fx;                                                                              // it tumbles away from the push
        kn.Since = 0f; kn.Back = false;
        kn.Variant = (int)(Hash01(c.Index * 31 + b, TickNo, 7) * 3f) % 3;
        cb.Any = true;
        return true;
    }

    private static float Hash01(int a, int b, int c)
    {
        unchecked
        {
            uint h = (uint)(a * 374761393 + b * 668265263 + c * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>A kart touches the critter element: every being it overlaps is pushed by it (its mass, its speed). Called each substep with the kart.</summary>
    private void PushByKart(int i, Kart k, RallyElementRt e, float above, float vx, float vz, bool hitNow = false)
    {
        var all = CBodies();
        foreach (var cb in all)
        {
            if (cb.E != e) continue;
            int hit = 0;
            for (int b = 0; b < cb.K.Length; b++)
            {
                if (PushSlot(cb, b, k.X, k.Z, above, KartRadius, vx, vz, k.Car.Weight_, out float sx, out float sz, out float jx, out float jz)) hit++;
                // the kart's side: out of the being (never through it), and its velocity changed by the impulse (a snowman stops it and throws it
                // back, a penguin costs it a little speed); a critter hit that already spun the kart out this substep leaves its speed to that
                // only the standing critters (the snowman, the elf, the yeti) are bodies to the kart itself: a herd's animal meets it through its hit
                // (RallyCritters.Bodies: the spin or the bump, which the phone predicts too) and is thrown aside by it, never driven through
                if (!StandsSolid(e.Kind, b)) continue;
                k.X += sx; k.Z += sz;
                if (!hitNow && (jx != 0f || jz != 0f))
                {
                    float m = k.Car.Weight_;
                    k.Vx += jx / m; k.Vz += jz / m;
                    if (jx * jx + jz * jz > 64f) { if (k.Drifting) EndDrift(i, false); Haptic(i, Haptics.Bump, 0.8f); Emit("bump", i, (int)MathF.Sqrt(jx * jx + jz * jz)); }
                }
            }
            if (hit > 0) { cb.Any = true; Emit("knock", i, (int)e.Kind); }
            return;
        }
    }

    /// <summary>Once per tick: every knocked being flies, lands, slides, knocks the others of its critter it runs into, then gets up and walks back
    /// onto its route; calm ones cost nothing.</summary>
    private void CritterPhysicsTick()
    {
        var all = CBodies();
        float dt = Dt;
        foreach (var cb in all)
        {
            if (!cb.Any) continue;
            var c = cb.E.Critter!;
            bool any = false;
            for (int b = 0; b < cb.K.Length; b++)
            {
                var kn = cb.K[b];
                if (kn.Cd > 0) kn.Cd--;
                if (kn.Since < 0f) continue;
                any = true;
                var ph = PhysOf(c.Kind, b);
                kn.Since += dt;
                if (ph.Spring > 0f)
                {
                    // the bauble: a damped spring back onto its swing (damping 2.4/s: a few wild swings, settled within about 3 s); after its
                    // reaction the rest is eased out, so a slow wobble never keeps it off its swing (it rang on for 10 s with a weaker damping)
                    kn.Vx += (-ph.Spring * kn.Dx - 2.4f * kn.Vx) * dt; kn.Vz += (-ph.Spring * kn.Dz - 2.4f * kn.Vz) * dt;
                    kn.Dx += kn.Vx * dt; kn.Dz += kn.Vz * dt;
                    if (kn.Since > ph.React) { float k = MathF.Max(0f, 1f - 4f * dt); kn.Dx *= k; kn.Dz *= k; kn.Vx *= k; kn.Vz *= k; }
                    if (kn.Since > ph.React && kn.Dx * kn.Dx + kn.Dz * kn.Dz < 0.003f && kn.Vx * kn.Vx + kn.Vz * kn.Vz < 0.01f) Calm(kn);
                    continue;
                }
                bool air = kn.Dy > 0f || kn.Vy > 0f;
                if (air)
                {
                    kn.Vy -= CritG * dt; kn.Dy += kn.Vy * dt;
                    if (kn.Dy <= 0f)
                    {
                        kn.Dy = 0f;
                        kn.Vy = -kn.Vy * ph.Bounce;
                        if (kn.Vy < 1f) kn.Vy = 0f;
                    }
                }
                else
                {
                    // sliding on the snow: friction against the knock's velocity
                    float v = MathF.Sqrt(kn.Vx * kn.Vx + kn.Vz * kn.Vz);
                    if (v > 0f) { float nv = MathF.Max(0f, v - ph.Friction * CritG * dt); kn.Vx *= nv / v; kn.Vz *= nv / v; }
                    kn.Spin *= MathF.Max(0f, 1f - 3.5f * dt);
                }
                kn.Tumble += kn.Spin * dt;
                if (!kn.Back)
                {
                    kn.Dx += kn.Vx * dt; kn.Dz += kn.Vz * dt;
                    if (kn.Since >= ph.React && !air && kn.Vx * kn.Vx + kn.Vz * kn.Vz < 0.25f) { kn.Back = true; kn.Vx = kn.Vz = 0f; kn.Spin = 0f; kn.Tumble = Wrap(kn.Tumble); }
                }
                else
                {
                    // up and walking back onto its route; the tumble rights itself in the first half second
                    kn.Tumble *= MathF.Max(0f, 1f - 6f * dt);
                    if (MathF.Abs(kn.Tumble) < 0.02f) kn.Tumble = 0f;
                    float d = MathF.Sqrt(kn.Dx * kn.Dx + kn.Dz * kn.Dz), step = ph.WalkBack * dt;
                    if (d <= step) { kn.Dx = kn.Dz = 0f; if (kn.Tumble == 0f && kn.Dy == 0f) Calm(kn); }
                    else { kn.Dx -= kn.Dx / d * step; kn.Dz -= kn.Dz / d * step; }
                }
                // a being that has not made it back long after its reaction (pinned, or its way back blocked) is eased home over half a second
                if (kn.Since > ph.React + RecoverCap)
                {
                    float k = MathF.Max(0f, 1f - 6f * dt);
                    kn.Dx *= k; kn.Dz *= k; kn.Dy *= k; kn.Tumble *= k; kn.Vx = kn.Vz = kn.Vy = kn.Spin = 0f; kn.Back = true;
                    if (kn.Dx * kn.Dx + kn.Dz * kn.Dz < 0.0025f) Calm(kn);
                }
                KeepOnGround(cb, b, kn);
            }
            // knocked beings run into the others of the same critter (skittles): an elastic push between equal masses
            if (RallyCritters.IsHerd(c.Kind)) Skittles(cb);
            cb.Any = any;
        }
    }

    private static float Wrap(float a) { a %= MathF.Tau; if (a > MathF.PI) a -= MathF.Tau; else if (a < -MathF.PI) a += MathF.Tau; return a; }

    private static void Calm(Knock kn) { kn.Dx = kn.Dz = kn.Dy = kn.Vx = kn.Vz = kn.Vy = kn.Tumble = kn.Spin = 0f; kn.Since = -1f; kn.Back = false; }

    /// <summary>A knocked being never leaves the ground it may stand on: across the road no farther out than the verge's end (or its own queue),
    /// along it within 14 m of the critter; at the edge it stops (no being is ever in a wall, a cliff or under the road).</summary>
    private void KeepOnGround(CritterBodies cb, int b, Knock kn)
    {
        var c = cb.E.Critter!;
        if (!SlotAt(cb, _t, b, out float bx, out float bz, out _, out _)) { Calm(kn); return; }
        float px = bx + kn.Dx - c.Ox, pz = bz + kn.Dz - c.Oz;
        float lat = px * c.Nx + pz * c.Nz, along = px * c.Tx + pz * c.Tz;
        float cl = Math.Clamp(lat, -cb.Limit, cb.Limit), ca = Math.Clamp(along, -14f, 14f);
        if (cl == lat && ca == along) return;
        kn.Dx += c.Nx * (cl - lat) + c.Tx * (ca - along);
        kn.Dz += c.Nz * (cl - lat) + c.Tz * (ca - along);
        // it stops against the edge (the velocity into it is gone)
        if (cl != lat) { float vn = kn.Vx * c.Nx + kn.Vz * c.Nz; kn.Vx -= vn * c.Nx; kn.Vz -= vn * c.Nz; }
        if (ca != along) { float vt = kn.Vx * c.Tx + kn.Vz * c.Tz; kn.Vx -= vt * c.Tx; kn.Vz -= vt * c.Tz; }
    }

    private void Skittles(CritterBodies cb)
    {
        var c = cb.E.Critter!;
        var ph = PhysOf(c.Kind);
        int n = cb.K.Length;
        Span<float> xs = stackalloc float[n], zs = stackalloc float[n];
        Span<bool> ok = stackalloc bool[n];
        for (int b = 0; b < n; b++) { ok[b] = SlotAt(cb, _t, b, out float x, out float z, out _, out _); xs[b] = x + cb.K[b].Dx; zs[b] = z + cb.K[b].Dz; }
        float rr = 2f * ph.Radius * 0.85f;
        for (int a = 0; a < n; a++)
        {
            var ka = cb.K[a];
            if (!ok[a] || ka.Since < 0f || ka.Back) continue;
            float va2 = ka.Vx * ka.Vx + ka.Vz * ka.Vz;
            if (va2 < 1f) continue;
            for (int b = 0; b < n; b++)
            {
                if (b == a || !ok[b]) continue;
                float dx = xs[b] - xs[a], dz = zs[b] - zs[a], d2 = dx * dx + dz * dz;
                if (d2 >= rr * rr || d2 < 1e-6f) continue;
                float d = MathF.Sqrt(d2), nx = dx / d, nz = dz / d;
                var kb = cb.K[b];
                float vrel = (ka.Vx - kb.Vx) * nx + (ka.Vz - kb.Vz) * nz;
                if (vrel <= 0f) continue;
                // equal masses, restitution 0.6: most of the push goes on, the thrower slows
                float j = 0.8f * vrel;
                ka.Vx -= j * nx; ka.Vz -= j * nz; kb.Vx += j * nx; kb.Vz += j * nz;
                float sep = (rr - d) * 0.5f;
                ka.Dx -= nx * sep; ka.Dz -= nz * sep; kb.Dx += nx * sep; kb.Dz += nz * sep;
                if (j >= KnockMin && (kb.Since < 0f || kb.Back || kb.Since >= KnockGrace))
                {
                    kb.Since = 0f; kb.Back = false;
                    kb.Vy = MathF.Max(kb.Vy, MathF.Min(6f, ph.Pop * j));
                    kb.Spin = j / MathF.Max(0.4f, ph.Radius); kb.Ax = -nz; kb.Az = nx;
                    kb.Variant = (int)(Hash01(c.Index * 31 + b, TickNo, 11) * 3f) % 3;
                }
            }
        }
    }

    /// <summary>The knocked beings of every critter (for the TV frame), or of the critters within <paramref name="range"/> m of (x, z) (phone view);
    /// null when every being is on its route.</summary>
    private RallyCritKnock[]? CritKnockWire(float x = 0f, float z = 0f, float range = -1f)
    {
        if (_cbod is null) return null;
        List<RallyCritKnock>? list = null;
        foreach (var cb in _cbod)
        {
            if (!cb.Any) continue;
            var c = cb.E.Critter!;
            if (range > 0f) { float dx = c.Ox - x, dz = c.Oz - z; if (dx * dx + dz * dz > range * range) continue; }
            for (int b = 0; b < cb.K.Length; b++)
            {
                var kn = cb.K[b];
                if (kn.Since < 0f) continue;
                (list ??= new()).Add(new RallyCritKnock(cb.Piece.PieceIndex, cb.E.Index, b, R2(kn.Dx), R2(kn.Dz), R2(kn.Dy), R2(kn.Tumble), R3(MathF.Atan2(kn.Ax, -kn.Az)),
                    R2(kn.Since), kn.Back ? 1 : 0, kn.Variant));
            }
        }
        return list?.ToArray();
    }

    /// <summary>Tests and tools: the knock of slot <paramref name="b"/> of the critter element (displacement, lift, tumble, seconds since the hit; Since &lt; 0 = calm).</summary>
    public (float Dx, float Dz, float Dy, float Tumble, float Since, bool Back) DebugKnock(RallyElementRt e, int b)
    {
        foreach (var cb in CBodies())
            if (cb.E == e) { var k = cb.K[b]; return (k.Dx, k.Dz, k.Dy, k.Tumble, k.Since, k.Back); }
        return (0f, 0f, 0f, 0f, -1f, false);
    }

    /// <summary>The ground limit of a critter's knocked beings (m from the road centre), for tests.</summary>
    public float DebugKnockLimit(RallyElementRt e) => CBodies().First(cb => cb.E == e).Limit;

    /// <summary>Dev only (screenshots: the TV's <c>--rally-critshots-at=S</c>, the server's <c>--rally-critshow S</c>): environment variable
    /// <c>RALLY_CRIT_SHOW</c> = seconds into a race at which the first kart is put 7 m before the snowman on its line at 18 m/s and driven straight
    /// into it with the gas held for 1.5 s. Unset (every real game): nothing.</summary>
    public static float CritShowAt { get; set; } = float.TryParse(Environment.GetEnvironmentVariable("RALLY_CRIT_SHOW"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out float cs) ? cs : -1f;
    private int _critShowUntil = -1;

    private void CritShowcase(PlayerInput[] inputs)
    {
        if (CritShowAt < 0f || Practice || N == 0) return;
        if (TickNo == (int)(CritShowAt * Hz))
        {
            foreach (var p in _pieces)
                foreach (var e in p.Elements)
                    if (e.Critter is { Kind: RallyElementKind.SnowmanRoller } c && p.Parent is null)
                    {
                        DebugPlace(P[0].PlayerId, p.RelToStart(e.Smid - 7f), c.Side * (c.Half + RallyCritters.SnowmanOut), 18f);
                        Console.WriteLine($"[critshow] t={_t:F1} kart {P[0].PlayerId} placed 7 m before the snowman (s {e.Smid:F0}, lat {c.Side * (c.Half + RallyCritters.SnowmanOut):F1})");
                        _critShowUntil = TickNo + (int)(1.5f * Hz);
                    }
        }
        if (_critShowUntil > TickNo)
        {
            // steered at the snowman (the road curves there)
            var k = _k[0];
            float steer = 0f;
            foreach (var p in _pieces)
                foreach (var e in p.Elements)
                    if (e.Critter is { Kind: RallyElementKind.SnowmanRoller } c && p.Parent is null)
                    {
                        var (sx, sz) = c.World(c.Side * (c.Half + RallyCritters.SnowmanOut), 0f);
                        steer = Math.Clamp(RallyTrackModel.Wrap(MathF.Atan2(sx - k.X, -(sz - k.Z)) - k.Psi) * 2.5f, -1f, 1f);
                    }
            inputs[0] = new PlayerInput(steer, 0f, Buttons.A, 0f, 0f, 0f, inputs[0].Seq);
        }
    }

    /// <summary>A hit body of the critter where its being really is: moved by its knock (and lifted while it flies), at its route's plus its knock's velocity.</summary>
    private CritterBody KnockedBody(RallyElementRt e, in CritterBody body)
    {
        if (body.B < 0 || _cbod is null) return body;
        foreach (var cb in _cbod)
        {
            if (cb.E != e) continue;
            if (!cb.Any || body.B >= cb.K.Length) return body;
            var kn = cb.K[body.B];
            if (kn.Since < 0f) return body;
            return body with { X = body.X + kn.Dx, Z = body.Z + kn.Dz, Bottom = body.Bottom + kn.Dy, Top = body.Top + kn.Dy, Vx = body.Vx + kn.Vx, Vz = body.Vz + kn.Vz };
        }
        return body;
    }
}

/// <summary>A knocked critter being (TV frame and phone view): road piece P, element index E on it, slot B (a herd's animal; 0 the snowman, elf,
/// yeti or bauble; 1 the elf's present), its displacement from its route (Dx, Dz) and lift Dy (m), tumble angle Ta (rad) about the horizontal axis
/// whose heading is Th (0 = north, + clockwise; the being rolls away from what hit it), S seconds since the hit, Bk 1 while it walks back onto
/// its route, V the hit reaction variant 0..2.</summary>
public readonly record struct RallyCritKnock(int P, int E, int B, float Dx, float Dz, float Dy, float Ta, float Th, float S, int Bk, int V);
