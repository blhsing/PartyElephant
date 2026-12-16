using System.Text.Json;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Transport;

/// <summary>
/// The online WebSocket <c>/PartyElephant/online/ws</c> (contract "WebSocket"; modelled on the party server's dev phone transport):
/// one JSON object per text frame, the phone protocol of docs/PROTOCOL.md §2 plus <c>watch</c> and <c>say</c>. <c>?role=tv</c> opens the
/// TV-view feed (no sign-in needed). A player signs in with the <c>pe_auth</c> cookie or <c>?auth=</c>; a phone socket without
/// either is closed with 4401 (TMC mode). The phone's keep-alive <c>{t:'ping', at}</c> is answered with <c>{t:'pong', at}</c>.
/// </summary>
public sealed class OnlineSocket(OnlineGameHost host, TmcAuth auth, PlayerStore store, Microsoft.Extensions.Options.IOptions<OnlineOptions> options,
    ILogger<OnlineSocket> log)
{
    /// <summary>Close code for a phone socket without a valid sign-in (the page signs in again).</summary>
    public const int AuthCloseCode = 4401;

    private sealed class Link(WsPipe pipe) : IOnlineLink
    {
        public void Send(string json) => pipe.Send(json);
        public void Close(string reason) => pipe.Close(reason);
    }

    public async Task HandleAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        var role = ctx.Request.Query["role"].FirstOrDefault() == "tv" ? OnlineRole.Tv : OnlineRole.Phone;
        var identity = role == OnlineRole.Phone ? auth.FromRequest(ctx) : null;
        PlayerPrefs? prefs = null;
        bool banned = false;
        if (identity is not null)
        {
            try { banned = store.IsBanned(identity.EmployeeId); prefs = store.GetPrefs(identity.EmployeeId); }
            catch (Exception ex) { log.LogWarning(ex, "player store read failed"); }
        }
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        if (role == OnlineRole.Phone && identity is null && options.Value.RequireTmcAuth)
        {
            // not signed in (or the session expired): close 4401, the page shows the sign-in form (spectators use ?role=tv)
            try { await ws.CloseOutputAsync((System.Net.WebSockets.WebSocketCloseStatus)AuthCloseCode, "auth", ctx.RequestAborted); } catch { }
            return;
        }
        var pipe = new WsPipe(ws);
        var info = new OnlineConnInfo(role, TmcAuth.ClientAddress(ctx), ctx.Request.Headers.UserAgent.ToString(), identity, prefs, banned,
            ctx.Request.Query["lang"].FirstOrDefault());
        var connId = host.Connect(new Link(pipe), info);
        if (connId is null) return;
        log.LogInformation("{Role} {Conn} connected{Who}", role, connId, identity is null ? "" : " (signed in)");
        try
        {
            await pipe.RunAsync(text =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(text);
                    host.OnMessage(connId, doc.RootElement, auth.Validate);
                }
                catch (JsonException) { }
            }, ctx.RequestAborted);
        }
        finally
        {
            host.OnDisconnected(connId);
            log.LogInformation("{Role} {Conn} disconnected", role, connId);
        }
    }
}
