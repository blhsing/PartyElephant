namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The host's answers to the party-setup step (plan 4.7 item 6). Every line that names a place or a group takes the
/// name from here and nowhere else: it goes into the writer's facts, into the validator's allowed words, and (the city
/// only) into research. The group name never goes to a search.
/// </summary>
public sealed record PartySetup(string? City, string? Group, string? GroupSpelling, bool NameJokes)
{
    public static readonly PartySetup None = new(null, null, null, true);

    public static PartySetup From(GameSettings s) =>
        new(GameSettings.CleanText(s.PartyCity), GameSettings.CleanText(s.PartyGroup), GameSettings.CleanText(s.PartyGroupSpelling), s.NameJokes);

    /// <summary>Words that may appear in a line exactly as written (Latin letters included): the city and the group.</summary>
    public IEnumerable<string> AllowedTerms()
    {
        if (City is not null) yield return City;
        if (Group is not null) yield return Group;
    }

    /// <summary>
    /// The text for the speech model: the group name replaced by its spelling hint when there is one. The caption shows
    /// the original text. No hint, or no group, leaves the text alone.
    /// </summary>
    public string ForSpeech(string text) =>
        Group is { } g && !string.IsNullOrWhiteSpace(GroupSpelling) ? text.Replace(g, GroupSpelling!.Trim(), StringComparison.Ordinal) : text;
}
