using System.Security.Cryptography;
using System.Text;

namespace PartyElephant.Net.Setup;

/// <summary>
/// %WINDIR%\System32\drivers\etc\hosts.ics — read by the Windows ICS DNS proxy (the resolver hotspot clients
/// use at 192.168.137.1:53). Same syntax as the hosts file. The game's entries live in one marked block so they
/// can be removed exactly, leaving anything else in the file alone.
/// </summary>
public static class HostsIcsFile
{
    public const string BeginMarker = "# BEGIN PartyElephant captive-portal probes";
    public const string EndMarker = "# END PartyElephant captive-portal probes";

    public static string FilePath => Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts.ics");
    public static string BackupPath => FilePath + ".partyelephant.bak";

    public static string BuildBlock(string address)
    {
        var sb = new StringBuilder();
        sb.Append(BeginMarker).Append(" (added by PartyElephant network setup; removed by its uninstall)\r\n");
        foreach (var (host, usedBy) in CaptiveProbes.Hosts)
            sb.Append(address).Append(' ').Append(host).Append("    # ").Append(usedBy).Append("\r\n");
        sb.Append(EndMarker).Append("\r\n");
        return sb.ToString();
    }

    public static string BlockHash(string block) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(block)), 0, 8);

    /// <summary>Content with our block replaced by <paramref name="block"/> (appended if absent).</summary>
    public static string WithBlock(string? content, string block)
    {
        var rest = WithoutBlock(content ?? "");
        if (rest.Length > 0 && !rest.EndsWith('\n')) rest += "\r\n";
        return rest + block;
    }

    /// <summary>Content with our block (markers included) removed; everything else unchanged.</summary>
    public static string WithoutBlock(string content)
    {
        var begin = content.IndexOf(BeginMarker, StringComparison.Ordinal);
        if (begin < 0) return content;
        var end = content.IndexOf(EndMarker, begin, StringComparison.Ordinal);
        if (end < 0) return content; // malformed: leave alone
        var after = end + EndMarker.Length;
        while (after < content.Length && (content[after] == '\r' || content[after] == '\n')) after++;
        return content[..begin] + content[after..];
    }

    public static string? ExtractBlock(string? content)
    {
        if (content is null) return null;
        var begin = content.IndexOf(BeginMarker, StringComparison.Ordinal);
        if (begin < 0) return null;
        var end = content.IndexOf(EndMarker, begin, StringComparison.Ordinal);
        if (end < 0) return null;
        var after = end + EndMarker.Length;
        if (after < content.Length && content[after] == '\r') after++;
        if (after < content.Length && content[after] == '\n') after++;
        return content[begin..after];
    }

    public static string? ReadOrNull()
    {
        try { return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null; }
        catch { return null; }
    }
}
