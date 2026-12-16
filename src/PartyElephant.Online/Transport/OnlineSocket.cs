using System.Text.Json;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Transport;

/// <summary>
/// The online WebSocket <c>/PartyElephant/online/ws</c> (contract "WebSocket"; modelled on the party server's dev phone transport):
/// one JSON object per text frame, the phone protocol of docs/PROTOCOL.md §2 plus <c>watch</c> and <c>say</c>. <c>?role=tv</c> opens the
/// TV-view feed (no sign-in needed). A player signs in with the <c>pe_auth</c> cookie, <c>?auth=</c> or <c>hello.auth</c>.
/// </summary>
public sealed class OnlineSocket(OnlineGameHost host, TmcAuth auth, PlayerStore store, ILogger<OnlineSocket> log)
{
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
