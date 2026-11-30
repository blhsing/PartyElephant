using PartyElephant.Core;

namespace PartyElephant.Tests;

public class CoreSessionFlowTests
{
    [Fact]
    public void Practice_waits_for_ready_and_host_can_force_start()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("A");
        var b = s.Join("B");
        s.Start();
        Assert.Equal(Phase.Practice, s.Phase);
        Assert.True(s.CurrentMinigameIsPractice);
        for (int i = 0; i < 600; i++) s.Tick();
        Assert.Equal(Phase.Practice, s.Phase);
        s.SetReady(a.Id, true);
        for (int i = 0; i < 60; i++) s.Tick();
        Assert.Equal(Phase.Practice, s.Phase);
        Assert.True(s.ForceStart());
        Assert.Equal(Phase.Countdown, s.Phase);
        Assert.False(s.CurrentMinigameIsPractice);
        s.RunUntil(x => x.Phase == Phase.Playing);
        _ = b;
    }

    [Fact]
    public void Disconnect_pauses_and_resume_runs_a_three_second_countdown()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("A");
        s.Join("B");
        s.Start();
        Assert.True(s.ForceStart());
        s.RunUntil(x => x.Phase == Phase.Playing);
        s.SetConnected(a.Id, false);
        Assert.True(s.Paused);
        Assert.Equal(PauseReason.PhoneDisconnected, s.PauseReasons().Single().Reason);
        Assert.Equal(a.Id, s.PauseReasons().Single().PlayerId);
        s.Tick();
        s.Hello("key-A");
        Assert.False(s.Paused);
        s.Tick();
        Assert.Equal(3.0, s.GetView().ResumeIn!.Value, 1);
        Assert.True(s.Frozen);
        for (int i = 0; i < 180; i++) s.Tick();
        Assert.False(s.Frozen);
    }

    [Fact]
    public void Restored_demo_in_its_start_countdown_counts_down_once()
    {
        // A demo skips practice, so a restore lands in the start countdown, paused. Resuming must not add the
        // 3-2-1 resume countdown in front of the start countdown.
        var s = CoreKit.NewSession();
        s.AddBot();
        s.AddBot();
        s.Start();
        var r = Session.FromJson(s.ToJson(), CoreKit.Options());
        Assert.Equal(Phase.Countdown, r.Phase);
        Assert.True(r.Paused);
        r.Tick();
        r.Resume();
        r.Tick();
        Assert.Null(r.GetView().ResumeIn);
        Assert.False(r.Frozen);
        r.RunUntil(x => x.Phase == Phase.Playing);
    }

    [Fact]
    public void Resume_outside_a_minigame_has_no_countdown()
    {
        var s = CoreKit.NewSession();
        s.Join("A");
        s.Join("B");
        s.Start();
        Assert.True(s.ForceStart());
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        s.SetHostFocused(false);
        s.Tick();
        Assert.True(s.Paused);
        s.SetHostFocused(true);
        s.Tick();
        Assert.Null(s.GetView().ResumeIn);
        Assert.False(s.Frozen);
    }

    [Fact]
    public void Hidden_page_and_host_focus_pause_but_not_in_lobby_and_not_for_late_joiners()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("A");
        s.SetVisible(a.Id, false);
        s.SetHostFocused(false);
        Assert.False(s.Paused); // lobby
        s.Start();
        Assert.Contains(s.PauseReasons(), r => r.Reason == PauseReason.PhoneHidden);
        Assert.Contains(s.PauseReasons(), r => r.Reason == PauseReason.HostUnfocused);
        s.SetVisible(a.Id, true);
        s.SetHostFocused(true);
        Assert.False(s.Paused);
        var late = s.Join("Late");
        s.SetConnected(late.Id, false);
        Assert.False(s.Paused);
    }

    [Fact]
    public void Host_resume_waives_a_missing_phone_until_it_drops_again()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("A");
        s.Join("B");
        s.Start();
        s.SetConnected(a.Id, false);
        Assert.True(s.Paused);
        s.Resume();
        Assert.False(s.Paused);
        s.Hello("key-A");
        s.SetConnected(a.Id, false);
        Assert.True(s.Paused);
        Assert.True(s.Kick(a.Id)); // kicking is allowed while paused
        Assert.True(a.Left && a.Kicked);
        Assert.False(s.Paused);
    }

    [Fact]
    public void Save_restore_round_trip_mid_minigame_restarts_from_practice()
    {
        var s = CoreKit.NewSession(rounds: 3);
        var a = s.Join("Ann");
        var b = s.Join("Bob");
        s.AddBot();
        s.Start();
        s.PlayRound();
        s.Next();
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.Playing);
        var json = s.ToJson("mid");
        var r = Session.FromJson(json, CoreKit.Options());

        Assert.Equal(s.State.GameId, r.State.GameId);
        Assert.Equal(Phase.Practice, r.Phase);
        Assert.Equal(1, r.State.RoundIndex);
        Assert.Equal(s.State.Order, r.State.Order);
        Assert.Single(r.State.Rounds);
        Assert.Equal(a.TotalPoints, r.Player(a.Id)!.TotalPoints);
        Assert.True(r.State.ManualPause);
        Assert.False(r.Player(a.Id)!.Connected);
        Assert.True(r.Players.Single(p => p.IsBot).Connected);
        // Phones come back by key and the host resumes.
        r.Hello("key-Ann");
        r.Hello("key-Bob");
        r.Resume();
        Assert.False(r.Paused);
        r.ReadyAll();
        r.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.Equal(2, r.State.Rounds.Count);
        _ = b;
    }

    [Fact]
    public void Save_json_is_camel_case_and_hides_connection_state()
    {
        var s = CoreKit.NewSession();
        s.Join("Ann");
        var json = s.ToJson();
        Assert.Contains("\"players\":", json);
        Assert.Contains("\"phase\":\"lobby\"", json);
        Assert.DoesNotContain("\"connected\"", json);
        var view = CoreJson.Serialize(s.GetView());
        Assert.DoesNotContain("key-Ann", view);
    }

    [Fact]
    public void New_game_keeps_players_and_settings_but_resets_scores()
    {
        var s = CoreKit.NewSession(rounds: 1, settings: CoreKit.Settings(1) with { WhiteElephant = false });
        var a = s.Join("Ann");
        var b = s.Join("Bob");
        s.Start();
        s.PlayRound();
        s.Quit(b.Id);
        s.Next(); s.Next();
        Assert.Equal(Phase.Finished, s.Phase);
        var oldId = s.State.GameId;
        s.NewGame();
        Assert.Equal(Phase.Lobby, s.Phase);
        Assert.NotEqual(oldId, s.State.GameId);
        Assert.Single(s.Players);
        Assert.Equal(0, a.TotalPoints);
    }

    [Fact]
    public void Whole_game_with_36_players_mostly_bots()
    {
        var s = CoreKit.NewSession(rounds: 6, settings: CoreKit.Settings(6) with { StealLimit = 2 });
        // 34 bots and 2 humans (an all-bot game is a demo; bots never join the white elephant).
        var h1 = s.Join("H1"); var h2 = s.Join("H2");
        for (int i = 0; i < 34; i++) Assert.NotNull(s.AddBot());
        Assert.True(s.Start());
        int roundsSeen = 0;
        var rng = new Random(7);
        for (int guard = 0; guard < 2_000_000 && s.Phase != Phase.Finished; guard++)
        {
            switch (s.Phase)
            {
                case Phase.Practice:
                    s.ReadyAll();
                    break;
                case Phase.RoundResults when s.State.PhaseElapsed == 0:
                    roundsSeen++;
                    break;
                case Phase.Podium:
                    var view = s.GetView();
                    Assert.Equal(Enumerable.Range(1, 36), view.Players.Select(p => p.Rank).OrderBy(r => r));
                    s.Next();
                    continue;
                case Phase.WhiteElephant:
                {
                    var we = s.State.WhiteElephant!;
                    int cur = we.Current!.Value;
                    var stealable = s.StealableGifts();
                    if (stealable.Count > 0 && rng.Next(2) == 0) Assert.True(s.WeSteal(cur, stealable[rng.Next(stealable.Count)]));
                    else { Assert.True(s.WeUnwrap(cur)); Assert.NotNull(s.AcceptPhoto(null)); }
                    continue;
                }
            }
            s.Tick();
        }
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.Equal(6, s.State.Rounds.Count);
        Assert.Equal(6, roundsSeen);
        Assert.All(s.State.Rounds, r => Assert.Equal(36, r.Placements.Count));
        // Points per round sum: each pair with different places gives exactly one point.
        Assert.All(s.State.Rounds, r =>
            Assert.Equal(r.Placements.Sum(p => r.Placements.Count(q => q.Place > p.Place)), r.Placements.Sum(p => p.Points)));
        var we2 = s.State.WhiteElephant!;
        Assert.Equal(2, we2.Gifts.Count); // one gift per human
        Assert.Equal([h1.Id, h2.Id], we2.Gifts.Select(g => g.OwnerId!.Value).OrderBy(x => x));
        Assert.DoesNotContain(we2.Order, id => s.Player(id)!.IsBot);
        Assert.All(we2.Gifts, g => Assert.True(g.StealCount <= 2 * 36));
        var h = s.BuildHistory();
        Assert.Equal(36, h.Ranking.Count);
        Assert.Equal(6, h.MinigameOrder.Count);
        var json = CoreJson.Serialize(h);
        var back = CoreJson.Deserialize<HistoryRecord>(json)!;
        Assert.Equal(h.Ranking.Select(p => p.Id), back.Ranking.Select(p => p.Id));
        Assert.Equal(2, back.Gifts.Count);
    }
}

public class CoreRealMinigameTests
{
    /// <summary>Every registered minigame once, 12 bots, through the real session loop (needs the minigame sims).</summary>
    [Fact]
    public void Real_minigames_finish_with_bots()
    {
        PartyElephant.Core.Minigames.Minigames.RegisterAll();
        var ids = PartyElephant.Core.Contracts.MinigameRegistry.Builtin;
        var s = new Session(new GameSettings { Rounds = ids.Length, Minigames = ids, WhiteElephant = false }, new SessionOptions
        {
            CountdownSeconds = 0.1, RoundResultsSeconds = 0.1, BotReadySeconds = 0.1,
        }, seed: 3);
        for (int i = 0; i < 12; i++) s.AddBot();
        s.Start();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        s.RunUntil(x => x.Phase == Phase.Podium, maxTicks: ids.Length * 60 * 60 * 15);
        Assert.Equal(ids.Length, s.State.Rounds.Count);
        Assert.Equal(ids.OrderBy(x => x), s.State.Rounds.Select(r => r.MinigameId).OrderBy(x => x));
        Assert.All(s.State.Rounds, r => Assert.Equal(12, r.Placements.Count));
    }
}

public class CoreAwayPlayerTests
{
    [Fact]
    public void New_game_keeps_only_connected_players_and_bots()
    {
        var s = CoreKit.NewSession(settings: CoreKit.Settings(1) with { WhiteElephant = false });
        var a = s.Join("Ann", "cat");
        var b = s.Join("Bob", "dog");
        var bot = s.AddBot()!;
        s.Start();
        s.PlayRound();
        s.SetConnected(b.Id, false);
        s.Resume();
        s.Next(); s.Next();
        Assert.Equal(Phase.Finished, s.Phase);
        s.NewGame();
        Assert.Equal([a.Id, bot.Id], s.Players.Select(p => p.Id).OrderBy(x => x));
        Assert.False(s.Paused);
        // Bob's phone comes back: rejoins the new lobby normally with his remembered name and avatar.
        var r = s.Hello("key-Bob", "Bob", "dog");
        Assert.Empty(r.Rejects);
        Assert.True(r.Player!.Registered);
        Assert.False(r.Player.Late);
        Assert.True(s.Start());
        Assert.False(s.Paused);
    }

    [Fact]
    public void Away_phone_in_lobby_never_pauses_and_waits_for_the_next_minigame()
    {
        var s = CoreKit.NewSession(rounds: 2);
        var a = s.Join("Ann");
        var b = s.Join("Bob");
        s.SetConnected(b.Id, false);
        Assert.False(s.Paused); // lobby
        Assert.True(s.Start());
        Assert.False(s.Paused);
        Assert.True(b.Late);
        Assert.DoesNotContain(b.Id, s.State.Participants);
        s.SetReady(a.Id, true);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.DoesNotContain(b.Id, s.State.Participants); // still away: still waiting, still no pause
        Assert.False(s.Paused);
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        s.Next();
        Assert.Equal(Phase.Podium, s.Phase);
        Assert.False(s.Paused);
        s.Next();
        Assert.Equal(Phase.WhiteElephant, s.Phase);
        Assert.DoesNotContain(b.Id, s.State.WhiteElephant!.Order);
        Assert.False(s.Paused);
        // Bob comes back during the exchange and joins it.
        s.Hello("key-Bob");
        Assert.Contains(b.Id, s.State.WhiteElephant.Queue);
    }

    [Fact]
    public void Returning_late_player_joins_the_next_round()
    {
        var s = CoreKit.NewSession(rounds: 3);
        var a = s.Join("Ann");
        var b = s.Join("Bob");
        s.SetConnected(b.Id, false);
        s.Start();
        s.Hello("key-Bob");
        Assert.True(b.Late);
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.Contains(b.Id, s.State.Participants);
        _ = a;
    }

    [Fact]
    public void Lobby_save_loaded_with_phones_away_does_not_pause_the_start()
    {
        var s = CoreKit.NewSession();
        s.Join("Ann");
        s.Join("Bob");
        var r = Session.FromJson(s.ToJson(), CoreKit.Options());
        Assert.Equal(Phase.Lobby, r.Phase);
        Assert.False(r.Paused);
        r.Hello("key-Ann");
        Assert.True(r.Start());
        Assert.False(r.Paused);
        Assert.Single(r.State.Participants);
    }
}
