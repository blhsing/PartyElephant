using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The TV side of the Jingle Pop item play-test (<c>--pop-itemtest</c>, passed on to the server: JinglePop.ItemTest.cs). The sim announces every step
/// ("itemTest": the kart and the item or 100 + talent) a second before the use. By default the broadcast camera features that kart for the step
/// (<see cref="Pop.PopShotDirector.Feature"/>; live highlight shots and replays wait), and for 2 s the kart its item hits, so every effect can be judged; <c>--it-nofollow</c> leaves the
/// director and the highlight layer alone and only logs whether the moment was on screen. With <c>--it-shots=&lt;dir&gt;</c> it saves screenshots
/// 0.25, 0.9 and 1.8 s after the use and 0.15 s after each result (hit, pop, block, bang, steal; at most three per step):
/// <c>it&lt;step&gt;_&lt;name&gt;_&lt;phase&gt;.png</c>. Every step logs one "itemtest" line: who, what, the results and whether the kart was in frame.
/// </summary>
public partial class PopView
{
    private bool _itOn, _itFollow = true, _itParsed;
    private string? _itDir;
    private int _itStep = -1, _itKart = -1, _itCode = -1, _itResults, _itThrows, _itFocus = -1;   // focus: the kart the camera should show (the tester, or whom its item hit)
    private double _itAnnAt = -1, _itUseAt = -1;
    private readonly List<(double At, string Phase)> _itShots = new();
    private readonly List<string> _itLog = new();
    private int _itInFrame, _itChecks;

    private static string ItName(int code) => JinglePop.ItemTestName(code);

    /// <summary>True while a test step wants the camera on its kart (announcement to 3.4 s after the use).</summary>
    private bool ItFeaturing => _itOn && _itFollow && _itKart >= 0 && (_itUseAt < 0 ? Age - _itAnnAt < 3.0 : Age - _itUseAt < 3.4);

    private void ItParse()
    {
        if (_itParsed) return;
        _itParsed = true;
        _itOn = Args.Has("pop-itemtest") && !Practice;
        _itFollow = !Args.Has("it-nofollow");
        _itDir = Args.Value("it-shots");
        if (_itOn) Log.Info("itemtest", $"item play-test on: follow={_itFollow} shots={_itDir ?? "-"}");
    }

    /// <summary>Sim events of the test (called for every event).</summary>
    private void ItOnEvent(FrameEvent e)
    {
        ItParse();
        if (!_itOn) return;
        int v = (int)(e.V ?? 0);
        switch (e.K)
        {
            case "itemTest":
                ItFlush();
                _itStep++; _itKart = e.P; _itFocus = e.P; _itCode = v; _itAnnAt = Age; _itUseAt = -1; _itResults = 0; _itThrows = 0; _itShots.Clear(); _itLog.Clear(); _itInFrame = 0; _itChecks = 0;
                if (_itFollow) { _dir.Feature(e.P, 1.2 + 3.4); if (_rd.Busy && _rd.Info is { Reel: false }) _rd.Skip(); }   // a running replay gives way to the step
                _itLog.Add($"by {Find(e.P)?.Name ?? e.P.ToString()}");
                break;
            case "itemTestSkip":
                Log.Info("itemtest", $"step skipped: {ItName(v)} (no kart could use it)");
                break;
            case "itemUse" or "talent" when e.P == _itKart && _itUseAt < 0:
                _itUseAt = Age;
                foreach (var (dt, ph) in new[] { (0.25, "a"), (0.9, "b"), (1.8, "c") }) _itShots.Add((Age + dt, ph));
                _itLog.Add($"use@{Age - _itAnnAt:0.00}s");
                break;
            case "throw" or "snowHit" when e.P == _itKart || e.Q == _itKart:
                // logged only: a snowHit comes in the same tick as its pop and itemHit, which already take the result shots
                if (_itKart < 0) break;
                _itLog.Add($"{e.K}(p={Find(e.P)?.Name ?? "-"} q={Find(e.Q ?? -1)?.Name ?? "-"} v={v})@{(_itUseAt < 0 ? 0 : Age - _itUseAt):0.00}s");
                // the ball in flight: two shots of each of the tester's (first two) throws, at the hand with its launch puff and a few metres out with its trail
                if (e.K == "throw" && e.P == _itKart && _itThrows++ < 2) { _itShots.Add((Age + 0.07, $"t{_itThrows}a")); _itShots.Add((Age + 0.2, $"t{_itThrows}b")); }
                break;
            case "itemHit" or "pop" or "steal" or "block" or "shield" or "reflect" or "bang" or "wound" or "inflate" or "switch" or "tow" or "elim" or "burst" or "snowBounce" or "snowSplat":
                if (_itKart < 0 || (_itUseAt < 0 ? Age - _itAnnAt > 4 : Age - _itUseAt > 6)) break;   // a wound comes in the same tick just before the itemUse
                bool mine = e.P == _itKart || e.Q == _itKart || e.K == "inflate" && e.P == _itKart;
                if (!mine) break;
                _itLog.Add($"{e.K}(p={Find(e.P)?.Name ?? "-"} q={Find(e.Q ?? -1)?.Name ?? "-"} v={v})@{(_itUseAt < 0 ? 0 : Age - _itUseAt):0.00}s");
                if (_itResults++ < 3) _itShots.Add((Age + 0.15, "r" + _itResults + e.K));
                // the camera goes to whoever the item hit (a snowball or robin lands far ahead of the thrower), then back to the tester
                if (_itFollow && e.K is "pop" or "itemHit" or "steal" or "wound" && e.P != _itKart && Find(e.P) is { Has: true }) { _dir.Feature(e.P, 2.0); _itFocus = e.P; }
                break;
        }
    }

    /// <summary>Per display frame: screenshots and the on-screen check.</summary>
    private void ItUpdate()
    {
        if (!_itOn || _itKart < 0) return;
        if (_itUseAt >= 0 && Age - _itUseAt < 3 && Find(_itFocus) is { Has: true } k && !_split)
        {
            _itChecks++;
            if (OnScreen(k.Pos + Vector3.Up)) _itInFrame++;
        }
        for (int i = _itShots.Count - 1; i >= 0; i--)
        {
            if (Age < _itShots[i].At) continue;
            string ph = _itShots[i].Phase;
            _itShots.RemoveAt(i);
            if (_itDir is null) continue;
            string path = Path.Combine(_itDir, $"it{_itStep:00}_{ItName(_itCode)}_{ph}.png");
            Log.Info("itemtest", "screenshot " + path);
            Screenshot.Instance.SaveTo(path);
        }
        if (_itUseAt >= 0 && Age - _itUseAt > 6) ItFlush();
    }

    private bool OnScreen(Vector3 p)
    {
        if (!_cam.IsInsideTree() || _cam.IsPositionBehind(p)) return false;
        var s = _cam.UnprojectPosition(p);
        var vs = _cam.GetViewport().GetVisibleRect().Size;
        return s.X > 0 && s.Y > 0 && s.X < vs.X && s.Y < vs.Y;
    }

    private void ItFlush()
    {
        if (_itKart < 0) return;
        string frame = _itChecks > 0 ? $"in frame {_itInFrame * 100 / _itChecks}% of 3 s" : "no use seen";
        Log.Info("itemtest", $"step {_itStep:00} {ItName(_itCode)}: {string.Join(", ", _itLog)}; {frame}; camera {(ReplayShown ? "replay" : _dir.Kind.ToString())}");
        _itKart = -1;
    }
}
