using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Common base of the four minigame scenes: tick clock for interpolation, shared particle system, HUD layer for
/// name tags, intro timer (short camera move under the practice/title card), end-of-game moment, camera shake and
/// a frame-rate log line every few seconds (category "mg") used for the performance checks.
/// </summary>
public abstract partial class MgView : MinigameViewBase
{
    protected readonly MgClock Clock = new(() => Log.Now);
    protected MgParticles Fx = null!;
    /// <summary>Full-rect control on the minigame HUD for tags and 2D effects of this view.</summary>
    protected Control Hud2D = null!;
    /// <summary>Seconds since Begin.</summary>
    protected double Age;
    /// <summary>Length of the intro camera move (seconds).</summary>
    protected float IntroSeconds = 2.4f;
    /// <summary>0 → 1 over the intro (smoothstep).</summary>
    protected float Intro => Mg.Smooth((float)(Age / IntroSeconds));
    /// <summary>Set when the sim's <c>end</c> event arrived; seconds since then in <see cref="EndAge"/>.</summary>
    protected bool Ended;
    protected double EndAge;
    protected int N => Participants.Count;

    private float _shake;
    private double _worst, _sum;
    private int _fpsN;
    private readonly RandomNumberGenerator _rng = new();

    protected sealed override void OnBegin()
    {
        Hud2D = new Control { Name = "MgHud", MouseFilter = Control.MouseFilterEnum.Ignore };
        Hud2D.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Hud.AddChild(Hud2D);
        Fx = new MgParticles(ParticleCapacity);
        Log.Info("mg", $"{Info.Id}: building scene for {N} players (practice={Practice})");
        double t0 = Log.Now;
        Build();
        Log.Info("mg", $"{Info.Id}: scene built in {(Log.Now - t0) * 1000:0} ms");
    }

    protected virtual int ParticleCapacity => 1024;

    protected sealed override void OnFrame(System.Text.Json.JsonElement frame)
    {
        // MinigameHost replays GameClient.LastFrame when a view starts. When the same minigame runs twice in a row (a new
        // game after the podium) that is the PREVIOUS run's final frame, with its "end" event: it would end the new
        // round before it starts. No round ends within its first half second, so such a frame is dropped.
        if (Age < 0.5 && HasEndEvent(frame))
        {
            Log.Info("mg", $"{Info.Id}: dropped a stale final frame of the previous run");
            return;
        }
        OnSimFrame(frame);
    }

    /// <summary>A frame of this run's sim (the <c>data</c> of a <c>frame</c> message).</summary>
    protected abstract void OnSimFrame(System.Text.Json.JsonElement frame);

    private static bool HasEndEvent(System.Text.Json.JsonElement frame)
    {
        if (frame.ValueKind != System.Text.Json.JsonValueKind.Object || !frame.TryGetProperty("ev", out var ev) || ev.ValueKind != System.Text.Json.JsonValueKind.Array) return false;
        foreach (var e in ev.EnumerateArray())
            if (e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty("k", out var k) && k.ValueEquals("end")) return true;
        return false;
    }

    private int[]? _seats;
    /// <summary>Stable seat 0..35 of a participant (PlayerView.Slot: the same colour, marker and number as in the lobby and on
    /// the phone). <paramref name="index"/> is the participant index (= order of the per-player lists in frames, split cell).
    /// Falls back to the index when the server does not send distinct slots.</summary>
    protected int Seat(int index)
    {
        if (_seats is null)
        {
            _seats = new int[N];
            var seen = new HashSet<int>();
            bool ok = true;
            for (int i = 0; i < N; i++) { _seats[i] = Participants[i].Slot; ok &= _seats[i] is >= 0 and < 36 && seen.Add(_seats[i]); }
            if (!ok) for (int i = 0; i < N; i++) _seats[i] = i;
        }
        return index >= 0 && index < _seats.Length ? _seats[index] : Math.Max(0, index);
    }

    /// <summary>Build the scene (Participants are known). Add <see cref="Fx"/> to the 3D world you render.</summary>
    protected abstract void Build();
    /// <summary>Per display frame: interpolate and draw.</summary>
    protected abstract void Draw(double dt);

    // ---- practice window: while the practice screen's panels are up, the whole view (3D + its 2D HUD) is fitted into
    // the free space between them (MinigameHost.PracticeRect, same aspect as the screen), so nothing is hidden.
    // Split-screen views live in Hud2D (their grid shrinks with it); shared-screen views name the camera that films
    // the arena (SharedCamera), which is mirrored into a SubViewport placed at that rect, over an opaque backdrop.

    /// <summary>Shared-screen views: the camera filming the arena (mirrored into the practice window). Null: split screen.</summary>
    protected virtual Camera3D? SharedCamera => null;

    /// <summary>The camera to project 3D points onto the HUD with: the practice mirror while it films, else SharedCamera.</summary>
    protected Camera3D ScreenCam => _pvCam is { } m && IsInstanceValid(m) ? m : SharedCamera!;

    private Rect2? _viewRect;
    private SubViewportContainer? _pvBox;
    private Camera3D? _pvCam;
    private ColorRect? _pvBack;

    private void UpdateViewRect()
    {
        Rect2? want = Practice ? MinigameHost.PracticeRect : null;
        if (want != _viewRect)
        {
            _viewRect = want;
            LayoutViewRect();
        }
        if (_pvCam is not null && SharedCamera is { } c && IsInstanceValid(c))
        {
            _pvCam.GlobalTransform = c.GlobalTransform;
            _pvCam.Near = c.Near; _pvCam.Far = c.Far;
            // same horizontal view as the full screen when the window is narrower (the arena keeps its sides), else the
            // same vertical view: nothing the full-screen camera frames is cut off
            var full = GetViewport().GetVisibleRect().Size;
            float screenAspect = full.Y > 0 ? full.X / full.Y : 16f / 9f, winAspect = _viewRect is { } vr && vr.Size.Y > 0 ? vr.Size.X / vr.Size.Y : screenAspect;
            if (winAspect < screenAspect)
            {
                _pvCam.KeepAspect = Camera3D.KeepAspectEnum.Width;
                _pvCam.Fov = Mathf.RadToDeg(2 * Mathf.Atan(Mathf.Tan(Mathf.DegToRad(c.Fov) / 2) * screenAspect));
            }
            else { _pvCam.KeepAspect = Camera3D.KeepAspectEnum.Height; _pvCam.Fov = c.Fov; }
            _pvCam.Environment = c.Environment; _pvCam.Attributes = c.Attributes;
        }
    }

    private void LayoutViewRect()
    {
        var hud = (Control)Hud2D.GetParent();
        if (_viewRect is not { } r)
        {
            Hud2D.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _pvBox?.QueueFree(); _pvBox = null; _pvCam = null;
            _pvBack?.QueueFree(); _pvBack = null;
            if (SharedCamera is { } c0 && IsInstanceValid(c0)) { c0.CullMask = 0xFFFFF; if (c0.HasMeta("practice_mirror")) c0.RemoveMeta("practice_mirror"); }
            return;
        }
        Hud2D.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        Hud2D.Position = r.Position;
        Hud2D.Size = r.Size;
        if (SharedCamera is not { } c) return;
        if (_pvBox is null)
        {
            _pvBack = new ColorRect { Name = "PracticeBack", Color = new Color("2A1F3D"), MouseFilter = Control.MouseFilterEnum.Ignore };
            _pvBack.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            hud.AddChild(_pvBack);
            hud.MoveChild(_pvBack, 0);
            _pvBox = new SubViewportContainer { Name = "PracticeWindow", Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
            var vp = new SubViewport { Msaa3D = GetViewport().Msaa3D, ScreenSpaceAA = GetViewport().ScreenSpaceAA };   // shares the main 3D world
            _pvCam = new Camera3D { Name = "PracticeCam", Current = true };
            vp.AddChild(_pvCam);
            _pvBox.AddChild(vp);
            hud.AddChild(_pvBox);
            hud.MoveChild(_pvBox, 1);
            c.CullMask = 0;   // the full-screen render is hidden behind the backdrop anyway
            c.SetMeta("practice_mirror", _pvCam);   // name tags project through the mirror (MgNameTag.Follow)
        }
        _pvBox.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        _pvBox.Position = r.Position;
        _pvBox.Size = r.Size;
    }

    public override void _Process(double delta)
    {
        if (Hud2D is null) return;
        UpdateViewRect();
        Age += delta;
        if (Ended) EndAge += delta;
        _shake = Mathf.Max(0, _shake - (float)delta * 5f);
        try { Draw(delta); }
        catch (Exception e)
        {
            if (_fpsN % 120 == 0) Log.Error("mg", $"{Info.Id}: draw failed", e);
        }
        if (_overPending && !Ended)
        {
            // after one Draw, so the states of the final frame are applied before the winners are picked
            _overPending = false;
            try { GameOver(_overIds); } catch (Exception e) { Log.Error("mg", $"{Info.Id}: game over failed", e); }
        }
        EndShotStep();
        PerfStep(delta);
    }

    // ---- frame-rate log ("mg" perf line every 4 s of wall-clock time) and frame spikes (> 250 ms between two frames)
    private ulong _wallLast, _wallStart;
    private double _wallWorst;
    private long _pipeDrawLast = -1, _pipeAllLast = -1;
    private bool _measureOn;

    private static long Pipe(Performance.Monitor m) => (long)Performance.GetMonitor(m);
    private static long PipeAll() => Pipe(Performance.Monitor.PipelineCompilationsCanvas) + Pipe(Performance.Monitor.PipelineCompilationsMesh)
        + Pipe(Performance.Monitor.PipelineCompilationsSurface) + Pipe(Performance.Monitor.PipelineCompilationsDraw) + Pipe(Performance.Monitor.PipelineCompilationsSpecialization);

    private void PerfStep(double delta)
    {
        ulong now = Time.GetTicksUsec();
        var vp = GetViewport().GetViewportRid();
        if (!_measureOn) { _measureOn = true; RenderingServer.ViewportSetMeasureRenderTime(vp, true); }
        long pipeDraw = Pipe(Performance.Monitor.PipelineCompilationsDraw), pipeAll = PipeAll();
        if (_wallLast == 0) { _wallLast = _wallStart = now; _pipeDrawLast = pipeDraw; _pipeAllLast = pipeAll; return; }
        double wall = (now - _wallLast) / 1e6;
        _wallLast = now;
        if (wall > _wallWorst) _wallWorst = wall;
        if (wall > 0.25)
            Log.Info("mg", $"{Info.Id} frame spike: {wall * 1000:0} ms at age {Age:0.0}s (delta {delta * 1000:0} ms), pipelines compiled draw-time {pipeDraw - _pipeDrawLast} / all {pipeAll - _pipeAllLast} since last perf line");
        _sum += delta; _fpsN++;
        if (delta > _worst) _worst = delta;
        double span = (now - _wallStart) / 1e6;
        if (span >= 4)
        {
            Log.Info("mg", $"{Info.Id} perf: n={N} fps={Engine.GetFramesPerSecond():0} avg={_sum / _fpsN * 1000:0.0}ms worst={_worst * 1000:0.0}ms " +
                $"draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} prims={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0} fx={Fx.Alive} " +
                $"wall={span:0.0}s frames={_fpsN} wallWorst={_wallWorst * 1000:0}ms process={Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0}ms " +
                $"rcpu={RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp):0.0}ms gpu={RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp):0.0}ms pipelines draw={pipeDraw - _pipeDrawLast} all={pipeAll - _pipeAllLast}");
            _wallStart = now; _sum = 0; _fpsN = 0; _worst = 0; _wallWorst = 0;
            _pipeDrawLast = pipeDraw; _pipeAllLast = pipeAll;
        }
    }

    // Test hook: --mg-end-shot=DIR saves "<id>_end_<n>.png" 2 s after the end event WITHOUT the phase/overlay screens
    // (they are hidden for three frames), so the winner moment can be inspected by itself.
    private int _endShot;
    private readonly List<CanvasLayer> _hidden = new();

    private void EndShotStep()
    {
        if (!Ended || _endShot < 0) return;
        string? dir = Args.Value("mg-end-shot");
        if (dir is null) { _endShot = -1; return; }
        if (_endShot == 0 && EndAge < 2.0) return;
        _endShot++;
        if (_endShot == 1)
        {
            foreach (var n in ScreenRouter.Instance.GetChildren())
                if (n is CanvasLayer { Visible: true, Layer: >= 10 } cl) { cl.Visible = false; _hidden.Add(cl); }
        }
        else if (_endShot == 4) Screenshot.Instance.SaveTo(System.IO.Path.Combine(dir, $"{Info.Id}_end_{N}.png"));
        else if (_endShot == 5)
        {
            foreach (var cl in _hidden) if (IsInstanceValid(cl)) cl.Visible = true;
            _hidden.Clear();
            _endShot = -1;
        }
    }

    /// <summary>Marks the game as over (call when the <c>end</c> event arrives); returns true the first time.</summary>
    protected bool MarkEnded()
    {
        if (Ended) return false;
        Ended = true;
        EndAge = 0;
        return true;
    }

    /// <summary>Small camera shake (DESIGN §8: big hits only); amount 0..1.</summary>
    protected void Shake(float amount) => _shake = Mathf.Max(_shake, Mathf.Clamp(amount, 0, 1));

    /// <summary>Shake offset in camera-local units for a camera at <paramref name="distance"/> (≈ 6 px at 1080p).</summary>
    protected Vector3 ShakeOffset(float distance, float fovDeg)
    {
        if (_shake <= 0.001f) return Vector3.Zero;
        float unitPerPx = 2f * distance * Mathf.Tan(Mathf.DegToRad(fovDeg) / 2) / 1080f;
        float a = _shake * _shake * 7f * unitPerPx;
        return new Vector3(_rng.RandfRange(-a, a), _rng.RandfRange(-a, a), 0);
    }

    /// <summary>Host setting <c>labelStyle</c>: the floating labels above avatars and karts show the name alone (the default),
    /// whole and never folded; false = badge + name, folding to the badge where they overlap (<see cref="DeclutterTags"/>).</summary>
    protected bool NameOnlyTags => Session?.Settings?.LabelStyle != LabelStyle.Badge;

    /// <summary>Whether the floating tags carry the numbered badge beside the name: only with <c>labelStyle</c> = badge, except in games
    /// whose minimap shows the same badges (Jingle Rally), where the badge is how a player finds a kart on the map.</summary>
    protected virtual bool TagBadges => !NameOnlyTags;

    /// <summary>The name tag above a player (the name alone, or numbered badge + name with <c>labelStyle</c> = badge, even
    /// for 36 players; crowded scenes get compact tags; <see cref="DeclutterTags"/> keeps them in the current style).</summary>
    protected MgNameTag AddTag(int slot, int playerId, bool pips = false)
    {
        float size = N <= 12 ? 32 : 28;      // art review: 32 px names in shared-camera games, 28 px with a crowd
        var tag = MgNameTag.Create(slot, NameOf(playerId), size, N > 12, marker: !NameOnlyTags);
        if (pips) tag.SetPips(3);
        Hud2D.AddChild(tag);
        return tag;
    }

    /// <summary>
    /// Name tags of a shared-camera scene overlap when players bunch up. Tags are walked nearest first (lowest on
    /// screen): one whose full rectangle comes within the exclusion margin (12 px) of a rectangle already kept
    /// collapses to its numbered badge (the number is never hidden); it grows back when the room is free again.
    /// Players for whom <paramref name="keepFull"/> is true (winners) are never collapsed.
    /// With <c>labelStyle</c> = name (<see cref="NameOnlyTags"/>, the default) nothing collapses: every tag is the name
    /// alone, overlapping tags simply overlap and the nearest is drawn on top. Also applies a live change of the setting.
    /// </summary>
    protected void DeclutterTags(IEnumerable<MgNameTag> tags, Func<MgNameTag, bool>? keepFull = null)
    {
        bool nameOnly = NameOnlyTags, badges = TagBadges;
        _declutter.Clear();
        foreach (var t in tags)
        {
            t.SetMarker(badges);
            if (nameOnly) t.SetCollapsed(false);   // badges kept for the minimap (Rally) but folding only with labelStyle = badge
            if (t.Visible) _declutter.Add(t);
        }
        _declutter.Sort((x, y) => y.Anchor.Y.CompareTo(x.Anchor.Y));
        if (nameOnly) { StackNearestOnTop(_declutter); return; }
        _declutterKept.Clear();
        const float Margin = 6;
        foreach (var t in _declutter)
        {
            var full = t.FullRect.Grow(Margin);
            // a collapsed tag grows back only with room to spare, so a tag at the edge of a clash does not flicker
            // between the two (each flip restarts the shrink animation, leaving a half-width pill on screen)
            var test = t.Collapsed ? t.FullRect.Grow(Margin + 10) : full;
            bool clash = false;
            foreach (var k in _declutterKept) if (k.Intersects(test)) { clash = true; break; }
            bool collapse = clash && !(keepFull?.Invoke(t) ?? false);
            t.SetCollapsed(collapse);
            _declutterKept.Add(collapse ? t.BadgeRect.Grow(Margin) : full);
        }
    }
    private readonly List<MgNameTag> _declutter = new();
    private readonly List<Rect2> _declutterKept = new();

    /// <summary>Draw order of overlapping name-only tags: <paramref name="nearestFirst"/> (sorted nearest first) is
    /// re-ordered among the sibling positions the tags already hold, farthest first, so the nearest is drawn last (on
    /// top). Other children of the HUD (banners, toasts placed above the tags) keep their places. No moves when in order.</summary>
    private void StackNearestOnTop(List<MgNameTag> nearestFirst)
    {
        if (nearestFirst.Count < 2) return;
        var parent = nearestFirst[0].GetParent();
        if (parent is null) return;
        _stack.Clear();
        for (int i = nearestFirst.Count - 1; i >= 0; i--) if (nearestFirst[i].GetParent() == parent) _stack.Add(nearestFirst[i]);
        _slots.Clear();
        foreach (var t in _stack) _slots.Add(t.GetIndex());
        _slots.Sort();
        for (int i = 0; i < _stack.Count; i++)
        {
            var want = _stack[i];
            var here = parent.GetChild(_slots[i]);
            if (here == want) continue;
            // swap the two (each MoveChild shifts the nodes between; the pair of moves leaves them where they were)
            int a = _slots[i], b = want.GetIndex();
            parent.MoveChild(want, a);
            parent.MoveChild(here, b);
        }
    }
    private readonly List<MgNameTag> _stack = new();
    private readonly List<int> _slots = new();

    /// <summary>Winner reveal: confetti and sparkles stay out of a 240 x 240 px square (<paramref name="halfPx"/> = 120 design px
    /// each way) centred on every winner, seen through <paramref name="cam"/> (art review item 4).</summary>
    protected void KeepClear(Camera3D cam, IEnumerable<Vector3> centres, float halfPx = 120)
    {
        int n = 0;
        foreach (var c in centres)
        {
            if (n >= Fx.Clear.Length) break;
            float dist = (c - cam.GlobalPosition).Length();
            float r = halfPx * 2 * dist * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2) / 1080f;
            Fx.Clear[n++] = new Vector4(c.X, c.Y, c.Z, r);
        }
        Fx.ClearCount = n;
    }

    protected sealed override void OnSession(SessionView session)
    {
        // The server sends the round's last frame (final: true, with "end" and the last eliminations) just before the
        // round-results session; the views call RequestGameOver() on "end". This is the fallback when that frame was
        // missed, and it supplies the placements (place 1) either way.
        if (!Practice && !Ended && session.Phase == Phase.RoundResults)
        {
            var ids = new HashSet<int>();
            if (session.LastResults is { } r) foreach (var p in r.Placements) if (p.Place == 1) ids.Add(p.PlayerId);
            Log.Info("mg", $"{Info.Id}: round over, first place: {string.Join(",", ids)}");
            RequestGameOver(ids.Count > 0 ? ids : null);
        }
    }

    /// <summary>Ends the game after the next Draw (so the newest frame's states are on screen first).</summary>
    protected void RequestGameOver(HashSet<int>? winnerIds = null)
    {
        if (Ended) return;
        _overPending = true;
        if (winnerIds is not null) _overIds = winnerIds;
    }
    private bool _overPending;
    private HashSet<int>? _overIds;

    /// <summary>The game is over. <paramref name="winnerIds"/> = players on place 1 when known (from the round results),
    /// null when only the sim's <c>end</c> event was seen (then take whoever is still in the last frame). Call
    /// <see cref="MarkEnded"/> first and return when it is false.</summary>
    protected abstract void GameOver(HashSet<int>? winnerIds);

    protected sealed override void OnEnd()
    {
        try { Finish(); } catch (Exception e) { Log.Error("mg", $"{Info.Id}: end failed", e); }
    }

    protected virtual void Finish() { }

    /// <summary>Snow drifting through a box around <paramref name="center"/> (emits a few flakes per frame).</summary>
    protected void Snowfall(double dt, Vector3 center, Vector3 half, float perSecond, float size = 0.12f, float fall = 1.2f)
    {
        _snowAcc += perSecond * (float)dt;
        while (_snowAcc >= 1)
        {
            _snowAcc -= 1;
            var p = center + new Vector3(Fx.Rand(-half.X, half.X), half.Y, Fx.Rand(-half.Z, half.Z));
            Fx.Emit(MgParticles.Shape.Dot, p, new Vector3(Fx.Rand(-0.3f, 0.3f), -fall * Fx.Rand(0.7f, 1.3f), Fx.Rand(-0.2f, 0.2f)),
                Colors.White, 2 * half.Y / fall, size * Fx.Rand(0.6f, 1.2f), size * 0.8f, 0, 0, 0, 0.85f);
        }
    }
    private float _snowAcc;
}
