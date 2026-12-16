using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>A short sound/FX cue in a frame: tick it happened, kind ("hit", "fell", ...), player id (-1 = none).</summary>
/// <param name="V">Optional strength (e.g. pop height in m); omitted from JSON when null.</param>
/// <param name="Q">Optional second player id (the attacker of a pop, the victim of a steal); omitted from JSON when null.</param>
public readonly record struct FrameEvent(int T, string K, int P,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    float? V = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? Q = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    float? R = null);

/// <summary>
/// Shared plumbing for the four simulations: participants, seeded RNG, tick counter, quit handling,
/// elimination order bookkeeping, recent-event log, input edge detection and result building.
/// </summary>
public abstract class SimBase : IMinigame
{
    public const int Hz = 60;
    public const float Dt = 1f / Hz;
    /// <summary>Practice: eliminated players come back after this many ticks (2 s).</summary>
    public const int RespawnTicks = 120;
    /// <summary>Events stay in snapshots for this many ticks so a 30 Hz stream never misses one.</summary>
    public const int EventWindowTicks = 20;
    /// <summary>PhoneFeedback.Vibrate stays true this long after a cue so a 20 Hz poller still sees it.</summary>
    public const int VibrateHoldTicks = 6;

    public abstract MinigameInfo Info { get; }

    protected MinigamePlayer[] P = [];
    protected readonly Dictionary<int, int> Index = new();
    protected Random Rng = new(0);
    protected bool Practice;
    protected int Seed;
    protected int N => P.Length;

    /// <summary>Ticks simulated since Start (the first Tick makes it 1).</summary>
    public int TickNo { get; private set; }
    public bool IsFinished { get; private set; }
    public IReadOnlyList<Placement> Results => _results;

    /// <summary>Player quit or was kicked (Eliminate). Never comes back, not even in practice.</summary>
    protected bool[] Gone = [];
    /// <summary>Elimination order: 0 = still in, otherwise batch sequence number (later = better). Not used in practice.</summary>
    protected int[] OutSeq = [];
    protected int[] VibrateTick = [];

    private List<Placement> _results = new();
    private readonly List<FrameEvent> _events = new();
    private Buttons[] _prevButtons = [];
    private int[] _lastSeq = [], _seqRun = [];
    private int[] _hapticTick = [];
    private string?[] _hapticName = [];
    private float[] _hapticStrength = [];
    private int _outCounter;
    private readonly Dictionary<(int Tick, long Cause), int> _batches = new();

    public void Start(IReadOnlyList<MinigamePlayer> players, int seed, bool practice)
    {
        P = players.ToArray();
        Index.Clear();
        for (int i = 0; i < P.Length; i++) Index[P[i].PlayerId] = i;
        Seed = seed;
        Rng = new Random(seed);
        Practice = practice;
        TickNo = 0;
        IsFinished = false;
        _results = new List<Placement>();
        _events.Clear();
        _batches.Clear();
        _outCounter = 0;
        Gone = new bool[N];
        OutSeq = new int[N];
        VibrateTick = Enumerable.Repeat(int.MinValue / 2, N).ToArray();
        _prevButtons = new Buttons[N];
        _lastSeq = Enumerable.Repeat(int.MinValue, N).ToArray();
        _seqRun = new int[N];
        _hapticTick = Enumerable.Repeat(-1, N).ToArray();
        _hapticName = new string?[N];
        _hapticStrength = new float[N];
        OnStart();
    }

    public void Tick(IReadOnlyDictionary<int, PlayerInput> inputs)
    {
        if (IsFinished || N == 0) return;
        TickNo++;
        if (_events.Count > 0) _events.RemoveAll(e => e.T <= TickNo - EventWindowTicks);
        var inp = new PlayerInput[N];
        for (int i = 0; i < N; i++)
            inp[i] = inputs.TryGetValue(P[i].PlayerId, out var v) ? v : PlayerInput.Idle;
        OnTick(inp);
        for (int i = 0; i < N; i++)
        {
            _prevButtons[i] = inp[i].Buttons;
            _seqRun[i] = inp[i].Seq == _lastSeq[i] ? _seqRun[i] + 1 : 1;
            _lastSeq[i] = inp[i].Seq;
        }
    }

    /// <summary>
    /// Client-side prediction (PROTOCOL "Own-avatar prediction"): the <see cref="PlayerInput.Seq"/> of the input this player's last
    /// tick ran on, and on how many ticks in a row it has run (1 = it arrived for that tick). A phone that remembers which input it
    /// sent on which of its own ticks finds the tick the server's sample was taken at, and replays the inputs sent after it.
    /// 0 / 0 before the first tick.
    /// </summary>
    protected int AppliedSeq(int i) => _lastSeq[i] == int.MinValue ? 0 : _lastSeq[i];
    /// <inheritdoc cref="AppliedSeq"/>
    protected int AppliedRun(int i) => _lastSeq[i] == int.MinValue ? 0 : Math.Min(_seqRun[i], 9999);
    /// <summary>The buttons of the input the last tick ran on (what <see cref="Pressed"/> compares the next tick's with).</summary>
    protected Buttons AppliedButtons(int i) => _prevButtons[i];

    public void Eliminate(int playerId)
    {
        if (IsFinished || !Index.TryGetValue(playerId, out int i) || Gone[i]) return;
        Gone[i] = true;
        if (!Practice && OutSeq[i] == 0) MarkOutCore(i, -(i + 1));
        OnQuit(i);
        Emit("quit", i);
        CheckEnd();
    }

    public abstract object Snapshot();
    public abstract PhoneFeedback PhoneFeedback(int playerId);
    /// <summary>See <see cref="IMinigame.PhoneView"/>; null = no phone view.</summary>
    public virtual object? PhoneView(int playerId, bool full) => null;
    /// <summary>Normal-skill bot (same as <c>BotInput(id, rng, BotSkill.Normal)</c>).</summary>
    public PlayerInput BotInput(int playerId, Random rng) => BotInput(playerId, rng, BotSkill.Normal);
    public abstract PlayerInput BotInput(int playerId, Random rng, BotSkill skill);

    protected abstract void OnStart();
    protected abstract void OnTick(PlayerInput[] inputs);
    protected virtual void OnQuit(int i) { }
    /// <summary>Called after a quit; the sim decides whether the game is over now.</summary>
    protected abstract void CheckEnd();
    /// <summary>Whether Finish gives place-1 players the "win" haptic (games that cue it earlier turn this off).</summary>
    protected virtual bool WinHapticOnFinish => true;

    // ---------- helpers for subclasses ----------

    protected void Emit(string kind, int playerIndex = -1, float? value = null) =>
        _events.Add(new FrameEvent(TickNo, kind, playerIndex >= 0 && playerIndex < N ? P[playerIndex].PlayerId : -1, value));

    /// <summary>An event between two players (Q = the other one, e.g. the attacker of a pop); the value is the cause or size.</summary>
    /// <param name="range">The distance in metres for item events (thrower to target, R); omitted when null.</param>
    protected void Emit2(string kind, int playerIndex, int otherIndex, float? value = null, float? range = null) =>
        _events.Add(new FrameEvent(TickNo, kind, playerIndex >= 0 && playerIndex < N ? P[playerIndex].PlayerId : -1, value, otherIndex >= 0 && otherIndex < N ? P[otherIndex].PlayerId : -1, range));

    protected FrameEvent[] RecentEvents() => _events.Count == 0 ? [] : _events.ToArray();

    protected void Buzz(int i) => VibrateTick[i] = TickNo;
    protected bool Vibrating(int i) => TickNo - VibrateTick[i] < VibrateHoldTicks;

    /// <summary>
    /// Queue a named haptic (see <see cref="Haptics"/>) for this tick. It is reported by PhoneFeedback only on the
    /// tick it happened (one-shot). Several in one tick: the most important wins. <paramref name="buzz"/> also
    /// raises the generic Vibrate fallback.
    /// </summary>
    protected void Haptic(int i, string name, float strength = 1f, bool buzz = true)
    {
        strength = Math.Clamp(strength, 0f, 1f);
        if (_hapticTick[i] == TickNo && _hapticName[i] is { } cur)
        {
            int a = HapticPriority(cur), b = HapticPriority(name);
            if (b < a || (b == a && strength <= _hapticStrength[i])) { if (buzz) Buzz(i); return; }
        }
        _hapticTick[i] = TickNo; _hapticName[i] = name; _hapticStrength[i] = strength;
        if (buzz) Buzz(i);
    }

    private static int HapticPriority(string h) => h switch
    {
        Haptics.Win => 9, Haptics.Out => 8, Haptics.Hit => 7, Haptics.FlipNow => 6, Haptics.Bump => 5,
        Haptics.Dash => 4, Haptics.Warning => 4, Haptics.Bell => 4, Haptics.Boost => 4, Haptics.Tick => 3, Haptics.Drift => 3, Haptics.Land => 2, Haptics.Tap => 1, _ => 0,
    };

    /// <summary>Builds the phone cue, adding this tick's haptic and the Vibrate fallback.</summary>
    protected PhoneFeedback Feedback(int i, string state, float? progress, int? lives, string? hint)
    {
        bool now = _hapticTick[i] == TickNo && _hapticName[i] != null;
        return new PhoneFeedback(state, progress, lives, Vibrating(i), hint,
            now ? _hapticName[i] : null, now ? R2(_hapticStrength[i]) : 1f);
    }

    /// <summary>Button went down this tick.</summary>
    protected bool Pressed(int i, in PlayerInput input, Buttons b) =>
        input.Has(b) && (_prevButtons[i] & b) != b;

    /// <summary>The input is a new phone packet (Seq changed), so one-shot values like Flick count once.</summary>
    protected bool IsNewPacket(int i, in PlayerInput input) => input.Seq != _lastSeq[i];

    /// <summary>
    /// Record an elimination (non-practice only). Players eliminated in the same tick with the same cause tie.
    /// </summary>
    protected void MarkOut(int i, long cause)
    {
        if (Practice || OutSeq[i] != 0) return;
        MarkOutCore(i, cause);
    }

    /// <summary>Record an elimination that ties with every other one in the same <paramref name="group"/>, whatever the
    /// tick (e.g. everyone who drops through the trapdoors in the same go).</summary>
    protected void MarkOutGroup(int i, long group)
    {
        if (Practice || OutSeq[i] != 0) return;
        var key = (int.MinValue, group);
        if (!_batches.TryGetValue(key, out int seq)) { seq = ++_outCounter; _batches[key] = seq; }
        OutSeq[i] = seq;
    }

    private void MarkOutCore(int i, long cause)
    {
        var key = (TickNo, cause);
        if (!_batches.TryGetValue(key, out int seq))
        {
            seq = ++_outCounter;
            _batches[key] = seq;
        }
        OutSeq[i] = seq;
    }

    protected void Finish(IReadOnlyList<Placement> results)
    {
        if (IsFinished || Practice) return;
        _results = results.ToList();
        IsFinished = true;
        Emit("end");
        if (WinHapticOnFinish) foreach (var r in _results)
            if (r.Place == 1 && Index.TryGetValue(r.PlayerId, out int w) && !Gone[w]) Haptic(w, Haptics.Win);
    }

    /// <summary>Reverse elimination order; everyone still in shares first place.</summary>
    protected void FinishByElimination()
    {
        var keys = new long[N];
        for (int i = 0; i < N; i++) keys[i] = OutSeq[i] == 0 ? long.MaxValue : OutSeq[i];
        Finish(Ranking.FromKeys(P, keys));
    }

    /// <summary>Deterministic per-player bot skill 0.35..1 (so different bots win different games).</summary>
    protected float Skill(int i)
    {
        uint h = (uint)Seed * 2654435761u ^ (uint)P[i].PlayerId * 40503u + 0x9E3779B9u;
        h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
        return 0.35f + 0.65f * (h % 10000) / 10000f;
    }

    /// <summary>Deterministic per-player personality value 0..1 (seed + player + salt), independent of skill.</summary>
    protected float Trait(int i, uint salt)
    {
        uint h = (uint)Seed * 0x9E3779B1u ^ (uint)P[i].PlayerId * 0x85EBCA77u ^ salt * 0xC2B2AE3Du;
        h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
        return (h % 10000) / 10000f;
    }

    /// <summary>
    /// Bot skill 0..1 for a level. Normal keeps the per-bot spread of <see cref="Skill"/> (0.35..1);
    /// Easy 0.05..0.25 (games add comic blunders), Hard 0.78..0.95, Expert 1 (games add extra polish).
    /// </summary>
    protected float SkillFor(int i, BotSkill level)
    {
        float s = Skill(i), u = (s - 0.35f) / 0.65f;
        return level switch
        {
            BotSkill.Easy => 0.05f + 0.2f * u,
            BotSkill.Hard => 0.78f + 0.17f * u,
            BotSkill.Expert => 1f,
            _ => s,
        };
    }

    protected static float R2(float v) => MathF.Round(v * 100f) / 100f;
    protected static float R3(float v) => MathF.Round(v * 1000f) / 1000f;

    protected static float Gauss(Random rng)
    {
        double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
    }

    protected static Vector2 ClampLen(Vector2 v, float max)
    {
        float l = v.Length();
        return l > max && l > 0 ? v * (max / l) : v;
    }

    protected static float WrapAngle(float a)
    {
        a %= MathF.Tau;
        if (a > MathF.PI) a -= MathF.Tau;
        else if (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    protected PlayerInput Stick(Vector2 dir, Buttons b = Buttons.None)
    {
        dir = ClampLen(dir, 1f);
        return new PlayerInput(dir.X, dir.Y, b, 0, 0, 0, TickNo + 1);
    }
}

public static class Ranking
{
    /// <summary>Higher key is better. Place = 1 + number of players with a strictly higher key.</summary>
    public static List<Placement> FromKeys(IReadOnlyList<MinigamePlayer> players, IReadOnlyList<long> keys)
    {
        var list = new List<Placement>(players.Count);
        for (int i = 0; i < players.Count; i++)
        {
            int better = 0;
            for (int j = 0; j < players.Count; j++) if (keys[j] > keys[i]) better++;
            list.Add(new Placement(players[i].PlayerId, better + 1));
        }
        list.Sort((a, b) => a.Place != b.Place ? a.Place.CompareTo(b.Place) : a.PlayerId.CompareTo(b.PlayerId));
        return list;
    }
}

/// <summary>Uniform grid for neighbour queries (player-player collisions with up to 36 bodies).</summary>
public sealed class SpatialHash
{
    private readonly float _cell;
    private readonly Dictionary<long, List<int>> _map = new();
    private readonly Stack<List<int>> _pool = new();
    private readonly List<(int Id, Vector2 Pos)> _items = new();

    public SpatialHash(float cellSize) => _cell = cellSize;

    private long Key(int cx, int cy) => ((long)cx << 32) ^ (uint)cy;

    public void Clear()
    {
        foreach (var l in _map.Values) { l.Clear(); _pool.Push(l); }
        _map.Clear();
        _items.Clear();
    }

    public void Insert(int id, Vector2 pos)
    {
        _items.Add((id, pos));
        long k = Key((int)MathF.Floor(pos.X / _cell), (int)MathF.Floor(pos.Y / _cell));
        if (!_map.TryGetValue(k, out var l)) { l = _pool.Count > 0 ? _pool.Pop() : new List<int>(); _map[k] = l; }
        l.Add(id);
    }

    /// <summary>All pairs (a &lt; b) in the same or neighbouring cells, in deterministic order.</summary>
    public void Pairs(List<(int A, int B)> output)
    {
        output.Clear();
        foreach (var (id, pos) in _items)
        {
            int cx = (int)MathF.Floor(pos.X / _cell), cy = (int)MathF.Floor(pos.Y / _cell);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (_map.TryGetValue(Key(cx + dx, cy + dy), out var l))
                        foreach (int other in l)
                            if (other > id) output.Add((id, other));
        }
    }
}
