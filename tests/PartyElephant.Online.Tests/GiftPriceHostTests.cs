using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using PartyElephant.Online.Bridge;

namespace PartyElephant.Online.Tests;

/// <summary>The party laptop's gift price lookup (POST /api/online/host/gift-price) against a fake model gateway.</summary>
public sealed class GiftPriceHostTests
{
    [Fact]
    public void Bridge_route_maps_only_the_gateway_responses_call()
    {
        Assert.Equal(BridgeProtocol.GatewayResponses, BridgeProtocol.MapRoute("gateway", "POST", "/v1/responses"));
        Assert.Null(BridgeProtocol.MapRoute("gateway", "GET", "/v1/responses"));
        Assert.Null(BridgeProtocol.MapRoute("gateway", "POST", "/v1/chat/completions"));
        Assert.Null(BridgeProtocol.MapRoute("directory", "POST", "/v1/responses"));
    }

    [Fact]
    public async Task Host_gift_price_calls_the_configured_gateway()
    {
        // a fake gateway on a free port, answering one streamed Responses reply
        using var listener = new HttpListener();
        int port;
        using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        string? gatewayBody = null, gatewayPath = null;
        var serve = Task.Run(async () =>
        {
            var ctx = await listener.GetContextAsync();
            gatewayPath = ctx.Request.Url!.AbsolutePath;
            using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            gatewayBody = await reader.ReadToEndAsync();
            string sse = "data: {\"type\":\"response.completed\",\"response\":{\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"{\\\"items\\\":[{\\\"nameZh\\\":\\\"x\\\",\\\"nameEn\\\":\\\"Mug\\\",\\\"quantity\\\":1,\\\"lowTwd\\\":350,\\\"highTwd\\\":590,\\\"confidence\\\":0.9}]}\"}]}]}}\n";
            byte[] bytes = Encoding.UTF8.GetBytes(sse);
            ctx.Response.ContentType = "text/event-stream";
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        });
        try
        {
            await using var server = await TestServer.StartAsync(TestServer.DefaultHost, extra: new Dictionary<string, string?>
            {
                ["Gateway:Url"] = $"http://127.0.0.1:{port}/v1",
            });
            using var c = server.Client();
            // no host key: refused before anything else
            var refused = await c.PostAsJsonAsync("api/online/host/gift-price", new { model = "gpt-6.1-terra", effort = "low", image = "AAAA" });
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            c.DefaultRequestHeaders.Add("X-PE-Host-Key", TestServer.HostKey);
            var r = await c.PostAsJsonAsync("api/online/host/gift-price", new { model = "gpt-6.1-terra", effort = "low", image = "AAAA" });
            r.EnsureSuccessStatusCode();
            var body = await r.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(body.GetProperty("ok").GetBoolean());
            var item = body.GetProperty("items")[0];
            Assert.Equal("Mug", item.GetProperty("nameEn").GetString());
            Assert.Equal(350, item.GetProperty("lowTwd").GetInt32());
            await serve.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("/v1/responses", gatewayPath);
            Assert.Contains("input_image", gatewayBody);
            Assert.Contains("gpt-6.1-terra", gatewayBody);
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public async Task Host_gift_price_without_a_gateway_is_not_configured()
    {
        await using var server = await TestServer.StartAsync();
        using var c = server.Client();
        c.DefaultRequestHeaders.Add("X-PE-Host-Key", TestServer.HostKey);
        var r = await c.PostAsJsonAsync("api/online/host/gift-price", new { model = "gpt-6.1-terra", effort = "low", image = "AAAA" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("notConfigured", body.GetProperty("error").GetString());
    }
}
