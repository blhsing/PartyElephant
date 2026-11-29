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

    /// <summary>Development/testing only: answer requests from any address, not just the hotspot subnet.</summary>
    public bool AllowAnySource { get; set; }
}
