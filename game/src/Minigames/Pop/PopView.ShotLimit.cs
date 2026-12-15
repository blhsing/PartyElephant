using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Shot limits in Jingle Pop (<see cref="ShotLimit"/>, as Rally's RallyView.ShotLimit.cs): no lens more than 40 degrees over its subject kart, no subject kart
/// over 38 % of the frame height, live, replay and inset. <c>--sight-stats</c> logs the per-kind maxima, the frames over the limits and the corrections;
/// <c>--sight-shots=DIR</c> saves a picture of a frame over a limit and of the live picture every 4 s.
/// </summary>
public partial class PopView
{
    private sealed class SlStat { public int Frames, OverElev, OverFill, Pose, Net, Fov; public float MaxElev = -90, MaxFill; }
    private readonly Dictionary<string, SlStat> _slStats = new();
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
        return n is not null && new Vector2(n.Pos.X - subject.X, n.Pos.Z - subject.Z).Length() < 4f ? n : null;
    }

    /// <summary>The lens floor of the final placement (the globe, the centre tree, 0.9 m over the terrain or a solid prop).</summary>
    private Vector3 SlFloor(Vector3 p) => LensUp(_scene.KeepOutOfTree(KeepInGlobe(p)));

    private Vector3 CapLens(string kind, Vector3 lens, Vector3 kartPos, bool net)
    {
        var aim = SlAim(kartPos);
        if (ShotLimit.ElevationDeg(N3(lens), N3(aim)) <= ShotLimit.MaxElevationDeg) return lens;
        var r = V(ShotLimit.CapElevation(N3(lens), N3(aim), ShotLimit.MaxElevationDeg, p => N3(SlFloor(V(p)))));
        var st = SlGet(kind);
        if (net) st.Net++; else st.Pose++;
        return r;
    }

    private float CapFov(string kind, float fov, Vector3 lens, Vector3 look, Vector3 kartPos, float yaw)
    {
        float min = ShotLimit.MinFov(N3(lens), N3(look), SlBox(kartPos, yaw));
        if (fov >= min - 0.05f) return fov;
        SlGet(kind).Fov++;
        return min;
    }

    private void ShotLimitSample(string kind, Camera3D cam, Vector3 kartPos, float yaw, bool main)
    {
        if (!Args.Has("sight-stats") && SightShotDir is null) return;
        var p = cam.GlobalPosition; var fwd = -cam.GlobalBasis.Z;
        float el = ShotLimit.ElevationDeg(N3(p), N3(SlAim(kartPos)));
        float fill = cam.IsPositionBehind(SlAim(kartPos)) ? 0f : ShotLimit.Fill(N3(p), N3(p + fwd * 10f), cam.Fov, SlBox(kartPos, yaw));
        var st = SlGet(kind);
        st.Frames++; st.MaxElev = Math.Max(st.MaxElev, el); st.MaxFill = Math.Max(st.MaxFill, fill);
        bool steep = el > ShotLimit.MaxElevationDeg + 0.5f, zoom = fill > 0.40f;
        if (steep) st.OverElev++;
        if (zoom) st.OverFill++;
        if (!main || SightShotDir is null) return;
        if ((steep || zoom) && _slShots < 40 && Age - _slLiveShotAt > 0.5)
        {
            _slShots++; _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"{(steep ? "steep" : "zoom")}_pop_{_list.Count}k_{_slShots:00}_{kind}_e{el:0}_f{fill:0.00}.png"));
            Log.Info("pop", $"shot limit over: {kind} elevation {el:0.0} deg fill {fill:0.00} at t={Age:0.0}");
        }
        else if (Age - _slLiveShotAt > 4.0)
        {
            _slLiveShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"live_pop_{_list.Count}k_{Age:0000}_{kind}_e{el:0}_f{fill:0.00}.png"));
        }
    }

    private string ShotLimitReport() => "shot limits (max elevation deg / max fill / frames over 40.5 deg / over 0.40 fill / pose caps / net caps / fov caps): " +
        string.Join(", ", _slStats.OrderByDescending(kv => kv.Value.Frames).Select(kv =>
            $"{kv.Key} {kv.Value.Frames} fr {kv.Value.MaxElev:0.0}/{kv.Value.MaxFill:0.00}/{kv.Value.OverElev}/{kv.Value.OverFill}/{kv.Value.Pose}/{kv.Value.Net}/{kv.Value.Fov}")) +
        $"; kart-shot frames over: elevation {_slStats.Sum(kv => kv.Value.OverElev)}, fill {_slStats.Sum(kv => kv.Value.OverFill)}";
}
