using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Rally;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Shot limits (<see cref="ShotLimit"/>, docs/BROADCAST_HIGHLIGHTS.md): no lens more than 40 degrees over its subject kart and no subject kart over 38 % of the
/// frame height, for the live picture, the replay camera and the inset. The pipeline keeps to them (capped candidate angles, the rigs, a cap after the
/// floors); <see cref="CapLens"/> is the safety net just before a lens is placed, and every correction it makes is counted. <c>--sight-stats</c> logs per
/// shot kind the frames, the steepest angle, the largest fill, the frames over the limits and the corrections; <c>--sight-shots=DIR</c> also saves a picture
/// of a main-camera frame over a limit (<c>steep_</c>, <c>zoom_</c>) and of the live picture every 4 s (<c>live_</c>).
/// </summary>
public partial class RallyView
{
    private sealed class SlStat { public int Frames, OverElev, OverFill, Pose, Net, Fov; public float MaxElev = -90, MaxFill; public bool Exempt; }
    private readonly Dictionary<string, SlStat> _slStats = new();
    private int _slShots; private double _slLiveShotAt;

    private static SightKart SlBox(Vector3 pos, float yaw) => new(0, new SNum.Vector3(pos.X, pos.Y, pos.Z), yaw);
    private static Vector3 SlAim(Vector3 kartPos) => kartPos + Vector3.Up * 0.8f;

    /// <summary>The wide establishing shots (the start grid, the pack helicopter) are not shots of one kart.</summary>
    private bool SlExempt(bool hlNow) => !hlNow && !_guardForced && _dir.Kind is ShotKind.Grid or ShotKind.Overview;

    private SlStat SlGet(string kind) { if (!_slStats.TryGetValue(kind, out var s)) _slStats[kind] = s = new SlStat(); return s; }

    /// <summary>Applies the elevation limit to a lens filming the kart at <paramref name="kartPos"/> (the caller's floor keeps it over the surface), counted
    /// under <paramref name="kind"/> (<paramref name="net"/>: the last line of defence; else a pipeline stage).</summary>
    private Vector3 CapLens(string kind, Vector3 lens, Vector3 kartPos, Func<Vector3, Vector3> floor, bool net, Vector3? away = null)
    {
        var aim = SlAim(kartPos);
        if (ShotLimit.ElevationDeg(N3(lens), N3(aim)) <= ShotLimit.MaxElevationDeg) return lens;
        var r = ShotLimit.CapElevation(N3(lens), N3(aim), ShotLimit.MaxElevationDeg, p => N3(floor(V(p))), away is { } a ? N3(a) : null);
        var st = SlGet(kind);
        if (net) st.Net++; else st.Pose++;
        return V(r);
    }

    /// <summary>The field of view widened so the kart fills at most <see cref="ShotLimit.MaxFill"/> of the frame height (counted when it had to widen).</summary>
    private float CapFov(string kind, float fov, Vector3 lens, Vector3 look, Vector3 kartPos, float yaw)
    {
        float min = ShotLimit.MinFov(N3(lens), N3(look), SlBox(kartPos, yaw));
        if (fov >= min - 0.05f) return fov;
        SlGet(kind).Fov++;
        return min;
    }

    /// <summary>Lens floor of the final placement (as the end of <see cref="BroadcastCamera"/>): 0.7 m over the road, a tunnel hill and the terrain.</summary>
    private Vector3 FinalFloor(Vector3 p)
    {
        if (_scene is null) return p;
        p.Y = Math.Max(p.Y, Math.Max(Math.Max(RoadFloor(p, 0.7f), _scene.MassFloor(p, 0.7f)), _scene.Terrain.Height(p.X, p.Z) + 0.7f));
        return p;
    }

    /// <summary>After a camera is placed: the angle over its subject and the share of the frame height the subject fills, per shot kind.</summary>
    private void ShotLimitSample(string kind, Camera3D cam, Vector3 kartPos, float yaw, bool exempt, bool main)
    {
        if (!Args.Has("sight-stats") && SightShotDir is null) return;
        var p = cam.GlobalPosition; var fwd = -cam.GlobalBasis.Z;
        float el = ShotLimit.ElevationDeg(N3(p), N3(SlAim(kartPos)));
        float fill = cam.IsPositionBehind(SlAim(kartPos)) ? 0f : ShotLimit.Fill(N3(p), N3(p + fwd * 10f), cam.Fov, SlBox(kartPos, yaw));
        var st = SlGet(kind);
        st.Exempt = exempt;
        st.Frames++; st.MaxElev = Math.Max(st.MaxElev, el); st.MaxFill = Math.Max(st.MaxFill, fill);
        bool steep = el > ShotLimit.MaxElevationDeg + 0.5f, zoom = fill > 0.40f;
        if (steep) st.OverElev++;
        if (zoom) st.OverFill++;
        if (!main || SightShotDir is null) return;
        if ((steep || zoom) && !exempt && _slShots < 40 && Age - _slLiveShotAt > 0.5)
        {
            _slShots++; _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"{(steep ? "steep" : "zoom")}_rally_{N}k_{_slShots:00}_{kind}_e{el:0}_f{fill:0.00}.png"));
            Log.Info("rally", $"shot limit over: {kind} elevation {el:0.0} deg fill {fill:0.00} at t={Age:0.0}");
        }
        else if (Age - _slLiveShotAt > 4.0)
        {
            _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"live_rally_{N}k_{Age:0000}_{kind}_e{el:0}_f{fill:0.00}.png"));
        }
    }

    private string ShotLimitReport() => "shot limits (max elevation deg / max fill / frames over 40.5 deg / over 0.40 fill / pose caps / net caps / fov caps): " +
        string.Join(", ", _slStats.OrderByDescending(kv => kv.Value.Frames).Select(kv =>
            $"{kv.Key}{(kv.Value.Exempt ? "(wide)" : "")} {kv.Value.Frames} fr {kv.Value.MaxElev:0.0}/{kv.Value.MaxFill:0.00}/{kv.Value.OverElev}/{kv.Value.OverFill}/{kv.Value.Pose}/{kv.Value.Net}/{kv.Value.Fov}")) +
        $"; kart-shot frames over: elevation {_slStats.Where(kv => !kv.Value.Exempt).Sum(kv => kv.Value.OverElev)}, fill {_slStats.Where(kv => !kv.Value.Exempt).Sum(kv => kv.Value.OverFill)}";
}
