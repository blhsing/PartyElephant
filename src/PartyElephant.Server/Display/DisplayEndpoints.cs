using PartyElephant.Server.Game;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Persistence;

namespace PartyElephant.Server.Display;

/// <summary>ws://127.0.0.1:47800/display and GET /photos/{giftId}.jpg?size=thumb|full (PROTOCOL §3).</summary>
public static class DisplayEndpoints
{
    private sealed class WsDisplay(WsPipe pipe, string id) : IDisplayClient
    {
        public string Id { get; } = id;
        public void Send(string json) => pipe.Send(json);
        public void Close(string reason) => pipe.Close(reason);
    }

    private static int _next;

    public static void Map(WebApplication app, ServerOptions options)
    {
        string host = $"*:{options.DisplayPort}";

        app.Map("/display", async (HttpContext ctx, GameHost game) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            var pipe = new WsPipe(ws);
            var client = new WsDisplay(pipe, $"display:{Interlocked.Increment(ref _next)}");
            game.AddDisplay(client);
            try { await pipe.RunAsync(text => game.OnDisplayMessage(client, text), ctx.RequestAborted); }
            finally { game.RemoveDisplay(client); }
        }).RequireHost(host);

        // ?crop=1|0 forces a variant (history browser); default = what the current game shows for that gift.
        app.MapGet("/photos/{file}", (string file, string? size, string? crop, PhotoStore photos, GameHost game) =>
        {
            if (!file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
            var giftId = file[..^4];
            bool cropped = crop is "1" or "true" || (crop is null && game.GiftUsesCrop(giftId));
            var bytes = photos.Read(giftId, thumb: size != "full", cropped);
            return bytes is null ? Results.NotFound() : Results.File(bytes, "image/jpeg");
        }).RequireHost(host);

        app.MapGet("/health", () => Results.Ok(new { ok = true })).RequireHost(host);
    }
}
