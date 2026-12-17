using System.Net;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PartyElephant.Online.Bridge;

namespace PartyElephant.Online.Tests;

/// <summary>The intranet bridge's shared rules (Bridge/BridgeProtocol.cs) and the agent mode (Online:Mode=bridge) without a link.
/// The full link, outages and the TV relay run in deploy/bridge-harness.</summary>
public class BridgeTests
{
    [Theory]
    [InlineData("directory", "POST", "/directory/v1/verify", BridgeProtocol.DirectoryVerify)]
    [InlineData("directory", "post", "/directory/v1/verify/", BridgeProtocol.DirectoryVerify)]
    [InlineData("directory", "GET", "/directory/v1/health", BridgeProtocol.DirectoryHealth)]
    [InlineData("tts", "POST", "/v1/audio/speech", BridgeProtocol.TtsSpeech)]
    [InlineData("directory", "GET", "/directory/v1/verify", null)]
    [InlineData("directory", "POST", "/directory/v1/users", null)]
    [InlineData("directory", "POST", "/v1/audio/speech", null)]
    [InlineData("tts", "POST", "/directory/v1/verify", null)]
    [InlineData("tts", "GET", "/v1/audio/speech", null)]
    [InlineData("tts", "POST", "/v1/models", null)]
    [InlineData("other", "POST", "/directory/v1/verify", null)]
    public void Only_the_allow_listed_routes_map(string client, string method, string path, string? route) =>
        Assert.Equal(route, BridgeProtocol.MapRoute(client, method, path));

    [Theory]
    [InlineData("zh-TW", "zh-TW")]
    [InlineData("en", "en")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("../x", "")]
    [InlineData("en&role=phone", "")]
    [InlineData("abcdefghijklmnop", "")]
    public void Languages_are_normalized(string? input, string expected) => Assert.Equal(expected, BridgeProtocol.NormalizeLang(input));

    [Theory]
    [InlineData("{\"t\":\"tv\",\"kind\":\"hello\",\"online\":true}", "hello", false)]
    [InlineData("{\"t\":\"tv\",\"kind\":\"views\",\"game\":\"rally\",\"k\":3,\"practice\":false,\"full\":true,\"views\":[{\"id\":1}]}", "views", true)]
    [InlineData("{\"t\":\"tv\",\"kind\":\"views\",\"game\":\"rally\",\"k\":3,\"cam\":{\"focus\":2},\"full\":false,\"views\":[]}", "views", false)]
    [InlineData("{\"t\":\"say\",\"seat\":\"pbp\",\"clip\":\"x\"}", "say", false)]
    [InlineData("not json", null, false)]
    public void Tv_messages_are_classified_from_their_first_properties(string json, string? kind, bool full) =>
        Assert.Equal((kind, full), TvRelay.Classify(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public async Task Bridge_mode_runs_no_game_and_serves_only_the_tv_view_locally()
    {
        var dataDir = TestPaths.NewDataDir();
        var app = OnlineApp.Build([], b =>
        {
            b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Online:Mode"] = "bridge",
                ["Online:DataDir"] = dataDir,
                ["Online:Url"] = "http://127.0.0.1:0",
                ["Online:WebRoot"] = Path.Combine(dataDir, "no-web"),
                ["Directory:Key"] = "k",
                ["Tts:Key"] = "k",
            });
            b.Logging.ClearProviders();
        });
        await app.StartAsync();
        try
        {
            Assert.Null(app.Services.GetService<PartyElephant.Online.Hosting.OnlineGameHost>());
            Assert.DoesNotContain(app.Services.GetServices<IHostedService>(), s => s.GetType().Name.Contains("Game"));
            var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var root = addr.TrimEnd('/') + "/PartyElephant";
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            var health = await http.GetStringAsync(root + "/api/health");
            Assert.Contains("\"mode\":\"bridge\"", health);
            Assert.DoesNotContain("\"k\"", health);
            var page = await http.GetAsync(root + "/?room=ABCD");
            Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
            Assert.Equal("/PartyElephant/?tv=1", page.Headers.Location?.ToString());
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(root + "/api/online/auth/me")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(root + "/api/online/me/prefs")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync(root + "/api/online/auth/signin", new StringContent("{}"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync(root + "/bridge/directory/verify", new StringContent("{}"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync(addr.TrimEnd('/') + "/bridge/directory/verify", new StringContent("{}"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(root + "/admin/")).StatusCode);
            using var phone = new ClientWebSocket();
            await Assert.ThrowsAnyAsync<WebSocketException>(() => phone.ConnectAsync(new Uri(root.Replace("http://", "ws://") + "/online/ws"), CancellationToken.None));
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
            try { Directory.Delete(dataDir, true); } catch { }
        }
    }
}
