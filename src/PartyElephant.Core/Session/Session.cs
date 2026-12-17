using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>
/// The authoritative game session (PLAN §3, §5). Not thread-safe: the server calls it from one loop thread.
/// Every mutation increments <see cref="Revision"/>; <see cref="DrainEvents"/> returns what happened.
/// </summary>
public sealed partial class Session
{
    private SessionOptions _opt; // replaced only by SetPerpetual (Session.Perpetual.cs)
    private readonly List<SessionEvent> _events = [];
    private readonly Dictionary<int, PlayerInput> _inputs = new();
    private readonly Dictionary<int, PlayerInput> _tickInputs = new();
    private IMinigame? _game;          // practice instance in Practice; real instance in Countdown/Playing
    private bool _gameIsPractice;
    private long _gameTicks;
    private Random? _botRng;
    private bool _pausedLastTick;
    private readonly Dictionary<string, MinigameInfo?> _infoCache = new();

    public SessionState State { get; }
    public SessionOptions Options => _opt;
    /// <summary>Increments on every state change (drives autosave and view pushes).</summary>
    public long Revision { get; private set; } = 1;

    public Session(GameSettings? settings = null, SessionOptions? options = null, int? seed = null)
        : this(new SessionState(), options)
    {
        var now = _opt.Clock();
        State.GameId = NewGameId(now);
        State.CreatedAt = now;
        State.Seed = seed ?? Random.Shared.Next();
        State.Settings = (settings ?? new GameSettings()).Normalized(_opt.KnownMinigames());
        if (IsPerpetual) State.Settings = PinPerpetualSettings(State.Settings);
        SyncBots(); // a saved player total fills the lobby with bots
    }

    private Session(SessionState state, SessionOptions? options)
    {
        _opt = options ?? new SessionOptions();
        if (_opt.Perpetual is { } po)
        {
            _opt = _opt with { Perpetual = po.Normalized(_opt.KnownMinigames(), _opt.MaxPlayers) };
            state.Perpetual ??= new PerpetualState();
        }
        State = state;
    }

    // ------------------------------------------------------------------ basics

    public Phase Phase => State.Phase;
    public GameSettings Settings => State.Settings;
    public IReadOnlyList<PlayerState> Players => State.Players;
    public bool Started => State.Phase != Phase.Lobby;
    public IMinigame? CurrentMinigame => _game;
    public bool CurrentMinigameIsPractice => _gameIsPractice;

    public PlayerState? Player(int id) => State.Players.FirstOrDefault(p => p.Id == id);
    public PlayerState? FindByKey(string key) => State.Players.FirstOrDefault(p => p.Keys.Contains(key));

    public IReadOnlyList<SessionEvent> DrainEvents()
    {
        if (_events.Count == 0) return [];
        var list = _events.ToArray();
        _events.Clear();
        return list;
    }

    private void Touch() => Revision++;
    private void Emit(string name, object? data = null) { _events.Add(new SessionEvent(name, data)); Touch(); }

    /// <summary>A new deterministic Random for one decision (shuffle etc.), derived from the session seed.</summary>
    // A plain integer mix, not HashCode.Combine (randomised per process), so a fixed seed repeats across runs.
    private Random NextRng() => new(unchecked(State.Seed * (int)0x9E3779B1 + ++State.RngCounter * 0x7FEB352D));

    private static string NewGameId(DateTimeOffset now) =>
        $"{now:yyyyMMdd-HHmmss}-{Convert.ToHexString(BitConverter.GetBytes(Random.Shared.Next()))[..4].ToLowerInvariant()}";

    public static bool IsMinigamePhase(Phase p) => p is Phase.Practice or Phase.Countdown or Phase.Playing;
    public static bool IsRoundPhase(Phase p) => p is Phase.Pick or Phase.Practice or Phase.Countdown or Phase.Playing or Phase.RoundResults;
    /// <summary>A round is under way and not scored yet (kart pick, practice, countdown, playing).</summary>
    public static bool IsRoundRunning(Phase p) => p == Phase.Pick || IsMinigamePhase(p);

    public bool TimeUp => State.Settings.TimeLimitMinutes is { } m && State.PlayTicks >= (long)m * 60 * SessionOptions.TickRate;

    /// <summary>The current (or next) round is the last one.</summary>
    public bool IsLastRound => State.RoundIndex + 1 >= State.Settings.Rounds || TimeUp;

    public MinigameInfo? InfoFor(string id)
    {
        if (_opt.InfoLookup is { } f) return f(id);
        if (_infoCache.TryGetValue(id, out var info)) return info;
        try { info = _opt.MinigameFactory(id).Info; } catch { info = null; }
        return _infoCache[id] = info;
    }

    // ------------------------------------------------------------------ save / restore

    public SessionSave ToSave(string? name = null) =>
        new() { Name = name, SavedAt = _opt.Clock(), State = State };

    public string ToJson(string? name = null, bool indented = false) => CoreJson.Serialize(ToSave(name), indented);

    /// <summary>
    /// Restore a saved session. Everyone starts disconnected; a game saved mid-minigame restarts that minigame
    /// from practice; an in-game restore starts manually paused so the host resumes when phones are back.
    /// </summary>
    public static Session Restore(SessionSave save, SessionOptions? options = null)
    {
        var s = new Session(save.State, options);
        var st = s.State;
        st.Settings = (st.Settings ?? new GameSettings()).Normalized(s._opt.KnownMinigames());
        if (s.IsPerpetual) st.Settings = PinPerpetualSettings(st.Settings);
        foreach (var p in st.Players) { p.Connected = p.IsBot; p.Hidden = false; p.PauseWaived = false; p.ClearSettings(); }
        st.Players.RemoveAll(p => !p.Registered);
        foreach (var p in st.Players.Where(p => p.Slot < 0).OrderBy(p => p.JoinSeq).ToList()) p.Slot = s.LowestFreeSlot(); // older saves
        st.ResumeTicks = 0;
        if (IsMinigamePhase(st.Phase))
        {
            // The minigame state itself is not saved: restart this round from practice.
            s.BeginRound(st.RoundIndex, restart: true);
        }
        if (st.WhiteElephant is { Turn: WeTurnState.JumpWindow } w)
            w.JumpTicks = SessionOptions.Ticks(st.Settings.JumpInSeconds); // restart the countdown
        if (st.WhiteElephant is { Turn: WeTurnState.BonusDraw } bw)
            bw.BonusTicks = SessionOptions.Ticks(BonusRevealSeconds); // restart the reveal
        if (st.Phase is not (Phase.Lobby or Phase.Finished) && !s.IsPerpetual) st.ManualPause = true; // perpetual: never paused
        if (st.Phase == Phase.Lobby) s.SyncBots();
        s.Emit("restored", new { st.GameId, phase = st.Phase });
        return s;
    }

    public static Session FromJson(string json, SessionOptions? options = null) =>
        Restore(CoreJson.Deserialize<SessionSave>(json) ?? throw new InvalidDataException("Empty save"), options);

    /// <summary>A fresh game in the lobby with the same (non-quit) players and settings.</summary>
    public void NewGame()
    {
        if (IsPerpetual) { ResetRotation(); return; } // perpetual: a fresh rotation (or the idle lobby)
        var st = State;
        var now = _opt.Clock();
        _game = null;
        // A new game is a fresh lobby: keep connected players and bots; a disconnected phone that comes back later
        // rejoins normally by its playerKey (name/avatar if still free).
        st.Players.RemoveAll(p => p.Left || !p.Registered || (!p.IsBot && !p.Connected));
        int slot = 0;
        foreach (var p in st.Players.OrderBy(p => p.JoinSeq))
        {
            p.RoundPoints.Clear(); p.Late = false; p.Ready = false; p.PauseWaived = false;
            p.Slot = slot++; // re-pack by join order
        }
        st.GameId = NewGameId(now);
        st.CreatedAt = now;
        st.StartedAt = null; st.FinishedAt = null;
        st.Phase = Phase.Lobby;
        st.Order.Clear(); st.OrderAnchor = 0; st.RoundIndex = -1;
        st.Participants.Clear(); st.Rounds.Clear();
        st.PlayTicks = 0; st.PhaseTicks = 0; st.PhaseElapsed = 0; st.ResumeTicks = 0;
        st.ManualPause = false; st.EndedByTimeLimit = false; st.Demo = false; st.TrimBotsToZero = false;
        st.WhiteElephant = null; st.SettingsLog.Clear();
        Emit("newGame", new { st.GameId });
        SyncBots(); // the lobby bot count follows the player total again
    }
}
