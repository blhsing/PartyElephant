using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// What a critter hit looks like on the TV (event <c>hazard</c>, value = the critter's element kind): a white impact flash and shock ring, a ring
/// over the snow, a burst in the critter's colours (reindeer fur and sleigh-bell gold, penguin black and white, the soldier's red and gold, snow
/// from the snowball, wrapping paper from the elf's present, red glass from the bauble) and a halo of dizzy stars circling over the driver for as
/// long as the spin lasts. The yeti's snow only slows a kart: a puff of powder.
/// </summary>
public partial class RallyView
{
    private readonly List<(K Kart, double Until, float Phase)> _dizzy = new();

    private void CritterHitFx(K k, int kind)
    {
        var up = Vector3.Up;
        var p = k.Pos + up * 0.9f;
        bool soft = kind is (int)RallyElementKind.PenguinParade or (int)RallyElementKind.ToySoldiers;
        Fx.Emit(MgParticles.Shape.Sparkle, p, Vector3.Zero, Colors.White, 0.26f, 0.6f, 3.2f);
        Fx.Emit(MgParticles.Shape.Ring, p, Vector3.Zero, Colors.White, 0.34f, 0.5f, soft ? 3.4f : 4.4f, alpha: 0.9f);
        Fx.Emit(MgParticles.Shape.GroundRing, k.Pos + up * 0.2f, Vector3.Zero, new Color("FFD45A"), 0.5f, 1.2f, soft ? 5.5f : 7f, alpha: 0.8f);
        for (int i = 0; i < 7; i++)
        {
            var d = Fx.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.8f + 0.3f;
            Fx.Emit(MgParticles.Shape.Star, p, d * Fx.Rand(3f, 6f), Mg.Gold, Fx.Rand(0.5f, 0.8f), 0.5f, 0.1f, 6f, 1.5f, Fx.Rand(-8, 8));
        }
        void Bits(MgParticles.Shape shape, Color a, Color b, int n, float speed, float size)
        {
            for (int i = 0; i < n; i++)
                Fx.Emit(shape, p, Fx.RandDir() * Fx.Rand(speed * 0.5f, speed) + up * 2.5f, i % 2 == 0 ? a : b, Fx.Rand(0.7f, 1.2f), size, size * 0.6f, 7f, 1.5f, Fx.Rand(-10, 10));
        }
        switch ((RallyElementKind)kind)
        {
            case RallyElementKind.ReindeerCrossing:
                Fx.Puff(k.Pos + up * 0.5f, 1.6f, 8, new Color("C9A27A"));
                Bits(MgParticles.Shape.Dot, Mg.Gold, new Color("FFF1C0"), 10, 6f, 0.22f);       // sleigh bells off the harness
                break;
            case RallyElementKind.PenguinParade:
                Bits(MgParticles.Shape.Confetti, new Color("1E1E26"), Colors.White, 14, 5f, 0.24f);
                Fx.Puff(k.Pos + up * 0.3f, 1.2f, 6, new Color("F2FBFF"));
                break;
            case RallyElementKind.ToySoldiers:
                Bits(MgParticles.Shape.Confetti, new Color("D7262E"), Mg.Gold, 14, 5f, 0.24f);
                Fx.Sparks(p, Mg.Gold, 8, 5f, 0.2f, 0.4f);
                break;
            case RallyElementKind.SnowmanRoller:
                Fx.Puff(k.Pos + up * 0.6f, 2.2f, 12, new Color("F6FAFF"));
                Bits(MgParticles.Shape.Dot, Colors.White, new Color("DDEBFA"), 16, 7f, 0.22f);
                break;
            case RallyElementKind.ElfThrower:
                Fx.Confetti(p, 34, 7f, 0.8f, 1f);
                break;
            case RallyElementKind.PendulumGate:
                Bits(MgParticles.Shape.Sparkle, new Color("FF4058"), Mg.Gold, 14, 6f, 0.3f);           // red glass and gold glitter
                break;
        }
        // the dizzy stars: as long as the sim's spin (0.9 s), a little longer for the herd's knock
        _dizzy.RemoveAll(d => d.Kart == k);
        _dizzy.Add((k, Age + (soft ? 0.9 : 1.2), Fx.Rand(0f, Mathf.Tau)));
    }

    private readonly List<(Vector3 At, double Until, float Phase)> _critStars = new();

    /// <summary>The timed effects of the critters' hit reactions (critter_anims.json "effects", queued by the scene as each knocked being passes
    /// them): powder and sprays off the snow, a penguin's down, the soldiers' wooden chips, the elf's and the present's confetti, frost and
    /// stomps of the yeti, glints of the bauble, dizzy stars over a dazed reindeer, with a sound each where the game has one.</summary>
    private void CritterReactionFx()
    {
        var q = _scene!.CritterFxQueue;
        var up = Vector3.Up;
        foreach (var e in q)
        {
            if (!Near(e.Pos, 110)) continue;
            var p = e.Pos;
            bool close = Near(p, 60);
            switch (e.Action)
            {
                case "powder": case "hoof_spray": case "belly_spray": case "snow_burst": case "stomp":
                    Fx.Puff(p - up * 0.4f, e.Action == "stomp" ? 2.4f : e.Action == "snow_burst" ? 1.8f : 1.2f, e.Action == "stomp" ? 12 : 8, new Color("F4F9FF"));
                    if (e.Action == "stomp") { Fx.Emit(MgParticles.Shape.GroundRing, p with { Y = p.Y - 0.5f }, Vector3.Zero, new Color("EAF4FF"), 0.6f, 1.2f, 6f, alpha: 0.8f); if (close) { Mg.Sfx("bump_big", -6, 0.7f, 0.2); Shake(0.12f); } }
                    else if (e.Action == "snow_burst" && close) Mg.Sfx("boing", -8, 0.8f, 0.15);
                    break;
                case "down":                 // a penguin's feathers
                    for (int i = 0; i < 8; i++) Fx.Emit(MgParticles.Shape.Confetti, p, Fx.RandDir() * Fx.Rand(1.5f, 3f) + up * 1.5f, i % 3 == 0 ? new Color("2A2A33") : Colors.White, Fx.Rand(1.0f, 1.6f), 0.16f, 0.1f, 1.5f, 1.2f, Fx.Rand(-6, 6));
                    if (close) Mg.Sfx("boing", -7, 1.35f, 0.1);
                    break;
                case "chips":                // painted wooden chips off a toy soldier
                    for (int i = 0; i < 10; i++) Fx.Emit(MgParticles.Shape.Confetti, p, Fx.RandDir() * Fx.Rand(2f, 4.5f) + up * 2f, i % 3 == 0 ? Mg.Gold : i % 3 == 1 ? new Color("D7262E") : new Color("1C2246"), Fx.Rand(0.7f, 1.1f), 0.2f, 0.12f, 7f, 1.5f, Fx.Rand(-10, 10));
                    if (close) Mg.Sfx("cube_land", -7, 1.2f, 0.12);
                    break;
                case "confetti": case "ribbon":
                    Fx.Confetti(p, e.Action == "confetti" ? 30 : 12, 6f, 0.7f, 1f);
                    if (close) Mg.Sfx(e.Action == "confetti" ? "confetti" : "gift_ribbon", -6, 1f, 0.2);
                    break;
                case "release":
                    if (close) Mg.Sfx(e.Kind == RallyElementKind.ElfThrower ? "gift_paper_rip" : "cube_flyoff", -7, Fx.Rand(1f, 1.2f), 0.12);
                    break;
                case "catch":
                    if (close) Mg.Sfx("cube_land", -10, 1.3f, 0.12);
                    break;
                case "ice_chips": case "frost": case "glints":
                    Fx.Sparks(p, e.Action == "glints" ? Mg.Gold : new Color("DFF3FF"), 10, 4f, 0.18f, 0.45f);
                    if (e.Action == "glints" && close) Mg.Sfx("santa_bells", -14, 1.6f, 0.3);
                    break;
                case "bell":
                    Fx.Sparks(p, Mg.Gold, 4, 2f, 0.14f, 0.3f);
                    if (close) Mg.Sfx("santa_bells", -12, 1.4f, 0.3);
                    break;
                case "breath":
                    Fx.Puff(p + e.Dir * 0.6f, 0.9f, 6, new Color("E8F2FF"));
                    if (close) Mg.Sfx("danger_freeze", -8, 0.75f, 1.0);
                    break;
                case "stars":                // a dazed reindeer: stars circling its head for a moment
                    _critStars.Add((p + up * 0.5f, Age + 1.3, Fx.Rand(0f, Mathf.Tau)));
                    if (close) Mg.Sfx("santa_bells", -12, 1.2f, 0.3);
                    break;
            }
        }
        q.Clear();
        if (_critStars.Count == 0) return;
        float t = (float)Age;
        for (int i = _critStars.Count - 1; i >= 0; i--)
        {
            var (at, until, ph) = _critStars[i];
            if (Age > until) { _critStars.RemoveAt(i); continue; }
            for (int s = 0; s < 3; s++)
            {
                float a = ph + t * 7f + s * Mathf.Tau / 3f;
                Fx.Emit(MgParticles.Shape.Star, at + new Vector3(Mathf.Cos(a) * 0.7f, 0.1f * Mathf.Sin(a * 2f), Mathf.Sin(a) * 0.7f), Vector3.Zero,
                    s == 0 ? Mg.Gold : new Color("FFF6C8"), 0.07f, 0.34f, 0.3f, 0f, 0f, 3f);
            }
        }
    }

    /// <summary>Called every frame from <see cref="UpdateEffects"/>: three stars circling over each dazed driver.</summary>
    private void UpdateDizzy()
    {
        if (_dizzy.Count == 0) return;
        float t = (float)Age;
        for (int i = _dizzy.Count - 1; i >= 0; i--)
        {
            var (k, until, ph) = _dizzy[i];
            if (Age > until || !k.Has || k.State is 3 or 4 or 6) { _dizzy.RemoveAt(i); continue; }
            if (!Near(k.Pos, 80)) continue;
            for (int s = 0; s < 3; s++)
            {
                float a = ph + t * 7f + s * Mathf.Tau / 3f;
                var at = k.Pos + new Vector3(Mathf.Cos(a) * 0.75f, 2.0f + 0.12f * Mathf.Sin(a * 2f), Mathf.Sin(a) * 0.75f);
                Fx.Emit(MgParticles.Shape.Star, at, Vector3.Zero, s == 0 ? Mg.Gold : s == 1 ? new Color("FFF6C8") : new Color("FFB830"), 0.07f, 0.34f, 0.3f, 0f, 0f, 3f);
            }
        }
    }
}
