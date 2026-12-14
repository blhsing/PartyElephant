using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Dev hooks to review the item visuals (never active in a normal game).
/// <para><c>--rally-itemshots=DIR</c> (run with <c>--autoplay-humans=0 --hl-off</c>): a staged showcase on the TV side only. From
/// <c>--rally-itemshots-at</c> seconds into the race (default 14) it takes the kart in second place and, stage by stage, shows each item on it:
/// the kart effects (its Fx bits are overridden in the view), the flying items (fake <see cref="RallyProj"/>s moved round the kart, hitting it with
/// the real hit event effects) and the traps (on the road ahead). Each stage runs twice, from a close chase camera and from a wide broadcast
/// height, and saves <c>item_&lt;nn&gt;_&lt;stage&gt;_&lt;close|wide&gt;_&lt;a|b&gt;.png</c>, then the game quits. The sim is not touched.</para>
/// <para><c>--rally-itemfollow=DIR</c>: in a normal (bot) race, saves what the broadcast shows 0.3 s and 1.1 s after real item events.</para>
/// </summary>
public partial class RallyView
{
    private static readonly string[] IsStages =
    [
        "shield", "bell", "star", "frost", "splat", "tow", "dizzy", "orbit", "cocoa", "invuln",
        "snowball", "curling", "robin", "owl", "cane", "slick", "prank", "jack", "swap",
    ];
    private const double IsPass = 2.1, IsFlight = 1.7;

    private bool _isParsed;
    private string? _isDir, _ifDir;
    private int _isStage = -1, _isSubj = -1, _isOther = -1, _isShotNo, _ifCount;
    private double _isT, _ifLastAt = -10;
    private bool _isFired;
    private readonly HashSet<string> _isTaken = new();
    private Vector3 _isSpot, _isSpotFwd;
    private readonly List<(double At, string Name)> _ifShots = new();

    private bool ItemShotsOn => _isDir is not null && _isStage >= 0 && _isStage < IsStages.Length;

    private void ItemShotsParse()
    {
        if (_isParsed) return;
        _isParsed = true;
        _isDir = Args.Value("rally-itemshots");
        _ifDir = Args.Value("rally-itemfollow");
        if (_isDir is not null) { Directory.CreateDirectory(_isDir); Log.Info("rally", "itemshots: staged item showcase -> " + _isDir); }
        if (_ifDir is not null) { Directory.CreateDirectory(_ifDir); Log.Info("rally", "itemfollow: shots after item events -> " + _ifDir); }
    }

    private string IsStage => _isStage >= 0 && _isStage < IsStages.Length ? IsStages[_isStage] : "";
    private double IsPassT => _isT % IsPass;
    private int IsPassNo => (int)(_isT / IsPass);

    private void ItemShotsUpdate(double dt)
    {
        ItemShotsParse();
        ItemFollowUpdate();
        if (_isDir is null || _cur is null || _model is null) return;
        if (_isStage < 0)
        {
            if (_cur.Tm < (Args.Seconds("rally-itemshots-at") ?? 14)) return;
            IsBegin(0);
        }
        if (_isStage >= IsStages.Length) return;
        _isT += dt;
        if (_isT >= IsPass * 2)
        {
            IsBegin(_isStage + 1);
            if (_isStage >= IsStages.Length) { Log.Info("rally", "itemshots done"); App.Instance.Quit(); return; }
        }
        var s = Find(_isSubj);
        if (s is null || !s.Has) return;
        // the camera: close chase in the first pass, the wide broadcast height in the second; the traps are filmed on their spot
        var up = Vector3.Up;
        bool wide = IsPassNo == 1;
        bool trap = IsStage is "slick" or "prank" or "jack";
        Vector3 pos, look;
        if (trap)
        {
            var r = new Vector3(-_isSpotFwd.Z, 0, _isSpotFwd.X);
            pos = wide ? _isSpot - _isSpotFwd * 24f + r * 6f + up * 13f : _isSpot - _isSpotFwd * 6.5f + r * 3.2f + up * 2.4f;
            look = _isSpot + up * 0.5f;
        }
        else
        {
            var f = s.Fwd; var r = Right(f);
            pos = wide ? s.Pos - f * 22f + r * 7f + up * 14f : s.Pos - f * 8.5f + r * 3.2f + up * 3.0f;
            look = s.Pos + f * (wide ? 4f : 1.5f) + up * 0.9f;
        }
        pos.Y = Math.Max(pos.Y, _scene!.Terrain.Height(pos.X, pos.Z) + 1.2f);
        _cam.Fov = wide ? 50 : 55;
        _cam.LookAtFromPosition(pos, look, up);
        _cPos = pos; _cLook = look; _cAim = look; _cEye = pos;

        // events of the flying items and the swap
        double pt = IsPassT;
        if (!_isFired && pt >= IsFlight)
        {
            _isFired = true;
            int other = _isOther;
            switch (IsStage)
            {
                case "snowball": IsEvent("itemHit", _isSubj, other, RallyItems.Snowball); break;
                case "curling": if (Find(other) is { } o1) IsEvent("itemHit", o1.Id, _isSubj, RallyItems.CurlingStone); break;
                case "robin": IsEvent("itemHit", _isSubj, other, RallyItems.Robin); break;
                case "owl": IsEvent("itemHit", _isSubj, other, RallyItems.SnowOwl); IsEvent("owlDive", _isSubj, other, RallyItems.SnowOwl); break;
                case "cane": IsEvent("catch", _isSubj, -1, RallyItems.CandyCane); break;
                case "prank": IsEvent("smashTrap", _isSubj, other, RallyItems.PrankPresent); break;
                case "shield": IsEvent("block", _isSubj, other, RallyItems.Snowball); break;
            }
        }
        if (IsStage == "swap" && pt >= 0.5 && pt - dt < 0.5) IsEvent("swap", _isSubj, _isOther, RallyItems.GiftSwap);
        if (IsStage == "frost" && pt < dt * 1.5) IsEvent("itemUse", _isOther, -1, RallyItems.Blizzard);
        if (IsStage == "splat" && pt < dt * 1.5) IsEvent("splat", _isSubj, _isOther, RallyItems.PuddingSplat);
        if (IsStage == "bell" && pt < dt * 1.5) IsEvent("itemUse", _isSubj, -1, RallyItems.GoldenBell);
        if (IsStage == "star" && pt < dt * 1.5) IsEvent("itemUse", _isSubj, -1, RallyItems.ShootingStar);

        // the screenshots: in flight (a) and just after the hit (b)
        foreach (var (at, tag) in new[] { (1.0, "a"), (IsFlight + 0.17, "b") })
        {
            string key = $"{_isStage}_{IsPassNo}_{tag}";
            if (pt >= at && !_isTaken.Contains(key))
            {
                _isTaken.Add(key);
                string path = Path.Combine(_isDir, $"item_{_isStage:00}_{IsStage}_{(wide ? "wide" : "close")}_{tag}.png");
                Screenshot.Instance.SaveTo(path);
                _isShotNo++;
            }
        }
    }

    private void IsBegin(int stage)
    {
        _isStage = stage; _isT = 0; _isFired = false;
        if (stage >= IsStages.Length) return;
        var order = _list.Where(k => k.Has && k.State is 0 or 1).OrderBy(k => k.Place).ToList();
        if (order.Count < 2) return;
        var subj = order[Math.Min(1, order.Count - 1)];
        _isSubj = subj.Id; _isOther = order[0].Id;
        var f = subj.Fwd;
        var ahead = subj.Pos + f * 30f;
        var tp = _model!.Project(ahead.X, ahead.Z, subj.Seg);
        var c = _model.PositionAt(tp.S, Math.Clamp(tp.D, -2f, 2f));
        _isSpot = new Vector3(c.X, c.Y, c.Z);
        _isSpotFwd = new Vector3(c.Tx, 0, c.Tz).Normalized();
        Log.Info("rally", $"itemshots: stage {stage} {IsStages[stage]} on {subj.Name} (place {subj.Place})");
    }

    private void IsEvent(string kind, int p, int q, int item)
    {
        if (_cur is null) return;
        ItemsOnEvent(new FrameEvent(_cur.T, kind, p, item, q, 12f), _cur);
    }

    /// <summary>The staged effect bits of a kart (the subject; the Blizzard frosts everyone near).</summary>
    private void ItemShotsFx(K k, ref int fx, ref int tg)
    {
        if (!ItemShotsOn) return;
        bool subj = k.Id == _isSubj;
        string st = IsStage;
        if (st == "frost" && (subj || (Find(_isSubj) is { } s && (s.Pos - k.Pos).Length() < 40f && k.Id != _isOther))) { fx |= RallyItems.FxFrost; return; }
        if (!subj) return;
        double pt = IsPassT;
        fx |= st switch
        {
            "shield" => pt < IsFlight ? RallyItems.FxShield : 0,
            "bell" => RallyItems.FxBell | RallyItems.FxBoostItem,
            "star" => RallyItems.FxStar,
            "splat" => RallyItems.FxSplat,
            "tow" => RallyItems.FxTow,
            "dizzy" => RallyItems.FxDizzy,
            "orbit" => 3 << RallyItems.FxOrbitShift,
            "cocoa" => RallyItems.FxBoostItem,
            "invuln" => RallyItems.FxInvuln,
            "snowball" or "robin" or "owl" => pt >= IsFlight ? RallyItems.FxDizzy : 0,
            "jack" => 0,
            _ => 0,
        };
        if (st == "tow") tg = _isOther;
    }

    /// <summary>The staged items in play (added to the frame's).</summary>
    private void ItemShotsInject(List<RallyProj> pj)
    {
        if (!ItemShotsOn) return;
        var s = Find(_isSubj);
        if (s is null || !s.Has) return;
        double pt = IsPassT;
        float w = (float)Math.Clamp(pt / IsFlight, 0, 1);
        var up = Vector3.Up; var f = s.Fwd; var r = Right(f);
        void Add(int ty, int owner, Vector3 p, Vector3 dir, int? tg = null) =>
            pj.Add(new RallyProj(ty, owner, p.X, p.Y, p.Z, Mathf.Atan2(dir.X, -dir.Z), w * 0.9f, tg));
        string st = IsStage;
        if (st is "slick" or "prank" or "jack")
        {
            int ty = st == "slick" ? RallyItems.PjSlick : st == "prank" ? RallyItems.PjPrank : RallyItems.PjJack;
            if (st == "slick" || pt < IsFlight) pj.Add(new RallyProj(ty, _isOther, _isSpot.X, _isSpot.Y, _isSpot.Z, 0, 0.05f + w * 0.1f));
            return;
        }
        if (pt >= IsFlight) return;
        switch (st)
        {
            case "snowball": Add(RallyItems.PjSnowball, _isOther, s.Pos - f * (16f * (1 - w)) + r * (1 - w) * 1.5f + up * 0.95f, f); break;
            case "curling": Add(RallyItems.PjCurling, _isSubj, s.Pos + f * (3f + w * 20f) + r * Mathf.Sin(w * 3f) * 1.5f + up * 0.3f, f); break;
            case "robin": Add(RallyItems.PjRobin, _isOther, s.Pos - f * (18f * (1 - w)) + r * Mathf.Sin(w * 6f) * 2f + up * 1.5f, f, _isSubj); break;
            case "owl": Add(RallyItems.PjOwl, _isOther, s.Pos - f * (32f * (1 - w)) + up * (1.3f + 7f * Mathf.Sqrt(1 - w)), f + up * (w > 0.6f ? -0.5f : 0f), _isSubj); break;
            case "cane": Add(RallyItems.PjCandyCane, _isSubj, s.Pos + f * (2.5f + Mathf.Sin(Mathf.Pi * w) * 15f) + up * 1.0f, f); break;
        }
    }

    // ------------------------------------------------------------------ follow real item events

    /// <summary>A real item event (called for every event): schedules two shots of the broadcast after it.</summary>
    private void ItemFollowEvent(FrameEvent e)
    {
        if (_ifDir is null || _ifCount >= 120) return;
        if (e.K is not ("itemUse" or "itemHit" or "owlDive" or "swap" or "block" or "frost" or "splat" or "smashTrap")) return;
        if (Age - _ifLastAt < 2.2 && e.K is not ("owlDive" or "swap")) return;
        _ifLastAt = Age;
        int item = (int)(e.V ?? -1);
        string name = $"follow_{_ifCount:000}_{e.K}_{(item >= 0 && item < RallyItems.Names.Length ? RallyItems.Names[item] : "x")}";
        _ifShots.Add((Age + 0.3, name + "_a")); _ifShots.Add((Age + 1.1, name + "_b"));
        _ifCount++;
        Log.Info("rally", $"itemfollow: {e.K} p={Find(e.P)?.Name ?? "-"} q={Find(e.Q ?? -1)?.Name ?? "-"} item={item} r={e.R}");
    }

    private void ItemFollowUpdate()
    {
        if (_ifDir is null) return;
        for (int i = _ifShots.Count - 1; i >= 0; i--)
        {
            if (Age < _ifShots[i].At) continue;
            Screenshot.Instance.SaveTo(Path.Combine(_ifDir, _ifShots[i].Name + ".png"));
            _ifShots.RemoveAt(i);
        }
    }
}
