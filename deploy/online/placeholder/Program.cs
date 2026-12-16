// Placeholder for the PartyElephantOnline Windows service on aiservices (see the .csproj): answers
// /PartyElephant/api/health and echoes WebSocket messages at /PartyElephant/online/ws, behind the same path base,
// address and secrets file as the real service.
using System.Net.WebSockets;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseWindowsService(o => o.ServiceName = "PartyElephantOnline");
var app = builder.Build();
app.UsePathBase("/PartyElephant");
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

var started = DateTimeOffset.UtcNow;
var dataDir = Environment.GetEnvironmentVariable("PE_ONLINE_DATA") ?? @"C:\ProgramData\AIServices\PartyElephantOnline";

// Which secrets the service account can read (names only, never values).
object SecretsSeen()
{
    try
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dataDir, "secrets.json")));
        return doc.RootElement.EnumerateObject()
            .Where(s => s.Value.ValueKind == JsonValueKind.Object)
            .SelectMany(s => s.Value.EnumerateObject().Select(k => $"{s.Name}:{k.Name}"))
            .Order().ToArray();
    }
    catch (Exception e) { return "unreadable: " + e.GetType().Name; }
}

app.MapGet("/api/health", (HttpContext http) => Results.Json(new
{
    status = "ok",
    service = "PartyElephantOnline",
    placeholder = true,
    started,
    pathBase = http.Request.PathBase.Value,
    forwardedFor = http.Request.Headers["X-Forwarded-For"].ToString(),
    secrets = SecretsSeen(),
}));

app.Map("/online/ws", async (HttpContext http) =>
{
    if (!http.WebSockets.IsWebSocketRequest) { http.Response.StatusCode = 400; return; }
    using var ws = await http.WebSockets.AcceptWebSocketAsync();
    var buffer = new byte[16384];
    while (ws.State == WebSocketState.Open)
    {
        var r = await ws.ReceiveAsync(buffer, http.RequestAborted);
        if (r.MessageType == WebSocketMessageType.Close)
        {
            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
            break;
        }
        await ws.SendAsync(buffer.AsMemory(0, r.Count), r.MessageType, r.EndOfMessage, http.RequestAborted);
    }
});

app.Run();
