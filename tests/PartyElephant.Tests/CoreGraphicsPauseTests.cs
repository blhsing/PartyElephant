using PartyElephant.Core;

namespace PartyElephant.Tests;

/// <summary>Graphics adjustments during a pause of a kart game (PauseReason.GraphicsAdjust): an adjusting player holds
/// the game until Ready, at most 60 s from the first change of the pause.</summary>
public class CoreGraphicsPauseTests
{
    private const int Hz = SessionOptions.TickRate;

    private static (Session s, PlayerState a, PlayerState b, PlayerState bot) Playing(string game = "rally")
    {
        var opt = CoreKit.Options(durationTicks: 100_000) with { KnownMinigames = () => ["rally", "pop", "g1"] };
        var s = CoreKit.NewSession(options: opt, settings: CoreKit.Settings(2, game));
        var a = s.Join("A");
        var b = s.Join("B");
        var bot = s.AddBot()!;
        s.Start();
        Assert.True(s.ForceStart());
        s.RunUntil(x => x.Phase == Phase.Playing);
        return (s, a, b, bot);
    }

    private static void Ticks(Session s, int n) { for (int i = 0; i < n; i++) s.Tick(); }
    private static long SimTick(Session s) => s.CurrentFrame()!.Value.Tick;
    private static List<PauseInfo> Gfx(Session s) => s.PauseReasons().Where(r => r.Reason == PauseReason.GraphicsAdjust).ToList();

    [Fact]
    public void Adjusting_during_a_pause_holds_the_game_until_ready()
    {
        var (s, a, _, _) = Playing();
        s.Pause();
        s.Tick();
        Assert.True(s.AdjustGraphics(a.Id));
        var r = Assert.Single(Gfx(s));
        Assert.Equal(a.Id, r.PlayerId);
        Assert.Equal(60, r.SecondsLeft);

        s.Resume();                                   // the host's resume ends the manual pause, not the adjustment
        Ticks(s, 5 * Hz);
        Assert.True(s.Paused);
        Assert.Equal(55, Assert.Single(s.PauseReasons()).SecondsLeft);
        long frozen = SimTick(s);

        Assert.True(s.GraphicsReady(a.Id));
        Assert.False(s.Paused);
        Ticks(s, 3 * Hz + 1);                         // the usual 3-2-1, then play
        Assert.Equal(frozen + 1, SimTick(s));
        var names = s.DrainEvents().Select(e => e.Name).ToList();
        Assert.Contains("gfxAdjusting", names);
        Assert.Contains("gfxReady", names);
    }

    [Fact]
    public void The_game_waits_for_every_adjusting_player_and_every_other_reason()
    {
        var (s, a, b, _) = Playing("pop");
        s.Pause();
        s.Tick();
        Assert.True(s.AdjustGraphics(a.Id));
        Ticks(s, 2 * Hz);
        Assert.True(s.AdjustGraphics(b.Id));
        Assert.Equal(2, Gfx(s).Count);
        Assert.All(Gfx(s), r => Assert.Equal(58, r.SecondsLeft)); // one clock for the pause, from the first change

        s.GraphicsReady(a.Id);
        Assert.Equal(b.Id, Assert.Single(Gfx(s)).PlayerId);
        s.GraphicsReady(b.Id);
        Assert.Empty(Gfx(s));
        Ticks(s, Hz);
        Assert.True(s.Paused);                        // still the host's pause
        Assert.Equal(PauseReason.Manual, Assert.Single(s.PauseReasons()).Reason);
        s.Resume();
        Assert.False(s.Paused);
    }

    [Fact]
    public void After_sixty_seconds_every_graphics_hold_drops()
    {
        var (s, a, b, _) = Playing();
        s.Pause();
        s.Tick();
        s.AdjustGraphics(a.Id);
        Ticks(s, 30 * Hz);
        s.AdjustGraphics(b.Id);
        s.Resume();
        Ticks(s, 30 * Hz - 2);
        Assert.Equal(2, Gfx(s).Count);
        Ticks(s, 2);
        Assert.Empty(Gfx(s));
        Assert.False(s.Paused);
        Assert.False(a.GfxAdjusting);
        Assert.Contains(s.DrainEvents(), e => e.Name == "gfxTimeout");
    }

    [Fact]
    public void The_minute_is_per_pause_and_a_spent_minute_holds_nothing_more()
    {
        var (s, a, b, _) = Playing();
        s.Pause();
        s.Tick();
        s.AdjustGraphics(a.Id);
        Ticks(s, 60 * Hz + 1);
        Assert.Empty(Gfx(s));
        Assert.True(s.Paused);                        // the host's pause stays
        Assert.False(s.AdjustGraphics(b.Id));         // this pause's minute is spent
        Assert.Empty(Gfx(s));

        s.Resume();
        Ticks(s, 4 * Hz);                             // play resumes
        s.Pause();
        s.Tick();
        Assert.True(s.AdjustGraphics(b.Id));          // a new pause, a fresh minute
        Assert.Equal(60, Assert.Single(Gfx(s)).SecondsLeft);
    }

    [Fact]
    public void Disconnecting_drops_the_hold_and_the_disconnect_takes_over()
    {
        var (s, a, _, _) = Playing();
        s.Pause();
        s.Tick();
        s.AdjustGraphics(a.Id);
        s.Resume();
        s.SetConnected(a.Id, false);
        var r = Assert.Single(s.PauseReasons());
        Assert.Equal(PauseReason.PhoneDisconnected, r.Reason);
        Assert.False(a.GfxAdjusting);
        s.SetConnected(a.Id, true);
        Assert.False(s.Paused);                       // back: no graphics hold left
    }

    [Fact]
    public void Outside_a_pause_bots_and_other_games_hold_nothing()
    {
        var (s, a, _, bot) = Playing();
        Assert.False(s.AdjustGraphics(a.Id));         // not paused: the change just applies
        Assert.False(s.Paused);
        s.Pause();
        s.Tick();
        Assert.False(s.AdjustGraphics(bot.Id));       // bots never hold
        Assert.Empty(Gfx(s));
        Assert.False(s.GraphicsReady(a.Id));          // nothing to release

        var (g, ga, _, _) = Playing("g1");            // not a kart game
        g.Pause();
        g.Tick();
        Assert.False(g.AdjustGraphics(ga.Id));
        Assert.Empty(Gfx(g));
    }

    [Fact]
    public void A_settings_pause_turns_into_a_graphics_hold_when_the_player_adjusts()
    {
        var (s, a, _, _) = Playing();
        s.SetInSettings(a.Id, true);
        Assert.Equal(PauseReason.PhoneSettings, Assert.Single(s.PauseReasons()).Reason);
        Ticks(s, 10 * Hz);
        Assert.True(s.AdjustGraphics(a.Id));          // paused by their own sheet: the Ready rule applies
        var r = Assert.Single(s.PauseReasons());
        Assert.Equal(PauseReason.GraphicsAdjust, r.Reason);
        s.SetInSettings(a.Id, false);                 // closing the sheet to look at the game does not resume it
        Ticks(s, Hz);
        Assert.True(s.Paused);
        Assert.Equal(PauseReason.GraphicsAdjust, Assert.Single(s.PauseReasons()).Reason);
        s.GraphicsReady(a.Id);
        Assert.False(s.Paused);
    }

    [Fact]
    public void Ready_from_the_open_sheet_releases_the_sheet_too()
    {
        var (s, a, _, _) = Playing();
        s.SetInSettings(a.Id, true);
        s.AdjustGraphics(a.Id);
        s.GraphicsReady(a.Id);                        // sheet still open
        Assert.False(s.Paused);
    }

    [Fact]
    public void Practice_of_a_kart_game_counts_too()
    {
        var opt = CoreKit.Options(durationTicks: 100_000) with { KnownMinigames = () => ["rally", "pop", "g1"] };
        var s = CoreKit.NewSession(options: opt, settings: CoreKit.Settings(2, "rally"));
        var a = s.Join("A");
        s.Join("B");
        s.Start();
        s.RunUntil(x => x.Phase == Phase.Practice);
        s.Pause();
        s.Tick();
        Assert.True(s.AdjustGraphics(a.Id));
        s.Resume();
        Ticks(s, Hz);
        Assert.Equal(PauseReason.GraphicsAdjust, Assert.Single(s.PauseReasons()).Reason);
        s.GraphicsReady(a.Id);
        Assert.False(s.Paused);
    }
}
