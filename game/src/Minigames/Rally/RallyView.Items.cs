using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Rally;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Jingle Rally's items on the TV (JingleRally.Items.cs on the wire): everything in play (<see cref="RallyItemsLayer"/>, interpolated at the render tick
/// like the karts), the effects on each kart (<see cref="RallyKartFx"/>, from its <c>Fx</c> bits; the blink after a hit here), the moments of the item
/// events (bursts, the Blizzard's sweep of snow over the picture, the swap, the owl's dive, sounds and ticker lines), the highlight mapping
/// (<see cref="RallyItemMap"/>) and the same items and effects in the instant replays and the reel (a history of the item frames by sim time).
/// Split screen: a player whose kart is splatted gets pudding over their cell.
/// </summary>
public partial class RallyView
{
    private RallyItemsLayer? _items, _itemsR;
    private readonly MgTrack<RallyProj[]> _pjHist = new(24);
    private readonly Dictionary<int, RallyKartFx> _kfx = new(), _kfxR = new();
    private readonly Dictionary<int, int> _kartFx = new();
    private readonly List<RallyProj> _pjNow = new(), _pjRep = new();
    private Node3D? _itemWorld;
    private bool _itemsSeen;
    private int _itemsRepSeg = -1;

    /// <summary>One item frame for the replays: sim seconds, the items in play, and per kart (list order) the effect bits and tow target.</summary>
    private readonly record struct ItemSnap(double T, RallyProj[] Pj, int[] Fx, int[] Tg);
    private readonly List<ItemSnap> _itemHist = new();
    private const int ItemHistMax = 14000;      // about 7 minutes at 30 frames a second

    private ColorRect? _blizzTint;
    private float _blizzT;
    private Vector3 _blizzWind = new(1, 0, 0);
    private readonly Dictionary<int, RallySplatOverlay> _splatCells = new();

    // ------------------------------------------------------------------ frames

    /// <summary>Every accepted sim frame: the items for the interpolation and the replay history.</summary>
    private void ItemsRecord(RallyFrame f)
    {
        var pj = f.Pj ?? [];
        _pjHist.Push(f.T, pj);
        if (!_itemsSeen)
        {
            if (pj.Length > 0 || f.Ib is not null) _itemsSeen = true;
            else foreach (var rk in f.K) if (rk.Ix is not null || rk.It is not null) { _itemsSeen = true; break; }
            if (!_itemsSeen) return;
        }
        var fx = new int[_list.Count]; var tg = new int[_list.Count];
        foreach (var rk in f.K)
        {
            if (!_byId.TryGetValue(rk.Id, out var k) || k.Index >= fx.Length) continue;
            fx[k.Index] = rk.Ix ?? 0; tg[k.Index] = rk.Tg ?? -1;
        }
        _itemHist.Add(new ItemSnap(f.T / 60.0, pj, fx, tg));
        if (_itemHist.Count > ItemHistMax) _itemHist.RemoveRange(0, 2000);
    }

    /// <summary>The items between two frames: each item of <paramref name="b"/> eased from its match in <paramref name="a"/> (same type and owner, nearest).</summary>
    private static void LerpProj(RallyProj[] a, RallyProj[] b, float al, List<RallyProj> dst)
    {
        dst.Clear();
        Span<bool> used = a.Length <= 128 ? stackalloc bool[a.Length] : new bool[a.Length];
        foreach (var q in b)
        {
            int best = -1; float bd = 15f * 15f;
            for (int i = 0; i < a.Length; i++)
            {
                if (used[i] || a[i].Ty != q.Ty || a[i].O != q.O) continue;
                float dx = a[i].X - q.X, dy = a[i].Y - q.Y, dz = a[i].Z - q.Z, d = dx * dx + dy * dy + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0 || al >= 1f) { dst.Add(q); continue; }
            used[best] = true;
            var p = a[best];
            dst.Add(q with { X = p.X + (q.X - p.X) * al, Y = p.Y + (q.Y - p.Y) * al, Z = p.Z + (q.Z - p.Z) * al, H = Mathf.LerpAngle(p.H, q.H, al), A = p.A + (q.A - p.A) * al });
        }
    }

    // ------------------------------------------------------------------ per display frame

    private void ItemsDraw(double dt)
    {
        if (_scene is null || _cur is null) return;
        ItemShotsUpdate(dt);
        if (!_itemsSeen && !ItemShotsOn) return;
        uint live = _hlSceneReady ? LiveLayer : 1u;
        if (_items is null)
        {
            _itemWorld = new Node3D { Name = "ItemWorld" };
            _world.AddChild(_itemWorld);
            _items = new RallyItemsLayer(live) { KartPos = id => Find(id) is { Has: true } k ? k.Pos : null };
            _world.AddChild(_items);
            Log.Info("rally", "items layer on");
        }
        _items.CameraPos = _split ? null : _cam.GlobalPosition;

        // the items at the render tick
        _pjNow.Clear();
        if (_pjHist.Sample(Clock.RenderTick, out var pa, out var pb, out float al)) LerpProj(pa ?? [], pb ?? [], al, _pjNow);
        ItemShotsInject(_pjNow);
        _items.Update(_pjNow, Age, dt);

        // the kart effects
        double rt = Clock.RenderTick;
        foreach (var k in _list)
        {
            if (!k.Has) continue;
            int fx = 0; int tg = -1;
            if (k.Hist.Sample(rt, out var ka, out var kb, out float kal)) { var s = kal < 0.5f ? ka : kb; fx = s.Ix ?? 0; tg = s.Tg ?? -1; }
            ItemShotsFx(k, ref fx, ref tg);
            _kartFx[k.Id] = fx;
            bool gone = k.State is 4 or 6 || !k.Root.Visible;
            if (fx == 0 && !_kfx.ContainsKey(k.Id)) continue;
            if (!_kfx.TryGetValue(k.Id, out var kf)) _kfx[k.Id] = kf = new RallyKartFx(k.Root, _itemWorld!, live, _items.P, k.Rig.FlashParts, k.Model.Seat, k.Model.Exhaust);
            if (gone) { kf.Hide(); continue; }
            Vector3? towTo = (fx & RallyItems.FxTow) != 0 && Find(tg) is { Has: true } tk ? tk.Pos : null;
            kf.Apply(fx, towTo, Age, (float)dt, CamDist(k.Pos), k.Fwd * k.Speed);
            // the blink after a hit (the respawn ghost blink is Interpolate's; this one is faster and brighter)
            if ((fx & RallyItems.FxInvuln) != 0) SetFlash(k.Rig, Mathf.Sin((float)Age * 34f) > 0.1f ? 0.5f : 0f);
        }

        ItemsBlizzard(dt);
        ItemsReplay(dt);
        if (_split) ItemsSplatCells(dt);
    }

    // ------------------------------------------------------------------ replays

    /// <summary>The items and kart effects of the replay on screen, from the history at the clip time (replay copies on the replay layer).</summary>
    private void ItemsReplay(double dt)
    {
        bool shown = ReplayShown && _itemHist.Count > 0;
        if (!shown)
        {
            if (_itemsRepSeg != -1)
            {
                _itemsRepSeg = -1;
                _itemsR?.Reset();
                _itemsR?.Update(Array.Empty<RallyProj>(), Age, dt, false);
                foreach (var f in _kfxR.Values) f.Hide();
            }
            return;
        }
        if (_itemsR is null)
        {
            _itemsR = new RallyItemsLayer(ReplayLayer, 700);
            _world.AddChild(_itemsR);
            _itemsR.KartPos = id => _rk.TryGetValue(id, out var r) && r.Root.Visible ? r.Root.GlobalPosition : null;
        }
        int seg = _rd.SegmentIndex * 1000 + (_rd.Info?.Reel == true ? 1 : 0) + (_rd.Segment?.Clip.Event.Actor ?? 0) * 7;
        if (seg != _itemsRepSeg) { _itemsRepSeg = seg; _itemsR.Reset(); }
        double ct = _rd.ClipTime;
        int hi = _itemHist.Count - 1, lo = 0;
        while (lo < hi) { int mid = (lo + hi + 1) / 2; if (_itemHist[mid].T <= ct) lo = mid; else hi = mid - 1; }
        var a = _itemHist[lo];
        var b = lo + 1 < _itemHist.Count ? _itemHist[lo + 1] : a;
        float al = b.T > a.T ? (float)Math.Clamp((ct - a.T) / (b.T - a.T), 0, 1) : 1f;
        if (ct < a.T - 0.5 || ct > b.T + 0.5) _pjRep.Clear();
        else LerpProj(a.Pj, b.Pj, al, _pjRep);
        _itemsR.CameraPos = _cam.GlobalPosition;
        _itemsR.Update(_pjRep, Age, dt);
        var snap = al < 0.5f ? a : b;
        foreach (var k in _list)
        {
            if (!_rk.TryGetValue(k.Id, out var rk)) continue;
            int fx = k.Index < snap.Fx.Length && Math.Abs(ct - snap.T) < 0.5 ? snap.Fx[k.Index] : 0;
            if (fx == 0 && !_kfxR.ContainsKey(k.Id)) continue;
            if (!_kfxR.TryGetValue(k.Id, out var kf)) _kfxR[k.Id] = kf = new RallyKartFx(rk.Root, _itemWorld!, ReplayLayer, _itemsR.P, rk.Rig.FlashParts, k.Model.Seat, k.Model.Exhaust);
            if (!rk.Root.Visible) { kf.Hide(); continue; }
            int tg = k.Index < snap.Tg.Length ? snap.Tg[k.Index] : -1;
            Vector3? towTo = (fx & RallyItems.FxTow) != 0 && _rk.TryGetValue(tg, out var trk) ? trk.Root.GlobalPosition : null;
            var fwd = -rk.Root.GlobalBasis.Z;
            kf.Apply(fx, towTo, Age, (float)dt, (rk.Root.GlobalPosition - _cam.GlobalPosition).Length(), new Vector3(fwd.X, 0, fwd.Z).Normalized() * 20f);
            SetFlash(rk.Rig, (fx & RallyItems.FxInvuln) != 0 && Mathf.Sin((float)Age * 34f) > 0.1f ? 0.5f : 0f);
        }
    }

    // ------------------------------------------------------------------ the Blizzard's sweep

    /// <summary>A gust of snow across the picture: a white-blue veil over the screen and snow driven sideways through the shot.</summary>
    private void ItemsBlizzard(double dt)
    {
        if (_blizzT <= 0) { if (_blizzTint is not null) _blizzTint.Visible = false; return; }
        _blizzT = Math.Max(0, _blizzT - (float)dt);
        const float dur = 2.8f;
        float u = 1f - _blizzT / dur;
        float env = Mathf.Clamp(u / 0.12f, 0, 1) * Mathf.Clamp(_blizzT / 0.9f, 0, 1);
        if (_blizzTint is null)
        {
            _blizzTint = new ColorRect { Name = "BlizzardVeil", MouseFilter = Control.MouseFilterEnum.Ignore, Color = new Color(0.86f, 0.94f, 1f, 0) };
            _blizzTint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            Hud2D.AddChild(_blizzTint);
            Hud2D.MoveChild(_blizzTint, 0);
        }
        _blizzTint.Visible = !ReplayShown;
        _blizzTint.Color = new Color(0.86f, 0.94f, 1f, 0.3f * env);
        // snow driven through the shot, around what the camera looks at (or each player's camera)
        var cams = new List<(Vector3 Eye, Vector3 Look)>();
        if (_split) foreach (var c in _cells) cams.Add((c.Cam.GlobalPosition, c.Look));
        else cams.Add((_cam.GlobalPosition, _cAim));
        foreach (var (eye, look) in cams)
        {
            var fwd = look - eye; fwd.Y = 0; float dist = Math.Max(4f, fwd.Length()); fwd /= dist;
            var right = new Vector3(-fwd.Z, 0, fwd.X);
            int n = (int)(8 * env) + 1;
            for (int i = 0; i < n; i++)
            {
                float along = Fx.Rand(0.15f, 1.4f) * dist;
                var p = eye + fwd * along + right * Fx.Rand(-0.9f, 0.9f) * (6f + along * 0.8f) + Vector3.Up * Fx.Rand(-1f, 5f);
                Fx.Emit(MgParticles.Shape.Flake, p, _blizzWind * Fx.Rand(14f, 22f) + Vector3.Down * 2f, Colors.White, Fx.Rand(0.8f, 1.3f), Fx.Rand(0.25f, 0.45f), 0.2f, 0f, 0.2f, Fx.Rand(-6, 6));
            }
            if (Fx.Rand(0, 1) < env * 0.7f)
            {
                var p = eye + fwd * Fx.Rand(0.4f, 1.2f) * dist + right * Fx.Rand(-1f, 1f) * dist * 0.6f;
                Fx.Emit(MgParticles.Shape.Puff, p, _blizzWind * Fx.Rand(10f, 16f), new Color("F2F8FF"), 1.4f, 2f, 5f, 0f, 0.3f, 0, 0.4f);
            }
        }
    }

    // ------------------------------------------------------------------ split screen: pudding over the player's own picture

    private void ItemsSplatCells(double dt)
    {
        for (int i = 0; i < _cells.Count; i++)
        {
            var c = _cells[i];
            bool on = _kartFx.TryGetValue(c.Kart.Id, out int fx) && (fx & RallyItems.FxSplat) != 0;
            if (!_splatCells.TryGetValue(i, out var o))
            {
                if (!on) continue;
                o = new RallySplatOverlay { MouseFilter = Control.MouseFilterEnum.Ignore };
                o.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                _grid!.CellOverlay(i).AddChild(o);
                _grid.CellOverlay(i).MoveChild(o, 0);
                _splatCells[i] = o;
            }
            o.Target = on ? 1f : 0f;
            o.Step((float)dt);
        }
    }

    // ------------------------------------------------------------------ events

    private static readonly Color Cocoa = new("8A5A3C");

    /// <summary>The item events: effects where they happen, sounds, ticker lines (the highlight layer gets them through <see cref="HlItem"/>).</summary>
    private void ItemsOnEvent(FrameEvent e, RallyFrame f)
    {
        ItemFollowEvent(e);
        var k = Find(e.P);
        var q = Find(e.Q ?? -1);
        int item = (int)(e.V ?? -1);
        var up = Vector3.Up;
        switch (e.K)
        {
            case "item":
                if (k is not null && Near(k.Pos, 50)) { Mg.Sfx("gift_reveal", -9, 1.3f, 0.12); Fx.Sparks(k.Pos + up * 1.8f, Mg.Gold, 8, 2.5f, 0.2f, 0.5f); }
                return;
            case "itemUse":
                if (k is null) return;
                ItemCall(e, k);
                if (Near(k.Pos, RallyItemMap.Big(item) ? 400 : 80)) { var (id, db, pitch) = RallyItemMap.UseSound(item); Mg.Sfx(id, db, pitch, 0.1); }
                if (!Near(k.Pos, 120) && item != RallyItems.Blizzard) return;
                switch (item)
                {
                    case RallyItems.Blizzard:
                        _blizzT = 2.8f;
                        _blizzWind = Right(k.Fwd) * (Fx.Rand(0, 1) < 0.5f ? 1 : -1) + k.Fwd * 0.3f;
                        Fx.Emit(MgParticles.Shape.Ring, k.Pos + up, Vector3.Zero, new Color("CFEFFF"), 0.5f, 1f, 9f, alpha: 0.9f);
                        Mg.Sfx("glider_whoosh", -3, 0.6f, 0.2);
                        break;
                    case RallyItems.ShootingStar:
                        Fx.Emit(MgParticles.Shape.Sparkle, k.Pos + up, Vector3.Zero, Colors.White, 0.25f, 1f, 5f);
                        Fx.Emit(MgParticles.Shape.Ring, k.Pos + up, Vector3.Zero, Mg.Gold, 0.4f, 1f, 6f, alpha: 0.9f);
                        for (int i = 0; i < 14; i++) Fx.Emit(MgParticles.Shape.Star, k.Pos + up, Fx.RandDir() * Fx.Rand(3f, 7f) + up * 2f, Color.FromHsv(i / 14f, 0.55f, 1f), 0.8f, 0.5f, 0.1f, 3f, 1.5f, Fx.Rand(-8, 8));
                        HlFlare(k.Pos + up, 0.8f);
                        break;
                    case RallyItems.GoldenBell:
                        Fx.Emit(MgParticles.Shape.Ring, k.Pos + up, Vector3.Zero, Mg.Gold, 0.45f, 1f, 6f, alpha: 0.9f);
                        Fx.Confetti(k.Pos + up * 2.5f, 18, 5f, 0.6f, 0.8f);
                        HlFlare(k.Pos + up * 2, 0.6f);
                        break;
                    case RallyItems.CocoaTurbo or RallyItems.TripleCocoa:
                        Fx.Emit(MgParticles.Shape.Ring, k.Exhaust, Vector3.Zero, new Color("D9A066"), 0.3f, 0.4f, 2.6f, alpha: 0.8f);
                        for (int i = 0; i < 8; i++) Fx.Emit(MgParticles.Shape.Puff, k.Exhaust, -k.Fwd * Fx.Rand(2f, 5f) + up * Fx.Rand(0.5f, 2f) + k.Fwd * k.Speed * 0.5f, i % 2 == 0 ? Cocoa : new Color("F3E3CC"), 0.7f, 0.4f, 1.3f, -1f, 2f, 0, 0.8f);
                        break;
                    case RallyItems.PuddingSplat:
                        for (int i = 0; i < 18; i++) Fx.Emit(MgParticles.Shape.Dot, k.Pos + up * 1.2f, k.Fwd * (k.Speed + Fx.Rand(8f, 18f)) + Fx.RandDir() * 2f + up * Fx.Rand(2f, 5f), i % 4 == 0 ? new Color("F6E6B0") : new Color("4A2716"), 1.0f, 0.3f, 0.2f, 6f, 0.2f);
                        break;
                    case RallyItems.Mistletoe:
                        Fx.Sparks(k.Pos + up * 2.2f, new Color("B8F27A"), 12, 3f, 0.22f, 0.6f);
                        break;
                    case RallyItems.BaubleShield:
                        Fx.Sparks(k.Pos + up * 1.4f, new Color("CFF0FF"), 10, 3f, 0.22f, 0.6f);
                        break;
                }
                return;
            case "itemHit":
                if (k is null) return;
                ItemCall(e, k);
                if (item == RallyItems.GiftSwap) return;
                if (!Near(k.Pos, 120)) return;
                {
                    var hp = k.Pos + up * 0.9f;
                    Fx.Hit(hp, 1.4f, 6);
                    ItemHitBurst(item, hp, k);
                    k.Bounce.Kick(-0.45f, 0.35f, Fx.Rand(-0.7f, 0.7f));
                    if (Near(k.Pos, 80)) { var (id, db, pitch) = RallyItemMap.HitSound(item); Mg.Sfx(id, db, pitch, 0.08); }
                    if (Near(k.Pos, 40)) Shake(0.28f);
                    HlFlare(hp, 0.7f);
                }
                return;
            case "block":
                if (k is null) return;
                ItemCall(e, k);
                if (!Near(k.Pos, 100)) return;
                {
                    bool glass = _kfx.ContainsKey(k.Id) && _kartFx.TryGetValue(k.Id, out int fx0) && (fx0 & RallyItems.FxShield) != 0;
                    var hp = k.Pos + up * 1.0f;
                    Fx.Emit(MgParticles.Shape.Sparkle, hp, Vector3.Zero, Colors.White, 0.22f, 0.8f, 4f);
                    Fx.Emit(MgParticles.Shape.Ring, hp, Vector3.Zero, glass ? new Color("9FE0FF") : Colors.White, 0.4f, 1f, 5f, alpha: 0.95f);
                    if (glass) for (int i = 0; i < 26; i++) Fx.Emit(MgParticles.Shape.Confetti, hp + Fx.RandDir() * 1.4f, Fx.RandDir() * Fx.Rand(3f, 7f) + up * 2f, i % 3 == 0 ? Colors.White : new Color("A8E4FF"), 1.0f, 0.24f, 0.16f, 8f, 1.2f, Fx.Rand(-14, 14));
                    else Fx.Puff(hp, 1.3f, 8, new Color("F6FAFF"));
                    Mg.Sfx(glass ? "platform_crumble" : "bump", -5, glass ? 1.6f : 1.3f, 0.1);
                }
                return;
            case "splat":
                if (k is null || !Near(k.Pos, 100)) return;
                for (int i = 0; i < 14; i++) Fx.Emit(MgParticles.Shape.Dot, k.Pos + up * 1.3f, Fx.RandDir() * Fx.Rand(2f, 5f) + up * 2f + k.Fwd * k.Speed, i % 3 == 0 ? new Color("F6E6B0") : new Color("4A2716"), 0.7f, 0.26f, 0.16f, 9f, 0.5f);
                if (Near(k.Pos, 60)) Mg.Sfx("cube_land", -6, 1.4f, 0.1);
                return;
            case "frost":
                if (k is null || !Near(k.Pos, 120)) return;
                Fx.Puff(k.Pos + up * 0.8f, 1.4f, 7, new Color("EAF6FF"));
                for (int i = 0; i < 6; i++) Fx.Emit(MgParticles.Shape.Sparkle, k.Pos + up * 0.9f + Fx.RandDir() * 1.2f, Vector3.Zero, new Color("BFE8FF"), 0.4f, 0.5f, 0.05f);
                return;
            case "swap":
                if (k is null || q is null) return;
                ItemCall(e, k);
                foreach (var x in new[] { k, q })
                {
                    Fx.Emit(MgParticles.Shape.Ring, x.Pos + up, Vector3.Zero, Mg.Gold, 0.45f, 1f, 6f, alpha: 0.9f);
                    Fx.Confetti(x.Pos + up * 1.5f, 22, 5f, 0.7f, 0.9f);
                    Fx.Puff(x.Pos + up * 0.6f, 1.2f, 6, new Color("FFF4DA"));
                }
                {
                    // a ribbon of sparkle arcing between the two places
                    var a = k.Pos + up * 1.2f; var b = q.Pos + up * 1.2f;
                    var mid = (a + b) * 0.5f + up * (3f + (b - a).Length() * 0.2f);
                    for (int i = 0; i <= 24; i++)
                    {
                        float u = i / 24f;
                        var p = a.Lerp(mid, u).Lerp(mid.Lerp(b, u), u);
                        Fx.Emit(MgParticles.Shape.Sparkle, p, Vector3.Zero, i % 2 == 0 ? Mg.Gold : Mg.Red, 0.5f + u * 0.3f, 0.55f, 0.08f);
                    }
                }
                if (Near(k.Pos, 200) || Near(q.Pos, 200)) Mg.Sfx("steal_whoosh", -3, 1f, 0.2);
                HlFlare(k.Pos + up, 0.7f);
                return;
            case "slingshot":
                if (k is null) return;
                ItemCall(e, k);
                if (!Near(k.Pos, 90)) return;
                Fx.Emit(MgParticles.Shape.Ring, k.Pos + up, Vector3.Zero, new Color("B8F27A"), 0.35f, 0.8f, 4f, alpha: 0.85f);
                Fx.Sparks(k.Pos + up, new Color("D8FFA0"), 14, 5f, 0.22f, 0.5f);
                Mg.Sfx("dash_whoosh", -5, 1.2f, 0.15);
                return;
            case "owlDive":
                if (k is null) return;
                ItemCall(e, k);
                if (Near(k.Pos, 200)) Mg.Sfx("crowd_ooh", -6, 1f, 0.5);
                if (!Near(k.Pos, 120)) return;
                {
                    var hp = k.Pos + up * 1.0f;
                    Fx.Hit(hp, 2.2f, 10);
                    Fx.Emit(MgParticles.Shape.GroundRing, k.Pos + up * 0.2f, Vector3.Zero, new Color("CFEFFF"), 0.6f, 2f, 12f, alpha: 0.9f);
                    Fx.Puff(hp, 2.4f, 12, new Color("F6FAFF"));
                    for (int i = 0; i < 20; i++) Fx.Emit(MgParticles.Shape.Flake, hp, Fx.RandDir() * Fx.Rand(3f, 9f) + up * 3f, Colors.White, 1.3f, 0.35f, 0.18f, 4f, 1.5f, Fx.Rand(-6, 6));
                    Mg.Sfx("bump_big", -2, 0.75f, 0.1);
                    if (Near(k.Pos, 60)) Shake(0.5f);
                    HlFlare(hp, 1f);
                }
                return;
            case "catch":
                if (k is not null && Near(k.Pos, 70)) { Fx.Sparks(k.Pos + up * 1.4f, new Color("FF4058"), 10, 3f, 0.2f, 0.45f); Mg.Sfx("ui_join_pop", -8, 1.3f, 0.1); }
                return;
            case "smashTrap":
                if (k is null || !Near(k.Pos, 90)) return;
                Fx.Hit(k.Pos + up * 0.6f, 1.2f, 5);
                Fx.Confetti(k.Pos + up * 0.8f, 20, 6f, 0.8f, 0.9f);
                Mg.Sfx("gift_paper_rip", -5, 1.2f, 0.1);
                return;
        }
    }

    /// <summary>The item-coloured part of a hit: snow for the snowballs, granite chips, red feathers, candy shards, a splash of eggnog, confetti...</summary>
    private void ItemHitBurst(int item, Vector3 p, K k)
    {
        var up = Vector3.Up;
        switch (item)
        {
            case RallyItems.Snowball or RallyItems.SnowballTrio:
                Fx.Puff(p, 1.6f, 9, new Color("F6FAFF"));
                for (int i = 0; i < 14; i++) Fx.Emit(MgParticles.Shape.Dot, p, Fx.RandDir() * Fx.Rand(3f, 7f) + up * 2f, Colors.White, 0.7f, 0.2f, 0.12f, 12f, 0.5f);
                break;
            case RallyItems.CurlingStone:
                Fx.Sparks(p, Colors.White, 14, 7f, 0.24f, 0.45f);
                Fx.Puff(p, 1.2f, 6, new Color("DCE4EC"));
                break;
            case RallyItems.Robin:
                for (int i = 0; i < 16; i++) Fx.Emit(MgParticles.Shape.Confetti, p, Fx.RandDir() * Fx.Rand(2f, 5f) + up * 2f, i % 2 == 0 ? new Color("C8452E") : new Color("F2A25C"), 1.2f, 0.22f, 0.15f, 3f, 2f, Fx.Rand(-10, 10));
                break;
            case RallyItems.CandyCane:
                Fx.Sparks(p, new Color("FF4058"), 12, 5f, 0.24f, 0.5f);
                Fx.Sparks(p, Colors.White, 10, 5f, 0.24f, 0.5f);
                break;
            case RallyItems.EggnogSlick:
                for (int i = 0; i < 14; i++) Fx.Emit(MgParticles.Shape.Drop, k.Pos + up * 0.3f, Fx.RandDir() * Fx.Rand(2f, 4f) + up * 3f, new Color("F6EBC8"), 0.7f, 0.24f, 0.16f, 9f, 0.5f);
                break;
            case RallyItems.PrankPresent:
                Fx.Confetti(p, 30, 7f, 0.8f, 1f);
                Fx.Puff(p, 1.6f, 7, new Color(0.6f, 0.56f, 0.52f));
                break;
            case RallyItems.JackInBox:
                for (int i = 0; i < 10; i++) Fx.Emit(MgParticles.Shape.Star, p, Fx.RandDir() * 3f + up * Fx.Rand(4f, 8f), i % 2 == 0 ? Mg.Gold : new Color("B79CFF"), 1f, 0.5f, 0.1f, 9f, 1f, Fx.Rand(-8, 8));
                Fx.Puff(k.Pos + up * 0.2f, 1.4f, 6, new Color("F2FBFF"));
                break;
            case RallyItems.ShootingStar or RallyItems.GoldenBell:
                for (int i = 0; i < 12; i++) Fx.Emit(MgParticles.Shape.Star, p, Fx.RandDir() * Fx.Rand(3f, 7f) + up * 2f, item == RallyItems.GoldenBell ? Mg.Gold : Color.FromHsv(i / 12f, 0.5f, 1f), 0.8f, 0.45f, 0.1f, 6f, 1.2f, Fx.Rand(-8, 8));
                break;
            case RallyItems.SnowOwl:
                Fx.Puff(p, 1.6f, 8, new Color("F6FAFF"));
                for (int i = 0; i < 10; i++) Fx.Emit(MgParticles.Shape.Confetti, p, Fx.RandDir() * Fx.Rand(2f, 5f) + up * 2f, Colors.White, 1.3f, 0.26f, 0.18f, 2f, 2f, Fx.Rand(-8, 8));
                break;
        }
    }

    /// <summary>A ticker line for an item event (RallyItemMap.Callout), with the names and the item in the language of the TV.</summary>
    private void ItemCall(FrameEvent e, K k)
    {
        if (Practice) return;
        var ev = new RallyItemEv(e.K, e.P, e.Q ?? -1, (int)(e.V ?? -1), SNum.Vector3.Zero, k.Place, N);
        if (RallyItemMap.Callout(ev) is not { } c) return;
        string NameOf(int id) => Find(id)?.Name ?? "";
        string itemName = c.Item >= 0 && c.Item < RallyItems.Names.Length ? I18n.T("mgScenes.rally.item." + RallyItems.Names[c.Item]) : "";
        var text = I18n.T("mgScenes.rally.items." + c.Key, ("a", NameOf(c.A)), ("b", NameOf(c.B)), ("item", itemName));
        var col = c.Tone switch { RallyItemTone.Bad => Mg.Red, RallyItemTone.Good => Mg.Pine, RallyItemTone.Gold => Mg.Gold, _ => Mg.Grape.Lightened(0.35f) };
        Callout(text, col, Find(c.A)?.Seat ?? k.Seat, c.Item >= 0 && c.Item < RallyItems.Names.Length ? new Ui.Icons3D.Ref("rally", RallyItems.Names[c.Item]) : null);
    }

    /// <summary>The highlight for an item event (called from <see cref="HlOnEvent"/>).</summary>
    private void HlItem(FrameEvent e, K k, int place, SNum.Vector3 pos, double t)
    {
        var ev = new RallyItemEv(e.K, e.P, e.Q ?? -1, (int)(e.V ?? -1), pos, place, N);
        if (RallyItemMap.Map(ev, t) is not { } h) return;
        // an item hit is filmed where the item lands (the victim), an item use from the thrower
        HlPush(h.Ev, h.Live, h.Replay);
    }
}

/// <summary>Pudding over a split-screen player's picture while their kart is splatted: dark brown blobs with custard runs, sliding off as it ends.</summary>
public partial class RallySplatOverlay : Control
{
    public float Target;
    private float _a, _slide;
    private static readonly (float X, float Y, float R)[] Blobs = [(0.3f, 0.35f, 0.2f), (0.62f, 0.5f, 0.26f), (0.45f, 0.72f, 0.16f), (0.8f, 0.25f, 0.12f), (0.15f, 0.65f, 0.13f)];

    public void Step(float dt)
    {
        if (Target > _a) { _a = Math.Min(Target, _a + dt * 8f); _slide = 0; }
        else if (_a > 0) { _a = Math.Max(0, _a - dt * 1.4f); _slide += dt * 0.25f; }
        Visible = _a > 0.01f;
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        var s = Size;
        float m = Math.Min(s.X, s.Y);
        var brown = new Color(0.27f, 0.14f, 0.08f, 0.92f * _a);
        var cust = new Color(0.96f, 0.9f, 0.69f, 0.9f * _a);
        foreach (var (x, y, r) in Blobs)
        {
            var c = new Vector2(x * s.X, (y + _slide) * s.Y);
            DrawCircle(c, r * m, brown);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.Tau / 6 + x * 7f;
                DrawCircle(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * m * 0.85f, r * m * 0.38f, brown);
            }
            DrawRect(new Rect2(c.X - r * m * 0.18f, c.Y, r * m * 0.36f, r * m * (1.2f + x)), brown);
            DrawCircle(c + new Vector2(0, r * m * (1.2f + x)), r * m * 0.18f, brown);
            DrawCircle(c + new Vector2(-r * m * 0.2f, -r * m * 0.25f), r * m * 0.35f, cust);
        }
    }
}
