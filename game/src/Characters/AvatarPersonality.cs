using System.Collections.Generic;
using E = PartyElephant.Game.Characters.Expression;
using G = PartyElephant.Game.Characters.Gesture;
using M = PartyElephant.Game.Characters.Emote;

namespace PartyElephant.Game.Characters;

/// <summary>One reaction: a face, a body clip (null = leave the body alone), whether the clip loops or plays once and
/// returns to <paramref name="After"/>, how long the face holds (0 = lasting) and an emote sticker to pop instead of
/// the expression's own (null = the expression's).</summary>
internal sealed record Choice(E Face, G? Body, bool Loop = true, G? After = null, float Hold = 0, M? Pop = null);

/// <summary>
/// Per-style personalities of the avatars (docs/DESIGN.md §7): for every <see cref="Situation"/> each style has its
/// own small set of expression + gesture choices, built from the shared clips and faces.
/// <list type="bullet">
/// <item><b>cute</b>: sweet and bouncy: cheers, claps, bows, hands on cheeks; cries and pouts when it goes wrong.</item>
/// <item><b>cool</b>: composed and confident: fist pumps, points, thinks, looks away; smug or focused rather than
/// big cheers; slumps instead of crying.</item>
/// <item><b>evil</b>: mischievous and theatrical: rubs hands, sneaks, taunts, villain laughs; seethes (anger, steam)
/// when losing, gloats when winning.</item>
/// </list>
/// Situations that are mostly gameplay signals (playing, effort, hit, stun) stay alike across styles so a 36-player
/// scene still reads at a glance. Each avatar picks among its style's variants, so a crowd of one style does not move
/// in sync.
/// </summary>
internal static class AvatarPersonality
{
    private static readonly Dictionary<Situation, Choice[]> Shared = new()
    {
        [Situation.Waiting] = [new(E.Neutral, G.Idle)],
        [Situation.PlayingHard] = [new(E.Effort, null, Hold: 1.2f)],
        [Situation.Stunned] = [new(E.Dizzy, G.DizzyWobble)],
    };

    private static readonly Dictionary<Situation, Choice[]> Cute = new()
    {
        [Situation.LobbyJoin] = [new(E.Happy, G.Wave, false, G.Idle, 2.6f), new(E.Cheering, G.Wave, false, G.Idle, 2.2f), new(E.LoveStruck, G.Love, false, G.Idle, 2.2f)],
        [Situation.Ready] = [new(E.Cheering, G.Cheer, false, G.Idle, 2.0f), new(E.Happy, G.Clap, false, G.Idle, 1.8f)],
        [Situation.Waiting] = [new(E.Neutral, G.Idle), new(E.Happy, G.Idle)],
        [Situation.Paused] = [new(E.Sleepy, G.Sleepy), new(E.Sleepy, G.Idle), new(E.Neutral, G.IdleLook)],
        [Situation.Countdown] = [new(E.Happy, G.Cheer, false, G.Idle), new(E.Nervous, G.Fidget), new(E.Happy, G.Clap, false, G.Idle)],
        [Situation.Playing] = [new(E.Focused, null)],
        [Situation.Hit] = [new(E.Surprised, G.Hit, false, Hold: 0.9f), new(E.Crying, G.Hit, false, Hold: 1.0f)],
        [Situation.Fall] = [new(E.Surprised, G.Fall), new(E.Crying, G.Fall)],
        [Situation.Eliminated] = [new(E.Crying, G.Cry), new(E.Disappointed, G.Slump, false, G.Lose), new(E.Pouty, G.Pout, Pop: M.Tear)],
        [Situation.RoundWin] = [new(E.Cheering, G.Cheer), new(E.Cheering, G.VictoryDance), new(E.Laughing, G.Clap, Pop: M.Heart)],
        [Situation.RoundGood] = [new(E.Happy, G.Clap), new(E.Happy, G.Cheer, false, G.Idle)],
        [Situation.RoundBad] = [new(E.Crying, G.Cry), new(E.Pouty, G.Pout, Pop: M.Tear)],
        [Situation.RankUp] = [new(E.Cheering, G.Cheer, false, G.Idle, 2.4f), new(E.Happy, G.Clap, false, G.Idle, 2.4f, M.Star), new(E.LoveStruck, G.Love, false, G.Idle, 2.4f)],
        [Situation.RankSame] = [new(E.Happy, G.Clap, false, G.Idle), new(E.Neutral, G.IdleLook, false, G.Idle)],
        [Situation.RankDown] = [new(E.Crying, G.Cry, false, G.Lose), new(E.Surprised, G.ShockJump, false, G.Lose, 1.0f, M.Tear)],
        [Situation.PodiumFirst] = [new(E.Cheering, G.VictoryDance), new(E.Cheering, G.Cheer), new(E.LoveStruck, G.Love)],
        [Situation.PodiumRunnerUp] = [new(E.Happy, G.Bow, false, G.Wave), new(E.Happy, G.Clap, Pop: M.Heart)],
        [Situation.PodiumOther] = [new(E.Happy, G.Clap), new(E.Cheering, G.Clap), new(E.Happy, G.Cheer)],
        [Situation.PodiumLast] = [new(E.Crying, G.Cry), new(E.Crying, G.HeadInHands)],
        [Situation.WeMyTurn] = [new(E.Cheering, G.Cheer, false, G.Idle, 2.4f), new(E.Happy, G.Clap, false, G.Idle, 2.4f)],
        [Situation.WeStealing] = [new(E.Nervous, G.Sneak), new(E.Happy, G.Sneak, Pop: M.Note)],
        [Situation.WeRobbed] = [new(E.Crying, G.Cry), new(E.Pouty, G.Pout, Pop: M.Tear)],
        [Situation.WeUnwrap] = [new(E.LoveStruck, G.Love), new(E.Cheering, G.Cheer)],
        [Situation.WeJumpInCountdown] = [new(E.Nervous, G.Fidget), new(E.Nervous, G.Think)],
        [Situation.WeWatching] = [new(E.Neutral, G.Idle), new(E.Happy, G.IdleLook, false, G.Idle, 3f)],
        [Situation.Taunt] = [new(E.Laughing, G.Point, false, G.Clap), new(E.Happy, G.Taunt)],
        [Situation.Thinking] = [new(E.Focused, G.Think), new(E.Nervous, G.Think)],
        [Situation.Applaud] = [new(E.Happy, G.Clap), new(E.Cheering, G.Clap)],
        [Situation.Bow] = [new(E.Happy, G.Bow, false, G.Idle, 1.6f)],
    };

    private static readonly Dictionary<Situation, Choice[]> Cool = new()
    {
        [Situation.LobbyJoin] = [new(E.Smug, G.Wave, false, G.Idle, 2.4f), new(E.Happy, G.Point, false, G.Idle, 2.0f)],
        [Situation.Ready] = [new(E.Focused, G.FistPump, false, G.Idle, 2.0f), new(E.Smug, G.Point, false, G.Idle, 1.6f)],
        [Situation.Paused] = [new(E.Neutral, G.IdleLook), new(E.Sleepy, G.Idle), new(E.Neutral, G.Think)],
        [Situation.Countdown] = [new(E.Focused, G.Idle), new(E.Smug, G.IdleLook, false, G.Idle), new(E.Focused, G.Point, false, G.Idle)],
        [Situation.Playing] = [new(E.Focused, null)],
        [Situation.Hit] = [new(E.Surprised, G.Hit, false, Hold: 0.9f), new(E.Dizzy, G.Hit, false, Hold: 1.2f)],
        [Situation.Fall] = [new(E.Surprised, G.Fall), new(E.Nervous, G.Fall)],
        [Situation.Eliminated] = [new(E.Disappointed, G.Slump, false, G.Lose), new(E.Disappointed, G.IdleLook, false, G.Lose), new(E.Disappointed, G.HeadInHands)],
        [Situation.RoundWin] = [new(E.Smug, G.FistPump, false, G.Win, Pop: M.Star), new(E.Smug, G.Point, false, G.Win, Pop: M.Star), new(E.Cheering, G.Win)],
        [Situation.RoundGood] = [new(E.Smug, G.FistPump, false, G.Idle), new(E.Happy, G.Point, false, G.Idle)],
        [Situation.RoundBad] = [new(E.Disappointed, G.Slump, false, G.Lose), new(E.Disappointed, G.IdleLook, false, G.Lose)],
        [Situation.RankUp] = [new(E.Smug, G.FistPump, false, G.Idle, 2.4f, M.Star), new(E.Smug, G.Point, false, G.Idle, 2.4f)],
        [Situation.RankSame] = [new(E.Neutral, G.IdleLook, false, G.Idle), new(E.Focused, G.Think, false, G.Idle)],
        [Situation.RankDown] = [new(E.Disappointed, G.Slump, false, G.Lose), new(E.Disappointed, G.IdleLook, false, G.Lose)],
        [Situation.PodiumFirst] = [new(E.Smug, G.Win, Pop: M.Star), new(E.Cheering, G.FistPump, false, G.Win), new(E.Smug, G.Point, false, G.Win)],
        [Situation.PodiumRunnerUp] = [new(E.Neutral, G.Bow, false, G.Wave), new(E.Smug, G.Clap)],
        [Situation.PodiumOther] = [new(E.Neutral, G.Clap), new(E.Happy, G.Clap), new(E.Neutral, G.IdleLook, false, G.Clap)],
        [Situation.PodiumLast] = [new(E.Disappointed, G.HeadInHands), new(E.Disappointed, G.Slump, false, G.Lose)],
        [Situation.WeMyTurn] = [new(E.Focused, G.FistPump, false, G.Idle, 2.4f), new(E.Smug, G.Point, false, G.Idle, 2.4f)],
        [Situation.WeStealing] = [new(E.Smug, G.Point, false, G.Idle), new(E.Smug, G.Sneak)],
        [Situation.WeRobbed] = [new(E.Disappointed, G.Slump, false, G.Lose), new(E.Surprised, G.ShockJump, false, G.Idle, 1.0f, M.Dots)],
        [Situation.WeUnwrap] = [new(E.Smug, G.FistPump, false, G.Idle, Pop: M.Star), new(E.Happy, G.Think, false, G.Idle)],
        [Situation.WeJumpInCountdown] = [new(E.Focused, G.Think), new(E.Smug, G.Idle)],
        [Situation.WeWatching] = [new(E.Neutral, G.Idle), new(E.Neutral, G.IdleLook, false, G.Idle, 3f)],
        [Situation.Taunt] = [new(E.Smug, G.Point, false, G.Idle), new(E.Smug, G.Taunt)],
        [Situation.Thinking] = [new(E.Focused, G.Think)],
        [Situation.Applaud] = [new(E.Neutral, G.Clap), new(E.Smug, G.Clap)],
        [Situation.Bow] = [new(E.Neutral, G.Bow, false, G.Idle, 1.6f)],
    };

    private static readonly Dictionary<Situation, Choice[]> Evil = new()
    {
        [Situation.LobbyJoin] = [new(E.Smug, G.RubHands, false, G.Idle, 2.4f), new(E.Laughing, G.Wave, false, G.Idle, 2.2f)],
        [Situation.Ready] = [new(E.Smug, G.RubHands, false, G.Idle, 2.0f), new(E.Laughing, G.FistPump, false, G.Idle, 1.6f)],
        [Situation.Waiting] = [new(E.Neutral, G.Idle), new(E.Smug, G.Idle)],
        [Situation.Paused] = [new(E.Sleepy, G.Sleepy), new(E.Neutral, G.IdleLook), new(E.Smug, G.RubHands, false, G.Idle)],
        [Situation.Countdown] = [new(E.Smug, G.RubHands), new(E.Focused, G.Idle), new(E.Laughing, G.RubHands, false, G.Idle)],
        [Situation.Playing] = [new(E.Focused, null), new(E.Smug, null)],
        [Situation.Hit] = [new(E.Pouty, G.Hit, false, Hold: 0.9f), new(E.Dizzy, G.Hit, false, Hold: 1.2f)],
        [Situation.Fall] = [new(E.Surprised, G.Fall), new(E.Pouty, G.Fall)],
        [Situation.Eliminated] = [new(E.Pouty, G.Pout, Pop: M.Steam), new(E.Pouty, G.ShockJump, false, G.Pout), new(E.Disappointed, G.Slump, false, G.Lose)],
        [Situation.RoundWin] = [new(E.Laughing, G.Taunt), new(E.Smug, G.RubHands), new(E.Laughing, G.VictoryDance)],
        [Situation.RoundGood] = [new(E.Smug, G.RubHands), new(E.Laughing, G.Taunt, false, G.Idle)],
        [Situation.RoundBad] = [new(E.Pouty, G.Pout, Pop: M.Steam), new(E.Pouty, G.ShockJump, false, G.Pout)],
        [Situation.RankUp] = [new(E.Laughing, G.RubHands, false, G.Idle, 2.4f), new(E.Smug, G.Taunt, false, G.Idle, 2.4f)],
        [Situation.RankSame] = [new(E.Smug, G.RubHands, false, G.Idle), new(E.Neutral, G.IdleLook, false, G.Idle)],
        [Situation.RankDown] = [new(E.Pouty, G.ShockJump, false, G.Pout), new(E.Pouty, G.Pout, Pop: M.Steam)],
        [Situation.PodiumFirst] = [new(E.Laughing, G.Taunt), new(E.Laughing, G.VictoryDance), new(E.Smug, G.RubHands)],
        [Situation.PodiumRunnerUp] = [new(E.Pouty, G.Pout), new(E.Smug, G.RubHands)],
        [Situation.PodiumOther] = [new(E.Pouty, G.Pout), new(E.Smug, G.Clap), new(E.Smug, G.RubHands)],
        [Situation.PodiumLast] = [new(E.Pouty, G.ShockJump, false, G.Pout, Pop: M.Steam), new(E.Disappointed, G.HeadInHands)],
        [Situation.WeMyTurn] = [new(E.Smug, G.RubHands, false, G.Idle, 2.4f), new(E.Laughing, G.Taunt, false, G.Idle, 2.4f)],
        [Situation.WeStealing] = [new(E.Smug, G.RubHands), new(E.Laughing, G.Sneak), new(E.Laughing, G.Taunt)],
        [Situation.WeRobbed] = [new(E.Pouty, G.ShockJump, false, G.Pout), new(E.Pouty, G.Pout, Pop: M.Steam)],
        [Situation.WeUnwrap] = [new(E.Laughing, G.RubHands), new(E.Smug, G.Taunt)],
        [Situation.WeJumpInCountdown] = [new(E.Smug, G.RubHands), new(E.Focused, G.Sneak)],
        [Situation.WeWatching] = [new(E.Neutral, G.Idle), new(E.Smug, G.RubHands, false, G.Idle, 3f)],
        [Situation.Taunt] = [new(E.Smug, G.Taunt), new(E.Laughing, G.Point, false, G.Taunt)],
        [Situation.Thinking] = [new(E.Smug, G.Think), new(E.Focused, G.RubHands)],
        [Situation.Applaud] = [new(E.Smug, G.Clap)],
        [Situation.Bow] = [new(E.Smug, G.Bow, false, G.Idle, 1.6f)],
    };

    // the idle loop's occasional one-shot (AvatarActor.IdleVariety)
    private static readonly G[][] Idles =
    [
        [G.IdleLook, G.IdleLook, G.IdleStretch],        // cute
        [G.IdleLook, G.IdleLook, G.Think],               // cool
        [G.IdleLook, G.RubHands, G.IdleStretch],        // evil
    ];

    /// <summary>The variants of a situation for a style (empty when the situation has none).</summary>
    public static Choice[] For(AvatarStyle style, Situation s)
    {
        var own = style switch { AvatarStyle.Cool => Cool, AvatarStyle.Evil => Evil, _ => Cute };
        return own.TryGetValue(s, out var c) || Shared.TryGetValue(s, out c) ? c : [];
    }

    /// <summary>The idle one-shots of a style.</summary>
    public static G[] IdleGestures(AvatarStyle style) => Idles[(int)style];
}
