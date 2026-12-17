namespace PartyElephant.Core;

/// <summary>Session phases (PLAN §3). Serialized camelCase: "lobby", "practice", …. <see cref="Pick"/> ("pick") comes before the practice of a kart
/// game (Jingle Rally, Jingle Pop): every player picks a kart colour and a talent on the phone (appended last so saved numbers keep their meaning).</summary>
public enum Phase { Lobby, Practice, Countdown, Playing, RoundResults, Podium, WhiteElephant, Finished, Pick }

/// <summary>Why the game is paused. Several can be active at once.</summary>
public enum PauseReason
{
    /// <summary>An active player's phone connection dropped.</summary>
    PhoneDisconnected,
    /// <summary>An active player's page lost visibility / focus.</summary>
    PhoneHidden,
    /// <summary>The Godot window lost focus (Alt-Tab, Win key).</summary>
    HostUnfocused,
    /// <summary>The host paused (also used while the host settings menu is open).</summary>
    Manual,
    /// <summary>An active player opened the settings sheet on their phone during the minigame (countdown or play).
    /// Ends when they close it, after <see cref="SessionOptions.SettingsPauseSeconds"/>, or when the wait is skipped.</summary>
    PhoneSettings,
    /// <summary>During a pause of a Jingle Rally or Jingle Pop round, the player changed Graphics or Resolution on their
    /// phone and has not pressed Ready yet. Ends with their Ready, their disconnect, or
    /// <see cref="SessionOptions.GraphicsAdjustSeconds"/> after the first graphics change of this pause (for everyone).</summary>
    GraphicsAdjust,
}

/// <summary>What happens when the optional time limit passes during a minigame.</summary>
public enum TimeLimitMode
{
    /// <summary>The minigame in progress is aborted (not scored) and the game goes to the podium.</summary>
    Abort,
    /// <summary>The minigame in progress plays to its end, then the game goes to the podium.</summary>
    Finish,
}

/// <summary>How the white elephant steal limit counts.</summary>
public enum StealLimitScope
{
    /// <summary>Each player can be robbed at most N times; after that, the gift they hold is locked.</summary>
    PerOwner,
    /// <summary>Each gift can be stolen at most N times; after that it is locked.</summary>
    PerGift,
}

/// <summary>State of the white elephant turn.</summary>
public enum WeTurnState
{
    /// <summary>Current player chooses: unwrap or steal.</summary>
    Choosing,
    /// <summary>Current player chose unwrap; waiting for any phone to send the gift photo.</summary>
    AwaitingPhoto,
    /// <summary>Jump-in countdown before the next player in rank order starts (no current player yet).</summary>
    JumpWindow,
    /// <summary>Santa's Bonus Sack draw reveal: the weighted-draw winner is shown, then unwraps the bonus gift.</summary>
    BonusDraw,
    /// <summary>Exchange complete.</summary>
    Done,
}

/// <summary>Reasons a phone request is rejected (PROTOCOL §2.2 `reject`).</summary>
public enum RejectReason { NameTaken, AvatarTaken, Kicked, Full, Locked, Invalid, NameTooLong }

/// <summary>Jingle Rally's light (host setting <c>rallyTimeOfDay</c>): a race in daylight, a sunset run (the light follows the race: afternoon,
/// golden hour, the final lap at night) or a night race. Random (the default) picks one of the three with equal odds from the race seed.</summary>
public enum RallyTimeOfDay { Random, Day, Sunset, Night }

/// <summary>What the floating player labels above avatars and karts in the minigames show (host setting <c>labelStyle</c>).
/// Lists, the minimap, podiums, the lobby and every other badge keep their name-tag badges either way.</summary>
public enum LabelStyle
{
    /// <summary>The name alone in its slot-colour pill, always in full: overlapping labels overlap (nearest on top), none folds to a badge.</summary>
    Name,
    /// <summary>The slot-shape badge with the player's name tag, plus the name; overlapping labels fold to the badge alone.</summary>
    Badge,
}
