using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// Headless soak of perpetual mode: hours of simulated play at 60 Hz with filler bots and synthetic phones that join,
/// drop, come back, quit, hide, open settings, adjust graphics, plus admin changes and quiet spells with nobody online.
/// Every rule of docs/ONLINE_SERVICE_PLAN.md item 2 is checked as it runs.
/// </summary>
public class CorePerpetualSoakTests(ITestOutputHelper output)
{
    private const int Hz = SessionOptions.TickRate;

    [Theory]
    [InlineData(4, 11)]
    [InlineData(2, 29)]
    public void Hours_of_play_with_bots_and_churn_keep_every_rule(int hours, int seed)
    {
        int[] seconds = [30, 60, 90, 45];
        var opt = new SessionOptions
        {
            CountdownSeconds = 3, RoundResultsSeconds = 14, BotReadySeconds = 2,
            MinigameFactory = id => new CoreFakeMinigame(id, seconds[Array.IndexOf(CoreKit.Games, id) is var i && i >= 0 ? i : 0] * Hz),
            KnownMinigames = () => CoreKit.Games,
            Perpetual = new PerpetualOptions(),         // the defaults: 8 players, 60 s practice, 20 s podium
        };
        var churn = new PerpetualChurn(new Session(CoreKit.Settings(8), opt, seed), seed, identities: 48);
        churn.Run(hours * 3600 * Hz);
        output.WriteLine(churn.Summary());
        Assert.True(churn.RotationsFinished >= hours * 3, churn.Summary());
        Assert.True(churn.IdleSpells >= hours - 1, churn.Summary());
        Assert.True(churn.MaxHumansOnline >= 20, churn.Summary());
        Assert.True(churn.DroppedMidRun >= hours * 20, churn.Summary());
        Assert.True(churn.SettingsHolds >= hours * 5, churn.Summary());
    }

    [Fact]
    public void Real_minigames_rotate_with_churn()
    {
        Minigames.RegisterAll();
        var infos = new Dictionary<string, MinigameInfo>();
        var opt = new SessionOptions
        {
            CountdownSeconds = 3, RoundResultsSeconds = 5, BotReadySeconds = 2, PickSeconds = 20,
            InfoLookup = id => infos.TryGetValue(id, out var i) ? i : infos[id] = MinigameRegistry.Create(id).Info,
            Perpetual = new PerpetualOptions { MinPlayers = 8, PracticeCapSeconds = 20, PodiumSeconds = 10 },
        };
        var settings = new GameSettings { RallyLaps = 1, PopMinutes = 2, Language = "en", JumpInSeconds = 0 };
        var churn = new PerpetualChurn(new Session(settings, opt, 5), 5, identities: 14) { Calm = true };
        churn.Run(70 * 60 * Hz, untilRotations: 1);
        output.WriteLine(churn.Summary());
        Assert.True(churn.RotationsFinished >= 1, churn.Summary());
        var rot = churn.Rotations[0];
        Assert.Equal(MinigameRegistry.All.Order(), rot.Minigames.Order());
        Assert.Equal(rot.Minigames.Count, rot.Rounds.Count);
    }
}

/// <summary>Drives a perpetual session tick by tick with synthetic phones and checks the rules on the way.</summary>
internal sealed class PerpetualChurn
{
    private const int Hz = SessionOptions.TickRate;

    private sealed class Phone
    {
        public required string Key;
        public required string Name;
        public int? PlayerId;            // the session player this phone drives (null = offline)
        public bool Online;
        public int SettingsUntil = -1;   // tick to close the settings sheet
    }

    private readonly Session _s;
    private readonly Random _rng;
    private readonly List<Phone> _phones = [];
    private long _tick;
    private int _noHumanTicks;
    private int _pauseTicks;
    private int _practiceTicks;
    private int _podiumTicks;
    private int _lastRound = -2;
    private int _lastRotation;
    private bool _skipped;
    private int _quietUntil = -1;
    /// <summary>Players taken out of the running minigame (by id) in this round: must not be scored.</summary>
    private readonly HashSet<int> _droppedThisRound = [];
    /// <summary>Players whose phone went away outside the lobby, and the tick: out of the round (late) once away for the reconnect grace.</summary>
    private readonly Dictionary<int, long> _awaySince = [];
    private readonly List<RoundRecord> _rotationRounds = [];

    public bool Calm { get; init; }
    public List<RotationRecord> Rotations { get; } = [];
    public int RotationsFinished => Rotations.Count;
    public int RoundsFinished;
    public int IdleSpells;
    public int MaxHumansOnline;
    public int DroppedMidRun;
    public int SettingsHolds;
    public int Joins;
    public int MaxPause;
    public int MaxRegistered;

    public PerpetualChurn(Session s, int seed, int identities)
    {
        _s = s;
        _rng = new Random(seed);
        for (int i = 0; i < identities; i++) _phones.Add(new Phone { Key = $"tmc:{1000 + i}", Name = $"P{i}" });
        s.RoundFinished += OnRound;
        s.RotationFinished += OnRotation;
    }

    public string Summary() =>
        $"ticks {_tick} ({_tick / Hz / 3600.0:F1} h), rotations {RotationsFinished}, rounds {RoundsFinished}, idle spells {IdleSpells}, joins {Joins}, " +
        $"max humans online {MaxHumansOnline}, max registered {MaxRegistered}, dropped mid-run {DroppedMidRun}, settings holds {SettingsHolds}, " +
        $"longest pause {MaxPause / (double)Hz:F1} s, players now {_s.Players.Count}, phase {_s.Phase}";

    public void Run(long ticks, int untilRotations = int.MaxValue)
    {
        for (long i = 0; i < ticks && RotationsFinished < untilRotations; i++)
        {
            if (_tick % Hz == 0) Act();
            CloseSettings();
            var phaseBefore = _s.Phase;
            int humansBefore = _s.HumansOnline;
            _s.Tick();
            _tick++;
            _s.DrainEvents();
            CheckReconnectGrace();
            Check(phaseBefore, humansBefore);
        }
    }

    // ------------------------------------------------------------------ the phones

    private Phone? Pick(Func<Phone, bool> f)
    {
        var list = _phones.Where(f).ToList();
        return list.Count == 0 ? null : list[_rng.Next(list.Count)];
    }

    private PlayerState? PlayerOf(Phone ph) => ph.PlayerId is { } id ? _s.Player(id) : null;

    private void Act()
    {
        var s = _s;
        // a quiet spell about every hour: everyone goes away for a minute (the game must idle, then start again)
        if (!Calm && _tick > 0 && _tick % (3600L * Hz) == 1800L * Hz)
        {
            foreach (var ph in _phones.Where(p => p.Online)) Disconnect(ph);
            _quietUntil = (int)Math.Min(int.MaxValue, _tick + 60 * Hz);
        }
        if (_tick < _quietUntil) return;

        int online = _phones.Count(p => p.Online);
        // the crowd swells in the middle of each hour (up to most identities), then thins out
        double hourPhase = _tick % (3600L * Hz) / (double)(3600L * Hz);
        int target = Calm ? 3 : 1 + (int)(_phones.Count * 0.9 * Math.Sin(Math.PI * hourPhase));
        double r = _rng.NextDouble();
        if (online < target && r < 0.25) Connect(Pick(p => !p.Online)!);
        else if (online > target && r < 0.15) Disconnect(Pick(p => p.Online)!);
        else if (r < 0.20 && Pick(p => p.Online) is { } q) Quit(q);
        else if (r < 0.26 && Pick(p => p.Online) is { } d) { Disconnect(d); if (_rng.NextDouble() < 0.5) Connect(d); } // a blip
        else if (r < 0.27 && Pick(p => p.Online && p.SettingsUntil < 0) is { } st && PlayerOf(st) is { } sp)
        {
            s.SetInSettings(sp.Id, true);
            st.SettingsUntil = (int)_tick + Hz * _rng.Next(1, Calm ? 10 : 90);
        }
        else if (r < 0.33 && Pick(p => p.Online) is { } h && PlayerOf(h) is { } hp)
        {
            s.SetVisible(hp.Id, false);
            if (_rng.NextDouble() < 0.7) s.SetVisible(hp.Id, true);
        }
        else if (r < 0.35 && Pick(p => p.Online) is { } g && PlayerOf(g) is { } gp)
        {
            if (s.AdjustGraphics(gp.Id) && _rng.NextDouble() < 0.5) s.GraphicsReady(gp.Id);
        }
        else if (!Calm && r < 0.352)
        {
            int min = new[] { 0, 2, 8, 12, 36 }[_rng.Next(5)];
            s.SetPerpetual(s.Perpetual! with { MinPlayers = min, FillSkill = (BotSkill)_rng.Next(4) });
        }
        else if (!Calm && r < 0.3525 && s.Phase is Phase.Countdown or Phase.Playing)
        {
            _skipped = true;
            s.Skip();
        }
        else if (!Calm && r < 0.353 && Pick(p => p.Online) is { } k && PlayerOf(k) is { } kp && s.Kick(kp.Id))
        {
            NoteDrop(kp.Id);
            k.Online = false;
            k.PlayerId = null;
            k.Key += "x";                       // a banned phone comes back as someone new
            k.Name += "x";
        }

        // humans tap Ready in practice and the kart pick now and then
        foreach (var ph in _phones.Where(p => p.Online))
            if (PlayerOf(ph) is { } p && _rng.NextDouble() < 0.08)
            {
                if (s.Phase == Phase.Practice) s.SetReady(p.Id, true);
                else if (s.Phase == Phase.Pick) s.SetPick(p.Id, null, null, true);
            }
        MaxHumansOnline = Math.Max(MaxHumansOnline, s.HumansOnline);
    }

    private void Connect(Phone ph)
    {
        // A phone that is new or was pruned registers again with its name and avatar; one still known just reconnects.
        bool withinGrace = ph.PlayerId is { } was && _awaySince.ContainsKey(was);   // a reload: back before the reconnect grace ran out
        var r = _s.Hello(ph.Key, ph.Name, "av-" + ph.Key);
        if (r.Player is null)
        {
            Assert.True(r.Rejects.Contains(RejectReason.Kicked) || r.Rejects.Contains(RejectReason.Full), string.Join(",", r.Rejects));
            return;
        }
        Assert.DoesNotContain(RejectReason.NameTaken, r.Rejects);
        ph.PlayerId = r.Player.Id;
        ph.Online = true;
        _awaySince.Remove(r.Player.Id);                    // back within the grace: the same player races on
        Joins++;
        if (_s.Phase is not Phase.Lobby && r.Player.Registered)
        {
            // a join or rejoin waits for the next minigame (not a phone back within the reconnect grace: it never left its round)
            bool inRunning = Session.IsRoundRunning(_s.Phase) && _s.State.Participants.Contains(r.Player.Id) && !_droppedThisRound.Contains(r.Player.Id);
            Assert.True(r.Player.Late || inRunning || withinGrace, $"joined player {r.Player.Id} not late in {_s.Phase}");
            if (withinGrace) Assert.False(r.Player.Late, $"player {r.Player.Id} back within the grace is late");
        }
    }

    private void Disconnect(Phone ph)
    {
        ph.Online = false;
        ph.SettingsUntil = -1;
        if (ph.PlayerId is { } id && _s.Player(id) is { } p)
        {
            _s.SetConnected(id, false);
            Assert.False(_s.Paused && _s.PauseReasons().Any(x => x.PlayerId == id), "a dropped phone still holds the game");
            // out of the round only after the reconnect grace (a page reload comes back within it: CheckReconnectGrace)
            if (_s.Phase != Phase.Lobby && p.Registered && !p.Late) _awaySince[id] = _tick;
        }
    }

    /// <summary>A phone away mid-round is dropped from the round exactly when the reconnect grace runs out, never before.</summary>
    private void CheckReconnectGrace()
    {
        long grace = SessionOptions.Ticks(_s.Perpetual!.IdleGraceSeconds);
        foreach (var (id, since) in _awaySince.ToList())
        {
            bool dropped = _s.State.Perpetual!.Dropped.Contains(id);
            if (dropped)
            {
                Assert.True(_tick - since >= grace, $"player {id} dropped {(_tick - since) / (double)Hz:F2} s after going away (grace {grace / Hz} s)");
                if (_s.Player(id) is { } p) Assert.True(p.Late);
                NoteDrop(id);
                _awaySince.Remove(id);
            }
            else if (_tick - since > grace + 1) _awaySince.Remove(id);    // the round ended first (pruned at the boundary)
        }
    }

    private void Quit(Phone ph)
    {
        if (PlayerOf(ph) is not { } p) return;
        NoteDrop(p.Id);
        _s.Quit(p.Id);
        ph.Online = false;
        ph.SettingsUntil = -1;
        _s.SetConnected(p.Id, false);
    }

    private void NoteDrop(int id)
    {
        if (_s.Phase is Phase.Countdown or Phase.Playing && _s.State.Participants.Contains(id) && !_droppedThisRound.Contains(id))
        {
            _droppedThisRound.Add(id);
            DroppedMidRun++;
        }
    }

    private void CloseSettings()
    {
        foreach (var ph in _phones.Where(p => p.SettingsUntil >= 0 && p.SettingsUntil <= _tick))
        {
            ph.SettingsUntil = -1;
            if (PlayerOf(ph) is { } p) _s.SetInSettings(p.Id, false);
        }
    }

    // ------------------------------------------------------------------ the rules

    private void Check(Phase phaseBefore, int humansBefore)
    {
        var s = _s;
        var st = s.State;
        var po = s.Perpetual!;

        // never the party's endings
        Assert.NotEqual(Phase.WhiteElephant, s.Phase);
        Assert.NotEqual(Phase.Finished, s.Phase);
        Assert.Null(st.WhiteElephant);

        // only the settings sheet and graphics adjustments pause
        var reasons = s.PauseReasons();
        Assert.All(reasons, x => Assert.True(x.Reason is PauseReason.PhoneSettings or PauseReason.GraphicsAdjust, $"paused for {x.Reason}"));
        if (reasons.Any(x => x.Reason == PauseReason.PhoneSettings) && _pauseTicks == 0) SettingsHolds++;
        _pauseTicks = s.Paused ? _pauseTicks + 1 : 0;
        MaxPause = Math.Max(MaxPause, _pauseTicks);
        Assert.True(_pauseTicks < 30 * 60 * Hz, "paused for half an hour");

        // auto-start and idle
        if (phaseBefore == Phase.Lobby && humansBefore > 0) Assert.NotEqual(Phase.Lobby, s.Phase);
        _noHumanTicks = s.HumansOnline == 0 ? _noHumanTicks + 1 : 0;
        if (_noHumanTicks > SessionOptions.Ticks(po.IdleGraceSeconds) + 1) Assert.Equal(Phase.Lobby, s.Phase);
        if (phaseBefore != Phase.Lobby && s.Phase == Phase.Lobby)
        {
            IdleSpells++;
            Assert.DoesNotContain(s.Players, p => p.IsBot);
            Assert.Empty(st.Perpetual!.Standings);
            _rotationRounds.Clear();
            _lastRound = -2;
        }

        // the practice cap and the timed podium
        _practiceTicks = s.Phase == Phase.Practice ? _practiceTicks + 1 : 0;
        Assert.True(_practiceTicks <= SessionOptions.Ticks(po.PracticeCapSeconds) + 1, "practice over its cap");
        _podiumTicks = s.Phase == Phase.Podium ? _podiumTicks + 1 : 0;
        Assert.True(_podiumTicks <= SessionOptions.Ticks(po.PodiumSeconds) + 1, "podium over its time");

        // a new round: the departed are gone, everyone online plays, bots fill to the minimum
        if (Session.IsRoundRunning(s.Phase) && st.RoundIndex != _lastRound || st.Perpetual!.Rotation != _lastRotation && s.Phase != Phase.Lobby)
        {
            if (st.Perpetual!.Rotation != _lastRotation) { _lastRotation = st.Perpetual.Rotation; _skipped = false; _rotationRounds.Clear(); }
            _lastRound = st.RoundIndex;
            _droppedThisRound.Clear();
            _awaySince.Clear();
            if (s.Phase is Phase.Pick or Phase.Practice && st.PhaseElapsed == 0)
            {
                Assert.DoesNotContain(s.Players, p => p.Registered && (p.Left || (!p.IsBot && !p.Connected)));
                var humans = s.Players.Where(p => p.Registered && !p.IsBot).ToList();
                Assert.All(humans, p => { Assert.False(p.Late); Assert.Contains(p.Id, st.Participants); });
                int fillers = s.Players.Count(p => p.Filler);
                int wantTotal = Math.Max(Math.Min(po.MinPlayers, 36), humans.Count);
                Assert.Equal(Math.Max(0, Math.Min(po.MinPlayers, 36) - humans.Count), fillers);
                Assert.Equal(wantTotal, st.Participants.Count);
                Assert.All(s.Players.Where(p => p.Filler), b => Assert.Equal(po.FillSkill, s.EffectiveSkill(b)));
                Assert.Empty(st.Perpetual.Dropped);
            }
        }

        // seats and bounded state
        if (_tick % Hz == 0)
        {
            var reg = s.Players.Where(p => p.Registered).ToList();
            MaxRegistered = Math.Max(MaxRegistered, reg.Count);
            Assert.True(reg.Count <= 36, $"{reg.Count} registered");
            Assert.Equal(reg.Count, reg.Select(p => p.Slot).Distinct().Count());
            Assert.All(reg, p => Assert.InRange(p.Slot, 0, 35));
            Assert.True(s.Players.Count <= 36 + _phones.Count);
            Assert.True(st.Rounds.Count <= st.Order.Count);
            Assert.True(st.Perpetual!.Standings.Count <= 36 * Math.Max(1, st.Rounds.Count + 1) + _phones.Count);
            Assert.True(st.Perpetual.Dropped.Count <= 36);
            Assert.True(s.RallyGarage.Count <= 36);
            if (Session.IsRoundRunning(s.Phase))
                Assert.All(st.Participants, id => Assert.True(s.Player(id) is not null || st.Perpetual.Dropped.Contains(id)));
        }
    }

    private void OnRound(RoundRecord r)
    {
        RoundsFinished++;
        Assert.Equal(_s.State.Perpetual!.Rotation, r.Rotation);
        Assert.Equal(r.Participants.Count, r.Participants.Select(p => p.PlayerKey).Distinct().Count());
        foreach (var p in r.Participants)
        {
            Assert.DoesNotContain(p.PlayerId, _droppedThisRound);
            Assert.False(string.IsNullOrEmpty(p.PlayerKey));
            Assert.Equal(p.IsBot, p.PlayerKey.StartsWith("bot-", StringComparison.Ordinal));
            Assert.Equal(r.Participants.Count(x => x.Place > p.Place), p.Points);
        }
        _rotationRounds.Add(r);
    }

    private void OnRotation(RotationRecord rec)
    {
        Rotations.Add(rec);
        Assert.Equal(_rotationRounds.Count, rec.Rounds.Count);
        if (!_skipped) Assert.Equal(rec.Minigames.Count, rec.Rounds.Count);
        Assert.Equal(rec.Minigames.Count, rec.Minigames.Distinct().Count());
        var keys = _rotationRounds.SelectMany(r => r.Participants).Select(p => p.PlayerKey).Distinct().Order().ToList();
        Assert.Equal(keys, rec.Ranking.Select(x => x.PlayerKey).Order());
        Assert.Equal(Enumerable.Range(1, rec.Ranking.Count), rec.Ranking.Select(x => x.Place));
        foreach (var line in rec.Ranking)
        {
            var mine = _rotationRounds.SelectMany(r => r.Participants).Where(p => p.PlayerKey == line.PlayerKey).ToList();
            Assert.Equal(mine.Sum(p => p.Points), line.Points);
            Assert.Equal(mine.Count, line.RoundsPlayed);
            Assert.Equal(line.IsBot, line.PlayerKey.StartsWith("bot-", StringComparison.Ordinal));
        }
        for (int i = 1; i < rec.Ranking.Count; i++)
            Assert.True(rec.Ranking[i - 1].Points > rec.Ranking[i].Points
                || rec.Ranking[i - 1].Points == rec.Ranking[i].Points && rec.Ranking[i - 1].SquaredPoints >= rec.Ranking[i].SquaredPoints);
    }
}
