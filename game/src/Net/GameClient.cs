using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// Autoload <c>/root/GameClient</c> (docs/ARCHITECTURE.md §4, §5): the only connection to the server's display
/// endpoint <c>ws://127.0.0.1:47800/display</c> (PROTOCOL §3). Reconnects by itself. Every event below is raised on
/// the Godot main thread, inside <c>_Process</c>; screens never open sockets themselves.
/// <code>
/// GameClient.Instance.SessionChanged += v => …;            // full SessionView on every change
/// GameClient.Instance.FrameReceived += (game, frame) => …; // minigame frame data (≈60 Hz, latest per Godot frame)
/// GameClient.Instance.Event += (name, data) => …;          // server events: "steal", "photoAdded", …
/// var r = await GameClient.Instance.Request("listSaves");  // host command with reply
/// </code>
/// </summary>
public partial class GameClient : Node
{
    public static GameClient Instance { get; private set; } = null!;

    /// <summary>Display endpoint; <c>--display-port N</c> changes the port.</summary>
    public string Url { get; private set; } = "ws://127.0.0.1:47800/display";

    public LinkState Link { get; private set; } = LinkState.Connecting;
    public bool IsConnected => Link == LinkState.Connected;
    /// <summary>The server's `hello` of the current connection (null until received).</summary>
    public ServerHello? Hello { get; private set; }
    /// <summary>Latest SessionView (null until the first `session` message).</summary>
    public SessionView? Session { get; private set; }
    /// <summary>Latest `net.status` (NetworkStatus as JSON; Undefined until received).</summary>
    public JsonElement NetStatus { get; private set; }
    /// <summary>Latest `net.portalProblem` (i18n key) or null.</summary>
    public string? PortalProblem { get; private set; }
    /// <summary>Metadata of the frame being delivered / last delivered.</summary>
    public string? FrameGame { get; private set; }
    public long FrameTick { get; private set; }
    public bool FramePractice { get; private set; }
    /// <summary>True when the last frame was the server's final frame of a round (it carries the "end" event).</summary>
    public bool FrameFinal { get; private set; }
    public JsonElement LastFrame { get; private set; }
    /// <summary>Times a display connection was established (1 after the first).</summary>
    public int ConnectCount { get; private set; }

    public event Action<LinkState>? LinkChanged;
    public event Action<ServerHello>? HelloReceived;
    public event Action<SessionView>? SessionChanged;
    /// <summary>(minigame id, frame data). Read <see cref="FrameTick"/> / <see cref="FramePractice"/> for the rest.</summary>
    public event Action<string, JsonElement>? FrameReceived;
    /// <summary>(event name, data) — PROTOCOL §3 "Events".</summary>
    public event Action<string, JsonElement>? Event;
    /// <summary>(NetworkStatus JSON, portal problem key or null).</summary>
    public event Action<JsonElement, string?>? NetChanged;

    private readonly ConcurrentQueue<Incoming> _in = new();
    private Incoming? _pendingFrame;
    private readonly object _frameLock = new();
    private Channel<string> _out = Channel.CreateUnbounded<string>();
    private readonly Dictionary<int, (string cmd, TaskCompletionSource<HostReply> tcs, double deadline)> _pending = new();
    private int _nextId;
    private CancellationTokenSource? _cts;
    private bool _hostFocused = true;
    private long _bytesIn, _msgsIn;

    private sealed record Incoming(string T, JsonElement Root, SessionView? Session = null);

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        if (Args.Int("display-port") is { } port) Url = $"ws://127.0.0.1:{port}/display";
    }

    public override void _Ready()
    {
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        Task.Run(() => RunAsync(token));
    }

    /// <summary>Closes the display socket for good (no reconnect). Called when quitting, before the server is stopped,
    /// so the server's shutdown does not wait for this connection.</summary>
    public void Close()
    {
        if (_cts is null || _cts.IsCancellationRequested) return;
        Log.Info("net", "closing the display connection");
        _cts.Cancel();
    }

    public override void _ExitTree()
    {
        _cts?.Cancel();
        foreach (var p in _pending.Values) p.tcs.TrySetResult(HostReply.Failed(p.cmd, "closed"));
        _pending.Clear();
    }

    // ================================================================ sending

    /// <summary>Sends a host command without waiting for the reply. <paramref name="args"/>: anonymous object or null.</summary>
    public void Send(string cmd, object? args = null) => _ = Request(cmd, args);

    /// <summary>
    /// Sends <c>{t:"host", cmd, id, …args}</c> and completes with the server's reply (on the main thread). Never
    /// throws: a closed link or a timeout completes with <c>Ok=false</c> and Error "notConnected"/"timeout".
    /// </summary>
    public Task<HostReply> Request(string cmd, object? args = null, double timeoutSeconds = 15)
    {
        if (!IsConnected) return Task.FromResult(HostReply.Failed(cmd, "notConnected"));
        int id = ++_nextId;
        var tcs = new TaskCompletionSource<HostReply>();
        _pending[id] = (cmd, tcs, Log.Now + timeoutSeconds);
        _out.Writer.TryWrite(BuildHost(cmd, id, args));
        return tcs.Task;
    }

    private static string BuildHost(string cmd, int id, object? args)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("t", "host");
            w.WriteString("cmd", cmd);
            w.WriteNumber("id", id);
            if (args is not null)
            {
                var el = JsonSerializer.SerializeToElement(args, args.GetType(), CoreJson.Options);
                if (el.ValueKind == JsonValueKind.Object)
                    foreach (var p in el.EnumerateObject())
                        if (p.Name is not ("t" or "cmd" or "id")) p.WriteTo(w);
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    // ---- typed helpers for the common host commands (PROTOCOL §3) ----
    public Task<HostReply> StartGame() => Request("start");
    public Task<HostReply> ForceStart() => Request("forceStart");
    public Task<HostReply> Next() => Request("next");
    public Task<HostReply> Pause() => Request("pause");
    public Task<HostReply> Resume() => Request("resume");
    public Task<HostReply> Kick(int playerId) => Request("kick", new { playerId });
    public Task<HostReply> Unkick(int kickId) => Request("unkick", new { kickId });
    public Task<HostReply> NewGame() => Request("newGame");
    public Task<HostReply> Retake(string? giftId) => Request("retake", new { giftId });
    public Task<HostReply> WeCancelTurn() => Request("weCancelTurn");
    public Task<HostReply> Save(string name) => Request("save", new { name });
    public Task<HostReply> Load(string name) => Request("load", new { name });
    public Task<HostReply> DeleteSave(string name) => Request("deleteSave", new { name });
    /// <summary>data: SaveSummary[] (use <c>reply.As&lt;List&lt;SaveSummary&gt;&gt;()</c>).</summary>
    public Task<HostReply> ListSaves() => Request("listSaves");
    /// <summary>data: HistorySummary[].</summary>
    public Task<HostReply> History() => Request("history");
    /// <summary>Records of the live broadcast's player history for these exact names (plan 4.7 item 4).</summary>
    public Task<HostReply> PlayerHistory(IEnumerable<string> names) => Request("playerHistory", new { names = System.Linq.Enumerable.ToArray(names) });
    public Task<HostReply> ClearPlayerHistory() => Request("clearPlayerHistory");
    /// <summary>data: HistoryRecord.</summary>
    public Task<HostReply> HistoryGet(string gameId) => Request("historyGet", new { gameId });
    public Task<HostReply> ResetSettings() => Request("resetSettings");
    public Task<HostReply> AddBots(int count) => Request("addBots", new { count });
    public Task<HostReply> RemoveBot(int playerId) => Request("removeBot", new { playerId });
    /// <summary>network{op, …}: status|startHotspot|stopHotspot|restartHotspot|setup|uninstallSetup|useAuto|adapters|useAdapter|requestUplink.</summary>
    public Task<HostReply> Network(string op, object? extra = null)
    {
        var d = new Dictionary<string, object?> { ["op"] = op };
        if (extra is not null)
            foreach (var p in JsonSerializer.SerializeToElement(extra, extra.GetType(), CoreJson.Options).EnumerateObject())
                d[p.Name] = p.Value.Clone();
        return Request("network", d);
    }

    /// <summary>Sends the whole settings object (reply data: {settings, changes, adjusted}).</summary>
    public Task<HostReply> SetSettings(GameSettings settings) => Request("settings", new { settings });

    /// <summary>Edits the current settings: <c>ChangeSettings(s =&gt; s with { Rounds = 6 })</c>.</summary>
    public Task<HostReply> ChangeSettings(Func<GameSettings, GameSettings> edit)
    {
        if (Session?.Settings is not { } cur) return Task.FromResult(HostReply.Failed("settings", "noSession"));
        return SetSettings(edit(cur));
    }

    /// <summary>Tells the server whether the game window has focus (unfocused → automatic pause). Re-sent on reconnect.</summary>
    public void SetHostFocused(bool focused)
    {
        _hostFocused = focused;
        Send("focus", new { focused });
    }
    public bool HostFocused => _hostFocused;

    // ================================================================ receiving (main thread)

    public override void _Process(double delta)
    {
        int budget = 400;
        while (budget-- > 0 && _in.TryDequeue(out var m)) Log.Guard("net", () => Dispatch(m));
        Incoming? frame;
        lock (_frameLock) { frame = _pendingFrame; _pendingFrame = null; }
        if (frame is not null) Log.Guard("net", () => Dispatch(frame));

        if (_pending.Count > 0)
        {
            List<int>? expired = null;
            foreach (var (id, p) in _pending) if (Log.Now > p.deadline) (expired ??= []).Add(id);
            if (expired is not null)
                foreach (var id in expired)
                {
                    var p = _pending[id];
                    _pending.Remove(id);
                    Log.Warn("net", $"host command '{p.cmd}' timed out");
                    p.tcs.TrySetResult(HostReply.Failed(p.cmd, "timeout"));
                }
        }
    }

    private void Dispatch(Incoming m)
    {
        var r = m.Root;
        switch (m.T)
        {
            case "_link":
            {
                var state = r.GetProperty("state").GetString() == "up" ? LinkState.Connected : LinkState.Disconnected;
                if (state == Link) return;
                Link = state;
                if (state == LinkState.Connected)
                {
                    ConnectCount++;
                    Log.Info("net", $"display connected ({Url}), connection #{ConnectCount}");
                    if (!_hostFocused) Send("focus", new { focused = false });
                }
                else
                {
                    Log.Warn("net", "display connection lost; reconnecting");
                    Hello = null;
                    foreach (var p in _pending.Values) p.tcs.TrySetResult(HostReply.Failed(p.cmd, "notConnected"));
                    _pending.Clear();
                }
                LinkChanged?.Invoke(Link);
                break;
            }
            case "hello":
                Hello = r.Deserialize<ServerHello>(CoreJson.Options);
                Log.Info("net", $"server hello: {r.GetRawText()}");
                if (Hello is not null) HelloReceived?.Invoke(Hello);
                break;
            case "session":
                if (m.Session is null) return;
                Session = m.Session;
                SessionChanged?.Invoke(m.Session);
                break;
            case "frame":
                FrameGame = r.TryGetProperty("game", out var g) ? g.GetString() : null;
                FrameTick = r.TryGetProperty("tick", out var tk) && tk.TryGetInt64(out var tv) ? tv : 0;
                FramePractice = r.TryGetProperty("practice", out var pr) && pr.ValueKind == JsonValueKind.True;
                FrameFinal = r.TryGetProperty("final", out var fi) && fi.ValueKind == JsonValueKind.True;
                LastFrame = r.TryGetProperty("data", out var d) ? d : default;
                if (FrameGame is not null) FrameReceived?.Invoke(FrameGame, LastFrame);
                break;
            case "event":
            {
                string name = r.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var data = r.TryGetProperty("data", out var ed) ? ed : default;
                Log.Debug("event", $"{name} {(data.ValueKind == JsonValueKind.Undefined ? "" : data.GetRawText())}");
                Event?.Invoke(name, data);
                break;
            }
            case "net":
                NetStatus = r.TryGetProperty("status", out var st) ? st : default;
                PortalProblem = r.TryGetProperty("portalProblem", out var pp) && pp.ValueKind == JsonValueKind.String ? pp.GetString() : null;
                NetChanged?.Invoke(NetStatus, PortalProblem);
                break;
            case "reply":
            {
                string cmd = r.TryGetProperty("cmd", out var c) ? c.GetString() ?? "" : "";
                bool ok = r.TryGetProperty("ok", out var okv) && okv.ValueKind == JsonValueKind.True;
                string? err = r.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                var data = r.TryGetProperty("data", out var rd) ? rd : default;
                if (!ok) Log.Info("net", $"host '{cmd}' refused: {err ?? "-"}");
                if (r.TryGetProperty("id", out var idv) && idv.TryGetInt32(out int id) && _pending.Remove(id, out var p))
                    p.tcs.TrySetResult(new HostReply(cmd, ok, data, err));
                break;
            }
        }
    }

    // ================================================================ socket thread

    private async Task RunAsync(CancellationToken ct)
    {
        double backoff = 0.25;
        while (!ct.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
            try
            {
                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectCts.CancelAfter(TimeSpan.FromSeconds(3));
                    await ws.ConnectAsync(new Uri(Url), connectCts.Token);
                }
                backoff = 0.25;
                _out = Channel.CreateUnbounded<string>();
                _in.Enqueue(new Incoming("_link", JsonDocument.Parse("{\"state\":\"up\"}").RootElement));
                var sender = SendLoop(ws, _out.Reader, ct);
                await ReceiveLoop(ws, ct);
                _out.Writer.TryComplete();
                try { await sender; } catch { }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception) { /* server not up yet / dropped */ }
            if (ws.State == WebSocketState.Open || _wasUp)
                _in.Enqueue(new Incoming("_link", JsonDocument.Parse("{\"state\":\"down\"}").RootElement));
            _wasUp = false;
            try { await Task.Delay(TimeSpan.FromSeconds(backoff), ct); } catch { break; }
            backoff = Math.Min(2, backoff * 2);
        }
    }

    private volatile bool _wasUp;

    private static async Task SendLoop(ClientWebSocket ws, ChannelReader<string> reader, CancellationToken ct)
    {
        await foreach (var text in reader.ReadAllAsync(ct))
        {
            if (ws.State != WebSocketState.Open) break;
            await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
        }
    }

    private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
    {
        _wasUp = true;
        var buf = new byte[64 * 1024];
        using var ms = new MemoryStream();
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var res = await ws.ReceiveAsync(buf, ct);
            if (res.MessageType == WebSocketMessageType.Close) break;
            ms.Write(buf, 0, res.Count);
            if (!res.EndOfMessage) continue;
            var bytes = ms.ToArray();
            ms.SetLength(0);
            _bytesIn += bytes.Length;
            _msgsIn++;
            try { Parse(bytes); }
            catch (Exception e) { Log.Warn("net", "bad display message: " + e.Message); }
        }
    }

    private void Parse(byte[] bytes)
    {
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement.Clone();
        string t = root.TryGetProperty("t", out var tv) ? tv.GetString() ?? "" : "";
        switch (t)
        {
            case "session":
                var view = root.GetProperty("view").Deserialize<SessionView>(CoreJson.Options);
                if (view is not null && Ui.DevNames.On) view = Ui.DevNames.Apply(view);
                _in.Enqueue(new Incoming(t, root, view));
                break;
            case "frame":
                lock (_frameLock) _pendingFrame = new Incoming(t, root);
                break;
            default:
                _in.Enqueue(new Incoming(t, root));
                break;
        }
    }

    /// <summary>Messages and bytes received since start (for the network/debug panels).</summary>
    public (long messages, long bytes) Traffic => (_msgsIn, _bytesIn);
}
