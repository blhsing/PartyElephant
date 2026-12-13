using System;
using System.Numerics;

namespace PartyElephant.Game.Highlights;

/// <summary>
/// The heading a follow camera uses (shared by Rally and Pop, one rule). It tracks the direction of travel (filtered velocity) instead of the kart's body yaw,
/// so a spinning, sliding or tumbling kart turns in frame while the camera stays put. The heading is held while the kart spins (yaw rate over 90 deg/s), its body
/// is over 60 deg off the travel direction, it tumbles or has just been hit (<c>hold</c>), or it is slow (under 3 m/s); afterwards the camera eases back onto the
/// travel direction over about a second. The camera yaw rate is capped at 60 deg/s and accelerates smoothly.
/// </summary>
public sealed class HeadingFollower
{
    public const float MaxRate = 60f * MathF.PI / 180f, SpinRate = 90f * MathF.PI / 180f, OffTravel = 60f * MathF.PI / 180f, MinSpeed = 3f;
    private Vector3 _pos, _vel; private float _head, _yawRate, _camRate, _recover;
    private bool _has;
    public float Yaw = float.NaN;
    public bool Holding { get; private set; }
    public int Id = int.MinValue;

    public void Reset() { _has = false; Yaw = float.NaN; _camRate = 0; _recover = 0; }

    private static float Wrap(float a) { a %= 2 * MathF.PI; if (a > MathF.PI) a -= 2 * MathF.PI; else if (a < -MathF.PI) a += 2 * MathF.PI; return a; }

    /// <param name="rate">How quickly the camera turns toward the travel direction (1/s; the existing per-shot smoothing rate).</param>
    /// <param name="hold">Extra reasons to hold the heading (tumbling, hit, spun out).</param>
    public float Follow(int id, Vector3 pos, float heading, float rate, bool hold, double dt)
    {
        float h = (float)dt;
        if (id != Id) { Id = id; Reset(); }
        if (h < 1e-5f) return float.IsNaN(Yaw) ? heading : Yaw;
        bool jump = _has && (pos - _pos).Length() > 5f;
        if (!_has || jump || h > 0.25f)
        {
            _has = true; _pos = pos; _vel = Vector3.Zero; _head = heading; _yawRate = 0; _camRate = 0; _recover = 1;
            if (float.IsNaN(Yaw) || jump) Yaw = heading;
            return Yaw;
        }
        var raw = (pos - _pos) / h; raw.Y = 0;
        _vel += (raw - _vel) * (1f - MathF.Exp(-8f * h));
        _yawRate += (Wrap(heading - _head) / h - _yawRate) * (1f - MathF.Exp(-12f * h));
        _pos = pos; _head = heading;
        float speed = _vel.Length();
        float travel = speed > 0.01f ? MathF.Atan2(_vel.X, -_vel.Z) : heading;
        bool spinning = MathF.Abs(_yawRate) > SpinRate;
        bool sideways = speed > MinSpeed && MathF.Abs(Wrap(heading - travel)) > OffTravel;
        Holding = hold || spinning || sideways || speed < MinSpeed;
        float target = speed > MinSpeed ? travel : Yaw;
        float desired = 0f;
        if (Holding) _recover = 0f;
        else
        {
            _recover = MathF.Min(1f, _recover + h);                         // ease back onto the travel direction over about a second
            desired = Math.Clamp(Wrap(target - Yaw) * rate * _recover, -MaxRate, MaxRate);
        }
        _camRate += (desired - _camRate) * (1f - MathF.Exp(-6f * h));       // smooth acceleration of the camera's own turn
        Yaw = Wrap(Yaw + _camRate * h);
        return Yaw;
    }
}
