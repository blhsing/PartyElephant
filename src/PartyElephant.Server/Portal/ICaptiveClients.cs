namespace PartyElephant.Server.Portal;

/// <summary>
/// The server tells the captive portal which phones have joined the game. A phone not joined yet gets its OS
/// connectivity probe answered with a redirect to the game page (so the sign-in popup opens the game); a joined
/// phone gets the normal "online" answer, so its OS treats the hotspot as a working network.
/// IPs are the phone's address on the hotspot (192.168.137.x), e.g. the remote address of its direct WebRTC
/// channel, or the address resolved from the portal token (see <see cref="MarkJoinedByToken"/>).
/// </summary>
public interface ICaptiveClients
{
    /// <summary>Room code put into the redirect (?room=CODE). Null = no game to join: every probe is answered
    /// "online".</summary>
    string? RoomCode { get; set; }

    /// <summary>The phone at <paramref name="ip"/> runs a controller. <paramref name="popup"/> = it runs in the OS
    /// sign-in popup (hello <c>client = portal</c>): such a phone keeps getting the redirect from its Android-style
    /// probes (see <c>CaptivePortalOptions.KeepPopupPhonesCaptive</c>), because an "online" answer makes Android
    /// close the popup and with it the game page.</summary>
    void MarkJoined(string ip, bool popup = false);

    /// <summary>The phone's controller left (quit, kicked, provider, or its last connection from that IP closed):
    /// its next probe is redirected again, so the sign-in popup reopens on the game when the OS re-checks.</summary>
    void MarkLeft(string ip);

    /// <summary>Marks the phone that was handed <paramref name="token"/> in its redirect (<c>&amp;cp=TOKEN</c>,
    /// only when <c>CaptivePortalOptions.AppendClientToken</c> is on) as joined. Use when the phone's hotspot
    /// IP is not visible to the server (relay connections). Returns false for unknown tokens.</summary>
    bool MarkJoinedByToken(string token);

    bool IsJoined(string ip);

    /// <summary>Joined, and the controller runs in the sign-in popup.</summary>
    bool IsJoinedInPopup(string ip);

    /// <summary>Forget every joined phone (new game).</summary>
    void Clear();

    IReadOnlyCollection<string> JoinedIps { get; }

    /// <summary>i18n key when the portal cannot run (e.g. port 80 in use), else null.</summary>
    string? Problem { get; }
}
