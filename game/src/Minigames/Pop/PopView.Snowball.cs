using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Pop;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The thrown snowball on the TV (the staple Snowball item and each ball of the Triple Snowball; sim: JinglePopItems.cs ThrowSnowball / StepSnowball).
/// The ball itself is projectile type 1 (PopProjectiles.cs: the packed-snow mesh and its puff trail). Here: a whoosh and a little puff at the hand on
/// <c>throw</c>, a puff and a soft thud at the wall on <c>snowBounce</c>, a bigger splat on <c>snowSplat</c>, and a snowy splash on the victim on a hit
/// (itemHit cause 1, on top of the shared hit star). Snowballs fly everywhere with 36 karts, so every effect is gated by the distance to a camera and
/// every sound is rate-limited (Mg.Sfx minGap). A <c>snowHit</c> gets the long-range bit from the throw distance before the callout and highlight map see it.
/// </summary>
public partial class PopView
{
    private static readonly Color SnowWhite = new("F2FBFF"), SnowSpark = new("DDEFFF");

    /// <summary>Where and when each kart last threw (view seconds): the long-shot test of its hit, and the item camera looks back after a backward throw.</summary>
    private readonly Dictionary<int, (Vector3 From, double At, bool Back)> _lastThrow = new();

    /// <summary>A snowHit with <see cref="PopHighlightMap.SnowBits.Long"/> added when the hit is far from where its thrower threw (a ball lives ~1 s).</summary>
    private FrameEvent SnowHitWithRange(FrameEvent e, K? victim, K? thrower)
    {
        if (victim is null) return e;
        Vector3? from = thrower is not null && _lastThrow.TryGetValue(thrower.Id, out var t) && Age - t.At < 1.6 ? t.From : thrower?.Pos;
        float metres = from is { } f ? new Vector2(victim.Pos.X - f.X, victim.Pos.Z - f.Z).Length() : 0f;
        return e with { V = PopHighlightMap.SnowHitBits((int)(e.V ?? 0), metres) };
    }

    /// <summary>True for a kart that threw backward in the last two seconds (the item camera looks back over its shoulder).</summary>
    private bool ThrewBackRecently(int id) => _lastThrow.TryGetValue(id, out var t) && t.Back && Age - t.At < 2.0;

    /// <summary>The snowball events: throw, snowBounce, snowSplat, snowHit. False for any other event.</summary>
    private bool SnowOnEvent(FrameEvent e, K? k, K? q)
    {
        var up = Vector3.Up;
        switch (e.K)
        {
            case "throw":
            {
                if (k is null) return true;
                bool back = (e.V ?? 0) >= 0.5f;
                _lastThrow[k.Id] = (k.Pos, Age, back);
                // a backward throw is worth the item camera (it turns round: PopView.Cameras.cs), and so is a forward throw the aim assist locked on a
                // rival (Q): the ball visibly flies at someone. Unaimed throws are everywhere and get none; the director rests the item camera between uses.
                if (back || (e.Q ?? -1) >= 0) _dir.Incident(new PopIncident(PopIncidentKind.ItemUse, k.Id, e.Q ?? -1, ToNum(k.Pos), PopHighlightMap.Item.Snowball));
                if (!Near(k.Pos, 55)) return true;
                // the launch: a burst of snow dust and a few flakes at the hand, thrown along the throw
                var dir = back ? -k.Fwd : k.Fwd;
                var hand = k.Pos + dir * 1.5f + up * 1.0f;
                Fx.Puff(hand, 0.6f, 5, SnowWhite);
                Fx.Sparks(hand + dir * 0.4f, SnowSpark, 6, 3.5f, 0.16f, 0.3f);
                Mg.Sfx("glider_whoosh", back ? -8 : -9, back ? 1.25f : 1.5f, 0.09);
                return true;
            }
            case "snowBounce":
            {
                if (k is null) return true;
                if (_proj.Where(1, e.P, out var bp) && Near(bp, 45))
                {
                    Fx.Puff(bp, 0.55f, 4, SnowWhite);
                    Fx.Sparks(bp, SnowSpark, 5, 3f, 0.14f, 0.3f);
                    Mg.Sfx("bump", -11, 0.75f, 0.08);
                }
                return true;
            }
            case "snowSplat":
            {
                if (k is null) return true;
                if (_proj.Where(1, e.P, out var sp) && Near(sp, 45))
                {
                    Fx.Puff(sp, 0.85f, 7, SnowWhite);
                    Fx.Sparks(sp, SnowSpark, 8, 3.5f, 0.16f, 0.35f);
                    Mg.Sfx("cube_land", -10, 1.5f, 0.08);
                }
                return true;
            }
            case "snowHit":
            {
                // the splash itself comes with the itemHit (SnowSplash); a trick shot adds a gold flare over the victim and a crowd "ooh"
                if (k is null) return true;
                int bits = (int)(e.V ?? 0);
                if ((bits & (PopHighlightMap.SnowBits.Back | PopHighlightMap.SnowBits.Bank)) != 0 && Near(k.Pos, 70))
                {
                    Fx.Sparks(k.Pos + up * 1.8f, Mg.Gold, 10, 4f, 0.18f, 0.6f);
                    if (!Practice) Mg.Sfx("crowd_ooh", -10, 1.1f, 1.5);
                }
                return true;
            }
        }
        return false;
    }

    /// <summary>A thrown snowball bursting on a kart: a white snow puff and a spray of snow sparks at the balloons, and a soft crunch.</summary>
    private void SnowSplash(K k)
    {
        if (!Near(k.Pos, 70)) return;
        var at = k.Pos + Vector3.Up * 1.3f;
        Fx.Puff(at, 1.45f, 11, SnowWhite);
        Fx.Sparks(at, SnowSpark, 16, 6f, 0.24f, 0.5f);
        Mg.Sfx("cube_land", -5, 1.35f, 0.08);
    }
}
