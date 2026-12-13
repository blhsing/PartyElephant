using System;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Rally;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The winner's celebration on the TV. When the first kart crosses the line (and once more, briefly, when the race is decided and the victory lap
/// starts, if that is a while later) the director cuts to <see cref="ShotKind.Celebrate"/>: the lens opens in front of the winner at the driver's eye
/// height (the face, lit by a soft fill light), then swings round one side at a constant distance while the kart drives through, and ends behind it;
/// afterwards the director films the rest of the race again. The driver cheers, fist-pumps and waves in turns, with a little confetti. In split screen
/// the winner's shot takes the whole screen while it runs. After the sim's last frame (the finale before the results) the winner keeps rolling along the
/// road on the TV (dead reckoning), so it is never a frozen car.
/// </summary>
public partial class RallyView
{
    private int _winId = -1;
    private double _celebAt = -100, _celebBeatAt, _celebFxAt;
    private int _celebBeat;
    private float _celebSide = 1f;
    private readonly CamRigs _celebRigs = new() { SmoothHeight = false };
    private OmniLight3D? _faceLight;
    private SubViewportContainer? _soloBox;
    private Camera3D? _soloCam;
    private bool _soloPlaced;

    /// <summary>True while the celebration shot is wanted (its 6.5 s).</summary>
    private bool CelebShotOn => !Practice && _celebAt >= 0 && Age - _celebAt < CamRigs.CelebrateSeconds;
    /// <summary>The winner is celebrating (shot on air, victory lap or finale): the driver cheers and the face light is on.</summary>
    private bool CelebMood => !Practice && _winId >= 0 && (CelebShotOn || (_cur?.Cel ?? -1) >= 0 || Ended);

    /// <summary>Starts the celebration shot of <paramref name="w"/> (the director fits it into its priorities: it cuts in at once and runs its course).</summary>
    private void CelebStart(K w)
    {
        if (Practice) return;
        _winId = w.Id;
        _celebAt = Age; _celebBeat = 0; _celebBeatAt = Age; _celebFxAt = Age;
        _dir.Celebrate(w.Id);
        if (!_split && _rd.Busy && _rd.Info is { Reel: false }) _rd.Skip();      // the live winner wins over an instant replay
        _ov?.HideLowerThird(); _ov?.HideCard();                                   // nothing from the last fight left over the winner
        _celebRigs.Reset();
        _soloPlaced = false;
        _celebSide = CelebSide(w);
        if (w.Driver is { } d) { d.Celebrate(); w.DriverMood = 3; }
        Fx.Confetti(w.Pos + new Vector3(0, 2.6f, 0), 26, 5.5f, 0.5f, 0.8f);
        Log.Info("rally", $"celebration: {w.Name} (side {_celebSide:+0;-0})");
    }

    /// <summary>The swing goes round the side with the clearer view (no tall prop or hill between the lens and the kart halfway round).</summary>
    private float CelebSide(K w)
    {
        if (_scene is null) return 1f;
        var fw = w.Fwd; var r = Right(fw);
        var target = w.Pos + Vector3.Up * 0.9f;
        bool right = ViewClear(w.Pos + r * 6.2f + Vector3.Up * 2f, target, out _), left = ViewClear(w.Pos - r * 6.2f + Vector3.Up * 2f, target, out _);
        // Rotating the "ahead" offset by +90 degrees (heading convention) points it to the kart's right.
        return right || !left ? 1f : -1f;
    }

    /// <summary>The pose of the celebration rig for kart <paramref name="w"/>, <paramref name="age"/> seconds into the shot.</summary>
    private (Vector3 Pos, Vector3 Look, float Fov) CelebPose(K w, double age, bool cut, double dt, int slot)
    {
        if (cut) _celebRigs.Reset();
        var m = ChaseMount(w.Pos, cut, dt, slot);       // rigid (alpha-beta filtered: no interpolation noise)
        var hk = new HlKart(w.Id, new System.Numerics.Vector3(m.X, m.Y, m.Z), w.Yaw, w.Speed, w.State, w.Place);
        var p = _celebRigs.Celebrate(hk, age, _celebSide, dt);
        return (new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), new Vector3(p.Look.X, p.Look.Y, p.Look.Z), p.Fov);
    }

    /// <summary>Per frame: the winner from the frame (a reconnect), the driver's beats, a little confetti, the face light, the split-screen solo view.</summary>
    private void CelebUpdate(double dt)
    {
        if (Practice || _cur is null) return;
        CelebShots();
        if (_winId < 0 && _cur.W >= 0) _winId = _cur.W;
        var w = Find(_winId);
        bool mood = CelebMood && w is { Has: true };
        if (mood && w!.Driver is { } d && Age - _celebBeatAt > 2.4)
        {
            // a new beat every 2.4 s: cheer, fist pump, wave (the avatar's style decides the details)
            _celebBeatAt = Age; _celebBeat++;
            switch (_celebBeat % 3)
            {
                case 1: d.React(MgMood.Cheer, 2.2f); break;
                case 2: d.React(MgMood.Victory, 2.2f); break;
                default: d.Actor.PlayGesture(PartyElephant.Game.Characters.Gesture.Wave); d.Actor.SetExpression(PartyElephant.Game.Characters.Expression.Cheering, 2.2f); break;
            }
        }
        if (mood && CelebShotOn && Age - _celebFxAt > 1.3 && Age - _celebAt < 4.5)
        {
            _celebFxAt = Age;
            Fx.Confetti(w!.Pos + new Vector3(0, 2.8f, 0) + w.Fwd * 1.5f, 14, 4.5f, 0.45f, 0.75f);       // a light sprinkle, never a blizzard
        }
        FaceLight(mood ? w : null);
        if (_split) SoloView(dt, CelebShotOn && w is { Has: true } ? w : null);
    }

    /// <summary>A soft, warm fill light in front of the winner's face (no shadows), so the driver reads well in the celebration shot, by night too.</summary>
    private void FaceLight(K? w)
    {
        if (w is null) { if (_faceLight is not null) _faceLight.Visible = false; return; }
        if (_faceLight is null || !IsInstanceValid(_faceLight))
            _faceLight = new OmniLight3D { Name = "WinnerFaceLight", LightColor = new Color(1f, 0.93f, 0.82f), LightEnergy = 0.9f, OmniRange = 4.5f, OmniAttenuation = 1.4f, ShadowEnabled = false, LightSpecular = 0.2f };
        if (_faceLight.GetParent() != w.Root) { _faceLight.GetParent()?.RemoveChild(_faceLight); w.Root.AddChild(_faceLight); }
        _faceLight.Position = w.Model.Seat + new Vector3(0, 1.5f, -2.4f);       // ahead of the seat (the kart faces -Z), above the eyes
        _faceLight.Visible = true;
    }

    /// <summary>Split screen: the winner's celebration fills the screen over the cells while it runs.</summary>
    private void SoloView(double dt, K? w)
    {
        if (_grid is null) return;
        if (w is null) { if (_soloBox is not null) _soloBox.Visible = false; return; }
        if (_soloBox is null)
        {
            _soloBox = new SubViewportContainer { Name = "WinnerSolo", Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
            _soloBox.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            var vp = new SubViewport { World3D = _grid.World, OwnWorld3D = false, Msaa3D = Viewport.Msaa.Msaa2X, ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa };
            _soloCam = new Camera3D { Name = "WinnerCam", Fov = 46, Near = 0.3f, Far = 3200, Current = true };
            _atmos?.Apply(_soloCam);
            vp.AddChild(_soloCam);
            _soloBox.AddChild(vp);
            Hud2D.AddChild(_soloBox);
            Hud2D.MoveChild(_soloBox, _grid.GetIndex() + 1);      // over the cells, under the HUD and the callouts
        }
        _soloBox.Visible = true;
        var (pos, look, fov) = CelebPose(w, Age - _celebAt, !_soloPlaced, dt, 4);
        if (_scene is not null)
        {
            pos.Y = Math.Max(pos.Y, _scene.Terrain.Height(pos.X, pos.Z) + 1.2f);
            if (!ViewClear(pos, w.Pos + Vector3.Up * 0.9f, out _)) pos += Vector3.Up * 2.5f;       // over a prop in the way
        }
        _soloPlaced = true;
        _soloCam!.Fov = fov;
        _soloCam.LookAtFromPosition(pos, look, Vector3.Up);
    }

    // ---- the finale: the winner rolls on after the sim's last frame

    private bool _coastHas;
    private float _coastS, _coastD, _coastSpeed, _coastYaw0, _coastT;

    /// <summary>After the race ended (no more frames), the winner keeps cruising along the road at its last speed and lateral offset.</summary>
    private void Coast(K k, ref Vector3 pos, ref float yaw, double dt)
    {
        if (_model is null || Practice) return;
        if (!_coastHas)
        {
            if (Clock.Silence < 0.12 || k.State is 3 or 4 or 6) return;      // still frames coming
            var tp = _model.Project(pos.X, pos.Z, k.Seg);
            _coastS = tp.S; _coastD = Math.Clamp(tp.D, -tp.Half + 1.2f, tp.Half - 1.2f); _coastSpeed = Math.Clamp(k.Speed, 6f, 16f); _coastYaw0 = yaw; _coastT = 0; _coastHas = true;
        }
        _coastT += (float)dt;
        _coastS += _coastSpeed * (float)dt;
        var p = _model.PositionAt(_coastS, _coastD);
        var np = new Vector3(p.X, p.Y, p.Z);
        float blend = Math.Min(1f, _coastT / 0.6f);
        pos = pos.Lerp(np, blend);
        yaw = Mathf.LerpAngle(_coastYaw0, Mathf.Atan2(p.Tx, -p.Tz), blend);
    }
    // ---- test hook: --celeb-shots=DIR saves screenshots at fixed times after the win (front, swing, then the other coverage)
    private static readonly double[] CelebShotTimes = { 0.9, 2.6, 3.6, 4.6, 7.5, 11, 16 };
    private int _celebShotNo;

    private void CelebShots()
    {
        if (_celebAt < 0 || Args.Value("celeb-shots") is not { } dir || _celebShotNo >= CelebShotTimes.Length) return;
        if (Age - _celebAt < CelebShotTimes[_celebShotNo]) return;
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, $"rally_celeb_{_celebShotNo}_{CelebShotTimes[_celebShotNo]:0.0}s.png");
        Log.Info("test", $"--celeb-shots: {path} (shot {_dir.Kind}, subject {_dir.Target}, hl {_hlOn})");
        _celebShotNo++;
        Screenshot.Instance.SaveTo(path);
    }
}
