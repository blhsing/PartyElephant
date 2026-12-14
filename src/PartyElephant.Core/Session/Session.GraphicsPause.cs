using PartyElephant.Core.Minigames;

namespace PartyElephant.Core;

/// <summary>
/// Graphics adjustments during a pause of a kart game (PauseReason.GraphicsAdjust).
/// While a Jingle Rally or Jingle Pop round (practice, countdown or run) is paused for any reason, any player may change
/// Graphics or Resolution on their phone. The first change (`gfxAdjust`) makes that player hold the game until they press
/// Ready (`gfxReady`): the game goes on only when every other reason is gone and every adjusting player is ready, or
/// when <see cref="SessionOptions.GraphicsAdjustSeconds"/> have passed since the first graphics change of this pause
/// (then every adjusting hold drops and later changes in the same pause hold nothing). Counted in session ticks, so it
/// is deterministic like the settings pause. Bots never hold; a phone that drops loses its hold (the disconnect reason
/// takes over); outside a pause a graphics change holds nothing.
/// </summary>
public sealed partial class Session
{
    /// <summary>Ticks since the first graphics change of the current pause; -1 = none yet (or the pause ended).</summary>
    private int _gfxTicks = -1;

    private int GfxCapTicks => SessionOptions.Ticks(_opt.GraphicsAdjustSeconds);

    /// <summary>A kart game (Jingle Rally / Jingle Pop) is on: practice, countdown or the run.</summary>
    private bool GfxPausePhase
    {
        get
        {
            var st = State;
            return IsMinigamePhase(st.Phase) && st.RoundIndex >= 0 && st.RoundIndex < st.Order.Count
                && st.Order[st.RoundIndex] is JingleRally.Id or JinglePop.Id;
        }
    }

    /// <summary>The player's graphics adjustment holds the game now (connection and visibility reasons come first).</summary>
    private bool HoldsForGfx(PlayerState p) =>
        p.GfxAdjusting && !p.IsBot && GfxPausePhase && p.Connected && !p.Hidden && !p.PauseWaived && _gfxTicks >= 0 && _gfxTicks < GfxCapTicks;

    /// <summary>Whole seconds until the graphics holds of this pause drop by themselves.</summary>
    private int GfxSecondsLeft() => _gfxTicks < 0 ? 0 : Math.Max(0, (GfxCapTicks - _gfxTicks + SessionOptions.TickRate - 1) / SessionOptions.TickRate);

    /// <summary>
    /// Phone `gfxAdjust`: the player changed Graphics or Resolution. During a pause of a kart game they take part in,
    /// they now hold the game until <see cref="GraphicsReady"/> (or the cap); the first change of the pause starts the
    /// clock. False (nothing held) outside such a pause, for bots, or once this pause's minute is spent.
    /// </summary>
    public bool AdjustGraphics(int playerId)
    {
        var p = Player(playerId);
        if (p is null || p.IsBot || !p.Connected || !GfxPausePhase || !ActivePlayers().Contains(p)) return false;
        if (p.GfxAdjusting && HoldsForGfx(p)) return true;
        if (!Paused) return false;                      // not paused: the change just applies (today's behaviour)
        if (_gfxTicks >= GfxCapTicks) return false;     // this pause's minute for graphics is spent
        if (_gfxTicks < 0) _gfxTicks = 0;
        p.GfxAdjusting = true;
        Emit("gfxAdjusting", new { playerId, secondsLeft = GfxSecondsLeft() });
        return true;
    }

    /// <summary>Phone `gfxReady`: the player is happy with their graphics; their hold ends. An open settings sheet of
    /// theirs no longer holds the game either (Ready means ready). False when they held nothing.</summary>
    public bool GraphicsReady(int playerId)
    {
        var p = Player(playerId);
        if (p is null || !p.GfxAdjusting) return false;
        p.GfxAdjusting = false;
        if (p.InSettings) p.SettingsWaived = true;
        Emit("gfxReady", new { playerId });
        return true;
    }

    /// <summary>Every tick: counts the minute of the current pause, drops all graphics holds when it is up, and resets
    /// when the pause is over (the next pause gets a fresh minute).</summary>
    private void TickGraphicsPause()
    {
        if (_gfxTicks < 0) return;
        if (!GfxPausePhase || !Paused) { EndGraphicsPause(); return; }
        _gfxTicks++;
        int cap = GfxCapTicks;
        if (_gfxTicks == cap)
        {
            var dropped = new List<int>();
            foreach (var p in State.Players.Where(p => p.GfxAdjusting))
            {
                p.GfxAdjusting = false;
                if (p.InSettings) p.SettingsWaived = true; // the minute is up: an open sheet does not hold on either
                dropped.Add(p.Id);
            }
            Emit("gfxTimeout", new { playerIds = dropped });
        }
        else if (_gfxTicks < cap && (cap - _gfxTicks) % SessionOptions.TickRate == 0 && State.Players.Any(p => p.GfxAdjusting)) Touch(); // the seconds shown
    }

    private void EndGraphicsPause()
    {
        _gfxTicks = -1;
        foreach (var p in State.Players) p.GfxAdjusting = false;
    }
}
