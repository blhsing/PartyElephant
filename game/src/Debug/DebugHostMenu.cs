using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug host menu (Esc): game control, settings, save/load, history, network, quit.</summary>
[Screen(ScreenKeys.HostMenu, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugHostMenu : DebugScreen
{
    private enum Tab { Game, Settings, Saves, History, Network }
    private Tab _tab = Tab.Game;
    private int _rev;
    private List<SaveSummary>? _saves;
    private List<HistorySummary>? _history;
    private HistoryRecord? _record;
    private string _saveName = "";
    private string? _status;
    private JsonElement _adapters;

    protected override string Signature(SessionView s) => $"{_rev}|{_tab}|{s.Version}";

    private void Set(Action a) { a(); _rev++; Invalidate(); }

    public override bool OnBack()
    {
        if (_record is not null) { Set(() => _record = null); return true; }
        return false;
    }

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        var c = Client;
        var v = VBox(12);
        root.AddChild(Panel(v, new Color(0.1f, 0.09f, 0.15f, 0.97f)));
        var head = HBox();
        head.AddChild(Label(T("Host menu", "主持人選單"), 36, Accent));
        head.AddChild(Label($"   {PhaseName(s.Phase)}  {T("round", "回合")} {s.Round}/{s.Rounds}{(s.Paused ? T("  · paused", "  · 暫停中") : "")}", 24, Dim));
        v.AddChild(head);
        var tabs = HBox();
        foreach (Tab t in Enum.GetValues<Tab>())
        {
            var tab = t;
            string name = t switch
            {
                Tab.Game => T("Game", "遊戲"), Tab.Settings => T("Settings", "設定"), Tab.Saves => T("Save / load", "存檔／讀檔"),
                Tab.History => T("History", "歷史紀錄"), _ => T("Network", "網路"),
            };
            tabs.AddChild(Button((t == _tab ? "▶ " : "") + name, () => Set(() => { _tab = tab; _record = null; _status = null; Load(tab); })));
        }
        tabs.AddChild(Button(T("Close (Esc)", "關閉（Esc）"), () => ScreenRouter.Instance.SetHostMenu(false)));
        v.AddChild(tabs);
        if (_status is not null) v.AddChild(Label(_status, 22, Accent));

        var body = VBox(8);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        v.AddChild(Scroll(body));
        switch (_tab)
        {
            case Tab.Game: BuildGame(s, body); break;
            case Tab.Settings: { var p = new DebugSettingsPanel(); p.Fill(s); body.AddChild(p); break; }
            case Tab.Saves: BuildSaves(body); break;
            case Tab.History: BuildHistory(s, body); break;
            case Tab.Network: BuildNetwork(body); break;
        }
    }

    private void Reply(string what, HostReply r) => Set(() => _status = r.Ok ? $"{what}: OK" : $"{what}: {r.Error}");

    private void BuildGame(SessionView s, VBoxContainer body)
    {
        var c = Client;
        var row = HBox();
        row.AddChild(s.Paused ? Button(T("Resume", "繼續"), () => c.Resume()) : Button(T("Pause", "暫停"), () => c.Pause()));
        if (s.Phase == Phase.Lobby) row.AddChild(Button(T("Start", "開始"), async () => Reply("start", await c.StartGame())));
        if (s.Phase is Phase.Practice or Phase.Pick) row.AddChild(Button(T("Force start", "強制開始"), () => c.ForceStart()));
        if (s.Phase is Phase.RoundResults or Phase.Podium) row.AddChild(Button(T("Next", "下一步"), () => c.Next()));
        if (s.Phase == Phase.WhiteElephant) row.AddChild(Button(T("Cancel / skip turn", "取消／略過此輪"), () => c.WeCancelTurn()));
        row.AddChild(Button(T("New game", "新遊戲"), async () => Reply("newGame", await c.NewGame())));
        row.AddChild(Button(App.Instance.IsFullscreen ? T("Window (F11)", "視窗（F11）") : T("Fullscreen (F11)", "全螢幕（F11）"), () => App.Instance.ToggleFullscreen()));
        row.AddChild(Button(T("Quit game", "離開遊戲"), () => App.Instance.Quit()));
        body.AddChild(row);
        if (c.Hello?.Dev == true)
        {
            var dev = HBox();
            dev.AddChild(Label("dev:", 22, Dim));
            dev.AddChild(Button("+1 bot", () => c.AddBots(1)));
            dev.AddChild(Button(T("Copy screen (PrtSc)", "複製畫面（PrtSc）"), () => Screenshot.Instance.CopyToClipboard(false)));
            body.AddChild(dev);
        }
        body.AddChild(Label(T("Players (kick works only while paused)", "玩家（只能在暫停時踢出）"), 26, Accent));
        foreach (var p in s.Players)
        {
            var r = HBox();
            r.AddChild(Label($"{p.Name} {PlayerTags(p)}  {p.Points} {T("pts", "分")}", 22, p.Left ? Dim : null));
            if (!p.Left) { var id = p.Id; r.AddChild(Button(T("Kick", "踢出"), async () => Reply("kick", await c.Kick(id)), s.Paused)); }
            body.AddChild(r);
        }
    }

    private async void Load(Tab tab)
    {
        var c = Client;
        if (tab == Tab.Saves)
        {
            var r = await c.ListSaves();
            Set(() => _saves = r.As<List<SaveSummary>>() ?? new());
        }
        else if (tab == Tab.History)
        {
            var r = await c.History();
            Set(() => _history = r.As<List<HistorySummary>>() ?? new());
        }
        else if (tab == Tab.Network)
        {
            var r = await c.Network("adapters");
            Set(() => _adapters = r.Data);
        }
    }

    private void BuildSaves(VBoxContainer body)
    {
        var c = Client;
        var row = HBox();
        var name = new LineEdit { Text = _saveName, PlaceholderText = T("save name", "存檔名稱"), CustomMinimumSize = new Vector2(360, 0) };
        name.TextChanged += t => _saveName = t;
        row.AddChild(name);
        row.AddChild(Button(T("Save", "存檔"), async () =>
        {
            var n = string.IsNullOrWhiteSpace(_saveName) ? DateTime.Now.ToString("yyyyMMdd-HHmmss") : _saveName.Trim();
            Reply(T("save", "存檔"), await c.Save(n));
            Load(Tab.Saves);
        }));
        body.AddChild(row);
        if (_saves is null) { body.AddChild(Label("…")); return; }
        if (_saves.Count == 0) body.AddChild(Label(T("No saves yet.", "尚無存檔。"), 22, Dim));
        foreach (var sv in _saves)
        {
            var r = HBox();
            r.AddChild(Label($"{sv.Name}   {sv.SavedAt.LocalDateTime:g}   {PhaseName(sv.Phase)} {sv.Round}/{sv.Rounds}   {sv.Players} {T("players", "位玩家")}", 22));
            var n = sv.Name;
            r.AddChild(Button(T("Load", "讀取"), async () => Reply(T("load", "讀取"), await c.Load(n))));
            r.AddChild(Button(T("Delete", "刪除"), async () => { Reply(T("delete", "刪除"), await c.DeleteSave(n)); Load(Tab.Saves); }));
            body.AddChild(r);
        }
    }

    private void BuildHistory(SessionView s, VBoxContainer body)
    {
        var c = Client;
        if (_record is { } h)
        {
            body.AddChild(Button(T("◀ Back", "◀ 返回"), () => Set(() => _record = null)));
            body.AddChild(Label($"{h.GameId}   {h.FinishedAt.LocalDateTime:g}", 26, Accent));
            body.AddChild(Label(string.Join("  ", h.MinigameOrder), 20, Dim));
            foreach (var p in h.Ranking.OrderBy(p => p.Rank))
                body.AddChild(Label($"{p.Rank}. {p.Name}  {p.Points}  [{string.Join(" ", p.RoundPoints.Select(x => x?.ToString() ?? "-"))}]{(p.Left ? " (left)" : "")}", 22));
            if (h.Gifts.Count > 0)
            {
                body.AddChild(Label(T("Gifts", "禮物"), 24, Accent));
                var grid = new GridContainer { Columns = 6 };
                foreach (var g in h.Gifts.OrderBy(g => g.Number))
                {
                    var cell = VBox(2);
                    var pic = new TextureRect { CustomMinimumSize = new Vector2(160, 120), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
                    cell.AddChild(pic);
                    LoadPic(pic, g.PhotoId);
                    cell.AddChild(Label($"#{g.Number} → {h.Ranking.FirstOrDefault(p => p.Id == g.FinalOwnerId)?.Name}", 18));
                    grid.AddChild(cell);
                }
                body.AddChild(grid);
            }
            return;
        }
        if (_history is null) { body.AddChild(Label("…")); return; }
        if (_history.Count == 0) body.AddChild(Label(T("No finished games yet.", "尚無完成的遊戲。"), 22, Dim));
        foreach (var e in _history)
        {
            var r = HBox();
            r.AddChild(Label($"{e.FinishedAt.LocalDateTime:g}   {e.Players} {T("players", "位玩家")}   {e.Rounds} {T("rounds", "回合")}   {T("winner", "冠軍")}: {e.Winner}", 22));
            var id = e.GameId;
            r.AddChild(Button(T("Open", "開啟"), async () =>
            {
                var rr = await c.HistoryGet(id);
                Set(() => { _record = rr.As<HistoryRecord>(); _status = rr.Ok ? null : rr.Error; });
            }));
            body.AddChild(r);
        }
    }

    private static async void LoadPic(TextureRect rect, string giftId)
    {
        var tex = await Photos.Get(giftId);
        if (tex is not null && IsInstanceValid(rect)) rect.Texture = tex;
    }

    private void BuildNetwork(VBoxContainer body)
    {
        var c = Client;
        body.AddChild(Wrap(DebugLobby.NetSummary(c.NetStatus, c.PortalProblem), 22));
        if (c.NetStatus.TryGetPropertySafe("problem") is { } prob) body.AddChild(Label(I18n.T(prob), 22, Bad));
        var row = HBox();
        foreach (var (op, en, zh) in new[] { ("startHotspot", "Start hotspot", "開啟熱點"), ("stopHotspot", "Stop hotspot", "關閉熱點"),
                                             ("restartHotspot", "Restart hotspot", "重新啟動熱點"), ("useAuto", "Automatic internet", "自動選擇網路"),
                                             ("setup", "One-time setup (UAC)", "一次性設定（UAC）") })
        {
            var o = op;
            row.AddChild(Button(T(en, zh), async () => Reply(o, await c.Network(o))));
        }
        body.AddChild(row);
        body.AddChild(Label(T("Internet sources:", "網路來源："), 24, Accent));
        if (_adapters.ValueKind == JsonValueKind.Array)
            foreach (var a in _adapters.EnumerateArray()) body.AddChild(Label(a.ToString(), 18, Dim));
        var (msgs, bytes) = c.Traffic;
        body.AddChild(Label($"display link: {c.Link}, {msgs} msgs / {bytes / 1024} KB, server {App.Instance.Server.State} pid {App.Instance.Server.Pid}", 18, Dim));
    }
}

internal static class JsonExt
{
    public static string? TryGetPropertySafe(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
