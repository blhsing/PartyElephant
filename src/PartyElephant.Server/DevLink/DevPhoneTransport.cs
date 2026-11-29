using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.FileProviders;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Hosting;

namespace PartyElephant.Server.DevLink;

/// <summary>
/// Dev-only phone transport "dev": plain WebSocket at ws://127.0.0.1:47801/ws carrying the PROTOCOL §2 messages
/// (one JSON object per text frame), so the phone page and the whole game can be tested from a desktop browser
/// without Azure. ConnIds: "dev:N".
/// </summary>
public sealed class DevPhoneTransport(IPhoneLinkSink sink, ILogger<DevPhoneTransport> log) : IPhoneTransport
{
    private readonly ConcurrentDictionary<string, WsPipe> _pipes = new();
    private int _next;

    public string Kind => "dev";
    public bool Owns(string connId) => connId.StartsWith("dev:", StringComparison.Ordinal);

    public void Send(string connId, object message)
    {
        if (!_pipes.TryGetValue(connId, out var pipe)) return;
        string json = message is JsonElement el ? el.GetRawText() : JsonSerializer.Serialize(message, Core.CoreJson.Options);
        pipe.Send(json);
    }

    public void Close(string connId, string reason)
    {
        if (_pipes.TryGetValue(connId, out var pipe)) pipe.Close(reason);
    }

    public async Task HandleAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        var connId = $"dev:{Interlocked.Increment(ref _next)}";
        var pipe = new WsPipe(ws);
        _pipes[connId] = pipe;
        sink.OnConnected(connId, new PhoneLinkInfo("dev", ctx.Connection.RemoteIpAddress?.ToString(), ctx.Request.Headers.UserAgent.ToString()));
        log.LogInformation("dev phone {Conn} connected", connId);
        try
        {
            await pipe.RunAsync(text =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(text);
                    sink.OnMessage(connId, doc.RootElement);
                }
                catch (JsonException) { }
            }, ctx.RequestAborted);
        }
        finally
        {
            _pipes.TryRemove(connId, out _);
            sink.OnDisconnected(connId);
            log.LogInformation("dev phone {Conn} disconnected", connId);
        }
    }
}

/// <summary>Registers the dev transport and serves web/play (+ a tiny built-in test page at /__dev) on the dev port.</summary>
public sealed class DevLinkModule : IServerModule
{
    public bool Enabled(ServerOptions options) => options.Dev;

    public void ConfigureServices(WebApplicationBuilder builder, ServerOptions options)
    {
        var services = builder.Services;
        services.AddSingleton<DevPhoneTransport>();
        services.AddSingleton<IPhoneTransport>(sp => sp.GetRequiredService<DevPhoneTransport>());
    }

    public void ConfigureKestrel(KestrelServerOptions kestrel, ServerOptions options) => kestrel.ListenLocalhost(options.DevPort);

    public void Configure(WebApplication app, ServerOptions options)
    {
        var webRoot = options.ResolveWebRoot();
        app.Logger.LogInformation("Dev transport on http://localhost:{Port}/ (web root: {Root})", options.DevPort, webRoot ?? "none");
        // Non-terminal branch: requests not handled here fall through to endpoints mapped with
        // RequireHost("*:{DevPort}") (e.g. the transport module's /api/play).
        app.UseWhen(ctx => ctx.Connection.LocalPort == options.DevPort, branch =>
        {
            branch.Use(async (ctx, next) =>
            {
                if (ctx.Request.Path == "/ws")
                {
                    await ctx.RequestServices.GetRequiredService<DevPhoneTransport>().HandleAsync(ctx);
                    return;
                }
                // Root serves web/play/index.html; until the phone page exists, the built-in test phone.
                if (ctx.Request.Path == "/__dev" ||
                    (ctx.Request.Path == "/" && (webRoot is null || !File.Exists(Path.Combine(webRoot, "index.html")))))
                {
                    ctx.Response.ContentType = "text/html; charset=utf-8";
                    await ctx.Response.WriteAsync(DevPage.Html);
                    return;
                }
                await next();
            });
            if (webRoot is not null)
            {
                var files = new PhysicalFileProvider(webRoot);
                branch.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
                branch.UseStaticFiles(new StaticFileOptions
                {
                    FileProvider = files,
                    ServeUnknownFileTypes = false,
                    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-store",
                });
            }
        });
    }
}
