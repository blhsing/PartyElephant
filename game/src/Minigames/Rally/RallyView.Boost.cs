using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The look of a boost (RallyBoostFx): which source fired it (a speed strip or boost zone, a ring, a launch pad, a drift mini-turbo by tier,
/// the cocoa items, Sugar Rush, the tow slingshot) is taken from the events and decides the colours; while the kart boosts it streams turbo
/// flames from its pipe, wind streaks along its sides and a snow rooster tail; the moment it fires there is a flash and shock burst and, off a
/// strip or pad, glowing chevron sparks. The camera following the kart punches its field of view (<see cref="BoostPunch"/>).
/// </summary>
public partial class RallyView
{
    private RallyBoostFx? _boostFx;

    private RallyBoostFx? BoostFx
    {
        get
        {
            if (_boostFx is null && RallyBoostFx.Available)
            {
                _boostFx = new RallyBoostFx(_hlSceneReady ? LiveLayer : 1u);
                _world.AddChild(_boostFx);
            }
            return _boostFx;
        }
    }

    /// <summary>Strength of a source's look (flame size, streak count).</summary>
    private static float BoostPower(RallyBoostFx.Src s) => s switch
    {
        RallyBoostFx.Src.Drift1 => 0.75f, RallyBoostFx.Src.Drift2 => 0.95f, RallyBoostFx.Src.Drift3 => 1.2f,
        RallyBoostFx.Src.Pad => 1.3f, RallyBoostFx.Src.Ring => 1.15f, RallyBoostFx.Src.Slingshot => 1.2f,
        RallyBoostFx.Src.Cocoa => 1.0f, RallyBoostFx.Src.Sugar => 1.0f, RallyBoostFx.Src.Strip => 1.0f, _ => 0.85f,
    };

    private void BoostOnEvent(FrameEvent e)
    {
        var k = Find(e.P);
        if (k is null) return;
        int v = (int)(e.V ?? 0);
        RallyBoostFx.Src? src = e.K switch
        {
            "boost" when v >= 1 => v == 1 ? RallyBoostFx.Src.Drift1 : v == 2 ? RallyBoostFx.Src.Drift2 : RallyBoostFx.Src.Drift3,
            "boost" => k.Surf == RallySurface.Boost ? RallyBoostFx.Src.Strip : RallyBoostFx.Src.Generic,
            "strip" when v == SpeedStrips.CodeBoost => RallyBoostFx.Src.Strip,
            "pad" => RallyBoostFx.Src.Pad,
            "ring" => RallyBoostFx.Src.Ring,
            "slingshot" => RallyBoostFx.Src.Slingshot,
            "talent" when v == 0 => RallyBoostFx.Src.Sugar,
            "itemUse" when v is RallyItems.CocoaTurbo or RallyItems.TripleCocoa => RallyBoostFx.Src.Cocoa,
            _ => null,
        };
        if (src is not { } s) return;
        k.BoostSrc = s; k.BoostSrcAt = Age;
        BoostSeqEvent(k, s);
        if (BoostFx is not { } fx || !Near(k.Pos, 90) || k.State is 3 or 4 or 6) return;
        // the moment it fires: a flash and shock burst round the kart, chevron sparks off the road for strips and pads
        var up = Vector3.Up;
        var vel = k.Fwd * k.Speed;
        float pw = BoostPower(s);
        fx.Burst(s, k.Pos + up * 0.8f - k.Fwd * 0.6f, vel, 2.6f * pw);
        if (s is RallyBoostFx.Src.Strip or RallyBoostFx.Src.Pad or RallyBoostFx.Src.Ring) fx.Chevrons(s, k.Pos + up * 0.2f, vel, k.Fwd, s == RallyBoostFx.Src.Pad ? 14 : 9);
        if (s == RallyBoostFx.Src.Cocoa) for (int i = 0; i < 2; i++) fx.Steam(s, k.Exhaust + up * 0.3f, vel, -k.Fwd);
        if (!k.WasBoost || Age - k.BoostOnAt > 0.6) k.BoostOnAt = Age;      // a chained boost keeps its plume (no new ignition)
    }

    /// <summary>The kart's boost while it lasts; false when the rendered sheet is missing (the plain flame sprite is drawn instead).</summary>
    private bool BoostDraw(K k, double now)
    {
        if (BoostFx is not { } fx) return false;
        bool on = k.Boost;
        if (on && !k.WasBoost) { if (now - k.BoostSrcAt > 0.4) k.BoostSrc = RallyBoostFx.Src.Generic; if (now - k.BoostOnAt > 0.4) k.BoostOnAt = now; }
        if (!on && k.WasBoost) k.BoostOffAt = now;
        k.WasBoost = on;
        var s = k.BoostSrc;
        float pw = BoostPower(s);
        var up = Vector3.Up; var back = -k.Fwd; var rs = Right(k.Fwd);
        var vel = k.Fwd * k.Speed;
        // the plume, locked to the pipe: ignition (frames 0-2, 75 ms), the sustained loop (3-10 at 28 fps, a phase per kart), the release (11-15)
        bool strong = s is RallyBoostFx.Src.Pad or RallyBoostFx.Src.Drift3 or RallyBoostFx.Src.Ring or RallyBoostFx.Src.Slingshot;
        float pwW = strong ? 1.25f : 1.05f, pwL = (strong ? 2.65f : 2.15f) * (1f + 0.25f * Mathf.Clamp((k.Speed - 15f) / 20f, 0f, 1f));
        if (on)
        {
            float t = (float)(now - k.BoostOnAt);
            float frame = t < 0.075f ? t / 0.075f * 2f : 3f + ((t - 0.075f) * 28f + k.Id * 2.3f) % 8f;
            fx.Plume(s, k.Exhaust, back, pwW, pwL, frame, 1f);
        }
        else
        {
            float r = (float)(now - k.BoostOffAt);
            if (r < 0.16f) fx.Plume(s, k.Exhaust, back, pwW, pwL, 11f + r / 0.16f * 4f, Mathf.Min(1f, (0.16f - r) / 0.06f));
            return true;
        }
        // the strongest moment is the first half second: longer streaks
        float fresh = 1f + 0.5f * Mathf.Clamp(1f - (float)(now - k.BoostOnAt) / 0.6f, 0f, 1f);
        if (s == RallyBoostFx.Src.Cocoa && now - k.FlameAt > 0.12) { k.FlameAt = now; fx.Steam(s, k.Exhaust + up * 0.2f, vel, back); }
        if (now - k.StreakAt > 0.05)
        {
            k.StreakAt = now;
            foreach (float sd in new[] { -1f, 1f })
                if (fx.R(0, 1) < 0.75f)
                    fx.Streak(s, k.Pos + rs * sd * fx.R(0.9f, 1.4f) + up * fx.R(0.25f, 1.3f) + k.Fwd * fx.R(-0.5f, 1.5f), vel, k.Fwd, pw * fresh);
        }
        bool grounded = k.Pos.Y - (_scene?.Terrain.Height(k.Pos.X, k.Pos.Z) ?? k.Pos.Y) < 0.6f || k.Surf != RallySurface.Road;
        if (now - k.SprayAt > 0.07 && k.State is 0 or 1 && k.Speed > 8f && grounded)
        {
            k.SprayAt = now;
            bool snowy = k.Surf is RallySurface.Snow or RallySurface.DeepSnow or RallySurface.Verge or RallySurface.Ice or RallySurface.Slush;
            float sp = (snowy ? 1f : 0.55f) * Mathf.Min(1.2f, pw);
            fx.Spray(k.Pos + back * 1.1f + rs * (fx.R(0, 1) < 0.5f ? -0.75f : 0.75f) + up * 0.1f, vel, back, sp);
        }
        return true;
    }

    /// <summary>Moves and uploads the boost sprites after every kart posted its plume (called at the end of the effects update).</summary>
    private void BoostStep(double dt)
    {
        _boostFx?.Step(dt);
        BoostSeqUpdate();
    }

    // ------------------------------------------------------------------ dev: --rally-boostseq=DIR

    private string? _bsDir;
    private bool _bsParsed;
    private int _bsCount;
    private double _bsLastAt = -10;
    private readonly HashSet<RallyBoostFx.Src> _bsSeen = new();
    private readonly List<(double At, string Name)> _bsShots = new();

    /// <summary><c>--rally-boostseq=DIR</c>: when a kart a view follows (a split-screen cell's kart, or the broadcast's target close by) fires
    /// a boost, saves the screen every 50 ms for 0.7 s (two sequences per source, up to 16).</summary>
    private void BoostSeqEvent(K k, RallyBoostFx.Src s)
    {
        if (!_bsParsed) { _bsParsed = true; _bsDir = Args.Value("rally-boostseq"); if (_bsDir is not null) Directory.CreateDirectory(_bsDir); }
        if (_bsDir is null || _bsCount >= 16 || Age - _bsLastAt < 2.5 || Ended) return;
        bool followed = _split ? _cells.Exists(c => c.Kart == k) : _dir.Target == k.Id && (k.Pos - _cam.GlobalPosition).Length() < 18f;
        if (!followed || (_bsSeen.Contains(s) && _bsCount < 8)) return;
        _bsSeen.Add(s);
        _bsLastAt = Age;
        string name = $"boost_{_bsCount:00}_{s.ToString().ToLowerInvariant()}";
        for (int i = -1; i < 14; i++) _bsShots.Add((Age + Math.Max(0, i) * 0.05 + (i < 0 ? -1 : 0), $"{name}_{i + 1:00}"));
        _bsCount++;
        Log.Info("rally", $"boostseq: {name} kart={k.Name}");
    }

    private void BoostSeqUpdate()
    {
        if (_bsDir is null) return;
        for (int i = _bsShots.Count - 1; i >= 0; i--)
        {
            if (Age < _bsShots[i].At) continue;
            Screenshot.Instance.SaveTo(Path.Combine(_bsDir, _bsShots[i].Name + ".png"));
            _bsShots.RemoveAt(i);
        }
    }

    /// <summary>Field-of-view punch for a camera that follows <paramref name="k"/>: a quick widening as a boost fires, settling to a small
    /// lasting widening while it boosts.</summary>
    private float BoostPunch(K k)
    {
        if (!k.Boost) return 0f;
        float since = (float)(Age - k.BoostOnAt);
        float attack = Mathf.Clamp(since / 0.08f, 0f, 1f);
        return attack * (3.5f + 6f * Mathf.Clamp(1f - since / 0.45f, 0f, 1f) * BoostPower(k.BoostSrc));
    }

    /// <summary>The broadcast lens punches out too, gently, when it chases a boosting kart from close by (not in replays or framed shots).</summary>
    private float BroadcastBoostPunch(bool hlNow, Vector3 eye)
    {
        if (hlNow || _split || Find(_dir.Target) is not { } bk || (bk.Pos - eye).Length() > 18f) return 0f;
        return BoostPunch(bk) * 0.5f;
    }

    private RallySpeedLines? _bcastLines;

    /// <summary>A speed-lines overlay placed just under <paramref name="hud"/> in <paramref name="parent"/> (null when the strip is missing).</summary>
    private static RallySpeedLines? LinesUnder(Control parent, Control hud)
    {
        if (!RallySpeedLines.Available) return null;
        var l = new RallySpeedLines();
        parent.AddChild(l);
        parent.MoveChild(l, hud.GetIndex());
        return l;
    }

    /// <summary>The speed lines of a view that follows <paramref name="k"/>, tinted a little towards the boost source's colour.</summary>
    private void DriveLines(RallySpeedLines l, K k, float gain)
    {
        var tint = Colors.White.Lerp(Color.FromHtml(RallyBoostFx.Palettes[(int)k.BoostSrc].Mid), 0.4f);
        l.Drive(k.Boost, (float)(Age - k.BoostOnAt), (float)(Age - k.BoostOffAt), BoostPower(k.BoostSrc), tint, gain, Age);
    }

    /// <summary>The broadcast lens shows lighter speed lines only while it chases a boosting kart from close by (never in replays or framed shots).</summary>
    private void BroadcastLines(bool hlNow, Vector3 eye)
    {
        if (_bcastLines is not { } l) return;
        if (hlNow || Find(_dir.Target) is not { } bk || (bk.Pos - eye).Length() > 18f) { l.Drive(false, 0f, 9f, 0f, Colors.White, 0f, Age); return; }
        DriveLines(l, bk, 0.6f);
    }
}
