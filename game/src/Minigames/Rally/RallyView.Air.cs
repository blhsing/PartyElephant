using System;
using Godot;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Minigames.Shared;
using PartyElephant.Game.Rally;

namespace PartyElephant.Game.Minigames;

/// <summary>Jumps on the TV: the measurement of how a flight reads on screen (<see cref="AirCheck"/>).</summary>
public partial class RallyView
{
    private readonly AirCheck _airCheck = new("rally");
    private readonly AirHold _repHold = new(), _repHoldO = new();

    /// <summary>Height of the road under a kart in the air (NaN over a gap or off the road; the kart's own height when it is on the ground).</summary>
    private float GroundUnder(K k)
    {
        if (k.State != 2 || _model is null) return k.Pos.Y;
        var tp = _model.Project(k.Pos.X, k.Pos.Z, k.Seg);
        return _model.HasGround(tp) ? _model.GroundHeight(tp) : float.NaN;
    }

    private int _ldId = -1; private bool _ldAir; private float _ldPrevY, _ldVy, _ldX, _ldV; private double _ldLandAt = -100;

    /// <summary>True for about 0.8 s after the subject landed (the lens zooms back in gently).</summary>
    private bool JustLanded => Age - _ldLandAt < 0.8;

    /// <summary>
    /// The landing thump: when the subject lands from a real flight, the lens dips briefly (an under-damped spring kicked downward, deeper for a harder
    /// landing, at most about 17 cm) as if the camera operator felt the impact. Never in the winner's celebration or after the race.
    /// </summary>
    private float LandingDip(bool hlNow, bool cut, double dt)
    {
        var s = GuardSubject(hlNow);
        float h = (float)Math.Min(dt, 0.05);
        if (s is null || s.Id != _ldId || cut) { _ldId = s?.Id ?? -1; _ldAir = s?.State == 2; _ldPrevY = s?.Pos.Y ?? 0; _ldVy = 0; if (cut) _ldX = _ldV = 0; }
        else
        {
            bool air = s.State == 2;
            if (air && h > 1e-5f) _ldVy = (s.Pos.Y - _ldPrevY) / h;
            if (_ldAir && !air)
            {
                _ldLandAt = Age;
                float vy = -_ldVy;
                bool calm = Ended || (!hlNow && _dir.Kind is ShotKind.Celebrate or ShotKind.Grid) || (hlNow && _hl.Current is { Rig: CamRig.Celebrate or CamRig.Finish });
                if (vy > 3f && !calm && AirHold.DefaultFollow < 1f) _ldV -= Math.Min(vy, 20f) * 0.2f;
            }
            _ldAir = air; _ldPrevY = s.Pos.Y;
        }
        if (_ldX != 0 || _ldV != 0)
        {
            const float w = 14f, zeta = 0.55f;
            _ldV += (-w * w * _ldX - 2f * zeta * w * _ldV) * h;
            _ldX += _ldV * h;
            if (MathF.Abs(_ldX) < 1e-3f && MathF.Abs(_ldV) < 1e-2f) _ldX = _ldV = 0;
        }
        return _ldX;
    }
}
