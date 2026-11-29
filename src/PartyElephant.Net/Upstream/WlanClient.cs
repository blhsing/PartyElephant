using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace PartyElephant.Net.Upstream;

public sealed record WlanInterface(Guid Id, string Description, int State);

public sealed record WlanCurrentConnection(int State, string ProfileName, string Ssid, string Bssid = "");

public sealed record WlanAvailable(string Ssid, string ProfileName, bool Connectable, int SignalPercent, bool Secured,
    int AuthAlgorithm, uint Flags);

public sealed record WlanBss(string Ssid, string Bssid, int Rssi, int LinkQuality, uint FrequencyKHz)
{
    public string Band => WlanBands.Band(FrequencyKHz);
    public int? Channel => WlanBands.Channel(FrequencyKHz);
}

/// <summary>Managed wrapper over the Native Wifi API. Only profiles named with <see cref="WlanProfileXml.Prefix"/>
/// are ever written or deleted, so the user's saved Wi-Fi profiles stay untouched.</summary>
public sealed class WlanClient : IDisposable
{
    private IntPtr _handle;

    public WlanClient()
    {
        var err = WlanNative.WlanOpenHandle(2, IntPtr.Zero, out _, out _handle);
        if (err != 0) throw new Win32Exception((int)err, "WlanOpenHandle failed");
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) { WlanNative.WlanCloseHandle(_handle, IntPtr.Zero); _handle = IntPtr.Zero; }
    }

    public IReadOnlyList<WlanInterface> Interfaces()
    {
        Check(WlanNative.WlanEnumInterfaces(_handle, IntPtr.Zero, out var list), "WlanEnumInterfaces");
        try
        {
            var n = Marshal.ReadInt32(list);
            var result = new List<WlanInterface>(n);
            for (var i = 0; i < n; i++)
            {
                var p = list + 8 + i * WlanNative.WLAN_INTERFACE_INFO_SIZE;
                var guid = Marshal.PtrToStructure<Guid>(p);
                var desc = Fixed(p + 16);
                var state = Marshal.ReadInt32(p + 16 + 512);
                result.Add(new WlanInterface(guid, desc, state));
            }
            return result;
        }
        finally { WlanNative.WlanFreeMemory(list); }
    }

    public IReadOnlyList<string> ProfileNames(Guid iface)
    {
        Check(WlanNative.WlanGetProfileList(_handle, ref iface, IntPtr.Zero, out var list), "WlanGetProfileList");
        try
        {
            var n = Marshal.ReadInt32(list);
            var result = new List<string>(n);
            for (var i = 0; i < n; i++)
                result.Add(Fixed(list + 8 + i * WlanNative.WLAN_PROFILE_INFO_SIZE));
            return result;
        }
        finally { WlanNative.WlanFreeMemory(list); }
    }

    /// <summary>Current connection, or null when not connected / not readable (Windows may hide Wi-Fi details
    /// from apps without location permission).</summary>
    public WlanCurrentConnection? CurrentConnection(Guid iface)
    {
        var err = WlanNative.WlanQueryInterface(_handle, ref iface, WlanNative.OpcodeCurrentConnection, IntPtr.Zero,
            out _, out var data, out _);
        if (err != 0) return null;
        try
        {
            var state = Marshal.ReadInt32(data);
            var profile = Fixed(data + 8);
            var ssidLen = Math.Clamp(Marshal.ReadInt32(data + 520), 0, 32);
            var ssidBytes = new byte[ssidLen];
            Marshal.Copy(data + 524, ssidBytes, 0, ssidLen);
            var bssid = new byte[6];
            Marshal.Copy(data + 560, bssid, 0, 6);
            return new WlanCurrentConnection(state, profile, Encoding.UTF8.GetString(ssidBytes), MacString(bssid));
        }
        finally { WlanNative.WlanFreeMemory(data); }
    }

    public void SetProfile(Guid iface, string profileName, string xml)
    {
        if (!profileName.StartsWith(WlanProfileXml.Prefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to write a profile not owned by Party Elephant");
        var err = WlanNative.WlanSetProfile(_handle, ref iface, 0, xml, null, true, IntPtr.Zero, out var reason);
        if (err != 0) throw new Win32Exception((int)err, $"WlanSetProfile failed: {WlanNative.ReasonToString(reason)}");
    }

    /// <summary>Deletes one of our own profiles. Returns false if it did not exist.</summary>
    public bool DeleteOwnProfile(Guid iface, string profileName)
    {
        if (!profileName.StartsWith(WlanProfileXml.Prefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to delete a profile not owned by Party Elephant");
        var err = WlanNative.WlanDeleteProfile(_handle, ref iface, profileName, IntPtr.Zero);
        if (err == WlanNative.ErrorNotFound) return false;
        Check(err, "WlanDeleteProfile");
        return true;
    }

    /// <summary>Asks the WLAN service to connect with a saved profile (any profile; used to return to the
    /// user's previous network, read-only for that profile).</summary>
    public void ConnectProfile(Guid iface, string profileName)
    {
        var p = new WlanNative.WLAN_CONNECTION_PARAMETERS
        {
            wlanConnectionMode = WlanNative.ConnectionModeProfile,
            strProfile = profileName,
            dot11BssType = WlanNative.BssTypeInfrastructure,
        };
        Check(WlanNative.WlanConnect(_handle, ref iface, ref p, IntPtr.Zero), "WlanConnect");
    }

    public void Scan(Guid iface) => WlanNative.WlanScan(_handle, ref iface, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Networks seen in the last scan; a network with a saved profile is listed once per profile plus once
    /// without one (WLAN_AVAILABLE_NETWORK).</summary>
    public IReadOnlyList<WlanAvailable> AvailableNetworks(Guid iface)
    {
        Check(WlanNative.WlanGetAvailableNetworkList(_handle, ref iface, 0, IntPtr.Zero, out var list), "WlanGetAvailableNetworkList");
        try
        {
            var n = Marshal.ReadInt32(list);
            var result = new List<WlanAvailable>(n);
            for (var i = 0; i < n; i++)
            {
                var p = list + 8 + i * WlanNative.WLAN_AVAILABLE_NETWORK_SIZE;
                var flags = (uint)Marshal.ReadInt32(p + 620);
                var profile = (flags & WlanNative.AvailableNetworkHasProfile) != 0 ? Fixed(p) : "";
                var ssid = ReadSsid(p + 512);
                result.Add(new WlanAvailable(ssid, profile,
                    Connectable: Marshal.ReadInt32(p + 556) != 0,
                    SignalPercent: Marshal.ReadInt32(p + 604),
                    Secured: Marshal.ReadInt32(p + 608) != 0,
                    AuthAlgorithm: Marshal.ReadInt32(p + 612),
                    Flags: (uint)Marshal.ReadInt32(p + 620)));
            }
            return result;
        }
        finally { WlanNative.WlanFreeMemory(list); }
    }

    /// <summary>Access points (BSS entries) seen in the last scan, with their frequency.</summary>
    public IReadOnlyList<WlanBss> BssList(Guid iface)
    {
        Check(WlanNative.WlanGetNetworkBssList(_handle, ref iface, IntPtr.Zero, 3 /* any */, false, IntPtr.Zero, out var list),
            "WlanGetNetworkBssList");
        try
        {
            var n = Marshal.ReadInt32(list + 4);
            var result = new List<WlanBss>(n);
            for (var i = 0; i < n; i++)
            {
                var p = list + 8 + i * WlanNative.WLAN_BSS_ENTRY_SIZE;
                var bssid = new byte[6];
                Marshal.Copy(p + 40, bssid, 0, 6);
                result.Add(new WlanBss(ReadSsid(p), MacString(bssid), Marshal.ReadInt32(p + 56),
                    Marshal.ReadInt32(p + 60), (uint)Marshal.ReadInt32(p + 92)));
            }
            return result;
        }
        finally { WlanNative.WlanFreeMemory(list); }
    }

    /// <summary>WCHAR[256] field: text up to the first NUL (the rest of the buffer may hold garbage).</summary>
    private static string Fixed(IntPtr p)
    {
        var s = Marshal.PtrToStringUni(p, 256);
        var nul = s.IndexOf('\0');
        return nul < 0 ? s : s[..nul];
    }

    private static string ReadSsid(IntPtr p)
    {
        var len = Math.Clamp(Marshal.ReadInt32(p), 0, 32);
        var bytes = new byte[len];
        Marshal.Copy(p + 4, bytes, 0, len);
        return Encoding.UTF8.GetString(bytes);
    }

    internal static string MacString(byte[] b) => string.Join(':', b.Select(x => x.ToString("x2")));

    private static void Check(uint err, string what)
    {
        if (err != 0) throw new Win32Exception((int)err, what + " failed");
    }
}
