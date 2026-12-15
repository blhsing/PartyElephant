using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Shot limits in Jingle Pop (<see cref="ShotLimit"/>, as Rally's RallyView.ShotLimit.cs): no lens more than 40 degrees over its subject kart, none nearer than
/// 5 m, the whole kart in the frame and no subject kart over 38 % of the frame height, live, replay and inset. <c>--sight-stats</c> logs the per-kind maxima, the
/// frames over the limits, the corrections and the share of screen time per framing bucket (wide shots without a subject count as wide);
/// <c>--sight-shots=DIR</c> saves a picture of a frame over a limit and of the picture every 4 s.
/// </summary>
public partial class PopView
{
    private sealed class SlStat
    {
        public int Frames, OverElev, OverFill, Near, Crop, Pose, Net, Fov, Push, Wide, Medium, Close;
        public float MaxElev = -90, MaxFill, MinDist = float.MaxValue;
    }
    private readonly Dictionary<string, SlStat> _slStats = new();
    private readonly SlStat _slLive = new(), _slReplay = new();
    private int _slShots; private double _slLiveShotAt;
    private int _slLiveKart = -1;

    private static SightKart SlBox(Vector3 pos, float yaw) => new(0, new SNum.Vector3(pos.X, pos.Y, pos.Z), yaw, Height: SightHeight);
    private static Vector3 SlAim(Vector3 kartPos) => kartPos + Vector3.Up * (SightHeight * 0.5f);
    private SlStat SlGet(string kind) { if (!_slStats.TryGetValue(kind, out var s)) _slStats[kind] = s = new SlStat(); return s; }

    /// <summary>The kart a live shot is about (null for the wide shots and a shot without a kart).</summary>
    private K? SlSubject(bool hasSubject, bool wide, string statKind, bool hlNow, Vector3 subject)
    {
        if (!hasSubject || wide || statKind == "Intro") return null;
        if (statKind == "Fallback") return Find(_fbId);
        if (hlNow && _hlLastShot is { } h && Find(h.Subject) is { Has: true } hk) return hk;
        var n = NearestKart(subject);
        if (n is not null && new Vector2(n.Pos.X - subject.X, n.Pos.Z - subject.Z).Length() < 4f) return n;
        return Find(_dir.Target) is { Has: true } t ? t : null;       // a pair shot (the duel, the hunt) films the middle: its first kart
    }

    /// <summary>The lens floor of the final placement (the globe, the centre tree, 0.9 m over the terrain or a solid prop).</summary>
    private Vector3 SlFloor(Vector3 p) => LensUp(_scene.KeepOutOfTree(KeepInGlobe(p)));

    /// <summary>At least <paramref name="minDist"/> from the kart's middle and at most 40 degrees over it (counted under <paramref name="kind"/>).</summary>
    private Vector3 CapLens(string kind, Vector3 lens, Vector3 kartPos, bool net, float minDist = ShotLimit.MinDistance)
    {
        var aim = SlAim(kartPos);
        var r = lens;
        if (minDist > 0f && (r - aim).Length() < ShotLimit.MinDistanceAt(N3(r), N3(aim), minDist) - 0.01f) { r = V(ShotLimit.KeepDistance(N3(r), N3(aim), minDist, p => N3(SlFloor(V(p))))); SlGet(kind).Push++; }
        if (ShotLimit.ElevationDeg(N3(r), N3(aim)) <= ShotLimit.MaxElevationDeg) return r;
        r = V(ShotLimit.CapElevation(N3(r), N3(aim), ShotLimit.MaxElevationDeg, p => N3(SlFloor(V(p)))));
        var st = SlGet(kind);
        if (net) st.Net++; else st.Pose++;
        return r;
    }

    /// <summary>The field of view widened so the whole kart is in the frame and fills at most <see cref="ShotLimit.MaxFill"/> of its height.</summary>
    private float CapFov(string kind, float fov, Vector3 lens, Vector3 look, Vector3 kartPos, float yaw)
    {
        // the winner's moment in Pop stays a medium shot too (29 %): the round is short, its celebration was a sixth of the broadcast
        float min = ShotLimit.MinFov(N3(lens), N3(look), SlBox(kartPos, yaw), kind is "Celebrate" or "Winner" ? 0.29f : ShotLimit.MaxFill);
        if (fov >= min - 0.05f) return fov;
        SlGet(kind).Fov++;
        return min;
    }

    private static void SlBucket(SlStat s, float fill)
    {
        if (fill < 0.15f) s.Wide++;
        else if (fill <= 0.30f) s.Medium++;
        else s.Close++;
    }

    /// <summary>A main-picture frame of a wide shot without a subject kart (the overview, the intro sweep): screen time in the wide bucket.</summary>
    private void ShotLimitWide(string kind)
    {
        if (!Args.Has("sight-stats") && SightShotDir is null) return;
        var st = SlGet(kind + "(wide shot)");
        st.Frames++; st.Wide++;
        SlBucket(ReplayShown ? _slReplay : _slLive, 0f);
        if (SightShotDir is not null && Age - _slLiveShotAt > 4.0)
        {
            _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"live_pop_{_list.Count}k_{Age:0000}_{kind}_wide.png"));
        }
    }

    private void ShotLimitSample(string kind, Camera3D cam, Vector3 kartPos, float yaw, bool main)
    {
        if (!Args.Has("sight-stats") && SightShotDir is null) return;
        var p = cam.GlobalPosition; var fwd = -cam.GlobalBasis.Z;
        var aim = SlAim(kartPos);
        float el = ShotLimit.ElevationDeg(N3(p), N3(aim)), dist = (p - aim).Length();
        bool behind = cam.IsPositionBehind(aim);
        float fill = behind ? 0f : ShotLimit.Fill(N3(p), N3(p + fwd * 10f), cam.Fov, SlBox(kartPos, yaw));
        bool whole = !behind && ShotLimit.WholeInFrame(N3(p), N3(p + fwd * 10f), cam.Fov, SlBox(kartPos, yaw));
        var st = SlGet(kind);
        st.Frames++; st.MaxElev = Math.Max(st.MaxElev, el); st.MaxFill = Math.Max(st.MaxFill, fill); st.MinDist = Math.Min(st.MinDist, dist);
        SlBucket(st, fill);
        if (main) SlBucket(ReplayShown ? _slReplay : _slLive, fill);
        bool steep = el > ShotLimit.MaxElevationDeg + 0.5f, zoom = fill > 0.40f, near = dist < ShotLimit.MinDistance - 0.6f;
        if (steep) st.OverElev++;
        if (zoom) st.OverFill++;
        if (near) st.Near++;
        if (!whole && dist < 25f) st.Crop++;
        if (!main || SightShotDir is null) return;
        if ((steep || zoom || near) && _slShots < 40 && Age - _slLiveShotAt > 0.5)
        {
            _slShots++; _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"{(steep ? "steep" : zoom ? "zoom" : "near")}_pop_{_list.Count}k_{_slShots:00}_{kind}_e{el:0}_f{fill:0.00}_d{dist:0.0}.png"));
            Log.Info("pop", $"shot limit over: {kind} elevation {el:0.0} deg fill {fill:0.00} distance {dist:0.0} m fov {cam.Fov:0.0} cam {p} kart {kartPos} hl={_hl.Current?.Rig} at t={Age:0.0}");
        }
        else if (Age - _slLiveShotAt > 4.0)
        {
            _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"live_pop_{_list.Count}k_{Age:0000}_{kind}_e{el:0}_f{fill:0.00}_d{dist:0.0}.png"));
        }
    }

    private static string SlShare(SlStat s)
    {
        int n = Math.Max(1, s.Wide + s.Medium + s.Close);
        return $"wide {100.0 * s.Wide / n:0}% medium {100.0 * s.Medium / n:0}% close {100.0 * s.Close / n:0}% of {n} fr";
    }

    private string ShotLimitReport()
    {
        var kart = _slStats.Values.ToList();
        return "shot limits (frames: max elevation deg / max fill / min distance m / frames over 40.5 deg / over 0.40 fill / under 4.4 m / kart cut by the frame edge / " +
            "caps: distance, pose, net, fov / wide-medium-close frames): " +
            string.Join(", ", _slStats.OrderByDescending(kv => kv.Value.Frames).Select(kv =>
                $"{kv.Key} {kv.Value.Frames}: {kv.Value.MaxElev:0.0}/{kv.Value.MaxFill:0.00}/{(kv.Value.MinDist < 1e6f ? kv.Value.MinDist : 0):0.0}/" +
                $"{kv.Value.OverElev}/{kv.Value.OverFill}/{kv.Value.Near}/{kv.Value.Crop}/caps {kv.Value.Push},{kv.Value.Pose},{kv.Value.Net},{kv.Value.Fov}/{kv.Value.Wide}-{kv.Value.Medium}-{kv.Value.Close}")) +
            $"; kart-shot frames over: elevation {kart.Sum(s => s.OverElev)}, fill {kart.Sum(s => s.OverFill)}, near {kart.Sum(s => s.Near)}, cut by the frame edge {kart.Sum(s => s.Crop)}" +
            $"; screen time on the main picture: live {SlShare(_slLive)}; replay {SlShare(_slReplay)}";
    }
}
