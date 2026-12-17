using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PartyElephant.Online;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Tests;

/// <summary>The directory with fixed accounts: password "pw-&lt;id&gt;" for each employee id.</summary>
public sealed class FakeDirectory : IDirectoryClient
{
    public readonly Dictionary<string, DirectoryUser> Users = new()
    {
        ["902216"] = new("902216", "Ben Hsing", @"TMCNET\902216", "ben@example.test", "MIS"),
        ["100001"] = new("100001", "王小明", @"TMCNET\100001", null, "R&D"),
        ["100002"] = new("100002", "王小明", @"TMCNET\100002", null, "Sales"),
    };
    public int Calls;
    public bool Enabled => true;

    public Task<DirectoryResult> VerifyAsync(string account, string password, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls);
        var id = account.Contains('\\') ? account[(account.IndexOf('\\') + 1)..] : account;
        return Task.FromResult(Users.TryGetValue(id, out var u) && password == "pw-" + id
            ? new DirectoryResult(DirectoryOutcome.Valid, u) : new DirectoryResult(DirectoryOutcome.Invalid));
    }
}

public static class TestPaths
{
    public static string NewDataDir() =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "pe-online-tests", Guid.NewGuid().ToString("N"))).FullName;
}

/// <summary>Which host runs the game in <see cref="TestServer"/>.</summary>
public enum TestHost
{
    /// <summary>The standalone service (<see cref="OnlineApp.Build"/>: the Windows service on aiservices).</summary>
    Standalone,
    /// <summary>The Azure app with <c>Online:Mode=local</c> (<see cref="PartyElephant.Cloud.CloudApp.Build"/>), the store on its own
    /// "local disk" folder with snapshots in the data folder, as on App Service.</summary>
    Cloud,
}

/// <summary>The whole service on a free localhost port with a temporary data folder and a fake directory.</summary>
public sealed class TestServer : IAsyncDisposable
{
    public WebApplication App { get; }
    public FakeDirectory Directory { get; }
    public string DataDir { get; }
    public string? StoreDir { get; }
    public Uri BaseUri { get; }
    public TestHost Kind { get; }
    /// <summary>Keep the data and store folders on dispose (restart tests).</summary>
    public bool KeepData { get; set; }
    public const string HostKey = "test-host-key";

    /// <summary>The host every test runs on: <c>PE_ONLINE_TEST_HOST=cloud</c> runs the whole suite inside the Cloud app.</summary>
    public static TestHost DefaultHost =>
        string.Equals(Environment.GetEnvironmentVariable("PE_ONLINE_TEST_HOST"), "cloud", StringComparison.OrdinalIgnoreCase) ? TestHost.Cloud : TestHost.Standalone;

    private TestServer(WebApplication app, string dataDir, string? storeDir, Uri baseUri, FakeDirectory fake, TestHost kind)
    { App = app; DataDir = dataDir; StoreDir = storeDir; BaseUri = baseUri; Directory = fake; Kind = kind; }

    public static Task<TestServer> StartAsync(string? onlineSettingsJson = null) => StartAsync(DefaultHost, onlineSettingsJson);

    public static async Task<TestServer> StartAsync(TestHost kind, string? onlineSettingsJson = null, string? dataDir = null, string? storeDir = null,
        IDictionary<string, string?>? extra = null)
    {
        dataDir ??= TestPaths.NewDataDir();
        if (onlineSettingsJson is not null) File.WriteAllText(Path.Combine(dataDir, "online-settings.json"), onlineSettingsJson);
        var fake = new FakeDirectory();
        var settings = new Dictionary<string, string?>
        {
            ["Online:DataDir"] = dataDir,
            ["Online:Url"] = "http://127.0.0.1:0",
            ["Online:WebRoot"] = Path.Combine(dataDir, "no-web"),
            ["Online:ModelsRoot"] = Path.Combine(dataDir, "no-models"),
            ["Online:AdminRoot"] = Path.Combine(dataDir, "no-admin"),
            ["Online:Fresh"] = "true",
            ["Cookie:Key"] = "test-cookie-key",
            ["Host:Key"] = HostKey,
            ["Hosts:Enabled"] = "false",
        };
        if (kind == TestHost.Cloud)
        {
            storeDir ??= TestPaths.NewDataDir();
            settings["Online:Mode"] = "local";
            settings["Online:StoreDir"] = storeDir;
            settings["Tunnel:EventLog"] = Path.Combine(dataDir, "tunnel.log");
        }
        foreach (var (k, v) in extra ?? new Dictionary<string, string?>()) settings[k] = v;
        void Configure(WebApplicationBuilder b)
        {
            b.Configuration.AddInMemoryCollection(settings);
            b.Services.AddSingleton<IDirectoryClient>(fake);
            b.Logging.ClearProviders();
        }
        WebApplication app;
        if (kind == TestHost.Cloud)
        {
            app = PartyElephant.Cloud.CloudApp.Build([], b => { b.WebHost.UseUrls("http://127.0.0.1:0"); Configure(b); });
        }
        else app = OnlineApp.Build([], Configure);
        await app.StartAsync();
        var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        var server = new TestServer(app, dataDir, kind == TestHost.Cloud ? storeDir : null, new Uri(addr.TrimEnd('/') + "/PartyElephant/"), fake, kind);
        return server;
    }

    public OnlineGameHost Host => App.Services.GetRequiredService<OnlineGameHost>();
    public PlayerStore Store => App.Services.GetRequiredService<PlayerStore>();

    public HttpClient Client(bool cookies = true)
    {
        var h = new HttpClient(new HttpClientHandler { UseCookies = cookies, CookieContainer = new CookieContainer() }) { BaseAddress = BaseUri };
        h.DefaultRequestHeaders.Add("X-PE", "1");
        return h;
    }

    /// <summary>Signs in and returns the client (with the cookie) and the token.</summary>
    public async Task<(HttpClient Client, string Token)> SignInAsync(string employeeId)
    {
        var c = Client();
        var r = await c.PostAsJsonAsync("api/online/auth/signin", new { account = employeeId, password = "pw-" + employeeId });
        r.EnsureSuccessStatusCode();
        var body = await r.Content.ReadFromJsonAsync<JsonElement>();
        return (c, body.GetProperty("token").GetString()!);
    }

    public Uri WsUri(string query = "") => new($"ws://{BaseUri.Authority}/PartyElephant/online/ws{query}");

    public async ValueTask DisposeAsync()
    {
        try { await App.StopAsync(); } catch { }
        await App.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (KeepData) return;
        try { System.IO.Directory.Delete(DataDir, true); } catch { }
        if (StoreDir is not null) try { System.IO.Directory.Delete(StoreDir, true); } catch { }
    }
}

/// <summary>A WebSocket client speaking one JSON object per frame; collects everything it receives.</summary>
public sealed class WsClient : IAsyncDisposable
{
    private readonly ClientWebSocket _ws = new();
    private readonly ConcurrentQueue<JsonElement> _inbox = new();
    private readonly List<JsonElement> _seen = [];
    private readonly SemaphoreSlim _signal = new(0);
    private Task? _reader;
    public bool Closed { get; private set; }
    public int? CloseStatus { get; private set; }

    public static async Task<WsClient> ConnectAsync(Uri uri)
    {
        var c = new WsClient();
        await c._ws.ConnectAsync(uri, CancellationToken.None);
        c._reader = c.ReadLoop();
        return c;
    }

    private async Task ReadLoop()
    {
        var buf = new byte[1 << 16];
        var ms = new MemoryStream();
        try
        {
            while (_ws.State == WebSocketState.Open)
            {
                var r = await _ws.ReceiveAsync(buf, CancellationToken.None);
                if (r.MessageType == WebSocketMessageType.Close) break;
                ms.Write(buf, 0, r.Count);
                if (!r.EndOfMessage) continue;
                _inbox.Enqueue(JsonDocument.Parse(ms.ToArray()).RootElement.Clone());
                ms.SetLength(0);
                _signal.Release();
            }
        }
        catch (Exception) { }
        CloseStatus = (int?)_ws.CloseStatus;
        Closed = true;
        _signal.Release();
    }

    public Task SendAsync(object message) =>
        _ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, CancellationToken.None);

    /// <summary>The first message (received so far or later) matching <paramref name="match"/>; consumed messages stay searchable.</summary>
    public async Task<JsonElement> WaitForAsync(Func<JsonElement, bool> match, int timeoutMs = 15000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        int from = 0;
        while (true)
        {
            while (_inbox.TryDequeue(out var m)) _seen.Add(m);
            for (; from < _seen.Count; from++) if (match(_seen[from])) { var hit = _seen[from]; _seen.RemoveRange(0, from + 1); return hit; }
            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) throw new TimeoutException("no matching message; last: " + string.Join(" | ", _seen.TakeLast(5).Select(e => e.GetRawText()[..Math.Min(200, e.GetRawText().Length)])));
            if (Closed && _inbox.IsEmpty) throw new InvalidOperationException("socket closed; last: " + string.Join(" | ", _seen.TakeLast(5).Select(e => e.GetRawText()[..Math.Min(200, e.GetRawText().Length)])));
            await _signal.WaitAsync(left);
        }
    }

    public Task<JsonElement> WaitForTypeAsync(string t, int timeoutMs = 15000) =>
        WaitForAsync(m => m.TryGetProperty("t", out var v) && v.GetString() == t, timeoutMs);

    public Task WaitClosedAsync(int timeoutMs = 10000) => _reader!.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs));

    public async Task CloseAsync()
    {
        try { if (_ws.State == WebSocketState.Open) await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        _ws.Dispose();
    }
}

/// <summary>A link that records what the host sends (host-level tests without sockets).</summary>
public sealed class RecordingLink : IOnlineLink
{
    public readonly ConcurrentQueue<string> Sent = new();
    public string? ClosedWith;
    public void Send(string json) => Sent.Enqueue(json);
    public void Close(string reason) => ClosedWith = reason;
    public IEnumerable<JsonElement> Messages => Sent.Select(s => JsonDocument.Parse(s).RootElement.Clone());
    public IEnumerable<JsonElement> OfType(string t) => Messages.Where(m => m.TryGetProperty("t", out var v) && v.GetString() == t);
}

/// <summary>An OnlineGameHost without the web server, driven by Step().</summary>
public static class HostFactory
{
    public static (OnlineGameHost Host, PlayerStore Store, string DataDir) Create(string? onlineSettingsJson = null, bool requireAuth = true, IHostsBridge? bridge = null)
    {
        var dir = TestPaths.NewDataDir();
        if (onlineSettingsJson is not null) File.WriteAllText(Path.Combine(dir, "online-settings.json"), onlineSettingsJson);
        var options = Options.Create(new OnlineOptions { DataDir = dir, RunLoop = false, Fresh = true, RequireTmcAuth = requireAuth, Seed = 1234 });
        var data = new OnlineDataStore(dir);
        var store = new PlayerStore(data.DatabasePath);
        var host = new OnlineGameHost(options, data, store, bridge ?? new NullHostsBridge(), NullLogger<OnlineGameHost>.Instance);
        return (host, store, dir);
    }
}
