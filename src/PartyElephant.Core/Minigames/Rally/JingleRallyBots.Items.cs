using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// Bots and items: they drive through the boxes on their line and use what they get often and sensibly. A throw goes at a kart ahead
// within range, a trap is dropped when someone is close behind, a boost waits for a straight, a shield goes up when something homes in,
// the whole-field items go off when there are rivals ahead. Anything held too long is used anyway, so a bot holding an item uses one
// roughly every 10-15 s. No random numbers from the caller are used (the driving keeps its stream): the choices come from the state and
// the seeded traits, so races stay deterministic.
public partial class JingleRally
{
    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        var inp = BotDriveAndTalent(playerId, rng, level);
        if (!ItemsOn || !Index.TryGetValue(playerId, out int i)) return inp;
        if (BotWantsItem(i, level)) inp = inp with { Buttons = inp.Buttons | Buttons.C };
        return inp;
    }

    /// <summary>True on the tick a bot presses its item button (slot 1, or slot 2 when slot 1 is empty).</summary>
    private bool BotWantsItem(int i, BotSkill level)
    {
        var k = _k[i]; var q = _ki[i];
        if (k.State != KS.Racing || _celebEnd >= 0 || Gone[i]) return false;
        int slot = q.Item[0] >= 0 && q.Rl[0] == 0 ? 0 : q.Item[1] >= 0 && q.Rl[1] == 0 ? 1 : -1;
        if (slot < 0) { q.BotHeld = 0; return false; }
        q.BotHeld++;
        if (q.BotCd > 0) { q.BotCd--; return false; }
        if (k.SpinTicks > 0 || k.B.Tumbling || q.Star > 0 || k.BotMode > 0) return false;     // not while it backs out of trouble (a boost would fling it across the road)

        int item = q.Item[slot];
        float react = level switch { BotSkill.Easy => 2.2f, BotSkill.Normal => 1.3f, _ => 0.9f };
        int patience = (int)((9f + 5f * Trait(i, (uint)(0x17A0 + q.BotSeq))) * react * Hz);      // held this long: use it anyway
        bool timeUp = q.BotHeld > patience;
        bool use = item switch
        {
            RallyItems.Snowball or RallyItems.CandyCane => AimTarget(i, 0.22f, item == RallyItems.CandyCane ? 54f : 76f) >= 0 || timeUp,
            RallyItems.CurlingStone => AimTarget(i, 0.25f, 90f) >= 0 || timeUp,
            // the trio circles as a shield; it is thrown at a kart close ahead, or when the bot has held it long
            RallyItems.SnowballTrio => AimTarget(i, 0.18f, 50f) >= 0 || q.BotHeld > patience * 2,
            RallyItems.Robin => (AheadByPlace(i, 1, 290f) >= 0 && q.BotHeld > Hz) || timeUp,
            RallyItems.SnowOwl => q.BotHeld > Hz,
            RallyItems.CocoaTurbo or RallyItems.TripleCocoa or RallyItems.GoldenBell => OnStraight(k) || timeUp,
            RallyItems.ShootingStar => k.M == _m && OnStraight(k) || timeUp,
            RallyItems.EggnogSlick or RallyItems.PrankPresent or RallyItems.JackInBox => !NearJump(k) && (RivalBehind(i, 40f) || timeUp),     // never on a jump's run-up or landing
            RallyItems.PuddingSplat => (k.Place >= 3 && q.BotHeld > Hz) || timeUp,
            RallyItems.Blizzard => (k.Place >= 2 && q.BotHeld > Hz) || timeUp,
            RallyItems.GiftSwap => ((AheadByPlace(i, 3, 160f) >= 0 || AheadByPlace(i, 2, 160f) >= 0) && q.BotHeld > Hz) || timeUp,
            RallyItems.Mistletoe => (AheadByPlace(i, 1, 125f) is int t && t >= 0 && Dist(k, _k[t]) > 22f) || timeUp,
            RallyItems.BaubleShield => Incoming(i) || timeUp,
            _ => timeUp,
        };
        if (!use) return false;
        // the button press: then a short pause (Triple Cocoa fires its three in a quick row)
        q.BotSeq++;
        q.BotCd = item == RallyItems.TripleCocoa ? 40 : (int)((1.2f + 1.5f * Trait(i, (uint)(0x5EED + q.BotSeq))) * Hz);
        return true;
    }

    /// <summary>The road ahead is straight enough for a boost (and the kart is on the ground, quick enough, and not about to jump).</summary>
    private bool OnStraight(Kart k)
    {
        if (!k.Grounded) return false;
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (sp < 18f) return false;
        var m = k.M; float s = k.Tp.S;
        for (float a = 9f; a <= 81f; a += 18f) if (MathF.Abs(m.LineCurvature(s + a)) > 1f / 70f) return false;
        return true;
    }

    /// <summary>A rival close behind on the track (in progress), on the same height.</summary>
    private bool RivalBehind(int i, float gap)
    {
        var k = _k[i];
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.State != KS.Racing) continue;
            float d = k.Tot - o.Tot;
            if (d > 2f && d < gap && MathF.Abs(o.Y - k.Y) < 3f) return true;
        }
        return false;
    }

    /// <summary>A homing item is after this kart, or a thrown one is close and heading its way.</summary>
    private bool Incoming(int i)
    {
        var k = _k[i];
        foreach (var p in _projs)
        {
            if (p.Owner == i) continue;
            if (p.Target == i && p.Type is RallyItems.PjRobin or RallyItems.PjOwl) return true;
            if (p.Type is RallyItems.PjSnowball or RallyItems.PjCurling or RallyItems.PjCandyCane)
            {
                float dx = k.X - p.X, dz = k.Z - p.Z, d2 = dx * dx + dz * dz;
                if (d2 < 27f * 27f && dx * p.Vx + dz * p.Vz > 0f) return true;
            }
        }
        return false;
    }

    // ---------------- lining up for a box ----------------
    // A box is taken only when the kart's body touches it, so a bot with a free item slot bends its line through the box of the next row that
    // lies nearest its own line (the lane it drives, its passes and strips included), one that will be back by the time it gets there, and
    // preferably not in a slow patch or out by the road edge. The shift eases in over the last 45 m before the row and out after it.

    /// <summary>Once per tick: the row and shift this bot lines up for (none when items are off, both slots are full or no row is near).</summary>
    private void BoxAimPlan(int i, Kart k)
    {
        k.BotBoxM = null;
        if (!ItemsOn || _boxRows.Length == 0 || DebugPlainBots) return;
        var q = _ki[i];
        if (q.Item[0] >= 0 && q.Item[1] >= 0) return;
        var m = k.M; float s = k.Tp.S;
        int row = -1; float ahead = BoxAimReach;
        for (int r = 0; r < _boxRows.Length; r++)
        {
            if (_boxRows[r].Piece != m.PieceIndex) continue;
            float a = RelAhead(m, _boxRows[r].S, s);
            if (a > 1.5f && a < ahead) { ahead = a; row = r; }
        }
        if (row < 0) return;
        var (_, rs, first, count) = _boxRows[row];
        var c = m.PositionAt(rs, 0f);
        var (px, pz) = BotLinePointRaw(k, m, rs);
        float plan = (px - c.X) * -c.Tz + (pz - c.Z) * c.Tx;          // the bot's planned offset at the row (+ right)
        var band = m.LineBand(rs);
        int eta = (int)(ahead / MathF.Max(Speed(k), 6f) * Hz);
        float best = float.NaN, cost = float.MaxValue;
        for (int b = first; b < first + count; b++)
        {
            if (_boxReady[b] > TickNo + eta) continue;                 // still down when the kart gets there
            float d = _boxSd[b].D, cst = MathF.Abs(d - plan);
            if (d < band.Lo - 0.6f || d > band.Hi + 0.6f) cst += 2.5f;   // out by the edge, where the lanes do not go
            if (InSlowPatch(m, rs, d, c.Half)) cst += 3f;
            if (cst < cost) { cost = cst; best = d; }
        }
        if (float.IsNaN(best) || MathF.Abs(best - plan) > 4.5f) return;
        float w = ahead <= 12f ? 1f : 1f - (ahead - 12f) / (BoxAimReach - 12f);
        k.BotBoxM = m; k.BotBoxS = rs; k.BotBoxShift = (best - plan) * w * w * (3f - 2f * w);
    }

    /// <summary>How far ahead (m) a bot starts lining up for a row of boxes.</summary>
    private const float BoxAimReach = 45f;

    /// <summary>A point of the bot's line moved sideways toward the box it lines up for (fully up to 6 m past the row, then easing back over 25 m).</summary>
    private (float X, float Z) BoxNudge(Kart k, RallyTrackModel m, float s, (float X, float Z) p)
    {
        if (k.BotBoxM != m) return p;
        float past = RelAhead(m, s, k.BotBoxS);
        float w = past <= 6f ? 1f : MathF.Max(0f, 1f - (past - 6f) / 25f);
        if (w <= 0f) return p;
        var c = m.PositionAt(s, 0f);
        float nx = -c.Tz, nz = c.Tx;
        float off = (p.X - c.X) * nx + (p.Z - c.Z) * nz, lim = c.Half - 1.1f;
        float to = Math.Clamp(off + k.BotBoxShift * w, -lim, lim) - off;
        return (p.X + nx * to, p.Z + nz * to);
    }

    /// <summary>A slow patch (slow strip or a slow surface zone) covers lateral offset <paramref name="d"/> within 4 m of <paramref name="s"/>.</summary>
    private bool InSlowPatch(RallyTrackModel m, float s, float d, float half)
    {
        float lat = d / MathF.Max(half, 0.01f);
        foreach (var e in StripsOf(m))
            if (!e.Boost && RelAhead(m, e.S0, s) < 4f && RelAhead(m, e.S1, s) > -4f && lat >= e.LatMin - 0.1f && lat <= e.LatMax + 0.1f) return true;
        return false;
    }
}
