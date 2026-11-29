namespace PartyElephant.Net.Upstream;

/// <summary>Wi-Fi band/channel from a centre frequency (kHz, as WLAN_BSS_ENTRY reports it).</summary>
public static class WlanBands
{
    public const string Band24 = "2.4GHz";
    public const string Band5 = "5GHz";
    public const string Band6 = "6GHz";

    public static string Band(uint freqKHz) => freqKHz switch
    {
        < 3_000_000 => Band24,
        < 5_925_000 => Band5,
        _ => Band6,
    };

    public static int? Channel(uint freqKHz)
    {
        var mhz = (int)(freqKHz / 1000);
        if (mhz == 2484) return 14;
        if (mhz is >= 2412 and < 2484) return (mhz - 2407) / 5;
        if (mhz is >= 5150 and < 5925) return (mhz - 5000) / 5;
        if (mhz is >= 5925 and <= 7125) return (mhz - 5950) / 5;
        return null;
    }

    /// <summary>5 GHz channels 52–144 are DFS (radar) channels in most regulatory domains; Windows usually cannot
    /// run the Mobile Hotspot on them.</summary>
    public static bool IsDfs(string band, int? channel) => band == Band5 && channel is >= 52 and <= 144;

    /// <summary>DOT11_AUTH_ALGORITHM → short name; enterprise (802.1X) cannot be joined with a password.</summary>
    public static (string Name, bool Joinable) Auth(int algorithm, bool secured) => algorithm switch
    {
        1 => secured ? ("other", false) : ("open", true),   // open (may still use WEP: not supported)
        4 => ("wpa", true),                                  // WPA-PSK (legacy)
        7 => ("wpa2", true),                                 // RSNA-PSK
        9 => ("wpa3", true),                                 // WPA3-SAE
        10 => ("owe", true),                                 // enhanced open
        3 or 6 or 8 or 11 => ("enterprise", false),
        _ => ("other", false),
    };
}
