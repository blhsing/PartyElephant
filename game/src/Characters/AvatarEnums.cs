namespace PartyElephant.Game.Characters;

// Owner: art direction (avatar expressions). Public API of the shared avatar component: docs/ARCHITECTURE.md §6.
// Values are only ever appended, never renamed or reordered.

/// <summary>Facial expressions (docs/PLAN.md §4). Each one swaps eyes, brows, mouth and a face overlay; some also pop
/// an emote sticker above the head.</summary>
public enum Expression
{
    Neutral, Happy, Cheering, Laughing, Effort, Focused, Surprised, Nervous, Disappointed, Crying, Pouty, Smug, Dizzy,
    Sleepy, LoveStruck,
}

/// <summary>Body clips on the shared skeleton (anim_lib.glb). The first ten are also inside every avatar .glb.</summary>
public enum Gesture
{
    // base / locomotion
    Idle, Run, Jump, Fall, Hit, Glide, Hold, Win, Lose, Wave,
    // gestures
    Cheer, Clap, FistPump, VictoryDance, Bow, Slump, HeadInHands, EffortLean, Fidget, ShockJump, Sneak, RubHands, Pout,
    DizzyWobble, Think, Point, Taunt, IdleLook, IdleStretch, Sleepy, Love, Cry,
}

/// <summary>Emote stickers shown above the head (billboards; also usable in 2D through AvatarFaces.EmoteTexture).</summary>
public enum Emote
{
    Anger, Sweat, Sparkle, Heart, Zzz, Exclaim, Question, Dizzy, Note, Tear, Bulb, Gloom, Fire, Star, Dots, Steam,
}

/// <summary>An avatar's personality, from its id (<c>f-cute-01</c>, <c>m-evil-12</c>): each style reacts with its own
/// set of expressions, gestures and emotes (AvatarPersonality, docs/DESIGN.md §7).</summary>
public enum AvatarStyle { Cute, Cool, Evil }

/// <summary>Game situations for <c>AvatarActor.React</c>; each maps to a few expression + gesture choices.</summary>
public enum Situation
{
    /// <summary>Just joined the lobby: waves.</summary>
    LobbyJoin,
    /// <summary>Tapped Ready: fist pump.</summary>
    Ready,
    /// <summary>Lobby / between rounds, nothing happening.</summary>
    Waiting,
    /// <summary>Game paused or long wait: sleepy, idle variants.</summary>
    Paused,
    /// <summary>3-2-1 before a round: focused, bouncing.</summary>
    Countdown,
    /// <summary>Normal play (the minigame drives locomotion clips itself): focused face only.</summary>
    Playing,
    /// <summary>Straining (flip, dash, close call): effort face (+ effort lean when no locomotion clip is running).</summary>
    PlayingHard,
    /// <summary>Got hit / bumped.</summary>
    Hit,
    /// <summary>Falling off / through.</summary>
    Fall,
    /// <summary>Stunned.</summary>
    Stunned,
    /// <summary>Knocked out of the round.</summary>
    Eliminated,
    /// <summary>Won the round.</summary>
    RoundWin,
    /// <summary>Round over, did fine (upper half).</summary>
    RoundGood,
    /// <summary>Round over, did badly.</summary>
    RoundBad,
    /// <summary>Ranking: moved up.</summary>
    RankUp,
    /// <summary>Ranking: unchanged.</summary>
    RankSame,
    /// <summary>Ranking: dropped.</summary>
    RankDown,
    /// <summary>Podium: champion.</summary>
    PodiumFirst,
    /// <summary>Podium: 2nd / 3rd.</summary>
    PodiumRunnerUp,
    /// <summary>Podium: everyone else applauding.</summary>
    PodiumOther,
    /// <summary>Podium: last place (comic crying).</summary>
    PodiumLast,
    /// <summary>White elephant: it is this player's turn.</summary>
    WeMyTurn,
    /// <summary>White elephant: this player is stealing a gift.</summary>
    WeStealing,
    /// <summary>White elephant: this player's gift was just stolen.</summary>
    WeRobbed,
    /// <summary>White elephant: unwrapped a gift.</summary>
    WeUnwrap,
    /// <summary>White elephant: jump-in countdown is running and this player may jump in.</summary>
    WeJumpInCountdown,
    /// <summary>White elephant: watching someone else's turn.</summary>
    WeWatching,
    /// <summary>Teasing another player (winner over loser, thief over victim).</summary>
    Taunt,
    /// <summary>Choosing something (avatar picker, gift choice).</summary>
    Thinking,
    /// <summary>Applauding someone else.</summary>
    Applaud,
    /// <summary>Thanking / greeting politely.</summary>
    Bow,
}
