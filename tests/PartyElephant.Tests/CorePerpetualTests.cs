using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Tests;

/// <summary>Perpetual mode (docs/ONLINE_SERVICE_PLAN.md item 2): the always-on online game's rules, one by one.</summary>
public class CorePerpetualTests
{
    private const int Hz = SessionOptions.TickRate;

    internal static PerpetualOptions Po(int min = 4, double cap = 3, double podium = 2, double grace = 1,
        IReadOnlyList<string>? games = null, BotSkill skill = BotSkill.Easy) =>
        new() { MinPlayers = min, PracticeCapSeconds = cap, PodiumSeconds = podium, IdleGraceSeconds = grace, Minigames = games, FillSkill = skill };

    internal static SessionOptions Opt(PerpetualOptions? po = null, int duration = 120, string[]? known = null)
    {
        var opt = CoreKit.Options(duration) with { Perpetual = po ?? Po() };
        return known is null ? opt : opt with { KnownMinigames = () => known };
    }

    internal static Session New(PerpetualOptions? po = null, int duration = 120, string[]? known = null) =>
        new(CoreKit.Settings(8), Opt(po, duration, known), 7);

    private static void Ticks(Session s, int n) { for (int i = 0; i < n; i++) s.Tick(); }
    private static List<PlayerState> Fillers(Session s) => s.Players.Where(p => p.Filler).ToList();
    private static long SimTick(Session s) => s.CurrentFrame()!.Value.Tick;

    /// <summary>To the run of the current (or next) minigame, every human ready.</summary>
    private static void ToPlaying(Session s)
    {
        s.RunUntil(x => x.Phase == Phase.Practice);
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.Playing);
    }

    /// <summary>Ticks to the phase, readying every human whenever practice runs.</summary>
    private static int RunTo(Session s, Func<Session, bool> until, int max = 200_000)
    {
        for (int i = 0; i < max; i++)
        {
            if (until(s)) return i;
            if (s.Phase == Phase.Practice) s.ReadyAll();
            s.Tick();
        }
        Assert.Fail($"not reached (phase {s.Phase})");
        return -1;
    }

    private static List<string> EventJson(Session s, string name) =>
        s.DrainEvents().Where(e => e.Name == name).Select(e => CoreJson.Serialize(e.Data)).ToList();

    // ------------------------------------------------------------------ options

    [Fact]
    public void Default_options_match_the_contract_and_are_clamped()
    {
        var d = new PerpetualOptions();
        Assert.Equal(8, d.MinPlayers);
        Assert.Equal(60, d.PracticeCapSeconds);
        Assert.Equal(20, d.PodiumSeconds);
        Assert.Equal(BotSkill.Easy, d.FillSkill);
        Assert.Null(d.Minigames);
        Assert.Null(new SessionOptions().Perpetual);

        var s = New();
        s.SetPerpetual(new PerpetualOptions { MinPlayers = 99, PracticeCapSeconds = -5, PodiumSeconds = double.NaN, Minigames = ["nope"], IdleGraceSeconds = 1e9 });
        var o = s.Perpetual!;
        Assert.Equal(36, o.MinPlayers);
        Assert.Equal(0, o.PracticeCapSeconds);
        Assert.Equal(20, o.PodiumSeconds);
        Assert.Null(o.Minigames);
        Assert.Equal(600, o.IdleGraceSeconds);
        Assert.Same(o, s.Options.Perpetual);
        Assert.Equal(CoreKit.Games, s.RotationMinigames());
        s.SetPerpetual(Po(games: ["g2", "x", "g1"]));
        Assert.Equal(new[] { "g2", "g1" }, s.RotationMinigames());
    }

    [Fact]
    public void A_default_perpetual_game_fills_to_eight_with_easy_bots()
    {
        var s = new Session(CoreKit.Settings(8), CoreKit.Options() with { Perpetual = new PerpetualOptions() }, 3);
        Assert.True(s.IsPerpetual);
        s.Join("A");
        s.Tick();
        Assert.Equal(7, Fillers(s).Count);
        Assert.All(Fillers(s), b => Assert.Equal(BotSkill.Easy, s.EffectiveSkill(b)));
        Assert.Equal(8, s.State.Participants.Count);
    }

    // ------------------------------------------------------------------ start and stop

    [Fact]
    public void Idles_in_the_lobby_until_a_human_is_online_then_starts_a_rotation_by_itself()
    {
        var s = New();
        Ticks(s, 5 * Hz);
        Assert.Equal(Phase.Lobby, s.Phase);
        Assert.Empty(s.Players);
        Assert.True(s.GetView().Perpetual!.Idle);

        s.Hello("phone-1");                       // a phone still choosing its name does not start anything
        Ticks(s, Hz);
        Assert.Equal(Phase.Lobby, s.Phase);
        Assert.False(s.Start());

        var a = s.Join("A");
        s.Tick();
        Assert.Equal(Phase.Practice, s.Phase);
        Assert.Equal(1, s.State.Perpetual!.Rotation);
        Assert.Equal(4, s.Settings.Rounds);
        Assert.Equal(CoreKit.Games.Order(), s.State.Order.Order());
        Assert.False(s.Settings.WhiteElephant);
        Assert.Null(s.Settings.TotalPlayers);
        Assert.False(s.State.Demo);
        var fillers = Fillers(s);
        Assert.Equal(3, fillers.Count);
        Assert.All(fillers, b => { Assert.True(b.IsBot); Assert.Equal(BotSkill.Easy, s.EffectiveSkill(b)); });
        Assert.Equal(4, s.State.Participants.Count);
        Assert.Contains(a.Id, s.State.Participants);
        Assert.False(a.Late);
        var v = s.GetView().Perpetual!;
        Assert.False(v.Idle);
        Assert.Equal(1, v.Rotation);
        var names = s.DrainEvents().Select(e => e.Name).ToList();
        Assert.Contains("rotationStarted", names);
        Assert.Contains("gameStarted", names);
    }

    [Fact]
    public void With_no_human_left_the_rotation_idles_after_the_grace()
    {
        var s = New(Po(grace: 2), duration: 100_000);
        var a = s.Join("A");
        ToPlaying(s);
        s.SetConnected(a.Id, false);
        Ticks(s, 2 * Hz - 2);
        Assert.Equal(Phase.Playing, s.Phase);     // the bots play on for a moment
        Assert.False(s.Paused);
        Ticks(s, 2);
        Assert.Equal(Phase.Lobby, s.Phase);
        Assert.Empty(s.Players);                  // bots and the departed are gone
        Assert.True(s.GetView().Perpetual!.Idle);
        Assert.Empty(s.State.Perpetual!.Standings);
        Assert.Contains("idle", s.DrainEvents().Select(e => e.Name));
        Ticks(s, 10 * Hz);
        Assert.Equal(Phase.Lobby, s.Phase);

        var b = s.Join("A");                      // back: a new rotation
        Assert.False(b.Late);
        s.Tick();
        Assert.Equal(Phase.Practice, s.Phase);
        Assert.Equal(2, s.State.Perpetual!.Rotation);
    }

    [Fact]
    public void A_phone_back_within_the_grace_keeps_the_rotation()
    {
        var s = New(Po(grace: 2), duration: 100_000);
        var a = s.Join("A");
        ToPlaying(s);
        s.SetConnected(a.Id, false);
        Ticks(s, Hz);
        Assert.Same(a, s.Hello("key-A").Player);
        Ticks(s, 5 * Hz);
        Assert.Equal(Phase.Playing, s.Phase);
        Assert.Equal(1, s.State.Perpetual!.Rotation);
        Assert.DoesNotContain("idle", s.DrainEvents().Select(e => e.Name));
    }

    // ------------------------------------------------------------------ practice

    [Fact]
    public void Practice_is_capped()
    {
        var s = New(Po(cap: 3));
        s.Join("A");
        s.Tick();
        Assert.Equal(Phase.Practice, s.Phase);
        Ticks(s, Hz);
        Assert.Equal(2.0, s.GetView().PhaseEndsIn!.Value, 2);
        int t = 0;
        while (s.Phase == Phase.Practice) { s.Tick(); t++; }
        Assert.Equal(Phase.Countdown, s.Phase);
        Assert.InRange(t, 2 * Hz - 1, 2 * Hz + 1);
    }

    [Fact]
    public void Practice_ends_when_everyone_is_ready()
    {
        var s = New(Po(cap: 60));
        s.Join("A");
        s.Join("B");
        s.Tick();
        s.ReadyAll();
        int t = 0;
        while (s.Phase == Phase.Practice) { s.Tick(); t++; }
        Assert.InRange(t, 1, Hz / 2);             // the bots' ready delay, not the cap
    }

    // ------------------------------------------------------------------ pauses

    [Fact]
    public void Nothing_pauses_for_the_host_a_manual_pause_a_hidden_page_or_a_disconnect()
    {
        var s = New(Po(min: 3), duration: 100_000);
        var a = s.Join("A");
        var b = s.Join("B");
        ToPlaying(s);
        s.Pause();
        s.SetHostFocused(false);
        s.SetVisible(b.Id, false);
        long t0 = SimTick(s);
        Ticks(s, 30);
        Assert.False(s.Paused);
        Assert.Empty(s.PauseReasons());
        Assert.Equal(t0 + 30, SimTick(s));
        Assert.False(s.State.ManualPause);

        s.SetConnected(a.Id, false);
        Ticks(s, Hz + 30);                         // past the reconnect grace (1 s here)
        Assert.False(s.Paused);
        Assert.Equal(t0 + 60 + Hz, SimTick(s));
        Assert.True(a.Late);
        Assert.Contains(a.Id, s.State.Perpetual!.Dropped);
        Assert.Empty(s.GetView().PauseReasons);
    }

    [Fact]
    public void A_hidden_page_drops_its_last_input_until_the_phone_sends_again()
    {
        // perpetual play does not pause for a hidden page: the phone's last packet (gas held) must not drive the kart on while the screen is off
        var s = New(Po(min: 3), duration: 100_000);
        var a = s.Join("A");
        s.Join("B");
        ToPlaying(s);
        var gas = new PlayerInput(0.4f, 0, Buttons.A, 0.4f, 0, 0, 7);
        s.SetInput(a.Id, gas);
        Assert.Equal(gas, s.InputOf(a.Id));
        s.SetVisible(a.Id, false);
        Assert.Equal(PlayerInput.Idle, s.InputOf(a.Id));
        Ticks(s, 30);
        Assert.Equal(PlayerInput.Idle, s.InputOf(a.Id));
        s.SetVisible(a.Id, true);
        s.SetInput(a.Id, gas with { Seq = 8 });
        Assert.Equal(Buttons.A, s.InputOf(a.Id).Buttons);
    }

    [Fact]
    public void A_disconnect_mid_round_removes_the_player_from_the_round_unscored()
    {
        var s = New(Po(min: 3), duration: 300);
        var rounds = new List<RoundRecord>();
        s.RoundFinished += rounds.Add;
        var a = s.Join("A");
        var b = s.Join("B");
        ToPlaying(s);
        s.SetVisible(b.Id, false);                // hidden is still in the round
        s.SetConnected(a.Id, false);
        Ticks(s, Hz + 1);                          // past the reconnect grace
        Assert.Contains(EventJson(s, "eliminated"), j => j.Contains($"\"playerId\":{a.Id}"));
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        var r = Assert.Single(rounds);
        Assert.DoesNotContain(r.Participants, p => p.PlayerId == a.Id);
        Assert.DoesNotContain(r.Placements, p => p.PlayerId == a.Id);
        Assert.Contains(r.Participants, p => p.PlayerId == b.Id);
        Assert.Empty(a.RoundPoints);
        Assert.Single(b.RoundPoints);
        Assert.Equal(2, r.Participants.Count);    // B and the filler bot
    }

    [Fact]
    public void A_disconnect_in_practice_takes_the_player_out_and_the_rest_start()
    {
        var s = New(Po(min: 3, cap: 60));
        var a = s.Join("A");
        var b = s.Join("B");
        s.Tick();
        s.SetReady(b.Id, true);
        s.SetConnected(a.Id, false);
        Ticks(s, Hz + 1);                          // past the reconnect grace
        Assert.DoesNotContain(a.Id, s.State.Participants);
        s.RunUntil(x => x.Phase == Phase.Countdown, 2 * Hz); // A no longer holds the start
        Assert.DoesNotContain(a.Id, s.State.Participants);
    }

    [Fact]
    public void Settings_and_graphics_holds_keep_their_limits()
    {
        var s = New(Po(min: 2, games: ["rally"]), duration: 1_000_000, known: ["rally", "g1"]);
        var a = s.Join("A");
        var b = s.Join("B");
        ToPlaying(s);
        Assert.Equal("rally", s.State.Order[s.State.RoundIndex]);

        // the settings sheet holds the run, 60 s per opening, others may skip after 15 s
        s.SetInSettings(a.Id, true);
        Assert.True(s.Paused);
        var r = Assert.Single(s.PauseReasons());
        Assert.Equal(PauseReason.PhoneSettings, r.Reason);
        Assert.False(r.CanSkip);
        Ticks(s, 15 * Hz);
        Assert.True(Assert.Single(s.PauseReasons()).CanSkip);
        Ticks(s, 45 * Hz);
        Assert.False(s.Paused);
        Assert.Contains("settingsTimeout", s.DrainEvents().Select(e => e.Name));
        s.SetInSettings(a.Id, false);

        // a graphics change during that pause holds too, until Ready
        Ticks(s, 4 * Hz);
        s.SetInSettings(b.Id, true);
        s.Tick();
        Assert.True(s.Paused);
        Assert.True(s.AdjustGraphics(a.Id));
        s.SetInSettings(b.Id, false);
        Assert.Equal(PauseReason.GraphicsAdjust, Assert.Single(s.PauseReasons()).Reason);
        Ticks(s, 10 * Hz);
        Assert.True(s.Paused);
        Assert.True(s.GraphicsReady(a.Id));
        Assert.False(s.Paused);
        Ticks(s, 4 * Hz);

        // the round budget: 120 s of holds per player and round
        s.SetInSettings(a.Id, true);
        Ticks(s, 60 * Hz);                         // 60 + 60 = the budget
        Assert.False(s.Paused);
        s.SetInSettings(a.Id, false);
        s.SetInSettings(a.Id, true);
        Assert.False(s.Paused);
        Assert.Contains(EventJson(s, "settingsOpened"), j => j.Contains("\"budgetSpent\":true"));

        // a player in settings who drops does not hold anything
        s.SetInSettings(b.Id, true);
        Assert.True(s.Paused);
        s.SetConnected(b.Id, false);
        Assert.False(s.Paused);
    }

    // ------------------------------------------------------------------ leaving and joining

    [Fact]
    public void A_rejoin_is_late_until_the_next_minigame()
    {
        var s = New(Po(min: 3), duration: 300);
        var rounds = new List<RoundRecord>();
        s.RoundFinished += rounds.Add;
        var a = s.Join("A");
        s.Join("B");
        ToPlaying(s);
        s.SetConnected(a.Id, false);
        Ticks(s, Hz + 1);                          // away past the reconnect grace: out of this round
        Assert.Same(a, s.Hello("key-A").Player);
        Assert.True(a.Late);
        Assert.False(s.GetPlayerView(a.Id)!.Playing);   // the phone shows "next game", not a drive screen with a dead kart
        Assert.True(a.Connected);
        s.SetInput(a.Id, new PlayerInput(1, 0, Buttons.None, 0, 0, 0, 0));
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.True(a.Late);
        Assert.DoesNotContain(rounds[0].Participants, p => p.PlayerId == a.Id);
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.False(a.Late);
        Assert.Contains(a.Id, s.State.Participants);
        Assert.Empty(s.State.Perpetual!.Dropped);
    }

    [Fact]
    public void A_new_join_mid_round_waits_then_takes_a_bots_seat()
    {
        var s = New(Po(min: 4), duration: 300);
        s.Join("A");
        ToPlaying(s);
        Assert.Equal(3, Fillers(s).Count);
        s.DrainEvents();
        var c = s.Join("C");
        Assert.True(c.Late);
        Assert.DoesNotContain(c.Id, s.State.Participants);
        Assert.Equal(3, Fillers(s).Count);        // the bots finish this minigame
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.Equal(3, Fillers(s).Count);
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.Equal(2, Fillers(s).Count);
        Assert.False(c.Late);
        Assert.Contains(c.Id, s.State.Participants);
        Assert.Equal(4, s.State.Participants.Count);
        Assert.Contains(EventJson(s, "playerLeft"), j => j.Contains("\"why\":\"swap\""));
    }

    [Fact]
    public void A_page_reload_within_the_grace_keeps_the_player_in_the_round()
    {
        // a reload closes the phone's socket and says hello again seconds later: the same player, still racing (input idle meanwhile)
        var s = New(Po(min: 3, grace: 15), duration: 100_000);
        var a = s.Join("A");
        s.Join("B");
        ToPlaying(s);
        s.SetInput(a.Id, new PlayerInput(0, 0, Buttons.A, 0, 0, 0, 40));
        s.SetConnected(a.Id, false);
        Assert.Equal(PlayerInput.Idle, s.InputOf(a.Id));
        Ticks(s, 5 * Hz);
        Assert.Empty(EventJson(s, "eliminated").Where(j => j.Contains($"\"playerId\":{a.Id}")));
        Assert.Same(a, s.Hello("key-A").Player);
        s.SetConnected(a.Id, true);                // the host binds the new socket (no change: hello already connected it)
        Assert.False(a.Late);
        Assert.DoesNotContain(a.Id, s.State.Perpetual!.Dropped);
        Assert.True(s.GetPlayerView(a.Id)!.Playing);
        s.SetInput(a.Id, new PlayerInput(0, 0, Buttons.A, 0, 0, 0, 1));   // the reloaded page counts its packets from 1 again
        Assert.True(s.InputOf(a.Id).Has(Buttons.A));
        Ticks(s, 20 * Hz);                         // long past the grace: never dropped
        Assert.False(a.Late);
        Assert.DoesNotContain(a.Id, s.State.Perpetual!.Dropped);
    }

    [Fact]
    public void A_leaving_human_is_replaced_by_a_bot_from_the_next_minigame_and_pruned()
    {
        var s = New(Po(min: 4), duration: 300);
        s.Join("A");
        var b = s.Join("B");
        ToPlaying(s);
        Assert.Equal(2, Fillers(s).Count);
        Assert.True(s.Quit(b.Id));
        Assert.False(s.Paused);
        Assert.True(b.Left);
        Assert.Contains(b.Id, s.State.Perpetual!.Dropped);
        Assert.Equal(2, Fillers(s).Count);
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.Null(s.Player(b.Id));               // pruned between rounds
        Assert.Equal(3, Fillers(s).Count);
        Assert.Equal(4, s.State.Participants.Count);
    }

    [Fact]
    public void A_pruned_player_who_comes_back_in_the_same_rotation_keeps_their_points()
    {
        var s = New(Po(min: 2), duration: 200);
        s.Join("A");
        var b = s.Join("B");
        ToPlaying(s);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        int bPts = b.RoundPoints[0];
        s.RunUntil(x => x.Phase == Phase.Practice);
        s.Quit(b.Id);
        RunTo(s, x => x.Phase == Phase.RoundResults);
        RunTo(s, x => x.Phase == Phase.Practice);
        Assert.Null(s.Player(b.Id));
        var line = Assert.Single(s.GetView().Perpetual!.Standings, x => x.Name == "B");
        Assert.Null(line.PlayerId);
        Assert.Equal(1, line.RoundsPlayed);

        var b2 = s.Join("B");
        Assert.NotEqual(b.Id, b2.Id);
        Assert.True(b2.Late);
        Assert.Equal(bPts, b2.RoundPoints[0]);
        Assert.Equal(b2.Id, Assert.Single(s.GetView().Perpetual!.Standings, x => x.Name == "B").PlayerId);
        RunTo(s, x => x.Phase == Phase.Practice && x.State.Participants.Contains(b2.Id));
    }

    [Fact]
    public void A_join_with_every_seat_taken_by_bots_gets_one()
    {
        var s = New(Po(min: 36), duration: 300);
        var rounds = new List<RoundRecord>();
        s.RoundFinished += rounds.Add;
        s.Join("A");
        ToPlaying(s);
        Assert.Equal(35, Fillers(s).Count);
        var b = s.Join("B");                       // a bot in the round gives its seat up (unscored)
        Assert.True(b.Late);
        Assert.InRange(b.Slot, 0, 35);
        Assert.Equal(36, s.Players.Count(p => p.Registered));
        Assert.Equal(36, s.Players.Select(p => p.Slot).Distinct().Count());
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.Equal(35, rounds[0].Participants.Count);
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.Equal(34, Fillers(s).Count);
        Assert.Contains(b.Id, s.State.Participants);
    }

    [Fact]
    public void Thirty_six_humans_fill_the_game_and_the_next_is_refused()
    {
        var s = New(Po(min: 8));
        for (int i = 0; i < 36; i++) s.Join("P" + i);
        var r = s.Hello("key-extra", "Extra", "av-extra");
        Assert.Contains(RejectReason.Full, r.Rejects);
        s.Tick();
        Assert.Empty(Fillers(s));
        Assert.Equal(36, s.State.Participants.Count);
    }

    [Fact]
    public void Departed_players_never_fill_the_slots()
    {
        var s = New(Po(min: 8), duration: 120);
        s.Join("Host");
        int n = 0;
        var rejects = new List<RejectReason>();
        for (int round = 0; round < 24; round++)
        {
            RunTo(s, x => x.Phase == Phase.Playing);
            for (int i = 0; i < 6; i++)
            {
                var r = s.Hello("k" + n, "N" + n, "av" + n);
                rejects.AddRange(r.Rejects);
                n++;
            }
            foreach (var p in s.Players.Where(p => !p.IsBot && p.Name != "Host" && !p.Late).Take(5).ToList())
                if (p.Id % 2 == 0) s.Quit(p.Id); else s.SetConnected(p.Id, false);
            RunTo(s, x => x.Phase == Phase.RoundResults);
            Assert.True(s.Players.Count(p => p.Registered) <= 36);
            Assert.Equal(s.Players.Count(p => p.Registered), s.Players.Where(p => p.Registered).Select(p => p.Slot).Distinct().Count());
        }
        Assert.Empty(rejects);
        Assert.True(s.Players.Count(p => p.Registered) < 50);
    }

    [Fact]
    public void The_admin_can_remove_a_player_without_a_pause()
    {
        var s = New(Po(min: 3), duration: 100_000);
        s.Join("A");
        var b = s.Join("B");
        ToPlaying(s);
        Assert.False(s.Paused);
        Assert.True(s.Kick(b.Id));
        Assert.True(b.Kicked);
        Assert.Contains(RejectReason.Kicked, s.Hello("key-B").Rejects);
        Assert.False(s.Paused);
    }

    // ------------------------------------------------------------------ rotation, records, ranking

    [Fact]
    public void A_rotation_is_one_pass_then_a_timed_podium_then_a_fresh_rotation()
    {
        var s = New(Po(min: 3, podium: 2), duration: 150);
        var rounds = new List<RoundRecord>();
        var rotations = new List<RotationRecord>();
        s.RoundFinished += rounds.Add;
        s.RotationFinished += rotations.Add;
        var a = s.Hello("tmc:902216", "Ann", "av-ann").Player!;
        var b = s.Join("B");
        var phases = new HashSet<Phase>();
        s.Tick();
        var order = s.State.Order.ToArray();
        string gameId = s.State.GameId;
        for (int i = 0; s.Phase != Phase.Podium; i++)
        {
            Assert.True(i < 100_000);
            phases.Add(s.Phase);
            if (s.Phase == Phase.Practice) s.ReadyAll();
            if (rounds.Count == 2 && !b.Left) s.Quit(b.Id);      // B leaves after two rounds
            s.Tick();
        }
        Assert.Equal(4, rounds.Count);
        Assert.Equal(order, rounds.Select(r => r.MinigameId));
        Assert.All(rounds, r => { Assert.Equal(1, r.Rotation); Assert.Equal(gameId, r.GameId); });
        Assert.Equal(order.Length, order.Distinct().Count());
        var rec = Assert.Single(rotations);
        Assert.Equal(1, rec.Rotation);
        Assert.Equal(order, rec.Minigames);
        Assert.Equal(4, rec.Rounds.Count);

        // the ranking: everyone scored at least once (B who left too), points from the rounds, best first
        var keys = rounds.SelectMany(r => r.Participants).Select(p => p.PlayerKey).Distinct().ToList();
        Assert.Equal(keys.Order(), rec.Ranking.Select(x => x.PlayerKey).Order());
        Assert.Equal(Enumerable.Range(1, rec.Ranking.Count), rec.Ranking.Select(x => x.Place));
        foreach (var line in rec.Ranking)
        {
            var mine = rounds.SelectMany(r => r.Participants).Where(p => p.PlayerKey == line.PlayerKey).ToList();
            Assert.Equal(mine.Sum(p => p.Points), line.Points);
            Assert.Equal(mine.Count, line.RoundsPlayed);
        }
        for (int i = 1; i < rec.Ranking.Count; i++) Assert.True(rec.Ranking[i - 1].Points >= rec.Ranking[i].Points);
        var bl = Assert.Single(rec.Ranking, x => x.PlayerKey == "key-B");
        Assert.Equal(2, bl.RoundsPlayed);
        Assert.Contains(rec.Ranking, x => x.PlayerKey == "tmc:902216" && x.Name == "Ann" && !x.IsBot);
        Assert.Contains(rec.Ranking, x => x.IsBot && x.Filler);
        Assert.Contains("rotationFinished", s.DrainEvents().Select(e => e.Name));

        // the podium is timed
        Assert.Equal(2.0, s.GetView().PhaseEndsIn!.Value, 2);
        int t = 0;
        while (s.Phase == Phase.Podium) { s.Tick(); t++; }
        Assert.InRange(t, 2 * Hz - 1, 2 * Hz + 1);

        // a new rotation, scores reset, no White Elephant ever
        Assert.Equal(2, s.State.Perpetual!.Rotation);
        Assert.Contains(s.Phase, new[] { Phase.Practice, Phase.Pick });
        Assert.NotEqual(gameId, s.State.GameId);
        Assert.All(s.Players, p => Assert.Empty(p.RoundPoints));
        Assert.Empty(s.State.Perpetual.Standings);
        Assert.Empty(s.State.Rounds);
        Assert.Null(s.Player(b.Id));
        Assert.Contains(a.Id, s.State.Participants);
        Assert.DoesNotContain(Phase.WhiteElephant, phases);
        Assert.DoesNotContain(Phase.Finished, phases);
        Assert.Null(s.State.WhiteElephant);
        Assert.Single(rotations);
    }

    [Fact]
    public void Round_records_carry_player_keys_and_tag_the_bots()
    {
        var s = New(Po(min: 4), duration: 150);
        RoundRecord? rec = null;
        s.RoundFinished += r => rec = r;
        s.Hello("tmc:12345", "Ann", "av-ann");
        s.Hello("tmc:12345-phone2");               // unregistered second phone: ignored
        s.Join("Bob");
        ToPlaying(s);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.NotNull(rec);
        Assert.Equal(4, rec!.Participants.Count);
        Assert.Equal(rec.Placements.Select(p => (p.PlayerId, p.Place, p.Points)), rec.Participants.Select(p => (p.PlayerId, p.Place, p.Points)));
        var ann = Assert.Single(rec.Participants, p => p.Name == "Ann");
        Assert.Equal("tmc:12345", ann.PlayerKey);
        Assert.False(ann.IsBot);
        Assert.False(ann.Filler);
        Assert.Equal(2, rec.Participants.Count(p => p.IsBot && p.Filler));
        Assert.All(rec.Participants.Where(p => p.IsBot), p => Assert.StartsWith("bot-", p.PlayerKey));
        // keys never leave in saves or views
        Assert.DoesNotContain("tmc:12345", CoreJson.Serialize(s.GetView()));
        Assert.DoesNotContain("participants", CoreJson.Serialize(s.BuildHistory()));
    }

    [Fact]
    public void The_player_key_prefers_the_tmc_key()
    {
        var p = new PlayerState { Keys = ["browser-1", "tmc:7"] };
        Assert.Equal("tmc:7", p.PlayerKey);
        Assert.Equal("browser-1", new PlayerState { Keys = ["browser-1"] }.PlayerKey);
        Assert.Equal("", new PlayerState().PlayerKey);
    }

    [Fact]
    public void A_failing_listener_does_not_stop_the_game_or_other_listeners()
    {
        var s = New(Po(min: 2), duration: 120);
        int seen = 0;
        s.RoundFinished += _ => throw new InvalidOperationException("store down");
        s.RoundFinished += _ => seen++;
        s.Join("A");
        ToPlaying(s);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.Equal(1, seen);
        Assert.Contains(EventJson(s, "listenerError"), j => j.Contains("store down"));
        RunTo(s, x => x.Phase == Phase.Podium);
    }

    [Fact]
    public void The_next_rotation_does_not_open_with_the_last_minigame()
    {
        var s = New(Po(min: 2, podium: 1), duration: 60);
        s.Join("A");
        string? last = null;
        for (int rot = 0; rot < 12; rot++)
        {
            RunTo(s, x => x.State.Perpetual!.Rotation == rot + 1 && x.Phase == Phase.Practice);
            if (last is not null) Assert.NotEqual(last, s.State.Order[0]);
            Assert.Equal(4, s.State.Order.Distinct().Count());
            RunTo(s, x => x.Phase == Phase.Podium);
            last = s.State.Order[^1];
        }
    }

    // ------------------------------------------------------------------ runtime changes and admin

    [Fact]
    public void Set_perpetual_applies_cap_now_bots_at_the_boundary_and_minigames_next_rotation()
    {
        var s = New(Po(min: 4, cap: 60), duration: 120);
        s.Join("A");
        s.Tick();
        Assert.Equal(3, Fillers(s).Count);
        s.SetPerpetual(Po(min: 2, cap: 1, games: ["g1", "g2"], skill: BotSkill.Hard));
        Assert.Contains("perpetualChanged", s.DrainEvents().Select(e => e.Name));
        s.RunUntil(x => x.Phase == Phase.Countdown, Hz + 2);   // the new cap at once
        Assert.Equal(3, Fillers(s).Count);                      // the bots finish this minigame
        s.RunUntil(x => x.Phase == Phase.Practice);
        var f = Assert.Single(Fillers(s));
        Assert.Equal(BotSkill.Hard, s.EffectiveSkill(f));
        Assert.Equal(4, s.Settings.Rounds);                     // this rotation keeps its four games
        RunTo(s, x => x.Phase == Phase.Podium);
        RunTo(s, x => x.Phase == Phase.Practice);
        Assert.Equal(2, s.Settings.Rounds);
        Assert.Equal(new[] { "g1", "g2" }, s.State.Order.Order());
    }

    [Fact]
    public void Host_settings_cannot_change_the_rotation_or_bring_back_party_rules()
    {
        var s = New(Po(min: 2), duration: 120);
        s.Join("A");
        s.Tick();
        var order = s.State.Order.ToList();
        var r = s.ChangeSettings(s.Settings with { Minigames = ["g1"], Rounds = 20, WhiteElephant = true, TotalPlayers = 30, TimeLimitMinutes = 1, RallyLaps = 2 });
        Assert.Equal(4, r.Effective.Rounds);
        Assert.Equal(4, r.Effective.Minigames.Length);
        Assert.False(r.Effective.WhiteElephant);
        Assert.Null(r.Effective.TotalPlayers);
        Assert.Null(r.Effective.TimeLimitMinutes);
        Assert.Equal(2, r.Effective.RallyLaps);                 // other settings still apply
        Assert.Equal(order, s.State.Order);
        Assert.Single(Fillers(s));
    }

    [Fact]
    public void Skip_moves_the_rotation_on_without_scoring_a_skipped_minigame()
    {
        var s = New(Po(min: 2, cap: 60), duration: 100_000);
        var rounds = new List<RoundRecord>();
        s.RoundFinished += rounds.Add;
        s.Join("A");
        s.Tick();
        Assert.True(s.Skip());                     // practice → countdown
        Assert.Equal(Phase.Countdown, s.Phase);
        s.RunUntil(x => x.Phase == Phase.Playing);
        Assert.True(s.Skip());                     // the run is dropped, the next round begins
        Assert.Equal(Phase.Practice, s.Phase);
        Assert.Equal(1, s.State.RoundIndex);
        Assert.Empty(rounds);
        Assert.Contains("roundSkipped", s.DrainEvents().Select(e => e.Name));
        for (int i = 0; i < 3; i++) { s.Skip(); s.Skip(); }   // through the last round
        Assert.Equal(Phase.Podium, s.Phase);
        Assert.True(s.Skip());
        Assert.Equal(2, s.State.Perpetual!.Rotation);
    }

    [Fact]
    public void Reset_starts_a_fresh_rotation_without_a_rotation_record()
    {
        var s = New(Po(min: 2), duration: 120);
        int rotations = 0;
        s.RotationFinished += _ => rotations++;
        var a = s.Join("A");
        ToPlaying(s);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.NotEmpty(a.RoundPoints);
        Assert.True(s.ResetRotation());
        Assert.Equal(2, s.State.Perpetual!.Rotation);
        Assert.Equal(Phase.Practice, s.Phase);
        Assert.Empty(a.RoundPoints);
        Assert.Empty(s.State.Perpetual.Standings);
        Assert.Equal(0, rotations);
        s.NewGame();                               // the host's new game is a reset too
        Assert.Equal(3, s.State.Perpetual.Rotation);
        Assert.False(new Session(CoreKit.Settings(), CoreKit.Options()).ResetRotation());
    }

    [Fact]
    public void A_party_session_may_turn_perpetual_only_in_the_lobby()
    {
        var s = CoreKit.NewSession(settings: CoreKit.Settings(4) with { TotalPlayers = 4 });
        s.Join("A");
        Assert.Equal(3, s.Players.Count(p => p.IsBot));
        s.SetPerpetual(Po(min: 3));
        Assert.True(s.IsPerpetual);
        Assert.DoesNotContain(s.Players, p => p.IsBot);    // party bots leave, fillers come at the start
        Assert.Null(s.Settings.TotalPlayers);
        s.Tick();
        Assert.Equal(2, Fillers(s).Count);

        var party = CoreKit.NewSession();
        party.Join("A");
        party.Start();
        Assert.Throws<InvalidOperationException>(() => party.SetPerpetual(new PerpetualOptions()));
    }

    // ------------------------------------------------------------------ save and restore

    [Fact]
    public void A_restored_perpetual_game_is_not_paused_and_keeps_its_rotation()
    {
        var s = New(Po(min: 3), duration: 150);
        s.Join("A");
        ToPlaying(s);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        int aPts = s.Players.Single(p => p.Name == "A").RoundPoints[0];
        RunTo(s, x => x.Phase == Phase.Playing);
        var json = s.ToJson();
        Assert.Contains("\"perpetual\"", json);
        Assert.Contains("\"filler\":true", json);

        var r = Session.FromJson(json, Opt(Po(min: 3), 150));
        Assert.False(r.Paused);
        Assert.False(r.State.ManualPause);
        Assert.Equal(1, r.State.Perpetual!.Rotation);
        Assert.Equal(Phase.Practice, r.Phase);     // the minigame restarts from practice, without the disconnected phone
        Assert.DoesNotContain(r.Players, p => !p.IsBot && p.Registered);
        var a = r.Join("A");                        // back by key: points of this rotation restored
        Assert.Equal(aPts, a.RoundPoints[0]);
        RunTo(r, x => x.Phase == Phase.Podium);
        Assert.Contains(r.RotationStandings(), x => x.Name == "A");
    }

    // ------------------------------------------------------------------ the party game is untouched

    [Fact]
    public void Party_saves_and_views_carry_nothing_perpetual()
    {
        var s = CoreKit.NewSession(rounds: 1);
        var rounds = new List<RoundRecord>();
        s.RoundFinished += rounds.Add;
        s.Join("A");
        s.AddBot();
        s.Start();
        s.PlayRound();
        Assert.False(s.IsPerpetual);
        Assert.Null(s.State.Perpetual);
        Assert.Null(s.GetView().Perpetual);
        var json = s.ToJson();
        Assert.DoesNotContain("perpetual", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("filler", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("participants", CoreJson.Serialize(s.State.Rounds), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("perpetual", CoreJson.Serialize(s.GetView()), StringComparison.OrdinalIgnoreCase);
        var r = Assert.Single(rounds);              // the event is raised for the party too (results upload)
        Assert.Equal(0, r.Rotation);
        Assert.Equal(2, r.Participants.Count);
        // party rules still pause
        var p = CoreKit.NewSession();
        var a = p.Join("A");
        p.Start();
        p.SetConnected(a.Id, false);
        Assert.Contains(p.PauseReasons(), x => x.Reason == PauseReason.PhoneDisconnected);
        p.Pause();
        Assert.Contains(p.PauseReasons(), x => x.Reason == PauseReason.Manual);
    }
}
