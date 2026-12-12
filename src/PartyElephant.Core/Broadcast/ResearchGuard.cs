namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The rule of plan 4.7 item 5: player names are never sent to a search engine or any outside research service, and neither
/// is the group name. The research sheet (another part of the broadcast) builds its queries only through
/// <see cref="Query"/> and checks any text it is about to send with <see cref="IsSafe"/>.
/// </summary>
public static class ResearchGuard
{
    /// <summary>A research query from the place, a topic and the month: nothing about the players or the group.</summary>
    public static string? Query(PartySetup setup, string topic, DateTimeOffset now, string lang)
    {
        if (string.IsNullOrWhiteSpace(topic)) return null;
        string month = lang == "en" ? now.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : $"{now.Year}年{now.Month}月";
        return setup.City is { } city ? $"{city} {topic} {month}" : $"{topic} {month}";
    }

    /// <summary>False when the text holds a player's name or the group name (any outside request must pass this).</summary>
    public static bool IsSafe(string text, IEnumerable<string> playerNames, string? groupName)
    {
        foreach (var n in playerNames)
            if (!string.IsNullOrWhiteSpace(n) && text.Contains(n, StringComparison.OrdinalIgnoreCase)) return false;
        return string.IsNullOrWhiteSpace(groupName) || !text.Contains(groupName, StringComparison.OrdinalIgnoreCase);
    }
}
