using System.Net;
using System.Text;

namespace PartyElephant.Tests;

/// <summary>
/// A fake HTTP server on a free loopback port for the endpoint tests: stands in for the OpenAI Responses API, the
/// Anthropic Messages API and the GPU speech server's /health. Records every request; replies are scripted.
/// </summary>
public sealed class FakeModelServer : IDisposable
{
    public sealed record Seen(string Method, string Path, Dictionary<string, string> Headers, string Body);
    public sealed record Reply(int Status = 200, string Body = "", int DelayMs = 0);

    private readonly HttpListener _l = new();
    private readonly CancellationTokenSource _stop = new();
    public List<Seen> Requests { get; } = [];
    /// <summary>Decides every reply; the default answers each path with a plausible success.</summary>
    public Func<Seen, Reply> Handler { get; set; }
    public int Port { get; }
    public Uri Base => new($"http://127.0.0.1:{Port}/v1/");
    public Uri Root => new($"http://127.0.0.1:{Port}/");

    public FakeModelServer(string text = "ok")
    {
        Handler = r => r.Path switch
        {
            "/v1/responses" => new Reply(200, ResponsesJson(text)),
            "/v1/messages" => new Reply(200, MessagesJson(text)),
            "/health" => new Reply(200, "{\"models_ready\":true}"),
            _ => new Reply(404, "{}"),
        };
        for (int tries = 0; ; tries++)
        {
            int port = new Random().Next(20000, 40000);
            try
            {
                _l.Prefixes.Clear();
                _l.Prefixes.Add($"http://127.0.0.1:{port}/");
                _l.Start();
                Port = port;
                break;
            }
            catch (HttpListenerException) when (tries < 30) { }
        }
        _ = Task.Run(Loop);
    }

    public static string ResponsesJson(string text) => System.Text.Json.JsonSerializer.Serialize(new
    {
        id = "resp_1", status = "completed",
        output = new object[] { new { type = "reasoning", summary = Array.Empty<object>() }, new { type = "message", role = "assistant", content = new[] { new { type = "output_text", text } } } },
        usage = new { input_tokens = 120, output_tokens = 40 },
    });

    public static string MessagesJson(string text) => System.Text.Json.JsonSerializer.Serialize(new
    {
        id = "msg_1", type = "message", role = "assistant", content = new[] { new { type = "text", text } },
        usage = new { input_tokens = 100, output_tokens = 30 },
    });

    /// <summary>An Anthropic answer with a web search: a preamble text, the search calls, their results (the given URLs) and the final text.</summary>
    public static string SearchMessagesJson(string finalText, IEnumerable<string> resultUrls, int searches = 2, int inTok = 40000, int outTok = 2000)
    {
        var blocks = new List<object> { new { type = "text", text = "I'll search now." } };
        for (int i = 0; i < searches; i++) blocks.Add(new { type = "server_tool_use", id = "srvtoolu_" + i, name = "web_search", input = new { query = "q" + i } });
        blocks.Add(new { type = "web_search_tool_result", tool_use_id = "srvtoolu_0", content = resultUrls.Select(u => new { type = "web_search_result", url = u, title = "t", page_age = "1 day" }).ToArray() });
        blocks.Add(new { type = "text", text = finalText });
        return System.Text.Json.JsonSerializer.Serialize(new { id = "msg_s", type = "message", role = "assistant", content = blocks, usage = new { input_tokens = inTok, output_tokens = outTok } });
    }

    private async Task Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _l.GetContextAsync(); }
            catch { return; }
            _ = Task.Run(async () =>
            {
                try
                {
                    string body = "";
                    if (ctx.Request.HasEntityBody) { using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8); body = await sr.ReadToEndAsync(); }
                    var headers = ctx.Request.Headers.AllKeys.Where(k => k is not null).ToDictionary(k => k!.ToLowerInvariant(), k => ctx.Request.Headers[k!] ?? "");
                    var seen = new Seen(ctx.Request.HttpMethod, ctx.Request.Url!.AbsolutePath, headers, body);
                    lock (Requests) Requests.Add(seen);
                    var reply = Handler(seen);
                    if (reply.DelayMs > 0) await Task.Delay(reply.DelayMs);
                    ctx.Response.StatusCode = reply.Status;
                    ctx.Response.ContentType = "application/json";
                    var bytes = Encoding.UTF8.GetBytes(reply.Body);
                    await ctx.Response.OutputStream.WriteAsync(bytes);
                    ctx.Response.Close();
                }
                catch { try { ctx.Response.Abort(); } catch { } }
            });
        }
    }

    public Seen[] Seen_() { lock (Requests) return [.. Requests]; }

    public void Dispose()
    {
        _stop.Cancel();
        try { _l.Stop(); _l.Close(); } catch { }
    }
}
