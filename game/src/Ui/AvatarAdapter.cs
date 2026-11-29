using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Situations of docs/PLAN.md §4 "Avatar expressions and gestures" that the host screens raise.</summary>
public static class Situation
{
    // the values are the member names of PartyElephant.Game.Characters.Situation, so Enum.Parse maps them 1:1
    public const string Idle = "Idle", Waiting = "Waiting", LobbyJoin = "LobbyJoin", Ready = "Ready",
        RoundWin = "RoundWin", RankUp = "RankUp", RankSame = "RankSame", RankDown = "RankDown",
        PodiumFirst = "PodiumFirst", PodiumSecond = "PodiumRunnerUp", PodiumThird = "PodiumRunnerUp", PodiumCrowd = "PodiumOther",
        PodiumLast = "PodiumLast", WeTurn = "WeMyTurn", WeSteal = "WeStealing", WeRobbed = "WeRobbed", WeUnwrap = "WeUnwrap",
        WeNervous = "WeJumpInCountdown";
}

/// <summary>
/// The one place where the host screens ask an avatar to react. Today it maps each <see cref="Situation"/> to the ten
/// animation clips in the avatar glb and to the neutral portrait, plus a small emote sticker for 2D screens. When the
/// art director's shared <c>AvatarActor</c> (game/src/Characters, docs/ARCHITECTURE.md §6) is published, only this
/// file changes: <see cref="React"/> forwards to <c>AvatarActor.React(situation)</c> and <see cref="Portrait"/> to
/// its portrait-with-expression helper.
/// </summary>
public static class AvatarAdapter
{
    /// <summary>3D: play the gesture / expression for a situation.</summary>
    public static void React(Avatar3D avatar, string situation)
    {
        switch (situation)
        {
            case Situation.PodiumFirst or Situation.PodiumSecond or Situation.PodiumThird or Situation.RoundWin or Situation.RankUp
                or Situation.WeUnwrap or Situation.Ready:
                avatar.Play("win");
                break;
            case Situation.PodiumCrowd or Situation.LobbyJoin or Situation.WeTurn or Situation.RankSame:
                avatar.Play("wave");
                break;
            case Situation.PodiumLast or Situation.RankDown or Situation.WeRobbed:
                avatar.Play("lose");
                break;
            case Situation.WeSteal:
                avatar.Play("jump", true);
                break;
            case Situation.WeNervous:
                avatar.Play("hit", true);
                break;
            default:
                avatar.Play("idle");
                break;
        }
    }

    /// <summary>2D: the portrait of an avatar in the expression that fits a situation (neutral until expressions exist).</summary>
    public static Texture2D? Portrait(string avatarId, string situation = Situation.Idle) => Kit.Portrait(avatarId);

    /// <summary>2D stand-in for a gesture: the emote sticker (icon + colour) to pop next to a portrait; null = none.</summary>
    public static (string glyph, Color color)? Emote(string situation) => situation switch
    {
        Situation.LobbyJoin => ("hand", Pal.Gold),
        Situation.Ready => ("check", Pal.Pine),
        Situation.RoundWin or Situation.PodiumFirst => ("crown", Pal.Gold),
        Situation.RankUp => ("up", Pal.Pine),
        Situation.RankDown or Situation.PodiumLast => ("down", Pal.Ice),
        Situation.WeTurn => ("gift", Pal.Red),
        Situation.WeSteal => ("steal", Pal.Grape),
        Situation.WeRobbed => ("cross", Pal.Tangerine),
        Situation.WeUnwrap => ("heart", Pal.Pink),
        Situation.WeNervous => ("hourglass", Pal.Gold),
        Situation.Waiting => ("clock", Pal.Ice),
        _ => null,
    };

    /// <summary>Pops the emote sticker of a situation at a point of <paramref name="layer"/> and lets it float away.</summary>
    public static void PopEmote(Control layer, Vector2 position, string situation, float size = 64)
    {
        if (Emote(situation) is not { } e || !GodotObject.IsInstanceValid(layer) || !layer.IsInsideTree()) return;
        var b = new Bubble(e.glyph, e.color, size) { Position = position - new Vector2(size, size) / 2, Size = new Vector2(size, size) };
        layer.AddChild(b);
        b.PivotOffset = b.Size / 2;
        b.Scale = new Vector2(0.2f, 0.2f);
        var tw = b.CreateTween();
        tw.TweenProperty(b, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(b, "rotation", 0.25f, 0.18);
        tw.TweenProperty(b, "rotation", -0.2f, 0.22);
        tw.TweenProperty(b, "rotation", 0f, 0.16);
        tw.TweenInterval(0.5);
        tw.Parallel().TweenProperty(b, "position:y", b.Position.Y - 30, 0.5);
        tw.TweenProperty(b, "modulate:a", 0f, 0.25);
        tw.TweenCallback(Callable.From(b.QueueFree));
    }
}
