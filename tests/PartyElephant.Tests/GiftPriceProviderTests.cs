using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Server.Photos;

namespace PartyElephant.Tests;

/// <summary>The gift price provider settings (host menu model settings) and the non-Codex lookup paths.</summary>
public sealed class GiftPriceProviderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_gift_provider_tests", Guid.NewGuid().ToString("N"));
    public GiftPriceProviderTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private EndpointStore NewStore() => new(Path.Combine(_dir, "endpoints.json"), new DpapiKeyProtector());

    private sealed class FakeHandler(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(string Url, string Body, string? HostKey, string? Auth)> Calls = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            string body = req.Content is null ? "" : await req.Content.ReadAsStringAsync(ct);
            Calls.Add((req.RequestUri!.ToString(), body,
                req.Headers.TryGetValues("X-PE-Host-Key", out var h) ? string.Join(",", h) : null,
                req.Headers.Authorization?.ToString()));
            return answer(req, body);
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private string ImageFile()
    {
        string path = Path.Combine(_dir, "gift.jpg");
        File.WriteAllBytes(path, [0xff, 0xd8, 0xff, 0xd9]);
        return path;
    }

    private ConfiguredGiftPricer Pricer(EndpointStore store, FakeHandler handler, string? hostKey = "host-key") =>
        new(store, new FakeGiftPricer(), () => "https://example.test/PartyElephant/", () => hostKey,
            NullLogger.Instance, new HttpClient(handler));

    [Fact]
    public void Defaults_are_codex_and_settings_round_trip()
    {
        var st = NewStore();
        Assert.Equal(GiftPriceProviders.Codex, st.Config.GiftPrice.Provider);
        Assert.Equal(GameSettings.DefaultGiftPriceModel, st.Config.GiftPrice.Model);
        st.Update(c => c with { GiftPrice = new GiftPriceSettings { Provider = "online", Model = "gpt-6.1-terra", Effort = "low" } });
        var again = NewStore();
        Assert.Equal("online", again.Config.GiftPrice.Provider);
        Assert.Equal("gpt-6.1-terra", again.Config.GiftPrice.Model);
        // junk is normalized back, never kept
        st.Update(c => c with { GiftPrice = new GiftPriceSettings { Provider = "bogus", Model = "bad model!", Effort = "extreme" } });
        Assert.Equal(GiftPriceProviders.Codex, st.Config.GiftPrice.Provider);
        Assert.Equal(GameSettings.DefaultGiftPriceModel, st.Config.GiftPrice.Model);
        Assert.Equal(GameSettings.DefaultGiftPriceEffort, st.Config.GiftPrice.Effort);
    }

    [Fact]
    public void Model_answer_parsing()
    {
        var items = GiftPriceModel.ParseItems("""{"items":[{"nameZh":"杯子","nameEn":"Mug","quantity":1,"lowTwd":350,"highTwd":590,"confidence":0.9}]}""");
        Assert.Single(items!);
        Assert.Equal(350, items![0].LowTwd);
        // a model that does not enforce the schema may answer nameZhTw (or variants) instead of nameZh
        var tw = GiftPriceModel.ParseItems("""{"items":[{"nameZhTw":"\u6a02\u9ad8","nameEn":"LEGO","quantity":1,"lowTwd":600,"highTwd":899,"confidence":0.8},{"name_zh":"\u676f\u5b50","nameEn":"Mug","quantity":2,"lowTwd":100,"highTwd":200,"confidence":0.7}]}""");
        Assert.Equal("\u6a02\u9ad8", tw![0].NameZh);
        Assert.Equal("\u676f\u5b50", tw[1].NameZh);
        Assert.Null(GiftPriceModel.ParseItems("no json here"));
        string sse = "event: response.completed\ndata: {\"type\":\"response.completed\",\"response\":{\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"{\\\"items\\\":[]}\"}]}]}}\n";
        Assert.Equal("{\"items\":[]}", GiftPriceModel.ResponsesStreamText(sse));
    }

    [Fact]
    public async Task Online_provider_calls_the_host_api_with_the_host_key()
    {
        var st = NewStore();
        st.Update(c => c with { GiftPrice = new GiftPriceSettings { Provider = "online", Model = "gpt-6.1-terra", Effort = "low" } });
        var handler = new FakeHandler((_, _) => Json(
            """{"ok":true,"model":"gpt-6.1-terra","items":[{"nameZh":"杯子","nameEn":"Mug","quantity":2,"lowTwd":350,"highTwd":590,"confidence":0.9}]}"""));
        var pricer = Pricer(st, handler);
        Assert.Null(pricer.Check());
        var r = await pricer.PriceAsync(ImageFile(), "ignored", "ignored", TimeSpan.FromSeconds(10), default);
        Assert.True(r.Ok);
        Assert.Single(r.Items);
        Assert.Equal(2, r.Items[0].Quantity);
        var call = Assert.Single(handler.Calls);
        Assert.Equal("https://example.test/PartyElephant/api/online/host/gift-price", call.Url);
        Assert.Equal("host-key", call.HostKey);
        using var doc = JsonDocument.Parse(call.Body);
        Assert.Equal("gpt-6.1-terra", doc.RootElement.GetProperty("model").GetString());
        Assert.True(doc.RootElement.GetProperty("image").GetString()!.Length > 0);
        // no host key: the self-test says so instead of failing every lookup
        Assert.Equal(ConfiguredGiftPricer.ProblemNoHostKey, Pricer(st, handler, hostKey: null).Check());
    }

    [Fact]
    public async Task OpenAi_slot_provider_calls_the_slot_address_with_the_photo()
    {
        var st = NewStore();
        st.Update(c => c with
        {
            OpenAi = c.OpenAi with { Enabled = true, Address = "http://127.0.0.1:18080/v1" },
            GiftPrice = new GiftPriceSettings { Provider = "openai", Model = "gpt-6.1-terra", Effort = "low" },
        });
        string sse = "data: {\"type\":\"response.completed\",\"response\":{\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"{\\\"items\\\":[{\\\"nameZh\\\":\\\"x\\\",\\\"nameEn\\\":\\\"Mug\\\",\\\"quantity\\\":1,\\\"lowTwd\\\":100,\\\"highTwd\\\":200,\\\"confidence\\\":0.8}]}\"}]}]}}\n";
        var handler = new FakeHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(sse, Encoding.UTF8, "text/event-stream") });
        var pricer = Pricer(st, handler);
        Assert.Null(pricer.Check());
        var r = await pricer.PriceAsync(ImageFile(), "ignored", "ignored", TimeSpan.FromSeconds(10), default);
        Assert.True(r.Ok);
        Assert.Equal(100, r.Items[0].LowTwd);
        var call = Assert.Single(handler.Calls);
        Assert.Equal("http://127.0.0.1:18080/v1/responses", call.Url);
        Assert.Contains("input_image", call.Body);
        Assert.Contains("gpt-6.1-terra", call.Body);
        // slot switched off: not configured
        st.Update(c => c with { OpenAi = c.OpenAi with { Enabled = false } });
        Assert.Equal(ConfiguredGiftPricer.ProblemNotConfigured, pricer.Check());
    }

}
