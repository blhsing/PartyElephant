using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using PartyElephant.Online.Transport;

namespace PartyElephant.Online.Bridge;

/// <summary>
/// The intranet TV broadcast (http://aiservices/PartyElephant/ after the game moved to Azure): the bridge agent serves the phone
/// page with the TV view forced (<c>?tv=1</c>; no playing, no sign-in, no admin) and its socket <c>/online/ws?role=tv</c>, fed from
/// the Azure game. Intranet browsers cannot open a WebSocket to Azure themselves (Skyhigh strips upgrades), so:
/// <list type="number">
/// <item>Azure keeps a control socket open over the link (<see cref="BridgeProtocol.TvControl"/>); this side tells it which languages
///   are wanted (a language is wanted while a local TV watches it, and for <see cref="BridgeAgentOptions.TvLingerSeconds"/> after the last one left or tried).</item>
/// <item>For each wanted language Azure subscribes ONCE to its own game's TV feed and streams it here over the link
///   (<see cref="BridgeProtocol.TvFeed"/>): one feed per language crosses the link however many TVs watch.</item>
/// <item>Here every message goes to every local TV of that language. A TV that joins mid-stream first gets the latest
///   <c>hello</c>, <c>session</c>, <c>standings</c> and full <c>views</c> (what the game sends a new TV), then the live stream.</item>
/// </list>
/// When the feed ends (link down, Azure restarting) the local TVs are closed with 1012, so they show "reconnecting" and come back;
/// a TV that connects while there is no feed waits up to <see cref="HoldUpstream"/> for one, then is refused (503) and retries.
/// Speech clips (<c>/api/online/speech/{clip}.ogg</c>) are fetched from the public Azure site through the outbound proxy and cached.
/// </summary>
public sealed class TvRelay
{
    private readonly TimeSpan _linger;
    public static readonly TimeSpan HoldUpstream = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan ControlEvery = TimeSpan.FromSeconds(15);
    /// <summary>Close code for a local TV whose feed ended (the page shows "reconnecting" and reopens at once).</summary>
    public const int FeedLostCode = 1012;
    private const int MaxLangs = 6;

    private sealed class Feed(string lang)
    {
        public readonly string Lang = lang;
        public readonly object Gate = new();
        public readonly List<WsPipe> Clients = [];
        public WebSocket? Upstream;
        public TaskCompletionSource Up = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? Hello, Session, Standings, FullViews;
        public long LastDemand = long.MinValue / 2;
        public long Messages, Bytes, Feeds;
    }

    private readonly ConcurrentDictionary<string, Feed> _feeds = new(StringComparer.Ordinal);
    private readonly BridgeOptionsResolved _options;
    private readonly ILogger<TvRelay> _log;
    private TaskCompletionSource _wantsChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _controls, _clients;
    private readonly Lazy<HttpClient> _clipHttp;
    private readonly MemoryCache _clips = new(new MemoryCacheOptions { SizeLimit = 64L * 1024 * 1024 });
    private readonly ConcurrentDictionary<string, Task<byte[]?>> _clipFetches = new(StringComparer.Ordinal);

    public TvRelay(BridgeOptionsResolved options, ILogger<TvRelay> log)
    {
        _options = options;
        _linger = TimeSpan.FromSeconds(Math.Clamp(options.Options.TvLingerSeconds, 1, 600));
        _log = log;
        _clipHttp = new Lazy<HttpClient>(() => new HttpClient(new SocketsHttpHandler
        {
            Proxy = options.Proxy is null ? null : new WebProxy(options.Proxy),
            UseProxy = options.Proxy is not null,
            UseCookies = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        }) { Timeout = TimeSpan.FromSeconds(20) });
    }

    /// <summary>Local TVs connected now.</summary>
    public int Clients => Volatile.Read(ref _clients);

    /// <summary>For the health lines: per language, whether its feed is up, its TVs and what came over the link.</summary>
    public object Summary() => new
    {
        controls = Volatile.Read(ref _controls),
        clients = Clients,
        feeds = _feeds.Values.OrderBy(f => f.Lang).Select(f => new
        {
            lang = f.Lang, up = f.Upstream is not null, clients = f.Clients.Count, feeds = Interlocked.Read(ref f.Feeds),
            messages = Interlocked.Read(ref f.Messages), bytes = Interlocked.Read(ref f.Bytes),
        }).ToList(),
    };

    /// <summary>The languages Azure should stream now.</summary>
    public IReadOnlyList<string> Wanted()
    {
        var now = Environment.TickCount64;
        return _feeds.Values.Where(f => f.Clients.Count > 0 || now - Interlocked.Read(ref f.LastDemand) < _linger.TotalMilliseconds)
            .Select(f => f.Lang).OrderBy(l => l, StringComparer.Ordinal).ToList();
    }

    private void PulseWants()
    {
        var old = Interlocked.Exchange(ref _wantsChanged, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        old.TrySetResult();
    }

    private Feed FeedFor(string lang)
    {
        if (!_feeds.ContainsKey(lang) && _feeds.Count >= MaxLangs) lang = "";
        return _feeds.GetOrAdd(lang, l => new Feed(l));
    }

    private void Demand(Feed feed)
    {
        var now = Environment.TickCount64;
        var before = Interlocked.Exchange(ref feed.LastDemand, now);
        if (now - before >= _linger.TotalMilliseconds) PulseWants();     // newly wanted
    }

    // ---------------------------------------------------------------- Azure's side (over the link)

    /// <summary><see cref="BridgeProtocol.TvControl"/>: tells Azure the wanted languages, on change and every <see cref="ControlEvery"/>.</summary>
    public async Task ControlAsync(HttpContext ctx)
    {
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        Interlocked.Increment(ref _controls);
        var ct = ctx.RequestAborted;
        var reader = DrainAsync(ws, ct);
        try
        {
            while (ws.State == WebSocketState.Open && !reader.IsCompleted)
            {
                var changed = Volatile.Read(ref _wantsChanged).Task;
                var json = JsonSerializer.Serialize(new { langs = Wanted() });
                await ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct);
                await Task.WhenAny(changed, reader, Task.Delay(ControlEvery, ct));
            }
        }
        catch (Exception) when (ct.IsCancellationRequested || ws.State != WebSocketState.Open) { }
        catch (WebSocketException) { }
        finally { Interlocked.Decrement(ref _controls); }
    }

    private static async Task DrainAsync(WebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[4096];
        try
        {
            while (ws.State == WebSocketState.Open)
                if ((await ws.ReceiveAsync(buffer, ct)).MessageType == WebSocketMessageType.Close) return;
        }
        catch (Exception) { }
    }

    /// <summary><see cref="BridgeProtocol.TvFeed"/> <c>?lang=</c>: Azure's stream of one language's TV feed.</summary>
    public async Task FeedAsync(HttpContext ctx)
    {
        var feed = FeedFor(BridgeProtocol.NormalizeLang(ctx.Request.Query["lang"].FirstOrDefault()));
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        WebSocket? replaced;
        lock (feed.Gate)
        {
            replaced = feed.Upstream;
            feed.Upstream = ws;
            feed.Hello = feed.Session = feed.Standings = feed.FullViews = null;
            feed.Feeds++;
            feed.Up.TrySetResult();
        }
        replaced?.Abort();
        _log.LogInformation("TV feed '{Lang}' from Azure open ({Clients} TVs)", feed.Lang, feed.Clients.Count);
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(buffer, ctx.RequestAborted);
                if (r.MessageType == WebSocketMessageType.Close) break;
                ms.Write(buffer, 0, r.Count);
                if (ms.Length > BridgeProtocol.MaxTvMessage) break;
                if (!r.EndOfMessage) continue;
                if (r.MessageType == WebSocketMessageType.Text) Relay(feed, ms.GetBuffer().AsSpan(0, (int)ms.Length));
                ms.SetLength(0);
            }
        }
        catch (Exception) when (ctx.RequestAborted.IsCancellationRequested || ws.State != WebSocketState.Open) { }
        catch (WebSocketException) { }
        finally
        {
            List<WsPipe>? orphans = null;
            lock (feed.Gate)
            {
                if (feed.Upstream == ws)
                {
                    feed.Upstream = null;
                    feed.Up = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    feed.Hello = feed.Session = feed.Standings = feed.FullViews = null;
                    orphans = [.. feed.Clients];
                }
            }
            if (orphans is not null)
            {
                foreach (var pipe in orphans) pipe.Close("reconnecting", FeedLostCode);
                _log.LogInformation("TV feed '{Lang}' from Azure ended; {Count} TVs told to reconnect", feed.Lang, orphans.Count);
            }
        }
    }

    private static void Relay(Feed feed, ReadOnlySpan<byte> utf8)
    {
        var (kind, full) = Classify(utf8);
        var text = Encoding.UTF8.GetString(utf8);
        Interlocked.Increment(ref feed.Messages);
        Interlocked.Add(ref feed.Bytes, utf8.Length);
        lock (feed.Gate)
        {
            switch (kind)
            {
                case "hello": feed.Hello = text; break;
                case "session": feed.Session = text; break;
                case "standings": feed.Standings = text; break;
                case "views" when full: feed.FullViews = text; break;
            }
            foreach (var pipe in feed.Clients) pipe.Send(text);
        }
    }

    /// <summary>The kind of a TV message (<c>{t:'tv', kind, ..., full}</c>), read from its first properties only; for other
    /// messages (<c>say</c>) their <c>t</c>.</summary>
    internal static (string? Kind, bool Full) Classify(ReadOnlySpan<byte> utf8)
    {
        try
        {
            var r = new Utf8JsonReader(utf8);
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) return (null, false);
            string? t = null, kind = null;
            bool? full = null;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                var name = r.GetString();
                if (!r.Read()) break;
                switch (name)
                {
                    case "t": t = r.TokenType == JsonTokenType.String ? r.GetString() : null; break;
                    case "kind": kind = r.TokenType == JsonTokenType.String ? r.GetString() : null; break;
                    case "full": full = r.TokenType == JsonTokenType.True; break;
                    default: r.Skip(); break;
                }
                if (t is not null && t != "tv") return (t, false);
                if (t is not null && kind is not null && (kind != "views" || full is not null)) break;
            }
            return t == "tv" ? (kind, full == true) : (t, false);
        }
        catch (JsonException) { return (null, false); }
    }

    // ---------------------------------------------------------------- local TVs

    /// <summary><c>/online/ws?role=tv&amp;lang=</c> on the local address: a TV view of the intranet.</summary>
    public async Task ClientAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        if (ctx.Request.Query["role"].FirstOrDefault() != "tv") { ctx.Response.StatusCode = 404; return; }    // TV only: no playing here
        var feed = FeedFor(BridgeProtocol.NormalizeLang(ctx.Request.Query["lang"].FirstOrDefault()));
        Demand(feed);
        if (Clients >= _options.Options.TvMaxClients) { ctx.Response.StatusCode = 503; return; }
        Task up;
        lock (feed.Gate) up = feed.Upstream is null ? feed.Up.Task : Task.CompletedTask;
        try { await up.WaitAsync(HoldUpstream, ctx.RequestAborted); }
        catch (TimeoutException)
        {
            ctx.Response.StatusCode = 503;
            ctx.Response.Headers.RetryAfter = "5";
            return;
        }
        catch (OperationCanceledException) { return; }
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        var pipe = new WsPipe(ws);
        Interlocked.Increment(ref _clients);
        lock (feed.Gate)
        {
            if (feed.Upstream is null) pipe.Close("reconnecting", FeedLostCode);      // lost in between: come back
            else
            {
                foreach (var cached in new[] { feed.Hello, feed.Session, feed.Standings, feed.FullViews })
                    if (cached is not null) pipe.Send(cached);
            }
            feed.Clients.Add(pipe);
        }
        try { await pipe.RunAsync(_ => { }, ctx.RequestAborted); }
        finally
        {
            lock (feed.Gate) feed.Clients.Remove(pipe);
            Interlocked.Decrement(ref _clients);
            Demand(feed);
        }
    }

    // ---------------------------------------------------------------- the page and its HTTP calls

    /// <summary>The local routes: the forced TV page, its socket, the few API calls the TV view makes, and the static files.</summary>
    public void Map(WebApplication app, OnlineOptions options)
    {
        // the page always opens as the TV view: http://aiservices/PartyElephant/ -> /PartyElephant/?tv=1
        app.Use(async (ctx, next) =>
        {
            var p = ctx.Request.Path;
            if ((HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method))
                && (!p.HasValue || p == "/" || p.Equals("/index.html", StringComparison.OrdinalIgnoreCase)) && ctx.Request.Query["tv"] != "1")
            {
                var query = ctx.Request.Query.Where(kv => kv.Key is not ("tv" or "room"))
                    .SelectMany(kv => kv.Value.Select(v => KeyValuePair.Create(kv.Key, v)))
                    .Append(KeyValuePair.Create("tv", (string?)"1"));
                ctx.Response.Headers.CacheControl = "no-store";
                ctx.Response.Redirect(ctx.Request.PathBase + "/" + QueryString.Create(query));
                return;
            }
            if (p.StartsWithSegments("/api/online")) ctx.Response.Headers.CacheControl = "no-store";
            await next();
        });
        app.Map("/online/ws", (HttpContext ctx) => ClientAsync(ctx));
        app.MapGet("/api/online/config", () =>
        {
            var hello = _feeds.Values.Select(f => f.Hello).FirstOrDefault(h => h is not null);
            JsonElement? minigames = null;
            if (hello is not null)
                try { using var doc = JsonDocument.Parse(hello); if (doc.RootElement.TryGetProperty("minigames", out var m)) minigames = m.Clone(); } catch (JsonException) { }
            return Results.Ok(new { tmcAuth = false, minigames, voice = true, tvOnly = true });
        });
        app.MapGet("/api/online/tv/state", () =>
            _feeds.Values.Select(f => f.Session).FirstOrDefault(s => s is not null) is { } session
                ? Results.Text(session, "application/json") : Results.NotFound());
        app.MapGet("/api/online/auth/me", () => Results.Json(new { ok = false, signedIn = false, tvOnly = true }, statusCode: 401));
        app.MapGet("/api/online/speech/{file}", SpeechAsync);
        app.Map("/api/online/{**rest}", () => Results.Json(new { ok = false, error = "tvOnly" }, statusCode: 404));
        app.Map("/admin/{**rest}", () => Results.NotFound());
        OnlineApp.ServeStatic(app, options, admin: false);
    }

    private async Task<IResult> SpeechAsync(string file, HttpContext http, CancellationToken ct)
    {
        if (!file.EndsWith(".ogg", StringComparison.Ordinal)) return Results.NotFound();
        var clip = file[..^4];
        if (clip.Length is 0 or > 128 || !clip.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')) return Results.NotFound();
        if (_options.PublicUrl is null) return Results.NotFound();
        if (!_clips.TryGetValue(clip, out byte[]? data))
        {
            var fetch = _clipFetches.GetOrAdd(clip, c => FetchClipAsync(c));
            try { data = await fetch.WaitAsync(ct); }
            finally { if (fetch.IsCompleted) _clipFetches.TryRemove(KeyValuePair.Create(clip, fetch)); }
        }
        if (data is null) return Results.NotFound();
        http.Response.Headers.CacheControl = "public, max-age=86400";
        return Results.Bytes(data, "audio/ogg");
    }

    private async Task<byte[]?> FetchClipAsync(string clip)
    {
        try
        {
            using var answer = await _clipHttp.Value.GetAsync(_options.PublicUrl + "api/online/speech/" + clip + ".ogg", HttpCompletionOption.ResponseHeadersRead);
            if (!answer.IsSuccessStatusCode) return null;
            var data = await BridgeProxy.ReadLimitedAsync(await answer.Content.ReadAsStreamAsync(), 8 * 1024 * 1024, CancellationToken.None);
            if (data is not null) _clips.Set(clip, data, new MemoryCacheEntryOptions { Size = data.Length, SlidingExpiration = TimeSpan.FromHours(2) });
            return data;
        }
        catch (Exception ex)
        {
            _log.LogWarning("TV relay: speech clip {Clip} not fetched: {Message}", clip, ex.Message);
            return null;
        }
    }
}
