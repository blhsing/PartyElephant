namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The live broadcast's state machine (plan 4.5). No model decides timing: events come in, speech requests come out.
/// Time is seconds on any steady clock the caller keeps (game time, so a pause stops it).
/// <list type="bullet">
/// <item>Play-by-play beats banter: a significant event may cut a banter line at once (with a short interruption phrase).</item>
/// <item>A play-by-play line that would start more than <see cref="StaleSeconds"/> after its event is dropped; play-by-play lines are never queued behind each other.</item>
/// <item>The excitement level (0..1, decays) picks the delivery: lively, shouting, or dramatic for a winner call.</item>
/// <item>Dead air: after <see cref="QuietSeconds"/> of silence the colour host says a tip (or the writer is asked for banter).</item>
/// <item>Talk budget: speech never fills more than <see cref="BudgetMax"/> of the last minute for banter.</item>
/// <item>Memory: a line said recently is not said again; a validator rejects bad lines and the next candidate is used.</item>
/// </list>
/// </summary>
public sealed class Director
{
    public const double StaleSeconds = 1.5;
    public const double MinGapSeconds = 0.7;
    public const double SameEventCooldown = 2.5;
    public const double QuietSeconds = 4.0;
    public const double BudgetWindow = 60.0, BudgetMax = 0.65;
    public const double ExcitementHalfLife = 4.0;
    public const double ReactDelay = 1.4, ReactPatience = 1.5;
    public const double ReviewPatience = 6.0;
    private const int MemorySize = 12;
    /// <summary>A template is never used again within this many lines (whatever name fills it): no phrase twice in a row.</summary>
    public const int NoRepeatLines = 2;
    /// <summary>Seconds before the same tip, reaction or review template may come back (calls only follow the line rule).</summary>
    public const double IdleRepeatSeconds = 120, ColourRepeatSeconds = 30;

    private readonly string _lang;
    private readonly Random _rng;
    private readonly LineValidator _validator;
    private readonly List<(BroadcastEvent E, double At)> _pending = [];
    private readonly List<(double At, float Sig)> _recent = [];
    private readonly List<string> _memory = [];
    private readonly List<string> _recentTemplates = [];
    private readonly Dictionary<string, double> _templateUsedAt = [];
    private readonly List<(double Start, double Duration)> _spoken = [];
    private readonly Dictionary<(string Kind, int Player), double> _lastCall = [];
    private double _lastSpeechEnd = double.NegativeInfinity;
    private double _lastCallStart = double.NegativeInfinity;
    private double _reactAt = -1;
    private bool _replayActive;
    private string? _reviewKind;
    private double _reviewAt = -1, _reviewExpires = -1;

    public Director(string lang, Random rng, LineValidator validator)
    {
        _lang = lang == "en" ? "en" : "zh-TW";
        _rng = rng;
        _validator = validator;
    }

    /// <summary>The minigame being called (picks its templates and tips).</summary>
    public string GameId { get; set; } = "";

    /// <summary>True when a live writer supplies banter: then dead air returns nothing here and <see cref="WantsBanter"/> says when to ask.</summary>
    public bool UseWriter { get; set; }

    public IReadOnlyList<string> Memory => _memory;

    /// <summary>True while an instant replay is on screen: live calls that are not big are dropped (the inset shows them and the replay call comes first), banter is not asked for.</summary>
    public bool ReplayActive => _replayActive;

    /// <summary>Review kinds with a template (<c>*.review.kind</c>).</summary>
    public static readonly string[] ReviewKinds = ["overtake", "crash", "jump", "fell", "item", "boost", "steal", "pop", "finish"];

    /// <summary>Forget everything about the last game (the memory of used lines stays across games).</summary>
    public void ResetGame(string gameId, double now)
    {
        GameId = gameId;
        _pending.Clear(); _recent.Clear(); _lastCall.Clear();
        _replayActive = false; _reviewKind = null; _reviewAt = -1;
        _reactAt = -1;
        _lastSpeechEnd = now;       // the first banter waits for a quiet spell, not for the game start
    }

    /// <summary>
    /// Counts an event towards the excitement level only: no speech request follows. The crowd uses this when the hosts
    /// are not available (no speech server, the Fallback and crowd-only modes), so the beds still follow the action.
    /// </summary>
    public void Observe(BroadcastEvent e, double now)
    {
        _recent.Add((now, e.Significance));
        if (_recent.Count > 64) _recent.RemoveRange(0, _recent.Count - 64);
    }

    /// <summary>
    /// An instant replay starts (highlight layer): the play-by-play host calls it ("and here is the replay"), and while it runs live calls that are
    /// not big are dropped. <paramref name="reviewKind"/> (one of <see cref="ReviewKinds"/>, or null for none) is what the colour host reviews after it.
    /// </summary>
    public void ReplayStarted(string? reviewKind, int playerId, string? name, double now)
    {
        _replayActive = true;
        _reviewKind = reviewKind is not null && Array.IndexOf(ReviewKinds, reviewKind) >= 0 ? reviewKind : null;
        _reviewAt = -1;
        _pending.RemoveAll(p => !p.E.Big && p.E.Kind != "replay");
        _pending.Add((new BroadcastEvent(GameId, "replay", 0, playerId, name, null, 0.6f), now));
    }

    /// <summary>The replay is over: the colour host reviews it (a short analysis) once the line before it has ended, if the talk budget allows.</summary>
    public void ReplayEnded(double now)
    {
        _replayActive = false;
        if (_reviewKind is not null) { _reviewAt = now + 0.4; _reviewExpires = now + ReviewPatience; }
    }

    public void Push(BroadcastEvent e, double now)
    {
        Observe(e, now);
        if (e.Significance >= EventFeed.MinSignificance || e.Kind is "start" or "winner") _pending.Add((e, now));
    }

    /// <summary>0..1, recent significance summed with an exponential fade.</summary>
    public double Excitement(double now)
    {
        double sum = 0;
        foreach (var (at, sig) in _recent) sum += sig * Math.Pow(0.5, Math.Max(0, now - at) / ExcitementHalfLife);
        return Math.Clamp(sum / 1.5, 0, 1);
    }

    public Delivery DeliveryFor(BroadcastEvent? e, double now)
    {
        if (e?.Kind == "winner") return Delivery.Dramatic;
        double ex = Excitement(now);
        if (ex >= 0.85) return Delivery.Dramatic;
        return ex >= 0.4 || (e?.Big ?? false) ? Delivery.Shouting : Delivery.Lively;
    }

    /// <summary>Report that a line was spoken (start time and length in seconds), for the talk budget and dead-air timer.</summary>
    public void Spoken(double start, double duration)
    {
        _spoken.Add((start, duration));
        _spoken.RemoveAll(s => s.Start + s.Duration < start - BudgetWindow);
        _lastSpeechEnd = Math.Max(_lastSpeechEnd, start + duration);
    }

    /// <summary>Fraction of the last minute that speech filled.</summary>
    public double TalkShare(double now)
    {
        double lo = now - BudgetWindow, used = 0;
        foreach (var (s, d) in _spoken) used += Math.Max(0, Math.Min(s + d, now) - Math.Max(s, lo));
        return used / BudgetWindow;
    }

    /// <summary>The writer should be asked for banter now: quiet long enough, calm, and under the talk budget.</summary>
    public bool WantsBanter(double now, bool speaking) =>
        UseWriter && !speaking && !_replayActive && _reviewKind is null && _pending.Count == 0 && now - _lastSpeechEnd >= QuietSeconds
        && Excitement(now) < 0.6 && TalkShare(now) < BudgetMax;

    /// <summary>
    /// Ask what to say now. <paramref name="speaking"/>: a line is being spoken; <paramref name="speakingBanter"/>: it is
    /// banter (so play-by-play may cut it). Returns null when there is nothing to say yet.
    /// </summary>
    public SpeechRequest? Poll(double now, bool speaking, bool speakingBanter)
    {
        if (double.IsNegativeInfinity(_lastSpeechEnd)) _lastSpeechEnd = now;      // the quiet timer starts at the first poll
        _pending.RemoveAll(p => now - p.At > StaleSeconds);
        if (_replayActive) _pending.RemoveAll(p => !p.E.Big && p.E.Kind != "replay");     // a live call would talk over the replay

        if (_pending.Count > 0 && !(speaking && !speakingBanter) && now - _lastCallStart >= MinGapSeconds)
        {
            foreach (var p in _pending.OrderByDescending(p => p.E.Significance).ThenByDescending(p => p.At).ToList())
            {
                var e = p.E;
                if (speaking && !(e.Big || e.Significance >= 0.5f)) continue;          // a small call waits for the banter to end
                if (_lastCall.TryGetValue((e.Kind, e.PlayerId), out double last) && now - last < SameEventCooldown
                    && e.Kind is not ("start" or "winner")) { _pending.Remove(p); continue; }
                string? text = null;
                for (int attempt = 0; attempt < 3 && text is null; attempt++)
                {
                    var t = PickFresh(e.GameId, e.Kind, e.Name, now, 0);
                    if (t is not null && _validator.Check(t, playByPlay: true).Ok) text = t;
                }
                _pending.Remove(p);
                if (text is null) continue;
                var delivery = DeliveryFor(e, now);
                Remember(text);
                _lastCall[(e.Kind, e.PlayerId)] = now;
                _lastCallStart = now;
                _lastSpeechEnd = Math.Max(_lastSpeechEnd, now);
                if (e.Big && _rng.NextDouble() < 0.5) _reactAt = now + ReactDelay;
                string? phrase = speaking ? PickFresh(e.GameId, "interrupt", null, now, 0) : null;
                return new SpeechRequest(HostSeat.PlayByPlay, text, delivery, true, speaking, phrase) { CreatedAt = p.At };
            }
        }

        if (speaking) return null;

        if (_reviewKind is not null && !_replayActive)
        {
            if (_reviewAt < 0 || now > _reviewExpires) { if (now > _reviewExpires) _reviewKind = null; }
            else if (now >= _reviewAt && _pending.Count == 0)
            {
                string kind = _reviewKind;
                _reviewKind = null;
                if (TalkShare(now) < BudgetMax)
                {
                    var t = PickFresh(GameId, "review." + kind, null, now, ColourRepeatSeconds);
                    if (t is not null && _validator.Check(t, playByPlay: false).Ok)
                    {
                        Remember(t);
                        _lastSpeechEnd = Math.Max(_lastSpeechEnd, now);
                        return new SpeechRequest(HostSeat.Colour, t, Delivery.Lively, false) { CreatedAt = now };
                    }
                }
            }
        }

        if (_reactAt >= 0)
        {
            if (now > _reactAt + ReactPatience) _reactAt = -1;
            else if (now >= _reactAt)
            {
                _reactAt = -1;
                var t = PickFresh(GameId, "react", null, now, ColourRepeatSeconds);
                if (t is not null && _validator.Check(t, playByPlay: false).Ok)
                {
                    Remember(t);
                    return new SpeechRequest(HostSeat.Colour, t, DeliveryFor(null, now), false) { CreatedAt = now };
                }
            }
        }

        if (!UseWriter && !_replayActive && _reviewKind is null && _pending.Count == 0 && now - _lastSpeechEnd >= QuietSeconds
            && Excitement(now) < 0.6 && TalkShare(now) < BudgetMax)
        {
            var t = PickFresh(GameId, "idle", null, now, IdleRepeatSeconds);
            if (t is not null && _validator.Check(t, playByPlay: false).Ok)
            {
                Remember(t);
                _lastSpeechEnd = now;       // a tip counts as speech from now, so the next one waits too
                return new SpeechRequest(HostSeat.Colour, t, Delivery.Lively, false) { CreatedAt = now };
            }
        }
        return null;
    }

    /// <summary>
    /// A template line for this kind with the name filled in, never the template of the line before (so "X's balloon
    /// popped!" is not followed by "Y's balloon popped!"), not one of the last <see cref="NoRepeatLines"/> while another
    /// choice exists, and not one used less than <paramref name="minGap"/> seconds ago; among the rest the ones not used for longest come first. Null (say nothing) when every choice is too
    /// recent: silence beats a repeated phrase.
    /// </summary>
    private string? PickFresh(string gameId, string kind, string? name, double now, double minGap)
    {
        var pool = TemplateLines.Candidates(_lang, gameId, kind);
        if (pool.Length == 0) return null;
        bool GapOk(string t) => !(_templateUsedAt.TryGetValue(t, out double at) && now - at < minGap);
        var ok = pool.Where(t => !_recentTemplates.Contains(t) && GapOk(t)).ToArray();
        // a small pool: anything but the very last template (never the same phrase twice in a row)
        if (ok.Length == 0) ok = pool.Where(t => (_recentTemplates.Count == 0 || t != _recentTemplates[^1]) && GapOk(t)).ToArray();
        if (ok.Length == 0) return null;
        double Last(string t) => _templateUsedAt.TryGetValue(t, out double at) ? at : double.NegativeInfinity;
        double oldest = ok.Min(Last);
        var best = ok.Where(t => Last(t) == oldest || !_memory.Any(m => SameTemplate(m, t))).ToArray();
        string tpl = best[_rng.Next(best.Length)];
        _recentTemplates.Add(tpl);
        if (_recentTemplates.Count > NoRepeatLines) _recentTemplates.RemoveAt(0);
        _templateUsedAt[tpl] = now;
        string who = string.IsNullOrWhiteSpace(name) ? (_lang == "en" ? "a player" : "某位玩家") : name;
        return tpl.Replace("{name}", who);
    }

    private static bool SameTemplate(string line, string template)
    {
        int i = template.IndexOf("{name}", StringComparison.Ordinal);
        if (i < 0) return line == template;
        string head = template[..i], tail = template[(i + 6)..];
        return line.Length >= head.Length + tail.Length && line.StartsWith(head, StringComparison.Ordinal) && line.EndsWith(tail, StringComparison.Ordinal);
    }

    /// <summary>Record a line (also one written by the live writer) so it is not repeated soon.</summary>
    public void Remember(string text)
    {
        _memory.Add(text);
        if (_memory.Count > MemorySize) _memory.RemoveAt(0);
    }
}
