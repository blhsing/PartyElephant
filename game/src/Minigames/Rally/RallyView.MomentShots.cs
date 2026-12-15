using System;
using System.IO;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Test hook <c>--rally-moment-shots=DIR</c>: during a normal (bot) race, side views of karts flying through a boost ring
/// (<c>hoop_&lt;n&gt;_&lt;k&gt;.png</c>, a few frames as the kart crosses the ring) and chase views of a kart driving into a landed Santa gift
/// (<c>gift_&lt;n&gt;_&lt;k&gt;.png</c>, from 9 m short of it until just after). Up to <c>--rally-moment-shots-max</c> (default 4) moments of each;
/// quits when both are done or after <c>--rally-moment-shots-sec</c> (default 240 s). Run with <c>--autoplay --autoplay-humans=0 --hl-off</c>.
/// Waits out Santa's sky shot. Never active in a normal game.
/// </summary>
public partial class RallyView
{
    private string? _msDir;
    private int _msHoops, _msGifts, _msFrame, _msMax;
    private int _msKart = -1, _msGift = -1, _msRing = -1;
    private double _msNext;

    private void MomentShotsUpdate(bool started)
    {
        if (_split || _model is null || _cur is null) return;
        if (_msDir is null)
        {
            if (Args.Value("rally-moment-shots") is not { } dir) return;
            _msDir = dir; Directory.CreateDirectory(dir);
            _msMax = Args.Int("rally-moment-shots-max") ?? 4;
            Log.Info("rally", "moment shots -> " + dir);
        }
        if (_msDir == "") return;
        if (Age > (Args.Seconds("rally-moment-shots-sec") ?? 240) || (_msHoops >= _msMax && _msGifts >= _msMax)) { _msDir = ""; Log.Info("rally", "moment shots done"); App.Instance.Quit(); return; }
        if (!started || _rd.Busy || _santa is { CutActive: true }) return;
        var up = Vector3.Up;
        // a kart following one: keep it until its moment is over
        if (_msKart >= 0 && (Find(_msKart) is not { Has: true } k0 || !MsStill(k0))) { MsEnd(); }
        if (_msKart < 0) MsPick();
        if (_msKart < 0 || Find(_msKart) is not { Has: true } k) return;
        Hud2D.Visible = false;
        Vector3 cam, look;
        var fw = new Vector3(Mathf.Sin(k.Yaw), 0, -Mathf.Cos(k.Yaw)); var rt = new Vector3(-fw.Z, 0, fw.X);
        string tag;
        if (_msRing >= 0)
        {
            var e = _model.Elements[_msRing];
            var ring = new Vector3(e.CenterX, e.CenterY + Math.Max(e.Height, 3f), e.CenterZ);
            var tf = new Vector3(e.Tx, 0, e.Tz).Normalized(); var tr = new Vector3(-tf.Z, 0, tf.X);
            cam = ring + tr * (e.Radius * 3.2f + 8f) - tf * 7f + up * 1.5f; look = ring - tf * 2f;
            tag = $"hoop_{_msHoops}";
        }
        else
        {
            cam = k.Pos - fw * 7.5f + rt * 2.2f + up * 3.2f; look = k.Pos + fw * 6f + up * 0.4f;
            tag = $"gift_{_msGifts}";
        }
        cam.Y = Math.Max(cam.Y, _scene!.Terrain.Height(cam.X, cam.Z) + 1.2f);
        _cam.Fov = 52;
        _cam.LookAtFromPosition(cam, look, up);
        _cPos = cam; _cLook = look; _cAim = look; _cEye = cam;
        if (Age < _msNext) return;
        Screenshot.Instance.SaveTo(Path.Combine(_msDir, $"{tag}_{_msFrame}.png"));
        Log.Info("rally", $"moment shot {tag}_{_msFrame}: kart {k.Name} car {k.Car} at {k.Pos} v {k.Speed:0.0}");
        _msFrame++; _msNext = Age + (_msRing >= 0 ? 0.08 : 0.15);
    }

    /// <summary>Whether the followed kart's moment still runs: near the ring's crossing, or short of (or just past) its gift.</summary>
    private bool MsStill(K k)
    {
        if (_msFrame >= 8) return false;
        if (_msRing >= 0)
        {
            var e = _model!.Elements[_msRing];
            var tp = _model.Project(k.Pos.X, k.Pos.Z, k.Seg);
            return tp.S > e.S0 - 14f && tp.S < e.S0 + 6f;
        }
        var g = MsGift(_msGift);
        if (g is null) return _msNext > Age - 0.35;     // taken: one more frame of the confetti
        var to = new Vector3(g[1], g[2], g[3]) - k.Pos;
        return to.Length() < 12f;
    }

    private void MsEnd()
    {
        if (_msRing >= 0) _msHoops++; else if (_msGift >= 0) _msGifts++;
        _msKart = -1; _msRing = -1; _msGift = -1; _msFrame = 0; _msNext = Age + 0.5;
    }

    private float[]? MsGift(int id)
    {
        var w = _cur!.Sa;
        if (w is null) return null;
        for (int o = 0; o + SantaSky.GiftWords <= w.G.Length; o += SantaSky.GiftWords)
            if ((int)w.G[o] == id && Clock.RenderTick >= w.G[o + 5]) return w.G[o..(o + SantaSky.GiftWords)];
        return null;
    }

    private void MsPick()
    {
        if (Age < _msNext) return;
        var m = _model!;
        if (_msHoops < _msMax)
            for (int n = 0; n < m.Elements.Length; n++)
            {
                var e = m.Elements[n];
                if (e.Kind != RallyElementKind.BoostRing) continue;
                foreach (var k in _list)
                {
                    if (!k.Has || k.State is not (0 or 1 or 2)) continue;
                    var tp = m.Project(k.Pos.X, k.Pos.Z, k.Seg);
                    if (tp.S > e.S0 - 9f && tp.S < e.S0 - 4f && Math.Abs(tp.D) < tp.Half + 2f) { _msKart = k.Id; _msRing = n; _msFrame = 0; _msNext = Age + 0.04; return; }
                }
            }
        if (_msGifts < _msMax && _cur!.Sa is { } w)
            for (int o = 0; o + SantaSky.GiftWords <= w.G.Length; o += SantaSky.GiftWords)
            {
                if (Clock.RenderTick < w.G[o + 5]) continue;
                var gp = new Vector3(w.G[o + 1], w.G[o + 2], w.G[o + 3]);
                foreach (var k in _list)
                {
                    if (!k.Has || k.State is not (0 or 1)) continue;
                    var fw = new Vector3(Mathf.Sin(k.Yaw), 0, -Mathf.Cos(k.Yaw));
                    var to = gp - k.Pos; float ahead = to.Dot(fw), side = (to - fw * ahead).Length();
                    if (ahead > 6f && ahead < 10f && side < 1.6f && Math.Abs(to.Y) < 2f) { _msKart = k.Id; _msGift = (int)w.G[o]; _msFrame = 0; _msNext = Age + 0.04; return; }
                }
            }
    }
}
