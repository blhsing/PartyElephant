using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PartyElephant.Net.Upstream;

public sealed record InternetCheckResult(bool Online, bool Captive, string Detail);

/// <summary>
/// NCSI-like reachability check, run from the laptop through a chosen upstream adapter: the Windows NCSI probe
/// (http://www.msftconnecttest.com/connecttest.txt → "Microsoft Connect Test" plus DNS dns.msftncsi.com →
/// 131.107.255.255), falling back to Google's generate_204. A redirect or different body means the upstream
/// itself is behind a captive portal (e.g. venue Wi-Fi needing a sign-in).
/// The laptop resolves with its own resolver (hosts, not hosts.ics), so the game's probe hijack does not affect it.
/// </summary>
public sealed class InternetProbe(ILogger? log = null)
{
    private readonly ILogger _log = log ?? NullLogger.Instance;

    public async Task<InternetCheckResult> CheckAsync(IPAddress? bindTo, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(8));
        using var http = CreateClient(bindTo);

        var dnsOk = false;
        try
        {
            var addrs = await Dns.GetHostAddressesAsync("dns.msftncsi.com", AddressFamily.InterNetwork, cts.Token);
            dnsOk = addrs.Any(a => a.ToString() == "131.107.255.255");
        }
        catch (Exception ex) { _log.LogDebug(ex, "NCSI DNS check failed"); }

        var r = await TryAsync(http, "http://www.msftconnecttest.com/connecttest.txt", 200, "Microsoft Connect Test", cts.Token);
        if (r is { Online: true }) return r with { Detail = r.Detail + (dnsOk ? ", dns ok" : ", dns mismatch") };
        var g = await TryAsync(http, "http://connectivitycheck.gstatic.com/generate_204", 204, null, cts.Token);
        if (g is { Online: true }) return g;
        return r ?? g ?? new InternetCheckResult(false, false, dnsOk ? "dns ok, http failed" : "no dns, no http");
    }

    private async Task<InternetCheckResult?> TryAsync(HttpClient http, string url, int expectStatus, string? expectBody, CancellationToken ct)
    {
        try
        {
            using var resp = await http.GetAsync(url, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            var code = (int)resp.StatusCode;
            if (code == expectStatus && (expectBody is null || body.StartsWith(expectBody, StringComparison.Ordinal)))
                return new InternetCheckResult(true, false, $"{url} ok");
            return new InternetCheckResult(false, true, $"{url} → {code}{(resp.Headers.Location is { } l ? " " + l : "")}");
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Probe {Url} failed", url);
            return null;
        }
    }

    private static HttpClient CreateClient(IPAddress? bindTo)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.Zero,
        };
        if (bindTo is not null)
        {
            // Bind the source address so the request leaves through the chosen upstream (Windows uses the
            // strong host model for sends), not through e.g. a tunnel adapter.
            handler.ConnectCallback = async (ctx, ct) =>
            {
                var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    s.Bind(new IPEndPoint(bindTo, 0));
                    var addrs = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, AddressFamily.InterNetwork, ct);
                    await s.ConnectAsync(addrs, ctx.DnsEndPoint.Port, ct);
                    return new NetworkStream(s, ownsSocket: true);
                }
                catch { s.Dispose(); throw; }
            };
        }
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Microsoft NCSI");
        return http;
    }
}
