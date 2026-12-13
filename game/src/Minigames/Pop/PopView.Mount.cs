using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Mount guard for shots that follow a kart. The mount is rigid (fixed distance, no spring), so when something stands between it and the subject the
/// answer is a different mount, not a lagging camera: the guard keeps a slot (an angle about the subject and a lift, the distance never changes) and
/// moves to the first clear one with a hard cut when the current one has been blocked for a moment. It never moves back and forth: after a switch the new
/// slot is held for a second at least.
/// </summary>
public partial class PopView
{
    private sealed class MountState
    {
        public int Slot, Key = int.MinValue, FailCycles;
        public float Hold, Bad, Grace, HiddenT;
    }

    private readonly MountState _liveMount = new(), _repMount = new();

    // angle about the subject (deg, + = clockwise seen from above) and the lift in metres at the same distance
    private static readonly (float Yaw, float Lift)[] MountSlots =
    {
        (0, 0), (32, 0), (-32, 0), (0, 1.8f), (62, 0.8f), (-62, 0.8f), (32, 2.2f), (-32, 2.2f), (100, 1.2f), (-100, 1.2f), (150, 1.5f), (-150, 1.5f), (180, 1.8f),
    };

    private static Vector3 MountAt(Vector3 pos, Vector3 subject, int slot)
    {
        var off = pos - subject;
        var (yaw, lift) = MountSlots[slot];
        off = off.Rotated(Vector3.Up, Mathf.DegToRad(yaw));
        off.Y += lift;
        return subject + off;
    }

    /// <summary>The subject's chest point the line of sight is tested to (a falling kart is filmed from above the floor).</summary>
    private Vector3 MountSubjectPoint(Vector3 subject, float size)
    {
        var sp = subject + Vector3.Up * Mathf.Min(size * 0.6f, 1.6f);
        sp.Y = Mathf.Max(sp.Y, Mathf.Max(_scene.HeightAt(subject.X, subject.Z) + 0.6f, _scene.CameraSafeY(subject.X, subject.Z) - 0.6f));
        return sp;
    }

    private bool MountClear(Vector3 c, Vector3 sp, System.Collections.Generic.IReadOnlyList<Vector3> karts)
    {
        if (c.Y < sp.Y + 0.4f) return false;   // never a worm's-eye view from below a ledge
        for (int a = 0; a < 8; a++) { float an = a * Mathf.Tau / 8; if (_scene.HeightAt(c.X + Mathf.Sin(an) * 2.2f, c.Z + Mathf.Cos(an) * 2.2f) > c.Y - 0.8f) return false; }   // not hugging a slope or a cliff
        if (c.Y < _scene.HeightAt(c.X, c.Z) + 1.1f || c.Y < _scene.CameraSafeY(c.X, c.Z) - 0.05f) return false;
        if (new Vector2(c.X, c.Z).Length() > _scene.Radius * 0.985f || c.Y > _scene.CeilingAt(c.X, c.Z) - 1.5f) return false;
        if ((_scene.PushOut(c, sp, 0.8f) - c).LengthSquared() > 0.09f) return false;
        if (!LineOfSight(c, sp) || !_scene.ConeClear(c, sp, 1.0f)) return false;
            foreach (var kp in karts)
                if ((kp - sp).LengthSquared() > 2.5f && new Vector2(c.X - kp.X, c.Z - kp.Z).Length() < 3.0f && c.Y < kp.Y + 5f) return false;
        return true;
    }

    /// <summary>Returns the mount to use this frame. <paramref name="switched"/> is true when the slot changed (the caller cuts). <paramref name="exhausted"/> when no slot is clear.</summary>
    private Vector3 GuardMount(MountState st, int key, Vector3 pos, Vector3 subject, float size, double dt, bool hidden, System.Collections.Generic.IReadOnlyList<Vector3> karts, out bool switched, out bool exhausted, float maxYaw = 180f)
    {
        switched = false; exhausted = false;
        if (key != st.Key) { st.Key = key; st.Slot = 0; st.Hold = 0; st.Bad = 0; st.Grace = 0.4f; st.FailCycles = 0; }
        var sp = MountSubjectPoint(subject, size);
        float d = (float)dt;
        st.Hold -= d; st.Grace -= d;
        st.HiddenT = hidden && st.Grace <= 0 ? st.HiddenT + d : 0f;
        if (st.HiddenT > 1.3f) { st.HiddenT = 0; exhausted = true; }
        var cur = MountAt(pos, subject, st.Slot);
        bool ok = MountClear(cur, sp, karts) && !(hidden && st.Grace <= 0);
        st.Bad = ok ? 0 : st.Bad + d;
        if (st.Bad < 0.2f || (st.Hold > 0 && st.Bad < 0.35f)) return cur;
        for (int i = 0; i < MountSlots.Length; i++)
        {
            int s = (st.Slot + 1 + i) % MountSlots.Length;
            if (s == st.Slot || MathF.Abs(MountSlots[s].Yaw) > maxYaw) continue;   // maxYaw: a choreographed orbit (the celebration) only takes small nudges
            var c = MountAt(pos, subject, s);
            if (!MountClear(c, sp, karts)) continue;
            st.Slot = s; st.Hold = 2.6f; st.Grace = 0.45f; st.Bad = 0; st.FailCycles = 0;
            switched = true;
            return c;
        }
        st.Hold = 0.25f; st.FailCycles++;
        exhausted = st.FailCycles >= 3;
        return cur;
    }
}

public partial class PopView
{
    private static float WrapPi(float a) => Mathf.Wrap(a, -Mathf.Pi, Mathf.Pi);

    private static float DampScalar(float cur, float target, ref float vel, float smoothTime, float maxSpeed, float dt)
    {
        float om = 2f / MathF.Max(0.0001f, smoothTime), x = om * dt;
        float e = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float change = cur - target, maxChange = maxSpeed * smoothTime;
        change = Mathf.Clamp(change, -maxChange, maxChange);
        float t = cur - change, temp = (vel + om * change) * dt;
        vel = (vel - om * temp) * e;
        float res = t + (change + temp) * e;
        if ((target - cur > 0f) == (res > target)) { res = target; vel = (res - target) / MathF.Max(dt, 1e-4f); }
        return res;
    }

    /// <summary>
    /// Heading for follow cameras: the filtered direction of travel above ~3 m/s; held while the kart spins (yaw rate above 90 deg/s, or the body more than 60 deg off its
    /// travel direction), is hit, in the air, falling or slow. Its own rate is capped at 60 deg/s and it eases back onto the travel direction over about a second.
    /// </summary>
    private static void UpdateCamHeading(K k, float dt, bool teleport)
    {
        var v = k.AbV;
        float sp = v.Length();
        float travel = MathF.Atan2(v.X, -v.Y);
        if (!k.CamYawInit || teleport) { k.CamYaw = k.Yaw; k.CamYawV = 0; k.CamYawInit = true; return; }
        bool spin = MathF.Abs(k.YawRate) > 1.57f || (sp > 3f && MathF.Abs(WrapPi(k.Yaw - travel)) > 1.05f) || k.State is not (0 or 1);
        if (spin || sp < 3f)
        {
            // hold: the camera keeps its heading, any turning rate dies out smoothly
            k.CamYawV *= MathF.Exp(-dt * 9f);
            k.CamYaw += k.CamYawV * dt;
            return;
        }
        float delta = WrapPi(travel - k.CamYaw);   // CamYaw itself is unwrapped, so recorded headings interpolate linearly
        float step = DampScalar(0f, delta, ref k.CamYawV, 0.55f, Mathf.DegToRad(60f), dt);
        k.CamYaw += step;
    }
}
