using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Pop;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The moments of Jingle Pop's items and talents on the TV (sim: JinglePopItems.cs), made to read at a glance from the broadcast cameras, in split
/// screen and with 12 to 36 karts:
/// <list type="bullet">
/// <item>a <b>use label</b>: the item's or talent's name on a sticker in its colour pops up over the kart that used it, rises and fades (1.5 s; the
/// staple snowball gets none, a multi-charge item one per 4 s; at most 8 at once, only karts within camera range);</item>
/// <item><b>hits</b> (itemHit): a bigger white burst, a ground shock ring, the victim's body flashes, squashes flat and springs back (PopKartRig.Punch),
/// and the item's own debris (robin feathers, gift paper, fruitcake crumbs, eggnog, firecracker fire, cannon snow, jack-in-the-box stars), with a
/// short shake when a camera is close;</item>
/// <item><b>guards</b>: the orbiting snowball bursts into snow, the Bauble Shield shatters into glass, the Mirror Star flashes and sends a beam of
/// sparkle back to the attacker;</item>
/// <item><b>the talents</b>: Group Hug's pink ring out to its 14 m reach, Soot Cloud's black blast out to 12 m (Blender smoke flipbook), the Ice
/// Rink's frost ring, Sugar Rush's candy trail, the Tow Hook's bite, the Switcheroo's gold arc between the two karts; the karts a talent caught
/// carry a ground mark (PopKartRig.UpdateMark) and their own burst (the rig sees the status bit rise);</item>
/// <item><b>threats</b>: the blast radius of a dropped present bomb pulses red on the ground, and a homing robin's nearest victim gets a red lock-on ring;</item>
/// <item><b>split screen</b>: a player's own cell flashes red on a hit, darkens with soot, glows pink in a hug (<see cref="PopCellFx"/>).</item>
/// </list>
/// Every particle goes through the view's one MgParticles (one draw) or the shared KartFireSmoke pools, gated by the distance to a camera.
/// Test hook: the item play-test's screenshots (PopView.ItemTest.cs, --pop-itemtest --it-shots=DIR).
/// </summary>
public partial class PopView
{
    private static readonly Color Love = new("FF4F7B"), LoveLight = new("FFC2D4"), SootGrey = new(0.2f, 0.18f, 0.18f), Candy = new("FF4F6E"),
        CocoaBrown = new("8A5A3C"), Cream = new("F3E3CC"), GlassBlue = new("A8E4FF"), PaperRed = new("C8283C");

    /// <summary>The colour of an item's label (PopItems order).</summary>
    private static Color ItemTint(int item) => item switch
    {
        0 or 1 => new Color("9A6440"), 2 or 16 => new Color("CFE8FF"), 3 => new Color("D8452E"), 4 => new Color("D8283C"), 5 => new Color("F2E3B8"),
        6 => new Color("7A4A2C"), 7 => new Color("5FC4FF"), 8 => new Color("DDE8F6"), 9 => new Color("8A5CF6"), 10 => new Color("1F9A5A"),
        11 => new Color("FF6FA3"), 12 => new Color("FF8A1F"), 13 => new Color("8DDB6A"), 14 => Mg.Gold, 15 => new Color("4F8FCF"), _ => Mg.Cream,
    };

    // ------------------------------------------------------------------ debris (astra's Blender-rendered atlas; the procedural shapes without it)

    private PopDebris? _debris;
    /// <summary>The view's item debris (PopDebris), made on first use; null when the atlas is not installed.</summary>
    private PopDebris? Deb
    {
        get
        {
            if (_debris is not null) return _debris;
            if (!PopDebris.Available) return null;
            _debris = new PopDebris(PopLayers.Live);
            _world.AddChild(_debris);
            return _debris;
        }
    }

    // ------------------------------------------------------------------ use labels

    private sealed class UseTag { public int Kart; public string Text = ""; public Color Col; public int Talent = -1, Item = -1; public double At; }
    private readonly List<UseTag> _useTags = new();
    private readonly Dictionary<(int Kart, int Item), double> _useTagAt = new();
    private PopUseTags? _useB;
    private readonly List<PopUseTags> _useCells = new();
    private const double UseTagLife = 1.5;

    private void UseTagAdd(K k, string text, Color col, int talent, int item = -1)
    {
        _useTags.RemoveAll(u => u.Kart == k.Id);
        _useTags.Add(new UseTag { Kart = k.Id, Text = text, Col = col, Talent = talent, Item = item, At = Age });
        if (_useTags.Count > 8) _useTags.RemoveAt(0);
    }

    /// <summary>Projects the live labels through every tag layer's camera onto its own overlay (the broadcast HUD, or each split-screen cell).</summary>
    private void UseTagsDraw()
    {
        _useTags.RemoveAll(u => Age - u.At > UseTagLife);
        bool hide = ReplayShown || _santa?.CutActive == true || Ended;
        if (!_split)
        {
            if (_useB is null) { _useB = new PopUseTags { Name = "UseTags", MouseFilter = Control.MouseFilterEnum.Ignore, FontSize = N > 12 ? 24 : 28 }; _useB.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); Hud2D.AddChild(_useB); }
            Fill(_useB, _cam, _bcastTags, hide, N > 12 ? 60f : 75f);
        }
        else
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                if (_useCells.Count <= i)
                {
                    var ut = new PopUseTags { Name = "UseTags" + i, MouseFilter = Control.MouseFilterEnum.Ignore, FontSize = 24 };
                    ut.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                    _grid!.CellOverlay(i).AddChild(ut);
                    _useCells.Add(ut);
                }
                Fill(_useCells[i], _cells[i].Cam, _cells[i].Tags, hide, 55f);
            }
        }

        void Fill(PopUseTags ctl, Camera3D cam, TagLayer? layer, bool off, float range)
        {
            ctl.Items.Clear();
            if (!off && cam.IsInsideTree())
            {
                if (cam.HasMeta("practice_mirror") && cam.GetMeta("practice_mirror").AsGodotObject() is Camera3D mirror && GodotObject.IsInstanceValid(mirror)) cam = mirror;
                Vector2 vp = cam.GetViewport().GetVisibleRect().Size;
                foreach (var u in _useTags)
                {
                    if (Find(u.Kart) is not { Has: true } k || k.State is 5 or 6) continue;
                    var w = k.Pos + Vector3.Up * TagAnchor;
                    if ((k.Pos - cam.GlobalPosition).Length() > range || cam.IsPositionBehind(w)) continue;
                    Vector2 p;
                    MgNameTag? tag = null;
                    if (layer is not null && layer.Tags.TryGetValue(k.Id, out tag) && !tag.IsVisibleInTree()) continue;   // the tag is hidden (under a HUD panel, out of range)
                    if (tag is not null)
                    {
                        // sit on top of the kart's name tag (same parent overlay)
                        var r = tag.GetGlobalRect();
                        p = ctl.GetGlobalTransform().AffineInverse() * new Vector2(r.Position.X + r.Size.X / 2, r.Position.Y - 2);
                    }
                    else
                    {
                        p = cam.UnprojectPosition(w);
                        if (vp.X > 0) p *= ctl.Size / vp;
                        p.Y -= TagLift + 40f;   // about where the tag top would be
                    }
                    ctl.Items.Add(new PopUseTags.Item(p, u.Text, u.Col, u.Talent, (float)(Age - u.At), (float)UseTagLife, u.Item));
                }
            }
            if (ctl.Items.Count > 0 && ctl.GetIndex() < ctl.GetParent().GetChildCount() - 1) ctl.MoveToFront();   // over tags made later
            if (ctl.Items.Count > 0 || ctl.Drawn) ctl.QueueRedraw();   // nothing to draw and nothing on screen: no redraw
            ctl.Drawn = ctl.Items.Count > 0;
        }
    }

    // ------------------------------------------------------------------ events

    /// <summary>The visual moments of the item and talent events (sounds, incidents and callouts stay in OnEvent).</summary>
    private void ItemFxOnEvent(FrameEvent e, K? k, K? q)
    {
        int v = (int)(e.V ?? 0);
        switch (e.K)
        {
            case "itemUse": if (k is not null) ItemFxUse(k, v); break;
            case "talent": if (k is not null) ItemFxTalent(k, v); break;
            case "itemHit": if (k is not null) ItemFxHit(k, v); break;
            case "block" or "shield" or "reflect": if (k is not null) ItemFxGuard(e.K, k, q); break;
            case "tow": if (k is not null && q is not null) ItemFxTow(k, q); break;
            case "switch": if (k is not null && q is not null) ItemFxSwitch(k, q); break;
            case "hugBump":
                if (k is not null && q is not null && Near((k.Pos + q.Pos) / 2, 80))
                {
                    var mid = (k.Pos + q.Pos) / 2 + Vector3.Up * 0.8f;
                    Fx.Emit(MgParticles.Shape.Ring, mid, Vector3.Zero, Love, 0.35f, 0.4f, 3.2f, alpha: 0.9f);
                    Fx.Puff(mid, 0.9f, 6, new Color("FFD6E2"));
                    Fx.Sparks(mid, Love, 10, 3.5f, 0.2f, 0.5f);
                    Deb?.Burst(PopDebris.Kind.Heart, mid, 5, 3f, 0.38f, 1.0f, 2.5f, 4f, 1.5f);
                    k.Rig.Punch(0.35f); q.Rig.Punch(0.35f);
                }
                break;
            case "wound":
                if (k is not null && Near(k.Pos, 80))
                {
                    Fx.Emit(MgParticles.Shape.Ring, k.Pos + Vector3.Up * 0.8f, Vector3.Zero, Mg.Gold, 0.4f, 0.5f, 3.5f, alpha: 0.9f);
                    Fx.Sparks(k.Pos + Vector3.Up * 0.8f, Mg.Gold, 12, 3.5f, 0.2f, 0.6f);
                    Deb?.Burst(PopDebris.Kind.Glint, k.Pos + Vector3.Up * 1.1f, 10, 3f, 0.45f, 0.8f, 2.5f, 3f, 1.2f);
                    if (Deb is null) for (int i = 0; i < 6; i++) Fx.Emit(MgParticles.Shape.Star, k.Pos + Vector3.Up * 1.1f, Fx.RandDir() * 2f + Vector3.Up * 2.5f, Mg.Gold, 0.8f, 0.35f, 0.08f, 3f, 1.2f, Fx.Rand(-8, 8));
                }
                break;
            case "inflate":
                if (k is not null && Near(k.Pos, 80))
                {
                    var bp = k.Rig.BalloonWorldPos(Math.Max(0, k.Balloons - 1));
                    Fx.Emit(MgParticles.Shape.Ring, bp, Vector3.Zero, k.Rig.BalloonColor.Lightened(0.4f), 0.35f, 0.3f, 2.6f, alpha: 0.9f);
                    Fx.Sparks(bp, k.Rig.BalloonColor, 12, 2.8f, 0.22f, 0.6f);
                    _pfx.Confetti(bp, 10);
                }
                break;
        }
    }

    /// <summary>An item used: its label, and a burst where it leaves the kart (the guards burst on the rig as they go up).</summary>
    private void ItemFxUse(K k, int item)
    {
        if (item != PopItems.Snowball)
        {
            // a multi-charge item (Triple Snowball, Triple Cocoa, Snow Cannon) is labelled once, not on every press
            if (!_useTagAt.TryGetValue((k.Id, item), out double at) || Age - at > 4.0 || JinglePop.ItemCharges(item) == 1)
                UseTagAdd(k, I18n.T("mgScenes.pop.item." + item), ItemTint(item), -1, item);
            _useTagAt[(k.Id, item)] = Age;
        }
        if (!Near(k.Pos, 90)) return;
        var up = Vector3.Up;
        var nose = k.Pos + k.Fwd * 1.8f + up * 0.8f;
        var tail = k.Pos - k.Fwd * 1.9f + up * 0.5f;
        var vel = k.Fwd * k.Speed;
        switch (item)
        {
            case PopItems.CocoaTurbo or PopItems.TripleCocoa:
                Fx.Emit(MgParticles.Shape.Ring, tail, Vector3.Zero, new Color("D9A066"), 0.3f, 0.4f, 3f, alpha: 0.85f);
                for (int i = 0; i < 8; i++) Fx.Emit(MgParticles.Shape.Puff, tail, -k.Fwd * Fx.Rand(2f, 5f) + up * Fx.Rand(0.5f, 2f) + vel * 0.5f, i % 2 == 0 ? CocoaBrown : Cream, 0.7f, 0.4f, 1.3f, -1f, 2f, 0, 0.8f);
                KartFireSmoke.Of(Fx).Backfire(tail, -k.Fwd, vel);
                break;
            case PopItems.Robin:
                if (Deb is { } dr) dr.Burst(PopDebris.Kind.Feather, nose + up * 0.6f, 9, 3f, 0.36f, 1.4f, 1.5f, 2f, 2.2f, vel * 0.6f);
                else for (int i = 0; i < 10; i++) Fx.Emit(MgParticles.Shape.Confetti, nose + up * 0.6f, Fx.RandDir() * Fx.Rand(1.5f, 3.5f) + up * 1.5f + vel * 0.6f, i % 2 == 0 ? new Color("C8452E") : new Color("6B4A3A"), 1.0f, 0.2f, 0.14f, 2.5f, 2f, Fx.Rand(-10, 10));
                Fx.Sparks(nose + up * 0.6f, new Color("FFD9A0"), 8, 3f, 0.2f, 0.4f);
                break;
            case PopItems.PresentBomb or PopItems.JackInBox:
                Fx.Puff(tail, 0.9f, 6, SnowWhite);
                Fx.Emit(MgParticles.Shape.GroundRing, new Vector3(tail.X, k.Pos.Y + 0.1f, tail.Z), Vector3.Zero, item == PopItems.PresentBomb ? PaperRed : new Color("8A5CF6"), 0.45f, 0.5f, 3.5f, alpha: 0.8f);
                break;
            case PopItems.EggnogSlick:
                if (Deb is { } de) for (int i = 0; i < 12; i++) de.Emit(PopDebris.Kind.Eggnog, tail, -k.Fwd * de.Rand(1f, 3f) + de.RandDir() * 1.5f + up * de.Rand(1.5f, 3.5f), 0.24f, 0.7f, 9f, 0.5f);
                else for (int i = 0; i < 14; i++) Fx.Emit(MgParticles.Shape.Drop, tail, -k.Fwd * Fx.Rand(1f, 3f) + Fx.RandDir() * 1.5f + up * Fx.Rand(1.5f, 3.5f), new Color("F6EBC8"), 0.7f, 0.24f, 0.16f, 9f, 0.5f);
                break;
            case PopItems.Fruitcake:
                if (Deb is { } dc) for (int i = 0; i < 12; i++) dc.Emit(i % 3 == 0 ? PopDebris.Kind.Fruit : PopDebris.Kind.Crumb, nose, k.Fwd * dc.Rand(4f, 9f) + dc.RandDir() * 2f + up * 2f, 0.22f, 0.7f, 9f, 0.5f);
                else for (int i = 0; i < 12; i++) Fx.Emit(MgParticles.Shape.Dot, nose, k.Fwd * Fx.Rand(4f, 9f) + Fx.RandDir() * 2f + up * 2f, i % 3 == 0 ? new Color("B01E2E") : new Color("4A2A18"), 0.6f, 0.16f, 0.1f, 9f, 0.5f);
                Fx.Puff(nose, 0.8f, 5, SnowWhite);
                break;
            case PopItems.Firecrackers:
                Fx.Sparks(nose, new Color("FFC040"), 14, 5f, 0.2f, 0.45f);
                Deb?.Burst(PopDebris.Kind.Spark, nose, 10, 5f, 0.3f, 0.45f, 2f, 6f, 1f);
                break;
            case PopItems.SpareBalloon:
                Fx.Sparks(k.Pos + up * 1.8f, k.Rig.BalloonColor, 10, 2.5f, 0.2f, 0.6f);
                break;
            case PopItems.WindUpKey:
                k.Rig.ShowWindKey(Age);
                Fx.Emit(MgParticles.Shape.Ring, k.Pos + up * 1.2f, Vector3.Zero, Mg.Gold, 0.4f, 0.6f, 4.5f, alpha: 0.9f);
                Fx.Sparks(k.Pos + up * 1.4f, Mg.Gold, 12, 3f, 0.22f, 0.6f);
                Deb?.Burst(PopDebris.Kind.Glint, k.Pos + up * 3.6f, 12, 3.5f, 0.45f, 0.9f, 2f, 2f, 1.2f);
                break;
            case PopItems.SnowCannon:
                // the muzzle blast: a ring and a burst of powder snow at the nose, the kart kicks back
                Fx.Emit(MgParticles.Shape.Ring, nose, Vector3.Zero, Colors.White, 0.25f, 0.5f, 3.6f, alpha: 0.9f);
                KartFireSmoke.Of(Fx).SnowPuff(nose - up * 0.3f, 0.7f);
                Fx.Sparks(nose, SnowSpark, 12, 6f, 0.2f, 0.35f);
                Deb?.Burst(PopDebris.Kind.SnowChunk, nose, 8, 6f, 0.26f, 0.6f, 1.5f, 9f, 0.8f, k.Fwd * 6f);
                k.Rig.Wobble(1.4f);
                break;
        }
    }

    /// <summary>A talent used: its label with the talent's sticker, and its reach drawn on the ground.</summary>
    private void ItemFxTalent(K k, int tal)
    {
        UseTagAdd(k, Ui.TalentArt.Name(tal), Ui.TalentArt.ColorOf(tal), tal);
        if (!Near(k.Pos, 100)) return;
        var up = Vector3.Up;
        var ground = k.Pos + up * 0.12f;
        switch (tal)
        {
            case KartTalents.SugarRush:
                _sugarUntil[k.Id] = Age + KartTalents.SugarRushSeconds;
                Fx.Emit(MgParticles.Shape.Ring, k.Pos + up, Vector3.Zero, Candy, 0.35f, 0.5f, 4.5f, alpha: 0.9f);
                Fx.Sparks(k.Pos + up * 1.0f, Candy, 14, 4.5f, 0.24f, 0.5f); Fx.Sparks(k.Pos + up * 1.0f, Mg.Cream, 10, 4f, 0.2f, 0.5f);
                Deb?.Burst(PopDebris.Kind.Candy, k.Pos + up * 1.0f, 14, 4.5f, 0.4f, 0.7f, 2f, 2f, 1.2f);
                KartFireSmoke.Of(Fx).Backfire(k.Pos - k.Fwd * 1.9f + up * 0.5f, -k.Fwd, k.Fwd * k.Speed);
                break;
            case KartTalents.GroupHug:
                // the hug's reach (14 m): a pink ring sweeping out along the ground, hearts thrown up round the caster
                Fx.Emit(MgParticles.Shape.GroundRing, ground, Vector3.Zero, Love, 0.75f, 2f, KartTalents.HugRange * 2.1f, alpha: 0.95f);
                Fx.Emit(MgParticles.Shape.GroundRing, ground, Vector3.Zero, LoveLight, 0.5f, 1f, KartTalents.HugRange * 1.3f, alpha: 0.7f);
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.Tau / 16;
                    var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                    Fx.Emit(MgParticles.Shape.Sparkle, k.Pos + up * 1.2f + d, d * 9f + up * 1.5f, i % 2 == 0 ? Love : LoveLight, 0.7f, 0.42f, 0.08f, 0f, 1.6f, 3f);
                }
                Fx.Sparks(k.Pos + up * 1.8f, Love, 12, 2.5f, 0.24f, 0.8f);
                Deb?.Burst(PopDebris.Kind.Heart, k.Pos + up * 1.6f, 10, 6f, 0.45f, 1.2f, 3f, 3f, 1.6f);
                break;
            case KartTalents.IceRink:
                Fx.Emit(MgParticles.Shape.GroundRing, ground, Vector3.Zero, Mg.IceLight, 0.6f, 1f, 7.5f * 2.1f, alpha: 0.9f);
                Deb?.Burst(PopDebris.Kind.IceChunk, k.Pos + up * 0.6f, 10, 5f, 0.3f, 0.8f, 2f, 9f, 0.6f);
                for (int i = 0; i < 18; i++) { var d = Fx.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.6f + 0.2f; Fx.Emit(MgParticles.Shape.Flake, k.Pos + up * 0.6f, d.Normalized() * Fx.Rand(3f, 7f), new Color("EAF6FF"), Fx.Rand(0.7f, 1.2f), 0.32f, 0.18f, 1.5f, 1.5f, Fx.Rand(-5, 5)); }
                break;
            case KartTalents.SootCloud:
                {
                    // a black blast rolling out to the cloud's reach (12 m): smoke puffs racing outward, a dark ring on the ground, soot flecks
                    Fx.Emit(MgParticles.Shape.GroundRing, ground, Vector3.Zero, SootGrey, 0.8f, 2f, KartTalents.SootRange * 2.1f, alpha: 0.9f);
                    var smoke = KartFireSmoke.Of(Fx);
                    for (int i = 0; i < 14; i++)
                    {
                        float a = i * Mathf.Tau / 14 + Fx.Rand(-0.15f, 0.15f);
                        var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                        Fx.Emit(MgParticles.Shape.Puff, k.Pos + up * 1.0f + d * 1.2f, d * Fx.Rand(9f, 13f) + up * Fx.Rand(0.3f, 1.2f), new Color(0.16f, 0.15f, 0.15f), Fx.Rand(0.8f, 1.1f), 0.9f, 2.6f, -0.3f, 2.2f, 0, 0.8f);
                        if (i % 2 == 0) smoke.Damage(k.Pos + up * 1.0f + d * 2f, d * 5f);
                    }
                    if (Deb is { } dsoot) dsoot.Burst(PopDebris.Kind.Soot, k.Pos + up * 1.4f, 16, 7f, 0.26f, 0.9f, 2f, 6f, 0.6f);
                    else for (int i = 0; i < 16; i++) { var d = Fx.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.8f + 0.3f; Fx.Emit(MgParticles.Shape.Dot, k.Pos + up * 1.4f, d.Normalized() * Fx.Rand(3f, 7f), new Color(0.1f, 0.09f, 0.09f), 0.9f, 0.2f, 0.12f, 6f, 0.6f); }
                    break;
                }
            case KartTalents.TowHook or KartTalents.Switcheroo:
                Fx.Sparks(k.Pos + k.Fwd * 1.6f + up * 0.8f, Ui.TalentArt.ColorOf(tal), 10, 3.5f, 0.2f, 0.4f);
                break;
        }
    }

    /// <summary>An item hit a kart (cause = the itemHit V: 1 snowball, 2 robin, 3 bomb, 4 firecrackers, 5 eggnog slick, 6 fruitcake, 9 jack-in-the-box, 13 cannon).</summary>
    private void ItemFxHit(K k, int cause)
    {
        if (!Near(k.Pos, 90)) return;
        var up = Vector3.Up;
        var hp = k.Pos + up * 1.1f;
        float power = cause switch { 3 => 1.4f, 13 => 1.3f, 9 => 1.2f, 4 => 1.0f, 5 => 0.6f, _ => 0.9f };
        Fx.Hit(hp, 1.2f + 0.4f * power, 6);
        Fx.Emit(MgParticles.Shape.GroundRing, k.Pos + up * 0.12f, Vector3.Zero, cause == 5 ? new Color("F6EBC8") : Colors.White, 0.45f, 1f, 5f + 3f * power, alpha: 0.85f);
        switch (cause)
        {
            case 2:
                if (Deb is { } hr) hr.Burst(PopDebris.Kind.Feather, hp, 16, 5f, 0.42f, 1.6f, 2f, 2f, 2.2f);
                else for (int i = 0; i < 18; i++) Fx.Emit(MgParticles.Shape.Confetti, hp, Fx.RandDir() * Fx.Rand(2f, 5f) + up * 2f, i % 3 == 0 ? new Color("F2A25C") : i % 3 == 1 ? new Color("C8452E") : new Color("6B4A3A"), 1.3f, 0.24f, 0.16f, 3f, 2f, Fx.Rand(-10, 10));
                break;
            case 3:
                Fx.Confetti(hp, 18, 6f, 0.9f, 1.1f);
                if (Deb is { } hb) hb.Burst(PopDebris.Kind.Paper, hp, 12, 6f, 0.45f, 1.4f, 3f, 5f, 1.5f);
                else for (int i = 0; i < 10; i++) Fx.Emit(MgParticles.Shape.Confetti, hp, Fx.RandDir() * Fx.Rand(3f, 6f) + up * 3f, i % 2 == 0 ? PaperRed : Mg.Gold, 1.2f, 0.32f, 0.22f, 6f, 1.5f, Fx.Rand(-12, 12));
                break;
            case 4:
                KartFireSmoke.Of(Fx).Fireball(hp, 0.45f);
                Fx.Sparks(hp, new Color("FFC040"), 16, 6f, 0.22f, 0.45f);
                Deb?.Burst(PopDebris.Kind.CrackerPaper, hp, 10, 6f, 0.36f, 1.2f, 3f, 5f, 1.4f);
                Deb?.Burst(PopDebris.Kind.Spark, hp, 10, 7f, 0.32f, 0.45f, 2f, 6f, 1f);
                break;
            case 5:
                if (Deb is { } hg) for (int i = 0; i < 14; i++) hg.Emit(PopDebris.Kind.Eggnog, k.Pos + up * 0.3f, hg.RandDir() * hg.Rand(2f, 4f) + up * 3.5f, 0.26f, 0.7f, 9f, 0.5f);
                else for (int i = 0; i < 16; i++) Fx.Emit(MgParticles.Shape.Drop, k.Pos + up * 0.3f, Fx.RandDir() * Fx.Rand(2f, 4f) + up * 3.5f, new Color("F6EBC8"), 0.7f, 0.26f, 0.16f, 9f, 0.5f);
                for (int i = 0; i < 10; i++) { float a = i * Mathf.Tau / 10; Fx.Emit(MgParticles.Shape.Sparkle, k.Pos + up * 0.5f + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 1.6f, new Vector3(Mathf.Cos(a), 0.6f, -Mathf.Sin(a)) * 4f, new Color("FFF4D8"), 0.5f, 0.3f, 0.05f, 0f, 1f, 4f); }
                break;
            case 6:
                if (Deb is { } hf) { hf.Burst(PopDebris.Kind.Crumb, hp, 14, 6f, 0.24f, 0.8f, 2.5f, 9f, 0.5f); hf.Burst(PopDebris.Kind.Fruit, hp, 8, 5f, 0.2f, 0.8f, 2.5f, 9f, 0.5f); }
                else for (int i = 0; i < 20; i++) Fx.Emit(MgParticles.Shape.Dot, hp, Fx.RandDir() * Fx.Rand(2.5f, 6f) + up * 2.5f, (i % 4) switch { 0 => new Color("B01E2E"), 1 => new Color("2C8A44"), 2 => new Color("F0B53A"), _ => new Color("4A2A18") }, 0.8f, 0.2f, 0.12f, 9f, 0.5f);
                Fx.Puff(hp, 1.0f, 6, new Color("C9A27A"));
                break;
            case 9:
                if (Deb is { } hj) { hj.Burst(PopDebris.Kind.ToyStar, hp, 8, 3f, 0.4f, 1.0f, 6f, 9f, 1f); hj.Burst(PopDebris.Kind.Spring, hp, 3, 3f, 0.35f, 1.0f, 5f, 9f, 1f); hj.Burst(PopDebris.Kind.Confetti, hp, 12, 4f, 0.3f, 1.4f, 4f, 3f, 2f); }
                else for (int i = 0; i < 12; i++) Fx.Emit(MgParticles.Shape.Star, hp, Fx.RandDir() * 3f + up * Fx.Rand(4f, 8f), i % 2 == 0 ? Mg.Gold : new Color("B79CFF"), 1f, 0.55f, 0.1f, 9f, 1f, Fx.Rand(-8, 8));
                Fx.Emit(MgParticles.Shape.Ring, k.Pos + up * 0.4f, Vector3.Zero, new Color("B79CFF"), 0.4f, 0.5f, 4f, alpha: 0.9f);
                Fx.Puff(k.Pos + up * 0.2f, 1.4f, 6, SnowWhite);
                break;
            case 13:
                KartFireSmoke.Of(Fx).SnowPuff(k.Pos + up * 0.2f, 1.1f);
                if (Deb is { } hc) hc.Burst(PopDebris.Kind.IceChunk, hp, 16, 7f, 0.3f, 0.8f, 2.5f, 12f, 0.5f);
                else for (int i = 0; i < 18; i++) Fx.Emit(MgParticles.Shape.Dot, hp, Fx.RandDir() * Fx.Rand(3f, 8f) + up * 2.5f, Colors.White, 0.7f, 0.24f, 0.12f, 12f, 0.5f);
                break;
        }
        if (cause == 1) Deb?.Burst(PopDebris.Kind.SnowChunk, hp, 12, 5f, 0.28f, 0.7f, 2f, 10f, 0.6f);
        k.Rig.Punch(power);
        HlFlare(hp, 0.6f);
        if (Near(k.Pos, 35)) Shake(0.22f + 0.12f * power);
        CellHit(k.Id);
    }

    /// <summary>A hit stopped by a guard: the orbiting snowball bursts (block), the Bauble Shield shatters (shield), the Mirror Star throws it back (reflect).</summary>
    private void ItemFxGuard(string kind, K k, K? by)
    {
        if (!Near(k.Pos, 90)) return;
        var up = Vector3.Up;
        var hp = k.Pos + up * 1.0f;
        switch (kind)
        {
            case "block":
                Fx.Emit(MgParticles.Shape.Ring, hp, Vector3.Zero, Colors.White, 0.3f, 0.5f, 3.4f, alpha: 0.9f);
                Fx.Puff(hp, 1.1f, 8, SnowWhite);
                if (Deb is { } gb) gb.Burst(PopDebris.Kind.SnowChunk, hp, 12, 5f, 0.28f, 0.7f, 2f, 10f, 0.6f);
                else for (int i = 0; i < 12; i++) Fx.Emit(MgParticles.Shape.Dot, hp, Fx.RandDir() * Fx.Rand(3f, 6f) + up * 2f, Colors.White, 0.6f, 0.2f, 0.12f, 10f, 0.5f);
                break;
            case "shield":
                // the glass bauble shatters
                Fx.Emit(MgParticles.Shape.Sparkle, hp, Vector3.Zero, Colors.White, 0.22f, 0.8f, 4.4f);
                Fx.Emit(MgParticles.Shape.Ring, hp, Vector3.Zero, new Color("9FE0FF"), 0.4f, 1f, 5.5f, alpha: 0.95f);
                if (Deb is { } gs) for (int i = 0; i < 26; i++) { var d = gs.RandDir(); gs.Emit(PopDebris.Kind.Glass, hp + d * 1.6f, d * gs.Rand(3f, 7f) + up * 2f, 0.34f, 1.0f, 8f, 0.8f); }
                else for (int i = 0; i < 30; i++) Fx.Emit(MgParticles.Shape.Confetti, hp + Fx.RandDir() * 1.5f, Fx.RandDir() * Fx.Rand(3f, 7f) + up * 2f, i % 3 == 0 ? Colors.White : GlassBlue, 1.0f, 0.26f, 0.16f, 8f, 1.2f, Fx.Rand(-14, 14));
                if (Near(k.Pos, 70)) Mg.Sfx("platform_crumble", -7, 1.6f, 0.1);
                k.Rig.Punch(0.4f);
                break;
            case "reflect":
                {
                    // the star flashes and a beam of sparkle runs back to whoever threw it
                    var star = k.Pos + up * 3.8f;
                    Fx.Emit(MgParticles.Shape.Sparkle, star, Vector3.Zero, Colors.White, 0.3f, 1f, 4.5f);
                    Fx.Emit(MgParticles.Shape.Ring, hp, Vector3.Zero, new Color("DDE8F6"), 0.4f, 0.8f, 5f, alpha: 0.95f);
                    Deb?.Burst(PopDebris.Kind.Glint, star, 10, 4f, 0.5f, 0.7f, 1f, 1f, 1.5f);
                    if (Deb is null) for (int i = 0; i < 10; i++) Fx.Emit(MgParticles.Shape.Star, star, Fx.RandDir() * Fx.Rand(3f, 6f), i % 2 == 0 ? Colors.White : new Color("BFD8FF"), 0.7f, 0.45f, 0.08f, 2f, 1.2f, Fx.Rand(-8, 8));
                    if (by is not null && by.Id != k.Id)
                    {
                        var a = hp + up * 0.4f; var b = by.Pos + up * 1.2f;
                        int n = Math.Clamp((int)((b - a).Length() * 1.2f), 8, 36);
                        for (int i = 0; i <= n; i++) Fx.Emit(MgParticles.Shape.Sparkle, a.Lerp(b, i / (float)n), Vector3.Zero, i % 2 == 0 ? Colors.White : new Color("BFD8FF"), 0.35f + 0.25f * i / n, 0.5f, 0.1f);
                    }
                    break;
                }
        }
    }

    /// <summary>The Tow Hook bites: a gold snap on the hooked kart, which is yanked (the tether is PopView.Talents.cs).</summary>
    private void ItemFxTow(K k, K q)
    {
        if (!Near(q.Pos, 90) && !Near(k.Pos, 90)) return;
        var up = Vector3.Up;
        Fx.Emit(MgParticles.Shape.Ring, q.Pos + up * 0.9f, Vector3.Zero, Mg.Gold, 0.35f, 0.5f, 4f, alpha: 0.95f);
        Fx.Sparks(q.Pos + up * 0.9f, Mg.Gold, 14, 4.5f, 0.22f, 0.45f);
        Fx.Sparks(q.Pos + up * 0.9f, Colors.White, 6, 3f, 0.18f, 0.35f);
        Deb?.Burst(PopDebris.Kind.Glint, q.Pos + up * 0.9f, 8, 4f, 0.4f, 0.6f, 1.5f, 2f, 1.5f);
        q.Rig.Punch(0.5f);
    }

    /// <summary>Switcheroo: both karts flash gold where they now stand, glitter rains, and an arc of gold and red sparkle joins the two places.</summary>
    private void ItemFxSwitch(K k, K q)
    {
        if (!Near(k.Pos, 100) && !Near(q.Pos, 100)) return;
        var up = Vector3.Up;
        var smoke = KartFireSmoke.Of(Fx);
        foreach (var x in new[] { k, q })
        {
            Fx.Emit(MgParticles.Shape.Sparkle, x.Pos + up, Vector3.Zero, Colors.White, 0.25f, 0.8f, 4f);
            Fx.Emit(MgParticles.Shape.Ring, x.Pos + up, Vector3.Zero, Mg.Gold, 0.45f, 1f, 6f, alpha: 0.9f);
            Fx.Emit(MgParticles.Shape.GroundRing, x.Pos + up * 0.12f, Vector3.Zero, Mg.Gold, 0.6f, 1f, 8f, alpha: 0.8f);
            Fx.Puff(x.Pos + up * 0.6f, 1.2f, 6, new Color("FFF4DA"));
            Deb?.Burst(PopDebris.Kind.Glint, x.Pos + up * 1.5f, 10, 3f, 0.45f, 1.0f, 1.5f, 1f, 1.2f);
            for (int i = 0; i < 8; i++) smoke.Glitter(x.Pos + up * Fx.Rand(1f, 3f) + Fx.RandDir() * 1.2f, Vector3.Down * 0.8f, Mg.Gold, 0.45f);
            x.Rig.Wobble(1.6f);
        }
        var a = k.Pos + up * 1.2f; var b = q.Pos + up * 1.2f;
        var mid = (a + b) * 0.5f + up * (3f + (b - a).Length() * 0.2f);
        for (int i = 0; i <= 28; i++)
        {
            float u = i / 28f;
            var p = a.Lerp(mid, u).Lerp(mid.Lerp(b, u), u);
            Fx.Emit(MgParticles.Shape.Sparkle, p, Vector3.Zero, i % 2 == 0 ? Mg.Gold : Mg.Red, 0.55f + 0.25f * Mathf.Abs(u - 0.5f), 0.6f, 0.08f);
        }
    }

    /// <summary>The present bomb goes off where it lay: a fireball (Blender flipbook), the blast radius (6 m) as a shock ring on the ground, gift paper and smoke.</summary>
    private void ItemFxBang(Vector3 bp)
    {
        if (!Near(bp, 90)) return;
        var up = Vector3.Up;
        KartFireSmoke.Of(Fx).Fireball(bp + up * 0.7f, 1.1f);
        Fx.Hit(bp + up, 2.0f, 10);
        Fx.Emit(MgParticles.Shape.GroundRing, bp + up * 0.12f, Vector3.Zero, new Color("FFB060"), 0.55f, 1.5f, 13f, alpha: 0.95f);
        Fx.Emit(MgParticles.Shape.Ring, bp + up * 0.8f, Vector3.Zero, new Color("FFE0B0"), 0.35f, 1f, 7f, alpha: 0.9f);
        Fx.Sparks(bp + up * 0.6f, new Color("FF9A3C"), 18, 8f, 0.22f, 0.45f);
        if (Deb is { } bd) { bd.Burst(PopDebris.Kind.Paper, bp + up * 0.8f, 20, 8f, 0.5f, 1.8f, 4f, 4f, 1.4f); bd.Burst(PopDebris.Kind.Confetti, bp + up * 0.8f, 16, 7f, 0.3f, 1.8f, 4f, 3f, 1.8f); }
        else for (int i = 0; i < 24; i++) Fx.Emit(MgParticles.Shape.Confetti, bp + up * 0.8f, Fx.RandDir() * Fx.Rand(4f, 9f) + up * 4f, i % 3 == 0 ? Mg.Gold : PaperRed, Fx.Rand(1.2f, 1.8f), 0.36f, 0.24f, 6f, 1.4f, Fx.Rand(-12, 12));
        Fx.Puff(bp + up * 0.4f, 2.2f, 8, new Color(0.55f, 0.52f, 0.5f));
        HlFlare(bp + up, 0.9f);
        if (Near(bp, 40)) Shake(0.45f);
    }

    // ------------------------------------------------------------------ per frame

    private readonly Dictionary<int, double> _sugarUntil = new();
    private double _threatAt;

    private void ItemFxUpdate(double dt)
    {
        var up = Vector3.Up;
        // Sugar Rush: red and white candy sparkles streaming off the flanks while it runs
        foreach (var (id, until) in _sugarUntil)
        {
            if (until < Age || Find(id) is not { Has: true } k || k.State > 2 || !Near(k.Pos, 90)) continue;
            var side = new Vector3(-k.Fwd.Z, 0, k.Fwd.X);
            var vel = k.Fwd * k.Speed;
            for (int s = -1; s <= 1; s += 2)
            {
                var p = k.Pos + side * (s * 0.9f) + up * Fx.Rand(0.4f, 1.2f) - k.Fwd * Fx.Rand(0f, 0.8f);
                Fx.Emit(MgParticles.Shape.Sparkle, p, vel * 0.7f + side * (s * Fx.Rand(0.5f, 1.5f)) + up * Fx.Rand(0.3f, 1.2f), Fx.Rand(0, 1) < 0.5f ? Candy : Mg.Cream, 0.45f, 0.34f, 0.04f, 2f, 1.5f, 4f);
            }
        }
        // threats in play, every 0.3 s: a dropped bomb's blast radius pulses on the ground (redder as its fuse burns), a homing robin locks on to its nearest victim
        if (_cur?.Pj is { Length: > 0 } pj && Age - _threatAt > 0.3)
        {
            _threatAt = Age;
            foreach (var p in pj)
            {
                var at = new Vector3(p.X, p.Y, p.Z);
                if (p.Ty == 3 && Near(at, 80))
                {
                    var c = new Color(1f, 0.6f - 0.4f * p.A, 0.25f - 0.15f * p.A);
                    Fx.Emit(MgParticles.Shape.GroundRing, at + up * 0.1f, Vector3.Zero, c, 0.5f, 10f, 12.6f, alpha: 0.4f + 0.5f * p.A);
                }
                else if (p.Ty == 2)
                {
                    K? best = null; float bd = 28f;
                    foreach (var o in _list)
                    {
                        if (!o.Has || o.Id == p.O || o.State > 2) continue;
                        float d = new Vector2(o.Pos.X - p.X, o.Pos.Z - p.Z).Length();
                        if (d < bd) { bd = d; best = o; }
                    }
                    if (best is not null && Near(best.Pos, 80))
                        Fx.Emit(MgParticles.Shape.GroundRing, best.Pos + up * 0.12f, Vector3.Zero, Mg.Red, 0.35f, 5.5f, 3.6f, alpha: 0.85f);
                }
            }
        }
        UseTagsDraw();
        CellFxUpdate(dt);
    }

    // ------------------------------------------------------------------ split screen: what lands on the player's own kart, over their own picture

    private readonly Dictionary<int, PopCellFx> _cellFx = new();

    private void CellHit(int kartId)
    {
        if (!_split) return;
        for (int i = 0; i < _cells.Count; i++) if (_cells[i].Kart.Id == kartId && _cellFx.TryGetValue(i, out var o)) o.Hit();
    }

    private void CellFxUpdate(double dt)
    {
        if (!_split) return;
        for (int i = 0; i < _cells.Count; i++)
        {
            var c = _cells[i];
            if (!_cellFx.TryGetValue(i, out var o))
            {
                o = new PopCellFx { Name = "CellFx", MouseFilter = Control.MouseFilterEnum.Ignore };
                o.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                _grid!.CellOverlay(i).AddChild(o);
                _grid.CellOverlay(i).MoveChild(o, 0);
                _cellFx[i] = o;
            }
            int fx = c.Kart.Has ? c.Kart.B.Fx ?? 0 : 0;
            bool alive = c.Kart.State is 0 or 1 or 2;
            o.SootTarget = alive && (fx & KartTalents.FxSoot) != 0 ? 1f : 0f;
            o.LoveTarget = alive && (fx & KartTalents.FxLove) != 0 ? 1f : 0f;
            o.Step((float)dt);
        }
    }
}

/// <summary>The use labels over the karts on one overlay (the broadcast HUD or a split-screen cell): a rounded sticker in the item's colour with
/// its name (and the talent's disc for a talent), an ink rim and a pointer down to the kart; it pops in with an overshoot, rises and fades.</summary>
public partial class PopUseTags : Control
{
    public PopUseTags() { TextureFilter = TextureFilterEnum.LinearWithMipmaps; }     // the 3D item icons (Icons3D)
    public readonly record struct Item(Vector2 At, string Text, Color Col, int Talent, float Age, float Life, int PopItem = -1);
    public readonly List<Item> Items = new();
    public float FontSize = 28;
    /// <summary>Labels were drawn last time (one more redraw clears them).</summary>
    public bool Drawn;
    private readonly StyleBoxFlat _box = new() { BorderColor = Mg.Ink, AntiAliasing = true };

    public override void _Draw()
    {
        var font = Mg.Font;
        int fs = (int)FontSize;
        foreach (var it in Items)
        {
            float pop = it.Age < 0.2f ? Mg.EaseOutBack(it.Age / 0.2f) : 1f;
            float alpha = Mathf.Clamp((it.Life - it.Age) / 0.35f, 0f, 1f);
            if (alpha <= 0.01f || pop <= 0.01f) continue;
            var ts = font.GetStringSize(it.Text, HorizontalAlignment.Left, -1, fs);
            float h = fs * 1.45f, icon = it.Talent >= 0 || it.PopItem >= 0 ? h * 0.92f : 0f, pad = fs * 0.5f;
            float w = ts.X + pad * 2 + (icon > 0 ? icon * 0.8f : 0f);
            var centre = it.At + new Vector2(0, -h * 0.5f - 10f - it.Age * 14f);
            DrawSetTransform(centre, 0f, Vector2.One * pop);
            var rect = new Rect2(-w / 2, -h / 2, w, h);
            float border = Math.Max(3f, fs * 0.12f);
            // a soft shadow, the sticker, a pointer to the kart
            _box.BgColor = new Color(Mg.Ink, 0.35f * alpha); _box.BorderWidthBottom = _box.BorderWidthTop = _box.BorderWidthLeft = _box.BorderWidthRight = 0;
            _box.SetCornerRadiusAll((int)(h / 2));
            DrawStyleBox(_box, new Rect2(rect.Position + new Vector2(0, h * 0.12f), rect.Size));
            DrawColoredPolygon([new Vector2(-h * 0.22f, h / 2 - 2), new Vector2(h * 0.22f, h / 2 - 2), new Vector2(0, h / 2 + h * 0.32f)], new Color(Mg.Ink, alpha));
            _box.BgColor = new Color(it.Col, alpha); _box.BorderColor = new Color(Mg.Ink, alpha);
            _box.BorderWidthBottom = _box.BorderWidthTop = _box.BorderWidthLeft = _box.BorderWidthRight = (int)border;
            DrawStyleBox(_box, rect);
            DrawColoredPolygon([new Vector2(-h * 0.15f, h / 2 - border - 1), new Vector2(h * 0.15f, h / 2 - border - 1), new Vector2(0, h / 2 + h * 0.18f)], new Color(it.Col, alpha));
            // a highlight along the top
            DrawLine(new Vector2(-w / 2 + h * 0.45f, -h / 2 + border + 3), new Vector2(w / 2 - h * 0.45f, -h / 2 + border + 3), new Color(1, 1, 1, 0.35f * alpha), Math.Max(2f, fs * 0.08f), true);
            float x = -w / 2 + pad;
            if (icon > 0)
            {
                if (it.Talent >= 0) Ui.TalentArt.Disc(this, it.Talent, new Vector2(-w / 2 + icon * 0.42f, 0), icon * 0.58f, alpha);
                else if (it.PopItem < PopItems.Names.Length) Ui.Icons3D.Draw(this, "pop", PopItems.Names[it.PopItem], new Vector2(-w / 2 + icon * 0.42f, -h * 0.04f), icon * 1.3f, alpha);      // the 3D item pops out of the sticker
                x += icon * 0.8f - pad * 0.4f;
            }
            bool light = it.Col.Luminance > 0.62f;
            var baseline = new Vector2(x, ts.Y * 0.32f);
            if (!light) DrawStringOutline(font, baseline, it.Text, HorizontalAlignment.Left, -1, fs, (int)(fs * 0.2f), new Color(Mg.Ink, 0.85f * alpha));
            DrawString(font, baseline, it.Text, HorizontalAlignment.Left, -1, fs, light ? new Color(Mg.Ink, alpha) : new Color(Mg.Snow, alpha));
        }
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}

/// <summary>A split-screen player's own picture when an item or talent lands on their kart: a red vignette that snaps in and fades on a hit, soot
/// smudges darkening the picture for as long as the Soot Cloud lasts, a pink glow with hearts in a Group Hug. Two shared gradient textures; nothing
/// is drawn while no cue is live.</summary>
public partial class PopCellFx : Control
{
    public float SootTarget, LoveTarget;
    private float _soot, _love, _hit;
    private GradientTexture2D? _edge, _blob;   // per overlay, freed with it (a static Godot resource outlives the engine at quit)
    private static readonly (float X, float Y, float R)[] Smudges = [(0.12f, 0.2f, 0.32f), (0.86f, 0.16f, 0.3f), (0.08f, 0.78f, 0.3f), (0.9f, 0.82f, 0.34f), (0.5f, 0.06f, 0.26f), (0.32f, 0.52f, 0.2f), (0.7f, 0.44f, 0.18f), (0.5f, 0.95f, 0.24f)];

    public void Hit() => _hit = 1f;

    public void Step(float dt)
    {
        _soot = Mathf.MoveToward(_soot, SootTarget, dt * (SootTarget > _soot ? 6f : 1.6f));
        _love = Mathf.MoveToward(_love, LoveTarget, dt * (LoveTarget > _love ? 6f : 2f));
        _hit = Math.Max(0f, _hit - dt / 0.45f);
        Visible = _soot > 0.01f || _love > 0.01f || _hit > 0.01f;
        if (Visible) QueueRedraw();
    }

    private static GradientTexture2D Radial(bool edge)
    {
        var g = new Gradient();
        g.SetColor(0, edge ? new Color(1, 1, 1, 0) : Colors.White);
        g.SetColor(1, edge ? Colors.White : new Color(1, 1, 1, 0));
        g.SetOffset(0, edge ? 0.45f : 0f);
        g.SetOffset(1, 1f);
        return new GradientTexture2D { Gradient = g, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(edge ? 1.05f : 1f, 0.5f), Width = 128, Height = 128 };
    }

    public override void _Draw()
    {
        _edge ??= Radial(true); _blob ??= Radial(false);
        var s = Size;
        var full = new Rect2(Vector2.Zero, s);
        float t = (float)Time.GetTicksMsec() / 1000f;
        if (_soot > 0.01f)
        {
            DrawRect(full, new Color(0.08f, 0.07f, 0.07f, 0.3f * _soot));
            DrawTextureRect(_edge, full, false, new Color(0.06f, 0.05f, 0.05f, 0.9f * _soot));
            float m = Math.Min(s.X, s.Y);
            foreach (var (x, y, r) in Smudges)
            {
                float rr = r * m * (1f + 0.05f * Mathf.Sin(t * 1.3f + x * 9f)) * 2f;
                DrawTextureRect(_blob, new Rect2(new Vector2(x * s.X, y * s.Y) - Vector2.One * rr / 2, Vector2.One * rr), false, new Color(0.09f, 0.08f, 0.08f, 0.8f * _soot));
            }
        }
        if (_love > 0.01f)
        {
            DrawTextureRect(_edge, full, false, new Color(1f, 0.31f, 0.48f, 0.55f * _love));
            float m = Math.Min(s.X, s.Y);
            for (int i = 0; i < 6; i++)
            {
                float ph = (t * 0.45f + i * 0.31f) % 1f, side = i % 2 == 0 ? 0.06f : 0.94f;
                var c = new Vector2(s.X * side + Mathf.Sin(t * 2f + i) * m * 0.02f, s.Y * (1.05f - ph * 1.1f));
                float r = m * (0.035f + 0.01f * (i % 3));
                Ui.Icon.Draw(this, "heart", new Rect2(c - Vector2.One * r, Vector2.One * r * 2), new Color(1f, 0.31f, 0.48f, _love * Math.Min(1f, (1f - ph) * 3f)));
            }
        }
        if (_hit > 0.01f) DrawTextureRect(_edge, full, false, new Color(0.95f, 0.21f, 0.29f, 0.85f * _hit * _hit));
    }
}
