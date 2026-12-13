using System;
using Godot;
using PartyElephant.Game.Characters;
using Expression = PartyElephant.Game.Characters.Expression;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Pop;
using PartyElephant.Game.Commentary;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The winner's celebration in Jingle Pop. When the match is decided (the last kart standing, or the best at the time limit) the sim lets the winner
/// cruise round a wide circle in open ground on autopilot; the director cuts to <see cref="PopShot.Celebrate"/>: the lens opens in front of the winner at
/// the driver's eye height (the face, lit by a soft fill light), then swings round one side at a constant distance while the kart drives through, and
/// ends behind it. The driver cheers, fist-pumps and waves in turns, with a little confetti; the crowd cheers and the winner is called out. In split
/// screen the shot takes the whole screen. After the sim's last frame the winner keeps circling on the TV (dead reckoning), never a frozen kart.
/// </summary>
public partial class PopView
{
    private double _celebAt = -100, _celebBeatAt, _celebFxAt;
    private int _celebBeat;
    private float _celebSide = 1f;
    private readonly CamRigs _celebRigs = new() { SmoothHeight = false };
    private OmniLight3D? _faceLight;
    private SubViewportContainer? _soloBox;
    private Camera3D? _soloCam;
    private bool _soloPlaced;

    private bool CelebShotOn => !Practice && _celebAt >= 0 && Age - _celebAt < CamRigs.CelebrateSeconds;
    private bool CelebMood => !Practice && _winnerId >= 0 && (CelebShotOn || (_cur?.Cel ?? -1) >= 0 || Ended);

    private void CelebStart(K w)
    {
        if (Practice) return;
        _winnerId = w.Id;
        _celebAt = Age; _celebBeat = 0; _celebBeatAt = Age; _celebFxAt = Age;
        _dir.Celebrate(w.Id);
        if (!_split && _rd.Busy && _rd.Info is { Reel: false }) _rd.Skip();      // the live winner wins over an instant replay
        _ov?.HideLowerThird(); _ov?.HideCard();                                   // nothing from the last fight left over the winner
        _celebRigs.Reset();
        _soloPlaced = false;
        _celebSide = Mathf.Wrap(w.YawRate, -10f, 10f) >= 0 ? -1f : 1f;           // swing round the outside of its circle (open ground there)
        w.Rig.OnWin();
        Callout(I18n.T("mgScenes.pop.wins", ("a", w.Name)), Mg.Gold, w.Seat);
        Mg.Sfx("cheer_big", -3, 1f, 0.6);
        BroadcastController.Instance?.WinnerMoment(w.Id);
        _pfx.Confetti(w.Pos + new Vector3(0, 2.8f, 0), 24);
        Log.Info("pop", $"celebration: {w.Name}");
    }

    /// <summary>The pose of the celebration rig for kart <paramref name="w"/>, <paramref name="age"/> seconds into the shot (mounted on the kart's
    /// low-passed camera point, heading from the direction of travel).</summary>
    private CamPose CelebPose(K w, double age, bool cut, double dt)
    {
        if (cut) _celebRigs.Reset();
        var hk = new HlKart(w.Id, ToNum(w.CamPos), w.Yaw, w.Speed, w.State, w.Place);
        return _celebRigs.Celebrate(hk, age, _celebSide, dt);
    }

    /// <summary>Per frame: the winner from the frame (a reconnect), the driver's beats, a little confetti, the face light, the split-screen solo view.</summary>
    private void CelebUpdate(double dt)
    {
        if (Practice || _cur is null) return;
        CelebShots();
        if (_winnerId < 0 && _cur.W >= 0) _winnerId = _cur.W;
        var w = Find(_winnerId);
        bool mood = CelebMood && w is { Has: true };
        if (mood && w!.Rig.Avatar is { } av && Age - _celebBeatAt > 2.4)
        {
            _celebBeatAt = Age; _celebBeat++;
            av.SetExpression(_celebBeat % 2 == 0 ? Expression.Laughing : Expression.Cheering, 2.3f);
            av.PlayGesture((_celebBeat % 3) switch { 1 => Gesture.Cheer, 2 => Gesture.FistPump, _ => Gesture.Wave });
        }
        if (mood && CelebShotOn && Age - _celebFxAt > 1.3 && Age - _celebAt < 4.5)
        {
            _celebFxAt = Age;
            _pfx.Confetti(w!.Pos + new Vector3(0, 3.0f, 0) + w.Fwd * 1.2f, 12);      // a light sprinkle, never a blizzard
        }
        FaceLight(mood ? w : null);
        if (_split) SoloView(dt, CelebShotOn && w is { Has: true } ? w : null);
    }

    private void FaceLight(K? w)
    {
        if (w is null) { if (_faceLight is not null) _faceLight.Visible = false; return; }
        if (_faceLight is null || !IsInstanceValid(_faceLight))
            _faceLight = new OmniLight3D { Name = "WinnerFaceLight", LightColor = new Color(1f, 0.93f, 0.82f), LightEnergy = 0.9f, OmniRange = 4.5f, OmniAttenuation = 1.4f, ShadowEnabled = false, LightSpecular = 0.2f };
        var root = w.Rig.Root;
        if (_faceLight.GetParent() != root) { _faceLight.GetParent()?.RemoveChild(_faceLight); root.AddChild(_faceLight); }
        _faceLight.Position = root.ToLocal(w.Rig.SeatWorldPos) + new Vector3(0, 0.8f, -2.3f);       // ahead of the seat (the kart faces -Z), above the eyes
        _faceLight.Visible = true;
    }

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
            vp.AddChild(_soloCam);
            _soloBox.AddChild(vp);
            Hud2D.AddChild(_soloBox);
            Hud2D.MoveChild(_soloBox, _grid.GetIndex() + 1);      // over the cells, under the HUD and the callouts
        }
        _soloBox.Visible = true;
        var p = CelebPose(w, Age - _celebAt, !_soloPlaced, dt);
        _soloPlaced = true;
        var subj = w.CamPos + Vector3.Up * 1.1f;
        var pos = KeepInGlobe(ClearCamera(V3(p.Pos), subj));
        _soloCam!.Fov = p.Fov;
        _soloCam.LookAtFromPosition(pos, V3(p.Look), Vector3.Up);
    }

    // ---- the finale: the winner keeps circling after the sim's last frame

    private bool _coastHas;
    private float _coastSpeed, _coastRate;

    /// <summary>After the match ended (no more frames), the winner keeps driving its circle at the last speed and turn rate.</summary>
    private void Coast(K k, ref Vector3 pos, ref float yaw, double dt)
    {
        if (Practice || _cur is null || _prev is null) return;
        if (!_coastHas)
        {
            if (Clock.Silence < 0.12 || k.State is not (0 or 1)) return;      // still frames coming, or not driving
            float span = Math.Max(1, _cur.T - _prev.T) / 60f;
            _coastRate = Math.Clamp(Mathf.Wrap(k.B.H - k.A.H, -Mathf.Pi, Mathf.Pi) / span, -1.2f, 1.2f);
            _coastSpeed = Math.Clamp(k.B.Sp, 3f, 10f);
            _coastHas = true;
            _coastPos = pos; _coastYaw = yaw;
        }
        float h = (float)dt;
        _coastYaw += _coastRate * h;
        _coastPos += new Vector3(Mathf.Sin(_coastYaw), 0, -Mathf.Cos(_coastYaw)) * _coastSpeed * h;
        var g = _model.GroundAt(_coastPos.X, _coastPos.Z, _coastPos.Y + 0.6f, null);
        if (g.Has && Math.Abs(g.Y - _coastPos.Y) < 0.6f) _coastPos.Y = g.Y;
        pos = _coastPos; yaw = _coastYaw;
    }
    private Vector3 _coastPos;
    private float _coastYaw;
    // ---- test hook: --celeb-shots=DIR saves screenshots at fixed times after the win (front, swing, then the other coverage)
    private static readonly double[] CelebShotTimes = { 0.9, 2.6, 3.6, 4.6, 7.5, 11, 16 };
    private int _celebShotNo;

    private void CelebShots()
    {
        if (_celebAt < 0 || Args.Value("celeb-shots") is not { } dir || _celebShotNo >= CelebShotTimes.Length) return;
        if (Age - _celebAt < CelebShotTimes[_celebShotNo]) return;
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, $"pop_celeb_{_celebShotNo}_{CelebShotTimes[_celebShotNo]:0.0}s.png");
        Log.Info("test", $"--celeb-shots: {path} (shot {_dir.Kind}, subject {_dir.Target}, hl {_hlOn})");
        _celebShotNo++;
        Screenshot.Instance.SaveTo(path);
    }
}
