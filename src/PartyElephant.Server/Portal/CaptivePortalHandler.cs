using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PartyElephant.Net;

namespace PartyElephant.Server.Portal;

/// <summary>
/// Answers every HTTP request reaching the portal port from the hotspot:
/// not-joined phone → 302 to the game page (?room=CODE) — the OS sees a captive portal and opens its sign-in
/// popup there; joined phone (or no room) → the exact "online" answer its OS expects (see <see cref="CaptiveProbes"/>),
/// except a phone whose controller runs in the sign-in popup: its non-Apple probes keep getting the redirect so
/// Android does not close the popup (<see cref="CaptivePortalOptions.KeepPopupPhonesCaptive"/>).
/// </summary>
public sealed class CaptivePortalHandler(
    IOptions<CaptivePortalOptions> options,
    CaptiveClients clients,
    ILogger<CaptivePortalHandler> log)
{
    private readonly CaptivePortalOptions _o = options.Value;
    private readonly IPAddress _hotspot = IPAddress.Parse(options.Value.HotspotAddress);

    public async Task HandleAsync(HttpContext ctx)
    {
        var remote = ctx.Connection.RemoteIpAddress is { } r ? (r.IsIPv4MappedToIPv6 ? r.MapToIPv4() : r) : null;
        var local = ctx.Connection.LocalIpAddress is { } l ? (l.IsIPv4MappedToIPv6 ? l.MapToIPv4() : l) : null;

        if (!_o.AllowAnySource && !(Equals(local, _hotspot) || InHotspotSubnet(remote)))
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var ip = remote?.ToString() ?? "";
        var host = ctx.Request.Host.Host;
        var path = ctx.Request.Path.Value ?? "/";
        NoCache(ctx.Response);

        var room = clients.RoomCode;
        // The laptop itself (its DNS client also reads hosts.ics) must always see "online", never the redirect.
        var self = !_o.AllowAnySource && remote is not null && (IPAddress.IsLoopback(remote) || remote.Equals(_hotspot));
        var joined = clients.IsJoined(ip);
        var isProbe = CaptiveProbes.IsProbeHost(host) || CaptiveProbes.IsProbePath(path);
        // A controller running in a sign-in popup must keep its network "captive": Android closes the popup (and the
        // game page with it) as soon as any probe answers online, and an iPhone's sheet re-probes while the page
        // loads and then shows Apple's white "Success" page instead of the game. Once the phone moves to its real
        // browser the popup connection is gone, so the next probe gets the normal online answer.
        var keepCaptive = joined && _o.KeepPopupPhonesCaptive && clients.IsJoinedInPopup(ip)
                          && (_o.KeepApplePopupCaptive || !CaptiveProbes.IsAppleProbe(host, path));

        if (room is null || self || (joined && isProbe && !keepCaptive))
        {
            var ok = CaptiveProbes.SuccessFor(host, path);
            log.LogInformation("Probe {Host}{Path} from {Ip}: online ({Status}), joined={Joined}, popup={Popup}, room={Room}, ua={Ua}", host, path, ip, ok.StatusCode, joined, clients.IsJoinedInPopup(ip), room, ctx.Request.Headers.UserAgent.ToString());
            ctx.Response.StatusCode = ok.StatusCode;
            if (ok.Body.Length > 0)
            {
                ctx.Response.ContentType = ok.ContentType;
                await ctx.Response.WriteAsync(ok.Body);
            }
            return;
        }

        var target = RedirectUrl(room, ip);
        // Popup phones re-probe on every page load of the popup: keep those at debug level.
        log.Log(LogLevel.Information, "Probe {Host}{Path} from {Ip} (joined: {Joined}, popup kept captive: {Keep}, ua: {Ua}) → {Target}",
            host, path, ip, joined, keepCaptive, ctx.Request.Headers.UserAgent.ToString(), target);
        ctx.Response.StatusCode = StatusCodes.Status302Found;
        ctx.Response.Headers.Location = target;
        ctx.Response.ContentType = "text/html; charset=utf-8";
        var esc = WebUtility.HtmlEncode(target);
        // one language only: the phone's (Accept-Language), like the game page itself
        bool zh = PrefersChinese(ctx.Request.Headers.AcceptLanguage.ToString());
        string name = zh ? "派對大象" : "Party Elephant";
        await ctx.Response.WriteAsync(
            $"<!DOCTYPE html><html lang=\"{(zh ? "zh-TW" : "en")}\"><head><meta charset=\"utf-8\"><meta http-equiv=\"refresh\" content=\"0;url={esc}\">" +
            $"<title>{name}</title></head><body><a href=\"{esc}\">{name}</a></body></html>");
    }

    /// <summary>True when the most preferred language in an Accept-Language header is a Chinese variant (zh*).</summary>
    public static bool PrefersChinese(string? acceptLanguage)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguage)) return false;
        string? best = null;
        double bestQ = -1;
        foreach (var part in acceptLanguage.Split(','))
        {
            var bits = part.Split(';');
            var tag = bits[0].Trim();
            if (tag.Length == 0 || tag == "*") continue;
            double q = 1;
            foreach (var b in bits.Skip(1))
            {
                var kv = b.Trim();
                if (kv.StartsWith("q=", StringComparison.OrdinalIgnoreCase) &&
                    double.TryParse(kv[2..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) q = v;
            }
            if (q > bestQ) { bestQ = q; best = tag; }
        }
        return best is not null && best.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    }

    public string RedirectUrl(string room, string ip)
    {
        var url = _o.PageUrl + (_o.PageUrl.Contains('?') ? "&" : "?") + "room=" + Uri.EscapeDataString(room);
        if (_o.AppendClientToken && ip.Length > 0) url += "&cp=" + clients.TokenFor(ip);
        return url;
    }

    private bool InHotspotSubnet(IPAddress? a)
    {
        if (a is null || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var x = a.GetAddressBytes();
        var h = _hotspot.GetAddressBytes();
        return x[0] == h[0] && x[1] == h[1] && x[2] == h[2];
    }

    private static void NoCache(HttpResponse r)
    {
        r.Headers.CacheControl = "no-cache, no-store, must-revalidate";
        r.Headers.Pragma = "no-cache";
        r.Headers.Expires = "0";
    }
}
