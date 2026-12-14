namespace PartyElephant.Core.Minigames;

// The item play-test (PopOptions.ItemTest, or the server's --pop-itemtest switch through DevItemTest): every few seconds one kart is handed the
// next item (all 17, and the Snowball once more thrown backward) or talent (all 6) at a moment it can use it well, and uses it a second later, so the TV and the phone can be checked for
// every effect in one match. The steps are announced with an "itemTest" event (P = the kart, V = item id, or 100 + talent index) a second before
// the use, so the TV can frame the kart first. Other karts keep driving and fighting but do not use their own items. Off in practice.
public partial class JinglePop
{
    /// <summary>Server switch (--pop-itemtest): every match the default factory creates runs the item play-test.</summary>
    public static bool DevItemTest { get; set; }

    /// <summary>Ticks between two test steps, and from the announcement to the use.</summary>
    public const int ItemTestStepTicks = 5 * Hz + Hz / 2, ItemTestLeadTicks = Hz;
    /// <summary>Step code of the snowball thrown backward (the tester brakes as it throws at a rival behind it).</summary>
    public const int ItemTestBackThrow = 90;

    /// <summary>The order of the test: items, then the talents (100 + index), then the wind-up key (it needs a gremlin, so it comes last).
    /// <see cref="ItemTestBackThrow"/> = a Snowball thrown backward.</summary>
    public static readonly int[] ItemTestSteps =
    [
        PopItems.Snowball, ItemTestBackThrow, PopItems.TripleSnowball, PopItems.Robin, PopItems.CocoaTurbo, PopItems.PresentBomb, PopItems.EggnogSlick, PopItems.Fruitcake,
        PopItems.BaubleShield, PopItems.MirrorStar, PopItems.JackInBox, PopItems.HollyWreath, PopItems.SpareBalloon, PopItems.Firecrackers, PopItems.MistletoeMagnet,
        PopItems.SnowCannon, PopItems.TripleCocoa,
        100, 101, 102, 103, 104, 105, PopItems.WindUpKey,
    ];

    /// <summary>Name of a step code (an item name, "snowballBack", or "talent-" + the talent).</summary>
    public static string ItemTestName(int code) => code == ItemTestBackThrow ? "snowballBack"
        : code >= 100 ? "talent-" + (code - 100 < PopTalents.Ids.Length ? PopTalents.Ids[code - 100] : "?") : ItemName(code);

    private bool _itOn;
    private int _itStep, _itNext, _itKart = -1, _itUseAt, _itPresses, _itRetries, _itMisses;

    /// <summary>True while the item play-test runs.</summary>
    public bool ItemTestOn => _itOn;
    /// <summary>The kart index of the current step (-1 none), the step's code and the step number.</summary>
    public (int Kart, int Code, int Step) ItemTestNow => (_itKart, _itStep < ItemTestSteps.Length ? ItemTestSteps[_itStep] : -1, _itStep);

    private void ItemTestInit()
    {
        _itOn = (Options.ItemTest || DevItemTest) && !Practice;
        _itStep = 0; _itKart = -1; _itPresses = 0; _itRetries = 0; _itMisses = 0;
        if (!_itOn) return;
        // a longer, calmer match: every step needs karts left to hit, so four balloons each and no closing zone or Shake
        foreach (var k in _k) k.Balloons = MaxBalloons;
        _closings = []; _shakeAt = [];
        _itNext = (int)((Options.StartGraceSeconds + 2f) * Hz);
    }

    private void ItemTestTick()
    {
        if (!_itOn || _itStep >= ItemTestSteps.Length) return;
        int code = ItemTestSteps[_itStep];
        if (_itKart >= 0)
        {
            var k = _k[_itKart];
            if (TickNo < _itUseAt) return;
            if (_itPresses == 0)
            {
                // not used yet: wait up to half a second for the kart to land; knocked out or still flying: the step starts over with another kart
                if (k.State == KS.Alive && !k.Grounded && TickNo - _itUseAt < Hz / 2) return;
                if (k.State != KS.Alive || !k.Grounded) { Emit("itemTestRepick", _itKart, code); _itKart = -1; _itNext = TickNo; return; }
            }
            else if (k.State != KS.Alive) { EndStep(); return; }
            if (code >= 100)
            {
                if ((TickNo - _itUseAt) % (Hz / 4) != 0) return;
                OnTalentPressed(_itKart); _itPresses++;
                if (k.TalentCd > 0) EndStep();
                // 2 s of tries without a target (the switcheroo and the tow hook need one ahead, and it may have turned away): the step starts
                // over with another kart, at most three times
                else if (_itPresses >= 8)
                {
                    if (++_itMisses >= 3) EndStep();
                    else { Emit("itemTestRepick", _itKart, code); _itKart = -1; _itNext = TickNo; }
                }
                return;
            }
            // multi-charge items: one press every 0.6 s until the slot is empty (at most three); the backward throw brakes as it throws
            int item = code == ItemTestBackThrow ? PopItems.Snowball : code;
            // (a slot 2 holding the same item moves up after the use: the step still ends after the item's own charges)
            int charges = ItemCharges(item);
            if (k.Item[0] == item && _itPresses < charges && (TickNo - _itUseAt) % (int)(0.6f * Hz) == 0)
            {
                if (code == ItemTestBackThrow) { k.Brake = true; k.Accel = false; }
                OnItemPressed(_itKart); _itPresses++;
            }
            if (k.Item[0] != item || _itPresses >= charges) EndStep();
            return;
        }
        if (TickNo < _itNext) return;
        int pick = PickTester(code, _itRetries >= 12);
        if (pick < 0)
        {
            _itRetries++;
            _itNext = TickNo + Hz / 4;
            // nobody has been knocked out yet: the kart with the fewest balloons turns gremlin so the wind-up key has someone to wind up
            if (code == PopItems.WindUpKey && _itRetries == 8 && !_k.Any(g => g.State == KS.Gremlin)) MakeTestGremlin();
            // the wind-up key needs a gremlin: wait for one up to 20 s, then skip it
            if (_itRetries > (code == PopItems.WindUpKey ? 80 : 16)) { Emit("itemTestSkip", -1, code); _itStep++; _itRetries = 0; }
            return;
        }
        _itKart = pick; _itRetries = 0; _itPresses = 0;
        var kt = _k[pick];
        if (code >= 100) { kt.Talent = code - 100; kt.TalentCd = 0; }
        else
        {
            if (kt.Item[0] >= 0 && kt.Item[1] < 0) { kt.Item[1] = kt.Item[0]; kt.Charges[1] = kt.Charges[0]; kt.Roulette[1] = kt.Roulette[0]; }
            int item = code == ItemTestBackThrow ? PopItems.Snowball : code;
            kt.Item[0] = item; kt.Roulette[0] = 0;
            kt.Charges[0] = ItemCharges(item);
            if (code == PopItems.SpareBalloon && kt.Balloons >= MaxBalloons) kt.Balloons = MaxBalloons - 1;
        }
        _itUseAt = TickNo + ItemTestLeadTicks;
        Emit("itemTest", pick, code);
    }

    private void EndStep()
    {
        _itKart = -1; _itStep++; _itRetries = 0; _itMisses = 0;
        _itNext = TickNo + ItemTestStepTicks - ItemTestLeadTicks;
    }

    /// <summary>The kart that can show the item best right now: alive, not a ghost, with a rival where the item works (ahead for throws and boosts, behind
    /// for traps, near for guards and talents); the closest such rival wins. <paramref name="any"/>: after a few misses, any alive kart with a rival near.</summary>
    private void MakeTestGremlin()
    {
        int w = -1, alive = 0;
        for (int i = 0; i < N; i++)
        {
            if (_k[i].State != KS.Alive) continue;
            alive++;
            if (w < 0 || _k[i].Balloons <= _k[w].Balloons) w = i;
        }
        if (w < 0 || alive < 3) return;
        var k = _k[w];
        k.Balloons = 0; Knockout(w, -1, PopCause.Zone); BecomeGremlin(w, k);
    }

    private int PickTester(int code, bool any)
    {
        int best = -1; float bestD = float.MaxValue;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State != KS.Alive || k.GhostTicks > 0 || k.Inflate > 0 || !k.Grounded) continue;
            float d;
            if (code == PopItems.WindUpKey) { d = NearGremlin(k, 40f) ? 1f : float.MaxValue; }
            else if (any) d = NearestRival(i, out _);
            else switch (code)
            {
                case PopItems.Snowball:
                    { int t = FindTargetDir(i, k.Psi, SnowballAssist, 30f); d = t >= 0 ? DistTo(k, t) : float.MaxValue; if (d < 6f) d = float.MaxValue; break; }
                case ItemTestBackThrow:
                    { int t = FindTargetDir(i, k.Psi + MathF.PI, SnowballAssist, 25f); d = t >= 0 ? DistTo(k, t) : float.MaxValue; if (d < 4f) d = float.MaxValue; break; }
                case PopItems.TripleSnowball: case PopItems.SnowCannon: case PopItems.CocoaTurbo: case PopItems.TripleCocoa:
                    { int t = FindTarget(i, 0.3f, 30f); d = t >= 0 ? DistTo(k, t) : float.MaxValue; if (d < 6f) d = float.MaxValue; break; }
                case PopItems.Robin: case 103:
                    { int t = FindTarget(i, 0.6f, 40f); d = t >= 0 && DistTo(k, t) > 12f ? DistTo(k, t) : float.MaxValue; break; }
                case PopItems.Fruitcake:
                    { int t = FindTarget(i, 0.3f, 20f); d = t >= 0 && DistTo(k, t) > 5f ? DistTo(k, t) : float.MaxValue; break; }
                case PopItems.Firecrackers:
                    { int t = FindTarget(i, 0.25f, 15f); d = t >= 0 && DistTo(k, t) > 5f ? DistTo(k, t) : float.MaxValue; break; }
                case 105:
                    { int t = FindTarget(i, 0.6f, 35f); d = t >= 0 && DistTo(k, t) > 10f ? DistTo(k, t) : float.MaxValue; break; }
                case PopItems.PresentBomb: case PopItems.EggnogSlick: case PopItems.JackInBox:
                    d = RivalBehind(i, 16f); break;
                case 101: case 104:
                    { float n = NearestRival(i, out int c); d = c >= 2 && n < 11f ? n : float.MaxValue; break; }
                default:
                    { float n = NearestRival(i, out _); d = n < 18f ? n : float.MaxValue; break; }
            }
            if (d < bestD) { bestD = d; best = i; }
        }
        return bestD < float.MaxValue ? best : -1;
    }

    private float NearestRival(int i, out int within11)
    {
        var k = _k[i]; float best = float.MaxValue; within11 = 0;
        for (int j = 0; j < N; j++)
        {
            if (j == i || _k[j].State != KS.Alive || MathF.Abs(_k[j].Y - k.Y) > 2f) continue;
            float d = DistTo(k, j);
            if (d < 11f) within11++;
            best = MathF.Min(best, d);
        }
        return best;
    }

    private float RivalBehind(int i, float range)
    {
        var k = _k[i]; float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), best = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == i || o.State != KS.Alive || MathF.Abs(o.Y - k.Y) > 2f) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d < range && d > 3f && dx * fx + dz * fz < -0.5f * d) best = MathF.Min(best, d);
        }
        return best;
    }
}
