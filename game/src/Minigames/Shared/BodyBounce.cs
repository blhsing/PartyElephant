using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// A kart body's visual suspension (TV only, Jingle Rally and Jingle Pop): an underdamped spring on the body's heave, pitch and roll over
/// the wheels, so a landing squats the body and lets it bob back up a couple of times, a bump jolts it and a crash pitches it into its nose.
/// It is driven by sudden changes of the kart's velocity (a landing stops the fall, a wall stops the kart) and by explicit kicks for
/// events (<see cref="Kick"/>). Small changes (network jitter, ordinary braking and steering) fall under a dead zone and do nothing.
/// The sim's own pitch and roll still come through <c>TiltSpring</c>; this rides on top, in the body's frame.
/// </summary>
public sealed class BodyBounce
{
    public float Heave, Pitch, Roll;        // m (positive = up), rad (positive = nose up), rad (positive = right side up)
    private float _vh, _vp, _vr;
    private Vector3 _prevPos, _prevVel;
    private bool _init;
    private int _warm;

    private const float W = 11f, Zeta = 0.22f;          // about 1.7 Hz, two or three visible bobs before it settles
    private const float MaxHeave = 0.24f, MaxPitch = 0.2f, MaxRoll = 0.16f;

    public void Reset() { _init = false; Heave = Pitch = Roll = _vh = _vp = _vr = 0f; }

    /// <summary>An event kick: <paramref name="heave"/> in m/s on the body (negative = squat), pitch and roll in rad/s.</summary>
    public void Kick(float heave, float pitch = 0f, float roll = 0f) { _vh += heave; _vp += pitch; _vr += roll; }

    /// <summary>Advances the spring. <paramref name="pos"/> is the kart's rendered position, <paramref name="fwd"/> its flat forward;
    /// <paramref name="teleport"/> (a respawn, a far kart) resets the velocity history without a kick.</summary>
    public void Step(Vector3 pos, Vector3 fwd, double dt, bool teleport = false)
    {
        float h = Math.Min((float)dt, 0.05f);
        if (h <= 1e-5f) return;
        var vel = (pos - _prevPos) / h;
        if (!_init || teleport || vel.LengthSquared() > 90f * 90f)
        {
            if (teleport) Reset();
            _init = true; _warm = 2; _prevPos = pos; _prevVel = Vector3.Zero;
            return;
        }
        _prevPos = pos;
        var dv = vel - _prevVel;
        _prevVel = vel;
        if (_warm > 0) { _warm--; dv = Vector3.Zero; }      // no velocity history yet: no kick
        // a landing (the fall stops): the body keeps going down and squats on its springs; a launch off a bump does the opposite, a little
        float dvy = dv.Y;
        if (Math.Abs(dvy) > 0.8f) _vh -= Math.Clamp((Math.Abs(dvy) - 0.8f) * Math.Sign(dvy) * 0.22f, -2.6f, 2.6f);
        // a hard stop or a shove: the body pitches into its nose (or squats back) and rolls away from a side hit
        var right = new Vector3(-fwd.Z, 0, fwd.X);
        float dvf = dv.X * fwd.X + dv.Z * fwd.Z, dvs = dv.X * right.X + dv.Z * right.Z;
        if (Math.Abs(dvf) > 2.2f) _vp += Math.Clamp((Math.Abs(dvf) - 2.2f) * Math.Sign(dvf) * 0.12f, -1.8f, 1.8f);
        if (Math.Abs(dvs) > 2.2f) _vr += Math.Clamp((Math.Abs(dvs) - 2.2f) * Math.Sign(dvs) * 0.1f, -1.5f, 1.5f);
        // underdamped springs back to rest
        float k = W * W, c = 2f * Zeta * W;
        _vh += (-k * Heave - c * _vh) * h; Heave += _vh * h;
        _vp += (-k * Pitch - c * _vp) * h; Pitch += _vp * h;
        _vr += (-k * Roll - c * _vr) * h; Roll += _vr * h;
        if (Math.Abs(Heave) > MaxHeave) { Heave = Math.Clamp(Heave, -MaxHeave, MaxHeave); _vh *= -0.3f; }      // the bump stop
        if (Math.Abs(Pitch) > MaxPitch) { Pitch = Math.Clamp(Pitch, -MaxPitch, MaxPitch); _vp *= -0.3f; }
        if (Math.Abs(Roll) > MaxRoll) { Roll = Math.Clamp(Roll, -MaxRoll, MaxRoll); _vr *= -0.3f; }
    }
}
