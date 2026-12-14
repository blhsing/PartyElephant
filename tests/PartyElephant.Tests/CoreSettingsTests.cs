using PartyElephant.Server.Persistence;
using PartyElephant.Server.Hosting;
using PartyElephant.Core;

namespace PartyElephant.Tests;

public class CoreSettingsTests
{
    private static Session Started(int rounds = 6, SessionOptions? opt = null, int players = 2, GameSettings? settings = null)
    {
        var s = CoreKit.NewSession(rounds, opt, settings: settings);
        for (int i = 0; i < players; i++) s.Join("P" + i);
        Assert.True(s.Start());
        return s;
    }

    [Fact]
    public void Rounds_never_below_played_plus_in_progress()
    {
        var s = Started(rounds: 6);
        s.PlayRound();            // round 1 played (results)
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice); // round 2 in progress
        var r = s.ChangeSettings(s.Settings with { Rounds = 1 });
        Assert.Equal(2, r.Effective.Rounds);
        Assert.Contains("rounds", r.Adjusted);
        Assert.True(s.IsLastRound);
        Assert.Equal(2, s.State.Order.Count);
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        s.Next();
        Assert.Equal(Phase.Podium, s.Phase);
        Assert.False(s.State.EndedByTimeLimit);
    }

    [Fact]
    public void Raising_rounds_extends_the_order()
    {
        var s = Started(rounds: 2);
        var before = s.State.Order.ToList();
        s.ChangeSettings(s.Settings with { Rounds = 9 });
        Assert.Equal(9, s.State.Order.Count);
        Assert.Equal(before, s.State.Order.Take(2));
        for (int i = 1; i < 9; i++) Assert.NotEqual(s.State.Order[i - 1], s.State.Order[i]);
    }

    [Fact]
    public void Changing_minigames_reshuffles_only_rounds_not_started()
    {
        var s = Started(rounds: 8);
        s.PlayRound();
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice); // round 2 in progress
        var kept = s.State.Order.Take(2).ToList();
        s.ChangeSettings(s.Settings with { Minigames = ["g1", "g2"] });
        Assert.Equal(kept, s.State.Order.Take(2));
        Assert.Equal(8, s.State.Order.Count);
        Assert.All(s.State.Order.Skip(2), g => Assert.Contains(g, new[] { "g1", "g2" }));
        for (int i = 1; i < 8; i++) Assert.NotEqual(s.State.Order[i - 1], s.State.Order[i]);
        Assert.Equal(kept[1], s.CurrentFrame()!.Value.MinigameId); // the round in progress is unaffected
    }

    [Fact]
    public void Unknown_or_empty_minigame_choice_falls_back_to_known()
    {
        var s = CoreKit.NewSession();
        var r = s.ChangeSettings(s.Settings with { Minigames = ["nope"] });
        Assert.Equal(CoreKit.Games, r.Effective.Minigames);
        r = s.ChangeSettings(s.Settings with { Minigames = ["g3", "nope", "g3"] });
        Assert.Equal(["g3"], r.Effective.Minigames);
    }

    [Fact]
    public void White_elephant_toggle_locked_once_podium_shown_but_steal_limit_changes()
    {
        var s = Started(rounds: 1);
        Assert.False(s.ChangeSettings(s.Settings with { WhiteElephant = false }).Effective.WhiteElephant);
        s.ChangeSettings(s.Settings with { WhiteElephant = true });
        s.PlayRound();
        s.Next();
        Assert.Equal(Phase.Podium, s.Phase);
        var r = s.ChangeSettings(s.Settings with { WhiteElephant = false, StealLimit = 5 });
        Assert.True(r.Effective.WhiteElephant);
        Assert.Contains("whiteElephant", r.Adjusted);
        Assert.Equal(5, r.Effective.StealLimit);
    }

    [Fact]
    public void Time_limit_already_passed_with_abort_ends_at_once()
    {
        var s = Started(rounds: 10, opt: CoreKit.Options(durationTicks: 100_000));
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.Playing);
        for (int i = 0; i < 70 * 60; i++) s.Tick(); // > 1 minute of play
        Assert.Equal(Phase.Playing, s.Phase);
        s.ChangeSettings(s.Settings with { TimeLimitMinutes = 1, TimeLimitMode = TimeLimitMode.Abort });
        s.Tick();
        Assert.Equal(Phase.Podium, s.Phase);
        Assert.True(s.State.EndedByTimeLimit);
        Assert.Empty(s.State.Rounds); // the aborted round is not scored
    }

    [Fact]
    public void Time_limit_with_finish_lets_the_current_round_end()
    {
        var s = Started(rounds: 10, opt: CoreKit.Options(durationTicks: 90 * 60));
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.Playing);
        s.ChangeSettings(s.Settings with { TimeLimitMinutes = 1, TimeLimitMode = TimeLimitMode.Finish });
        s.RunUntil(x => x.TimeUp);
        Assert.Equal(Phase.Playing, s.Phase);
        Assert.True(s.IsLastRound);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.Single(s.State.Rounds);
        s.Next();
        Assert.Equal(Phase.Podium, s.Phase);
        Assert.True(s.State.EndedByTimeLimit);
        // Switching the mode to abort while in results does not erase the scored round.
        Assert.Single(s.State.Rounds);
    }

    [Fact]
    public void Paused_time_does_not_count_toward_the_limit()
    {
        var s = Started(rounds: 10, opt: CoreKit.Options(durationTicks: 1_000_000));
        s.ChangeSettings(s.Settings with { TimeLimitMinutes = 1, TimeLimitMode = TimeLimitMode.Abort });
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.Playing);
        long before = s.State.PlayTicks;
        s.Pause();
        for (int i = 0; i < 120 * 60; i++) s.Tick();
        Assert.Equal(before, s.State.PlayTicks);
        Assert.Equal(Phase.Playing, s.Phase);
    }

    [Fact]
    public void Every_change_is_logged_after_start_and_password_is_masked()
    {
        var s = CoreKit.NewSession();
        s.Join("A");
        s.ChangeSettings(s.Settings with { Rounds = 3 });
        Assert.Empty(s.State.SettingsLog); // lobby changes are just the starting settings
        s.Start();
        var r = s.ChangeSettings(s.Settings with { MusicVolume = 0.2, HotspotPassword = "newpassword1" });
        Assert.Equal(2, r.Changes.Count);
        Assert.Contains(s.State.SettingsLog, c => c.Key == "musicVolume" && c.NewValue == "0.2");
        Assert.Contains(s.State.SettingsLog, c => c.Key == "hotspotPassword" && c.NewValue == "\"***\"");
        Assert.Contains(s.DrainEvents(), e => e.Name == "settingsChanged");
        Assert.Equal(2, s.BuildHistory().SettingsChanges.Count);
    }

    [Fact]
    public void Settings_round_trip_through_json()
    {
        var a = new GameSettings { Rounds = 5, TimeLimitMinutes = 30, StealLimitScope = StealLimitScope.PerGift, Display = { ["fullscreen"] = "true" } };
        var json = CoreJson.Serialize(a);
        Assert.Contains("\"stealLimitScope\":\"perGift\"", json);
        var b = CoreJson.Deserialize<GameSettings>(json);
        Assert.True(a.SameAs(b));
    }
}

public class CoreOrderTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Passes_are_permutations_without_back_to_back_repeats(int k)
    {
        var chosen = CoreKit.Games.Take(k).ToList();
        for (int seed = 0; seed < 300; seed++)
        {
            var order = new List<string>();
            MinigameOrder.Fill(order, 0, chosen, 17, new Random(seed));
            Assert.Equal(17, order.Count);
            for (int p = 0; p + k <= order.Count; p += k)
                Assert.Equal(chosen.OrderBy(x => x), order.Skip(p).Take(k).OrderBy(x => x));
            if (k > 1) for (int i = 1; i < order.Count; i++) Assert.NotEqual(order[i - 1], order[i]);
        }
    }

    [Fact]
    public void Extending_completes_the_current_pass_first()
    {
        var order = new List<string>();
        var chosen = CoreKit.Games.ToList();
        MinigameOrder.Fill(order, 0, chosen, 6, new Random(1));
        MinigameOrder.Fill(order, 0, chosen, 8, new Random(2));
        Assert.Equal(chosen.OrderBy(x => x), order.Skip(4).Take(4).OrderBy(x => x));
    }

    [Fact]
    public void Order_is_fixed_at_start_and_kept_in_saves()
    {
        var s = CoreKit.NewSession(rounds: 7);
        s.Join("A");
        s.Start();
        var order = s.State.Order.ToList();
        Assert.Equal(7, order.Count);
        var restored = Session.FromJson(s.ToJson(), CoreKit.Options());
        Assert.Equal(order, restored.State.Order);
    }

    [Fact]
    public void Commentary_switch_and_volume_default_on_and_are_clamped()
    {
        var d = GameSettings.Default();
        Assert.True(d.CommentaryOn);
        Assert.Equal(0.8, d.CommentaryVolume);
        Assert.Equal(0.8, d.CrowdVolume);
        Assert.Equal(0.0, (d with { CrowdVolume = -3 }).Normalized().CrowdVolume);
        Assert.Equal(1.0, (d with { CommentaryVolume = 7 }).Normalized().CommentaryVolume);
        Assert.Equal(0.0, (d with { CommentaryVolume = -1 }).Normalized().CommentaryVolume);
        Assert.Equal(0.8, (d with { CommentaryVolume = double.NaN }).Normalized().CommentaryVolume);
        var s = CoreKit.NewSession();
        s.Join("A");
        s.Start();
        s.ChangeSettings(s.Settings with { CommentaryOn = false, CommentaryVolume = 0.3 });
        Assert.Contains(s.State.SettingsLog, c => c.Key == "commentaryOn");
        Assert.Contains(s.State.SettingsLog, c => c.Key == "commentaryVolume" && c.NewValue == "0.3");
    }

    [Fact]
    public void Label_style_defaults_to_name_is_logged_and_persists()
    {
        Assert.Equal(LabelStyle.Name, GameSettings.Default().LabelStyle);
        Assert.Equal(LabelStyle.Name, CoreJson.Deserialize<GameSettings>("{\"rounds\":3}")!.LabelStyle);     // old settings files
        Assert.Equal(LabelStyle.Badge, CoreJson.Deserialize<GameSettings>("{\"labelStyle\":\"badge\"}")!.LabelStyle);
        Assert.Contains("\"labelStyle\":\"name\"", CoreJson.Serialize(GameSettings.Default()));
        Assert.Equal(LabelStyle.Name, (GameSettings.Default() with { LabelStyle = (LabelStyle)7 }).Normalized().LabelStyle);

        // a change mid-game goes to the settings log (history) like every other setting
        var s = CoreKit.NewSession();
        s.Join("A");
        s.Start();
        var r = s.ChangeSettings(s.Settings with { LabelStyle = LabelStyle.Badge });
        Assert.Equal(LabelStyle.Badge, r.Effective.LabelStyle);
        Assert.Contains(s.State.SettingsLog, c => c.Key == "labelStyle" && c.OldValue == "\"name\"" && c.NewValue == "\"badge\"");
        Assert.Equal(LabelStyle.Badge, Session.FromJson(s.ToJson(), CoreKit.Options()).Settings.LabelStyle);   // saves

        // settings.json on disk
        var dir = Path.Combine(Path.GetTempPath(), "pe_settings_tests", Guid.NewGuid().ToString("N"));
        try
        {
            new DataStore(dir).SaveSettings(r.Effective);
            Assert.Equal(LabelStyle.Badge, new DataStore(dir).LoadSettings()!.LabelStyle);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // the dev switch for screenshots
        Assert.Equal(LabelStyle.Badge, ServerOptions.Parse(["--label-style", "badge"]).LabelStyle);
        Assert.Null(ServerOptions.Parse(["--dev"]).LabelStyle);
    }

    [Fact]
    public void A_resumed_game_takes_this_computers_preferences_from_settings_json_and_keeps_its_rules()
    {
        var saved = new GameSettings { Rounds = 4, Minigames = ["glide", "pop"], StealLimit = 1, RoomCode = "ABCD", Language = "en", BroadcastUrl = null, PartyCity = null };
        var machine = new GameSettings { Rounds = 9, Minigames = ["sizzle"], StealLimit = 5, RoomCode = "ZZZZ", Language = "zh-TW",
            BroadcastUrl = "http://127.0.0.1:8190", CommentaryOn = true, CommentaryVolume = 0.5, HostVoiceColour = "col_x",
            PartyCity = "竹北", PartyGroup = "台灣光罩", PartySetupDone = true, LabelStyle = LabelStyle.Badge, HotspotName = "Mine" };
        var m = saved.WithMachinePreferencesFrom(machine);
        // the game's own rules and room code stay
        Assert.Equal(4, m.Rounds);
        Assert.Equal(["glide", "pop"], m.Minigames);
        Assert.Equal(1, m.StealLimit);
        Assert.Equal("ABCD", m.RoomCode);
        // this computer's preferences come from settings.json
        Assert.Equal("zh-TW", m.Language);
        Assert.Equal("http://127.0.0.1:8190", m.BroadcastUrl);
        Assert.Equal(0.5, m.CommentaryVolume);
        Assert.Equal("col_x", m.HostVoiceColour);
        Assert.Equal(("竹北", "台灣光罩", true), (m.PartyCity, m.PartyGroup, m.PartySetupDone));
        Assert.Equal(LabelStyle.Badge, m.LabelStyle);
        Assert.Equal("Mine", m.HotspotName);
        // and a running session accepts the merge without touching its rules
        var sess = CoreKit.NewSession(4, settings: saved); sess.Join("P0"); sess.Join("P1");
        sess.ChangeSettings(sess.Settings.WithMachinePreferencesFrom(machine));
        Assert.Equal("http://127.0.0.1:8190", sess.Settings.BroadcastUrl);
        Assert.Equal(4, sess.Settings.Rounds);
    }
}
