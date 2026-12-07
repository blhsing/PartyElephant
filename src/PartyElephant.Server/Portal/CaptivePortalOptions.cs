using System.Net;

namespace PartyElephant.Server.Portal;

public sealed class CaptivePortalOptions
{
    /// <summary>Game page the probes redirect to; <c>?room=CODE</c> is appended.</summary>
    public string PageUrl { get; set; } = "https://test-officialwebsite.azurewebsites.net/PartyElephant/";

    /// <summary>The hotspot address (ICS ScopeAddress); requests on other local addresses are not answered.</summary>
    public string HotspotAddress { get; set; } = "192.168.137.1";

    public int Port { get; set; } = 80;

    /// <summary>True (default): the portal runs its own small Kestrel listener on <see cref="ListenAddress"/>:<see cref="Port"/>
    /// as a hosted service, so a busy port 80 cannot stop the main server. False: the server listens on the
    /// port itself and calls <c>app.MapCaptivePortal()</c>.</summary>
    public bool SelfHost { get; set; } = true;

    public IPAddress ListenAddress { get; set; } = IPAddress.Any;

    /// <summary>Append <c>&amp;cp=TOKEN</c> (per phone IP) to the redirect so the page can hand it back and the
    /// server can call <see cref="ICaptiveClients.MarkJoinedByToken"/>. Off by default (the redirect is exactly
    /// <c>?room=CODE</c>).</summary>
    public bool AppendClientToken { get; set; }

    /// <summary>True (default): a phone whose controller runs in the OS sign-in popup (hello <c>client = portal</c>)
    /// keeps getting the redirect from its non-Apple probes, i.e. its network stays "captive". Android's sign-in
    /// popup (CaptivePortalLogin) closes itself as soon as a probe answers "online", which killed the controller
    /// page and its WebRTC channel after a few tens of seconds, and a validated network never shows the popup
    /// again. Apple probes and phones playing in a real browser still get the online answer once joined.
    /// False: the old behaviour (online answer for every joined phone).</summary>
    public bool KeepPopupPhonesCaptive { get; set; } = true;

    /// <summary>True (default): <see cref="KeepPopupPhonesCaptive"/> covers Apple's probe too. Otherwise a joined
    /// iPhone sheet re-probes while the game page loads, gets Apple's "Success" page and shows it instead of the
    /// game (seen on a real iPhone, 2026-12-07). The phone's real browser (no popup connection) still gets Success.
    /// False: Apple probes always get Success once joined.</summary>
    public bool KeepApplePopupCaptive { get; set; } = true;

    /// <summary>Development/testing only: answer requests from any address, not just the hotspot subnet.</summary>
    public bool AllowAnySource { get; set; }
}
