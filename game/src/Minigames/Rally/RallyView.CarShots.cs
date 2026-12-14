using System;
using System.IO;
using System.Linq;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Test hook <c>--rally-car-shots=DIR</c>: during a normal race, for every car look on the grid, a close chase from behind, a side view at road
/// level (the tyres on the road) and a three-quarter front view (the driver in the seat), then side and chase views of a kart on each jump ramp;
/// saves "<c>&lt;lang&gt;_car&lt;n&gt;_&lt;view&gt;.png</c>" / "<c>&lt;lang&gt;_ramp&lt;n&gt;_&lt;view&gt;.png</c>" without the HUD and quits when done
/// (or after <c>--rally-car-shots-sec</c>, default 150 s). Waits out Santa's flyover cut (it takes the camera); pass <c>--hl-off</c> so no replay
/// runs, and <c>--autoplay-humans=0</c> (no split screen). Never active in a normal game.
/// </summary>
public partial class RallyView
{
    private string? _csDir;
    private int _csCar, _csView, _csFrames, _csRamp = -1, _csRampShots;
    private double _csWait;
    private K? _csKart;
    private static readonly string[] CsViews = ["chase", "side", "driver"];

    private void CarShotsUpdate(bool started)
    {
        if (_split || _model is null) return;
        if (_csDir is null)
        {
            if (Args.Value("rally-car-shots") is not { } dir) return;
            _csDir = dir; Directory.CreateDirectory(dir);
            _csWait = 9;          // the grid gets going
        }
        if (_csDir == "") return;
        if (!started || _rd.Busy) return;
        if (_santa is { CutActive: true }) { _csFrames = 0; return; }
        if (Age > (Args.Seconds("rally-car-shots-sec") ?? 150)) { CarShotsDone(); return; }
        if (_csWait > 0) { _csWait -= GetProcessDeltaTime(); return; }
        Hud2D.Visible = false;
        var up = Vector3.Up;
        K? k;
        Vector3 cam, look; float fov;
        string label;
        if (_csCar < 6)
        {
            // the same kart for the three views of a car
            k = _csKart is { Has: true, State: 0 or 1 } ck && ck.Car == _csCar ? ck
                : _list.Where(x => x.Has && x.Car == _csCar && x.State is 0 or 1 && x.Speed > 4f).OrderBy(x => x.Place).FirstOrDefault();
            _csKart = k;
            if (k is null && _list.All(x => x.Car != _csCar)) { _csCar++; _csView = 0; return; }   // no kart has this look
            if (k is null) return;
            var fw = new Vector3(Mathf.Sin(k.Yaw), 0, -Mathf.Cos(k.Yaw)); var rt = new Vector3(-fw.Z, 0, fw.X);
            switch (_csView)
            {
                case 0: cam = k.Pos - fw * 3.4f + up * 1.25f; look = k.Pos + fw * 2.5f + up * 0.45f; fov = 48; break;
                case 1: cam = k.Pos + rt * 3.6f + up * 0.22f; look = k.Pos + up * 0.32f; fov = 44; break;
                default: cam = k.Pos + fw * 3.2f - rt * 2.4f + up * 1.7f; look = k.Pos + up * 0.8f; fov = 46; break;
            }
            label = $"car{_csCar}_{CsViews[_csView]}";
        }
        else
        {
            // a kart on a jump ramp: wait for one
            var ramps = _model.Data.Ramps;
            if (_csRamp < 0) _csRamp = 0;
            if (_csRamp >= ramps.Length) { CarShotsDone(); return; }
            float s0 = _model.SAtU(ramps[_csRamp].U0), s1 = _model.SAtU(ramps[_csRamp].U1);
            k = _list.Where(x => x.Has && x.State is 0 or 1).FirstOrDefault(x =>
            {
                var tp = _model.Project(x.Pos.X, x.Pos.Z, x.Seg);
                return tp.S > s0 + (s1 - s0) * 0.25f && tp.S < s1 - 1f && Math.Abs(tp.D) < tp.Half && Math.Abs(_model.GroundHeight(tp) - x.Pos.Y) < 0.5f;
            });
            if (k is null) { if (_csFrames > 0) _csFrames = 0; return; }
            var fw = new Vector3(Mathf.Sin(k.Yaw), 0, -Mathf.Cos(k.Yaw)); var rt = new Vector3(-fw.Z, 0, fw.X);
            if (_csRampShots % 2 == 0) { cam = k.Pos + rt * 5.5f + up * 0.6f; look = k.Pos + up * 0.4f; fov = 50; }
            else { cam = k.Pos - fw * 4.5f + rt * 1.5f + up * 1.6f; look = k.Pos + fw * 2f + up * 0.4f; fov = 50; }
            label = $"ramp{_csRamp}_{(_csRampShots % 2 == 0 ? "side" : "chase")}{_csRampShots / 2}";
        }
        _cam.Fov = fov;
        _cam.LookAtFromPosition(cam, look, Vector3.Up);
        _cPos = cam; _cLook = look;
        if (++_csFrames < (_csCar < 6 ? 12 : 3)) return;
        string lang = I18n.Pick("en", "zh");
        Screenshot.Instance.SaveTo(Path.Combine(_csDir, $"{lang}_{label}.png"));
        Log.Info("rally", $"car shot {label}: kart {k.Name} car {k.Car} at {k.Pos}");
        _csFrames = 0;
        if (_csCar < 6) { if (++_csView >= CsViews.Length) { _csView = 0; _csCar++; } }
        else if (++_csRampShots >= 4) { _csRamp++; _csRampShots = 0; }
        else _csWait = 1.5;
    }

    private void CarShotsDone()
    {
        Log.Info("rally", "car shots done");
        _csDir = "";
        App.Instance.Quit();
    }
}
