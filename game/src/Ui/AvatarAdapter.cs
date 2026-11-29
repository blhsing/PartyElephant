using System;
using Godot;
using PartyElephant.Game.Characters;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Names of the situations the host screens raise (docs/PLAN.md §4, table in docs/DESIGN.md §7). The values are the
/// member names of <see cref="Characters.Situation"/>; "Idle" means "back to the idle loop".
/// </summary>
public static class Situation
{
    public const string Idle = "Idle", Waiting = "Waiting", LobbyJoin = "LobbyJoin", Ready = "Ready",
        RoundWin = "RoundWin", RankUp = "RankUp", RankSame = "RankSame", RankDown = "RankDown",
        PodiumFirst = "PodiumFirst", PodiumSecond = "PodiumRunnerUp", PodiumThird = "PodiumRunnerUp", PodiumCrowd = "PodiumOther",
        PodiumLast = "PodiumLast", Applaud = "Applaud", WeTurn = "WeMyTurn", WeSteal = "WeStealing", WeRobbed = "WeRobbed",
        WeUnwrap = "WeUnwrap", WeNervous = "WeJumpInCountdown", WeWatching = "WeWatching";
}

/// <summary>
/// The one place where the host screens create avatars and ask them to react, on top of the shared avatar component
/// (docs/ARCHITECTURE.md §6): <see cref="AvatarActor"/> in 3D, <see cref="AvatarPortrait"/> as a live 2D picture.
/// Custom-drawn rows that only have a still picture get an emote sticker instead (<see cref="PopEmote"/>).
/// </summary>
public static class AvatarAdapter
{
    /// <summary>A 3D avatar (faces +Z, about 1 unit tall, origin between the feet).</summary>
    public static AvatarActor Actor(string? avatarId) => AvatarActor.Create(avatarId);

    /// <summary>A live 2D picture of an avatar (head and shoulders, transparent). <paramref name="live"/> false
    /// renders only when its expression or gesture changes: use that for big rosters.</summary>
    public static AvatarPortrait Live(string? avatarId, int pixels = 192, bool live = true)
    {
        var p = AvatarPortrait.Create(avatarId, pixels, false, live);
        p.CustomMinimumSize = Vector2.Zero;
        return p;
    }

    /// <summary>Expression + gesture for a situation.</summary>
    public static void React(AvatarActor? avatar, string situation)
    {
        if (avatar is null || !GodotObject.IsInstanceValid(avatar)) return;
        if (situation == Situation.Idle) { avatar.SetExpression(Characters.Expression.Neutral); avatar.PlayGesture(Gesture.Idle, true); }
        else if (Enum.TryParse<Characters.Situation>(situation, out var s)) avatar.React(s);
    }

    public static void React(AvatarPortrait? portrait, string situation)
    {
        if (portrait is not null && GodotObject.IsInstanceValid(portrait)) React(portrait.Actor, situation);
    }

    /// <summary>The pre-rendered still tile of an avatar (res://assets/characters/portraits).</summary>
    public static Texture2D? Portrait(string avatarId, string situation = Situation.Idle) => Kit.Portrait(avatarId);

    /// <summary>2D stand-in for a gesture: the emote sticker (icon + colour) to pop next to a still picture; null = none.</summary>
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

    private static int _faces;

    /// <summary>
    /// Pops a small live avatar head that plays the situation's gesture, then floats away (rows drawn in code that
    /// have no avatar of their own, e.g. the practice ready list). Falls back to the emote sticker when many are
    /// already up at once (36 bots readying together), to keep the cost of live viewports bounded.
    /// </summary>
    public static void PopFace(Control layer, Vector2 position, string? avatarId, string situation, float size = 72)
    {
        if (!GodotObject.IsInstanceValid(layer) || !layer.IsInsideTree()) return;
        if (_faces >= 6 || avatarId is null) { PopEmote(layer, position, situation, size * 0.8f); return; }
        _faces++;
        var tile = Widgets.LiveFace(avatarId, size, out _, situation);
        tile.CustomMinimumSize = Vector2.Zero;
        tile.Position = position - new Vector2(size, size) / 2;
        tile.Size = new Vector2(size, size);
        layer.AddChild(tile);
        tile.PivotOffset = tile.Size / 2;
        tile.Scale = new Vector2(0.2f, 0.2f);
        var tw = tile.CreateTween();
        tw.TweenProperty(tile, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tw.TweenInterval(1.5);
        tw.TweenProperty(tile, "position:y", tile.Position.Y - 24, 0.35);
        tw.Parallel().TweenProperty(tile, "modulate:a", 0f, 0.35);
        tile.TreeExiting += () => _faces--;
        tw.TweenCallback(Callable.From(tile.QueueFree));
    }

    /// <summary>Pops the emote sticker of a situation at a point of <paramref name="layer"/> and lets it float away.</summary>
    public static void PopEmote(Control layer, Vector2 position, string situation, float size = 64)
    {
        if (Emote(situation) is not { } e || !GodotObject.IsInstanceValid(layer) || !layer.IsInsideTree()) return;
        var b = new Bubble(e.glyph, e.color, size) { Position = position - new Vector2(size, size) / 2, Size = new Vector2(size, size) };
        b.CustomMinimumSize = Vector2.Zero;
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
