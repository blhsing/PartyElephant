using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Tests;

/// <summary>Trivial deterministic minigame for session tests (real minigames may not exist yet).</summary>
public sealed class CoreFakeMinigame(string id = "fake", int durationTicks = 120) : IMinigame
{
    private readonly List<int> _players = [];
    private readonly List<int> _eliminated = [];
    private bool _practice;
    private int _ticks;
    private Random _rng = new(1);
    private List<Placement>? _results;

    public static int Created;
    public static int TicksWithInputForAll;

    public MinigameInfo Info { get; } = new(id, "假遊戲", "Fake " + id, ScreenLayout.Shared, ControlScheme.Stick, false, 1, 36);
    public IReadOnlyList<int> Players => _players;
    public IReadOnlyList<MinigamePlayer> Roster { get; private set; } = [];
    public bool Practice => _practice;
    /// <summary>Optional fixed placement (playerId → place) used instead of random places.</summary>
    public Func<int, int>? FixedPlace { get; set; }

    public void Start(IReadOnlyList<MinigamePlayer> players, int seed, bool practice)
    {
        Interlocked.Increment(ref Created);
        _players.Clear();
        _players.AddRange(players.Select(p => p.PlayerId));
        Roster = players.ToList();
        _practice = practice;
        _rng = new Random(seed);
        _ticks = 0;
        _eliminated.Clear();
        _results = null;
    }

    public void Tick(IReadOnlyDictionary<int, PlayerInput> inputs)
    {
        if (_players.All(inputs.ContainsKey)) Interlocked.Increment(ref TicksWithInputForAll);
        _ticks++;
        if (!_practice && _ticks >= durationTicks && _results is null)
        {
            var alive = _players.Where(p => !_eliminated.Contains(p)).ToList();
            var res = new List<Placement>();
            foreach (var p in alive) res.Add(new Placement(p, FixedPlace?.Invoke(p) ?? 1 + _rng.Next(3)));
            int next = alive.Count + 3;
            for (int i = _eliminated.Count - 1; i >= 0; i--) res.Add(new Placement(_eliminated[i], next++));
            _results = res;
        }
    }

    public void Eliminate(int playerId)
    {
        if (!_eliminated.Contains(playerId)) _eliminated.Add(playerId);
    }

    public bool IsFinished => _results is not null;
    public IReadOnlyList<Placement> Results => _results ?? [];
    public object Snapshot() => new { t = _ticks, n = _players.Count };
    public PhoneFeedback PhoneFeedback(int playerId) =>
        new(State: "play", Progress: _ticks % 100 / 100f, Haptic: _ticks % 30 == 0 ? Haptics.Bump : null, HapticStrength: 0.5f);
    public readonly List<(int PlayerId, BotSkill Skill)> SkillsSeen = [];
    public PlayerInput BotInput(int playerId, Random rng, BotSkill skill)
    {
        if (SkillsSeen.Count < 10_000) SkillsSeen.Add((playerId, skill));
        return BotInput(playerId, rng);
    }
    public PlayerInput BotInput(int playerId, Random rng) =>
        new((float)(rng.NextDouble() * 2 - 1), 0, Buttons.None, 0, 0, 0, _ticks);
}

public static class CoreKit
{
    public static readonly string[] Games = ["g1", "g2", "g3", "g4"];

    /// <summary>Fast session options with fake minigames "g1".."g4" (and any other id).</summary>
    public static SessionOptions Options(int durationTicks = 120, Action<CoreFakeMinigame>? onCreate = null) => new()
    {
        CountdownSeconds = 0.5,
        ResumeSeconds = 3,
        RoundResultsSeconds = 0.5,
        BotReadySeconds = 0.1,
        MinigameFactory = id =>
        {
            var g = new CoreFakeMinigame(id, durationTicks);
            onCreate?.Invoke(g);
            return g;
        },
        KnownMinigames = () => Games,
    };

    public static GameSettings Settings(int rounds = 4, params string[] games) => new GameSettings
    {
        Rounds = rounds,
        Minigames = games.Length > 0 ? games : Games,
        Language = "en",
        JumpInSeconds = 0, // most tests want turns to start at once; CoreJumpInTests turn it on
    };

    public static Session NewSession(int rounds = 4, SessionOptions? options = null, int seed = 42, GameSettings? settings = null) =>
        new(settings ?? Settings(rounds), options ?? Options(), seed);

    public static PlayerState Join(this Session s, string name, string? avatar = null, string? key = null)
    {
        var r = s.Hello(key ?? "key-" + name, name, avatar ?? "av-" + name);
        Assert.NotNull(r.Player);
        Assert.Empty(r.Rejects);
        return r.Player!;
    }

    /// <summary>Tick until the predicate holds (fails after maxTicks).</summary>
    public static void RunUntil(this Session s, Func<Session, bool> until, int maxTicks = 100_000)
    {
        for (int i = 0; i < maxTicks; i++)
        {
            if (until(s)) return;
            s.Tick();
        }
        Assert.Fail($"condition not reached within {maxTicks} ticks (phase {s.Phase}, paused {s.Paused})");
    }

    public static void ReadyAll(this Session s)
    {
        foreach (var id in s.State.Participants) s.SetReady(id, true);
    }

    /// <summary>Plays the current round to its results (all humans ready).</summary>
    public static void PlayRound(this Session s)
    {
        s.RunUntil(x => x.Phase == Phase.Practice);
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.RoundResults);
    }
}
