using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PartyElephant.Online.Auth;

namespace PartyElephant.Online.Tests;

public class AuthTests
{
    private static TmcAuth NewAuth(string key, TimeProvider? time = null) => new(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Cookie:Key"] = key }).Build(),
        Options.Create(new OnlineOptions()), NullLogger<TmcAuth>.Instance, time);

    [Fact]
    public void Tokens_validate_and_resist_tampering_and_expire()
    {
        var time = new ManualTime(DateTimeOffset.UtcNow);
        var auth = NewAuth("k1", time);
        var token = auth.Issue(new TmcIdentity("902216", "Ben Hsing"));
        Assert.Equal(new TmcIdentity("902216", "Ben Hsing"), auth.Validate(token));
        Assert.Null(NewAuth("k2").Validate(token));                      // other key
        var parts = token.Split('.');
        var forged = parts[0] + "." + parts[1].Replace(parts[1][^2], parts[1][^2] == 'A' ? 'B' : 'A') + "." + parts[2];
        Assert.Null(auth.Validate(forged));
        Assert.Null(auth.Validate("garbage"));
        Assert.Null(auth.Validate(null));
        time.Advance(TimeSpan.FromDays(61));
        Assert.Null(auth.Validate(token));                               // 60 days
    }

    [Fact]
    public void Throttle_counts_per_account_and_per_address()
    {
        var t = new SignInThrottle();
        for (int i = 0; i < SignInThrottle.PerAccount; i++) { Assert.False(t.Blocked("1.2.3.4", "Bob")); t.Fail("1.2.3.4", "bob"); }
        Assert.True(t.Blocked("1.2.3.4", "BOB"));
        Assert.False(t.Blocked("1.2.3.4", "alice"));
        Assert.False(t.Blocked("5.6.7.8", "bob"));
        t.Clear("1.2.3.4", "bob");
        Assert.False(t.Blocked("1.2.3.4", "bob"));
        for (int i = 0; i < SignInThrottle.PerAddress; i++) t.Fail("9.9.9.9", "user" + i);
        Assert.True(t.Blocked("9.9.9.9", "someone-new"));
    }

    [Fact]
    public async Task Sign_in_sets_the_cookie_and_me_knows_the_player()
    {
        await using var server = await TestServer.StartAsync();
        var c = server.Client();
        var me0 = await c.GetAsync("api/online/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me0.StatusCode);
        Assert.False((await me0.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ok").GetBoolean());

        var r = await c.PostAsJsonAsync("api/online/auth/signin", new { account = @"TMCNET\902216", password = "pw-902216" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("902216", body.GetProperty("employeeId").GetString());
        Assert.Equal("Ben Hsing", body.GetProperty("name").GetString());
        var setCookie = r.Headers.GetValues("Set-Cookie").Single();
        Assert.StartsWith("pe_auth=", setCookie);
        Assert.Contains("path=/PartyElephant", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pw-902216", await r.Content.ReadAsStringAsync());

        var me = await c.GetFromJsonAsync<JsonElement>("api/online/auth/me");
        Assert.True(me.GetProperty("signedIn").GetBoolean());
        Assert.True(me.GetProperty("admin").GetBoolean());
        Assert.Equal("MIS", server.Store.GetPlayer("902216")!.Department);

        // prefs through the page
        var put = await c.PutAsJsonAsync("api/online/me/prefs", new { avatar = "elf_02", gfx = "low" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var prefs = await c.GetFromJsonAsync<JsonElement>("api/online/me/prefs");
        Assert.Equal("elf_02", prefs.GetProperty("avatar").GetString());
        var hist = await c.GetFromJsonAsync<JsonElement>("api/online/me/history");
        Assert.Equal(0, hist.GetProperty("summary").GetProperty("rounds").GetInt32());

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("api/online/auth/signout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("api/online/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Wrong_passwords_are_throttled_and_non_get_needs_the_header()
    {
        await using var server = await TestServer.StartAsync();
        var c = server.Client();
        for (int i = 0; i < 5; i++)
        {
            var bad = await c.PostAsJsonAsync("api/online/auth/signin", new { account = "100001", password = "nope" });
            Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        }
        int calls = server.Directory.Calls;
        var blocked = await c.PostAsJsonAsync("api/online/auth/signin", new { account = "100001", password = "pw-100001" });
        Assert.Equal((HttpStatusCode)429, blocked.StatusCode);
        Assert.Equal(calls, server.Directory.Calls);   // not even asked

        var noHeader = server.Client();
        noHeader.DefaultRequestHeaders.Remove("X-PE");
        var r = await noHeader.PostAsJsonAsync("api/online/auth/signin", new { account = "902216", password = "pw-902216" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("missingHeader", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.OK, (await noHeader.GetAsync("api/online/config")).StatusCode);
    }

    [Fact]
    public async Task Party_laptop_api_needs_the_host_key()
    {
        await using var server = await TestServer.StartAsync();
        var c = server.Client();
        c.DefaultRequestHeaders.Remove("X-PE");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("api/online/host/players?ids=902216")).StatusCode);
        c.DefaultRequestHeaders.Add("X-PE-Host-Key", TestServer.HostKey);

        var v = await c.PostAsJsonAsync("api/online/host/auth/verify", new { account = "100002", password = "pw-100002" });
        var vb = await v.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("100002", vb.GetProperty("employeeId").GetString());
        Assert.False(v.Headers.Contains("Set-Cookie"));

        var up = await c.PostAsJsonAsync("api/online/host/results", new
        {
            gameId = "party-1",
            rounds = new[] { new { index = 0, minigame = "pop", results = new[] { new { employeeId = "100002", place = 1, points = 12 }, new { employeeId = "bot:3", place = 2, points = 8 } } } },
        });
        Assert.Equal(1, (await up.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("added").GetInt32());
        var players = await c.GetFromJsonAsync<JsonElement>("api/online/host/players?ids=100002,999");
        var p = players.GetProperty("players").EnumerateArray().Single();
        Assert.Equal(1, p.GetProperty("summary").GetProperty("wins").GetInt32());
        Assert.Equal("party", p.GetProperty("rounds")[0].GetProperty("source").GetString());
    }
}

public sealed class ManualTime(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}
