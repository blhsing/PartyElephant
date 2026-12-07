namespace PartyElephant.Net;

/// <summary>What an OS expects from its connectivity probe when the network is online.</summary>
public sealed record ProbeSuccess(int StatusCode, string ContentType, string Body);

/// <summary>
/// The OS connectivity-check ("captive portal detection") hosts and their expected online answers.
/// Shared by the elevated setup (hosts.ics: these names resolve to the hotspot address) and the captive portal
/// (answers them). Only hostnames that exist purely for probing are listed: everything listed is unreachable on
/// the real internet for every hotspot client, joined or not, so general-purpose names such as www.google.com,
/// clients3.google.com or www.apple.com must never be added.
/// </summary>
public static class CaptiveProbes
{
    public static readonly ProbeSuccess NoContent204 = new(204, "text/plain", "");
    public static readonly ProbeSuccess AppleSuccess = new(200, "text/html",
        "<HTML><HEAD><TITLE>Success</TITLE></HEAD><BODY>Success</BODY></HTML>");
    public static readonly ProbeSuccess MicrosoftConnectTest = new(200, "text/plain", "Microsoft Connect Test");
    public static readonly ProbeSuccess MicrosoftNcsi = new(200, "text/plain", "Microsoft NCSI");
    public static readonly ProbeSuccess FirefoxSuccess = new(200, "text/plain", "success\n");
    public static readonly ProbeSuccess FirefoxCanonical = new(200, "text/html",
        "<meta http-equiv=\"refresh\" content=\"0;url=https://support.mozilla.org/kb/captive-portal\"/>");
    public static readonly ProbeSuccess NetworkManagerOnline = new(200, "text/plain", "NetworkManager is online\n");

    /// <summary>Probe hostnames written to hosts.ics (→ hotspot address). Grouped by who uses them.</summary>
    public static readonly IReadOnlyList<(string Host, string UsedBy)> Hosts =
    [
        // Android (AOSP / Google Mobile Services), ChromeOS, Chrome
        ("connectivitycheck.gstatic.com", "Android (AOSP default), ChromeOS, many OEM skins incl. Samsung outside China"),
        ("connectivitycheck.android.com", "Android (older / some OEM builds)"),
        // Apple
        ("captive.apple.com", "iOS, iPadOS, macOS"),
        // iOS asks for the HTTPS record first; the DNS answer is a CNAME to this name, and the sheet then fetches the probe
        // from the REAL address of the alias target (seen with a packet capture, 2026-12-07): Apple's own "Success".
        ("captive.g.aaplimg.com", "iOS, iPadOS (alias target of captive.apple.com)"),
        // NOT listed: www.msftconnecttest.com / www.msftncsi.com (Windows NCSI) and detectportal.firefox.com.
        // The laptop's own DNS client also reads hosts.ics (verified), so hijacking them would break the laptop's
        // own "internet available" detection and Firefox whenever the game is not answering. Cost: Windows PCs and
        // Firefox joining the game hotspot get no sign-in popup (phones are unaffected).
        // Chinese OEMs (their builds replace the Google probe)
        ("connect.rom.miui.com", "Xiaomi / Redmi / POCO (MIUI, HyperOS)"),
        ("connectivitycheck.mi.com", "Xiaomi (reported)"),
        ("connectivitycheck.platform.hicloud.com", "Huawei (EMUI, HarmonyOS)"),
        ("connectivitycheck.cbg-app.huawei.com", "Huawei (newer HarmonyOS, reported)"),
        ("connectivitycheck.platform.hihonor.com", "Honor (MagicOS, reported)"),
        ("conn1.oppomobile.com", "OPPO / realme (ColorOS, reported)"),
        ("conn2.oppomobile.com", "OPPO / realme (ColorOS, reported)"),
        ("connectivitycheck.oneplus.com", "OnePlus (reported)"),
        ("wifi.vivo.com.cn", "vivo / iQOO (OriginOS, reported)"),
        ("captive.samsung.com", "Samsung (some regions, reported)"),
        // Linux desktops
        ("nmcheck.gnome.org", "GNOME NetworkManager"),
        ("connectivity-check.ubuntu.com", "Ubuntu NetworkManager"),
    ];

    /// <summary>The answer a probe request expects when online, chosen by path (hosts differ by vendor but
    /// paths are the stable part). Unknown paths on probe hosts get 204, which every generate_204-style
    /// checker accepts.</summary>
    public static ProbeSuccess SuccessFor(string host, string path)
    {
        host = host.ToLowerInvariant();
        path = path.ToLowerInvariant();
        if (path.EndsWith("/hotspot-detect.html") || path.EndsWith("/library/test/success.html") || host is "captive.apple.com" or "captive.g.aaplimg.com")
            return AppleSuccess;
        if (path.EndsWith("/connecttest.txt")) return MicrosoftConnectTest;
        if (path.EndsWith("/ncsi.txt")) return MicrosoftNcsi;
        if (path.EndsWith("/success.txt")) return FirefoxSuccess;
        if (path.EndsWith("/canonical.html")) return FirefoxCanonical;
        if (path.EndsWith("/check_network_status.txt") || host == "connectivity-check.ubuntu.com") return NetworkManagerOnline;
        return NoContent204;
    }

    /// <summary>Apple's probe (iOS / iPadOS / macOS Captive Network Assistant). Its sign-in sheet is not closed by
    /// a successful probe (the button turns into "Done"), unlike Android's sign-in popup.</summary>
    public static bool IsAppleProbe(string host, string path)
    {
        path = path.ToLowerInvariant();
        return string.Equals(host, "captive.apple.com", StringComparison.OrdinalIgnoreCase) || string.Equals(host, "captive.g.aaplimg.com", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/hotspot-detect.html") || path.EndsWith("/library/test/success.html");
    }

    /// <summary>Well-known probe paths (also from hosts no longer hijacked, e.g. an older setup's Windows entries).</summary>
    public static bool IsProbePath(string path)
    {
        path = path.ToLowerInvariant();
        string[] known = ["/generate_204", "/gen_204", "/hotspot-detect.html", "/library/test/success.html", "/connecttest.txt",
                          "/ncsi.txt", "/success.txt", "/canonical.html", "/check_network_status.txt"];
        return known.Any(path.EndsWith);
    }

    public static bool IsProbeHost(string host)
    {
        foreach (var (h, _) in Hosts)
            if (string.Equals(h, host, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
