using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>How a Jingle Pop bot plays.</summary>
public enum PopBotStyle
{
    /// <summary>Goes looking for a fight, only fetches items when both hands are empty.</summary>
    Hunter,
    /// <summary>Keeps its distance, flees early, fights only easy prey at close range.</summary>
    Evader,
    /// <summary>Keeps its hands full: box runs first, fights what comes near.</summary>
    Collector,
    /// <summary>Picks on the weak and on karts busy with someone else; uses items at once.</summary>
    Opportunist,
    /// <summary>Holds its own part of the arena and attacks whoever comes into it.</summary>
    Defender,
}

/// <summary>
/// A Jingle Pop bot's personality: fixed for a match, drawn from the match seed and the player id. Values are 0..1 unless noted.
/// </summary>
/// <param name="Style">Its way of playing.</param>
/// <param name="Aggression">How far it will go for a fight and how much it gambles near others.</param>
/// <param name="Risk">Appetite for risky boxes and hazards; the low ones flee sooner.</param>
/// <param name="Patience">Item timing: 0 fires at once from far, 1 waits to be close and keeps a longer pause between uses.</param>
/// <param name="HomeAngle">Direction (radians) of its home ground from the arena centre.</param>
/// <param name="HomeRadius">Distance of its home ground from the centre, as a share of the open arena.</param>
/// <param name="Side">Which side of a path it keeps to, -1..1 (so several bots on the same route do not drive nose to tail).</param>
/// <param name="LeaderBias">How much it prefers to go after the leader (the kart in first place).</param>
/// <param name="Sight">How far it looks for prey (0 = 45 m, 1 = 80 m).</param>
/// <param name="Phase">Phase of its patrol drift (radians).</param>
public readonly record struct PopBotTraits(PopBotStyle Style, float Aggression, float Risk, float Patience, float HomeAngle, float HomeRadius,
    float Side, float LeaderBias, float Sight, float Phase);

// Bot personalities for Jingle Pop. Each bot has a style (hunter, evader, collector, opportunist, defender) and its own home ground in the arena; it picks
// prey by its own weights (distance, balloons, the leader, karts already busy with someone else) and avoids prey that other bots are already after,
// shares out item boxes (fewer bots run for the same box), keeps to its own side of a path, and times its items by its patience.
public partial class JinglePop
{
    /// <summary>Test only: turn the personalities off (every bot plays the level's standard rules), to compare.</summary>
    public bool DebugPlainBots { get; set; }

    /// <summary>The personality of a kart's bot (tests, tools).</summary>
    public PopBotTraits BotTraits(int playerId) => _k[Index[playerId]].Pers;

    private PopBotTraits MakeTraits(int i)
    {
        float T(uint salt) => Trait(i, salt);
        float u = T(0x6B01);
        var style = u < 0.26f ? PopBotStyle.Hunter : u < 0.42f ? PopBotStyle.Evader : u < 0.6f ? PopBotStyle.Collector : u < 0.8f ? PopBotStyle.Opportunist : PopBotStyle.Defender;
        // home grounds: spread round the arena by the player's index plus a jitter, so they do not bunch
        float ang = MathF.Tau * ((i * 0.618034f + 0.25f * T(0x6B02)) % 1f);
        return new PopBotTraits(style, T(0x6B03), T(0x6B04), T(0x6B05), ang, 0.25f + 0.5f * T(0x6B06), T(0x6B07) * 2f - 1f, T(0x6B08), T(0x6B09), MathF.Tau * T(0x6B0A));
    }

    private int _claimTick = -1;
    private int[] _huntOn = [], _boxOn = [];

    /// <summary>Once per tick: how many bots are after each kart, and running for each box (from their last decisions).</summary>
    private void CountClaims()
    {
        if (_claimTick == TickNo) return;
        _claimTick = TickNo;
        if (_huntOn.Length != N) _huntOn = new int[N];
        if (_boxOn.Length != _m.Boxes.Length) _boxOn = new int[_m.Boxes.Length];
        Array.Clear(_huntOn); Array.Clear(_boxOn);
        for (int g = 0; g < N; g++)
        {
            var o = _k[g];
            if (o.State != KS.Alive) continue;
            if (o.BotGoal == "hunt" && o.BotTarget >= 0 && o.BotTarget < N) _huntOn[o.BotTarget]++;
            else if (o.BotGoal == "box" && o.BotBox >= 0 && o.BotBox < _boxOn.Length) _boxOn[o.BotBox]++;
        }
    }

    private (float X, float Z) HomePoint(Kart k, float safeR)
    {
        var pr = k.Pers;
        float open = MathF.Max(8f, MathF.Min(safeR, _m.RimRadius - 6f));
        float ang = pr.HomeAngle + 0.45f * MathF.Sin(_clock / (9f + 8f * pr.Patience) + pr.Phase);        // a slow patrol round it
        float r = MathF.Max(5f, open * pr.HomeRadius);
        return (MathF.Sin(ang) * r, -MathF.Cos(ang) * r);
    }

    /// <summary>The goal of a bot with a personality: replaces the standard rules after the zone and the flight from a threat.</summary>
    private void PersonalGoal(int i, Kart k, BotSkill level, int me, float safeR, int threat, float threatD,
        ref int goalNode, ref float aimX, ref float aimZ, ref bool direct, ref string mode, ref int prey)
    {
        var nav = _m.Nav;
        var pr = k.Pers;
        CountClaims();
        var (hx, hz) = HomePoint(k, safeR);
        float sight = 45f + 35f * pr.Sight;
        float dW, bW, one, crowdW;
        switch (pr.Style)
        {
            case PopBotStyle.Hunter: dW = 1f; bW = 6f; one = 10f; crowdW = 14f; break;
            case PopBotStyle.Opportunist: dW = 1f; bW = 14f; one = 25f; crowdW = 8f; break;
            case PopBotStyle.Defender: dW = 1.3f; bW = 8f; one = 10f; crowdW = 18f; break;
            case PopBotStyle.Evader: dW = 1.5f; bW = 12f; one = 20f; crowdW = 20f; break;
            default: dW = 1.2f; bW = 10f; one = 15f; crowdW = 16f; break;
        }
        prey = -1; float best = float.MaxValue, preyD = 0f;
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.State != KS.Alive || o.GhostTicks > 0 || MathF.Abs(o.Y - k.Y) >= 2f) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > sight) continue;
            float sc = d * dW + o.Balloons * bW + (o.Invuln > 0 ? 40f : 0f) + (o.Shield > 0 ? 25f : 0f) + (o.Holly > 0 ? 60f : 0f)
                - (o.Balloons == 1 ? one : 0f) - (o.Place == 1 ? 20f * pr.LeaderBias : 0f)
                + (_huntOn[j] - (k.BotGoal == "hunt" && k.BotTarget == j ? 1 : 0)) * crowdW
                - (k.BotGoal == "hunt" && k.BotTarget == j ? 10f : 0f)
                + 10f * Trait(i, 0x6D00 + (uint)j);                                    // a grudge or a soft spot: different bots, different favourites
            if (pr.Style == PopBotStyle.Opportunist && Busy(j, i)) sc -= 15f;
            if (pr.Style == PopBotStyle.Defender && Dist2(o.X, o.Z, hx, hz) > 22f * 22f && d > 16f) sc += 35f;
            if (sc < best) { best = sc; prey = j; preyD = d; }
        }

        // whether it fights the prey now, by style
        bool both = k.Item[0] >= 0 && k.Item[1] >= 0, none = k.Item[0] < 0 && k.Item[1] < 0, armed = !none;
        bool fight = prey >= 0 && pr.Style switch
        {
            PopBotStyle.Hunter => true,
            PopBotStyle.Opportunist => (_k[prey].Balloons == 1 && preyD < 50f) || preyD < 18f + 10f * pr.Aggression || (preyD < 35f && Busy(prey, i)),
            PopBotStyle.Defender => preyD < 14f + 8f * pr.Aggression || Dist2(_k[prey].X, _k[prey].Z, hx, hz) < 22f * 22f,
            PopBotStyle.Evader => preyD < 12f + 6f * pr.Aggression && (armed || _k[prey].Balloons == 1),
            _ => preyD < 18f + 10f * pr.Aggression || (both && preyD < 35f),
        };
        bool closeFight = fight && preyD < 14f + 10f * pr.Aggression;
        bool wantBox = pr.Style switch
        {
            PopBotStyle.Hunter => none,
            PopBotStyle.Collector or PopBotStyle.Evader => !both,
            _ => !both,
        };
        if (!closeFight && wantBox && PersonalBox(i, k, pr, hx, hz, out int bx))
        {
            mode = "box";
            k.BotBox = bx;
            var (px, pz) = _m.BoxPos(_m.Boxes[bx], _clock);
            goalNode = nav.NodeAt(px, pz, _m.Boxes[bx].Y);
            aimX = px; aimZ = pz;
            return;
        }
        if (fight)
        {
            var o = _k[prey];
            aimX = o.X + o.Vx * 0.35f; aimZ = o.Z + o.Vz * 0.35f;
            goalNode = nav.NodeAt(o.X, o.Z, o.Y);
            direct = preyD < 24f && MathF.Abs(o.Y - k.Y) < 1.2f && SafeLine(k, aimX, aimZ);
            k.BotTarget = prey;
            mode = "hunt";
            return;
        }
        prey = -1;
        // roam its home ground (the evader keeps its distance from the nearest kart on the way)
        mode = pr.Style == PopBotStyle.Defender ? "guard" : "roam";
        if (pr.Style == PopBotStyle.Evader && threat >= 0 && threatD < 25f)
        {
            var t = _k[threat];
            float ax = k.X - t.X, az = k.Z - t.Z, l = MathF.Sqrt(ax * ax + az * az) + 1e-3f;
            hx = (hx + k.X + ax / l * 20f) * 0.5f; hz = (hz + k.Z + az / l * 20f) * 0.5f;
        }
        goalNode = nav.NodeAt(hx, hz, _m.Data.SpawnY);
        if (goalNode < 0) goalNode = nav.NodeAt(hx * 0.6f, hz * 0.6f, _m.Data.SpawnY);
        if (goalNode < 0) goalNode = nav.NodeAt(0, 0, _m.Data.SpawnY);
        if (goalNode < 0) goalNode = me;
    }

    private static float Dist2(float ax, float az, float bx, float bz) => (ax - bx) * (ax - bx) + (az - bz) * (az - bz);

    /// <summary>True when kart <paramref name="j"/> has another rival (not <paramref name="me"/>) within 10 m: busy, an easy mark.</summary>
    private bool Busy(int j, int me)
    {
        var o = _k[j];
        for (int g = 0; g < N; g++)
            if (g != j && g != me && _k[g].State == KS.Alive && Dist2(_k[g].X, _k[g].Z, o.X, o.Z) < 100f) return true;
        return false;
    }

    /// <summary>The box this bot runs for: near it (and its home ground, for a defender), not one that others are already running for, risky ones by its risk.</summary>
    private bool PersonalBox(int i, Kart k, PopBotTraits pr, float hx, float hz, out int best)
    {
        best = -1;
        float range = pr.Style switch { PopBotStyle.Collector => 80f, PopBotStyle.Hunter => 35f, PopBotStyle.Evader => 65f, _ => 55f };
        float bs = float.MaxValue;
        float closed = ClosedRadiusAt(TickNo) - 5f;
        int riskFloor = pr.Risk > 0.6f ? 1 : 2;
        for (int b = 0; b < _m.Boxes.Length; b++)
        {
            if (_boxReady[b] > TickNo + 60) continue;
            var box = _m.Boxes[b];
            if (box.Risky && k.Balloons <= riskFloor) continue;
            var (bx, bz) = _m.BoxPos(box, _clock);
            if (bx * bx + bz * bz > closed * closed && !Practice) continue;
            float d = MathF.Sqrt(Dist2(bx, bz, k.X, k.Z)) + MathF.Abs(box.Y - k.Y) * 4f;
            if (d > range) continue;
            float sc = d + (_boxOn[b] - (k.BotGoal == "box" && k.BotBox == b ? 1 : 0)) * 22f - (k.BotGoal == "box" && k.BotBox == b ? 6f : 0f)
                + (pr.Style == PopBotStyle.Defender ? 0.5f * MathF.Sqrt(Dist2(bx, bz, hx, hz)) : 0f) + 6f * Trait(i, 0x6E00 + (uint)b);
            if (sc < bs) { bs = sc; best = b; }
        }
        return best >= 0;
    }

    /// <summary>Moves the aim point sideways to the bot's own side of the path (when that line is safe), so bots on the same route spread out.</summary>
    private void SideStep(int i, Kart k, ref float aimX, ref float aimZ)
    {
        var pr = k.Pers;
        float dx = aimX - k.X, dz = aimZ - k.Z, l = MathF.Sqrt(dx * dx + dz * dz);
        if (l < 2f) return;
        float off = pr.Side * 2.6f + 0.9f * MathF.Sin(_clock * 0.4f + pr.Phase);
        float ox = aimX - dz / l * off, oz = aimZ + dx / l * off;
        if (SafeLine(k, ox, oz)) { aimX = ox; aimZ = oz; }
    }

    /// <summary>Item timing by patience: the reach (share of the standard distances) at which it fires.</summary>
    private float ItemReach(Kart k) => DebugPlainBots ? 1f : (k.Pers.Style == PopBotStyle.Opportunist ? 1.3f : 1.2f) - 0.45f * k.Pers.Patience;
}
