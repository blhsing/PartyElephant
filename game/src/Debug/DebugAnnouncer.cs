using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug announcer (always on): toasts for <see cref="Notify"/> and notable server events, bottom right.</summary>
[Screen(ScreenKeys.Announcer, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugAnnouncer : ScreenBase
{
    private VBoxContainer _list = null!;
    private readonly List<(Control node, double until)> _items = new();

    public override void OnEnter(SessionView? session)
    {
        Theme = DebugUi.Theme;
        MouseFilter = MouseFilterEnum.Ignore;
        _list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        _list.AnchorLeft = 0.6f; _list.AnchorRight = 1; _list.AnchorTop = 0.3f; _list.AnchorBottom = 1;
        _list.OffsetLeft = 0; _list.OffsetRight = -24; _list.OffsetTop = 0; _list.OffsetBottom = -24;
        AddChild(_list);
        Notify.Posted += Show;
    }

    public override void OnExit() => Notify.Posted -= Show;

    public override void OnGameEvent(string name, JsonElement data)
    {
        var s = Session;
        if (s is null) return;
        int? Id(string prop) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(prop, out var v) && v.TryGetInt32(out int i) ? i : null;
        string N(string prop) => Name(s, Id(prop));
        switch (name)
        {
            case "settingsChanged":
            {
                var keys = new List<string>();
                if (data.TryGetProperty("changes", out var ch) && ch.ValueKind == JsonValueKind.Array)
                    foreach (var c in ch.EnumerateArray()) if (c.TryGetProperty("key", out var k)) keys.Add(k.GetString() ?? "");
                Show(T($"Settings changed: {string.Join(", ", keys)}", $"設定已變更：{string.Join("、", keys)}"), NotifyKind.Info);
                break;
            }
            case "playerJoined": Show(T($"{N("playerId")} joined", $"{N("playerId")} 加入了"), NotifyKind.Info); AudioService.Sfx("ui_join_pop"); break;
            case "playerLeft": Show(T($"{N("playerId")} left", $"{N("playerId")} 離開了"), NotifyKind.Warning); break;
            case "playerKicked": Show(T($"{N("playerId")} was kicked", $"{N("playerId")} 被踢出"), NotifyKind.Warning); break;
            case "playerReturned": Show(T($"{N("playerId")} is back", $"{N("playerId")} 回來了"), NotifyKind.Info); break;
            case "steal": Show(T($"{N("playerId")} stole from {N("fromPlayerId")}!", $"{N("playerId")} 搶走了 {N("fromPlayerId")} 的禮物！"), NotifyKind.Info); break;
            case "timeLimitAbort": Show(T("Time is up!", "時間到！"), NotifyKind.Warning); break;
            case "networkError":
                Show(T("Network: ", "網路：") + (data.TryGetProperty("error", out var e) ? e.GetString() : ""), NotifyKind.Error);
                break;
            case "restored": Show(T("Game loaded", "已讀取遊戲"), NotifyKind.Success); break;
        }
    }

    private void Show(string text, NotifyKind kind)
    {
        if (!IsInstanceValid(_list)) return;
        var color = kind switch
        {
            NotifyKind.Success => new Color(0.16f, 0.32f, 0.2f, 0.92f),
            NotifyKind.Warning => new Color(0.36f, 0.28f, 0.1f, 0.92f),
            NotifyKind.Error => new Color(0.4f, 0.12f, 0.12f, 0.92f),
            _ => new Color(0.16f, 0.14f, 0.26f, 0.92f),
        };
        var p = Panel(Wrap(text, 22), color);
        p.MouseFilter = MouseFilterEnum.Ignore;
        _list.AddChild(p);
        _items.Add((p, Log.Now + 4));
        while (_items.Count > 5) { _items[0].node.QueueFree(); _items.RemoveAt(0); }
    }

    public override void _Process(double delta)
    {
        for (int i = _items.Count - 1; i >= 0; i--)
            if (Log.Now > _items[i].until) { _items[i].node.QueueFree(); _items.RemoveAt(i); }
    }
}
