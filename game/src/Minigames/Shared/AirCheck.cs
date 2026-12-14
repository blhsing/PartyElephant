using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// Dev measurement of how a jump reads on screen (<c>--air-check</c>). For each flight of the kart a camera is filming (by default over 1 m above the
/// ground; flights cut away from or seen from mid-air are skipped) it logs, half a second after the landing
/// <list type="bullet">
/// <item><b>follow</b>: how much the camera moved up and down for each metre the kart moved up and down during the flight (1: the camera rides with the kart, the drop is hidden and the fall reads floaty; 0: the camera holds still and the kart rises and drops through it);</item>
/// <item><b>screen</b>: the kart's on-screen travel during the flight (fraction of the frame height, highest to lowest point), and where it was at take-off, apex and landing.</item>
/// </list>
/// With <c>--air-shots=DIR</c> it also saves a screenshot at take-off, apex and landing of the first few flights per mode. <c>--no-air-hold</c> brings back the old
/// camera (it rides up with the kart) for a before/after comparison in the same build.
/// </summary>
public sealed class AirCheck
{
    public static readonly bool On = Args.Has("air-check") || Args.Value("air-shots") is not null;
    private static readonly string? ShotDir = Args.Value("air-shots");

    private sealed class Flight
    {
        public int Id = -1; public bool Air, Post; public double T0, TLand, TLast; public string Kind = "";
        public Vector3 PrevCamPos; public float PrevSy = float.NaN, Y0, Sy0, SyApex, SyLand, SyMin, SyMax, H, PrevY, PrevCam, KartMove, CamMove, Dur; public bool Rising, Skip; public int Shots;
    }

    private readonly Dictionary<string, Flight> _f = new();
    private readonly Dictionary<string, int> _count = new();
    private readonly Dictionary<string, (int N, double KUp, double CUp, double KDown, double CDown, double SDown)> _agg = new();
    private double _aggLog;
    private readonly Dictionary<string, (int N, double Follow, double Screen)> _sum = new();
    private readonly string _game;

    private readonly float _minH;

    /// <param name="minH">The smallest flight measured (m above the ground).</param>
    public AirCheck(string game, float minH = 1f) { _game = game; _minH = minH; }

    static AirCheck() { if (Args.Has("no-air-hold")) PartyElephant.Game.Highlights.AirHold.DefaultFollow = 1f; }

    /// <param name="mode">"live", "replay", ...: one flight record per mode.</param>
    /// <param name="ground">Height of the ground under the kart (NaN: unknown, the take-off height is used).</param>
    public void Sample(string mode, string kind, int id, Vector3 kart, bool airborne, float ground, Camera3D cam, Vector2 view, double now)
    {
        if (!On || !cam.IsInsideTree()) return;
        if (!_f.TryGetValue(mode, out var f)) _f[mode] = f = new Flight();
        float sy = cam.IsPositionBehind(kart) ? float.NaN : cam.UnprojectPosition(kart + Vector3.Up * 0.6f).Y / Math.Max(1f, view.Y);
        float camY = cam.GlobalPosition.Y;
        bool jumped0 = (cam.GlobalPosition - f.PrevCamPos).Length() > 2.5f;
        if (airborne && !jumped0 && id == f.Id && now - f.TLast <= 0.25 && f.TLast > 0)
        {
            // every airborne frame of the filmed kart (cuts excluded), also of flights only partly seen: rising and falling separately
            var a = _agg.GetValueOrDefault(mode);
            float dk = kart.Y - f.PrevY, dc = camY - f.PrevCam;
            if (dk > 0) { a.KUp += dk; a.CUp += dc; } else { a.KDown -= dk; a.CDown -= dc; if (!float.IsNaN(sy) && !float.IsNaN(f.PrevSy)) a.SDown += sy - f.PrevSy; }
            a.N++;
            _agg[mode] = a;
            if (now - _aggLog > 20) { _aggLog = now; foreach (var (m, t) in _agg) Log.Info(_game, $"air totals {m}: {t.N} airborne frames; the camera rose {t.CUp / Math.Max(0.1, t.KUp):0.00} m per metre the kart rose and fell {t.CDown / Math.Max(0.1, t.KDown):0.00} m per metre it fell; falling karts moved down the frame {t.SDown / Math.Max(0.1, t.KDown) * 100:0.0}% of its height per metre"); }
        }
        // a cut (the lens jumped over 2.5 m in a frame) ends the measurement too: a flight cut away from in the air is not counted
        bool jumped = (f.Air || f.Post) && (cam.GlobalPosition - f.PrevCamPos).Length() > 2.5f;
        if (jumped) { if (f.Post) Report(mode, f); f.Air = false; f.Post = false; f.Skip = airborne; }       // a cut after the landing still counts the flight
        // another kart, or a gap in the samples (the picture went elsewhere): the flight is not measured
        if (id != f.Id || now - f.TLast > 0.25) { if (f.Post) Report(mode, f); f.Id = id; f.Air = false; f.Post = false; f.Skip = airborne; }       // a flight seen from mid-air is not measured
        f.TLast = now;
        if (f.Air)
        {
            f.KartMove += MathF.Abs(kart.Y - f.PrevY); f.CamMove += MathF.Abs(camY - f.PrevCam);
        }
        if (!airborne) f.Skip = false;
        if (airborne && !f.Air && !f.Skip)
        {
            if (f.Post) Report(mode, f);
            f.Air = true; f.Post = false; f.T0 = now; f.Y0 = kart.Y; f.Sy0 = sy; f.SyMin = f.SyMax = sy; f.H = 0; f.Rising = true; f.KartMove = f.CamMove = 0; f.Kind = kind;
            f.Shots = _count.GetValueOrDefault(mode);
            Shot(mode, f, "a_takeoff");
        }
        else if (airborne && f.Air)
        {
            float g = float.IsNaN(ground) ? f.Y0 : ground;
            f.H = Math.Max(f.H, kart.Y - Math.Min(g, kart.Y));
            if (!float.IsNaN(sy)) { f.SyMin = float.IsNaN(f.SyMin) ? sy : Math.Min(f.SyMin, sy); f.SyMax = float.IsNaN(f.SyMax) ? sy : Math.Max(f.SyMax, sy); }
            if (f.Rising && kart.Y < f.PrevY - 0.01f) { f.Rising = false; f.SyApex = sy; Shot(mode, f, "b_apex"); }
        }
        else if (!airborne && f.Air)
        {
            f.Air = false; f.Dur = (float)(now - f.T0);
            if (f.H < _minH || f.Dur < 0.3f) { f.Post = false; }
            else { f.Post = true; f.TLand = now; f.SyLand = sy; Shot(mode, f, "c_landing"); }
        }
        else if (f.Post && now - f.TLand > 0.5) { f.Post = false; Report(mode, f); }
        f.PrevY = kart.Y; f.PrevCam = camY; f.PrevCamPos = cam.GlobalPosition; f.PrevSy = sy;
    }

    private void Report(string mode, Flight f)
    {
        _count[mode] = _count.GetValueOrDefault(mode) + 1;
        float follow = f.CamMove / Math.Max(0.1f, f.KartMove), screen = f.SyMax - f.SyMin;
        var s = _sum.GetValueOrDefault(mode);
        s.N++; s.Follow += follow; s.Screen += float.IsNaN(screen) ? 0 : screen;
        _sum[mode] = s;
        Log.Info(_game, $"air {mode} {f.Kind}: kart {f.Id} {f.H:0.0} m up over {f.Dur:0.00} s; camera follow {follow:0.00} (camera moved {f.CamMove:0.0} m up/down for the kart's {f.KartMove:0.0} m), "
            + $"on-screen travel {screen * 100:0}% (take-off {f.Sy0:0.00}, apex {f.SyApex:0.00}, landing {f.SyLand:0.00} from the top) | mean over {s.N}: follow {s.Follow / s.N:0.00}, travel {s.Screen / s.N * 100:0}%");
    }

    private void Shot(string mode, Flight f, string tag)
    {
        if (ShotDir is null || f.Shots >= 4) return;
        Screenshot.Instance?.SaveTo(System.IO.Path.Combine(ShotDir, $"{_game}_{mode}_{f.Shots}_{tag}.png"));
    }
}
