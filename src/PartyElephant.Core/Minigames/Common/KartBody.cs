namespace PartyElephant.Core.Minigames;

/// <summary>Ground under a point for the body model of kart <paramref name="kart"/>: the highest surface not above <paramref name="yRef"/> plus
/// the sim's own step allowance (Pop), or the kart's road piece (Rally). False when there is no ground (a gap, past an open edge).</summary>
public interface IKartGround
{
    bool KartGround(int kart, float x, float z, float yRef, out float y);
}

/// <summary>
/// Roll, pitch and tumbling of a kart (Jingle Rally and Jingle Pop), on top of the planar driving model, which stays as it was.
/// <list type="bullet">
/// <item><b>Pose.</b> The ground is sampled under the four wheels; the body follows the plane through them with a spring-damper suspension
/// (<see cref="SuspensionHz"/>, <see cref="SuspensionDamping"/>) plus a little lean from cornering and braking. A kart that mounts a platform at an angle
/// climbs it one wheel at a time.</item>
/// <item><b>Lift.</b> A rigid rotation about a wheel line (two wheels in the air) that gravity brings back: kicked by kart contacts (the tyres trip a
/// sideways shove, <see cref="TripLateral"/>), by a wheel hitting a step lip at speed (<see cref="LipGain"/>) and by a bad landing. Past the tip
/// angle (atan(half track / centre of mass height), 57 to 59 degrees; nose up atan(rear axle / height)) the kart rolls over.</item>
/// <item><b>Air.</b> In the air the attitude keeps its rates; the driver levels it toward the flight path with at most <see cref="AirControl"/>
/// rad/s^2; wheels that still touch the ground when the rest has left it (driving off an edge one side first) tip it. Landing more than
/// <see cref="LandTumble"/> rad off the ground plane starts a tumble.</item>
/// <item><b>Tumble.</b> A small 3D rigid body (a box of the car's footprint and height, eight corners against the ground, restitution
/// <see cref="TumbleRestitution"/>, friction <see cref="TumbleFriction"/>) under gravity, keeping momentum and spin. It ends when the kart comes
/// down on its wheels; a kart at rest on its side or roof hops and turns back onto its wheels after <see cref="RightAfterSeconds"/> s.</item>
/// </list>
/// Thresholds (Dasher): a sideways velocity change of about 20 m/s from a hit rolls it (a 24 m/s T-bone by an equal car lifts two wheels
/// about 35 degrees and falls back; the same by a heavier car into a light one rolls it); a nose-to-tail tap never does. Cornering alone
/// cannot: the lateral grip (at most 26 m/s^2 with a bank) is below g x half track / height (29 to 36 m/s^2). Step lips (measured in Pop): a 0.4 m
/// step taken at an angle rolls the kart from 26 to 30 m/s, a 0.5 m one from about 22 m/s at a sharp angle; at 18 m/s none does, and a slow
/// 45 degree mount tilts it under 0.15 rad. Only wheels that stood on ground both before and after count (a wheel dropping back from an overhang,
/// or the switch to another road piece, <see cref="GroundChanged"/>, is not a lip); a hop leaves with the ground's vertical speed of the last
/// substep, not the step's. Deterministic (float, fixed order).
/// The phone port (<c>web/play/js/kartbody.js</c>) has the pose, lift and air parts; a tumbling kart is the server's.
/// </summary>
public sealed class KartBody
{
    public const float Gravity = 22f;
    public const float SuspensionHz = 2.2f, SuspensionDamping = 0.7f;
    public const float LeanLateral = 0.0035f, LeanLongitudinal = 0.003f;
    public const float TripLateral = 0.5f, TripLongitudinal = 0.2f, TripAir = 0.25f;
    public const float LiftBounce = 0.3f;
    /// <summary>Yaw damping of the four tyres against a contact spin, as a multiple of grip x half wheelbase / yaw inertia (the tyres' self-aligning moment adds to the side force).</summary>
    public const float YawGrip = 2f;
    public const float WheelRadius = 0.25f, LipTravel = 0.08f, LipSteep = 1f, LipGain = 0.45f, LipMax = 16f, HopMin = 2f;
    /// <summary>How far a wheel over a drop hangs below the ground under the kart's middle (m), and how far above a flying wheel ground still carries it.</summary>
    public const float WheelDroop = 0.3f, WheelTouch = 0.12f;
    public const float AirControl = 9f, AirLevelHz = 1f, AirPitchMax = 0.5f;
    public const float LandTumble = 0.9f;
    /// <summary>Landing this far (rad) off the ground plane or more counts as coming down on one end or side (<see cref="Land"/>).</summary>
    public const float LandAngle = 0.03f;
    public const float TumbleRestitution = 0.2f, TumbleFriction = 0.55f;
    public const float RightAfterSeconds = 1f, RightHop = 6.2f, TumbleMaxSeconds = 7f;
    /// <summary>Contact closing speed (m/s) above which the lighter kart is lifted (rides up), and the lift per m/s over it.</summary>
    public const float RideUpSpeed = 18f, RideUpGain = 0.3f, RideUpMax = 4f;

    public KartShape Shape = KartShapes.Cars[0];
    /// <summary>Yaw rate (rad/s) from contacts, on top of the steering model's yaw rate; the tyres take it out.</summary>
    public float Yk;
    /// <summary>Suspension attitude (absolute: pitch nose up +, roll right side down +) and its rates; in the air the whole attitude.</summary>
    public float SPitch, SPitchV, SRoll, SRollV;
    /// <summary>Lift: rigid rotation about a wheel line relative to the suspension pose (roll + pivots on the right wheels, pitch + on the rear axle).</summary>
    public float LPitch, LPitchV, LRoll, LRollV;
    private float _g0, _g1, _g2, _g3;
    private bool _gValid;

    // tumble: centre of mass, orientation, world angular velocity
    public bool Tumbling, Righting;
    public int TumbleTicks, RestTicks;
    public float Cx, Cy, Cz, Qw = 1f, Qx, Qy, Qz, Wx, Wy, Wz;
    /// <summary>Heading, pitch and roll of a tumbling kart (from the orientation).</summary>
    public float TPsi, TPitch, TRoll;

    public float Pitch => Tumbling ? TPitch : SPitch + LPitch;
    public float Roll => Tumbling ? TRoll : SRoll + LRoll;

    /// <summary>The wheels now read another ground (the kart moved onto another road piece): the next ground step is not compared with the last one, so a seam is not a lip.</summary>
    public void GroundChanged() => _gValid = false;

    public void Reset()
    {
        Yk = 0; SPitch = SPitchV = SRoll = SRollV = LPitch = LPitchV = LRoll = LRollV = 0;
        _gValid = false; Tumbling = Righting = false; TumbleTicks = RestTicks = 0;
        Qw = 1; Qx = Qy = Qz = 0; Wx = Wy = Wz = 0;
    }

    // ---------------- geometry ----------------
    private float K2RollPivot => Shape.K2Roll + Shape.HalfTrack * Shape.HalfTrack + Shape.CgHeight * Shape.CgHeight;
    private float K2PitchRear => Shape.K2Pitch + Shape.AxleRear * Shape.AxleRear + Shape.CgHeight * Shape.CgHeight;
    private float K2PitchFront => Shape.K2Pitch + Shape.AxleFront * Shape.AxleFront + Shape.CgHeight * Shape.CgHeight;
    public float RollTip => MathF.Atan2(Shape.HalfTrack, Shape.CgHeight);

    /// <summary>Contact yaw: adds to the heading and is taken out by the tyres (about grip x half wheelbase / yaw inertia), on the ground only.</summary>
    public float YawStep(float dt, float grip, bool grounded)
    {
        float d = Yk * dt;
        if (grounded && Yk != 0f)
        {
            float dec = YawGrip * grip * 0.5f * (Shape.AxleFront + Shape.AxleRear) / Shape.K2Yaw * dt;
            Yk = MathF.Abs(Yk) <= dec ? 0f : Yk - MathF.Sign(Yk) * dec;
        }
        return d;
    }

    /// <summary>A contact changed the yaw rate by <paramref name="dw"/>: the part that stops the kart's own turn (<paramref name="om"/>, the steering
    /// yaw rate) comes off that turn (pressing a corner against another kart does not wind up a spin); the rest is <see cref="Yk"/>. Returns the new turn rate.</summary>
    public float AddContactYaw(float om, float dw)
    {
        if (om > 0f && dw < 0f) { float d = MathF.Max(dw, -om); om += d; dw -= d; }
        else if (om < 0f && dw > 0f) { float d = MathF.Min(dw, -om); om += d; dw -= d; }
        Yk += dw;
        return om;
    }

    private void Wheels(IKartGround g, int i, float x, float y, float z, float psi)
    {
        float fx = MathF.Sin(psi), fz = -MathF.Cos(psi), rx = -fz, rz = fx;
        float t = Shape.HalfTrack, lf = Shape.AxleFront, lr = Shape.AxleRear;
        bool h0 = g.KartGround(i, x + fx * lf - rx * t, z + fz * lf - rz * t, y, out _w0);
        bool h1 = g.KartGround(i, x + fx * lf + rx * t, z + fz * lf + rz * t, y, out _w1);
        bool h2 = g.KartGround(i, x - fx * lr - rx * t, z - fz * lr - rz * t, y, out _w2);
        bool h3 = g.KartGround(i, x - fx * lr + rx * t, z - fz * lr + rz * t, y, out _w3);
        // a wheel over a drop or a gap hangs at most WheelDroop below the ground under the middle (the chassis rests on the edge)
        _r0 = _w0; _r1 = _w1; _r2 = _w2; _r3 = _w3;
        float low = y - WheelDroop;
        _rest = (h0 && _w0 >= low ? 1 : 0) | (h1 && _w1 >= low ? 2 : 0) | (h2 && _w2 >= low ? 4 : 0) | (h3 && _w3 >= low ? 8 : 0);
        _w0 = h0 ? MathF.Max(_w0, low) : low; _w1 = h1 ? MathF.Max(_w1, low) : low; _w2 = h2 ? MathF.Max(_w2, low) : low; _w3 = h3 ? MathF.Max(_w3, low) : low;
        _has0 = h0; _has1 = h1; _has2 = h2; _has3 = h3;
    }
    private float _w0, _w1, _w2, _w3;
    private float _r0, _r1, _r2, _r3;  // the samples before the droop limit
    private int _rest, _gRest;  // wheels standing on their own sample (bits), now and at the last substep
    private bool _has0, _has1, _has2, _has3;

    private void TerrainPlane(out float tp, out float tr)
    {
        float t = Shape.HalfTrack, wb = Shape.AxleFront + Shape.AxleRear;
        tp = MathF.Atan2((_w0 + _w1) * 0.5f - (_w2 + _w3) * 0.5f, wb);
        tr = MathF.Atan2((_w0 + _w2) * 0.5f - (_w1 + _w3) * 0.5f, 2f * t);
    }

    /// <summary>
    /// One substep on the ground (after the planar step and the ground height). <paramref name="aLat"/> / <paramref name="aLong"/>: the kart's
    /// acceleration (m/s^2, right and forward). Returns 0, 1 = a lip threw it up (<paramref name="hopVy"/>: the vertical speed), 2 = it tipped over (start a tumble).
    /// </summary>
    public int GroundStep(IKartGround g, int i, float x, float y, float z, float psi, float speed, float aLat, float aLong, float dt, out float hopVy)
    {
        hopVy = 0f;
        Wheels(g, i, x, y, z, psi);
        TerrainPlane(out float tp, out float tr);
        tp += Math.Clamp(aLong * LeanLongitudinal, -0.07f, 0.05f);
        tr += Math.Clamp(-aLat * LeanLateral, -0.08f, 0.08f);
        tp = Math.Clamp(tp, -0.7f, 0.7f); tr = Math.Clamp(tr, -0.7f, 0.7f);
        float w = 2f * MathF.PI * SuspensionHz, z2 = 2f * SuspensionDamping * w;
        SPitchV += (w * w * (tp - SPitch) - z2 * SPitchV) * dt; SPitch += SPitchV * dt;
        SRollV += (w * w * (tr - SRoll) - z2 * SRollV) * dt; SRoll += SRollV * dt;

        // step lips: a wheel whose ground rose more than the suspension takes, steeper than a slope, at speed
        if (_gValid)
        {
            float hm = MathF.Max(speed * dt, 1e-3f);
            // (a wheel that hung over a drop and comes down onto ground is not a lip)
            int on = _rest & _gRest;
            Lip(0, (on & 1) != 0 ? _w0 - _g0 : 0f, hm, speed, ref hopVy); Lip(1, (on & 2) != 0 ? _w1 - _g1 : 0f, hm, speed, ref hopVy);
            Lip(2, (on & 4) != 0 ? _w2 - _g2 : 0f, hm, speed, ref hopVy); Lip(3, (on & 8) != 0 ? _w3 - _g3 : 0f, hm, speed, ref hopVy);
        }
        _g0 = _w0; _g1 = _w1; _g2 = _w2; _g3 = _w3; _gRest = _rest; _gValid = true;

        bool tipped = false;
        float h = Shape.CgHeight;
        LiftAxis(ref LRoll, ref LRollV, dt, Shape.HalfTrack, K2RollPivot, Shape.HalfTrack, K2RollPivot, h, ref tipped);
        LiftAxis(ref LPitch, ref LPitchV, dt, Shape.AxleRear, K2PitchRear, Shape.AxleFront, K2PitchFront, h, ref tipped);
        if (tipped) return 2;
        return hopVy > HopMin ? 1 : 0;
    }

    private void Lip(int wheel, float dy, float hm, float speed, ref float hopVy)
    {
        if (dy <= LipTravel || dy <= LipSteep * hm) return;
        float wUp = MathF.Min(LipMax, LipGain * speed * MathF.Min(1f, (dy - LipTravel) / WheelRadius));
        if (wUp <= 0.05f) return;
        float sx = (wheel & 1) == 0 ? 1f : -1f, sz = wheel < 2 ? 1f : -1f;
        float lr = 2f * Shape.HalfTrack, lp = Shape.AxleFront + Shape.AxleRear;
        float k2r = K2RollPivot, k2p = sz > 0 ? K2PitchRear : K2PitchFront;
        float j = wUp / (lr * lr / k2r + lp * lp / k2p);
        float dRoll = j * lr / k2r, dPitch = j * lp / k2p;
        LRollV += sx * dRoll; LPitchV += sz * dPitch;
        float vy = dRoll * Shape.HalfTrack + dPitch * (sz > 0 ? Shape.AxleRear : Shape.AxleFront);
        if (vy > hopVy) hopVy = vy;
    }

    private static void LiftAxis(ref float a, ref float v, float dt, float leverPos, float k2Pos, float leverNeg, float k2Neg, float h, ref bool tipped)
    {
        if (a == 0f && v == 0f) return;
        float s = a > 0f || (a == 0f && v > 0f) ? 1f : -1f;
        float lever = s > 0f ? leverPos : leverNeg, k2 = s > 0f ? k2Pos : k2Neg;
        float m = MathF.Abs(a);
        v += -s * Gravity * (lever * MathF.Cos(m) - h * MathF.Sin(m)) / k2 * dt;
        float na = a + v * dt;
        if (na * s <= 0f) { na = 0f; v = MathF.Abs(v) > 0.8f ? -LiftBounce * v : 0f; }
        a = na;
        if (MathF.Abs(a) > MathF.Atan2(lever, h)) tipped = true;
    }

    /// <summary>A contact changed the kart's velocity by (<paramref name="dvx"/>, <paramref name="dvz"/>): on the ground the tyres trip a sideways shove into a roll
    /// (and a shove along the kart into a little pitch); in the air the hit only turns it a little.</summary>
    public void Kick(float dvx, float dvz, float psi, bool grounded)
    {
        float fx = MathF.Sin(psi), fz = -MathF.Cos(psi), rx = -fz, rz = fx;
        float lat = dvx * rx + dvz * rz, lon = dvx * fx + dvz * fz, h = Shape.CgHeight;
        if (grounded)
        {
            LRollV += TripLateral * lat * h / K2RollPivot;
            LPitchV -= TripLongitudinal * lon * h / (lon > 0f ? K2PitchFront : K2PitchRear);
        }
        else
        {
            SRollV += TripAir * lat * h / Shape.K2Roll;
            SPitchV -= TripAir * TripLongitudinal * lon * h / Shape.K2Pitch;
        }
    }

    /// <summary>The kart leaves the ground: the lift joins the attitude, which now flies.</summary>
    public void TakeOff()
    {
        SPitch += LPitch; SPitchV += LPitchV; SRoll += LRoll; SRollV += LRollV;
        LPitch = LPitchV = LRoll = LRollV = 0f;
        _gValid = false;
    }

    /// <summary>
    /// One substep in the air: the attitude keeps turning, the driver levels it toward the flight path (<paramref name="control"/>), and wheels that still
    /// touch the ground push their side up (a kart driving off an edge one side first tips toward the open side).
    /// </summary>
    public void AirStep(IKartGround g, int i, float x, float y, float z, float psi, float vh, float vy, float dt, bool control)
    {
        if (control)
        {
            Wheels(g, i, x, y, z, psi);
            float t = Shape.HalfTrack, lf = Shape.AxleFront, lr = Shape.AxleRear;
            float sp = MathF.Sin(SPitch), sr = MathF.Sin(SRoll);
            // wheels still on the ground carry the kart's weight: gravity turns it about them (the centroid of the touching wheels)
            int ns = 0; float sx = 0f, sz = 0f;
            // (a wheel ground far above the wheel is the face of a step or a wall, not a support)
            if (Touch(_has0, _r0, y + lf * sp + t * sr)) { ns++; sx -= t; sz += lf; }
            if (Touch(_has1, _r1, y + lf * sp - t * sr)) { ns++; sx += t; sz += lf; }
            if (Touch(_has2, _r2, y - lr * sp + t * sr)) { ns++; sx -= t; sz -= lr; }
            if (Touch(_has3, _r3, y - lr * sp - t * sr)) { ns++; sx += t; sz -= lr; }
            if (ns > 0 && ns < 4)
            {
                sx /= ns; sz /= ns;
                float h = Shape.CgHeight;
                SRollV += Gravity * -sx / (Shape.K2Roll + sx * sx + h * h) * dt;
                SPitchV += Gravity * sz / (Shape.K2Pitch + sz * sz + h * h) * dt;
            }
            float target = Math.Clamp(MathF.Atan2(vy, MathF.Max(vh, 1f)), -AirPitchMax, AirPitchMax);
            float w = 2f * MathF.PI * AirLevelHz, z2 = 2f * 0.8f * w;
            SPitchV += Math.Clamp(w * w * (target - SPitch) - z2 * SPitchV, -AirControl, AirControl) * dt;
            SRollV += Math.Clamp(w * w * -SRoll - z2 * SRollV, -AirControl, AirControl) * dt;
        }
        SPitch += SPitchV * dt; SRoll += SRollV * dt;
    }

    private static bool Touch(bool has, float ground, float wheel) => has && ground >= wheel - 0.02f && ground <= wheel + WheelTouch;

    /// <summary>Touch-down: true when the kart lands more than <see cref="LandTumble"/> off the ground plane (start a tumble). Otherwise the
    /// difference becomes a lift about the wheels that touched first. <paramref name="closing"/> (m/s) is how fast the kart came down onto the
    /// ground: those wheels stop, so the fall turns into rotation about them (angular momentum about the contact line is kept) and a nose-first
    /// landing throws the nose straight back up while the tail slams down.</summary>
    public bool Land(IKartGround g, int i, float x, float y, float z, float psi, float closing = 0f)
    {
        Wheels(g, i, x, y, z, psi);
        TerrainPlane(out float tp, out float tr);
        float dp = SPitch - tp, dr = SRoll - tr;
        if (MathF.Abs(dp) > LandTumble || MathF.Abs(dr) > LandTumble) return true;
        LPitch = dp; LPitchV = SPitchV; LRoll = dr; LRollV = SRollV;
        if (closing > 0f)
        {
            float h = Shape.CgHeight;
            if (MathF.Abs(dp) > LandAngle)
            {
                bool nose = dp < 0f;
                float arm = MathF.Max(0f, (nose ? Shape.AxleFront : Shape.AxleRear) * MathF.Cos(dp) - h * MathF.Sin(MathF.Abs(dp)));
                LPitchV = (Shape.K2Pitch * SPitchV + (nose ? 1f : -1f) * arm * closing) / (nose ? K2PitchFront : K2PitchRear);
            }
            if (MathF.Abs(dr) > LandAngle)
            {
                float arm = MathF.Max(0f, Shape.HalfTrack * MathF.Cos(dr) - h * MathF.Sin(MathF.Abs(dr)));
                LRollV = (Shape.K2Roll * SRollV - MathF.Sign(dr) * arm * closing) / K2RollPivot;
            }
        }
        SPitch = tp; SRoll = tr; SPitchV = SRollV = 0f;
        _gValid = false;
        return false;
    }

    /// <summary>Falling (no ground): the attitude keeps its rates. Carried by the elf: it settles back to level.</summary>
    public void Settle(float f)
    {
        SPitch *= 1f - f; SRoll *= 1f - f; SPitchV = SRollV = 0f;
        LPitch = LPitchV = LRoll = LRollV = 0f; Yk = 0f; _gValid = false;
    }

    // ---------------- tumble (3D rigid body) ----------------

    /// <summary>Starts a tumble from the kart's pose and motion; the centre of mass is placed so the lowest corner touches <paramref name="groundY"/>.</summary>
    public void StartTumble(float x, float groundY, float z, float psi, float yawRate, float vx, float vy, float vz)
    {
        float pitch = SPitch + LPitch, roll = SRoll + LRoll, pr = SPitchV + LPitchV, rr = SRollV + LRollV;
        FromEuler(psi, pitch, roll);
        // world angular velocity: yaw about -Y, pitch about the yawed right axis, roll about the body forward axis
        float cp = MathF.Cos(psi), sp = MathF.Sin(psi);
        Rot(0, 0, -1, out float fX, out float fY, out float fZ);
        Wx = pr * cp + rr * fX; Wy = -(yawRate + Yk) + rr * fY; Wz = pr * sp + rr * fZ;
        Cx = x; Cz = z;
        float low = 0f;
        for (int c = 0; c < 8; c++) { Corner(c, out float lx, out float ly, out float lz); Rot(lx, ly, lz, out _, out float wy, out _); low = MathF.Min(low, wy); }
        Cy = groundY - low;
        _tvx = vx; _tvy = vy; _tvz = vz;
        Tumbling = true; Righting = false; TumbleTicks = 0; RestTicks = 0;
        LPitch = LPitchV = LRoll = LRollV = 0f; SPitchV = SRollV = 0f; Yk = 0f;
        Euler();
    }
    private float _tvx, _tvy, _tvz;

    private void Corner(int c, out float x, out float y, out float z)
    {
        var s = Shape;
        bool roof = c >= 4;
        float hw = roof ? s.HalfWidth * 0.8f : s.HalfWidth, hl = roof ? s.HalfLength * 0.75f : s.HalfLength;
        x = (c & 1) == 0 ? -hw : hw; z = (c & 2) == 0 ? -hl : hl;
        y = roof ? s.Height - s.CgHeight : -s.CgHeight;
    }

    /// <summary>
    /// One substep of the tumble. Velocity in/out through the refs. Returns 0 tumbling, 1 back on its wheels (the sim resumes driving with
    /// heading <see cref="TPsi"/>), 2 no ground under it any more (the sim decides: fall).
    /// </summary>
    public int TumbleStep(IKartGround g, int i, ref float vx, ref float vy, ref float vz, float dt, out bool rightingStarted)
    {
        rightingStarted = false;
        var s = Shape;
        TumbleTicks++;
        vy -= Gravity * dt;
        Cx += vx * dt; Cy += vy * dt; Cz += vz * dt;
        // orientation: q += 0.5 (0, w) q dt
        float hw = 0.5f * dt;
        float nw = Qw + hw * (-Wx * Qx - Wy * Qy - Wz * Qz);
        float nx = Qx + hw * (Wx * Qw + Wy * Qz - Wz * Qy);
        float ny = Qy + hw * (Wy * Qw + Wz * Qx - Wx * Qz);
        float nz = Qz + hw * (Wz * Qw + Wx * Qy - Wy * Qx);
        float ql = 1f / MathF.Sqrt(nw * nw + nx * nx + ny * ny + nz * nz);
        Qw = nw * ql; Qx = nx * ql; Qy = ny * ql; Qz = nz * ql;

        Rot(0, 1, 0, out _, out float uy, out _);
        bool descending = !Righting || vy < 0f;
        int n = 0; bool anyGround = false;
        Span<float> cp = stackalloc float[8 * 4];   // rx, ry, rz, pen
        float maxPen = 0f;
        for (int c = 0; c < 8; c++)
        {
            Corner(c, out float lx, out float ly, out float lz);
            Rot(lx, ly, lz, out float rx, out float ry, out float rz);
            float px = Cx + rx, py = Cy + ry, pz = Cz + rz;
            if (!g.KartGround(i, px, pz, py + 0.5f, out float gy)) continue;
            anyGround = true;
            float pen = gy - py;
            if (pen <= 0f || !descending) continue;
            cp[n * 4] = rx; cp[n * 4 + 1] = ry; cp[n * 4 + 2] = rz; cp[n * 4 + 3] = pen; n++;
            if (pen > maxPen) maxPen = pen;
        }
        if (!anyGround && !g.KartGround(i, Cx, Cz, Cy + 0.5f, out _)) { Euler(); return 2; }

        const float invM = 1f;  // impulses are per unit mass (the mass cancels)
        Span<float> jn = stackalloc float[8];
        Span<float> jtAcc = stackalloc float[8];
        Span<float> bias = stackalloc float[8];
        for (int c = 0; c < n; c++)
        {
            float rx = cp[c * 4], rz = cp[c * 4 + 2];
            float vpy = vy + (Wz * rx - Wx * rz);
            bias[c] = vpy < -1.5f ? -TumbleRestitution * vpy : 0f;
            jn[c] = 0f; jtAcc[c] = 0f;
        }
        for (int it = 0; it < 4 && n > 0; it++)
        {
            for (int c = 0; c < n; c++)
            {
                float rx = cp[c * 4], ry = cp[c * 4 + 1], rz = cp[c * 4 + 2];
                // normal (world up)
                float vpy = vy + (Wz * rx - Wx * rz);
                // r x n = (-rz, 0, rx); k = invM + n . ((I^-1 (r x n)) x r)
                InvI(-rz, 0f, rx, out float ax, out float ay, out float az);
                float kn = invM + (az * rx - ax * rz);
                float dj = (bias[c] - vpy) / kn;
                float nj = MathF.Max(0f, jn[c] + dj); dj = nj - jn[c]; jn[c] = nj;
                vy += dj * invM;
                Wx += ax * dj; Wy += ay * dj; Wz += az * dj;
                // friction along the sliding direction of the contact point
                float vpx = vx + (Wy * rz - Wz * ry), vpz = vz + (Wx * ry - Wy * rx);
                float vt = MathF.Sqrt(vpx * vpx + vpz * vpz);
                if (vt < 1e-4f) continue;
                float tx = -vpx / vt, tz = -vpz / vt;
                // impulse along (tx, 0, tz): r x t = (ry*tz, rz*tx - rx*tz, -ry*tx)
                float cxr = ry * tz, cyr = rz * tx - rx * tz, czr = -ry * tx;
                InvI(cxr, cyr, czr, out float bx, out float by, out float bz);
                float kt = invM + ((by * rz - bz * ry) * tx + (bx * ry - by * rx) * tz);
                float jt = MathF.Min(vt / kt, MathF.Max(0f, TumbleFriction * nj - jtAcc[c]));
                jtAcc[c] += jt;
                vx += tx * jt * invM; vz += tz * jt * invM;
                Wx += bx * jt; Wy += by * jt; Wz += bz * jt;
            }
        }
        if (n > 0)
        {
            Cy += maxPen * 0.8f;
            float d = 1f - 1.2f * dt;
            Wx *= d; Wy *= d; Wz *= d;
            float r = 1f - 0.4f * dt; vx *= r; vz *= r;
        }
        Euler();
        Rot(0, 1, 0, out _, out uy, out _);
        float spd = MathF.Sqrt(vx * vx + vy * vy + vz * vz), spin = MathF.Sqrt(Wx * Wx + Wy * Wy + Wz * Wz);
        if (n > 0 && spd < 1.2f && spin < 1.5f) RestTicks++; else if (n > 0) RestTicks = Math.Max(0, RestTicks - 2);
        // on its wheels again: drive on (also mid-roll, when it comes down the right way up and is not spinning hard)
        if (n > 0 && uy > 0.85f && (spin < 3f || RestTicks > 6) && (!Righting || vy <= 0.5f)) { _tvx = vx; _tvy = vy; _tvz = vz; return 1; }
        int restNeed = (int)(RightAfterSeconds / dt);
        if (!Righting && (RestTicks >= restNeed || TumbleTicks * dt > TumbleMaxSeconds))
        {
            // hop and turn back onto the wheels: the turn that brings the up axis to the sky, done over the flight
            Rot(0, 1, 0, out float ux, out uy, out float uz);
            // the turn that takes the up axis u to the sky is about u x Y = (-uz, 0, ux); flat on the roof (u = -Y) it rolls about the forward axis
            float axx = -uz, axz = ux, al = MathF.Sqrt(axx * axx + axz * axz);
            if (al < 1e-3f) { Rot(0, 0, -1, out axx, out _, out axz); al = MathF.Sqrt(axx * axx + axz * axz); }
            axx /= al; axz /= al;
            float angle = MathF.Acos(Math.Clamp(uy, -1f, 1f));
            float tAir = 2f * RightHop / Gravity;
            Wx = axx * angle / tAir; Wy = 0f; Wz = axz * angle / tAir;
            vy = RightHop; vx *= 0.3f; vz *= 0.3f;
            Righting = true; RestTicks = 0;
            rightingStarted = true;
        }
        _tvx = vx; _tvy = vy; _tvz = vz;
        return 0;
    }

    /// <summary>Ends a tumble on the wheels: the attitude goes back to the suspension, which settles onto the ground.</summary>
    public void EndTumble()
    {
        Tumbling = false; Righting = false;
        SPitch = TPitch; SRoll = TRoll; SPitchV = SRollV = 0f;
        LPitch = LPitchV = LRoll = LRollV = 0f; Yk = 0f; _gValid = false;
    }

    /// <summary>Floor centre (the kart's position) of the tumbling body.</summary>
    public void Origin(out float x, out float y, out float z)
    {
        Rot(0, -Shape.CgHeight, 0, out float ox, out float oy, out float oz);
        x = Cx + ox; y = Cy + oy; z = Cz + oz;
    }

    private void InvI(float x, float y, float z, out float ox, out float oy, out float oz)
    {
        // to body (conjugate), divide by the principal moments (right = pitch, up = yaw, back = roll), back to world
        RotInv(x, y, z, out float bx, out float by, out float bz);
        bx /= Shape.K2Pitch; by /= Shape.K2Yaw; bz /= Shape.K2Roll;
        Rot(bx, by, bz, out ox, out oy, out oz);
    }

    private void Rot(float x, float y, float z, out float ox, out float oy, out float oz)
    {
        // v + 2w (u x v) + 2 u x (u x v)
        float tx = 2f * (Qy * z - Qz * y), ty = 2f * (Qz * x - Qx * z), tz = 2f * (Qx * y - Qy * x);
        ox = x + Qw * tx + (Qy * tz - Qz * ty); oy = y + Qw * ty + (Qz * tx - Qx * tz); oz = z + Qw * tz + (Qx * ty - Qy * tx);
    }

    private void RotInv(float x, float y, float z, out float ox, out float oy, out float oz)
    {
        float qx = -Qx, qy = -Qy, qz = -Qz;
        float tx = 2f * (qy * z - qz * y), ty = 2f * (qz * x - qx * z), tz = 2f * (qx * y - qy * x);
        ox = x + Qw * tx + (qy * tz - qz * ty); oy = y + Qw * ty + (qz * tx - qx * tz); oz = z + Qw * tz + (qx * ty - qy * tx);
    }

    /// <summary>Orientation from heading, pitch (nose up +) and roll (right side down +): R = Ry(-psi) Rx(pitch) Rz(-roll).</summary>
    private void FromEuler(float psi, float pitch, float roll)
    {
        float cy = MathF.Cos(-psi * 0.5f), sy = MathF.Sin(-psi * 0.5f);
        float cx = MathF.Cos(pitch * 0.5f), sx = MathF.Sin(pitch * 0.5f);
        float cz = MathF.Cos(-roll * 0.5f), sz = MathF.Sin(-roll * 0.5f);
        // qy * qx
        float aw = cy * cx, ax = cy * sx, ay = sy * cx, az = -sy * sx;
        // (qy qx) * qz
        Qw = aw * cz - az * sz; Qx = ax * cz + ay * sz; Qy = ay * cz - ax * sz; Qz = aw * sz + az * cz;
    }

    private void Euler()
    {
        Rot(0, 0, -1, out float fx, out float fy, out float fz);
        Rot(1, 0, 0, out _, out float ry, out _);
        Rot(0, 1, 0, out _, out float uy, out _);
        TPitch = MathF.Asin(Math.Clamp(fy, -1f, 1f));
        TPsi = MathF.Abs(fx) + MathF.Abs(fz) > 1e-4f ? MathF.Atan2(fx, -fz) : TPsi;
        TRoll = MathF.Atan2(-ry, uy);
    }

    /// <summary>Test helper: the up vector's height component (1 = upright, -1 = on the roof).</summary>
    public float UpY { get { if (!Tumbling) return MathF.Cos(Pitch) * MathF.Cos(Roll); Rot(0, 1, 0, out _, out float uy, out _); return uy; } }
}
