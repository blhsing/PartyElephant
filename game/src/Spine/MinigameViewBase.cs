using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Game;

/// <summary>
/// Convenience base for minigame renderers: a Node3D in the main 3D world (shared-screen games add their content
/// and a current Camera3D under it; split-screen games add a <see cref="SplitScreenGrid"/> to <see cref="Hud"/>).
/// Override <see cref="OnBegin"/>, <see cref="OnFrame"/>, <see cref="OnEnd"/>.
/// </summary>
public partial class MinigameViewBase : Node3D, IMinigameView
{
    public MinigameInfo Info { get; private set; } = null!;
    /// <summary>True for the practice sandbox (looping, nothing scored).</summary>
    public bool Practice { get; internal set; }
    public SessionView Session { get; private set; } = null!;
    /// <summary>Participants in slot order (= order of the per-player lists in frames; slot 0..n-1).</summary>
    public List<PlayerView> Participants { get; private set; } = new();
    /// <summary>Plays frame events once: <c>foreach (var e in Events.Take(frame.Ev)) …</c></summary>
    public FrameEventTracker Events { get; } = new();
    /// <summary>A full-screen Control above the 3D world and below the phase screens: HUDs, split grids.</summary>
    public Control Hud => HudOverride ?? MinigameHost.Instance.Hud;
    /// <summary>Set before <see cref="Begin"/> by the pipeline warm-up (<see cref="PipelineWarmup"/>): the view's HUD goes there instead of
    /// the minigame host's (a hidden copy of the view, built off the tree).</summary>
    internal Control? HudOverride { get; set; }

    private readonly Dictionary<int, int> _slots = new();

    public void Begin(MinigameInfo info, SessionView session)
    {
        Info = info;
        Session = session;
        Participants = session.Players.Where(p => p.Playing).OrderBy(p => p.JoinSeq).ToList();
        _slots.Clear();
        for (int i = 0; i < Participants.Count; i++) _slots[Participants[i].Id] = i;
        OnBegin();
    }

    public void ApplyFrame(JsonElement frame) => OnFrame(frame);

    public void End() => OnEnd();

    void IMinigameView.SessionChanged(SessionView session)
    {
        Session = session;
        OnSession(session);
    }

    void IMinigameView.GameEvent(string name, JsonElement data) => OnGameEvent(name, data);

    /// <summary>Slot (0-based, join order) of a participant; -1 when unknown.</summary>
    public int SlotOf(int playerId) => _slots.TryGetValue(playerId, out int s) ? s : -1;

    public PlayerView? Player(int playerId) => Session.Players.FirstOrDefault(p => p.Id == playerId);

    public string NameOf(int playerId) => Player(playerId)?.Name ?? $"#{playerId}";

    /// <summary>Deserializes a frame with the shared options: <c>var f = Frame&lt;BumperFrame&gt;(frame);</c></summary>
    protected static T? Frame<T>(JsonElement frame) where T : class => frame.Deserialize<T>(CoreJson.Options);

    protected virtual void OnBegin() { }
    protected virtual void OnFrame(JsonElement frame) { }
    protected virtual void OnEnd() { }
    protected virtual void OnSession(SessionView session) { }
    protected virtual void OnGameEvent(string name, JsonElement data) { }
}
