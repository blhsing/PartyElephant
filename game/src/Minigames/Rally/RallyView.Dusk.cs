using System;
using System.Globalization;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Time of day on the TV (docs/RALLY.md "Time of day"): the variant from the first frame (<c>night</c>, or <c>dk</c> present = a sunset run), the
/// sunset run's light from <c>RallyFrame.Dk</c> (eased, never backwards) into <see cref="RallyAtmosphere.SetDusk"/>, and the kart headlights
/// (<see cref="RallyHeadlights"/>) at night and as the sunset run's lights come on. Switches: <c>--rally-night=0|1</c> forces the plain day or night
/// look; <c>--rally-dusk=X</c> (0..1) shows a sunset run frozen at blend X (screenshots, frame-time checks).
/// </summary>
public partial class RallyView
{
    private RallyHeadlights? _headlights;
    private float _duskShown = -1f;
    private float? _duskFixed;

    /// <summary>The look of this race: the debug switches first, then the frame.</summary>
    private RallyTimeOfDay TimeOfDayOf(RallyFrame f)
    {
        if (Args.Value("rally-dusk") is { } dv && float.TryParse(dv, NumberStyles.Float, CultureInfo.InvariantCulture, out float x))
        {
            _duskFixed = Math.Clamp(x, 0f, 1f);
            return RallyTimeOfDay.Sunset;
        }
        if (Args.Value("rally-night") is { } nv) return nv == "1" ? RallyTimeOfDay.Night : RallyTimeOfDay.Day;
        return f.Dk is not null ? RallyTimeOfDay.Sunset : f.Night ? RallyTimeOfDay.Night : RallyTimeOfDay.Day;
    }

    private void DuskStart(RallyTimeOfDay tod)
    {
        if (tod == RallyTimeOfDay.Day) return;            // no headlights in daylight: nothing to draw
        if (Args.Has("rally-no-headlights")) return;      // test switch (A/B of the night look)
        _headlights = new RallyHeadlights(_world, N, WorldLayer);
    }

    /// <summary>Per frame, after the karts moved.</summary>
    private void DuskUpdate(double dt)
    {
        if (_atmos is null) return;
        if (_atmos.Sunset)
        {
            float target = _duskFixed ?? (_cur?.Dk ?? 0) / 255f;
            bool first = _duskShown < 0;
            if (first || _duskFixed is not null || target - _duskShown > 0.25f) _duskShown = target;      // the first frame, or a TV that joined late
            else if (target > _duskShown) _duskShown = Math.Min(target, _duskShown + 0.12f * (float)dt);   // eased; never backwards
            if (first || Math.Abs(_duskShown - _atmos.Dusk) > 0.0005f) _atmos.SetDusk(_duskShown);
        }
        DuskShots();
        if (_headlights is null) return;
        // headlights come on a little before the lamps (they are what the drivers switch on first)
        float hl = _atmos.Night ? 1f : _atmos.Sunset ? Mathf.SmoothStep(0.6f, 0.82f, _atmos.Dusk) : 0f;
        _headlights.SetLevel(hl);
        if (hl <= 0.005f) return;
        foreach (var k in _list)
            _headlights.Place(k.Index, k.Root.Transform, k.Model.HalfWidth, k.Model.HalfLength, k.Has && k.State != 6 && CamDist(k.Pos) < 180f);
    }

    // --rally-dusk-shots=DIR: one screenshot per phase of a sunset run (lap 1 at 20 s, golden hour at 0.5, night 4 s after full dark)
    private int _duskShotNo;
    private double _duskNightAt = -1;

    private void DuskShots()
    {
        if (_duskShotNo >= 3 || _atmos is not { Sunset: true } || _cur is null || Args.Value("rally-dusk-shots") is not { } dir) return;
        if (_duskShown >= 1f && _duskNightAt < 0) _duskNightAt = Age;
        bool due = _duskShotNo switch
        {
            0 => _cur.Tm >= 20f,
            1 => _duskShown >= 0.5f,
            _ => _duskNightAt >= 0 && Age - _duskNightAt >= 4,
        };
        if (!due) return;
        string name = _duskShotNo switch { 0 => "lap1", 1 => "golden", _ => "night" };
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, $"rally_dusk_{_duskShotNo}_{name}.png");
        Log.Info("test", $"--rally-dusk-shots: {path} (dusk {_duskShown:0.00}, t {_cur.Tm:0.0} s)");
        _duskShotNo++;
        Screenshot.Instance.SaveTo(path);
    }
}
