using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public sealed class CoreEndpointTests : IDisposable
{
    // fake keys only; the tests never touch a real key or Rushiamy's real file
    private const string FakeKeyA = "sk-test-FAKE-key-0001", FakeKeyB = "fake-anthropic-key-0002";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_endpoint_tests", Guid.NewGuid().ToString("N"));
    private readonly DpapiKeyProtector _dpapi = new();
    private readonly HttpClient _http = new();

    public CoreEndpointTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        _http.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private EndpointStore NewStore(string name = "endpoints.json") => new(Path.Combine(_dir, name), _dpapi);

    private static void OpenAiOn(EndpointStore st, Uri baseUri, string reasoning = "low") =>
        st.Update(c => c with { OpenAi = c.OpenAi with { Enabled = true, Address = baseUri.ToString(), Model = "gpt-6-luna", Reasoning = reasoning } });

    private static void AnthropicOn(EndpointStore st, Uri baseUri, string reasoning = "off") =>
        st.Update(c => c with { Anthropic = c.Anthropic with { Enabled = true, Address = baseUri.ToString(), Model = "claude-haiku-5-5", Reasoning = reasoning } });

    // ---------------------------------------------------------------- store and keys

    [Fact]
    public void Everything_is_off_by_default_and_nothing_is_ready()
    {
        var st = NewStore();
        Assert.All(SlotIds.All, id => Assert.False(st.Config.Slot(id).Enabled));
        Assert.Null(st.Config.BanterWriter());
        Assert.Null(st.Config.ResearchWriter());
        Assert.Equal(SlotIds.OpenAi, st.Config.BanterSlot);
        Assert.Equal("gpt-6-luna", st.Config.OpenAi.Model);
        Assert.Equal("low", st.Config.OpenAi.Reasoning);
        Assert.False(File.Exists(st.Path));          // nothing is written until something changes
    }

    [Fact]
    public void Dpapi_round_trips_and_the_blob_is_not_the_key()
    {
        string blob = _dpapi.Protect(FakeKeyA);
        Assert.DoesNotContain(FakeKeyA, blob);
        Assert.Equal(FakeKeyA, _dpapi.Unprotect(blob));
        Assert.NotEqual(blob, _dpapi.Protect(FakeKeyA).Replace("x", "y") + "x");   // sanity: blobs are opaque text
        Assert.Null(_dpapi.Unprotect("bm90IGEgZHBhcGkgYmxvYg=="));
        Assert.Null(_dpapi.Unprotect("%%% not base64"));
        // a blob made without our extra secret (another program's) is not readable as ours
        string foreign = _dpapi.Protect(FakeKeyA, withEntropy: false);
        Assert.Null(_dpapi.Unprotect(foreign));
        Assert.Equal(FakeKeyA, _dpapi.Unprotect(foreign, withEntropy: false));
    }

    [Fact]
    public void Key_is_stored_encrypted_survives_a_reload_and_never_shows_in_the_file()
    {
        var st = NewStore();
        st.SetKey(SlotIds.OpenAi, FakeKeyA);
        st.SetKey(SlotIds.Anthropic, FakeKeyB);
        string file = File.ReadAllText(st.Path);
        Assert.DoesNotContain(FakeKeyA, file);
        Assert.DoesNotContain(FakeKeyB, file);
        Assert.Contains("protectedKey", file);
        Assert.False(File.Exists(st.Path + ".tmp"));
        var again = NewStore();
        Assert.True(again.HasKey(SlotIds.OpenAi));
        Assert.Equal(FakeKeyA, again.GetKey(SlotIds.OpenAi));
        Assert.Equal(FakeKeyB, again.GetKey(SlotIds.Anthropic));
        Assert.False(again.HasKey(SlotIds.Gpu));
        Assert.Null(again.GetKey(SlotIds.Gpu));
        again.SetKey(SlotIds.OpenAi, "  ");
        Assert.False(again.HasKey(SlotIds.OpenAi));
        Assert.False(NewStore().HasKey(SlotIds.OpenAi));
    }

    [Fact]
    public void Editing_the_slots_never_changes_a_stored_key_and_values_are_normalized()
    {
        var st = NewStore();
        st.SetKey(SlotIds.OpenAi, FakeKeyA);
        st.Update(c => c with { OpenAi = c.OpenAi with { Model = "  gpt-x ", Reasoning = "weird", ProtectedKey = "tampered" }, BanterSlot = "gpu" });
        Assert.Equal("gpt-x", st.Config.OpenAi.Model);
        Assert.Equal("low", st.Config.OpenAi.Reasoning);
        Assert.Equal(SlotIds.OpenAi, st.Config.BanterSlot);       // the GPU slot cannot write text yet
        Assert.Equal(FakeKeyA, st.GetKey(SlotIds.OpenAi));
        int changes = 0;
        st.Changed += () => changes++;
        st.Update(c => c with { ResearchSlot = SlotIds.OpenAi });
        Assert.Equal(1, changes);
    }

    [Fact]
    public void A_damaged_file_gives_the_defaults()
    {
        File.WriteAllText(Path.Combine(_dir, "bad.json"), "{ nope");
        var st = NewStore("bad.json");
        Assert.False(st.Config.OpenAi.Enabled);
        Assert.Equal("gpt-6-luna", st.Config.OpenAi.Model);
    }

    [Fact]
    public void Addresses_must_be_https_or_this_computer_and_carry_no_password()
    {
        Assert.NotNull(EndpointAddress.Normalize("https://api.openai.com/v1"));
        Assert.Equal("https://api.openai.com/v1/", EndpointAddress.Normalize("api.openai.com/v1")!.ToString());
        Assert.NotNull(EndpointAddress.Normalize("http://127.0.0.1:18080/v1"));
        Assert.NotNull(EndpointAddress.Normalize("http://localhost:18080/v1"));
        Assert.Null(EndpointAddress.Normalize("http://example.com/v1"));            // a key never goes out in the clear
        Assert.Null(EndpointAddress.Normalize("https://user:pw@example.com/v1"));
        Assert.Null(EndpointAddress.Normalize("ftp://example.com"));
        Assert.Null(EndpointAddress.Normalize("   "));
        Assert.Equal("http://aiml03:8700/", EndpointAddress.Normalize("aiml03:8700", allowLanHttp: true)!.ToString());
        Assert.NotNull(EndpointAddress.Normalize("http://192.168.0.5:8700", allowLanHttp: true));
    }

    // ---------------------------------------------------------------- import

    private string RushiamyFile(string? openAiKey, string? anthropicKey, bool foreignBlob = true)
    {
        string Blob(string? k) => k is null ? "" : _dpapi.Protect(k, withEntropy: false);
        var path = Path.Combine(_dir, "openai-model.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["UseOpenAI"] = true, ["UseAnthropic"] = true,
            ["AnthropicEndpoint"] = "http://127.0.0.1:18080/v1", ["AnthropicModel"] = "claude-haiku-5-5", ["AnthropicProtectedKey"] = Blob(anthropicKey),
            ["Endpoint"] = "https://gateway.example.test/v1", ["Model"] = "gpt-6-luna-x", ["ProtectedKey"] = Blob(openAiKey), ["LocalModel"] = "8B",
        }));
        return path;
    }

    [Fact]
    public void Nothing_is_imported_unless_the_import_is_asked_for()
    {
        RushiamyFile(FakeKeyA, FakeKeyB);
        var st = NewStore();
        Assert.False(st.HasKey(SlotIds.OpenAi));
        Assert.Equal("https://api.openai.com/v1", st.Config.OpenAi.Address);
        Assert.False(st.Config.OpenAi.Enabled);
    }

    [Fact]
    public void Import_copies_endpoints_models_and_keys_and_reencrypts_but_leaves_the_switches_off()
    {
        var file = RushiamyFile(FakeKeyA, FakeKeyB);
        var st = NewStore();
        var r = st.ImportFromRushiamy(file);
        Assert.True(r.FileFound);
        Assert.Equal([SlotIds.OpenAi, SlotIds.Anthropic], r.Slots);
        Assert.Equal([SlotIds.OpenAi, SlotIds.Anthropic], r.KeysCopied);
        Assert.Empty(r.KeysUnreadable);
        Assert.Equal("gpt-6-luna-x", st.Config.OpenAi.Model);
        Assert.Equal("https://gateway.example.test/v1", st.Config.OpenAi.Address);
        Assert.Equal("http://127.0.0.1:18080/v1", st.Config.Anthropic.Address);
        Assert.Equal(FakeKeyA, st.GetKey(SlotIds.OpenAi));
        Assert.Equal(FakeKeyB, st.GetKey(SlotIds.Anthropic));
        Assert.False(st.Config.OpenAi.Enabled);
        Assert.False(st.Config.Anthropic.Enabled);
        // re-encrypted with this program's own secret: not the other program's blob
        Assert.DoesNotContain(FakeKeyA, File.ReadAllText(st.Path));
        Assert.NotEqual(JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("ProtectedKey").GetString(), st.Config.OpenAi.ProtectedKey);
        // independent afterwards: editing ours does not touch the other file
        string before = File.ReadAllText(file);
        st.Update(c => c with { OpenAi = c.OpenAi with { Model = "changed" } });
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public void Import_without_keys_or_with_an_unreadable_key_still_copies_the_rest()
    {
        var empty = RushiamyFile(null, null);
        var st = NewStore();
        var r = st.ImportFromRushiamy(empty);
        Assert.Equal(2, r.Slots.Count);
        Assert.Empty(r.KeysCopied);
        Assert.False(st.HasKey(SlotIds.OpenAi));

        var bad = Path.Combine(_dir, "bad-key.json");
        File.WriteAllText(bad, "{\"Endpoint\":\"https://x.example.test/v1\",\"Model\":\"m\",\"ProtectedKey\":\"bm90IGEgZHBhcGkgYmxvYg==\"}");
        var st2 = NewStore("e2.json");
        var r2 = st2.ImportFromRushiamy(bad);
        Assert.Equal([SlotIds.OpenAi], r2.KeysUnreadable);
        Assert.False(st2.HasKey(SlotIds.OpenAi));
        Assert.Equal("m", st2.Config.OpenAi.Model);
    }

    [Fact]
    public void Import_with_no_file_or_a_remote_http_address_changes_nothing_or_skips_the_address()
    {
        var st = NewStore();
        var r = st.ImportFromRushiamy(Path.Combine(_dir, "missing.json"));
        Assert.False(r.FileFound);
        Assert.False(r.Any);
        Assert.False(File.Exists(st.Path));

        var f = Path.Combine(_dir, "http.json");
        File.WriteAllText(f, "{\"Endpoint\":\"http://remote.example.test/v1\",\"Model\":\"m2\"}");
        var r2 = st.ImportFromRushiamy(f);
        Assert.Equal([SlotIds.OpenAi], r2.AddressRejected);
        Assert.Equal("https://api.openai.com/v1", st.Config.OpenAi.Address);
        Assert.Equal("m2", st.Config.OpenAi.Model);
    }

    // ---------------------------------------------------------------- the two hosted APIs against the fake server

    [Fact]
    public async Task OpenAi_responses_request_has_the_right_shape_and_the_key_only_in_the_header()
    {
        using var srv = new FakeModelServer("hello there");
        var st = NewStore();
        OpenAiOn(st, srv.Base);
        st.SetKey(SlotIds.OpenAi, FakeKeyA);
        var m = TextModels.Create(st, SlotIds.OpenAi, _http)!;
        var r = await m.CompleteAsync("SYSTEM TEXT", "USER TEXT", 500, CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal("hello there", r.Text);
        Assert.Equal((120, 40), (r.InputTokens, r.OutputTokens));
        var seen = Assert.Single(srv.Seen_());
        Assert.Equal("/v1/responses", seen.Path);
        Assert.Equal("Bearer " + FakeKeyA, seen.Headers["authorization"]);
        Assert.DoesNotContain(FakeKeyA, seen.Body);
        using var body = JsonDocument.Parse(seen.Body);
        var b = body.RootElement;
        Assert.Equal("gpt-6-luna", b.GetProperty("model").GetString());
        Assert.Equal("SYSTEM TEXT", b.GetProperty("instructions").GetString());
        Assert.Equal("low", b.GetProperty("reasoning").GetProperty("effort").GetString());
        Assert.Equal("USER TEXT", b.GetProperty("input")[0].GetProperty("content")[0].GetProperty("text").GetString());
        Assert.False(b.GetProperty("store").GetBoolean());
    }

    [Fact]
    public async Task OpenAi_reasoning_off_is_none_and_a_slot_without_a_key_sends_no_auth_header()
    {
        using var srv = new FakeModelServer();
        var st = NewStore();
        OpenAiOn(st, srv.Base, "off");
        var r = await TextModels.Create(st, SlotIds.OpenAi, _http)!.CompleteAsync("s", "u", 100, CancellationToken.None);
        Assert.True(r.Ok);
        var seen = srv.Seen_().Single();
        Assert.False(seen.Headers.ContainsKey("authorization"));
        Assert.Equal("none", JsonDocument.Parse(seen.Body).RootElement.GetProperty("reasoning").GetProperty("effort").GetString());
    }

    [Fact]
    public async Task Anthropic_messages_request_has_the_right_shape()
    {
        using var srv = new FakeModelServer("anthropic says hi");
        var st = NewStore();
        AnthropicOn(st, srv.Base, "off");
        st.SetKey(SlotIds.Anthropic, FakeKeyB);
        var r = await TextModels.Create(st, SlotIds.Anthropic, _http)!.CompleteAsync("SYS", "USR", 400, CancellationToken.None);
        Assert.Equal("anthropic says hi", r.Text);
        var seen = srv.Seen_().Single();
        Assert.Equal("/v1/messages", seen.Path);
        Assert.Equal(FakeKeyB, seen.Headers["x-api-key"]);
        Assert.Equal("2023-06-01", seen.Headers["anthropic-version"]);
        var b = JsonDocument.Parse(seen.Body).RootElement;
        Assert.Equal("SYS", b.GetProperty("system").GetString());
        Assert.Equal("disabled", b.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal(400, b.GetProperty("max_tokens").GetInt32());
        Assert.Equal("USR", b.GetProperty("messages")[0].GetProperty("content").GetString());

        AnthropicOn(st, srv.Base, "low");
        await TextModels.Create(st, SlotIds.Anthropic, _http)!.CompleteAsync("SYS", "USR", 400, CancellationToken.None);
        var b2 = JsonDocument.Parse(srv.Seen_()[1].Body).RootElement;
        Assert.Equal("low", b2.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.False(b2.TryGetProperty("thinking", out _));
    }

    [Fact]
    public async Task Errors_map_to_failures_and_never_copy_the_providers_text()
    {
        using var srv = new FakeModelServer();
        var st = NewStore();
        OpenAiOn(st, srv.Base);
        st.SetKey(SlotIds.OpenAi, FakeKeyA);
        var m = TextModels.Create(st, SlotIds.OpenAi, _http)!;

        srv.Handler = _ => new FakeModelServer.Reply(401, "{\"error\":{\"message\":\"Incorrect API key provided: " + FakeKeyA + "\"}}");
        var r = await m.CompleteAsync("s", "u", 50, CancellationToken.None);
        Assert.Equal(ModelFailure.Unauthorized, r.Failure);
        Assert.Equal("401", r.Detail);
        Assert.DoesNotContain(FakeKeyA, r.ToString());

        srv.Handler = _ => new FakeModelServer.Reply(429, "{}");
        Assert.Equal(ModelFailure.RateLimited, (await m.CompleteAsync("s", "u", 50, CancellationToken.None)).Failure);
        srv.Handler = _ => new FakeModelServer.Reply(500, "{}");
        Assert.Equal(ModelFailure.Server, (await m.CompleteAsync("s", "u", 50, CancellationToken.None)).Failure);
        srv.Handler = _ => new FakeModelServer.Reply(404, "{}");
        Assert.Equal(ModelFailure.NotFound, (await m.CompleteAsync("s", "u", 50, CancellationToken.None)).Failure);
        srv.Handler = _ => new FakeModelServer.Reply(200, "not json");
        Assert.Equal(ModelFailure.BadReply, (await m.CompleteAsync("s", "u", 50, CancellationToken.None)).Failure);
        srv.Handler = _ => new FakeModelServer.Reply(200, "{\"output\":[]}");
        Assert.Equal(ModelFailure.BadReply, (await m.CompleteAsync("s", "u", 50, CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task A_slow_server_times_out_and_a_closed_port_is_a_network_failure()
    {
        using var srv = new FakeModelServer();
        var st = NewStore();
        OpenAiOn(st, srv.Base);
        srv.Handler = _ => new FakeModelServer.Reply(200, FakeModelServer.ResponsesJson("late"), DelayMs: 1500);
        var slow = TextModels.Create(st, SlotIds.OpenAi, _http, TimeSpan.FromMilliseconds(150))!;
        var r = await slow.CompleteAsync("s", "u", 50, CancellationToken.None);
        Assert.Equal(ModelFailure.Timeout, r.Failure);
        Assert.True(r.Millis < 1200);

        var st2 = NewStore("closed.json");
        srv.Dispose();
        OpenAiOn(st2, srv.Base);
        Assert.Equal(ModelFailure.Network, (await TextModels.Create(st2, SlotIds.OpenAi, _http)!.CompleteAsync("s", "u", 50, CancellationToken.None)).Failure);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.False((await TextModels.Create(st2, SlotIds.OpenAi, _http)!.CompleteAsync("s", "u", 50, cts.Token)).Ok);
    }

    [Fact]
    public void A_slot_that_is_off_or_incomplete_makes_no_model()
    {
        var st = NewStore();
        Assert.Null(TextModels.Create(st, SlotIds.OpenAi, _http));                      // off
        st.Update(c => c with { OpenAi = c.OpenAi with { Enabled = true, Address = "http://remote.example.test/v1" } });
        Assert.Null(TextModels.Create(st, SlotIds.OpenAi, _http));                      // address not allowed
        st.Update(c => c with { OpenAi = c.OpenAi with { Address = "https://api.openai.com/v1", Model = null } });
        Assert.Null(TextModels.Create(st, SlotIds.OpenAi, _http));                      // no model name
        Assert.Null(TextModels.Create(st, SlotIds.Gpu, _http));                         // the GPU slot is not a text model
        st.Update(c => c with { OpenAi = c.OpenAi with { Model = "gpt-6-luna" } });
        Assert.NotNull(TextModels.Create(st, SlotIds.OpenAi, _http));
        Assert.Equal(SlotIds.OpenAi, st.Config.BanterWriter());
        Assert.Null(st.Config.ResearchWriter());                                        // Anthropic still off
    }

    // ---------------------------------------------------------------- the Test button

    [Fact]
    public async Task Test_button_reports_ok_and_works_before_the_slot_is_switched_on()
    {
        using var srv = new FakeModelServer();
        var st = NewStore();
        st.Update(c => c with { OpenAi = c.OpenAi with { Enabled = false, Address = srv.Base.ToString(), Model = "m" } });
        st.SetKey(SlotIds.OpenAi, FakeKeyA);
        var r = await EndpointTester.TestAsync(st, SlotIds.OpenAi, _http, CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal("Bearer " + FakeKeyA, srv.Seen_().Single().Headers["authorization"]);
        Assert.False(st.Config.OpenAi.Enabled);          // testing does not switch it on

        srv.Handler = _ => new FakeModelServer.Reply(401, "{}");
        var bad = await EndpointTester.TestAsync(st, SlotIds.OpenAi, _http, CancellationToken.None);
        Assert.False(bad.Ok);
        Assert.Equal(ModelFailure.Unauthorized, bad.Failure);

        var none = NewStore("none.json");
        none.Update(c => c with { Anthropic = c.Anthropic with { Model = null } });
        Assert.Equal(ModelFailure.NotConfigured, (await EndpointTester.TestAsync(none, SlotIds.Anthropic, _http, CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task Test_button_of_the_gpu_slot_asks_health_with_the_key_header()
    {
        using var srv = new FakeModelServer();
        var st = NewStore();
        st.Update(c => c with { Gpu = c.Gpu with { Enabled = true, Address = srv.Root.ToString() } });
        st.SetKey(SlotIds.Gpu, FakeKeyB);
        var r = await EndpointTester.TestAsync(st, SlotIds.Gpu, _http, CancellationToken.None);
        Assert.True(r.Ok);
        var seen = srv.Seen_().Single();
        Assert.Equal("/health", seen.Path);
        Assert.Equal(FakeKeyB, seen.Headers["x-pe-key"]);

        srv.Handler = _ => new FakeModelServer.Reply(500);
        Assert.Equal(ModelFailure.Server, (await EndpointTester.TestAsync(st, SlotIds.Gpu, _http, CancellationToken.None)).Failure);
        srv.Handler = _ => new FakeModelServer.Reply(401);
        Assert.Equal(ModelFailure.Unauthorized, (await EndpointTester.TestAsync(st, SlotIds.Gpu, _http, CancellationToken.None)).Failure);
        srv.Handler = _ => new FakeModelServer.Reply(200, "{}", DelayMs: 1500);
        Assert.Equal(ModelFailure.Timeout, (await EndpointTester.TestAsync(st, SlotIds.Gpu, _http, CancellationToken.None, TimeSpan.FromMilliseconds(150))).Failure);
        Assert.Equal(ModelFailure.NotConfigured, (await EndpointTester.TestAsync(NewStore("g.json"), SlotIds.Gpu, _http, CancellationToken.None)).Failure);
    }
}
