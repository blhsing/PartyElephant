using System;
using Godot;
using PartyElephant.Game.Characters;
using Expression = PartyElephant.Game.Characters.Expression;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// Seats a player's own <see cref="AvatarActor"/> in a kart (docs/ARCHITECTURE.md section 6): the avatar faces the kart's front (-Z; avatars face +Z, so it is
/// turned half way round), is scaled so the head clears the body, and its legs sink into the kart body (the model has no lap, the hull hides them).
/// Also the level-of-detail rule for 36 skinned avatars at once: far avatars freeze their animation, very far ones are hidden.
/// Shared so Rally can seat its drivers the same way after both merge.
/// </summary>
public static class KartAvatarSeat
{
    /// <summary>Test hook <c>--kart-fit-old</c>: the karts as before the fit fixes (tyres not following the ground, Rally replays without roll, the small
    /// drivers, the Santa belt ramp as modelled), for before/after screenshots.</summary>
    public static readonly bool FitOld = Args.Has("kart-fit-old");

    /// <summary>Metres from the camera beyond which the animation is frozen / the avatar is hidden.</summary>
    public const float FreezeDist = 70f, HideDist = 150f;

    public static AvatarActor Seat(Node3D kart, string avatarId, Vector3 seat, float scale = 0.8f, float sink = 0.5f, int salt = 0, uint layer = 1)
    {
        var a = AvatarActor.Create(avatarId, salt);
        a.Name = "Driver";
        a.Scale = Vector3.One * scale;
        a.Position = new Vector3(seat.X, seat.Y - sink * scale, seat.Z);
        a.Rotation = new Vector3(0, Mathf.Pi, 0);
        a.IdleVariety = false;
        a.PlayGesture(Gesture.Hold, loop: true);
        a.SetExpression(Expression.Focused);
        kart.AddChild(a);
        SetLayers(a, layer);
        return a;
    }

    /// <summary>Leans the driver into a turn or a drift: <paramref name="roll"/> and <paramref name="pitch"/> in radians (the kart's own tilt is already inherited).</summary>
    public static void Lean(AvatarActor a, float lean, float pitch, float seatYaw = 0)
    {
        a.Rotation = new Vector3(pitch * 0.4f, Mathf.Pi + seatYaw, -lean);
    }

    /// <summary>Level of detail by camera distance. Returns whether the avatar is drawn.</summary>
    public static bool Lod(AvatarActor a, float camDist)
    {
        bool show = camDist < HideDist;
        if (a.Visible != show) a.Visible = show;
        if (!show) return false;
        bool freeze = camDist > FreezeDist;
        float s = freeze ? 0f : 1f;
        if (!Mathf.IsEqualApprox(a.SpeedScale, s)) a.SpeedScale = s;
        a.AutoBlink = !freeze;
        a.ShowEmotes = camDist < FreezeDist * 1.4f;
        return true;
    }

    public static void SetLayers(Node n, uint layers)
    {
        if (n is VisualInstance3D v) v.Layers = layers;
        foreach (var c in n.GetChildren()) SetLayers(c, layers);
    }
}
