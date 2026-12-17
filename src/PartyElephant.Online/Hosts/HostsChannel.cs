using PartyElephant.Core.Broadcast;

namespace PartyElephant.Online.Hosts;

/// <summary>
/// One commentary language of the online room: its own <see cref="Director"/> (the party's pacing: airtime budget, the two
/// hosts' turns, cooldowns, priority, banter in the quiet stretches), the queue of show lines (the ranking screen, the
/// podium, writer banter) and the line being said. The server does not hear the clients play: a line counts as sounding from
/// the moment its <c>say</c> goes out for its clip's length, and is reported to the director as heard when it ends (or when
/// a key call cuts it). A line whose clip is not cached waits for the live render up to its deadline; a named call then falls
/// back to its nameless variant when that one is cached, otherwise it is skipped (silence, never a late call).
/// </summary>
internal sealed class HostsChannel
{
    public string Lang { get; }
    public string SvcLang { get; }
    public Director Director { get; }
    public LineValidator Validator { get; }
    public LineQueue Queue { get; } = new();
    public PodiumShow? Podium { get; set; }
    public int PodiumNextReveal { get; set; } = 3;

    // the paid writer
    public bool WriterInFlight { get; set; }
    public double NextBanterAt { get; set; }
    public double WriterBackoffUntil { get; set; } = double.NegativeInfinity;
    public int WriterFailures { get; set; }
    public int Epoch { get; set; }

    public double LastTriviaAt { get; set; } = double.NegativeInfinity;
    /// <summary>The trivia said while people have been online (never twice), and the reply used last.</summary>
    public HashSet<string> TriviaUsed { get; } = new(StringComparer.Ordinal);
    public int LastTriviaReply { get; set; } = -1;

    private sealed class Line
    {
        public required SpeechRequest Request;
        public required string Text;
        public required HostSeat Seat;
        public bool Banter;
        public bool Cut;
        public string? Source;
        public Task<ClipRef?>? Pending;
        public double Deadline;
        public string? FallbackKey;
        public string? FallbackText;
        public double Start = double.NaN, Seconds;
    }

    private Line? _cur;

    public HostsChannel(string lang, Random rng)
    {
        Lang = lang == "en" ? "en" : "zh-TW";
        SvcLang = Lang == "en" ? "en" : "zh";
        Validator = new LineValidator(Lang);
        Director = new Director(Lang, rng, Validator);
    }

    /// <summary>A line was asked for and has not ended yet (being rendered or sounding).</summary>
    public bool Speaking => _cur is not null;
    public bool SpeakingBanter => _cur is { Banter: true };

    /// <summary>The line being said is chatter (banter, the writer's, trivia), not a call or a line of the show: a major call may cut it.</summary>
    public bool SpeakingChatter => _cur is { Source: HostsLineSource.Banter or HostsLineSource.WriterBanter or HostsLineSource.Evergreen };

    /// <summary>The live render the current line waits for, if any (tests settle it before the next tick).</summary>
    internal Task? PendingRender => _cur?.Pending;

    /// <summary>Starts a line. Whatever was sounding is cut (reported as heard up to now); a line still rendering is abandoned.</summary>
    public void Start(SpeechRequest req, double now, OnlineHosts ctx, string? source = null)
    {
        bool cut = false;
        if (_cur is { } old)
        {
            if (!double.IsNaN(old.Start)) { Heard(old, Math.Max(0, now - old.Start)); cut = true; }
            _cur = null;
        }
        string text = req.Text;
        if (req.Interrupt && !string.IsNullOrEmpty(req.InterruptPhrase)) text = req.InterruptPhrase + (Lang == "en" ? " " : "") + text;
        var job = ctx.Job(this, req.Seat, req.Delivery, text);
        var line = new Line { Request = req, Text = text, Seat = req.Seat, Banter = !req.IsPlayByPlay, Cut = cut, Source = source ?? SourceOf(req.Kind) };
        if (job is null) { ctx.Skipped(); return; }
        if (ctx.Clips.TryCached(job.Key) is { } hit) { _cur = line; Play(line, hit, text, now, ctx); return; }

        // not cached: render it live, with a deadline (a call must not come late)
        bool named = ctx.Names.Any(n => text.Contains(n, StringComparison.Ordinal));
        line.Deadline = now + (req.IsPlayByPlay ? ctx.Options.CallDeadline : ctx.Options.LineDeadline);
        if (named && req.Kind is LineKind.Call or LineKind.Reaction)
        {
            string nameless = ctx.Nameless(this, text);
            if (ctx.Job(this, req.Seat, req.Delivery, nameless) is { } nj)
            {
                line.FallbackKey = nj.Key;
                line.FallbackText = nameless;
                if (!ctx.Clips.Cache.Contains(nj.Key)) ctx.Clips.Prefetch([(nj, 50)]);    // for next time
            }
        }
        line.Pending = ctx.Clips.GetAsync(job);
        _cur = line;
        Resolve(now, ctx);
    }

    /// <summary>Every tick: a rendered line starts, a late one falls back or is dropped, a sounding one ends.</summary>
    public void Resolve(double now, OnlineHosts ctx)
    {
        if (_cur is not { } l) return;
        if (l.Pending is { } task)
        {
            ClipRef? clip = task.IsCompletedSuccessfully ? task.Result : null;
            bool failed = task.IsCompleted && clip is null;
            if (clip is not null && now <= l.Deadline + 0.05) { Play(l, clip, l.Text, now, ctx); return; }
            if (!failed && now < l.Deadline) return;                       // still rendering, still in time
            // late or failed: the nameless variant when it is cached, else nothing (the live render, if any, still lands in the cache)
            if (l.FallbackKey is { } fk && ctx.Clips.TryCached(fk) is { } fb) { Play(l, fb, l.FallbackText!, now, ctx); ctx.FellBack(); return; }
            _cur = null;
            ctx.Skipped();
            return;
        }
        if (now >= l.Start + l.Seconds) { Heard(l, l.Seconds); _cur = null; }
    }

    private void Play(Line l, ClipRef clip, string text, double now, OnlineHosts ctx)
    {
        l.Pending = null;
        l.Start = now;
        l.Seconds = clip.Ms / 1000.0;
        var voice = l.Seat == HostSeat.PlayByPlay ? ctx.PlayByPlay : ctx.Colour;   // its label names the host on the TV view's caption
        ctx.Emit(new HostsSay(Lang, l.Seat == HostSeat.PlayByPlay ? "pbp" : "col", clip.Id, text, clip.Ms, l.Cut, voice.Label(Lang), l.Source));
    }

    private static string SourceOf(LineKind k) => k switch
    {
        LineKind.Call => HostsLineSource.Call,
        LineKind.Reaction => HostsLineSource.Reaction,
        LineKind.Summary => HostsLineSource.Summary,
        LineKind.Banter => HostsLineSource.Banter,
        _ => HostsLineSource.Standings,
    };

    private void Heard(Line l, double seconds)
    {
        if (seconds > 0) Director.Spoken(l.Start, seconds, l.Seat);
    }

    /// <summary>The screen changed (or voice went off): whatever was waiting or sounding stops here.</summary>
    public void Hush(double now)
    {
        Director.Hush();
        Queue.Interrupted();
        if (_cur is { } l && !double.IsNaN(l.Start)) Heard(l, Math.Max(0, now - l.Start));
        _cur = null;
        Epoch++;
    }
}
