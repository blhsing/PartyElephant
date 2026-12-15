namespace PartyElephant.Core.Broadcast;

/// <summary>One clip worth rendering ahead: exactly what the live path would send to /speak, and how much it is wanted.</summary>
/// <param name="Key">The <see cref="ClipKey"/> of this clip.</param>
/// <param name="Lang">Service language code ("zh" or "en").</param>
/// <param name="Text">The text sent to /speak (group spelling hint already applied).</param>
/// <param name="Priority">Higher renders first: likelihood times latency-criticality times the level's share of use.</param>
/// <param name="Source">Where the line comes from, e.g. "sizzle.done", "moment.PodiumFirst" (for logs and tests).</param>
public sealed record PrefetchItem(string Key, HostSeat Seat, string VoiceId, Delivery Level, string Lang, string Text, double Priority, string Source);

public sealed record PrefetchPlan(IReadOnlyList<PrefetchItem> Items, int CutByCap, int Candidates)
{
    public static readonly PrefetchPlan Empty = new([], 0, 0);

    /// <summary>A rough size on disk at 24 kHz s16 mono: 48 kB per second of speech, speech rate estimated from the text.</summary>
    public long EstimatedBytes => Items.Sum(i => SpeechCacheMath.EstimateBytes(i.Lang, i.Text));
}

public static class SpeechCacheMath
{
    public const int Rate = 24000;

    /// <summary>Seconds of speech for a line: about 4.5 Chinese characters or 2.6 English words per second, plus a half second of lead and tail.</summary>
    public static double EstimateSeconds(string lang, string text)
    {
        if (lang == "en") return text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Length / 2.6 + 0.5;
        return text.Count(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)) / 4.5 + 0.5;
    }

    public static long EstimateBytes(string lang, string text) => (long)(EstimateSeconds(lang, text) * Rate * 2) + 20;
}

/// <summary>What the planner needs to know about the party right now.</summary>
/// <param name="Lang">The lobby language the lines are written in ("zh-TW" or "en").</param>
/// <param name="GameId">The minigame selected (current or next); null plans the party moments only.</param>
/// <param name="GameName">Its display name in <paramref name="Lang"/>, for the "up next" line.</param>
/// <param name="Names">The players' names exactly as on the roster (duplicates and blanks are ignored).</param>
/// <param name="DaysToChristmas">For the greeting line; null as in <see cref="FactsSheet.DaysToChristmas"/>.</param>
/// <param name="PartyMoments">Also plan the lines of the party moments (greeting, gift picker, podium, sign-off).</param>
/// <param name="LaterGames">Minigames that may follow (the rest of the party's order, or the chosen set in the lobby): planned after everything of the selected game, at a third of the priority.</param>
public sealed record PrefetchInput(
    VoiceCatalogue Catalogue, HostVoice PlayByPlay, HostVoice Colour, string Lang, string? GameId, string? GameName,
    IReadOnlyList<string> Names, PartySetup Setup, int? DaysToChristmas, bool PartyMoments = true, int MaxClips = PrefetchPlanner.DefaultMaxClips, IReadOnlyList<string>? LaterGames = null);

/// <summary>
/// Works out which (host voice, level, text) clips the live path is likely to ask for, so they can be rendered ahead
/// (plan 4.9: a live /speak costs 100 to 1000 ms to first audio and the server has little capacity). It mirrors what the
/// <see cref="Director"/> and <see cref="MomentPlans"/> would send, with every player's name filled in once and the
/// generic lines once, and returns them best first, cut at <see cref="PrefetchInput.MaxClips"/>.
/// <para>Priority = 10 x likelihood of the kind (its event significance, 1 for start and winner) x level share (1 for the
/// level the director most likely picks, 0.6 for the other). Play-by-play calls are the latency-critical ones, so colour-seat
/// lines (tips, reactions, fallbacks) are scaled by 0.4. Levels per kind: lively and shouting (shouting first when the
/// event is big or the excitement it causes reaches 0.4, see <see cref="Director.DeliveryFor"/>), dramatic only for the
/// winner call and the first podium place. Lines of the interruption phrase are not planned: an interrupted call is the
/// phrase and the call joined into one text, which is rendered live once and cached for repeats.</para>
/// </summary>
public static class PrefetchPlanner
{
    public const int DefaultMaxClips = 600;
    private const int Variants = 12;
    /// <summary>Priority share of a game that is not the selected one (its clips come after the selected game's best ones).</summary>
    public const double LaterGameShare = 0.35;

    private const double PartyGreeting = 9.4, PartyKey = 4.5, PartyPicker = 3.5, PartyFallback = 1.6;

    public static PrefetchPlan Plan(PrefetchInput input)
    {
        var names = input.Names.Select(n => n?.Trim() ?? "").Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var validator = new LineValidator(input.Lang);
        validator.SetRoster(names, input.Setup.AllowedTerms());
        string lang = input.Lang == "en" ? "en" : "zh";
        var found = new Dictionary<string, PrefetchItem>();
        int candidates = 0;

        void Add(HostSeat seat, Delivery level, string text, double priority, string source, bool playByPlayCheck)
        {
            if (!validator.Check(text, playByPlayCheck).Ok) return;          // the director would never speak it
            var voice = seat == HostSeat.PlayByPlay ? input.PlayByPlay : input.Colour;
            string spoken = input.Setup.ForSpeech(text);
            string key = ClipKey.Compute(voice.Id, level, lang, spoken, ClipKey.VoiceVersion(input.Catalogue, voice, level, lang));
            candidates++;
            if (found.TryGetValue(key, out var have) && have.Priority >= priority) return;
            found[key] = new PrefetchItem(key, seat, voice.Id, level, lang, spoken, priority, source);
        }

        if (input.GameId is { } game) PlanGame(input, game, names, Add);
        foreach (string later in (input.LaterGames ?? []).Where(g => g != input.GameId).Distinct())
            PlanGame(input, later, names, (seat, level, text, pri, src, pbp) => Add(seat, level, text, Math.Min(pri, 10) * LaterGameShare, src, pbp));
        if (input.PartyMoments) PlanMoments(input, names, Add);

        var ordered = found.Values.OrderByDescending(i => i.Priority).ThenBy(i => i.Source, StringComparer.Ordinal).ThenBy(i => i.Text, StringComparer.Ordinal).ToList();
        int cut = Math.Max(0, ordered.Count - input.MaxClips);
        return new PrefetchPlan(cut > 0 ? ordered.Take(input.MaxClips).ToList() : ordered, cut, candidates);
    }

    private delegate void AddLine(HostSeat seat, Delivery level, string text, double priority, string source, bool playByPlayCheck);

    private static void PlanGame(PrefetchInput input, string game, List<string> names, AddLine add)
    {
        string lang = input.Lang;
        // generic lines, once: the start call and the colour host's tips and reactions
        foreach (var level in new[] { Delivery.Shouting, Delivery.Lively })
            foreach (var (t, v) in TemplateVariants(lang, game, "start"))
                add(HostSeat.PlayByPlay, level, t, 100 - v * 0.1 - (level == Delivery.Shouting ? 0 : 1), game + ".start", true);
        // the hosts' own banter exchanges (tips asked and answered, jokes, chat) and the summaries of a busy stretch: either host may say them
        int b = 0;
        foreach (var ex in BanterPool.Exchanges(lang, game, BanterPool.Setting.Round))
            foreach (var l in ex)
                foreach (var seat in new[] { HostSeat.PlayByPlay, HostSeat.Colour })
                    add(seat, Delivery.Lively, l.Text, 4.0 - b++ * 0.001, game + ".banter", false);
        foreach (var (t, v) in TemplateVariants(lang, game, "summary"))
            foreach (var seat in new[] { HostSeat.PlayByPlay, HostSeat.Colour })
                add(seat, Delivery.Shouting, t, 3.0 - v * 0.05, game + ".summary", false);
        foreach (var level in new[] { Delivery.Shouting, Delivery.Lively })
            foreach (var (t, v) in TemplateVariants(lang, game, "react"))
                add(HostSeat.Colour, level, t, (level == Delivery.Shouting ? 6.5 : 5.0) - v * 0.05, game + ".react", false);

        // the winner call: dramatic, one per player (each is equally likely to win, so none outranks another)
        foreach (var (name, i) in names.Select((n, i) => (n, i)))
            foreach (var (t, v) in TemplateVariants(lang, game, "winner", name))
                add(HostSeat.PlayByPlay, Delivery.Dramatic, t, 7.0 - v * 0.1 - i * 0.0001, game + ".winner", true);

        // instant replays (highlight layer): the replay call and the colour host's review after it, no names so the set stays small
        if (game is "rally")
        {
            foreach (var level in new[] { Delivery.Shouting, Delivery.Lively })
                foreach (var (t, v) in TemplateVariants(lang, game, "replay"))
                    add(HostSeat.PlayByPlay, level, t, 3.0 - v * 0.05 - (level == Delivery.Shouting ? 0 : 0.5), game + ".replay", true);
            foreach (string rk in Director.ReviewKinds)
                foreach (var (t, v) in TemplateVariants(lang, game, "review." + rk))
                    add(HostSeat.Colour, Delivery.Lively, t, 2.5 - v * 0.05, game + ".review." + rk, false);
        }

        // play-by-play calls with a name: every kind the feed scores high enough to reach the director
        foreach (string kind in EventFeed.Kinds(game).Distinct())
        {
            float max = EventFeed.MaxSignificance(game, kind) ?? 0;
            if (max < EventFeed.MinSignificance) continue;        // can never be called
            float sig = EventFeed.MaxSignificance(game, kind)!.Value;
            if (kind is "hit" or "shoved" or "pop") sig = Math.Max(0.25f, sig - 0.1f);   // an average strong hit, not the extreme
            bool shoutFirst = sig >= BroadcastEvent.BigAt || sig / 1.5 >= 0.4;
            var order = shoutFirst ? new[] { Delivery.Shouting, Delivery.Lively } : [Delivery.Lively, Delivery.Shouting];
            for (int l = 0; l < order.Length; l++)
            {
                double share = l == 0 ? 1.0 : 0.6;
                // a level that only counts when several things are going on at once (a big call is almost never lively)
                if (l == 1 && sig >= BroadcastEvent.BigAt) share = 0.35;
                foreach (var (name, i) in names.Select((n, i) => (n, i)))
                    foreach (var (t, v) in TemplateVariants(lang, game, kind, name))
                        add(HostSeat.PlayByPlay, order[l], t, 10 * sig * share - v * 0.05 - i * 0.0001, game + "." + kind, true);
            }
        }
    }

    /// <summary>The lines of a template kind, each with its variant index; {name} filled in when a name is given.</summary>
    private static IEnumerable<(string Text, int Variant)> TemplateVariants(string lang, string game, string kind, string? name = null)
    {
        var pool = TemplateLines.Candidates(lang, game, kind);
        for (int i = 0; i < pool.Length; i++)
        {
            bool needsName = pool[i].Contains("{name}", StringComparison.Ordinal);
            if (needsName && name is null) continue;
            if (!needsName && name is not null) continue;
            yield return (needsName ? pool[i].Replace("{name}", name!) : pool[i], i);
        }
    }

    private static void PlanMoments(PrefetchInput input, List<string> names, AddLine add)
    {
        string lang = input.Lang;
        var setup = input.Setup;
        // lines of a moment as MomentPlans writes them: several seeds so every random pick shows up
        void Lines(Moment m, double keyPriority, double fallbackPriority, string source)
        {
            var seen = new HashSet<string>();
            for (int seed = 0; seed < Variants; seed++)
            {
                var plan = MomentPlans.Plan(m, lang, setup, input.DaysToChristmas, new Random(seed));
                foreach (var l in plan.Key)
                    if (seen.Add(l.Seat + "|" + l.Text)) add(l.Seat, l.Delivery ?? Delivery.Lively, l.Text, keyPriority - seed * 0.001, source, false);
                foreach (var l in plan.Fallback)
                    if (seen.Add(l.Seat + "|" + l.Text))
                        add(l.Seat, l.Delivery ?? Delivery.Lively, l.Text, fallbackPriority * (l.Seat == HostSeat.Colour && plan.Key.Count > 0 ? 0.4 : 1) - seed * 0.001, source + ".fallback", false);
            }
        }

        Lines(new Moment(MomentKind.LobbyGreeting, []), PartyGreeting, PartyGreeting - 0.1, "moment.LobbyGreeting");
        if (input.GameId is { } g) Lines(new Moment(MomentKind.BeforeGame, [], g, input.GameName), PartyKey, PartyKey - 2, "moment.BeforeGame");
        Lines(new Moment(MomentKind.SignOff, []), PartyFallback + 0.5, PartyFallback, "moment.SignOff");
        foreach (var (name, i) in names.Select((n, i) => (n, i)))
        {
            double tie = i * 0.0001;
            Lines(new Moment(MomentKind.PodiumFirst, [name], Place: 1), PartyKey + 1 - tie, PartyFallback, "moment.PodiumFirst");
            Lines(new Moment(MomentKind.PodiumSecond, [name], Place: 2), PartyKey - 0.5 - tie, PartyFallback, "moment.PodiumSecond");
            Lines(new Moment(MomentKind.PodiumThird, [name], Place: 3), PartyKey - 0.5 - tie, PartyFallback, "moment.PodiumThird");
            Lines(new Moment(MomentKind.GiftPicker, [name]), PartyPicker - tie, PartyFallback - 0.1, "moment.GiftPicker");
        }
    }
}
