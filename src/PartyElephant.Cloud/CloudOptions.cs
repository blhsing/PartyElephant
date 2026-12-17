namespace PartyElephant.Cloud;

/// <summary>Limits and settings of the Azure app. App settings (environment variables) override the defaults:
/// PE_HOST_KEY, PE_ICE_SERVERS (comma-separated STUN/TURN URLs), PE_PATH_BASE.</summary>
public sealed class CloudOptions
{
    /// <summary>When set, a laptop must send it in the X-PE-Host-Key header to open a room.</summary>
    public string? HostKey { get; set; }
    public string PathBase { get; set; } = "/PartyElephant";
    /// <summary>Who serves Party Elephant Online (<c>/online/ws</c>, <c>/api/online/*</c>, <c>/admin/*</c>): <c>tunnel</c> (the service
    /// on aiservices, through the internet tunnel) or <c>local</c> (this app, in-process). Set by <c>Online:Mode</c>.</summary>
    public string OnlineMode { get; set; } = CloudApp.TunnelMode;
    public string[] IceServers { get; set; } = ["stun:stun.l.google.com:19302", "stun:stun1.l.google.com:19302"];

    public int MaxRooms { get; set; } = 500;
    public int MaxPhonesPerRoom { get; set; } = 64;
    /// <summary>All phones on the game hotspot share the laptop's public IP, so this is generous.</summary>
    public int MaxPhonesPerIp { get; set; } = 120;

    public int PhoneMaxMessageBytes { get; set; } = 128 * 1024;
    public int HostMaxMessageBytes { get; set; } = 256 * 1024;

    public double PhoneMsgPerSec { get; set; } = 120;
    public double PhoneMsgBurst { get; set; } = 240;
    public double PhoneBytesPerSec { get; set; } = 512 * 1024;
    public double PhoneBytesBurst { get; set; } = 1024 * 1024;
    public double HostMsgPerSec { get; set; } = 4000;
    public double HostMsgBurst { get; set; } = 8000;
    public double HostBytesPerSec { get; set; } = 16 * 1024 * 1024;
    public double HostBytesBurst { get; set; } = 32 * 1024 * 1024;

    /// <summary>Outgoing queue per socket; a socket that cannot keep up is closed (it reconnects).</summary>
    public int PhoneQueueMessages { get; set; } = 512;
    public long PhoneQueueBytes { get; set; } = 4 * 1024 * 1024;
    public int HostQueueMessages { get; set; } = 8192;
    public long HostQueueBytes { get; set; } = 32 * 1024 * 1024;

    /// <summary>A socket with no inbound frame (data or ping) for this long is closed.</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromSeconds(75);
    public TimeSpan KeepAlive { get; set; } = TimeSpan.FromSeconds(20);
}
