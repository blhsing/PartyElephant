using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game;

/// <summary>
/// Pipeline warm-up. The first run of a new build (or after a driver update) stuttered in the first minigame for seconds while the GPU
/// driver built its pipelines from scratch. While the TV sits in the lobby this builds every minigame scene once, out of sight, and renders a
/// few frames of it, so the shaders land in Godot's shader cache and the pipelines in the Vulkan pipeline cache (Godot's
/// <c>user://vulkan/pipelines.*.cache</c> and the driver's own) before anyone plays.
/// <list type="bullet">
/// <item>Scenes, one at a time: Sizzle, Glide, Trapdoor, Bumper, Rally (Santa's Workshop by day and by night, Toyland), Pop (all six car
/// looks, Santa's flyover early). The real view (<see cref="ScreenRegistry.CreateMinigameView"/>) is built on a worker thread outside the
/// tree (a minigame build takes up to 3 s and would freeze the lobby), with its HUD redirected (<see cref="MinigameViewBase.HudOverride"/>);
/// then it goes into a hidden <see cref="SubViewport"/> with its own world and the main view's MSAA, screen-space AA, 3D scaling mode and
/// shadow atlas (the pipeline variants depend on those), waits there unrendered while Godot compiles the surfaces' pipelines in the
/// background, and finally renders while a local copy of the minigame's simulation (Core, bot inputs, practice mode) feeds it frames,
/// so karts, items, particles and the flyover show up too.</item>
/// <item>The view runs as in a game (its children too: the flyover, effects, probes; leaving them out left Pop with stalls), between two
/// <see cref="WarmupQuietGate"/>s that open and close <see cref="AudioService.Quiet"/> around it in the processing order; frames are applied
/// inside the same scope. So it never plays a sound, changes the music or talks to the broadcast hosts.</item>
/// <item>The lobby stays smooth: a frame of the hidden view is skipped after a lobby frame slower than 22 ms, and there is a pause
/// between scenes. A game start aborts at once (<see cref="Suspend"/>, called by <see cref="MinigameHost"/>); back in the lobby the
/// unfinished scenes run later.</item>
/// <item>Marker <c>&lt;data&gt;\pipeline_warmup.json</c>: the key (game version, build stamp, GPU, driver version, renderer, MSAA, 3D
/// scaling) and the scenes done for it. A new build or a driver update changes the key, so it runs again.</item>
/// <item><c>--warmup</c> runs it at once (no server, no lobby) and quits; <c>--warmup-force</c> ignores the marker; <c>--no-warmup</c>
/// switches the lobby warm-up off. Harness runs (<c>--autoplay</c>, <c>--shot</c>) skip it unless <c>--warmup-lobby</c>.</item>
/// </list>
/// Log category "warmup": progress per scene with the pipelines compiled, the lobby's frame rate and worst frame meanwhile.
/// </summary>
public partial class PipelineWarmup : Node
{
    public static PipelineWarmup? Instance { get; private set; }

    /// <summary><c>--warmup</c>: warm everything now and quit (no server).</summary>
    public static bool CliMode => Args.Has("warmup");

    private sealed record Job(string Key, string GameId, Func<IMinigame> Sim, int Frames);

    private enum Stage { Idle, Building, Settling, Rendering, Gap, Done }

    private const int Players = 8;
    private const double StartDelay = 4, GapSeconds = 0.6, SlowFrame = 0.022, MaxRenderSeconds = 90;

    private readonly List<Job> _jobs = new();
    private readonly HashSet<string> _done = new();
    private string _key = "";
    private Stage _stage = Stage.Idle;
    private int _next;
    private double _stageAt, _lobbySince = -1;
    private bool _enabled, _announced;

    // the job in flight
    private Job? _job;
    private Task<Built?>? _task;
    private Built? _built;
    private SubViewport? _vp;
    private long _pipeAt, _pipeStable;
    private int _settleFrames, _stableFrames, _rendered, _skipped;
    private ulong _lastTick;
    private double _worst, _frameSum;
    private int _frameN;
    private readonly Random _rng = new(4242);
    private double _jobStart;

    // totals
    private long _pipeTotal;
    private double _runStart = -1;
    private int _framesTotal;
    private double _worstTotal, _sumTotal;

    private sealed class Built
    {
        public required IMinigame Sim;
        public required Node View;
        public required Control Hud;
        public required List<MinigamePlayer> Players;
        public required double BuildMs;
        public bool Abandoned;
    }

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public override void _Ready()
    {
        bool harness = Args.Autoplay || Args.Has("shot") || Args.Has("shot-dir");
        _enabled = CliMode || (!Args.Has("no-warmup") && (!harness || Args.Has("warmup-lobby")));
        if (!_enabled) { Log.Info("warmup", "lobby pipeline warm-up off (" + (Args.Has("no-warmup") ? "--no-warmup" : "harness run") + ")"); return; }
        _key = MarkerKey();
        LoadMarker();
        _jobs.AddRange(Jobs());
        int left = _jobs.Count(j => !_done.Contains(j.Key));
        if (left == 0 && !Args.Has("warmup-force"))
        {
            Log.Info("warmup", $"pipelines already warm for this build, GPU and driver ({_key})");
            _stage = Stage.Done;
            if (CliMode) Callable.From(() => App.Instance.Quit()).CallDeferred();
            return;
        }
        if (Args.Has("warmup-force")) _done.Clear();
        Log.Info("warmup", $"{_jobs.Count(j => !_done.Contains(j.Key))} of {_jobs.Count} scenes to warm for {_key}" + (CliMode ? " (--warmup: now, then quit)" : " (in the lobby)"));
    }

    // ------------------------------------------------------------------ jobs

    private static IEnumerable<Job> Jobs()
    {
        // car looks: every car once (players 1..8 cycle through the six)
        Dictionary<int, string> Cars() => Enumerable.Range(1, Players).ToDictionary(id => id, id => RallyCars.All[(id - 1) % RallyCars.All.Count].Id);
        yield return new Job("sizzle", "sizzle", () => MinigameRegistry.Create("sizzle"), 120);
        yield return new Job("glide", "glide", () => MinigameRegistry.Create("glide"), 120);
        yield return new Job("trapdoor", "trapdoor", () => MinigameRegistry.Create("trapdoor"), 120);
        yield return new Job("bumper", "bumper", () => MinigameRegistry.Create("bumper"), 120);
        yield return new Job("rally", "rally", () => new JingleRally { Options = new RallyOptions { TrackId = RallyTracks.DefaultId, Cars = Cars() } }, 200);
        yield return new Job("rally-night", "rally", () => new JingleRally { Options = new RallyOptions { TrackId = RallyTracks.DefaultId, Night = true, Cars = Cars() } }, 150);
        yield return new Job("rally-toyland", "rally", () => new JingleRally { Options = new RallyOptions { TrackId = RallyTracks.ToylandId, Cars = Cars() } }, 150);
        yield return new Job("pop", "pop", () => new JinglePop { Options = new PopOptions { Cars = Cars(), SantaAt = [0.5f] } }, 300);
    }

    // ------------------------------------------------------------------ marker

    private static string DataRoot => Path.GetDirectoryName(Log.Dir) is { Length: > 0 } d ? d
        : Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "PartyElephant");

    private static string MarkerPath => Path.Combine(DataRoot, "pipeline_warmup.json");

    /// <summary>What decides whether the caches still hold the pipelines: the build (version and a stamp of the .pck, or of the C#
    /// assembly in a dev run), the GPU and its driver version, the renderer and the settings that select pipeline variants.</summary>
    private static string MarkerKey()
    {
        string build;
        string exeDir = Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        string pck = Path.Combine(exeDir, Path.GetFileNameWithoutExtension(OS.GetExecutablePath()) + ".pck");
        if (!OS.HasFeature("editor") && File.Exists(pck))
        {
            var fi = new FileInfo(pck);
            build = $"pck {fi.Length}@{fi.LastWriteTimeUtc:yyyyMMddHHmmss}";
        }
        else build = "dev " + typeof(PipelineWarmup).Assembly.ManifestModule.ModuleVersionId.ToString("N")[..12];
        string[] drv = OS.GetVideoAdapterDriverInfo();
        string driver = drv.Length >= 2 ? drv[1] : drv.Length == 1 ? drv[0] : "?";
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        return $"v{ProjectSettings.GetSetting("application/config/version")} {build} | {RenderingServer.GetVideoAdapterName()} | driver {driver} | " +
               $"{RenderingServer.GetCurrentRenderingDriverName()}/{RenderingServer.GetCurrentRenderingMethod()} engine {Engine.GetVersionInfo()["string"]} | " +
               $"msaa {root.Msaa3D} ssaa {root.ScreenSpaceAA}";
    }

    private void LoadMarker()
    {
        try
        {
            if (!File.Exists(MarkerPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(MarkerPath));
            var r = doc.RootElement;
            if (!r.TryGetProperty("key", out var k) || k.GetString() != _key)
            {
                Log.Info("warmup", $"marker is for another build, GPU or driver ({(r.TryGetProperty("key", out var o) ? o.GetString() : "?")}): warming again");
                return;
            }
            if (r.TryGetProperty("done", out var d) && d.ValueKind == JsonValueKind.Array)
                foreach (var x in d.EnumerateArray()) if (x.GetString() is { } s) _done.Add(s);
        }
        catch (Exception e) { Log.Warn("warmup", "marker unreadable: " + e.Message); }
    }

    private void SaveMarker()
    {
        try
        {
            Directory.CreateDirectory(DataRoot);
            bool complete = _jobs.All(j => _done.Contains(j.Key));
            var o = new { key = _key, done = _jobs.Where(j => _done.Contains(j.Key)).Select(j => j.Key).ToArray(), complete, at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
            File.WriteAllText(MarkerPath, JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Log.Warn("warmup", "cannot write the marker: " + e.Message); }
    }

    // ------------------------------------------------------------------ control

    /// <summary>True while a warm-up scene is being built or rendered.</summary>
    public bool Busy => _stage is Stage.Building or Stage.Settling or Stage.Rendering;

    /// <summary>
    /// Stops the scene in flight at once (a game is starting): a hidden view is ended and freed; a build on the worker thread is waited
    /// for (it shares the minigames' static caches with the real build that follows) and then dropped. The scene runs again later.
    /// </summary>
    public void Suspend(string why)
    {
        if (!Busy) return;
        Log.Info("warmup", $"paused ({why}) during {_job?.Key} {_stage}");
        if (_stage == Stage.Building && _task is { } t)
        {
            double t0 = Log.Now;
            // the worker may wait for the rendering server's command queue, which this (main) thread flushes
            while (!t.Wait(5)) RenderingServer.ForceSync();
            if ((Log.Now - t0) > 0.05) Log.Info("warmup", $"waited {(Log.Now - t0) * 1000:0} ms for the build on the worker thread");
            DropBuilt(t.Result);
            _task = null;
        }
        else Unmount();
        _stage = Stage.Idle;
        _lobbySince = -1;
    }

    private bool LobbyNow()
    {
        if (CliMode) return true;
        var s = GameClient.Instance?.Session;
        return s is { Phase: Phase.Lobby } && GameClient.Instance!.IsConnected && !App.Instance.Quitting;
    }

    public override void _Process(double delta)
    {
        if (!_enabled || _stage == Stage.Done) return;
        WarmupQuietGate.Reset();   // a quiet scope left open by a gate that did not run (the gates bracket the hidden view after this node)
        ulong now = Time.GetTicksUsec();
        double wall = _lastTick == 0 ? 0 : (now - _lastTick) / 1e6;
        _lastTick = now;
        bool lobby = LobbyNow();
        if (!lobby)
        {
            if (Busy) Suspend("left the lobby");
            _lobbySince = -1;
            return;
        }
        if (_lobbySince < 0) _lobbySince = Log.Now;
        if (Busy || _stage == Stage.Gap) { _frameN++; _frameSum += wall; if (wall > _worst) _worst = wall; }

        switch (_stage)
        {
            case Stage.Idle:
            case Stage.Gap:
                if (_stage == Stage.Gap && Log.Now - _stageAt < GapSeconds) return;
                if (!CliMode && Log.Now - _lobbySince < StartDelay) return;
                StartNext();
                break;
            case Stage.Building:
                if (_task is not { IsCompleted: true } t) return;
                _task = null;
                _built = t.Result;
                if (_built is null) { Finish(false); return; }
                Mount();
                break;
            case Stage.Settling:
                Settle();
                break;
            case Stage.Rendering:
                Render(delta, wall);
                break;
        }
    }

    private void StartNext()
    {
        while (_next < _jobs.Count && Settled(_jobs[_next])) _next++;
        if (_next >= _jobs.Count)
        {
            // past the end (scenes of earlier runs are done): start over at the first unfinished one if any is left
            _next = 0;
            while (_next < _jobs.Count && Settled(_jobs[_next])) _next++;
            if (_next >= _jobs.Count) { AllDone(); return; }
        }
        _job = _jobs[_next];
        if (_runStart < 0) _runStart = Log.Now;
        if (!_announced) { _announced = true; PrepareShared(); }
        _jobStart = Log.Now;
        _frameN = 0; _frameSum = 0; _worst = 0;
        _pipeAt = PipeAll();
        var job = _job;
        var session = FakeSession(job.GameId, GameClient.Instance?.Session?.Settings);
        _stage = Stage.Building;
        _stageAt = Log.Now;
        Log.Info("warmup", $"{job.Key}: building on a worker thread");
        _task = Task.Run(() => BuildOffTree(job, session));
    }

    /// <summary>Lazy shared data the lobby uses too, initialised here on the main thread before any worker touches it.</summary>
    private static void PrepareShared()
    {
        try { _ = PartyElephant.Game.Characters.AvatarFaces.Ids; _ = PartyElephant.Game.Characters.AvatarFaces.SharedTexture; }
        catch (Exception e) { Log.Warn("warmup", "avatar data: " + e.Message); }
    }

    private static SessionView FakeSession(string gameId, GameSettings? settings)
    {
        var players = Enumerable.Range(1, Players).Select(id => new PlayerView(id, $"Bot {id}", $"bot:{id}", 0, 0, true, true, false, false, false,
            true, false, false, true, 0, id, id - 1, [], "en", false)).ToList();
        IMinigame probe = MinigameRegistry.Create(gameId);
        var st = (settings ?? new GameSettings()) with { RallySplitScreen = false };
        return new SessionView(1, "warmup", Phase.Playing, false, [], null, 1, 1, 0, [gameId], probe.Info, null, null, false, 0, null, players, null, null,
            st, [], false, false);
    }

    /// <summary>Worker thread: the simulation, its first frame and the real view, outside the scene tree.</summary>
    private static Built? BuildOffTree(Job job, SessionView session)
    {
        using var quiet = AudioService.Quiet();
        double t0 = Log.Now;
        Node? view = null;
        Control? hud = null;
        try
        {
            var sim = job.Sim();
            var players = session.Players.Select(p => new MinigamePlayer(p.Id, p.Slot, p.Name, p.AvatarId, true)).ToList();
            sim.Start(players, 7, practice: true);
            var frame = Frame(sim);
            view = ScreenRegistry.CreateMinigameView(job.GameId);
            if (view is not IMinigameView v) { Log.Warn("warmup", $"{job.Key}: no view"); view?.Free(); return null; }
            hud = new Control { Name = "WarmupHud", MouseFilter = Control.MouseFilterEnum.Ignore };
            hud.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            if (view is MinigameViewBase b) { b.HudOverride = hud; b.Practice = false; }
            view.Name = "Warmup_" + job.Key;
            v.Begin(sim.Info, session);
            v.ApplyFrame(frame);
            return new Built { Sim = sim, View = view, Hud = hud, Players = players, BuildMs = (Log.Now - t0) * 1000 };
        }
        catch (Exception e)
        {
            Log.Warn("warmup", $"{job.Key}: build failed off the tree, scene skipped: {e}");
            // freed on the main thread (a half-built view may already have handed nodes to the rendering server)
            if (view is not null) view.CallDeferred(GodotObject.MethodName.Free);
            if (hud is not null) hud.CallDeferred(GodotObject.MethodName.Free);
            return null;
        }
    }

    private static JsonElement Frame(IMinigame sim) => JsonSerializer.SerializeToElement(sim.Snapshot(), CoreJson.Options);

    private static void DropBuilt(Built? b)
    {
        if (b is null) return;
        using var quiet = AudioService.Quiet();
        try { ((IMinigameView)b.View).End(); } catch (Exception e) { Log.Warn("warmup", "end: " + e.Message); }
        if (GodotObject.IsInstanceValid(b.View)) b.View.Free();
        if (GodotObject.IsInstanceValid(b.Hud)) b.Hud.Free();
    }

    /// <summary>Main thread: the built view goes into a hidden viewport set up like the main one; it is not rendered yet.</summary>
    private void Mount()
    {
        var b = _built!;
        var root = GetTree().Root;
        var win = root.Size;
        var size = new Vector2I(Math.Min(1280, Math.Max(640, win.X)), Math.Min(720, Math.Max(360, win.Y)));
        _vp = new SubViewport
        {
            Name = "WarmupViewport", Size = size, OwnWorld3D = true, TransparentBg = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            Msaa3D = root.Msaa3D, Msaa2D = root.Msaa2D, ScreenSpaceAA = root.ScreenSpaceAA, UseTaa = root.UseTaa, UseDebanding = root.UseDebanding,
            UseHdr2D = root.UseHdr2D, UseOcclusionCulling = root.UseOcclusionCulling, Scaling3DMode = root.Scaling3DMode, Scaling3DScale = root.Scaling3DScale,
            FsrSharpness = root.FsrSharpness, MeshLodThreshold = root.MeshLodThreshold,
            PositionalShadowAtlasSize = root.PositionalShadowAtlasSize, PositionalShadowAtlas16Bits = root.PositionalShadowAtlas16Bits,
            AudioListenerEnable2D = false, AudioListenerEnable3D = false, GuiDisableInput = true,
        };
        var layer = new CanvasLayer { Name = "WarmupHudLayer", Layer = 1 };
        layer.AddChild(b.Hud);
        double t0 = Log.Now;
        using (AudioService.Quiet())
        {
            // the view runs as in a game (its children too: the flyover, effects, probes); the gates around it keep it silent
            _vp.AddChild(new WarmupQuietGate { Name = "QuietOpen", Open = true });
            _vp.AddChild(b.View);
            _vp.AddChild(layer);
            _vp.AddChild(new WarmupQuietGate { Name = "QuietClose", Open = false });
            AddChild(_vp);
        }
        Log.Info("warmup", $"{_job!.Key}: built in {b.BuildMs:0} ms off the tree, entered the hidden viewport in {(Log.Now - t0) * 1000:0} ms ({size.X}x{size.Y}, msaa {_vp.Msaa3D}, scale3d {_vp.Scaling3DMode} {_vp.Scaling3DScale:0.00})");
        _stage = Stage.Settling;
        _stageAt = Log.Now;
        _settleFrames = 0; _stableFrames = 0; _pipeStable = PipeAll();
    }

    /// <summary>Godot compiles a surface's pipelines on worker threads when it enters the tree; drawing before they are ready would wait
    /// for them on the main thread. Wait at least 1.5 s and until the compilation counters stood still for 30 frames (at most 6 s).</summary>
    private void Settle()
    {
        _settleFrames++;
        long p = PipeAll();
        if (p != _pipeStable) { _pipeStable = p; _stableFrames = 0; } else _stableFrames++;
        if ((Log.Now - _stageAt >= 1.5 && _stableFrames >= 30) || Log.Now - _stageAt > 6)
        {
            _stage = Stage.Rendering;
            _stageAt = Log.Now;
            _rendered = 0; _skipped = 0;
            _vp!.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        }
    }

    private void Render(double delta, double wall)
    {
        var b = _built!;
        // keep the lobby smooth: after a slow frame, give the next one to the lobby alone
        bool skip = wall > SlowFrame && _rendered > 0;
        _vp!.RenderTargetUpdateMode = skip ? SubViewport.UpdateMode.Disabled : SubViewport.UpdateMode.Always;
        if (skip) _skipped++; else _rendered++;
        using (AudioService.Quiet())
        {
            try
            {
                // two sim ticks per display frame: more of the game (items, effects, the flyover) in the same time
                for (int i = 0; i < 2; i++)
                {
                    var inputs = new Dictionary<int, PlayerInput>();
                    foreach (var p in b.Players) inputs[p.PlayerId] = b.Sim.BotInput(p.PlayerId, _rng);
                    b.Sim.Tick(inputs);
                }
                ((IMinigameView)b.View).ApplyFrame(Frame(b.Sim));
            }
            catch (Exception e)
            {
                Log.Warn("warmup", $"{_job!.Key}: frame failed: {e.GetType().Name}: {e.Message}");
                Finish(true);
                return;
            }
        }
        // a length in rendered frames: on cold caches the first frames stall for seconds, and the scene must still get to its close-ups, items and effects
        if (_rendered >= _job!.Frames || Log.Now - _stageAt > MaxRenderSeconds) Finish(true);
    }

    private void Unmount()
    {
        if (_built is { } b)
        {
            using var quiet = AudioService.Quiet();
            try { ((IMinigameView)b.View).End(); } catch (Exception e) { Log.Warn("warmup", "end: " + e.Message); }
        }
        _vp?.QueueFree();
        _vp = null;
        WarmupQuietGate.Reset();
        _built = null;
    }

    private void Finish(bool ok)
    {
        var job = _job!;
        Unmount();
        long pipes = PipeAll() - _pipeAt;
        _pipeTotal += pipes;
        double secs = Log.Now - _jobStart;
        double fps = _frameN > 0 && _frameSum > 0 ? _frameN / _frameSum : 0;
        _framesTotal += _frameN; _sumTotal += _frameSum; _worstTotal = Math.Max(_worstTotal, _worst);
        if (ok) { _done.Add(job.Key); SaveMarker(); }
        Log.Info("warmup", $"{job.Key}: {(ok ? "done" : "FAILED")} in {secs:0.0} s, {pipes} pipelines compiled, {_rendered} frames rendered ({_skipped} skipped for the lobby), " +
            $"{(CliMode ? "app" : "lobby")} {fps:0} fps, worst frame {_worst * 1000:0} ms");
        if (!ok) _done.Add(job.Key + ":failed");   // not saved: retried on the next start
        _next++;
        _stage = Stage.Gap;
        _stageAt = Log.Now;
        _frameN = 0; _frameSum = 0; _worst = 0;
        if (_jobs.All(Settled)) AllDone();
    }

    /// <summary>Done, or failed in this run (a failed scene is retried on the next start).</summary>
    private bool Settled(Job j) => _done.Contains(j.Key) || _done.Contains(j.Key + ":failed");

    private void AllDone()
    {
        _stage = Stage.Done;
        double fps = _framesTotal > 0 && _sumTotal > 0 ? _framesTotal / _sumTotal : 0;
        int failed = _jobs.Count(j => !_done.Contains(j.Key));
        Log.Info("warmup", $"finished: {_jobs.Count - failed} of {_jobs.Count} scenes" + (_runStart >= 0 ? $" in {Log.Now - _runStart:0.0} s, {_pipeTotal} pipelines compiled, " +
            $"{(CliMode ? "app" : "lobby")} {fps:0} fps on average, worst frame {_worstTotal * 1000:0} ms" : "") + (failed > 0 ? $"; {failed} failed (retried next start)" : ""));
        if (CliMode) App.Instance.Quit(failed > 0 ? 1 : 0);
    }

    private static long Pipe(Performance.Monitor m) => (long)Performance.GetMonitor(m);
    /// <summary>Every pipeline compilation Godot counts (canvas, mesh, surface, draw, specialization).</summary>
    public static long PipeAll() => Pipe(Performance.Monitor.PipelineCompilationsCanvas) + Pipe(Performance.Monitor.PipelineCompilationsMesh)
        + Pipe(Performance.Monitor.PipelineCompilationsSurface) + Pipe(Performance.Monitor.PipelineCompilationsDraw) + Pipe(Performance.Monitor.PipelineCompilationsSpecialization);
}
