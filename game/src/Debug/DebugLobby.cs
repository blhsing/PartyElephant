using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug lobby: join info, roster, settings, start / bots.</summary>
[Screen(ScreenKeys.Lobby, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugLobby : DebugScreen
{
    public override void OnEnter(SessionView? session)
    {
        base.OnEnter(session);
        Client.NetChanged += OnNet;
    }

    public override void OnExit() => Client.NetChanged -= OnNet;

    private void OnNet(JsonElement status, string? problem) => Invalidate();

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        var c = Client;
        var cols = HBox(30);
        root.AddChild(cols);

        // left: title, join info, roster
        var left = VBox(10);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        left.SizeFlagsStretchRatio = 1.2f;
        cols.AddChild(left);
        left.AddChild(Label("派對大象 Party Elephant", 44, Accent));
        left.AddChild(Label(T($"Wi-Fi: {s.Settings.HotspotName}   password: {s.Settings.HotspotPassword}",
                              $"Wi-Fi：{s.Settings.HotspotName}   密碼：{s.Settings.HotspotPassword}"), 28));
        left.AddChild(Label(T($"Room code: {s.Settings.RoomCode}", $"房間碼：{s.Settings.RoomCode}"), 28));
        left.AddChild(Label("https://test-officialwebsite.azurewebsites.net/PartyElephant/", 20, Dim));
        if (c.Hello?.DevUrl is { } dev) left.AddChild(Label(T($"Dev phone: {dev}", $"開發用手機頁：{dev}"), 20, Dim));
        string net = NetSummary(c.NetStatus, c.PortalProblem);
        if (net.Length > 0) left.AddChild(Wrap(net, 20, Dim));

        var active = s.Players.Where(p => !p.Left).ToList();
        left.AddChild(Label(T($"Players ({active.Count})", $"玩家（{active.Count}）"), 30, Accent));
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 24);
        foreach (var p in s.Players)
        {
            var row = HBox(6);
            var dot = new ColorRect { Color = SlotColor(s.Players.ToList().IndexOf(p)), CustomMinimumSize = new Vector2(18, 18) };
            row.AddChild(dot);
            row.AddChild(Label($"{p.Name} {PlayerTags(p)}", 22, p.Left ? Dim : null));
            if (p.IsBot && !p.Left) row.AddChild(Button("×", () => c.RemoveBot(p.Id)));
            grid.AddChild(row);
        }
        left.AddChild(Scroll(grid));

        // right: settings + actions
        var right = VBox(14);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cols.AddChild(right);
        var settings = new DebugSettingsPanel();
        settings.Fill(s);
        right.AddChild(Panel(settings));
        var actions = HBox();
        actions.AddChild(Button(T("Start game", "開始遊戲"), () => c.StartGame(), active.Count > 0));
        actions.AddChild(Button(T("+1 bot", "+1 機器人"), () => c.AddBots(1)));
        actions.AddChild(Button(T("+4 bots", "+4 機器人"), () => c.AddBots(4)));
        actions.AddChild(Button(T("Menu (Esc)", "選單（Esc）"), () => ScreenRouter.Instance.ToggleHostMenu()));
        right.AddChild(actions);
        right.AddChild(Label(T("[debug screen]", "[除錯畫面]"), 18, Dim));
    }

    public static string NetSummary(JsonElement st, string? portalProblem)
    {
        if (st.ValueKind != JsonValueKind.Object) return "";
        var parts = new System.Collections.Generic.List<string>();
        foreach (var name in new[] { "hotspotOn", "ssid", "clientCount", "internetOk", "upstream", "upstreamName", "setupDone", "problem" })
            if (st.TryGetProperty(name, out var v)) parts.Add($"{name}={v}");
        if (portalProblem is not null) parts.Add("portal=" + portalProblem);
        return T("Network: ", "網路：") + string.Join("  ", parts);
    }
}
