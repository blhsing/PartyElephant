using PartyElephant.Core;

namespace PartyElephant.Tests;

/// <summary>A phone's settings sheet during play pauses the game for everyone (PauseReason.PhoneSettings).</summary>
public class CoreSettingsPauseTests
{
    private const int Hz = SessionOptions.TickRate;

    private static (Session s, PlayerState a, PlayerState b) Playing(int durationTicks = 6000, SessionOptions? options = null, int seed = 42)
    {
        var s = CoreKit.NewSession(options: options ?? CoreKit.Options(durationTicks), seed: seed);
        var a = s.Join("A");
        var b = s.Join("B");
        s.AddBot();
        s.Start();
        Assert.True(s.ForceStart());
        s.RunUntil(x => x.Phase == Phase.Playing);
        return (s, a, b);
    }

    private static long SimTick(Session s) => s.CurrentFrame()!.Value.Tick;

    private static void Ticks(Session s, int n) { for (int i = 0; i < n; i++) s.Tick(); }

    [Fact]
    public void Settings_during_play_freezes_the_sim_and_closing_resumes_after_the_countdown()
    {
        var (s, a, _) = Playing();
        Ticks(s, 30);
        long before = SimTick(s);
        s.SetInSettings(a.Id, true);
        var r = Assert.Single(s.PauseReasons());
        Assert.Equal(PauseReason.PhoneSettings, r.Reason);
        Assert.Equal(a.Id, r.PlayerId);
        Assert.Equal(60, r.SecondsLeft);
        Assert.False(r.CanSkip);
        Ticks(s, 10 * Hz);
        Assert.Equal(before, SimTick(s));            // not one sim tick while the sheet is open
        Assert.Equal(50, s.PauseReasons().Single().SecondsLeft);
        Assert.Contains(s.DrainEvents(), e => e.Name == "settingsOpened");

        s.SetInSettings(a.Id, false);
        Assert.False(s.Paused);
        s.Tick();
        Assert.Equal(3.0, s.GetView().ResumeIn!.Value, 1);
        Ticks(s, 3 * Hz - 1);
        Assert.Equal(before, SimTick(s));            // the 3-2-1 is frozen too
        Assert.False(s.Frozen);
        s.Tick();
        Assert.Equal(before + 1, SimTick(s));
    }

    [Fact]
    public void A_settings_pause_does_not_change_the_outcome()
    {
        // The pause only stops the clock: the same seed plays the same round with or without one.
        var (plain, _, _) = Playing(durationTicks: 900);
        var (paused, pa, _) = Playing(durationTicks: 900);
        Ticks(paused, 200); Ticks(plain, 200);
        paused.SetInSettings(pa.Id, true);
        Ticks(paused, 20 * Hz);
        paused.SetInSettings(pa.Id, false);
        plain.RunUntil(x => x.Phase == Phase.RoundResults);
        paused.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.Equal(plain.State.Rounds.Single().Placements, paused.State.Rounds.Single().Placements);
        Assert.Equal(plain.State.PlayTicks, paused.State.PlayTicks);
    }

    [Fact]
    public void Settings_outside_a_running_minigame_never_pause()
    {
        var s = CoreKit.NewSession(options: CoreKit.Options(300));
        var a = s.Join("A");
        s.Join("B");
        s.SetInSettings(a.Id, true);
        s.Tick();
        Assert.False(s.Paused);                       // lobby
        s.SetInSettings(a.Id, false);
        s.Start();
        s.SetInSettings(a.Id, true);
        Ticks(s, 5);
        Assert.False(s.Paused);                       // practice is a sandbox
        Assert.Equal(Phase.Practice, s.Phase);
        s.SetInSettings(a.Id, false);
        Assert.True(s.ForceStart());
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        s.SetInSettings(a.Id, true);
        s.Tick();
        Assert.False(s.Paused);                       // results
    }

    [Fact]
    public void Sheet_opened_in_practice_holds_the_start_countdown()
    {
        var s = CoreKit.NewSession(options: CoreKit.Options(300));
        var a = s.Join("A");
        s.Join("B");
        s.Start();
        s.SetInSettings(a.Id, true);
        Assert.True(s.ForceStart());
        Assert.Equal(Phase.Countdown, s.Phase);
        Assert.Equal(PauseReason.PhoneSettings, s.PauseReasons().Single().Reason);
        Ticks(s, 5 * Hz);
        Assert.Equal(Phase.Countdown, s.Phase);
        s.SetInSettings(a.Id, false);
        s.RunUntil(x => x.Phase == Phase.Playing, 2 * Hz);
    }

    [Fact]
    public void Several_players_in_settings_resume_only_when_all_have_closed()
    {
        var (s, a, b) = Playing();
        long t0 = SimTick(s);
        s.SetInSettings(a.Id, true);
        Ticks(s, Hz);
        s.SetInSettings(b.Id, true);
        Assert.Equal(2, s.PauseReasons().Count);
        s.SetInSettings(a.Id, false);
        Ticks(s, 5 * Hz);
        Assert.True(s.Paused);
        Assert.Equal(b.Id, s.PauseReasons().Single().PlayerId);
        s.SetInSettings(b.Id, false);
        Ticks(s, 3 * Hz + 1);
        Assert.False(s.Frozen);
        Assert.Equal(t0 + 1, SimTick(s));
    }

    [Fact]
    public void A_sheet_left_open_times_out_and_the_round_budget_limits_reopening()
    {
        var (s, a, _) = Playing(durationTicks: 100_000);
        s.SetInSettings(a.Id, true);
        Ticks(s, 60 * Hz - 1);
        Assert.True(s.Paused);
        Assert.Equal(1, s.PauseReasons().Single().SecondsLeft);
        s.DrainEvents();
        s.Tick();
        Assert.False(s.Paused);                       // auto-resume after 60 s; the sheet itself stays open
        Assert.True(s.State.Players.Single(p => p.Id == a.Id).InSettings);
        Assert.Contains(s.DrainEvents(), e => e.Name == "settingsTimeout");
        Ticks(s, 3 * Hz + 10);
        Assert.False(s.Frozen);

        // reopening pauses again, for what is left of the 120 s round budget (60 s)
        s.SetInSettings(a.Id, false);
        s.SetInSettings(a.Id, true);
        Assert.Equal(60, s.PauseReasons().Single().SecondsLeft);
        Ticks(s, 30 * Hz);
        s.SetInSettings(a.Id, false);
        Ticks(s, 3 * Hz + 1);
        s.SetInSettings(a.Id, true);
        Assert.Equal(30, s.PauseReasons().Single().SecondsLeft);
        Ticks(s, 30 * Hz);
        Assert.False(s.Paused);
        s.SetInSettings(a.Id, false);
        s.SetInSettings(a.Id, true);
        Assert.False(s.Paused);                       // budget spent: the sheet opens, the game goes on
        Assert.Contains(s.DrainEvents(), e => e.Name == "settingsOpened");
    }

    [Fact]
    public void Others_can_skip_the_wait_after_a_while_and_the_host_at_once()
    {
        var (s, a, b) = Playing();
        s.SetInSettings(a.Id, true);
        Ticks(s, 10 * Hz);
        Assert.False(s.PauseReasons().Single().CanSkip);
        Assert.False(s.SkipSettingsWait(b.Id));       // too early
        Assert.False(s.SkipSettingsWait(a.Id));       // never the one in settings
        Ticks(s, 5 * Hz);
        Assert.True(s.PauseReasons().Single().CanSkip);
        s.DrainEvents();
        Assert.True(s.SkipSettingsWait(b.Id));
        Assert.False(s.Paused);
        Assert.Contains(s.DrainEvents(), e => e.Name == "settingsSkipped");

        // the host resumes at once (no waiting time), and a new opening pauses again
        s.SetInSettings(a.Id, false);
        Ticks(s, 3 * Hz + 1);
        s.SetInSettings(a.Id, true);
        Assert.True(s.Paused);
        s.Resume();
        Assert.False(s.Paused);
    }

    [Fact]
    public void A_disconnect_mid_pause_is_handled_as_a_disconnect()
    {
        var (s, a, _) = Playing();
        long t0 = SimTick(s);
        s.SetInSettings(a.Id, true);
        Ticks(s, Hz);
        s.SetConnected(a.Id, false);
        Assert.Equal(PauseReason.PhoneDisconnected, s.PauseReasons().Single().Reason);
        Assert.False(s.State.Players.Single(p => p.Id == a.Id).InSettings);
        Ticks(s, 120 * Hz);                           // no settings timeout: the disconnect rules apply
        Assert.True(s.Paused);
        s.Hello("key-A");
        Assert.False(s.Paused);
        Ticks(s, 3 * Hz + 1);
        Assert.Equal(t0 + 1, SimTick(s));
    }

    [Fact]
    public void Bots_and_players_sitting_out_never_pause()
    {
        var (s, _, _) = Playing();
        var bot = s.State.Players.First(p => p.IsBot);
        s.SetInSettings(bot.Id, true);
        Assert.False(s.Paused);
        var late = s.Join("Late");                    // waits for the next minigame
        s.SetInSettings(late.Id, true);
        Assert.False(s.Paused);
    }
}
