using System;

namespace PartyElephant.Game.Highlights;

/// <summary>
/// The height a following camera frames while its kart is in the air (shared by Rally and Pop, live and replay). A camera that rides up and down with a
/// flying kart hides the jump: the kart stays still in the frame and the world drifts, so the fall reads slow and floaty even under real gravity. On the
/// ground the reference is the kart's own height; in the air it stays near the take-off height (the lip of the ramp, or higher ground the kart flies onto) and
/// follows only <see cref="Follow"/> of the height above it, so the kart visibly rises through the frame, drops back down and lands with a thump; a kart dropping below its take-off height
/// is followed by the same share, the lens staying at most <see cref="MaxAbove"/> over it.
/// Steps of the reference itself (take-off over a ramp, landing below or above the take-off height) are absorbed into an offset
/// that eases out over about half a second, so the reference never jumps.
/// </summary>
public sealed class AirHold
{
    /// <summary>The share of the height above the ground the camera follows while the kart flies.</summary>
    public float Follow { get => _follow ?? DefaultFollow; set => _follow = value; }
    private float? _follow;
    /// <summary>The share for new holds (1: the camera follows the kart in the air, the old behaviour; a dev switch for comparisons).</summary>
    public static float DefaultFollow = 0.3f;
    /// <summary>How quickly a step of the reference eases out (1/s).</summary>
    public float Settle = 4f;
    /// <summary>How far above a kart dropping below its take-off height the lens may stay (m).</summary>
    public float MaxAbove = 1.5f;

    private bool _has, _air;
    private int _id = int.MinValue;
    private float _g, _res, _launch;

    public bool Airborne => _has && _air;

    public void Reset() { _has = false; _res = 0; }

    /// <param name="id">The kart; a new kart starts afresh.</param>
    /// <param name="y">The kart's height.</param>
    /// <param name="airborne">The kart flies (off a ramp or a bump, not falling into a pit).</param>
    /// <param name="ground">Height of the ground under the kart (NaN: unknown); it marks the lip of a ramp and higher ground, never a floor to dive to.</param>
    /// <returns>The height to frame.</returns>
    public float Step(int id, float y, bool airborne, float ground, double dt)
    {
        if (!float.IsFinite(y)) return y;
        if (!_has || id != _id)
        {
            _has = true; _id = id; _air = airborne; _res = 0; _launch = y;
            _g = GroundOf(y, ground);
            return Target(y);
        }
        if (airborne && !_air) _launch = y;
        // what the old rule says for the new height, against what the new rule says: the difference is a step of the reference, absorbed and eased out
        float before = Target(y);
        _air = airborne;
        _g = GroundOf(y, ground);
        float after = Target(y);
        _res += before - after;
        _res *= MathF.Exp(-Settle * (float)Math.Clamp(dt, 0, 0.1));
        if (MathF.Abs(_res) < 1e-4f) _res = 0;
        return after + _res;
    }

    private float GroundOf(float y, float ground)
    {
        if (!_air) return y;
        bool known = float.IsFinite(ground);
        if (known && MathF.Abs(ground - y) < 0.5f) _launch = Math.Max(_launch, ground);     // still over the ramp: the lip is the take-off height
        // the take-off height, or higher ground the kart flies onto; never the floor of a gap it flies over (the lens would dive in mid-flight)
        return known && ground > _launch && ground <= y ? ground : _launch;
    }

    private float Target(float y)
    {
        if (!_air) return y;
        float t = _g + Follow * (y - _g);
        // dropping below the take-off height the lens follows only a share of the drop too, but stays at most MaxAbove over the kart
        return y < _g ? Math.Min(t, y + MaxAbove) : t;
    }
}
