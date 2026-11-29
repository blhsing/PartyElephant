using System.Security;
using System.Security.Cryptography;
using System.Text;
using PartyElephant.Net.Hotspot;

namespace PartyElephant.Net.Upstream;

public enum WlanAuth { Wpa2Psk, Wpa3Sae, Open, Owe }

/// <summary>Builds the temporary WLAN profile used to join a provider phone's hotspot.</summary>
public static class WlanProfileXml
{
    /// <summary>Every profile the game creates starts with this; anything else is the user's and is never
    /// modified or deleted.</summary>
    public const string Prefix = "PartyElephant-Uplink-";

    /// <summary>Stable per-SSID profile name (SSID itself is not used: it may contain characters netsh or the
    /// Settings app handle badly).</summary>
    public static string ProfileName(string ssid)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(ssid));
        return Prefix + Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
    }

    public static string Build(string profileName, string ssid, string password, WlanAuth auth)
    {
        var ssidHex = Convert.ToHexString(Encoding.UTF8.GetBytes(ssid));
        var keyType = HotspotConfigValidator.IsHexKey(password) ? "networkKey" : "passPhrase";
        var (authName, encryption) = auth switch
        {
            WlanAuth.Wpa3Sae => ("WPA3SAE", "AES"),
            WlanAuth.Open => ("open", "none"),
            WlanAuth.Owe => ("OWE", "AES"),
            _ => ("WPA2PSK", "AES"),
        };
        var sharedKey = auth is WlanAuth.Open or WlanAuth.Owe ? "" : $"""

                  <sharedKey>
                    <keyType>{keyType}</keyType>
                    <protected>false</protected>
                    <keyMaterial>{E(password)}</keyMaterial>
                  </sharedKey>
            """;
        return $"""
            <?xml version="1.0"?>
            <WLANProfile xmlns="http://www.microsoft.com/networking/WLAN/profile/v1">
              <name>{E(profileName)}</name>
              <SSIDConfig>
                <SSID>
                  <hex>{ssidHex}</hex>
                  <name>{E(ssid)}</name>
                </SSID>
                <nonBroadcast>true</nonBroadcast>
              </SSIDConfig>
              <connectionType>ESS</connectionType>
              <connectionMode>manual</connectionMode>
              <autoSwitch>false</autoSwitch>
              <MSM>
                <security>
                  <authEncryption>
                    <authentication>{authName}</authentication>
                    <encryption>{encryption}</encryption>
                    <useOneX>false</useOneX>
                  </authEncryption>{sharedKey}
                </security>
              </MSM>
            </WLANProfile>
            """;
    }

    /// <summary>Same XML with the key replaced, for logs and dry runs.</summary>
    public static string Redact(string xml, string password) =>
        xml.Replace("<keyMaterial>" + E(password) + "</keyMaterial>", "<keyMaterial>********</keyMaterial>");

    private static string E(string s) => SecurityElement.Escape(s) ?? "";
}

/// <summary>What <see cref="NetworkControl.JoinWifiAsync"/> would do (dry run): the user's saved profile, or our
/// temporary profile with these authentication attempts.</summary>
public sealed record WifiJoinPlan(
    string? Error,
    string Ssid,
    string? SavedProfile,
    string? TempProfile,
    WlanAuth[] Auths,
    string? ProfileXmlRedacted,
    bool SeenInScan);

/// <summary>What <see cref="NetworkControl.UsePhoneUplinkAsync"/> will do, without doing it (dry run).</summary>
public sealed record PhoneUplinkPlan(
    string? ValidationError,
    string WifiInterface,
    string ProfileName,
    string ProfileXmlRedacted,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> EquivalentNetshCommands);
