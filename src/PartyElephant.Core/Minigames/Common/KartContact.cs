namespace PartyElephant.Core.Minigames;

/// <summary>
/// Body of one car (Jingle Rally and Jingle Pop share the six cars). Footprint, wheels and height are measured from the Blender cars
/// (<c>game/assets/minigames/rally/car_*.glb</c>, bumpers and wheels included); the centre of mass height is an estimate (low karts).
/// Mass is the car's <see cref="RallyCar.Weight_"/> (0.7..1.6, a relative unit); the moments of inertia are those of a solid box of the
/// footprint and height. The JavaScript port (<c>web/play/js/kartbody.js</c>) has the same table: change both.
/// </summary>
/// <param name="HalfLength">Half the length, nose to tail (m).</param><param name="HalfWidth">Half the width, outer wheel or body side (m).</param>
/// <param name="Height">Roof height above the floor for the tumble box (m; tall decorations left out).</param><param name="CgHeight">Centre of mass above the ground (m).</param>
/// <param name="HalfTrack">Half the distance between the left and right wheel contact lines (m).</param>
/// <param name="AxleFront">Front axle ahead of the centre (m).</param><param name="AxleRear">Rear axle behind the centre (m, positive).</param>
public sealed record KartShape(float HalfLength, float HalfWidth, float Height, float CgHeight, float HalfTrack, float AxleFront, float AxleRear)
{
    /// <summary>Squared radius of gyration (m^2) about the vertical axis (yaw), the forward axis (roll) and the right axis (pitch), through the centre of mass.</summary>
    public float K2Yaw => ((2f * HalfLength) * (2f * HalfLength) + (2f * HalfWidth) * (2f * HalfWidth)) / 12f;
    public float K2Roll => ((2f * HalfWidth) * (2f * HalfWidth) + Height * Height) / 12f;
    public float K2Pitch => ((2f * HalfLength) * (2f * HalfLength) + Height * Height) / 12f;
    /// <summary>Bounding radius of the footprint (broad phase).</summary>
    public float Bound => MathF.Sqrt(HalfLength * HalfLength + HalfWidth * HalfWidth);
}

public static class KartShapes
{
    // dasher, gingersnap, snowplow, cometsled, windup, bigstocking (the order of RallyCars.All)
    public static readonly KartShape[] Cars =
    [
        new(1.21f, 0.80f, 0.80f, 0.38f, 0.62f, 0.70f, 0.76f),
        new(1.20f, 0.78f, 0.94f, 0.40f, 0.63f, 0.68f, 0.73f),
        new(1.26f, 0.86f, 1.10f, 0.48f, 0.64f, 0.55f, 0.79f),
        new(1.25f, 0.77f, 1.05f, 0.42f, 0.62f, 0.72f, 0.73f),
        new(1.20f, 0.78f, 1.05f, 0.44f, 0.62f, 0.72f, 0.73f),
        new(1.23f, 0.78f, 1.10f, 0.46f, 0.62f, 0.72f, 0.73f),
    ];

    public static KartShape For(int carIndex) => Cars[Math.Clamp(carIndex, 0, Cars.Length - 1)];
}

/// <summary>
/// Kart against kart contact, shared by Jingle Rally and Jingle Pop: each kart is a rounded box (its footprint with corners rounded by
/// <see cref="CornerRadius"/>; a circle is a box of zero inner size), solved as rigid bodies in the ground plane. Contact normal impulses use the
/// mass and the yaw moment of inertia, so an off-centre hit spins the kart; Coulomb friction acts at the contact (side swipes); restitution
/// <see cref="Restitution"/>. Sequential impulses (<see cref="VelocityIterations"/>) and then a positional projection (up to
/// <see cref="PositionIterations"/> passes over every candidate pair, translation only, split by mass) leave less than 1 cm of overlap.
/// Deterministic: fixed pair order, no allocations that change the order. The JavaScript port (<c>web/play/js/kartbody.js</c>) mirrors it.
/// </summary>
public static class KartContact
{
    public const float CornerRadius = 0.3f;
    public const float Restitution = 0.38f;
    /// <summary>Closing speed (m/s) under which a contact is treated as resting (no bounce).</summary>
    public const float RestitutionThreshold = 1f;
    public const float Friction = 0.45f;
    /// <summary>Closing speed (m/s, at the contact point) from which a contact turns the karts (yaw inertia); gentler contacts (two karts leaning on each
    /// other, side by side in a pack) push without turning, so a kart can always steer away from the one beside it.</summary>
    public const float SpinMinClosing = 2.5f;
    public const int VelocityIterations = 6, PositionIterations = 8;
    /// <summary>Overlap (m) the projection leaves alone, and the target it stops at.</summary>
    public const float Slop = 0.002f, PositionTarget = 0.004f;
    /// <summary>Broad-phase cell (m): at least the largest centre distance at which two cars can touch (2 x the largest bound).</summary>
    public const float BroadCell = 3.1f;

    /// <summary>One body in the solver. Heading as the unit vector (Fx, Fz) = (sin psi, -cos psi); W = yaw rate (rad/s, d psi/dt).</summary>
    public struct Body
    {
        public float X, Z, Vx, Vz, W, Fx, Fz;
        public float InvM, InvI;
        /// <summary>Inner box half extents (the footprint minus the corner radius) and the corner radius.</summary>
        public float Il, Iw, R, Bound;
        /// <summary>Sum of the impulses this step (mass units, world), for the roll and pitch response.</summary>
        public float Jx, Jz;
        /// <summary>Restitution of the contacts this body takes part in (0 = <see cref="Restitution"/>; the larger of two wins): a loose prop's dull knock.</summary>
        public float E;

        public static Body Kart(KartShape s, float mass, float x, float z, float psi, float vx, float vz, float w)
        {
            var b = new Body { X = x, Z = z, Vx = vx, Vz = vz, W = w, Fx = MathF.Sin(psi), Fz = -MathF.Cos(psi), InvM = 1f / mass, InvI = 1f / (mass * s.K2Yaw), R = CornerRadius };
            b.Il = s.HalfLength - CornerRadius; b.Iw = s.HalfWidth - CornerRadius; b.Bound = s.Bound;
            return b;
        }

        public static Body Circle(float r, float mass, float x, float z, float vx, float vz)
            => new() { X = x, Z = z, Vx = vx, Vz = vz, Fx = 0f, Fz = -1f, InvM = 1f / mass, InvI = 0f, R = r, Bound = r };

        /// <summary>A body that moves on its own path and is not pushed (infinite mass): a train car. Half length and half width of the footprint,
        /// velocity and yaw rate from the path (the contact uses the velocity of the touching point, w x r).</summary>
        public static Body Kinematic(float halfLength, float halfWidth, float x, float z, float psi, float vx, float vz, float w)
        {
            var b = new Body { X = x, Z = z, Vx = vx, Vz = vz, W = w, Fx = MathF.Sin(psi), Fz = -MathF.Cos(psi), InvM = 0f, InvI = 0f, R = CornerRadius };
            b.Il = MathF.Max(0f, halfLength - CornerRadius); b.Iw = MathF.Max(0f, halfWidth - CornerRadius);
            b.Bound = MathF.Sqrt(halfLength * halfLength + halfWidth * halfWidth);
            return b;
        }
    }

    /// <summary>A contact between bodies A and B: normal (Nx, Nz) from B to A, the point, the depth, and the solver's accumulated impulses.</summary>
    public struct Contact
    {
        public int A, B;
        public float Nx, Nz, Px, Pz, Depth;
        public float RaX, RaZ, RbX, RbZ, Kn, Kt, Bias, Jn, Jt;
        /// <summary>1 for an impact (turns the karts), 0 for a resting push (centres of mass only).</summary>
        public float Spin;
        /// <summary>Closing speed at the contact before the solve (m/s, positive = approaching); AInto / BInto: each body's own speed toward the other (centre of mass).</summary>
        public float Closing, AInto, BInto;
    }

    /// <summary>Overlap test of two rounded boxes. Returns true when they touch, with the normal from B to A, the depth and a contact point
    /// (the middle of the touching patch, so a square nose-to-tail hit gives no spin).</summary>
    public static bool Manifold(in Body a, in Body b, out float nx, out float nz, out float depth, out float px, out float pz)
    {
        nx = 1f; nz = 0f; depth = 0f; px = a.X; pz = a.Z;
        float dx = a.X - b.X, dz = a.Z - b.Z, br = a.Bound + b.Bound;
        if (dx * dx + dz * dz >= br * br) return false;
        float rsum = a.R + b.R;
        // separating axis test on the inner boxes (axes: forward and right of each)
        float arx = -a.Fz, arz = a.Fx, brx = -b.Fz, brz = b.Fx;
        float minOv = float.MaxValue, mAx = 1f, mAz = 0f, mDist = 0f;
        bool separated = false;
        for (int ax = 0; ax < 4; ax++)
        {
            float ux, uz;
            switch (ax) { case 0: ux = a.Fx; uz = a.Fz; break; case 1: ux = arx; uz = arz; break; case 2: ux = b.Fx; uz = b.Fz; break; default: ux = brx; uz = brz; break; }
            float ra = a.Il * MathF.Abs(a.Fx * ux + a.Fz * uz) + a.Iw * MathF.Abs(arx * ux + arz * uz);
            float rb = b.Il * MathF.Abs(b.Fx * ux + b.Fz * uz) + b.Iw * MathF.Abs(brx * ux + brz * uz);
            float dist = dx * ux + dz * uz;
            float ov = ra + rb - MathF.Abs(dist);
            if (ov <= 0f) { separated = true; break; }
            if (ov < minOv) { minOv = ov; mAx = ux; mAz = uz; mDist = dist; }
        }
        if (!separated)
        {
            // inner boxes overlap (deep): the axis of least overlap
            float s = mDist >= 0f ? 1f : -1f;
            nx = mAx * s; nz = mAz * s;
            depth = minOv + rsum;
            PatchMid(a, b, nx, nz, out px, out pz);
            return true;
        }
        // closest points of the two inner boxes: always at a vertex of one of them; ties (parallel faces) are averaged
        float best = float.MaxValue, bpx = 0, bpz = 0, bqx = 0, bqz = 0;
        Span<float> cand = stackalloc float[8 * 5];   // per vertex: distance, point on A, point on B
        int nc = 0;
        for (int side = 0; side < 2; side++)
        {
            ref readonly Body p = ref side == 0 ? ref a : ref b;
            ref readonly Body q = ref side == 0 ? ref b : ref a;
            float prx = -p.Fz, prz = p.Fx;
            for (int v = 0; v < 4; v++)
            {
                float sl = (v & 1) == 0 ? p.Il : -p.Il, sw = (v & 2) == 0 ? p.Iw : -p.Iw;
                float vx = p.X + p.Fx * sl + prx * sw, vz = p.Z + p.Fz * sl + prz * sw;
                ClosestOnBox(q, vx, vz, out float cx, out float cz);
                float ex = vx - cx, ez = vz - cz, d = MathF.Sqrt(ex * ex + ez * ez);
                // as (point on A, point on B)
                float ax0 = side == 0 ? vx : cx, az0 = side == 0 ? vz : cz, bx0 = side == 0 ? cx : vx, bz0 = side == 0 ? cz : vz;
                cand[nc * 5] = d; cand[nc * 5 + 1] = ax0; cand[nc * 5 + 2] = az0; cand[nc * 5 + 3] = bx0; cand[nc * 5 + 4] = bz0; nc++;
                if (d < best) { best = d; bpx = ax0; bpz = az0; bqx = bx0; bqz = bz0; }
            }
        }
        if (best >= rsum) return false;
        float lx = bpx - bqx, lz = bpz - bqz, ll = MathF.Sqrt(lx * lx + lz * lz);
        if (ll > 1e-6f) { nx = lx / ll; nz = lz / ll; }
        else { float dd = MathF.Sqrt(dx * dx + dz * dz); if (dd > 1e-6f) { nx = dx / dd; nz = dz / dd; } }
        depth = rsum - best;
        // contact point: weighted middle of the (nearly) tied closest pairs
        float sw0 = 0f, sx = 0f, sz = 0f;
        for (int c = 0; c < nc; c++)
        {
            float w = 1f - (cand[c * 5] - best) / 0.03f;
            if (w <= 0f) continue;
            sw0 += w; sx += w * (cand[c * 5 + 1] + cand[c * 5 + 3]) * 0.5f; sz += w * (cand[c * 5 + 2] + cand[c * 5 + 4]) * 0.5f;
        }
        px = sx / sw0 + nx * (b.R - a.R) * 0.5f; pz = sz / sw0 + nz * (b.R - a.R) * 0.5f;
        return true;
    }

    private static void ClosestOnBox(in Body q, float x, float z, out float cx, out float cz)
    {
        float rx = -q.Fz, rz = q.Fx, ex = x - q.X, ez = z - q.Z;
        float u = Math.Clamp(ex * q.Fx + ez * q.Fz, -q.Il, q.Il), v = Math.Clamp(ex * rx + ez * rz, -q.Iw, q.Iw);
        cx = q.X + q.Fx * u + rx * v; cz = q.Z + q.Fz * u + rz * v;
    }

    /// <summary>Middle of the overlap of the two inner boxes along the tangent, and between their faces along the normal.</summary>
    private static void PatchMid(in Body a, in Body b, float nx, float nz, out float px, out float pz)
    {
        float tx = -nz, tz = nx;
        float arx = -a.Fz, arz = a.Fx, brx = -b.Fz, brz = b.Fx;
        float raT = a.Il * MathF.Abs(a.Fx * tx + a.Fz * tz) + a.Iw * MathF.Abs(arx * tx + arz * tz);
        float rbT = b.Il * MathF.Abs(b.Fx * tx + b.Fz * tz) + b.Iw * MathF.Abs(brx * tx + brz * tz);
        float raN = a.Il * MathF.Abs(a.Fx * nx + a.Fz * nz) + a.Iw * MathF.Abs(arx * nx + arz * nz);
        float rbN = b.Il * MathF.Abs(b.Fx * nx + b.Fz * nz) + b.Iw * MathF.Abs(brx * nx + brz * nz);
        float caT = a.X * tx + a.Z * tz, cbT = b.X * tx + b.Z * tz;
        float lo = MathF.Max(caT - raT, cbT - rbT), hi = MathF.Min(caT + raT, cbT + rbT);
        float mt = (lo + hi) * 0.5f;
        float aMin = a.X * nx + a.Z * nz - raN - a.R, bMax = b.X * nx + b.Z * nz + rbN + b.R;
        float mn = (aMin + bMax) * 0.5f;
        px = tx * mt + nx * mn; pz = tz * mt + nz * mn;
    }

    /// <summary>
    /// Solves the contacts among <paramref name="bodies"/> for the candidate <paramref name="pairs"/> (indices into the span, already filtered by the
    /// caller: ghosts, heights, states). Velocities and positions are changed in place; the contacts found (with their closing speeds and impulses)
    /// are written to <paramref name="contacts"/> for the events. <paramref name="positionPass"/> is called between projection passes (walls).
    /// </summary>
    public static void Solve(Span<Body> bodies, List<(int A, int B)> pairs, List<Contact> contacts)
    {
        contacts.Clear();
        for (int p = 0; p < pairs.Count; p++)
        {
            var (ia, ib) = pairs[p];
            ref var a = ref bodies[ia]; ref var b = ref bodies[ib];
            if (a.InvM + b.InvM <= 0f || !Manifold(a, b, out float nx, out float nz, out float depth, out float px, out float pz)) continue;
            var c = new Contact { A = ia, B = ib, Nx = nx, Nz = nz, Px = px, Pz = pz, Depth = depth };
            c.RaX = px - a.X; c.RaZ = pz - a.Z; c.RbX = px - b.X; c.RbZ = pz - b.Z;
            c.Spin = 1f;
            RelVel(a, b, c, out float rvx, out float rvz);
            float vn = rvx * nx + rvz * nz;
            if (-vn < SpinMinClosing)
            {
                c.Spin = 0f;
                rvx = a.Vx - b.Vx; rvz = a.Vz - b.Vz; vn = rvx * nx + rvz * nz;
            }
            float raN = -c.RaZ * nx + c.RaX * nz, rbN = -c.RbZ * nx + c.RbX * nz;
            c.Kn = a.InvM + b.InvM + c.Spin * (raN * raN * a.InvI + rbN * rbN * b.InvI);
            float tx = -nz, tz = nx;
            float raT = -c.RaZ * tx + c.RaX * tz, rbT = -c.RbZ * tx + c.RbX * tz;
            c.Kt = a.InvM + b.InvM + c.Spin * (raT * raT * a.InvI + rbT * rbT * b.InvI);
            c.Closing = -vn;
            c.AInto = -(a.Vx * nx + a.Vz * nz); c.BInto = b.Vx * nx + b.Vz * nz;
            float e = a.E > 0f || b.E > 0f ? MathF.Max(a.E, b.E) : Restitution;
            c.Bias = vn < -RestitutionThreshold ? -e * vn : 0f;
            contacts.Add(c);
        }
        if (contacts.Count == 0) return;
        Span<Contact> cs = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(contacts);
        for (int it = 0; it < VelocityIterations; it++)
        {
            for (int n = 0; n < cs.Length; n++)
            {
                ref var c = ref cs[n];
                ref var a = ref bodies[c.A]; ref var b = ref bodies[c.B];
                RelVel(a, b, c, out float rvx, out float rvz);
                float vn = rvx * c.Nx + rvz * c.Nz;
                float dj = (c.Bias - vn) / c.Kn;
                float jn = MathF.Max(0f, c.Jn + dj);
                dj = jn - c.Jn; c.Jn = jn;
                Apply(ref a, ref b, c, c.Nx * dj, c.Nz * dj);
                // Coulomb friction at the contact
                float tx = -c.Nz, tz = c.Nx;
                RelVel(a, b, c, out rvx, out rvz);
                float vt = rvx * tx + rvz * tz;
                float dt = -vt / c.Kt, lim = Friction * c.Jn;
                float jt = Math.Clamp(c.Jt + dt, -lim, lim);
                dt = jt - c.Jt; c.Jt = jt;
                Apply(ref a, ref b, c, tx * dt, tz * dt);
            }
        }
        for (int n = 0; n < cs.Length; n++)
        {
            ref var c = ref cs[n];
            float jx = c.Nx * c.Jn - c.Nz * c.Jt, jz = c.Nz * c.Jn + c.Nx * c.Jt;
            bodies[c.A].Jx += jx; bodies[c.A].Jz += jz;
            bodies[c.B].Jx -= jx; bodies[c.B].Jz -= jz;
        }
    }

    [ThreadStatic] private static List<(int A, int B)>? _onePair;
    [ThreadStatic] private static List<Contact>? _oneContact;

    /// <summary>
    /// Resolves the contact between two bodies on their own, with the same impulses (masses, yaw inertia, friction, restitution: <see cref="Body.E"/>)
    /// and positional projection as <see cref="Solve"/> and <see cref="Project"/>: a reusable two-body contact for anything that is not in a solver
    /// pass of its own (a critter against a loose prop, a thrown item...). Build each side with <see cref="Body.Kart"/>, <see cref="Body.Circle"/>,
    /// <see cref="Body.Kinematic"/> or by hand (a loose prop: JingleRally.Props.cs); a body with InvM 0 is not moved. Both are updated in place.
    /// Returns true when they touched, with the contact (normal from <paramref name="b"/> to <paramref name="a"/>, closing speed, impulses).
    /// </summary>
    public static bool ResolvePair(ref Body a, ref Body b, out Contact contact)
    {
        var pairs = _onePair ??= [(0, 1)];
        var cs = _oneContact ??= new List<Contact>(1);
        Span<Body> two = stackalloc Body[2];
        two[0] = a; two[1] = b;
        Solve(two, pairs, cs);
        if (cs.Count == 0) { contact = default; return false; }
        for (int it = 0; it < PositionIterations; it++)
            if (Project(two, pairs) < PositionTarget) break;
        a = two[0]; b = two[1];
        contact = cs[0];
        return true;
    }

    /// <summary>One positional projection pass over the candidate pairs (translation only, split by inverse mass). Returns the largest overlap found.</summary>
    public static float Project(Span<Body> bodies, List<(int A, int B)> pairs)
    {
        float worst = 0f;
        for (int p = 0; p < pairs.Count; p++)
        {
            var (ia, ib) = pairs[p];
            ref var a = ref bodies[ia]; ref var b = ref bodies[ib];
            if (a.InvM + b.InvM <= 0f || !Manifold(a, b, out float nx, out float nz, out float depth, out _, out _)) continue;
            if (depth > worst) worst = depth;
            if (depth <= Slop) continue;
            float corr = depth - Slop * 0.5f, w = a.InvM + b.InvM;
            float fa = a.InvM / w, fb = b.InvM / w;
            a.X += nx * corr * fa; a.Z += nz * corr * fa;
            b.X -= nx * corr * fb; b.Z -= nz * corr * fb;
        }
        return worst;
    }

    private static void RelVel(in Body a, in Body b, in Contact c, out float rvx, out float rvz)
    {
        // velocity of a point r on a body turning at w: w * (-rz, rx) (a resting push: the centres of mass only)
        rvx = (a.Vx - c.Spin * a.W * c.RaZ) - (b.Vx - c.Spin * b.W * c.RbZ);
        rvz = (a.Vz + c.Spin * a.W * c.RaX) - (b.Vz + c.Spin * b.W * c.RbX);
    }

    private static void Apply(ref Body a, ref Body b, in Contact c, float jx, float jz)
    {
        a.Vx += jx * a.InvM; a.Vz += jz * a.InvM;
        a.W += c.Spin * (-c.RaZ * jx + c.RaX * jz) * a.InvI;
        b.Vx -= jx * b.InvM; b.Vz -= jz * b.InvM;
        b.W -= c.Spin * (-c.RbZ * jx + c.RbX * jz) * b.InvI;
    }
}
