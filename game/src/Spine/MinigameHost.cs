using System.Text.Json;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// Runs the registered <see cref="IMinigameView"/> for the current minigame (created by the
/// <see cref="ScreenRouter"/>). One view instance per simulation run, keyed by (game, round, minigame, practice):
/// practice gets its own instance, the real round a fresh one (countdown → playing → round results). Frames are
/// delivered only when their minigame id and practice flag match the running view, so a late frame of the previous
/// run never reaches the next one. Children: the view (in the main 3D world) and <see cref="Hud"/>.
/// </summary>
public partial class MinigameHost : Node3D
{
    public static MinigameHost Instance { get; private set; } = null!;

    /// <summary>Keep the finished round's view (frozen on its last frame) behind the round-results screen.</summary>
    public static bool KeepDuringResults { get; set; } = true;

    /// <summary>Set by the practice screen: the free space between its panels (same aspect as the screen), where the
    /// minigame views fit themselves while practising. Null: full screen.</summary>
    public static Rect2? PracticeRect { get; set; }

    /// <summary>Full-screen Control above the 3D world, below every router layer (CanvasLayer 1). Cleared per run.</summary>
    public Control Hud { get; private set; } = null!;

    public IMinigameView? View { get; private set; }
    public string? MinigameId { get; private set; }
    public bool Practice { get; private set; }
    private string? _runKey;
    private int _frames;

    public override void _EnterTree()
    {
        Instance = this;
        var layer = new CanvasLayer { Layer = 1, Name = "MinigameHud" };
        AddChild(layer);
        Hud = new Control { Name = "Hud", MouseFilter = Control.MouseFilterEnum.Ignore };
        Hud.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(Hud);
    }

    /// <summary>Called by the router on every SessionView.</summary>
    public void Update(SessionView? s)
    {
        if (s is null) { EndView("no session"); return; }
        bool round = s.Phase is Phase.Practice or Phase.Countdown or Phase.Playing;
        if (s.Phase == Phase.RoundResults && KeepDuringResults && View is not null && !Practice)
        {
            View.SessionChanged(s);
            return;
        }
        if (!round || s.Minigame is null) { EndView("phase " + s.Phase); return; }

        bool practice = s.Phase == Phase.Practice;
        string key = $"{s.GameId}|{s.Round}|{s.Minigame.Id}|{(practice ? "practice" : "play")}";
        if (key == _runKey && View is not null)
        {
            View.SessionChanged(s);
            return;
        }
        EndView("next run");
        // a hidden warm-up scene in the lobby stops now (its build shares the minigames' static caches with this one)
        PipelineWarmup.Instance?.Suspend("minigame " + s.Minigame.Id);
        _runKey = key;
        MinigameId = s.Minigame.Id;
        Practice = practice;
        var node = ScreenRegistry.CreateMinigameView(s.Minigame.Id);
        if (node is null) { Log.Warn("minigame", $"no view registered for '{s.Minigame.Id}'"); return; }
        if (node is MinigameViewBase b) b.Practice = practice;
        node.Name = "View_" + s.Minigame.Id;
        AddChild(node);
        View = (IMinigameView)node;
        _frames = 0;
        Log.Info("minigame", $"begin {key} with {node.GetType().Name} ({ScreenRegistry.ViewSourceOf(s.Minigame.Id)})");
        Log.Guard("minigame", () => View.Begin(s.Minigame, s));
        // the frame that arrived together with this session may already be waiting — but never replay the previous
        // round's final frame (same game id when a minigame repeats): it carries "end" and would end the new round
        var c = GameClient.Instance;
        if (c.FrameGame == MinigameId && c.FramePractice == Practice && !c.FrameFinal
            && c.LastFrame.ValueKind == JsonValueKind.Object)
            OnFrame(MinigameId!, c.LastFrame);
    }

    /// <summary>Called by the router for every frame.</summary>
    public void OnFrame(string gameId, JsonElement frame)
    {
        if (View is null || gameId != MinigameId || GameClient.Instance.FramePractice != Practice) return;
        _frames++;
        var v = View;
        Log.Guard("minigame", () => v.ApplyFrame(frame));
    }

    public void OnGameEvent(string name, JsonElement data)
    {
        if (View is { } v) Log.Guard("minigame", () => v.GameEvent(name, data));
    }

    public void EndView(string why)
    {
        if (View is null) { _runKey = null; return; }
        var v = View;
        View = null;
        Log.Info("minigame", $"end {_runKey} ({why}) after {_frames} frames");
        _runKey = null;
        Log.Guard("minigame", v.End);
        if (v is Node n) n.QueueFree();
        foreach (var child in Hud.GetChildren()) child.QueueFree();
    }
}
