using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Commentary;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Pop;
using PartyElephant.Game.Minigames.Shared;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Jingle Pop's side of the TV highlight layer (docs/BROADCAST_HIGHLIGHTS.md), built like Rally's: sim events become <see cref="HlEvent"/>s through
/// <see cref="PopHighlightMap"/>, the event director's rigs film them over the shot director, the kart states (with balloons and flags packed into
/// <c>Aux</c>/<c>Dt</c>) go into the replay buffer, and instant replays and the end reel are drawn with their own <see cref="PopKartRig"/> copies on
/// 3D layer 4 (the world is layer 1, the live karts layer 2). The inset camera always sees the live layer.
/// Split screen has no highlight shots, replays or inset (same decision as Rally).
/// </summary>
public partial class PopView
{
    private readonly HighlightDirector _hl = new() { MinShotSeconds = 2.8, UrgentMinShotSeconds = 1.5, RestSeconds = 8.0, ShotScale = 0.75, BarBase = 44, BarPerShot = 12, BarMax = 80 };       // the arena is mostly seen wide between the pops
    private HlShot? _hlLastShot;
    private readonly ReplayDirector _rd = new(20);
    // a live close-up (or medium shot, nearer the wide framing in the small arena) holds 0.6 s, then the picture opens up to the wide framing (a replay is built round its peak and keeps it)
    private readonly CamRigs _pipRigs = new() { CloseHold = 0.6, MediumPeak = 0.3f }, _repRigs = new(), _hlRigs = new() { CloseHold = 0.6, MediumPeak = 0.3f };
    private PopTrackLayer? _repTracks;
    private Vector3 _rcPosV, _rcLookV; private float _repSy;
    private HighlightOverlay? _ov;
    private SubViewport? _pipVp;
    private Viewport.Msaa MainMsaa => GetViewport()?.Msaa3D ?? (Viewport.Msaa)(int)ProjectSettings.GetSetting("rendering/anti_aliasing/quality/msaa_3d");   // no viewport while the pipeline warm-up builds this view off the tree
    private Camera3D? _pipCam;
    private RailSet? _rails;
    private readonly Dictionary<int, HlKart> _hlField = new();
    private HlKartState[] _frameBuf = [], _repState = [];
    private readonly Dictionary<int, PopKartRig> _repRig = new();
    private PopFx? _repFx;
    private TagLayer? _repTags;
    private float _repBad;
    private bool _repFb;
    private bool _hlOn, _hlSceneReady, _reelStarted, _reelNoClips, _repPrime, _hlWas;
    private int _seenShot, _seenSeg = -1, _pipShotNo, _hlLastSubject = -2;
    private double _simNow;
    private Vector3 _rcPos, _rcLook, _repFwd0;
    private float _rcFov = 55;
    private bool _rcPlaced;
    private readonly Dictionary<int, double> _hot = new();
    private readonly List<(double At, string Kind)> _forced = new();
    private readonly List<(double At, string Name)> _shotsAt = new(), _relShots = new();
    private double _reelAt = -1;
    private bool _hlStats;
    private int _statShots, _statReplays, _statPips;

    private bool ReplayShown => _ov is not null && _rd.ShowingReplay && _rd.Segment is not null;

    // ------------------------------------------------------------------ build

    private static IEnumerable<(double At, string Name)> ParseAt(string? arg)
    {
        foreach (var part in (arg ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('@');
            if (kv.Length == 2 && double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double at)) yield return (at, kv[0].ToLowerInvariant());
        }
    }

    private void HlBuild()
    {
        if (Args.Has("hl-off")) return;
        if (!_split)
        {
            _ov = new HighlightOverlay { ZIndex = 30 };
            Hud2D.AddChild(_ov);
            _pipVp = new SubViewport
            {
                Name = "PipViewport", Size = new Vector2I(448, 252), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = MainMsaa,   // the main view's sample count: the same pipelines, none compiled for the inset when it first shows
                AudioListenerEnable3D = false, HandleInputLocally = false, GuiDisableInput = true, OwnWorld3D = false,
            };
            _pipCam = new Camera3D { Name = "PipCam", Fov = 55, Near = 0.4f, Far = 900, CullMask = PopLayers.World | PopLayers.Live, Current = true };
            _scene.ApplyTo(_pipCam);
            _pipVp.AddChild(_pipCam);
            AddChild(_pipVp);
            _ov.PipView = _pipVp;
            _repTags = new TagLayer { Parent = Hud2D, Cam = _cam };
            _rd.Started += OnReplayStarted;
            _rd.Peak += OnReplayPeak;
            _rd.Ended += OnReplayEnded;
            Log.Info("pop", "highlight layer on (event director, replay buffer 20 s, inset, reel)");
        }
        foreach (var x in ParseAt(Args.Value("hl-force"))) _forced.Add(x);
        foreach (var x in ParseAt(Args.Value("hl-shots"))) _shotsAt.Add(x);
        foreach (var x in ParseAt(Args.Value("hl-rshots"))) _relShots.Add(x);
        if (Args.Seconds("hl-reel-at") is { } ra) _reelAt = ra;
        _hlStats = Args.Has("hl-stats");
    }

    /// <summary>Called once the karts exist: the trackside cameras (the arena's camera spots) and the replay buffer.</summary>
    private void HlSceneReady()
    {
        if (_hlSceneReady || _ov is null) return;
        _hlSceneReady = true;
        _rails = new RailSet(_scene.CameraSpots.Select(ToNum).ToList());
        if (_scene.Tree is { } tree && !PopArenaScene.TreeLegacy)
        {
            // a trackside spot on the far side of the centre tree is never picked: tested from where the shot really puts the camera (the highlight
            // post-processing pulls it to within 9.5 m of the kart along the same line)
            _rails.Blocked = (spot, kart) =>
            {
                var chest = kart + new SNum.Vector3(0, 1.2f, 0);
                var d = spot - chest; float len = d.Length();
                var cam = len > 9.5f ? chest + d / len * 9.5f : spot;
                return tree.Penetration(cam, chest) > -1.0f;
            };
        }
        _hl.Rails = _rails;
        _frameBuf = new HlKartState[_list.Count];
        _repState = new HlKartState[_list.Count];
        Log.Info("pop", $"highlights: {_rails.Rails.Count} arena camera rails, buffer {_list.Count} karts");
    }

    // ------------------------------------------------------------------ recording and events

    private static int PackFlags(PopKart r) =>
        (r.Dt & 15) | (r.Iv != 0 ? 16 : 0) | (r.Sh != 0 ? 32 : 0) | (r.Mi != 0 ? 64 : 0) | (r.Ho != 0 ? 128 : 0) | (r.Rm != 0 ? 256 : 0) | ((r.Or & 7) << 9);

    /// <summary>Every accepted sim frame goes into the ring buffer.</summary>
    private void HlRecord(PopFrame f)
    {
        if (_ov is null || !_hlSceneReady || f.K.Length != _frameBuf.Length) return;
        _simNow = f.T / 60.0;
        for (int i = 0; i < f.K.Length; i++)
        {
            var r = f.K[i];
            float rel = GroundedState(r.S) ? (LegacySnow ? _scene.ReliefAt(r.X, r.Z) : _scene.RideOffset(r.X, r.Z, r.Y)) : 0;
            _frameBuf[i] = new HlKartState
            {
                Id = r.Id, X = r.X, Y = r.Y + rel, Z = r.Z, H = r.H, Pt = (_byId.TryGetValue(r.Id, out var hk0) ? hk0.CamYaw : r.H), Sp = r.Sp, Sl = 0, S = r.S, Dt = PackFlags(r), Bo = r.Bo, Car = r.Car, Gh = r.Gh, Pl = r.Pl, Aux = r.B,
            };
        }
        _rd.Record(_simNow, _frameBuf);
    }

    private void HlPush(HlEvent ev, bool live, bool replay)
    {
        if (!_hlOn || _ov is null) return;
        int p = HlTable.Priority(ev);
        bool a = live && _hl.Push(ev, _hlField);
        bool b = replay && _rd.Offer(ev, p);
        if (_hlStats && (a || b)) Log.Info("pop", $"hl event {ev.Kind} actor={ev.Actor} other={ev.Other} prio={p} live={a} replay={b} t={ev.Time:0.00}");
        if (a || b) { _hot[ev.Actor] = Age + 3.2; if (ev.Other >= 0) _hot[ev.Other] = Age + 3.2; }
    }

    private void HlOnEvent(FrameEvent e, PopFrame f, K? k, K? q)
    {
        if (_ov is null || !_hlOn || k is null) return;
        var pev = new PopEv(e.K, (int)(e.V ?? 0), e.P, e.Q ?? -1, ToNum(k.Pos), Math.Max(0, k.Balloons), k.Place, f.Al);
        if (PopHighlightMap.Map(pev, _simNow) is { } ev) HlPush(ev, true, true);
    }

    /// <summary>Test hook: <c>--hl-force=pop@20,steal@30,itemhit@40</c> fires an event at that many seconds into the view (docs/ARCHITECTURE.md).</summary>
    private void HlForced()
    {
        while (_forced.Count > 0 && Age >= _forced[0].At)
        {
            var (_, kind) = _forced[0];
            _forced.RemoveAt(0);
            var live = _list.Where(x => x.Has && x.State is 0 or 1 or 2 && x.Balloons > 0).OrderBy(x => x.Place).ToList();
            if (live.Count < 2) continue;
            var a = live[0];
            var b = live.Where(x => x.Id != a.Id).OrderBy(x => (x.Pos - a.Pos).Length()).First();
            var pos = ToNum(a.Pos);
            HlKind? hk = kind switch
            {
                "pop" => HlKind.BalloonPop, "elim" => HlKind.Elimination, "steal" => HlKind.Steal, "itemuse" => HlKind.ItemUse, "itemhit" => HlKind.ItemHit,
                "bighit" => HlKind.BigHit, "fall" => HlKind.Fall, _ => null,
            };
            if (hk is null) { Log.Warn("pop", $"--hl-force: unknown kind '{kind}'"); continue; }
            float val = hk switch { HlKind.BigHit => 14, HlKind.ItemHit => 14, HlKind.BalloonPop => 1, _ => 2 };
            bool needsOther = hk is HlKind.Steal or HlKind.ItemHit or HlKind.BalloonPop or HlKind.Elimination or HlKind.BigHit;
            Log.Info("test", $"--hl-force: {kind} at {Age:0.0}s, {a.Name}");
            HlPush(new HlEvent(hk.Value, _simNow, a.Id, needsOther ? b.Id : -1, pos, val, a.Place), true, true);
        }
        while (_shotsAt.Count > 0 && Age >= _shotsAt[0].At) TakeShot(_shotsAt[0].Name, true);
        if (_reelAt >= 0 && Age >= _reelAt)
        {
            _reelAt = -1;
            Log.Info("test", "--hl-reel-at: starting the reel");
            HlStartReel(force: true);
        }
    }

    private string ShotPath(string name)
    {
        string dir = Args.Value("hl-shot-dir") ?? Args.Value("pop-shot-dir") ?? @"C:\source\PartyElephant\.local\screens\pop_tv";
        System.IO.Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, $"{name}_{N}p_{(I18n.Language == I18n.En ? "en" : "zh")}.png");
    }

    private void TakeShot(string name, bool fromList)
    {
        if (fromList) _shotsAt.RemoveAt(0);
        string path = ShotPath(name);
        Log.Info("test", "screenshot: " + path);
        Screenshot.Instance.SaveTo(path);
    }

    // ---- screenshot hooks: --pop-snap=name@S (timed), --pop-event-snap=pop,steal,... (1.2 s after the first such event), --pop-snap-max=N
    private readonly List<(double At, string Name)> _snaps = new();
    private readonly Dictionary<string, double> _eventSnaps = new();
    private bool _snapsParsed;

    private void SnapHooks()
    {
        if (!_snapsParsed)
        {
            _snapsParsed = true;
            foreach (var x in ParseAt(Args.Value("pop-snap"))) _snaps.Add(x);
            foreach (var kind in (Args.Value("pop-event-snap") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) _eventSnaps[kind] = -1;
        }
        HlForced();
        _snaps.Sort((a, b) => a.At.CompareTo(b.At));
        while (_snaps.Count > 0 && Age >= _snaps[0].At) { var s = _snaps[0]; _snaps.RemoveAt(0); TakeShot(s.Name, false); }
        foreach (var kind in _eventSnaps.Keys.ToList())
        {
            double at = _eventSnaps[kind];
            if (at > 0 && Age >= at) { _eventSnaps[kind] = double.PositiveInfinity; TakeShot("ev_" + kind, false); }
        }
    }

    private void PopEventSnap(string kind)
    {
        if (_eventSnaps.TryGetValue(kind, out double at) && at < 0) _eventSnaps[kind] = Age + (kind == "end" ? 0.35 : 1.2);
    }

    // ------------------------------------------------------------------ every frame

    private static HlKart ToHl(K k) => new(k.Id, ToNum(k.CamPos), k.CamYaw, k.Speed, k.State, k.Place);

    /// <summary>Before the cameras: decides what is on air (live highlight shot, replay, inset) and updates the overlay.</summary>
    private void HlUpdate(double dt, PopFrame f, bool started)
    {
        if (_ov is null || !_hlSceneReady) return;
        _hlOn = !Practice && !_split && started && !Ended && f.Tm > 4f && !Args.Has("hl-off") && !_dir.Celebrating;       // the winner's celebration shot is not interrupted
        _hl.Enabled = _hlOn; _rd.Enabled = _hlOn;
        if (Ended && !_reelStarted && _rd.Busy) _rd.Skip();   // the winner shot comes first; the reel follows after 1.4 s
        foreach (var k in _list) if (k.Has) _hlField[k.Id] = ToHl(k);

        _hl.Hold = Age - _lastCutAt < 1.05 || _rd.Busy;     // no two cuts within a second: a highlight (or replay) waits for the one before
        _hl.Update(dt, _hlField);
        bool shotLive = _hl.Current is { } cs && cs.Priority >= 70;
        bool calm = Age - _lastCutAt > 1.05;
        _rd.Update(dt, _simNow, _hlOn && !shotLive && calm && !_hl.Cut && !_hlWas && _dir.Alive > 2 && !ItFeaturing);   // a replay starts only once the highlight shot on air (and its latch) is over and a second has passed
        _hl.Hold = false;

        if (_hl.Current is { } cur && cur.No != _seenShot) { _seenShot = cur.No; _statShots++; HlAnnounce(cur.Cause, bug: true, lowerThird: true); }
        if (_hl.Pip is { } pip && _pipShotNo != (int)(pip.Start * 100) + 1) { _pipShotNo = (int)(pip.Start * 100) + 1; _statPips++; _ov.ShowBug(HlLabel(pip.Cause.Kind), HlColor(pip.Cause.Kind), Find(pip.Subject)?.Seat ?? -1, 2.6, HighlightOverlay.IconOf(pip.Cause.Kind)); }

        HlReel();
        HlOverlay(dt);
        HlSide();
    }

    private string HlLabel(HlKind k) => I18n.T("mgScenes.hl.kind." + k);

    private static Color HlColor(HlKind k) => k switch
    {
        HlKind.BigHit or HlKind.Fall or HlKind.ItemHit or HlKind.Elimination => Mg.Red,
        HlKind.BalloonPop => Mg.Tangerine,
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
            case HlKind.Elimination: title = I18n.T("mgScenes.hl.out", ("a", a.Name)); sub = b?.Name; break;
            case HlKind.Steal: title = I18n.T("mgScenes.hl.steal", ("a", a.Name)); sub = b?.Name; break;
            case HlKind.BalloonPop: title = I18n.T("mgScenes.pop.popLoses", ("a", a.Name), ("b", b?.Name ?? "")); break;
        }
        // the badge belongs to the player the headline is about: the one who lost the balloon, for a pop
        if (title is not null) _ov.ShowLowerThird(title, sub ?? "", col, ev.Kind == HlKind.BalloonPop && b is not null ? b.Seat : a.Seat, icon: HighlightOverlay.IconOf(ev.Kind));
    }

    // ------------------------------------------------------------------ the replay on screen

    private string ReviewOf(HlKind k) => HlTable.Of(k).Review;

    private void OnReplayStarted(ReplayInfo info)
    {
        _statReplays++;
        foreach (var x in _relShots) _shotsAt.Add((Age + x.At, x.Name));
        _relShots.Clear();
        _shotsAt.Sort((a, b) => a.At.CompareTo(b.At));
        _seenSeg = -1;
        HlBuildReplayLayer();
        string? review = info.Reel ? null : ReviewOf(info.Event.Kind);
        BroadcastController.Instance?.ReplayStarted(review, info.Event.Actor);
        Log.Info("pop", $"replay {(info.Reel ? "reel" : "start")}: {info.Event.Kind} actor={info.Event.Actor} prio={info.Priority} two angles={info.TwoAngles}");
    }

    private void OnReplayPeak(ReplayInfo info)
    {
        float sig = Math.Clamp(HlTable.Priority(info.Event) / 100f, 0.3f, 1f);
        BroadcastController.Instance?.ReplayPeak(sig);
    }

    private void OnReplayEnded(ReplayInfo info)
    {
        BroadcastController.Instance?.ReplayEnded();
        HideReplayKarts();
    }

    private void HlBuildReplayLayer()
    {
        if (_repFx is not null) return;
        _repFx = new PopFx(PopLayers.Replay) { Name = "PopFxReplay" };
        _world.AddChild(_repFx);
        _repTracks = new PopTrackLayer(PopLayers.Replay) { Name = "PopTracksReplay" };
        _world.AddChild(_repTracks);
    }

    /// <summary>Replay kart copies are built on demand: the actor and the other first, the rest two per frame while the clip plays.</summary>
    private PopKartRig? RepRig(int id, bool force)
    {
        if (_repRig.TryGetValue(id, out var r)) return r;
        if (!force || !_byId.TryGetValue(id, out var k)) return null;
        var p = Participants.FirstOrDefault(x => x.Id == id);
        if (p is null) return null;
        r = new PopKartRig(id, k.Seat, k.Name, p.AvatarId, k.Car, PopLayers.Replay, _world, paint: k.Paint) { Fx = _repFx, Tracks = _repTracks, Ground = DrawnGround };
        r.BalloonLost += (pos, col, idx) => { if (!_repPrime) _repFx?.Burst(pos, col, false); };
        r.Root.Visible = false;
        _repRig[id] = r;
        return r;
    }

    private void HideReplayKarts()
    {
        foreach (var r in _repRig.Values) r.Root.Visible = false;
        if (_repTags is not null) foreach (var t in _repTags.Tags.Values) t.Visible = false;
        _cam.CullMask = PopLayers.World | PopLayers.Live;
    }

    private void PoseReplayKarts(HlKartState[] states, double dt, double ct, bool prime, int actor, int other)
    {
        _repPrime = prime;
        int built = 0;
        foreach (var s in states)
        {
            bool must = s.Id == actor || s.Id == other;
            var rig = RepRig(s.Id, must || built < 2);
            if (rig is null) continue;
            if (!_repRig.ContainsKey(s.Id)) continue;
            var pos = new Vector3(s.X, s.Y, s.Z);
            var fwd = new Vector3(Mathf.Sin(s.H), 0, -Mathf.Cos(s.H));
            var vel = fwd * s.Sp;
            float pitch = s.S == 2 ? 0 : PitchAt(new Vector3(s.X, s.Y, s.Z), fwd);
            var pose = new PopKartPose
            {
                Id = s.Id, State = s.S, Balloons = (int)Mathf.Round(s.Aux), Car = s.Car, Tier = s.Dt & 15, Orbit = (s.Dt >> 9) & 7,
                Pos = pos, Vel = vel, Yaw = s.H, Pitch = pitch, Roll = 0, Speed = s.Sp,
                Invuln = (s.Dt & 16) != 0, Shield = (s.Dt & 32) != 0, Mirror = (s.Dt & 64) != 0, Holly = (s.Dt & 128) != 0, Ram = (s.Dt & 256) != 0,
                Boost = s.Bo != 0, Ghost = s.Gh != 0,
            };
            rig.GroundY = s.Y;
            if (!prime) { rig.Surface = SurfaceAt(pos, s.S, out bool rhd, out bool rmv); rig.Hard = rhd; rig.Moving = rmv; }
            rig.Apply(pose, dt, ct + 1000, 20, s.S != 6 && !prime);
            rig.Root.Visible = s.S != 6 && !prime;
            built++;
        }
        _repPrime = false;
    }

    /// <summary>Poses the replay karts at the clip time of the segment on screen and the main camera around them.</summary>
    private void HlReplayCamera(double dt)
    {
        var seg = _rd.Segment;
        if (_ov is null || seg is null || !ReplayShown)
        {
            if (_ov is not null) _cam.CullMask = PopLayers.World | PopLayers.Live;
            return;
        }
        _cam.CullMask = PopLayers.World | PopLayers.Replay;
        var clip = seg.Clip;
        if (_repState.Length != clip.Frames[0].K.Length) _repState = new HlKartState[clip.Frames[0].K.Length];
        double ct = _rd.ClipTime;
        var ev = clip.Event;
        int actor = ev.Actor;

        bool segCut = false;
        if (_rd.SegmentIndex != _seenSeg || _repFwd0 == Vector3.Zero)
        {
            _seenSeg = _rd.SegmentIndex; segCut = true;
            _repRigs.Reset();
            _repHold.Reset(); _repHoldO.Reset();
            _repTracks?.Reset();
            _rcPlaced = false;
            _repBad = 0; _repFb = false;
            var tmp = new HlKartState[_repState.Length];
            clip.Sample(ev.Time, tmp);
            foreach (var s in tmp) if (s.Id == actor) _repFwd0 = new Vector3(Mathf.Sin(s.Pt), 0, -Mathf.Cos(s.Pt));
            // prime the copies at the start of the clip so a balloon that is already gone does not burst again
            clip.Sample(ct, tmp);
            PoseReplayKarts(tmp, dt, ct, true, actor, ev.Other);
            if (_ov is not null && _rd.Info is { Reel: true } ri) HlReelCard(ri, _rd.SegmentIndex);
            if (_seenSeg > 0) _cutFlash = 1;
        }
        clip.Sample(ct, _repState);
        PoseReplayKarts(_repState, dt, ct, false, actor, ev.Other);

        HlKartState? sa = null, so = null;
        foreach (var s in _repState) { if (s.Id == actor) sa = s; if (s.Id == ev.Other) so = s; }
        if (sa is null) return;
        SetOnAir(new Vector3(sa.Value.X, sa.Value.Y + 1.2f, sa.Value.Z), so is { } so1 ? new Vector3(so1.X, so1.Y + 1.2f, so1.Z) : null, "Replay");
        float holdY = _repHold.Step(sa.Value.Id, sa.Value.Y, sa.Value.S == 2, float.NaN, dt);       // the angle frames the take-off height, not the kart in the air (AirHold)
        if (seg.Rig is CamRig.Rail or CamRig.LowTight or CamRig.LongLens or CamRig.Crane or CamRig.Finish) holdY = 0.5f * (holdY + sa.Value.Y);       // a fixed rig holds its aim half as low
        var sub = ToHlKart(sa.Value with { Y = holdY });
        HlKart? other = so is { } os ? ToHlKart(os with { Y = _repHoldO.Step(os.Id, os.Y, os.S == 2, float.NaN, dt) }) : null;
        var rin = new RigIn(seg.Rig, _rd.SegmentReal, sub, other, ev.Pos, new SNum.Vector3(_repFwd0.X, _repFwd0.Y, _repFwd0.Z), seg.Side, null,
            ev.Pos, new SNum.Vector3(0, 0, -1), 8, _scene.HeightAt(sa.Value.X, sa.Value.Z), HlTable.CloseUp(ev.Kind), HlTable.MediumUp(ev.Kind));
        var pose2 = _repRigs.Compute(rin, dt);
        _repSy = !_rcPlaced ? holdY : _repSy + (holdY - _repSy) * (NoStab ? 1f : (1f - MathF.Exp(-(float)dt * 3.2f)));
        var subjPt = new Vector3(sa.Value.X, _repSy + 1.2f, sa.Value.Z);
        ProbeSubject(new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z), sa.Value.H, "Replay");
        var look = ClampLook(new Vector3(pose2.Look.X, pose2.Look.Y, pose2.Look.Z), subjPt, 3.2f);
        var pos2 = LimitElevation(LimitMin(LimitDist(new Vector3(pose2.Pos.X, pose2.Pos.Y, pose2.Pos.Z), subjPt, rin.Close ? 10f : 18f), subjPt, 5.2f), subjPt, 38);       // a wide angle keeps its distance
        var repKarts = _repState.Where(s => s.S < 6).Select(s => new Vector3(s.X, s.Y, s.Z)).ToList();
        pos2 = GuardMount(_repMount, HashCode.Combine(_rd.SegmentIndex, actor), pos2, new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z), 1.9f, dt, SubjectHidden, repKarts, out bool rsw, out _, 180f, so is { } so2 ? new[] { new Vector3(so2.X, so2.Y + 1.2f, so2.Z) } : null);
        if (rsw) { NoteCut("replay-mount-switch"); _rcPlaced = false; _cutFlash = Math.Max(_cutFlash, 0.45f); _visBadSince = -1; }
        if (_repFb)
        {
            var afw = new Vector3(Mathf.Sin(sa.Value.Pt), 0, -Mathf.Cos(sa.Value.Pt));
            pos2 = subjPt - afw * 7.5f + Vector3.Up * 2.4f; look = subjPt + afw * 3f;
            pos2 = KeepInGlobe(pos2);
        }
        else pos2 = KeepInGlobe(pos2);
        (pos2, look) = ReplaySight(pos2, look, sa.Value, so, dt);       // another kart hiding the subject: orbit to a clear angle (PopView.Sight.cs)

        float rfov = Mathf.Lerp(pose2.Fov, 52f, _repSight.Weight);       // a kart in the air stays in the picture (the angle frames its take-off height)
        if (sa.Value.Y - holdY > 0.3f && AirHold.DefaultFollow < 1f) rfov = Math.Max(rfov, FrameKeep.Fov(pos2, look, new Vector3(sa.Value.X, sa.Value.Y + 0.8f, sa.Value.Z)));
        bool rcPlacedBefore = _rcPlaced;
        if (!_rcPlaced) { _rcPos = pos2; _rcLook = look; _rcFov = rfov; _rcPlaced = true; }
        else
        {
            _rcPos = pose2.PosRate <= 0 || pose2.PosRate >= 40 ? pos2 : _rcPos.Lerp(pos2, Mg.Damp(pose2.PosRate, dt));
            _rcLook = pose2.LookRate >= 40 ? look : _rcLook.Lerp(look, Mg.Damp(Math.Max(pose2.LookRate, 3), dt));
            _rcFov = Mathf.Lerp(_rcFov, rfov, Mg.Damp(rfov > _rcFov && sa.Value.S == 2 ? 9 : 4, dt));
        }

        if (_hlStats && _rd.Info is { } dbg) Log.Info("pop", $"replay cam rig={seg.Rig} actor=({sa.Value.X:0.0},{sa.Value.Y:0.0},{sa.Value.Z:0.0}) cam=({_rcPos.X:0.0},{_rcPos.Y:0.0},{_rcPos.Z:0.0}) dist={(_rcPos - subjPt).Length():0.0} fov={_rcFov:0}");
        { var sp0 = _pitchPrev; var sy0 = _camYPrev; _pitchPrev = _repPitch; _camYPrev = _repCamY; if (!NoStab) StabiliseVertical(ref _rcPos, ref _rcLook, !rcPlacedBefore || segCut, dt); _repPitch = _pitchPrev; _repCamY = _camYPrev; _pitchPrev = sp0; _camYPrev = sy0; }   // the replay camera pitches at most 25 deg/s too
        _cam.Fov = _rcFov;
        _rcPos = _scene.KeepOutOfTree(_rcPos);
        _rcPos.Y = Mathf.Max(_rcPos.Y, LensFloor(_rcPos));       // never under the ground (PopView.Sight.cs)
        {
            // shot limits (PopView.ShotLimit.cs): never over 40 degrees above the kart, never filling the frame with it
            var saPos = new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z);
            _rcPos = CapLens("Replay." + seg.Rig, _rcPos, saPos, true);
            _rcFov = CapFov("Replay." + seg.Rig, _rcFov, _rcPos, _rcLook, saPos, sa.Value.H);
            _cam.Fov = _rcFov;
        }
        _cam.LookAtFromPosition(_rcPos, _rcLook, Vector3.Up);
        ShotLimitSample("Replay." + seg.Rig, _cam, new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z), sa.Value.H, true);
        if (segCut && _jKind == "Replay") NoteCut("replay-segment"); else if (!rcPlacedBefore && _jKind == "Replay") NoteCut("replay-reposition");
        JitterSample("Replay", dt, !rcPlacedBefore || segCut || _cutFlash > 0.95f);
        FlushCuts("Replay");
        if (!_repFb)
        {
            if (SubjectVisible(new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z))) _repBad = 0;
            else _repBad += (float)dt;   // a blocked view in a replay is not a reason to cut: the occluder fades
        }
        _hud.CamLabel = I18n.T("mgScenes.hl.cam." + seg.Rig);
        if (AirCheck.On) _airCheck.Sample("replay", "HL." + seg.Rig, sa.Value.Id, new Vector3(sa.Value.X, sa.Value.Y, sa.Value.Z), sa.Value.S == 2, _scene.HeightAt(sa.Value.X, sa.Value.Z), _cam, Hud2D.Size, Age);
        HlReplayTags(dt, ev);
        ReplaySightCheck(sa.Value, so);
    }

    private readonly AirHold _repHold = new(), _repHoldO = new();

    private static HlKart ToHlKart(HlKartState s) => new(s.Id, new SNum.Vector3(s.X, s.Y, s.Z), s.Pt, s.Sp, s.S, s.Pl);

    private void HlReplayTags(double dt, HlEvent ev)
    {
        if (_repTags is null) return;
        foreach (int id in new[] { ev.Actor, ev.Other })
        {
            if (id < 0 || !_byId.TryGetValue(id, out var k)) continue;
            HlKartState? st = null;
            foreach (var s in _repState) if (s.Id == id) st = s;
            if (st is null) continue;
            if (!_repTags.Tags.TryGetValue(id, out var tag))
            {
                tag = MgNameTag.Create(k.Seat, k.Name, N <= 12 ? 30 : 26, N > 12, marker: TagBadges);
                _repTags.Parent.AddChild(tag);
                _repTags.Tags[id] = tag;
            }
            tag.Visible = true;
            tag.SetMarker(TagBadges);
            tag.Follow(_cam, new Vector3(st.Value.X, st.Value.Y + TagAnchor, st.Value.Z), TagLift, dt, 0);
            if (InHudPanel(tag)) tag.Visible = false;
        }
    }

    // ------------------------------------------------------------------ the reel before the results

    private void HlStartReel(bool force = false)
    {
        if (_ov is null || (!force && (_reelStarted || _reelNoClips))) return;
        if (_rd.Busy) _rd.Skip();
        var reel = _rd.PickReel(3);
        if (reel.Count == 0) { _reelNoClips = true; Log.Info("pop", "reel: no moments to show"); return; }
        HlBuildReplayLayer();
        _rd.Enabled = true;
        _hl.Enabled = false; _hl.Clear();
        _reelStarted = _rd.PlayReel(reel, 3.2);
        Log.Info("pop", $"reel: {string.Join(", ", reel.Select(c => c.Event.Kind + "@" + c.Event.Time.ToString("0.0")))}");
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
        _ov.ShowCard(I18n.T("mgScenes.hl.reelTop", ("n", rank)), a?.Name ?? "", HlLabel(ev.Kind), HlColor(ev.Kind), a?.Seat ?? -1, 3.0, HighlightOverlay.IconOf(ev.Kind));
    }

    // ------------------------------------------------------------------ overlay, inset

    private void HlOverlay(double dt)
    {
        if (_ov is null) return;
        var seg = _rd.Segment;
        bool shown = ReplayShown;
        _ov.Coverage = _rd.Coverage;
        _ov.StampRight = 780;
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
        bool replayPip = _rd.Busy && _rd.Info is { Reel: false };
        _ov.PipOn = !_dir.Celebrating && (replayPip || (_hl.Pip is not null && !_rd.Busy));   // the winner's celebration has the screen to itself
        if (replayPip) { _ov.PipLabel = I18n.T("mgScenes.hl.live"); _ov.PipColor = Mg.Red; }
        else if (_hl.Pip is { } pp) { _ov.PipLabel = HlLabel(pp.Cause.Kind); _ov.PipColor = HlColor(pp.Cause.Kind); }
        if (_pipVp is not null) _pipVp.RenderTargetUpdateMode = _ov.PipOn || _ov.PipVisible ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        _ov.PipPos = new Vector2(1920 - 24 - _ov.PipSize.X, _hud.ShowMap ? PopHud.PipTop : 140);
        if (!shown) _ov.SpeedLines = Mathf.Lerp(_ov.SpeedLines, 0, Mg.Damp(4, dt));
    }

    // ------------------------------------------------------------------ live camera of the highlight shot

    /// <summary>The main picture's camera for the highlight shot on air; false = nothing to film, the normal director decides.</summary>
    private bool HlLivePose(double dt, ref Vector3 pos, ref Vector3 look, ref float fov, ref float posRate, ref float lookRate, ref string label, ref bool cut)
    {
        // a shot that just ended stays on air for up to 1.4 s (its last moment) in case the next highlight follows at once: no flash of the normal director in between
        if (_hl.Current is { } curShot) _hlLastShot = curShot;
        var shotOnAir = _hl.Current ?? (_hlLastShot is { } ls && _hl.Now - ls.End < 1.4 ? ls : null);
        if (_ov is null || shotOnAir is not { } s || !_hlField.TryGetValue(s.Subject, out var sub)) { _hlRigs.Reset(); return false; }
        HlKart? other = s.Other >= 0 && _hlField.TryGetValue(s.Other, out var o) ? o : null;
        var rin = new RigIn(s.Rig, Math.Min(_hl.Now, s.End) - s.Start, sub, other, s.Anchor, s.Fwd0, s.Side, s.Rail?.Pos, s.Anchor, new SNum.Vector3(0, 0, -1), 8, _scene.HeightAt(sub.Pos.X, sub.Pos.Z), HlTable.CloseUp(s.Cause.Kind), HlTable.MediumUp(s.Cause.Kind));
        var pose = _hlRigs.Compute(rin, dt);
        pos = new Vector3(pose.Pos.X, pose.Pos.Y, pose.Pos.Z);
        look = new Vector3(pose.Look.X, pose.Look.Y, pose.Look.Z);
        // the arena is small: a highlight's wide phase (and most of a medium one) opens the lens to 68 degrees, so the kart is a tenth of the picture
        fov = Math.Max(pose.Fov, Mathf.Lerp(68f, pose.Fov, _hlRigs.CloseWeight(rin)));
        posRate = pose.PosRate <= 0 ? 40 : pose.PosRate;
        lookRate = pose.LookRate;
        label = I18n.T("mgScenes.hl.cam." + s.Rig);
        if (_hl.Cut && s.No == _hl.ShotNo) { cut = true; NoteCut($"highlight-shot:{s.Rig}"); _hlRigs.Reset(); }
        return true;
    }

    /// <summary>The inset camera: the live broadcast camera while a replay fills the screen, or the second action's own rig.</summary>
    private void HlPipCamera(double dt)
    {
        if (_ov is null || _pipCam is null || !_ov.PipOn) return;
        var up = Vector3.Up;
        if (_rd.Busy && _rd.Info is { Reel: false })
        {
            _pipCam.Fov = _cFov;
            _pipCam.LookAtFromPosition(_cPos, _cLook, up);
            if (Find(_slLiveKart) is { Has: true } pk) ShotLimitSample("Pip.live", _pipCam, pk.Pos, pk.Yaw, false);
        }
        else if (_hl.Pip is { } p && _hlField.TryGetValue(p.Subject, out var sub))
        {
            HlKart? other = p.Other >= 0 && _hlField.TryGetValue(p.Other, out var o) ? o : null;
            var rin = new RigIn(p.Rig, _hl.Now - p.Start, sub, other, p.Anchor, p.Fwd0, p.Side, p.Rail?.Pos, p.Anchor, new SNum.Vector3(0, 0, -1), 8, _scene.HeightAt(sub.Pos.X, sub.Pos.Z), HlTable.CloseUp(p.Cause.Kind), HlTable.MediumUp(p.Cause.Kind));
            var pose = _pipRigs.Compute(rin, dt);
            var cp = ClearCamera(new Vector3(pose.Pos.X, pose.Pos.Y, pose.Pos.Z), new Vector3(sub.Pos.X, sub.Pos.Y + 1.2f, sub.Pos.Z));
            var subPos = new Vector3(sub.Pos.X, sub.Pos.Y, sub.Pos.Z);
            var pp = CapLens("Pip." + p.Rig, LensUp(_scene.KeepOutOfTree(KeepInGlobe(cp))), subPos, true);       // shot limits (PopView.ShotLimit.cs)
            var pl = (subPos + Vector3.Up * 1.0f).Lerp(new Vector3(pose.Look.X, pose.Look.Y, pose.Look.Z), 0.5f);       // half way to the kart (as Rally's inset): a look far ahead left the kart at the edge of the small frame
            _pipCam.Fov = CapFov("Pip." + p.Rig, pose.Fov, pp, pl, subPos, sub.Heading);
            _pipCam.LookAtFromPosition(pp, pl, up);
            ShotLimitSample("Pip." + p.Rig, _pipCam, new Vector3(sub.Pos.X, sub.Pos.Y, sub.Pos.Z), sub.Heading, false);
        }
    }

    /// <summary>Which side of the action the live camera is on, so the next shot keeps it (no jump across the action).</summary>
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
}
