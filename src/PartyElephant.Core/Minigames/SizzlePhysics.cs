using System.Numerics;

namespace PartyElephant.Core.Minigames;

/// <summary>
/// Sizzle Cube physics: one rigid steak cube in one kinematic frying pan, deterministic (fixed sub-steps, no
/// randomness). Units: 1 ≈ 30 cm (the cube is a big 14 cm chunk of steak, the pan 33 cm across).
/// Frame: Y up, +Z toward the player / the handle, +X to the player's right. The origin is the centre of the pan
/// floor when the pan rests on the hob.
///
/// The pan: a flat floor (radius <see cref="FloorR"/>), a curved wall (circular fillet of radius <see cref="ArcR"/>
/// turning into a straight wall at <see cref="WallDeg"/>°) up to the rim (<see cref="RimR"/>, <see cref="Depth"/>
/// above the floor). It is moved by the player: its tilt follows the phone (rate-limited), and a flick of the phone
/// starts a <b>toss</b>: the pan is jerked up and, at the same time, snapped about a horizontal axis through its
/// centre so that one edge rises faster (the "lifted edge": the pan's low side when it is tilted, else the far side),
/// then stopped hard and lowered again. The cube is NOT scripted: it is a rigid body (mass 1, uniform cube inertia)
/// with gravity, sequential-impulse contacts at its 8 rounded corners against the moving pan surface, Coulomb
/// friction (oily: low), a little restitution, and viscous oil drag while it touches. It leaves the pan when the pan
/// brakes faster than gravity, carrying the spin the off-centre push of the rising edge gave it, and lands on
/// whatever face physics dictates. A cube whose centre passes the rim is lost.
/// </summary>
public sealed class SizzlePhysics
{
    // ---- geometry ----
    public const float Cube = 0.30f;                 // edge length (≈ 1/4 of the rim diameter)
    public const float Round = 0.02f;                // corner rounding (collision spheres at the corners)
    public const float FloorR = 0.44f;               // flat floor radius
    public const float ArcR = 0.10f;                  // fillet radius between floor and wall
    public const float WallDeg = 65f;                // straight wall angle from horizontal
    public const float Depth = 0.24f;                // rim height above the floor
    public const float BaseR = 0.46f;                // radius of the flat base underneath (the tilt pivot)
    public static readonly float ArcEndR, ArcEndY, WallSlope, RimR;

    // ---- physics tuning ----
    public const float Gravity = 32f;                // units/s² (9.8 m/s² at 1 unit ≈ 0.3 m)
    public const float Mu = 0.12f;                   // oily steel floor: low Coulomb friction (slides above ~7°)
    public const float MuWall = 0.05f;               // the oily wall and rim: a leaning cube slides back down
    public const float Restitution = 0.2f;           // meat barely bounces
    public const float BounceMinSpeed = 0.7f;        // slower impacts do not bounce at all
    public const float OilDrag = 2.5f;               // 1/s, viscous drag on sliding while touching the oil
    public const float OilSpinDrag = 2.0f;           // 1/s, same for spin relative to the pan
    public const int SubSteps = 4;
    public const int Iterations = 8;
    private const float Beta = 0.25f, Slop = 0.002f;
    private const float InvM = 1f, InvI = 6f / (Cube * Cube);

    // ---- pan control ----
    public const float TiltMax = 0.32f;              // rad of pan tilt at full phone tilt (±1 = 45° phone)
    public const float TiltLag = 0.06f;              // s, low-pass of the phone tilt
    public const float TiltRate = 3.5f;              // rad/s, fastest pan tilt
    public const float FlickMax = 4.5f;              // g, clamp for fairness across phones
    public const float LiftPerG = 1.95f;             // units/s of peak pan lift speed per g of flick
    public const float SnapPerG = 2.9f;              // rad/s of peak pan snap rotation per g of flick
    public const float RiseT = 0.05f, BrakeT = 0.03f; // s: toss acceleration, then hard stop
    public const float ReturnRate = 9f;              // 1/s, pan lowers back to the hob after a toss
    public const float FarBias = 0.08f;              // a level pan lifts its far edge (cube rolls toward the player)
    public const float PullPerG = 0.6f;              // units/s per g: the pan is jerked back, away from the lifted edge
    public const float CatchPerG = 0.08f;            // units of sideways catch per g, toward where the cube rolls
    public const float CatchRate = 9f, CatchSeconds = 0.4f, CenterRate = 2.2f;
    public const float TossSeconds = RiseT + BrakeT + 0.3f;   // a new toss can start after this

    static SizzlePhysics()
    {
        float a = WallDeg * MathF.PI / 180f;
        ArcEndR = FloorR + ArcR * MathF.Sin(a);
        ArcEndY = ArcR * (1 - MathF.Cos(a));
        WallSlope = MathF.Tan(a);
        RimR = ArcEndR + (Depth - ArcEndY) / WallSlope;
    }

    /// <summary>Height of the pan's inner surface at radius r (pan-local) and its slope dh/dr.</summary>
    public static float Surface(float r, out float slope)
    {
        if (r <= FloorR) { slope = 0; return 0; }
        if (r <= ArcEndR)
        {
            float d = r - FloorR, s = MathF.Sqrt(MathF.Max(1e-8f, ArcR * ArcR - d * d));
            slope = d / s;
            return ArcR - s;
        }
        slope = WallSlope;
        return ArcEndY + (r - ArcEndR) * WallSlope;
    }

    // ---- state: cube ----
    public Vector3 X, V, W;                         // centre, velocity, angular velocity (world)
    public Quaternion Q = Quaternion.Identity;      // cube-local → world
    public bool Lost;
    // ---- state: pan ----
    public Vector2 Tilt;                            // pan tilt as a rotation vector (about X, about Z), rad
    public Vector2 TiltTarget;
    public Vector2 Snap;                            // toss snap rotation (same form), rad
    public float Lift;                              // toss lift, units
    public Vector2 Shift;                           // toss "catch": the pan follows the cube sideways (x, z), units
    public float TossT = -1;                        // s since the toss began, −1 = none
    private float _tossV;
    private Vector2 _tossW;
    private Vector2 _tossShift, _tossPull;
    public Vector3 PanPos;
    public Quaternion PanQ = Quaternion.Identity;
    public Vector3 PanVel, PanOmega;
    // ---- per-step outputs ----
    public int Touching;                            // corners touching in the last sub-step
    public float Impact;                            // strongest normal impact speed since ResetImpact
    public int AirSubSteps;                         // sub-steps since the cube last touched

    public SizzlePhysics Clone() => (SizzlePhysics)MemberwiseClone();

    public static Vector3 RestPos => new(0, Cube / 2 + 0.0005f, 0);

    public void Reset()
    {
        X = RestPos; V = W = Vector3.Zero; Q = Quaternion.Identity; Lost = false;
        Touching = 4; AirSubSteps = 0; Impact = 0;
    }

    public bool Tossing => TossT >= 0;

    /// <summary>Phone tilt (−1..1, x = roll right, y = top edge raised) → target pan tilt.</summary>
    public void SetTilt(float tx, float ty)
    {
        tx = Math.Clamp(tx, -1, 1); ty = Math.Clamp(ty, -1, 1);
        TiltTarget = new Vector2(ty * TiltMax, -tx * TiltMax);
    }

    /// <summary>Lifted-edge direction (x, z) for a phone tilt: the pan's LOW side (where the cube slid: the curved wall
    /// scoops it up and over, the classic pan toss), the far edge when the pan is level. The cube rolls away from it.</summary>
    public static Vector2 LiftedEdge(float tx, float ty)
    {
        var k = new Vector2(Math.Clamp(tx, -1, 1), Math.Clamp(ty, -1, 1) - FarBias);
        return k.LengthSquared() < 1e-8f ? new Vector2(0, -1) : Vector2.Normalize(k);
    }

    /// <summary>Start a toss for a flick of <paramref name="g"/> (g above rest) with the phone at tilt (tx, ty).</summary>
    public bool Toss(float g, float tx, float ty)
    {
        if (Tossing || Lost) return false;
        g = Math.Clamp(g, 0, FlickMax);
        var k = LiftedEdge(tx, ty);
        // rotation axis (as (about X, about Z)) that lifts the edge k: axis = k × up = (−kz, 0, kx)
        _tossW = new Vector2(-k.Y, k.X) * (SnapPerG * g);
        _tossV = LiftPerG * g;
        _tossShift = -k * (CatchPerG * g);
        _tossPull = -k * (PullPerG * g);
        TossT = 0;
        return true;
    }

    private void UpdatePan(float h)
    {
        // tilt: low-pass + rate limit
        var d = (TiltTarget - Tilt) * MathF.Min(1, h / TiltLag);
        float dl = d.Length(), max = TiltRate * h;
        if (dl > max) d *= max / dl;
        Tilt += d;
        // toss profile
        if (TossT >= 0)
        {
            TossT += h;
            float u = -1;
            if (TossT <= RiseT) u = MathF.Sin(MathF.PI / 2 * TossT / RiseT);
            else if (TossT <= RiseT + BrakeT) u = 1 - (TossT - RiseT) / BrakeT;
            if (u >= 0) { Lift += _tossV * u * h; Snap += _tossW * u * h; Shift += _tossPull * u * h; }
            else
            {
                float k = MathF.Min(1, ReturnRate * h);
                Lift -= Lift * k; Snap -= Snap * k;
                if (TossT >= TossSeconds) TossT = -1;
            }
        }
        else if (Lift != 0 || Snap != Vector2.Zero)
        {
            float k = MathF.Min(1, ReturnRate * h);
            Lift -= Lift * k; Snap -= Snap * k;
            if (MathF.Abs(Lift) < 1e-4f && Snap.LengthSquared() < 1e-8f) { Lift = 0; Snap = Vector2.Zero; }
        }
        var oldPos = PanPos; var oldQ = PanQ;
        // sideways catch: glide under the flying cube, then drift back to the middle (slowly: the cube rides along)
        if (TossT > RiseT + BrakeT && TossT < CatchSeconds) Shift += (_tossShift - Shift) * MathF.Min(1, CatchRate * h);
        else if (Shift != Vector2.Zero) { Shift -= Shift * MathF.Min(1, CenterRate * h); if (Shift.LengthSquared() < 1e-8f) Shift = Vector2.Zero; }
        // a tilted pan pivots on the low edge of its base on the hob: its centre rises
        float tiltAng = Tilt.Length();
        PanPos = new Vector3(Shift.X, Lift + BaseR * MathF.Sin(tiltAng), Shift.Y);
        PanQ = PanRotation(Tilt + Snap);
        PanVel = (PanPos - oldPos) / h;
        var dq = PanQ * Quaternion.Conjugate(oldQ);
        if (dq.W < 0) dq = -dq;
        PanOmega = new Vector3(dq.X, dq.Y, dq.Z) * (2f / h);
    }

    /// <summary>Pan orientation for a rotation vector (about X, about Z).</summary>
    public static Quaternion PanRotation(Vector2 a)
    {
        float ang = a.Length();
        return ang < 1e-7f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(new Vector3(a.X / ang, 0, a.Y / ang), ang);
    }

    private static readonly Vector3[] Corners = BuildCorners();
    private static Vector3[] BuildCorners()
    {
        float c = Cube / 2 - Round;
        var r = new Vector3[8];
        for (int i = 0; i < 8; i++) r[i] = new Vector3((i & 1) == 0 ? -c : c, (i & 2) == 0 ? -c : c, (i & 4) == 0 ? -c : c);
        return r;
    }

    private struct Contact
    {
        public Vector3 R, N, Vp, Jt;
        public float Depth, Bounce, Jn, Mu;
    }

    public const float CounterY = -0.04f;           // the hob top (under the pan's thick base), where a lost cube lands
    private const int RimSamples = 5;

    private void AddContact(Span<Contact> cs, ref int n, Vector3 rc, Vector3 nw, Vector3 vp, float depth, float mu)
    {
        float vn0 = Vector3.Dot(V + Vector3.Cross(W, rc) - vp, nw);
        if (-vn0 > Impact) Impact = -vn0;
        cs[n++] = new Contact { R = rc, N = nw, Vp = vp, Depth = depth, Mu = mu, Bounce = vn0 < -BounceMinSpeed ? -Restitution * vn0 : 0 };
    }

    /// <summary>Advance one 60 Hz tick.</summary>
    public void Step(float dt)
    {
        float h = dt / SubSteps;
        for (int s = 0; s < SubSteps; s++) SubStep(h);
    }

    private void SubStep(float h)
    {
        UpdatePan(h);
        V.Y -= Gravity * h;
        Span<Contact> cs = stackalloc Contact[8 + RimSamples];
        int n = 0;
        var invPan = Quaternion.Conjugate(PanQ);
        var cl = Vector3.Transform(X - PanPos, invPan);
        float cr = MathF.Sqrt(cl.X * cl.X + cl.Z * cl.Z);
        for (int i = 0; i < 8; i++)
        {
            var r = Vector3.Transform(Corners[i], Q);
            var p = X + r;
            Vector3 nw, vp;
            float d, mu = Mu;
            if (Lost)
            {
                d = p.Y - CounterY - Round;
                if (d >= 0) continue;
                nw = Vector3.UnitY; vp = Vector3.Zero;
            }
            else
            {
                var pl = Vector3.Transform(p - PanPos, invPan);
                float rr = MathF.Sqrt(pl.X * pl.X + pl.Z * pl.Z);
                // past the rim: air (the rim edge itself is handled below)
                if (rr > RimR) continue;
                float hgt = Surface(rr, out float slope);
                var nl = rr > 1e-6f ? Vector3.Normalize(new Vector3(-slope * pl.X / rr, 1, -slope * pl.Z / rr)) : Vector3.UnitY;
                d = (pl.Y - hgt) * nl.Y - Round;
                if (d >= 0) continue;
                nw = Vector3.Transform(nl, PanQ);
                vp = PanVel + Vector3.Cross(PanOmega, p - nw * Round - PanPos);
                if (slope > 0.05f) mu = MuWall;
            }
            AddContact(cs, ref n, r - nw * Round, nw, vp, -d, mu);
        }
        // the rim edge against the cube's faces (a cube teetering on the rim, or hitting it from above)
        if (!Lost && cr > RimR - Cube * 0.9f)
        {
            var invQ = Quaternion.Conjugate(Q);
            float baseA = MathF.Atan2(cl.Z, cl.X), hh = Cube / 2;
            for (int s = 0; s < RimSamples; s++)
            {
                float a = baseA + (s - (RimSamples - 1) / 2f) * 0.2f;
                var rimW = PanPos + Vector3.Transform(new Vector3(RimR * MathF.Cos(a), Depth, RimR * MathF.Sin(a)), PanQ);
                var lp = Vector3.Transform(rimW - X, invQ);
                var ap = new Vector3(MathF.Abs(lp.X), MathF.Abs(lp.Y), MathF.Abs(lp.Z));
                if (ap.X >= hh || ap.Y >= hh || ap.Z >= hh) continue;
                // push out along the axis of least penetration
                Vector3 ln;
                float pen;
                if (hh - ap.X <= hh - ap.Y && hh - ap.X <= hh - ap.Z) { pen = hh - ap.X; ln = new Vector3(MathF.Sign(lp.X), 0, 0); }
                else if (hh - ap.Y <= hh - ap.Z) { pen = hh - ap.Y; ln = new Vector3(0, MathF.Sign(lp.Y), 0); }
                else { pen = hh - ap.Z; ln = new Vector3(0, 0, MathF.Sign(lp.Z)); }
                var nw = -Vector3.Transform(ln, Q);          // from the rim into the cube
                var vp = PanVel + Vector3.Cross(PanOmega, rimW - PanPos);
                AddContact(cs, ref n, rimW - X, nw, vp, pen, MuWall);
            }
        }
        Touching = n;
        if (n > 0)
        {
            AirSubSteps = 0;
            for (int it = 0; it < Iterations; it++)
                for (int k = 0; k < n; k++)
                {
                    ref var c = ref cs[k];
                    var vr = V + Vector3.Cross(W, c.R) - c.Vp;
                    float vn = Vector3.Dot(vr, c.N);
                    var rn = Vector3.Cross(c.R, c.N);
                    float kn = InvM + InvI * rn.LengthSquared();
                    float target = MathF.Max(c.Bounce, Beta * MathF.Max(0, c.Depth - Slop) / h);
                    float dj = (target - vn) / kn;
                    float old = c.Jn;
                    c.Jn = MathF.Max(0, old + dj);
                    dj = c.Jn - old;
                    V += c.N * (dj * InvM);
                    W += rn * (dj * InvI);
                    // friction (Coulomb cone, accumulated)
                    vr = V + Vector3.Cross(W, c.R) - c.Vp;
                    var vt = vr - c.N * Vector3.Dot(vr, c.N);
                    float vtl = vt.Length();
                    if (vtl < 1e-7f) continue;
                    var t = vt / vtl;
                    var rt = Vector3.Cross(c.R, t);
                    float kt = InvM + InvI * rt.LengthSquared();
                    var jt = c.Jt - t * (vtl / kt);
                    float lim = c.Mu * c.Jn, jl = jt.Length();
                    if (jl > lim) jt *= lim / jl;
                    var dJ = jt - c.Jt;
                    c.Jt = jt;
                    V += dJ * InvM;
                    W += Vector3.Cross(c.R, dJ) * InvI;
                }
            // the oil: viscous drag on sliding and spinning relative to the pan (not on lifting off)
            var nAvg = Vector3.Zero;
            for (int k = 0; k < n; k++) nAvg += cs[k].N;
            nAvg = Vector3.Normalize(nAvg);
            var vpC = Lost ? Vector3.Zero : PanVel + Vector3.Cross(PanOmega, X - PanPos);
            var rel = V - vpC;
            var relT = rel - nAvg * Vector3.Dot(rel, nAvg);
            V -= relT * MathF.Min(1, OilDrag * h);
            var om = Lost ? Vector3.Zero : PanOmega;
            W -= (W - om) * MathF.Min(1, OilSpinDrag * h);
        }
        else AirSubSteps++;
        X += V * h;
        float wl = W.Length();
        if (wl > 1e-7f) Q = Quaternion.Normalize(Quaternion.Concatenate(Q, Quaternion.CreateFromAxisAngle(W / wl, wl * h)));
        if (!Lost && LeftThePan()) Lost = true;
    }

    /// <summary>The cube's centre is beyond the rim and below it or moving away: it is out.</summary>
    private bool LeftThePan()
    {
        var pl = Vector3.Transform(X - PanPos, Quaternion.Conjugate(PanQ));
        float r = MathF.Sqrt(pl.X * pl.X + pl.Z * pl.Z);
        if (pl.Y < -0.4f) return true;
        if (r <= RimR + 0.01f) return false;
        var vl = Vector3.Transform(V - PanVel, Quaternion.Conjugate(PanQ));
        float vr = (pl.X * vl.X + pl.Z * vl.Z) / r;
        return pl.Y < Depth + Cube * 0.5f || vr > 0;
    }

    // ---- state export for the phone's own-pan prediction (PROTOCOL "Phone views", `sz.ph`) ----
    /// <summary>Scale of the exported floats (0.1 mm, 0.0001 rad, 0.0001 units/s).</summary>
    public const float StateScale = 10000f;
    /// <summary>Length of the always-present head of <see cref="ExportState"/>; the moving block follows only when non-zero.</summary>
    public const int StateHead = 13, StateFull = StateHead + 25;
    private const int MoveEps = 200;  // 0.02 units/s (6 mm/s), 0.02 rad/s

    private static int E(float v) => (int)MathF.Round(Math.Clamp(v, -200_000f, 200_000f) * StateScale);
    private static float D(int v) => v / StateScale;

    /// <summary>
    /// The whole physics state as integers (×<see cref="StateScale"/>), enough to continue the simulation elsewhere (the phone's own-pan
    /// predictor replays its newer inputs from it). Head (always): X[3], Q[4] (x, y, z, w), Tilt[2], Touching, AirSubSteps, Lost (0/1),
    /// <paramref name="extra"/> (the sim's rest bookkeeping, passed through). Then, only when any of it is non-zero, the moving block:
    /// V[3], W[3], Snap[2], Lift, Shift[2], toss sub-steps (−1 = no toss), toss lift speed, toss snap[2], toss catch[2], toss pull[2],
    /// PanVel[3], PanOmega[3]. PanPos and PanQ follow from Tilt, Snap, Lift and Shift.
    /// </summary>
    public int[] ExportState(int extra = 0)
    {
        var head = new[]
        {
            E(X.X), E(X.Y), E(X.Z), E(Q.X), E(Q.Y), E(Q.Z), E(Q.W), E(Tilt.X), E(Tilt.Y), Touching, Math.Min(AirSubSteps, 9999), Lost ? 1 : 0, extra,
        };
        int toss = TossT < 0 ? -1 : (int)MathF.Round(TossT * SubSteps * 60f);
        var mv = new[]
        {
            E(V.X), E(V.Y), E(V.Z), E(W.X), E(W.Y), E(W.Z), E(Snap.X), E(Snap.Y), E(Lift), E(Shift.X), E(Shift.Y), toss, E(_tossV),
            E(_tossW.X), E(_tossW.Y), E(_tossShift.X), E(_tossShift.Y), E(_tossPull.X), E(_tossPull.Y),
            E(PanVel.X), E(PanVel.Y), E(PanVel.Z), E(PanOmega.X), E(PanOmega.Y), E(PanOmega.Z),
        };
        // a cube at rest keeps some solver residue in V and W (and micro-bounces): below MoveEps it counts as still (a steady, short view)
        bool moving = toss >= 0;
        for (int i = 0; i < mv.Length && !moving; i++) if (i != 11 && Math.Abs(mv[i]) > MoveEps) moving = true;
        return moving ? [.. head, .. mv] : head;
    }

    /// <summary>Loads an <see cref="ExportState"/> array (tests; the phone does the same in JS). Returns the passed-through extra.</summary>
    public int ImportState(int[] s)
    {
        X = new Vector3(D(s[0]), D(s[1]), D(s[2]));
        Q = Quaternion.Normalize(new Quaternion(D(s[3]), D(s[4]), D(s[5]), D(s[6])));
        Tilt = new Vector2(D(s[7]), D(s[8]));
        Touching = s[9]; AirSubSteps = s[10]; Lost = s[11] != 0;
        bool mv = s.Length >= StateFull;
        int o = StateHead;
        V = mv ? new Vector3(D(s[o]), D(s[o + 1]), D(s[o + 2])) : Vector3.Zero;
        W = mv ? new Vector3(D(s[o + 3]), D(s[o + 4]), D(s[o + 5])) : Vector3.Zero;
        Snap = mv ? new Vector2(D(s[o + 6]), D(s[o + 7])) : Vector2.Zero;
        Lift = mv ? D(s[o + 8]) : 0;
        Shift = mv ? new Vector2(D(s[o + 9]), D(s[o + 10])) : Vector2.Zero;
        TossT = mv && s[o + 11] >= 0 ? s[o + 11] / (SubSteps * 60f) : -1;
        _tossV = mv ? D(s[o + 12]) : 0;
        _tossW = mv ? new Vector2(D(s[o + 13]), D(s[o + 14])) : Vector2.Zero;
        _tossShift = mv ? new Vector2(D(s[o + 15]), D(s[o + 16])) : Vector2.Zero;
        _tossPull = mv ? new Vector2(D(s[o + 17]), D(s[o + 18])) : Vector2.Zero;
        PanVel = mv ? new Vector3(D(s[o + 19]), D(s[o + 20]), D(s[o + 21])) : Vector3.Zero;
        PanOmega = mv ? new Vector3(D(s[o + 22]), D(s[o + 23]), D(s[o + 24])) : Vector3.Zero;
        PanPos = new Vector3(Shift.X, Lift + BaseR * MathF.Sin(Tilt.Length()), Shift.Y);
        PanQ = PanRotation(Tilt + Snap);
        TiltTarget = Tilt;
        return s[12];
    }

    /// <summary>The pan's up direction (world).</summary>
    public Vector3 PanUp => Vector3.Transform(Vector3.UnitY, PanQ);

    /// <summary>The cube's centre in pan-local coordinates.</summary>
    public Vector3 LocalPos => Vector3.Transform(X - PanPos, Quaternion.Conjugate(PanQ));

    /// <summary>Speed of the cube relative to the pan surface under it, and spin relative to the pan.</summary>
    public float RelSpeed => (V - (PanVel + Vector3.Cross(PanOmega, X - PanPos))).Length();
    public float RelSpin => (W - PanOmega).Length();
}
