using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace PartyElephant.Online.Auth;

/// <summary>A verified TMC employee (DirectoryLookup's <c>user</c>).</summary>
public sealed record DirectoryUser(string EmployeeId, string DisplayName, string? DomainAccount = null, string? Mail = null, string? Department = null);

public enum DirectoryOutcome { Valid, Invalid, Throttled, Unavailable }

public sealed record DirectoryResult(DirectoryOutcome Outcome, DirectoryUser? User = null);

/// <summary>Checks an employee's AD password (DirectoryLookup). Fakes replace it in tests.</summary>
public interface IDirectoryClient
{
    bool Enabled { get; }
    Task<DirectoryResult> VerifyAsync(string account, string password, CancellationToken ct);
}

/// <summary>
/// DirectoryLookup on aiservices: <c>POST {Online:DirectoryUrl}directory/v1/verify</c> with <c>Authorization: Bearer
/// &lt;Directory:Key&gt;</c> and <c>{account, password}</c>, answering <c>{valid, throttled, user:{domainAccount, displayName,
/// employeeId, mail, department}}</c> (as ImageEditor's CompanyDirectory). The account may be the employee number, TMCNET\number
/// or the company e-mail. The password is sent once and never logged or kept.
/// </summary>
public sealed class DirectoryClient : IDirectoryClient
{
    /// <summary>The named <see cref="IHttpClientFactory"/> client. On Azure the intranet bridge (PartyElephant.Cloud/Bridge)
    /// configures it and adds the key on aiservices; the Windows service configures it as a direct connection.</summary>
    public const string HttpClientName = "directory";

    private readonly HttpClient? _http;
    private readonly Uri? _base;
    private readonly ILogger<DirectoryClient> _log;

    /// <summary>Last check that reached the service (for the admin health view).</summary>
    public DateTimeOffset? LastReached { get; private set; }
    public string? LastProblem { get; private set; }

    /// <param name="http">The <c>"directory"</c> client; without a factory a direct connection.</param>
    public DirectoryClient(IConfiguration config, Microsoft.Extensions.Options.IOptions<OnlineOptions> options, ILogger<DirectoryClient> log,
        IHttpClientFactory? http = null)
    {
        _log = log;
        // Directory:Url overrides Online:DirectoryUrl (absolute URLs either way; the bridge forwards by client name, not by host)
        var url = config["Directory:Url"] is { Length: > 0 } u ? u : options.Value.DirectoryUrl;
        if (string.IsNullOrEmpty(url)) { LastProblem = "not configured"; return; }
        _base = new Uri(url.EndsWith('/') ? url : url + "/");
        _http = http?.CreateClient(HttpClientName) ?? new HttpClient(new SocketsHttpHandler { UseProxy = false });
        _http.Timeout = TimeSpan.FromSeconds(20);
        // no key on Azure: the bridge's aiservices end adds it
        if (config["Directory:Key"] is { Length: > 0 } key) _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public bool Enabled => _http is not null;

    /// <summary>Admin health: is DirectoryLookup reachable (any HTTP answer from its address counts; no credentials are sent)?</summary>
    public async Task<Hosting.HealthCheck> CheckAsync(CancellationToken ct)
    {
        if (_http is null) return Hosting.HealthCheck.Down("no Online:DirectoryUrl");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            using var r = await _http.GetAsync(new Uri(_base!, "directory/v1/health"), cts.Token);
            long ms = sw.ElapsedMilliseconds;
            string detail = $"HTTP {(int)r.StatusCode}" + (LastProblem is { } p ? $"; last sign-in check: {p}" : LastReached is { } at ? $"; last sign-in check OK {at:HH:mm}" : "");
            return (int)r.StatusCode >= 500 || LastProblem is not null ? Hosting.HealthCheck.Degraded(detail, ms)
                : ms > 2000 ? Hosting.HealthCheck.Degraded(detail + "; slow", ms) : Hosting.HealthCheck.Ok(ms, detail);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Hosting.HealthCheck.Down(ex is TaskCanceledException ? "timeout" : ex.Message, sw.ElapsedMilliseconds);
        }
    }

    public async Task<DirectoryResult> VerifyAsync(string account, string password, CancellationToken ct)
    {
        if (_http is null) return new(DirectoryOutcome.Unavailable);
        try
        {
            using var response = await _http.PostAsJsonAsync(new Uri(_base!, "directory/v1/verify"), new { account, password }, ct);
            if (!response.IsSuccessStatusCode)
            {
                LastProblem = $"HTTP {(int)response.StatusCode}";
                _log.LogWarning("Directory sign-in check returned {Status}", (int)response.StatusCode);
                return new(DirectoryOutcome.Unavailable);
            }
            LastReached = DateTimeOffset.UtcNow;
            LastProblem = null;
            var body = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
            if ((bool?)body?["throttled"] == true) return new(DirectoryOutcome.Throttled);
            if ((bool?)body?["valid"] != true) return new(DirectoryOutcome.Invalid);
            var user = body!["user"];
            var domain = (string?)user?["domainAccount"];
            var id = (string?)user?["employeeId"];
            if (string.IsNullOrWhiteSpace(id) && domain is not null && domain.LastIndexOf('\\') is var i && i >= 0) id = domain[(i + 1)..];
            if (string.IsNullOrWhiteSpace(id)) return new(DirectoryOutcome.Invalid); // no employee id: cannot be a player
            var name = (string?)user?["displayName"];
            return new(DirectoryOutcome.Valid, new DirectoryUser(id.Trim(), string.IsNullOrWhiteSpace(name) ? id.Trim() : name.Trim(),
                domain, (string?)user?["mail"], (string?)user?["department"]));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
        {
            LastProblem = ex.GetType().Name;
            _log.LogWarning("Directory sign-in check failed: {Message}", ex.Message);
            return new(DirectoryOutcome.Unavailable);
        }
    }
}
