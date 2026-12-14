using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// Keys the <see cref="ScreenRouter"/> asks the <see cref="ScreenRegistry"/> for. Phase keys equal the camelCase
/// phase names of the protocol. Designers may register any other key and open it with
/// <c>ScreenRouter.Instance.PushOverlay(key)</c>.
/// </summary>
public static class ScreenKeys
{
    // ---- phase screens (one at a time, layer "phase") ----
    public const string Lobby = "lobby";
    /// <summary>Kart pick before a kart game's practice (colour and talent per player; no minigame runs, the screen is opaque).</summary>
    public const string Pick = "pick";
    /// <summary>Practice overlay (rules, controls, ready list) drawn over the running practice minigame.</summary>
    public const string Practice = "practice";
    /// <summary>3-2-1 overlay over the minigame.</summary>
    public const string Countdown = "countdown";
    /// <summary>In-game HUD over the minigame (round, time…).</summary>
    public const string Playing = "playing";
    public const string RoundResults = "roundResults";
    public const string Podium = "podium";
    public const string WhiteElephant = "whiteElephant";
    public const string Finished = "finished";

    // ---- system screens (instead of a phase screen) ----
    /// <summary>Shown until the first SessionView arrives (server starting / reconnecting).</summary>
    public const string Connecting = "connecting";
    /// <summary>Shown when the server could not start or stopped (ServerProcess.Error, Retry/Quit).</summary>
    public const string ServerError = "serverError";

    // ---- overlays (layer "overlay", above the phase screen) ----
    /// <summary>Shown while SessionView.Paused or ResumeIn &gt; 0 (reasons, kick, resume countdown).</summary>
    public const string Pause = "pause";
    /// <summary>Esc menu: pause, kick, settings, save/load, history, network, retake, quit.</summary>
    public const string HostMenu = "hostMenu";

    // ---- always-on (layer "system", created once, never removed) ----
    /// <summary>Toasts / announcements (settings changed, players joining, <see cref="Notify"/> messages).</summary>
    public const string Announcer = "announcer";

    public static string ForPhase(Phase p) => p switch
    {
        Phase.Lobby => Lobby,
        Phase.Pick => Pick,
        Phase.Practice => Practice,
        Phase.Countdown => Countdown,
        Phase.Playing => Playing,
        Phase.RoundResults => RoundResults,
        Phase.Podium => Podium,
        Phase.WhiteElephant => WhiteElephant,
        Phase.Finished => Finished,
        _ => Lobby,
    };
}
