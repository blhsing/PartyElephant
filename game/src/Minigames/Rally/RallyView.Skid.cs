using System;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Skid marks: dark rubber ribbons on road, boost and icing whenever a tyre slips (lateral slip, a drift, or hard braking with the tyres locking up), a faint
/// pale scuff on ice. Drifts lay curved paired arcs behind the rear wheels, braking four straight lines that fade in as the tyres lock. Opacity follows the slip
/// intensity. Strips follow the ground (bank and slope) and live in one ring-buffered MultiMesh (<see cref="RallySprayFx"/>), laid for every kart, so the
/// marks stay for about a minute (SkidLife) and a replay (which drives the same karts) leaves them too. Test hook <c>--rally-no-skid</c>.
/// </summary>
public partial class RallyView
{
    /// <summary>Seconds a mark lasts (it fades over the last 40 %): long enough to read a corner's story, short enough that a dozen karts on the same
    /// line do not rubber two black bands round the whole lap. A slide leaves rubber from <see cref="SkidSlip"/> rad of slip angle (normal cornering stays clean).</summary>
    private const float SkidStep = 0.55f, SkidLife = 70f, SkidSlip = 0.24f;
    private int _skidFrameBudget;
    private double _skidLogAt;

    private void UpdateSkids(double dt)
    {
        if (_spray is null || dt <= 1e-5 || _model is null || Args.Has("rally-no-skid")) return;
        float fdt = (float)Math.Min(dt, 0.1);
        _skidFrameBudget = 160;
        var up = Vector3.Up;
        foreach (var k in _list)
        {
            if (!k.Has) { k.SkSeen = false; continue; }
            float sp = k.Speed;
            float decel = k.SkSeen ? (k.SkSpeed - sp) / fdt : 0f;
            k.SkSpeed = sp; k.SkSeen = true;
            bool grounded = k.State is 0 or 1;
            var surf = k.Surf;
            bool rubber = surf is RallySurface.Road or RallySurface.Boost or RallySurface.Icing;
            bool scuff = surf == RallySurface.Ice;
            if (!grounded || !(rubber || scuff) || sp < 4f || k.Model is null)
            {
                for (int w = 0; w < 4; w++) k.SkHasW[w] = false;
                k.SkBrakeT = 0; k.SkDriftT = 0;
                continue;
            }
            // lateral slip, a drift (with its tier) and hard braking, each as 0..1
            float slip = Mathf.Clamp((Math.Abs(k.Slip) - SkidSlip) / 0.45f, 0f, 1f);
            bool drifting = k.State == 1;
            float drift = drifting ? Mathf.Clamp(0.45f + 0.2f * k.Tier, 0f, 1f) : 0f;
            k.SkDriftT = drifting || slip > 0.05f ? k.SkDriftT + fdt : 0f;
            float lat = Math.Max(slip, drift) * Mg.Smooth(k.SkDriftT / 0.18f);
            bool braking = decel > 8f && sp > 5f;
            k.SkBrakeT = braking ? k.SkBrakeT + fdt : 0f;
            float brake = braking ? Mathf.Clamp((decel - 8f) / 14f, 0f, 1f) * Mg.Smooth(k.SkBrakeT / 0.3f) : 0f;      // the tyres lock up over about 0.3 s
            float speedF = Mathf.Clamp(sp / 12f, 0.35f, 1f);
            float inten = Math.Max(lat, brake) * speedF;
            if (inten < 0.12f)
            {
                for (int w = 0; w < 4; w++) k.SkHasW[w] = false;
                continue;
            }
            // the surface under the wheels: bank and slope
            Vector3 roadRight = Right(k.Fwd);
            if (k.Seg >= 0 && k.Seg < _model.Count)
            {
                roadRight = new Vector3(-_model.Tz[k.Seg], 0, _model.Tx[k.Seg]);
                roadRight += up * _model.Bank[k.Seg];
            }
            bool allFour = brake >= lat;                // braking: four straight lines; a drift: the two rear tyres
            for (int w = 0; w < 4; w++)
            {
                bool front = WheelFront(k, w);
                if (front && !allFour) { k.SkHasW[w] = false; continue; }
                var wl = WheelLocal(k, w);
                var p = k.Root.ToGlobal(new Vector3(wl.X, 0f, wl.Z)) + up * 0.03f;
                if (!k.SkHasW[w]) { k.SkLast[w] = p; k.SkHasW[w] = true; continue; }
                var d = p - k.SkLast[w];
                float len = d.Length();
                if (len > 4f) { k.SkLast[w] = p; continue; }                       // a jump or a teleport: no ribbon across it
                if (len < SkidStep || _skidFrameBudget <= 0) continue;
                _skidFrameBudget--;
                float width = k.Model.Wheels.Length == 4 ? Math.Max(0.16f, k.Model.Wheels[w].Radius * 0.55f) : 0.2f;
                _spray.Skid(k.SkLast[w], p, roadRight, width, Age, SkidLife, inten * (front ? 0.8f : 1f), scuff);
                k.SkLast[w] = p;
            }
        }
        if ((Args.Has("rally-perf") || Args.Has("rally-skid-check")) && Age - _skidLogAt > 15)
        {
            _skidLogAt = Age;
            Log.Info("rally", $"skids: {_spray.SkidsLaid} strips laid, {_spray.SkidsLive} live (pool ring buffer); ruts: {_spray.RutsLaid} strips laid, longest {_spray.RutLongest:0.00} m");
        }
    }
}
