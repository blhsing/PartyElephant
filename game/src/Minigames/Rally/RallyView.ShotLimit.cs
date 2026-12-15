using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Rally;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Shot limits (<see cref="ShotLimit"/>, docs/BROADCAST_HIGHLIGHTS.md): no lens more than 40 degrees over its subject kart, none nearer than 5 m to it, the whole
/// kart in the frame and no subject kart over 38 % of the frame height, for the live picture, the replay camera and the inset. The pipeline keeps to them
/// (capped candidate angles, the rigs, a cap after the floors); <see cref="CapLens"/> is the safety net just before a lens is placed, and every correction it
/// makes is counted. <c>--sight-stats</c> logs per shot kind the frames, the steepest angle, the largest fill, the nearest lens, the frames over the limits and
/// the corrections, and the share of screen time per framing bucket (wide: the kart under 15 % of the frame height, medium 15 to 30 %, close over 30 %,
/// onboard); <c>--sight-shots=DIR</c> also saves a picture of a main-camera frame over a limit (<c>steep_</c>, <c>zoom_</c>, <c>near_</c>) and of the
/// picture every 4 s (<c>live_</c>).
/// </summary>
public partial class RallyView
{
    private sealed class SlStat
    {
        public int Frames, OverElev, OverFill, Near, Crop, Pose, Net, Fov, Push, Wide, Medium, Close, Pov;
        public float MaxElev = -90, MaxFill, MinDist = float.MaxValue;
        public bool Exempt;
    }
    private readonly Dictionary<string, SlStat> _slStats = new();
    private readonly SlStat _slLive = new(), _slReplay = new();
    private int _slShots; private double _slLiveShotAt;
    private readonly Dictionary<string, double> _slMomentAt = new();
    private readonly Dictionary<string, int> _slMomentN = new();

    private bool _hlTunnelChase;

    /// <summary>True when <paramref name="p"/> is inside a tunnel bore (under its roof, within the road's width).</summary>
    private bool InTunnelBore(Vector3 p)
    {
        if (_model is null) return false;
        var tp = _model.Project(p.X, p.Z);
        return _model.CeilingAt(tp) > 0f && MathF.Abs(tp.D) < tp.Half + 1f;
    }

    /// <summary>"jump" for a kart in the air, "tunnel" for one under a tunnel's roof, else null (the dev pictures of <c>--sight-shots</c>).</summary>
    private string? SlMoment(K k)
    {
        if (k.State == 2) return "jump";
        return InTunnelBore(k.Pos) ? "tunnel" : null;
    }

    private static SightKart SlBox(Vector3 pos, float yaw) => new(0, new SNum.Vector3(pos.X, pos.Y, pos.Z), yaw);
    private static Vector3 SlAim(Vector3 kartPos) => kartPos + Vector3.Up * 0.8f;

    /// <summary>The wide establishing shots (the start grid, the pack helicopter) are not shots of one kart.</summary>
    private bool SlExempt(bool hlNow) => !hlNow && !_guardForced && _dir.Kind is ShotKind.Grid or ShotKind.Overview;

    /// <summary>The nearest the live lens may be to its kart: the winner's celebration opens on the driver's face (4.4 m), every other shot 5 m.</summary>
    private float SlMinDist(bool hlNow) => (hlNow ? _hl.Current is { Rig: CamRig.Celebrate } : !_guardForced && _dir.Kind is ShotKind.Celebrate or ShotKind.Winner) ? 4.4f : ShotLimit.MinDistance;

    private SlStat SlGet(string kind) { if (!_slStats.TryGetValue(kind, out var s)) _slStats[kind] = s = new SlStat(); return s; }

    /// <summary>
    /// The lens limits for a lens filming the kart at <paramref name="kartPos"/>: at least <paramref name="minDist"/> from its middle (0: an onboard lens, no
    /// limit) and at most 40 degrees over it; the caller's floor keeps it over the surface. Counted under <paramref name="kind"/> (<paramref name="net"/>: the
    /// last line of defence; else a pipeline stage).
    /// </summary>
    private Vector3 CapLens(string kind, Vector3 lens, Vector3 kartPos, Func<Vector3, Vector3> floor, bool net, Vector3? away = null, float minDist = ShotLimit.MinDistance)
    {
        if (minDist <= 0f) return lens;
        var aim = SlAim(kartPos);
        var r = lens;
        if ((r - aim).Length() < ShotLimit.MinDistanceAt(N3(r), N3(aim), minDist) - 0.01f)
        {
            r = V(ShotLimit.KeepDistance(N3(r), N3(aim), minDist, p => N3(floor(V(p))), away is { } a0 ? N3(a0) : null));
            SlGet(kind).Push++;
        }
        if (ShotLimit.ElevationDeg(N3(r), N3(aim)) <= ShotLimit.MaxElevationDeg) return r;
        r = V(ShotLimit.CapElevation(N3(r), N3(aim), ShotLimit.MaxElevationDeg, p => N3(floor(V(p))), away is { } a ? N3(a) : null));
        var st = SlGet(kind);
        if (net) st.Net++; else st.Pose++;
        return r;
    }

    /// <summary>The field of view widened so the whole kart is in the frame and fills at most <see cref="ShotLimit.MaxFill"/> of its height (counted when it
    /// had to widen).</summary>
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

    private static void SlBucket(SlStat s, float fill, bool pov)
    {
        if (pov) s.Pov++;
        else if (fill < 0.15f) s.Wide++;
        else if (fill <= 0.30f) s.Medium++;
        else s.Close++;
    }

    /// <summary>After a camera is placed: the angle over its subject, its distance, whether the whole kart is in the frame and the share of the frame height
    /// the kart fills, per shot kind (<paramref name="pov"/>: an onboard lens, outside the limits).</summary>
    private void ShotLimitSample(string kind, Camera3D cam, Vector3 kartPos, float yaw, bool exempt, bool main, bool pov = false, string? moment = null)
    {
        if (!Args.Has("sight-stats") && SightShotDir is null) return;
        if (exempt) kind += "(wide shot)";       // (the inset shows the live picture: its helicopter frames are counted apart)
        var p = cam.GlobalPosition; var fwd = -cam.GlobalBasis.Z;
        var aim = SlAim(kartPos);
        float el = ShotLimit.ElevationDeg(N3(p), N3(aim)), dist = (p - aim).Length();
        bool behind = cam.IsPositionBehind(aim);
        float fill = behind ? 0f : ShotLimit.Fill(N3(p), N3(p + fwd * 10f), cam.Fov, SlBox(kartPos, yaw));
        bool whole = !behind && ShotLimit.WholeInFrame(N3(p), N3(p + fwd * 10f), cam.Fov, SlBox(kartPos, yaw));
        var st = SlGet(kind);
        st.Exempt = exempt;
        st.Frames++;
        SlBucket(st, fill, pov);
        if (main) SlBucket(ReplayShown ? _slReplay : _slLive, exempt ? 0f : fill, pov);
        if (pov) return;
        st.MaxElev = Math.Max(st.MaxElev, el); st.MaxFill = Math.Max(st.MaxFill, fill); st.MinDist = Math.Min(st.MinDist, dist);
        bool steep = el > ShotLimit.MaxElevationDeg + 0.5f, zoom = fill > 0.40f, near = dist < ShotLimit.MinDistance - 0.6f;
        if (steep) st.OverElev++;
        if (zoom) st.OverFill++;
        if (near) st.Near++;
        if (!whole && !exempt && dist < 25f) st.Crop++;
        if (!main || SightShotDir is null) return;
        // the moments worth a look (the kart in the air, in a tunnel): a picture every 2 s, 20 of each at most
        if (moment is not null && Age - _slMomentAt.GetValueOrDefault(moment, -10) > 2.0 && _slMomentN.GetValueOrDefault(moment) < 20)
        {
            _slMomentAt[moment] = Age; _slMomentN[moment] = _slMomentN.GetValueOrDefault(moment) + 1;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"{moment}_rally_{N}k_{Age:0000}_{kind}_e{el:0}_f{fill:0.00}_d{dist:0.0}.png"));
        }
        if ((steep || zoom || near) && !exempt && _slShots < 40 && Age - _slLiveShotAt > 0.5)
        {
            _slShots++; _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"{(steep ? "steep" : zoom ? "zoom" : "near")}_rally_{N}k_{_slShots:00}_{kind}_e{el:0}_f{fill:0.00}_d{dist:0.0}.png"));
            Log.Info("rally", $"shot limit over: {kind} elevation {el:0.0} deg fill {fill:0.00} distance {dist:0.0} m at t={Age:0.0}");
        }
        else if (Age - _slLiveShotAt > 4.0)
        {
            _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"live_rally_{N}k_{Age:0000}_{kind}_e{el:0}_f{fill:0.00}_d{dist:0.0}.png"));
        }
    }

    private static string SlShare(SlStat s)
    {
        int n = Math.Max(1, s.Wide + s.Medium + s.Close + s.Pov);
        return $"wide {100.0 * s.Wide / n:0}% medium {100.0 * s.Medium / n:0}% close {100.0 * s.Close / n:0}% onboard {100.0 * s.Pov / n:0}% of {n} fr";
    }

    private string ShotLimitReport()
    {
        var kart = _slStats.Where(kv => !kv.Value.Exempt).Select(kv => kv.Value).ToList();
        return "shot limits (frames: max elevation deg / max fill / min distance m / frames over 40.5 deg / over 0.40 fill / under 4.4 m / kart cut by the frame edge / " +
            "caps: distance, pose, net, fov / wide-medium-close-onboard frames): " +
            string.Join(", ", _slStats.OrderByDescending(kv => kv.Value.Frames).Select(kv =>
                $"{kv.Key} {kv.Value.Frames}: {kv.Value.MaxElev:0.0}/{kv.Value.MaxFill:0.00}/{(kv.Value.MinDist < 1e6f ? kv.Value.MinDist : 0):0.0}/" +
                $"{kv.Value.OverElev}/{kv.Value.OverFill}/{kv.Value.Near}/{kv.Value.Crop}/caps {kv.Value.Push},{kv.Value.Pose},{kv.Value.Net},{kv.Value.Fov}/{kv.Value.Wide}-{kv.Value.Medium}-{kv.Value.Close}-{kv.Value.Pov}")) +
            $"; kart-shot frames over: elevation {kart.Sum(s => s.OverElev)}, fill {kart.Sum(s => s.OverFill)}, near {kart.Sum(s => s.Near)}, cut by the frame edge {kart.Sum(s => s.Crop)}" +
            $"; screen time on the main picture: live {SlShare(_slLive)}; replay {SlShare(_slReplay)}";
    }
}
