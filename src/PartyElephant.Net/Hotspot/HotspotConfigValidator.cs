using System.Text;
using PartyElephant.Net.Contracts;

namespace PartyElephant.Net.Hotspot;

/// <summary>Validation of hotspot / Wi-Fi credentials. Error values are i18n keys.</summary>
public static class HotspotConfigValidator
{
    public const string ErrSsidEmpty = "net.err.ssidEmpty";
    public const string ErrSsidTooLong = "net.err.ssidTooLong";        // > 32 UTF-8 bytes
    public const string ErrPasswordLength = "net.err.passwordLength";  // WPA2: 8–63 characters
    public const string ErrPasswordChars = "net.err.passwordChars";    // printable ASCII only

    /// <summary>Validates a game hotspot config (WPA2-Personal passphrase: 8–63 printable ASCII).</summary>
    public static string? Validate(HotspotConfig config) =>
        ValidateSsid(config.Ssid) ?? ValidatePassphrase(config.Password, allowHexKey: false);

    public static string? ValidateSsid(string? ssid)
    {
        if (string.IsNullOrWhiteSpace(ssid)) return ErrSsidEmpty;
        if (Encoding.UTF8.GetByteCount(ssid) > 32) return ErrSsidTooLong;
        return null;
    }

    /// <summary>WPA2 passphrase: 8–63 printable ASCII characters (IEEE 802.11i). For joining a phone's
    /// hotspot a 64-digit hex raw key is also accepted.</summary>
    public static string? ValidatePassphrase(string? password, bool allowHexKey)
    {
        if (password is null) return ErrPasswordLength;
        if (allowHexKey && IsHexKey(password)) return null;
        if (password.Length is < 8 or > 63) return ErrPasswordLength;
        foreach (var c in password)
            if (c < 0x20 || c > 0x7E) return ErrPasswordChars;
        return null;
    }

    public static bool IsHexKey(string password) =>
        password.Length == 64 && password.All(Uri.IsHexDigit);

    /// <summary>Random password of unambiguous characters (no 0/O, 1/l/I), default 8 characters.</summary>
    public static string RandomPassword(int length = 8)
    {
        const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789";
        Span<char> chars = stackalloc char[length];
        for (var i = 0; i < length; i++)
            chars[i] = alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(chars);
    }
}
