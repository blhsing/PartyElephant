using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Commentary;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Minigames.Shared;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Jingle Rally's side of the TV highlight layer (docs/BROADCAST_HIGHLIGHTS.md): it turns sim events into <see cref="HlEvent"/>s, films them with the
/// event director's rigs (<see cref="HighlightDirector"/>) over the normal shot director, records the kart states into the replay buffer, plays instant
/// replays and the end-of-race reel with their own kart copies, and drives the overlay graphics, the inset and the hosts' replay calls.
/// Rendering trick: live karts sit on 3D layer 2 and the replay copies on layer 4, the world on layer 1. The main camera sees layers 1+2 (live) or 1+4
/// (replay); the inset camera always sees 1+2, so the live race keeps running in the corner while a replay fills the screen.
/// Split screen: the cells are the players' own cameras, so there are no highlight shots, replays or inset there (decision, see the doc).
/// </summary>
public partial class RallyView
{
    private const uint LiveLayer = 2, ReplayLayer = 4, WorldLayer = 1;

    private readonly HighlightDirector _hl = new() { RestSeconds = 3.5 };       // the wide director shots between highlights (docs/BROADCAST_HIGHLIGHTS.md, shot limits and framing)
    private readonly ReplayDirector _rd = new(20);
    // the live picture smooths the height itself (StabilizeY); a live close-up (or medium shot) holds 0.8 s, then the picture opens up to the wide framing (a replay is built
    // round its peak and keeps it)
    private readonly CamRigs _pipRigs = new() { CloseHold = LiveCloseHold, MediumPeak = 0.3f }, _repRigs = new(), _hlRigs = new() { SmoothHeight = false, CloseHold = LiveCloseHold, MediumPeak = 0.3f };
    private const double LiveCloseHold = 0.8;
    private HighlightOverlay? _ov;
    private SubViewport? _pipVp;
    private Camera3D? _pipCam;
    private RailSet? _rails;
    private readonly Dictionary<int, HlKart> _hlField = new();
    private HlKartState[] _frameBuf = [], _repState = [];
    private readonly Dictionary<int, HlKartState> _lastStates = new();
    private sealed class RK { public Node3D Root = null!, Balloon = null!; public MeshInstance3D Body = null!; public KartRig Rig = null!; }
    private readonly Dictionary<int, RK> _rk = new();
    private MultiMeshInstance3D? _rShadows;
    private MgParticles? _fxR;
    private TagLayer? _repTags;
    private bool _hlOn, _hlSceneReady, _reelStarted, _reelNoClips, _repPeakFx;
    private int _seenShot, _seenSeg = -1, _seenPip, _pipShotNo;
    private double _simNow;
    private Vector3 _rcPos, _rcLook, _repFwd0;
    private float _rcFov = 55;
    private bool _rcPlaced;
    private readonly Dictionary<int, double> _hot = new();
    private readonly Dictionary<int, List<double>> _boosts = new();
    private double _firstFinishAt = -1, _firstFinishTime;
    private int _firstFinishId = -1;
    private int _hlForcedIdx;
    private bool _hlWas;
    private int _hlLastSubject = -2;
    private readonly List<(double At, string Kind)> _forced = new();
    private double _reelAt = -1;
    private readonly List<(double At, string Name)> _shotsAt = new();
    private readonly List<(double At, string Name)> _relShots = new();
    private bool _hlStats;
    private int _statShots, _statReplays, _statPips;

    // ------------------------------------------------------------------ build

    private void HlBuild()
    {
        if (_split || Args.Has("hl-off")) return;
        _ov = new HighlightOverlay();
        _ov.ZIndex = 30;
        Hud2D.AddChild(_ov);
        _pipVp = new SubViewport
        {
            Name = "PipViewport", Size = new Vector2I(448, 252), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = Viewport.Msaa.Disabled,
            AudioListenerEnable3D = false, HandleInputLocally = false, GuiDisableInput = true,
        };
        _pipCam = new Camera3D { Name = "PipCam", Fov = 55, Near = 0.4f, Far = 3200, CullMask = WorldLayer | LiveLayer, Current = true };
        _pipVp.AddChild(_pipCam);
        AddChild(_pipVp);
        _ov.PipView = _pipVp;
        _repTags = new TagLayer { Parent = Hud2D, Cam = _cam };
        foreach (var part in (Args.Value("hl-force") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('@');
            if (kv.Length == 2 && double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double at)) _forced.Add((at, kv[0].ToLowerInvariant()));
        }
        if (Args.Seconds("hl-reel-at") is { } ra) _reelAt = ra;
        foreach (var part in (Args.Value("hl-shots") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('@');
            if (kv.Length == 2 && double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double at)) _shotsAt.Add((at, kv[0]));
        }
        _hlStats = Args.Has("hl-stats");
        foreach (var part in (Args.Value("hl-rshots") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('@');
            if (kv.Length == 2 && double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double at)) _relShots.Add((at, kv[0]));
        }
        _rd.Started += OnReplayStarted;
        _rd.Peak += OnReplayPeak;
        _rd.Ended += OnReplayEnded;
        Log.Info("rally", "highlight layer on (event director, replay buffer 20 s, inset, reel)");
    }

    /// <summary>Called when the scene exists: layers, the trackside cameras, the replay copies of the karts.</summary>
    private void HlSceneReady()
    {
        if (_hlSceneReady || _ov is null || _model is null) return;
        _hlSceneReady = true;
        foreach (var k in _list) SetLayers(k.Root, LiveLayer);
        _shadows.Layers = LiveLayer;
        Fx.Layers = LiveLayer;
        _cam.CullMask = WorldLayer | LiveLayer;
        var m = _model;
        _rails = _scene!.Rails;      // built with the scene: validated against the terrain, with keep-out cones kept free of tall dressing
        _hl.Rails = _rails;
        _frameBuf = new HlKartState[_list.Count];
        _repState = new HlKartState[_list.Count];
        Log.Info("rally", $"highlights: {_rails.Rails.Count} trackside rails, buffer {_list.Count} karts");
    }

    private static void SetLayers(Node n, uint layers)
    {
        if (n is VisualInstance3D v) v.Layers = layers;
        foreach (var c in n.GetChildren()) SetLayers(c, layers);
    }

    /// <summary>The replay copies of the karts and their shadows and particles, built on the first replay (36 karts: 72 nodes, hidden when unused).</summary>
    private void HlBuildReplayKarts()
    {
        if (_rk.Count > 0 || _scene is null) return;
        var slotMat = Mg.Mat("mg_slot");
        var kartMat = Mg.Mat("rally_kart");
        var hullMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("3A2348") };
        var stringMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Mg.Cream };
        var balloonMesh = new SphereMesh { Radius = 1.1f, Height = 1.5f, RadialSegments = 16, Rings = 8 };
        var stringMesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 3.1f, RadialSegments = 4 };
        foreach (var k in _list)
        {
            var rk = new RK { Root = new Node3D { Name = "ReplayKart" + k.Index, Visible = false } };
            rk.Rig = BuildKartRig(rk.Root, k.Model, k.Paint, ReplayLayer, kartMat, slotMat, hullMat);
            var rrig = rk.Rig; rrig.Ground = (x, z, y) => DrawnGround(rrig, x, z, y);
            rk.Body = rk.Rig.Body;
            rk.Balloon = new Node3D { Name = "Balloon", Visible = false };
            var bm = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Mg.SlotColor(k.Paint) };
            rk.Balloon.AddChild(new MeshInstance3D { Mesh = balloonMesh, MaterialOverride = bm, Position = new Vector3(0, 4.6f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = ReplayLayer });
            rk.Balloon.AddChild(new MeshInstance3D { Mesh = stringMesh, MaterialOverride = stringMat, Position = new Vector3(0, 2.4f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = ReplayLayer });
            rk.Root.AddChild(rk.Balloon);
            _world.AddChild(rk.Root);
            _rk[k.Id] = rk;
        }
        _rShadows = Mg.Multi(Mg.GroundQuad(), _list.Count, Mg.Flat(new Color(Mg.Ink, 0.34f), soft: 0.6f), "ReplayShadows");
        _rShadows.Layers = ReplayLayer;
        _world.AddChild(_rShadows);
        _fxR = new MgParticles(700) { Layers = ReplayLayer };
        KartSeeThrough.Register(_fxR);
        _world.AddChild(_fxR);
        Log.Info("rally", $"replay karts built ({_rk.Count})");
    }

    // ------------------------------------------------------------------ recording and events

    /// <summary>Every accepted sim frame: into the ring buffer, and the take-off detector (a jump is filmed from its start, the sim reports it on landing).</summary>
    private void HlRecord(RallyFrame f)
    {
        if (_ov is null || !_hlSceneReady || f.K.Length != _frameBuf.Length) return;
        _simNow = f.T / 60.0;
        for (int i = 0; i < f.K.Length; i++)
        {
            var r = f.K[i];
            var s = new HlKartState { Id = r.Id, X = r.X, Y = r.Y, Z = r.Z, H = r.H, Pt = r.Pt, Rl = r.Rl ?? 0f, Sp = r.Sp, Sl = r.Sl, S = r.S, Dt = r.Dt, Bo = r.Bo, Car = r.Car, Gh = r.Gh, Pl = r.Pl };
            _frameBuf[i] = s;
            if (_lastStates.TryGetValue(r.Id, out var prev) && s.S == 2 && prev.S != 2 && s.Sp >= 15 && Math.Abs(s.Pt) > 0.1f && s.Y > prev.Y + 0.02f && _hlOn)
            {
                var pos = new SNum.Vector3(r.X, r.Y, r.Z);
                HlPush(new HlEvent(HlKind.Jump, _simNow, r.Id, -1, pos, 1.1f, Math.Max(1, r.Pl)), live: true, replay: false);
            }
            _lastStates[r.Id] = s;
        }
        _rd.Record(_simNow, _frameBuf);
    }

    private void HlPush(HlEvent ev, bool live, bool replay, bool reelOnly = false)
    {
        if (!_hlOn || _ov is null) return;
        int p = HlTable.Priority(ev);
        bool a = live && _hl.Push(ev, _hlField);
        bool b = replay && _rd.Offer(ev, p, reelOnly);
        if (_hlStats && (a || b)) Log.Info("rally", $"hl event {ev.Kind} actor={ev.Actor} other={ev.Other} prio={p} live={a} replay={b} t={ev.Time:0.00}");
        if (a || b) { _hot[ev.Actor] = Age + 3.2; if (ev.Other >= 0) _hot[ev.Other] = Age + 3.2; }
    }

    /// <summary>Maps one sim event onto the highlight vocabulary. The item events go through <see cref="PartyElephant.Game.Rally.RallyItemMap"/> (<see cref="HlItem"/>); the sim
    /// does not send balloons or shortcuts yet: those kinds (<c>shortcut</c>, <c>pop</c>, <c>elim</c>, <c>steal</c>) are accepted already (docs/BROADCAST_HIGHLIGHTS.md).</summary>
    private void HlOnEvent(FrameEvent e, RallyFrame f)
    {
        if (_ov is null || !_hlOn) return;
        var k = Find(e.P);
        if (k is null) return;
        float v = e.V ?? 0;
        var pos = new SNum.Vector3(k.Pos.X, k.Pos.Y, k.Pos.Z);
        double t = _simNow;
        int place = Math.Max(1, k.Place);
        switch (e.K)
        {
            case "overtake":
            {
                _placeOwner.TryGetValue((int)v, out int victim);
                int other = Find(victim) is { } o && o.Id != k.Id ? o.Id : -1;
                bool lastLap = k.Lap >= f.Laps;
                var kind = (int)v == 1 ? (lastLap ? HlKind.LastLapLead : HlKind.LeadChange) : HlKind.Overtake;
                HlPush(new HlEvent(kind, t, k.Id, other, pos, v, (int)v), true, true);
                break;
            }
            case "crash": HlPush(new HlEvent(HlKind.Crash, t, k.Id, -1, pos, v, place), true, true); break;
            case "bump": if (v >= 9) HlPush(new HlEvent(HlKind.BigHit, t, k.Id, -1, pos, v, place), true, true); break;
            case "jump": if (v >= 0.9f) HlPush(new HlEvent(HlKind.Jump, t, k.Id, -1, pos, v, place), false, true); break;
            case "fell": HlPush(new HlEvent(HlKind.Fall, t, k.Id, -1, pos, 0, place), true, true); break;
            case "respawn": HlPush(new HlEvent(HlKind.Respawn, t, k.Id, -1, pos, 0, place), true, false); break;
            case "boost":
                if (v >= 1)
                {
                    if (!_boosts.TryGetValue(k.Id, out var list)) _boosts[k.Id] = list = new List<double>();
                    list.Add(_simNow); list.RemoveAll(x => _simNow - x > 8);
                    if (list.Count >= 3) { list.Clear(); HlPush(new HlEvent(HlKind.BoostChain, t, k.Id, -1, pos, v, place), true, false); }
                }
                break;
            case "finish":
                if ((int)v == 1)
                {
                    _firstFinishId = k.Id; _firstFinishAt = _simNow; _firstFinishTime = k.FinishTime;
                    HlPush(new HlEvent(HlKind.Finish, t, k.Id, -1, pos, 1, 1), false, true, reelOnly: true);   // live: the celebration shot; the clip waits for the reel
                }
                else if ((int)v == 2 && _firstFinishId >= 0 && _simNow - _firstFinishAt < 1.2 && Find(_firstFinishId) is { } w)
                    HlPush(new HlEvent(HlKind.PhotoFinish, t, w.Id, k.Id, new SNum.Vector3(w.Pos.X, w.Pos.Y, w.Pos.Z), (float)(_simNow - _firstFinishAt), 1), true, true);
                break;
            // kart talents (JingleRally.Talents): a top-3 kart using one, a switcheroo (a two-kart place swap), a tow hook, a hard Sugar Rush shove
            case "talent": if (place <= 3 && (int)v is not (3 or 5)) HlPush(new HlEvent(HlKind.ItemUse, t, k.Id, -1, pos, 100 + v, place), true, false); break;
            case "switch": HlPush(new HlEvent(HlKind.Overtake, t, k.Id, Find(e.Q ?? -1) is { } sw ? sw.Id : -1, pos, v, place), true, true); break;
            case "tow": HlPush(new HlEvent(HlKind.ItemUse, t, k.Id, Find(e.Q ?? -1) is { } th ? th.Id : -1, pos, 103, place), true, false); break;
            case "shove": if (v >= 6) HlPush(new HlEvent(HlKind.BigHit, t, k.Id, Find(e.Q ?? -1) is { } rm ? rm.Id : -1, pos, Math.Max(v, 9), place), true, true); break;
            // not in the sim yet: the item and battle layers will send these
            case "pickup": HlPush(new HlEvent(HlKind.ItemPickup, t, k.Id, -1, pos, v, place), true, false); break;
            case "item" or "itemUse" or "itemHit" or "owlDive" or "swap" or "block": HlItem(e, k, place, pos, t); break;      // the items (RallyItemMap)
            case "shortcut": HlPush(new HlEvent(HlKind.Shortcut, t, k.Id, -1, pos, v, place), true, true); break;
            case "pop": HlPush(new HlEvent(HlKind.BalloonPop, t, k.Id, -1, pos, v, place), true, true); break;
            case "elim": HlPush(new HlEvent(HlKind.Elimination, t, k.Id, -1, pos, v, place), true, true); break;
            case "steal": HlPush(new HlEvent(HlKind.Steal, t, k.Id, Find((int)v) is { } vic ? vic.Id : -1, pos, v, place), true, true); break;
        }
    }

    /// <summary>Test hook: <c>--hl-force=crash@20,leadchange@26</c> fires an event at that many seconds into the view (docs/ARCHITECTURE.md).</summary>
    private void HlForced()
    {
        while (_forced.Count > 0 && Age >= _forced[0].At)
        {
            var (_, kind) = _forced[0];
            _forced.RemoveAt(0);
            var order = _list.Where(x => x.Has && x.State != 6).OrderBy(x => x.Place).ToList();
            if (order.Count < 2) continue;
            K At(int place) => order[Math.Clamp(place - 1, 0, order.Count - 1)];
            var a = At(kind is "leadchange" or "finish" or "photo" or "lastlaplead" ? 1 : kind is "overtake" ? 3 : 2);
            var b = At(kind is "leadchange" or "finish" or "photo" or "lastlaplead" ? 2 : kind is "overtake" ? 4 : 3);
            if (b.Id == a.Id) b = At(a.Place + 1);
            var pos = new SNum.Vector3(a.Pos.X, a.Pos.Y, a.Pos.Z);
            double t = _simNow;
            HlKind? hk = kind switch
            {
                "crash" => HlKind.Crash, "bighit" => HlKind.BigHit, "jump" => HlKind.Jump, "overtake" => HlKind.Overtake, "leadchange" => HlKind.LeadChange,
                "lastlaplead" => HlKind.LastLapLead, "fall" => HlKind.Fall, "itemhit" => HlKind.ItemHit, "itemuse" => HlKind.ItemUse, "pickup" => HlKind.ItemPickup,
                "shortcut" => HlKind.Shortcut, "boostchain" => HlKind.BoostChain, "finish" => HlKind.Finish, "photo" => HlKind.PhotoFinish,
                "pop" => HlKind.BalloonPop, "elim" => HlKind.Elimination, "steal" => HlKind.Steal, _ => null,
            };
            if (hk is null) { Log.Warn("rally", $"--hl-force: unknown kind '{kind}'"); continue; }
            float val = hk switch { HlKind.Crash => 19, HlKind.BigHit => 14, HlKind.Jump => 1.8f, HlKind.ItemHit => 16, HlKind.LeadChange or HlKind.LastLapLead => 1, HlKind.PhotoFinish => 0.12f, _ => 8 };
            bool needsOther = hk is HlKind.Overtake or HlKind.LeadChange or HlKind.LastLapLead or HlKind.Steal or HlKind.PhotoFinish or HlKind.ItemHit or HlKind.ItemUse;
            const bool replayToo = true;
            Log.Info("test", $"--hl-force: {kind} at {Age:0.0}s, {a.Name} (place {a.Place})");
            HlPush(new HlEvent(hk.Value, t, a.Id, needsOther ? b.Id : -1, pos, val, a.Place), true, replayToo);
        }
        while (_shotsAt.Count > 0 && Age >= _shotsAt[0].At)
        {
            string dir = Args.Value("hl-shot-dir") ?? System.IO.Path.GetTempPath();
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, _shotsAt[0].Name + "_" + (I18n.Language == I18n.En ? "en" : "zh") + ".png");
            _shotsAt.RemoveAt(0);
            Log.Info("test", "--hl-shots: " + path);
            Screenshot.Instance.SaveTo(path);
        }
        if (_reelAt >= 0 && Age >= _reelAt)
        {
            _reelAt = -1;
            Log.Info("test", "--hl-reel-at: starting the reel");
            HlStartReel(force: true);
        }
    }

    // ------------------------------------------------------------------ every frame

    private static HlKart ToHl(K k) => new(k.Id, new SNum.Vector3(k.Pos.X, k.Pos.Y, k.Pos.Z), k.Yaw, k.Speed, k.State, k.Place);

    /// <summary>Before the cameras: decides what is on air (live highlight shot, replay, inset) and updates the overlay.</summary>
    private void HlUpdate(double dt, RallyFrame f, bool started)
    {
        if (_ov is null || !_hlSceneReady) return;
        _hlOn = !Practice && !_split && started && !Ended && f.Tm > 4f && !Args.Has("hl-off") && !_dir.Celebrating;       // the winner's celebration shot is not interrupted
        _hl.Enabled = _hlOn; _rd.Enabled = _hlOn;
        foreach (var k in _list) if (k.Has) _hlField[k.Id] = ToHl(k);
        HlForced();

        _hl.Update(dt, _hlField);
        bool shotLive = _hl.Current is { } cs && cs.Priority >= 70;
        _rd.Update(dt, _simNow, _hlOn && !shotLive);
        _hl.Hold = false;

        // a new shot: the event bug, the lower third, the tower highlight
        if (_hl.Current is { } cur && cur.No != _seenShot) { _seenShot = cur.No; _statShots++; HlAnnounce(cur.Cause, bug: true, lowerThird: true); }
        if (_hl.Pip is { } pip && _pipShotNo != (int)(pip.Start * 100) + 1) { _pipShotNo = (int)(pip.Start * 100) + 1; _statPips++; _ov.ShowBug(HlLabel(pip.Cause.Kind), HlColor(pip.Cause.Kind), Find(pip.Subject)?.Seat ?? -1, 2.6, HighlightOverlay.IconOf(pip.Cause.Kind)); }

        HlReel();
        HlOverlay(dt);
    }

    private string HlLabel(HlKind k) => I18n.T("mgScenes.hl.kind." + k);

    private static Color HlColor(HlKind k) => k switch
    {
        HlKind.Crash or HlKind.BigHit or HlKind.Fall or HlKind.ItemHit or HlKind.Elimination => Mg.Red,
        HlKind.LeadChange or HlKind.LastLapLead or HlKind.Finish or HlKind.PhotoFinish => Mg.Gold,
        HlKind.Jump or HlKind.Shortcut or HlKind.BoostChain => Mg.Tangerine,
        HlKind.ItemPickup or HlKind.ItemUse or HlKind.Steal => Mg.Grape,
        _ => Mg.Ice,
    };

    private void HlAnnounce(HlEvent ev, bool bug, bool lowerThird)
    {
        var a = Find(ev.Actor); var b = Find(ev.Other);
        if (a is null || _ov is null) return;
        var col = HlColor(ev.Kind);
        if (bug) _ov.ShowBug(HlLabel(ev.Kind), col, a.Seat, icon: HighlightOverlay.IconOf(ev.Kind));
        if (!lowerThird) return;
        string? title = null, sub = null;
        switch (ev.Kind)
        {
            case HlKind.LeadChange: title = I18n.T("mgScenes.hl.leadChange", ("a", a.Name)); sub = b is null ? null : I18n.T("mgScenes.rally.passes", ("a", a.Name), ("b", b.Name)); break;
            case HlKind.LastLapLead: title = I18n.T("mgScenes.hl.lastLapLead", ("a", a.Name)); sub = b is null ? null : I18n.T("mgScenes.rally.passes", ("a", a.Name), ("b", b.Name)); break;
            case HlKind.Finish: title = I18n.T("mgScenes.hl.wins", ("a", a.Name)); sub = I18n.T("mgScenes.hl.firstHome"); break;
            case HlKind.PhotoFinish: title = I18n.T("mgScenes.hl.photo"); sub = b is null ? null : I18n.T("mgScenes.hl.photoSub", ("a", a.Name), ("b", b.Name), ("t", ev.Value.ToString("0.00"))); break;
            case HlKind.Elimination: title = I18n.T("mgScenes.hl.out", ("a", a.Name)); break;
            case HlKind.Steal: title = I18n.T("mgScenes.hl.steal", ("a", a.Name)); sub = b is null ? null : b.Name; break;
        }
        if (title is not null) _ov.ShowLowerThird(title, sub ?? "", col, a.Seat, icon: HighlightOverlay.IconOf(ev.Kind));
    }

    // ------------------------------------------------------------------ the replay on screen

    private string ReviewOf(HlKind k) => HlTable.Of(k).Review;

    private static readonly int AerialShots = Args.Int("rally-aerial-shots") ?? 0;
    private int _aerialShotsTaken, _aerialSeen = -1;

    /// <summary>Test switch <c>--rally-aerial-shots=N</c> (with <c>--hl-shot-dir</c>): a picture 1.2 s into each of the first N aerial shots
    /// (the live overview and the highlight helicopter), to check their framing.</summary>
    private void AerialShotCheck(bool hlNow)
    {
        if (_aerialShotsTaken >= AerialShots) return;
        int key = hlNow ? (_hl.Current is { Rig: CamRig.Heli } h ? 100000 + h.No : -1) : _dir.Kind == PartyElephant.Game.Rally.ShotKind.Overview ? _dir.ShotNo : -1;
        if (key < 0 || key == _aerialSeen) return;
        _aerialSeen = key; _aerialShotsTaken++;
        _shotsAt.Add((Age + 1.2, $"aerial{_aerialShotsTaken:00}_{(hlNow ? "heli" : "overview")}"));
        _shotsAt.Sort((a, b) => a.At.CompareTo(b.At));
    }

    private void OnReplayStarted(ReplayInfo info)
    {
        _statReplays++;
        foreach (var (at, name) in _relShots) { _shotsAt.Add((Age + at, name)); }
        _relShots.Clear();
        // test switch: two pictures of each of the first N replays (to check the tags and framing of every rig)
        if (Args.Int("hl-replay-shots") is { } nrs && _statReplays <= nrs)
            foreach (double dt in new[] { 1.6, 4.2 }) _shotsAt.Add((Age + dt, $"rep{_statReplays:00}_{info.Event.Kind}_{dt:0.0}"));
        _shotsAt.Sort((a, b) => a.At.CompareTo(b.At));
        _seenSeg = -1;
        HlBuildReplayKarts();
        string? review = info.Reel ? null : ReviewOf(info.Event.Kind);
        BroadcastController.Instance?.ReplayStarted(review, info.Event.Actor);
        Log.Info("rally", $"replay {(info.Reel ? "reel" : "start")}: {info.Event.Kind} actor={info.Event.Actor} prio={info.Priority} two angles={info.TwoAngles}");
    }

    private void OnReplayPeak(ReplayInfo info)
    {
        float sig = Math.Clamp(HlTable.Priority(info.Event) / 100f, 0.3f, 1f);
        BroadcastController.Instance?.ReplayPeak(sig);
        if (_fxR is not null && info.Event.Kind is HlKind.Crash or HlKind.BigHit or HlKind.ItemHit or HlKind.Fall)
        {
            var p = info.Event.Pos;
            _fxR.Hit(new Vector3(p.X, p.Y + 0.8f, p.Z), 1.1f, 5);
        }
    }

    private void OnReplayEnded(ReplayInfo info)
    {
        BroadcastController.Instance?.ReplayEnded();
        HideReplayKarts();
    }

    private void HideReplayKarts()
    {
        foreach (var rk in _rk.Values) rk.Root.Visible = false;
        if (_rShadows is not null) _rShadows.Visible = false;
        if (_repTags is not null) foreach (var t in _repTags.Tags.Values) t.Visible = false;
    }

    private double _repPrevCt;

    private bool ReplayShown => _ov is not null && _rd.ShowingReplay && _rd.Segment is not null;

    /// <summary>Poses the replay karts at the clip time of the segment on screen and the main camera behind them.</summary>
    private void HlReplayCamera(double dt)
    {
        var seg = _rd.Segment;
        if (_ov is null || seg is null || !ReplayShown || _scene is null)
        {
            if (_ov is not null) _cam.CullMask = WorldLayer | LiveLayer;
            return;
        }
        _cam.CullMask = WorldLayer | ReplayLayer;
        var clip = seg.Clip;
        if (_repState.Length != clip.Frames[0].K.Length) _repState = new HlKartState[clip.Frames[0].K.Length];
        double ct = _rd.ClipTime;
        double rollDt = Math.Clamp(ct - _repPrevCt, 0, Math.Max(dt, 0) * 2); _repPrevCt = ct;   // the wheels roll at the replay's speed (slow motion turns them slowly)
        clip.Sample(ct, _repState);
        var up = Vector3.Up;
        var mm = _rShadows?.Multimesh;
        int si = 0;
        foreach (var s in _repState)
        {
            if (!_rk.TryGetValue(s.Id, out var rk)) continue;
            var pos = new Vector3(s.X, s.Y, s.Z);
            var basis = new Basis(up, -s.H) * new Basis(Vector3.Right, s.Pt) * new Basis(Vector3.Back, KartFitOld ? 0f : -s.Rl);   // Ry(-H) Rx(Pt) Rz(-Rl), as live
            rk.Root.Transform = new Transform3D(basis, pos);
            rk.Root.Visible = s.S != 6;
            rk.Balloon.Visible = s.S == 4;
            // (distance from the replay camera: _cam still stands where the live director put it this frame)
            rk.Body.Rotation = new Vector3(0, 0, s.S == 3 ? Mathf.Sin((float)(ct * 5)) * 0.6f : 0);
            float rcDist = _rcPlaced ? (pos - _rcPos).Length() : 0f;
            UpdateWheels(rk.Rig, s.Sp, s.H, rcDist, dt, ct, s.Id, s.S is 0 or 1 or 5, rollDt, rk.Rig.Ground, s.S is 0 or 1 or 5 && rcDist < 90f);
            if (mm is not null && si < mm.InstanceCount)
            {
                float air = Mathf.Clamp(s.Y - (_scene.GroundY + 0.2f), 0, 6);
                float size = 3.2f * (1 - Math.Min(air, 4f) * 0.05f);
                mm.SetInstanceTransform(si++, s.S == 6 ? Mg.Hidden : new Transform3D(new Basis(Vector3.Up, -s.H).Scaled(new Vector3(size * 0.62f, 1, size)), new Vector3(s.X, Math.Max(GroundBelow(s), _scene.GroundY) + 0.07f, s.Z)));
            }
        }
        if (_rShadows is not null) _rShadows.Visible = true;

        // the camera of this angle
        var ev = clip.Event;
        int actor = ev.Actor;
        HlKartState? sa = null, so = null;
        foreach (var s in _repState) { if (s.Id == actor) sa = s; if (s.Id == ev.Other) so = s; }
        if (sa is null) return;
        if (_rd.SegmentIndex != _seenSeg || _repFwd0 == Vector3.Zero)
        {
            _seenSeg = _rd.SegmentIndex;
            _repPeakFx = false;
            _repRigs.Reset();
            _repHold.Reset(); _repHoldO.Reset();
            _rcPlaced = false;
            var tmp = new HlKartState[_repState.Length];
            clip.Sample(ev.Time, tmp);
            foreach (var s in tmp) if (s.Id == actor) _repFwd0 = new Vector3(Mathf.Sin(s.H), 0, -Mathf.Cos(s.H));
            if (_ov is not null && _rd.Info is { Reel: true } ri) HlReelCard(ri, _rd.SegmentIndex);
            if (_seenSeg > 0) _cutFlash = 1;
        }
        // the angle frames the height the kart flies from, not the kart itself (AirHold): the jump rises and drops through the picture
        float holdY = _repHold.Step(sa.Value.Id, sa.Value.Y, sa.Value.S == 2, GroundBelow(sa.Value), dt);
        if (seg.Rig is CamRig.Rail or CamRig.LowTight or CamRig.LongLens or CamRig.Crane or CamRig.Finish) holdY = 0.5f * (holdY + sa.Value.Y);       // a fixed rig holds its aim half as low (as live)
        var sub = ToHlKart(sa.Value with { Y = holdY });
        HlKart? other = so is { } os ? ToHlKart(os with { Y = _repHoldO.Step(os.Id, os.Y, os.S == 2, GroundBelow(os), dt) }) : null;
        var sf = _scene.StartDir.Normalized();
        var rin = new RigIn(seg.Rig, _rd.SegmentReal, sub, other, ev.Pos, new SNum.Vector3(_repFwd0.X, _repFwd0.Y, _repFwd0.Z), seg.Side, null,
            new SNum.Vector3(_scene.StartPos.X, _scene.StartPos.Y, _scene.StartPos.Z), new SNum.Vector3(sf.X, sf.Y, sf.Z), _scene.StartHalf, _scene.GroundY, HlTable.CloseUp(ev.Kind), HlTable.MediumUp(ev.Kind));
        if (rin.Rig is CamRig.Rail or CamRig.LowTight or CamRig.LongLens or CamRig.Crane or CamRig.Orbit or CamRig.Heli && InTunnelBore(new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z)))
            rin = rin with { Rig = CamRig.Chase, Other = null };       // down the bore, not through the hill (as live)
        var pose = _repRigs.Compute(rin, dt);
        var pos2 = new Vector3(pose.Pos.X, Math.Max(pose.Pos.Y, _scene.GroundY + 1.2f), pose.Pos.Z);
        pos2 = LiftOverProps(pos2);
        pos2 = AboveGround(pos2);
        // never sit inside (or right behind) another kart: lift the camera out of any kart within 4 m
        foreach (var ks in _repState)
        {
            if (ks.Id == actor) continue;
            var kp = new Vector3(ks.X, ks.Y, ks.Z);
            var dxz = new Vector3(pos2.X - kp.X, 0, pos2.Z - kp.Z);
            if (dxz.Length() < 4f && pos2.Y < kp.Y + 3.2f) pos2.Y = kp.Y + 3.2f;
        }
        var look = new Vector3(pose.Look.X, pose.Look.Y, pose.Look.Z);
        (pos2, look) = ReplaySight(pos2, look, sa.Value, so, dt);       // another kart hiding the subject: orbit to a clear angle (RallyView.Sight.cs)
        // shot limits (RallyView.ShotLimit.cs): never over 40 degrees above the kart, never filling the frame with it
        var saPos = new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z); var saAway = -new Vector3(Mathf.Sin(sa.Value.H), 0, -Mathf.Cos(sa.Value.H));
        string slKind = "Replay." + seg.Rig;
        float slMin = seg.Rig == CamRig.Onboard ? 0f : seg.Rig == CamRig.Celebrate ? 4.4f : ShotLimit.MinDistance;       // (the onboard lens is a driver's view, outside the limits)
        pos2 = CapLens(slKind, pos2, saPos, AboveGround, false, saAway, slMin);
        float repFov = FrameFov(pos2, saPos, Mathf.Lerp(pose.Fov, 52f, _repSight.Weight), Mathf.Lerp(WideFrame, 0.22f, _repRigs.CloseWeight(rin)));
        if (AirHold.DefaultFollow < 1f) repFov = Math.Max(repFov, KeepInFrameFov(pos2, _rcPlaced ? _rcLook : look, new Vector3(sa.Value.X, sa.Value.Y + 0.8f, sa.Value.Z)));       // a kart in the air stays in the picture
        if (slMin > 0) repFov = CapFov(slKind, repFov, pos2, look, saPos, sa.Value.H);
        if (!_rcPlaced) { _rcPos = pos2; _rcLook = look; _rcFov = repFov; _rcPlaced = true; }
        else
        {
            _rcPos = pose.PosRate <= 0 || pose.PosRate >= 40 ? pos2 : _rcPos.Lerp(pos2, Mg.Damp(pose.PosRate, dt));
            _rcLook = pose.LookRate >= 40 ? look : _rcLook.Lerp(look, Mg.Damp(Math.Max(pose.LookRate, 3), dt));
            _rcFov = Mathf.Lerp(_rcFov, repFov, Mg.Damp(repFov > _rcFov && sa.Value.S == 2 ? 9 : 4, dt));
        }
        _rcPos = AboveGround(_rcPos);       // the glide between two clear places can still cut through a hill
        _rcPos = CapLens(slKind, _rcPos, saPos, AboveGround, true, saAway, slMin);       // the safety net after the glide and the floor
        if (slMin > 0) _rcFov = CapFov(slKind, _rcFov, _rcPos, _rcLook, saPos, sa.Value.H);
        _cam.Fov = _rcFov;
        _cam.LookAtFromPosition(_rcPos, _rcLook, up);
        // the see-through fade follows the replay lens (BroadcastCamera set it for the live lens earlier this frame: a fir beside the replay
        // camera stayed solid and filled the picture)
        RallyOcclusion.SetCamera(_cam.GlobalPosition, new Vector3(sa.Value.X, sa.Value.Y + 0.8f, sa.Value.Z));
        _hud.CamLabel = I18n.T("mgScenes.hl.cam." + seg.Rig);
        _sky.GlobalPosition = _cam.GlobalPosition;
        if (AirCheck.On) _airCheck.Sample("replay", "HL." + seg.Rig, sa.Value.Id, new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z), sa.Value.S == 2, GroundBelow(sa.Value), _cam, Hud2D.Size, Age);
        HlReplayTags(dt, ev);
        ShotLimitSample("Replay." + seg.Rig, _cam, new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z), sa.Value.H, false, true, seg.Rig == CamRig.Onboard);
        ReplaySightCheck(sa.Value, so);
    }

    private static HlKart ToHlKart(HlKartState s) => new(s.Id, new SNum.Vector3(s.X, s.Y, s.Z), s.H, s.Sp, s.S, s.Pl);

    private float GroundBelow(HlKartState s)
    {
        if (_model is null || s.S != 2) return s.Y;
        var tp = _model.Project(s.X, s.Z);
        return _model.HasGround(tp) ? _model.GroundHeight(tp) : s.Y;
    }

    /// <summary>Name tags over the replay karts: every kart of the clip in range of the replay lens, like the live picture (before, only the
    /// event's actor and other kart had one, so a third kart in the shot, or the one ahead in a tunnel, drove without a name).</summary>
    private void HlReplayTags(double dt, HlEvent ev)
    {
        if (_repTags is null) return;
        var camPos = _cam.GlobalPosition;
        foreach (var s in _repState)
        {
            if (!_byId.TryGetValue(s.Id, out var k)) continue;
            var pos = new Vector3(s.X, s.Y, s.Z);
            bool show = PartyElephant.Game.Rally.RallyTagRule.Shows(s.S, (pos - camPos).Length(), s.Id == ev.Actor || s.Id == ev.Other);
            if (!_repTags.Tags.TryGetValue(s.Id, out var tag))
            {
                if (!show) continue;
                tag = MgNameTag.Create(k.Seat, k.Name, N <= 12 ? 30 : 26, N > 12, marker: TagBadges);
                _repTags.Parent.AddChild(tag);
                _repTags.Tags[s.Id] = tag;
            }
            if (!show) { tag.Visible = false; continue; }
            tag.Follow(_cam, pos + new Vector3(0, TagAnchor, 0), TagLift, dt, 0);       // the same anchor as the live tags (DriveTags)
            tag.SetDimmed(s.S == 5);
        }
        // overlapping tags fold to their badge (host setting labelStyle too, also after a live change); the event's karts keep their names
        DeclutterTags(_repTags.Tags.Values, t => _byId.TryGetValue(ev.Actor, out var a) && a.Seat == t.Slot || _byId.TryGetValue(ev.Other, out var o) && o.Seat == t.Slot);
    }

    // ------------------------------------------------------------------ the reel before the results

    private void HlStartReel(bool force = false)
    {
        if (_ov is null || (!force && (_reelStarted || _reelNoClips))) return;
        if (_rd.Busy) _rd.Skip();
        var reel = _rd.PickReel(3);
        if (reel.Count == 0) { _reelNoClips = true; Log.Info("rally", "reel: no moments to show"); return; }
        HlBuildReplayKarts();
        _rd.Enabled = true;
        _hl.Enabled = false; _hl.Clear();
        _reelStarted = _rd.PlayReel(reel, 3.2);
        Log.Info("rally", $"reel: {string.Join(", ", reel.Select(c => c.Event.Kind + "@" + c.Event.Time.ToString("0.0")))}");
    }

    private void HlReel()
    {
        if (_ov is null || !Ended || _split) return;
        if (!_reelStarted && !_reelNoClips && EndAge > 1.4 && !_rd.Busy) HlStartReel();
    }

    private void HlReelCard(ReplayInfo info, int segIndex)
    {
        if (_ov is null || _rd.Segment is not { } seg) return;
        var ev = seg.Clip.Event;
        var a = Find(ev.Actor);
        int rank = info.ReelCount - segIndex;
        string kindLabel = HlLabel(ev.Kind);
        _ov.ShowCard(I18n.T("mgScenes.hl.reelTop", ("n", rank)), a?.Name ?? "", kindLabel, HlColor(ev.Kind), a?.Seat ?? -1, 3.0, HighlightOverlay.IconOf(ev.Kind));
    }

    // ------------------------------------------------------------------ overlay, inset, tower

    private void HlOverlay(double dt)
    {
        if (_ov is null) return;
        var seg = _rd.Segment;
        bool shown = ReplayShown;
        _ov.Coverage = _rd.Coverage;
        _ov.ReplayOn = shown;
        _ov.ReelMode = _rd.Info is { Reel: true };
        if (shown && seg is not null)
        {
            var ev = seg.Clip.Event;
            _ov.ReplayLabel = _ov.ReelMode ? I18n.T("mgScenes.hl.reel") : I18n.T("mgScenes.hl.replay");
            var a = Find(ev.Actor);
            _ov.ReplayDetail = HlLabel(ev.Kind) + (a is null ? "" : " - " + a.Name);
            _ov.ReplayIcon = HighlightOverlay.IconOf(ev.Kind);
            _ov.ReplaySeat = a?.Seat ?? -1;
            _ov.ReplaySpeed = (float)seg.Speed.At(_rd.ClipTime, ev.Time);
            _ov.ReplayProgress = _rd.Progress;
            _ov.SpeedLines = 0;
            if (_rd.Info is { Reel: false }) { _hot[ev.Actor] = Age + 0.5; if (ev.Other >= 0) _hot[ev.Other] = Age + 0.5; }
        }

        // inset: the live race while a replay plays, or a second action while the leader's shot is on
        bool replayPip = _rd.Busy && _rd.Info is { Reel: false };
        _ov.PipOn = !_dir.Celebrating && (replayPip || (_hl.Pip is not null && !_rd.Busy));   // the winner's celebration has the screen to itself
        if (replayPip) { _ov.PipLabel = I18n.T("mgScenes.hl.live"); _ov.PipColor = Mg.Red; }
        else if (_hl.Pip is { } pp) { _ov.PipLabel = HlLabel(pp.Cause.Kind); _ov.PipColor = HlColor(pp.Cause.Kind); }
        if (_pipVp is not null) _pipVp.RenderTargetUpdateMode = _ov.PipOn || _ov.PipVisible ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        _ov.PipPos = new Vector2(1920 - 24 - _ov.PipSize.X, _hud.ShowMap ? RallyHud.PipTop : 140);

        // speed lines and the lens flare on the subject of the shot
        if (!shown && !_split)
        {
            var t = Find(_dirTargetForFx());
            float sl = t is null ? 0 : Mathf.Clamp((t.Speed - 25f) / 9f, 0, 1) * (t.Boost ? 1f : 0.55f);
            if (_hl.Current is { Rig: CamRig.Rail or CamRig.LongLens or CamRig.LowTight or CamRig.Finish }) sl = 0;
            _ov.SpeedLines = Mathf.Lerp(_ov.SpeedLines, sl, Mg.Damp(4, dt));
        }

        // standings tower
        _hud.Hot.Clear();
        foreach (var (id, until) in _hot) if (until > Age) _hud.Hot.Add(id);
        foreach (int id in _hl.Involved()) _hud.Hot.Add(id);
    }

    private int _dirTargetForFx() => _hl.Current?.Subject ?? _dir.Target;

    // ------------------------------------------------------------------ live camera of the highlight shot

    /// <summary>The main picture's camera for the highlight shot on air; false = nothing to film, the normal director decides.</summary>
    private int _railShot = -1, _railWaited, _liftShot = -1;
    private Vector3 _liftOff;
    private bool _railArmed;
    private const float RailLiveRange = 32f;

    /// <summary>A lens within about 2.5 m of a crowd member, snowman, pole or string of lights rises over it (never filming through spectators).</summary>
    private Vector3 LiftOverProps(Vector3 p)
    {
        if (_scene is null) return p;
        for (int k = 0; k < 3 && _scene.NearSolid(p, 2.5f); k++) p.Y += 1.6f;
        return p;
    }

    /// <summary>The replay and inset lenses keep the live camera's floor (BroadcastCamera): 1.5 m over the terrain (hills, drifts, banks) and
    /// out of the hill over a tunnel; before, a replay rig only kept 1.2 m over the track's lowest point and could film from inside the snow.</summary>
    private Vector3 AboveGround(Vector3 p)
    {
        if (_scene is null) return p;
        p.Y = Math.Max(p.Y, _scene.Terrain.Height(p.X, p.Z) + 1.5f);
        p.Y = Math.Max(p.Y, _scene.MassFloor(p));
        p.Y = Math.Max(p.Y, RoadFloor(p));       // and 1 m over a raised road, a ramp or a banked bend under it (RallyView.Sight.cs)
        return p;
    }

    /// <summary>The least a wide shot zooms in to (<see cref="FrameFov"/>'s measure, a 1.5 m kart; the kart's whole box then fills about a tenth of the frame):
    /// only a kart far away is brought up to it; a close-up asks 0.22.</summary>
    private const float WideFrame = 0.06f;

    /// <summary>Narrows the lens so the subject (a kart about 1.5 m tall) fills at least about 20 % of the frame height, never below 11 degrees.</summary>
    private static float FrameFov(Vector3 cam, Vector3 subject, float fov, float want = 0.25f)
    {
        float d = (subject + Vector3.Up * 0.7f - cam).Length();
        if (d < 1f) return fov;
        float need = Mathf.RadToDeg(2f * MathF.Atan(1.5f / (want * 2f * d)));
        return Math.Clamp(Math.Min(fov, need), Math.Min(11f, fov), fov);
    }

    private bool HlLivePose(double dt, ref Vector3 pos, ref Vector3 look, ref float fov, ref float posRate, ref float lookRate, ref string label, ref bool cut)
    {
        if (_ov is null || _hl.Current is not { } s || !_hlField.TryGetValue(s.Subject, out var sub)) { _hlRigs.Reset(); return false; }
        HlKart? other = s.Other >= 0 && _hlField.TryGetValue(s.Other, out var o) ? o : null;
        // a trackside camera is only live while its subject is within filming range (the picture is the normal director's until the karts arrive, then it cuts)
        bool railCut = false;
        if (s.Rig == CamRig.Rail && s.Rail is { } rl)
        {
            if (_railShot != s.No) { _railShot = s.No; _railArmed = false; }
            float d = new Vector3(sub.Pos.X - rl.Pos.X, sub.Pos.Y - rl.Pos.Y, sub.Pos.Z - rl.Pos.Z).Length();
            if (!_railArmed)
            {
                if (d > RailLiveRange) { _hlRigs.Reset(); return false; }
                _railArmed = true; railCut = true; _railWaited++;
            }
            else if (d > RailLiveRange * 1.7f) { _hlRigs.Reset(); return false; }
        }
        var rin = HlRigIn(s, sub, other, _hl.Now - s.Start);
        // a kart in a tunnel bore is filmed down the bore (the chase), not through the faded hill by a fixed camera outside
        _hlTunnelChase = rin.Rig is CamRig.Rail or CamRig.LowTight or CamRig.LongLens or CamRig.Crane or CamRig.Orbit or CamRig.Heli && InTunnelBore(new Vector3(sub.Pos.X, sub.Pos.Y, sub.Pos.Z));
        if (_hlTunnelChase) rin = rin with { Rig = CamRig.Chase, Other = null };
        // the cut into the shot resets the rig before its first pose (a reset after it let the first frame use the last shot's heading and height,
        // and the second frame jumped)
        bool hlCut = railCut || (_hl.Cut && s.No == _hl.ShotNo && s.Rig != CamRig.Rail);
        if (hlCut) _hlRigs.Reset();
        var pose = _hlRigs.Compute(rin, dt);
        {
            // rising over a prop is eased: toggling a 1.6 m lift frame to frame would be a jolt (and the lift is part of the first frame too: the rail's
            // cut used to place the lens unlifted, and the next frame popped up 1.6 to 4.8 m)
            var raw = new Vector3(pose.Pos.X, pose.Pos.Y, pose.Pos.Z);
            var lifted = LiftOverProps(raw) - raw;
            if (_liftShot != s.No || hlCut) { _liftShot = s.No; _liftOff = lifted; }
            else _liftOff = _liftOff.Lerp(lifted, Mg.Damp(5f, dt));
            pos = raw + _liftOff;
        }
        look = new Vector3(pose.Look.X, pose.Look.Y, pose.Look.Z);
        // a moment that earns a close-up zooms to its kart (within the shot limits); the others stay wide, zooming in only as far as a wide shot
        fov = FrameFov(pos, new Vector3(sub.Pos.X, sub.Pos.Y, sub.Pos.Z), pose.Fov, Mathf.Lerp(WideFrame, 0.22f, _hlRigs.CloseWeight(rin)));
        posRate = pose.PosRate <= 0 ? 40 : pose.PosRate;
        lookRate = pose.LookRate;
        label = I18n.T("mgScenes.hl.cam." + rin.Rig);
        if (hlCut) cut = true;
        return true;
    }

    private RigIn HlRigIn(HlShot s, HlKart sub, HlKart? other, double age) =>
        new(s.Rig, age, sub, other, s.Anchor, s.Fwd0, s.Side, s.Rail?.Pos,
            new SNum.Vector3(_scene!.StartPos.X, _scene.StartPos.Y, _scene.StartPos.Z), new SNum.Vector3(_scene.StartDir.Normalized().X, 0, _scene.StartDir.Normalized().Z), _scene.StartHalf, _scene.GroundY, HlTable.CloseUp(s.Cause.Kind), HlTable.MediumUp(s.Cause.Kind));

    /// <summary>The inset camera: the live broadcast camera while a replay fills the screen, or the second action's own rig.</summary>
    private void HlPipCamera(double dt)
    {
        if (_ov is null || _pipCam is null || !_ov.PipOn) return;
        var up = Vector3.Up;
        if (_rd.Busy && _rd.Info is { Reel: false })
        {
            // the live picture as the broadcast would show it (kept up to date in _cPos/_cLook/_cFov by BroadcastCamera)
            _pipCam.Fov = _cFov;
            _pipCam.LookAtFromPosition(_cEye, _cAim, up);
            if (GuardSubject(_hlWas) is { } pk) ShotLimitSample("Pip.live", _pipCam, pk.Pos, pk.Yaw, SlExempt(_hlWas), false, _hlWas && _hl.Current is { Rig: CamRig.Onboard });
        }
        else if (_hl.Pip is { } p && _hlField.TryGetValue(p.Subject, out var sub))
        {
            HlKart? other = p.Other >= 0 && _hlField.TryGetValue(p.Other, out var o) ? o : null;
            var rin = new RigIn(p.Rig, _hl.Now - p.Start, sub, other, p.Anchor, p.Fwd0, p.Side, p.Rail?.Pos, SNum.Vector3.Zero, SNum.Vector3.UnitZ, 8, _scene?.GroundY ?? 0, HlTable.CloseUp(p.Cause.Kind), HlTable.MediumUp(p.Cause.Kind));
            // the inset always shows the karts of the event: a trackside rig only while its subject is in range, else the chase rig; and it zooms to the framing rule
            var rig = p.Rig;
            if (rig == CamRig.Rail && p.Rail is { } prl && new Vector3(sub.Pos.X - prl.Pos.X, sub.Pos.Y - prl.Pos.Y, sub.Pos.Z - prl.Pos.Z).Length() > RailLiveRange) rig = CamRig.Chase;
            rin = new RigIn(rig, rin.Age, sub, other, p.Anchor, p.Fwd0, p.Side, rig == p.Rig ? p.Rail?.Pos : null, SNum.Vector3.Zero, SNum.Vector3.UnitZ, 8, _scene?.GroundY ?? 0, rin.Close, rin.Medium);
            var pose = _pipRigs.Compute(rin, dt);
            var ppos = AboveGround(new Vector3(pose.Pos.X, Math.Max(pose.Pos.Y, (_scene?.GroundY ?? 0) + 1.2f), pose.Pos.Z));
            if (_scene is not null) ppos.Y = Math.Max(ppos.Y, _scene.MassFloor(ppos, 0.7f));   // never inside a tunnel hill
            var subPos = new Vector3(sub.Pos.X, sub.Pos.Y, sub.Pos.Z);
            float pMin = rig == CamRig.Onboard ? 0f : rig == CamRig.Celebrate ? 4.4f : ShotLimit.MinDistance;
            ppos = CapLens("Pip." + rig, ppos, subPos, AboveGround, true, -new Vector3(sub.Fwd.X, 0, sub.Fwd.Z), pMin);       // shot limits (RallyView.ShotLimit.cs)
            var plook = new Vector3(sub.Pos.X, sub.Pos.Y + 0.8f, sub.Pos.Z).Lerp(new Vector3(pose.Look.X, pose.Look.Y, pose.Look.Z), 0.5f);
            _pipCam.Fov = FrameFov(ppos, subPos, pose.Fov, Mathf.Lerp(WideFrame, 0.22f, _pipRigs.CloseWeight(rin)));
            if (pMin > 0) _pipCam.Fov = CapFov("Pip." + rig, _pipCam.Fov, ppos, plook, subPos, sub.Heading);
            _pipCam.LookAtFromPosition(ppos, plook, up);
            ShotLimitSample("Pip." + rig, _pipCam, new Vector3(sub.Pos.X, sub.Pos.Y, sub.Pos.Z), sub.Heading, false, false, rig == CamRig.Onboard);
        }
    }

    /// <summary>Which side of the action the live camera is on (+1 right of the travel direction), so the next shot keeps it (no jump across the action).</summary>
    private void HlSide()
    {
        var t = Find(_hl.Current?.Subject ?? _dir.Target);
        if (t is null || !_camPlaced) return;
        float side = (_cPos - t.Pos).Dot(Right(t.Fwd));
        if (Mathf.Abs(side) > 1.5f) _hl.LastCamSide = side >= 0 ? 1 : -1;
    }

    /// <summary>A short flare at the event point: only when the camera is looking at it.</summary>
    private void HlFlare(Vector3 world, float strength)
    {
        if (_ov is null || _split || ReplayShown) return;
        if (_cam.IsPositionBehind(world)) return;
        var sp = _cam.UnprojectPosition(world);
        var size = Hud2D.Size;
        if (sp.X < 0 || sp.Y < 0 || sp.X > size.X || sp.Y > size.Y) return;
        _ov.Flare(sp, strength);
    }

    private void HlLogStats()
    {
        if (!_hlStats) return;
        Log.Info("rally", $"hl stats: shots={_statShots} pips={_statPips} replays={_statReplays} skipped={_rd.Skipped} dropped={_rd.Dropped}+{_hl.Dropped} clips={_rd.Clips.Count} buffer={_rd.Buffer.Count} frames ({_rd.Buffer.Newest - _rd.Buffer.Oldest:0.0}s)");
    }
}
