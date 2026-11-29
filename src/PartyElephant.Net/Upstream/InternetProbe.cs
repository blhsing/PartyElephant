using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PartyElephant.Net.Upstream;

public sealed record InternetCheckResult(bool Online, bool Captive, string Detail);

/// <summary>
/// NCSI-like reachability check, run from the laptop through a chosen upstream adapter: HTTP probes to hosts the
/// game never puts into hosts.ics (www.gstatic.com/generate_204 → 204, Windows NCSI connecttest.txt →
/// "Microsoft Connect Test", www.google.com/generate_204), plus the NCSI DNS check dns.msftncsi.com → 131.107.255.255.
/// A redirect or different body means the upstream itself is behind a captive portal (venue Wi-Fi sign-in).
/// The laptop's own DNS client ALSO reads hosts.ics (verified on this laptop), so any probe whose name resolves into
/// the hotspot subnet (an older setup's entries) is skipped rather than reported as offline.
/// </summary>
public sealed class InternetProbe(ILogger? log = null, string hotspotAddress = "192.168.137.1")
{
    private readonly ILogger _log = log ?? NullLogger.Instance;
    private readonly string _hotspotPrefix = hotspotAddress[..(hotspotAddress.LastIndexOf('.') + 1)];

    private static readonly (string Url, int Status, string? Body)[] Probes =
    [
        ("http://www.gstatic.com/generate_204", 204, null),
        ("http://www.msftconnecttest.com/connecttest.txt", 200, "Microsoft Connect Test"),
        ("http://www.google.com/generate_204", 204, null),
    ];

    public async Task<InternetCheckResult> CheckAsync(IPAddress? bindTo, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        using var http = CreateClient(bindTo);

        var dnsOk = false;
        try
        {
            var addrs = await Dns.GetHostAddressesAsync("dns.msftncsi.com", AddressFamily.InterNetwork, cts.Token);
            dnsOk = addrs.Any(a => a.ToString() == "131.107.255.255");
        }
        catch (Exception ex) { _log.LogDebug(ex, "NCSI DNS check failed"); }

        InternetCheckResult? firstFailure = null;
        foreach (var (url, status, body) in Probes)
        {
            try
            {
                var host = new Uri(url).Host;
                var addrs = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cts.Token);
                if (addrs.Any(a => a.ToString().StartsWith(_hotspotPrefix, StringComparison.Ordinal))) continue; // hijacked locally
            }
            catch (Exception ex) when (!cts.IsCancellationRequested) { _log.LogDebug(ex, "Resolving {Url} failed", url); continue; }
            catch (OperationCanceledException) { break; }
            var r = await TryAsync(http, url, status, body, cts.Token);
            if (r is { Online: true }) return r with { Detail = r.Detail + (dnsOk ? ", dns ok" : ", dns mismatch") };
            firstFailure ??= r;
        }
        return firstFailure ?? new InternetCheckResult(false, false, dnsOk ? "dns ok, http failed" : "no dns, no http");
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
