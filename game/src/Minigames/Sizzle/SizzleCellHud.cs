using System;
using Godot;
using PartyElephant.Game.Characters;
using Expression = PartyElephant.Game.Characters.Expression;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// 2D overlay of one Sizzle Cube split-screen cell: slot-colour border, avatar portrait + name badge, six face pips
/// with the faces-done count, the "flip!" cue, the lost-cube note and the finisher ribbon. Sizes follow the cell.
/// </summary>
public partial class SizzleCellHud : Control
{
    public int Slot;
    public string PlayerName = "";
    public Texture2D? Portrait;
    public int Done { get; private set; }
    public int State { get; private set; }
    public bool Winner { get; private set; }

    private float _cue, _donePunch, _lost, _win;
    private double _t;
    private bool _dirty = true;
    private Vector2 _lastSize;
    private readonly System.Collections.Generic.Dictionary<(Color, int), StyleBoxFlat> _boxes = new();

    public SizzleCellHud()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public void SetState(int state, int done)
    {
        if (done != Done) { if (done > Done) _donePunch = 1; Done = done; _dirty = true; }
        if (state != State) _dirty = true;
        State = state;
    }

    /// <summary>The portrait badge reacts too (it is the only "face" in tiny cells): 1 cheer (hop + star), 2 dismay (shake + drop).</summary>
    public void React(int kind, float seconds)
    {
        _reactKind = kind; _reactT = seconds; _reactLen = seconds; _dirty = true;
        _face?.Actor.SetExpression(kind == 1 ? Expression.Happy : kind == 2 ? Expression.Surprised : Expression.Disappointed, seconds);
    }
    private int _reactKind;
    private AvatarPortrait? _face;
    private Rect2 _faceRect;

    /// <summary>Replaces the still portrait by a live <see cref="AvatarPortrait"/> (re-rendered only when its expression
    /// changes) so the badge shows the avatar's facial expressions: for cells too small for a 3D spectator.</summary>
    public void UseLiveFace(string? avatarId)
    {
        _face = AvatarPortrait.Create(avatarId, 96, false, live: false);
        _face.Actor.ShowEmotes = false;
        _face.Actor.SetExpression(Expression.Effort);
        AddChild(_face);
    }

    /// <summary>Lasting face of the live badge (no-op without one).</summary>
    public void SetFace(Expression e) => _face?.Actor.SetExpression(e);
    private float _reactT, _reactLen = 1;

    /// <summary>Round over: drop the flip cue.</summary>
    public void Freeze() { if (State == 1) State = 0; _dirty = true; }

    public void FlashLost() { _lost = 1.4f; _dirty = true; }

    /// <summary>Finishing place (1 = first), shown under DONE; 0 = not finished.</summary>
    public int Place { get; private set; }

    public void SetPlace(int place)
    {
        if (place == Place) return;
        Place = place;
        _dirty = true;
    }

    public void SetWinner()
    {
        if (Winner) return;
        Winner = true;
        _win = 0.001f;
        _dirty = true;
        _face?.Actor.SetExpression(Expression.Cheering);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _t += delta;
        bool reacting = _reactT > 0 || _cue > 0 || _lost > 0 || _donePunch > 0;   // before the timers move: one more redraw after an effect ends
        _cue = Mathf.MoveToward(_cue, State == 1 ? 1 : 0, dt * 8);
        _donePunch = Mathf.Max(0, _donePunch - dt * 3);
        _lost = Mathf.Max(0, _lost - dt);
        if (_reactT > 0) _reactT = Mathf.Max(0, _reactT - dt);
        bool anim = reacting || _cue > 0 || _donePunch > 0 || _lost > 0 || (_win > 0 && _win < 1) || State == 1 || _reactT > 0 || Winner;
        if (_win > 0) _win = Mathf.Min(1, _win + dt * 2.5f);
        if (Size != _lastSize) { _lastSize = Size; _dirty = true; }
        if (anim || _dirty) { _dirty = false; QueueRedraw(); }
        if (_face is not null && _faceRect.Size.X > 1)
        {
            // the portrait control has a fixed 96 px minimum size: scale it into the badge
            _face.Size = new Vector2(96, 96);
            _face.Scale = _faceRect.Size / 96f;
            _face.Position = _faceRect.Position;
        }
    }

    public override void _Draw()
    {
        var size = Size;
        if (size.X < 8 || size.Y < 8) return;
        var font = Mg.Font;
        float u = Mathf.Clamp(size.Y / 540f, 0.30f, 1.25f);      // 1 at a quarter-screen cell
        Color slot = Mg.SlotColor(Slot);
        float bw = Mathf.Max(3, 7 * u);
        int rad = (int)Mathf.Max(4, 18 * u);

        // border (slot colour, ink line inside; gold for the finisher)
        Color border = Winner ? Mg.Gold : slot;
        var sb = new StyleBoxFlat
        {
            BgColor = Colors.Transparent, DrawCenter = false, BorderColor = border, AntiAliasing = true,
            BorderWidthLeft = (int)bw, BorderWidthRight = (int)bw, BorderWidthTop = (int)bw, BorderWidthBottom = (int)bw,
            CornerRadiusTopLeft = rad, CornerRadiusTopRight = rad, CornerRadiusBottomLeft = rad, CornerRadiusBottomRight = rad,
        };
        DrawStyleBox(sb, new Rect2(Vector2.Zero, size));
        var ink = new StyleBoxFlat
        {
            BgColor = Colors.Transparent, DrawCenter = false, BorderColor = Mg.Ink, AntiAliasing = true,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = rad, CornerRadiusTopRight = rad, CornerRadiusBottomLeft = rad, CornerRadiusBottomRight = rad,
        };
        DrawStyleBox(ink, new Rect2(new Vector2(bw - 1, bw - 1), size - new Vector2(bw - 1, bw - 1) * 2));
        if (State == 1)
        {
            // "flip now" glow frame
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)_t * 12);
            var glow = (StyleBoxFlat)sb.Duplicate();
            glow.BorderColor = new Color(Mg.Gold, (0.55f + 0.45f * pulse) * _cue);
            int gw = (int)(bw * 1.6f);
            glow.BorderWidthLeft = glow.BorderWidthRight = glow.BorderWidthTop = glow.BorderWidthBottom = gw;
            DrawStyleBox(glow, new Rect2(new Vector2(bw, bw), size - new Vector2(bw, bw) * 2));
        }

        // name badge (bottom left): portrait + tag
        float ts = Mathf.Max(20, 34 * u);
        float th = ts * 1.5f;
        float pad = bw + 5 * u;
        float ps = Mathf.Min(size.Y * 0.36f, Mathf.Max(th, 110 * u));
        var pr = new Rect2(pad, size.Y - pad - ps, ps, ps);
        // badge reaction: hop when cheering / celebrating, shake when dismayed
        int rk = Winner ? 3 : _reactT > 0 ? _reactKind : 0;
        if (rk == 1) pr.Position -= new Vector2(0, Mathf.Abs(Mathf.Sin((_reactLen - _reactT) * 11f)) * ps * 0.22f);
        else if (rk == 2) pr.Position += new Vector2(Mathf.Sin((float)_t * 42f) * ps * 0.05f, 0);
        else if (rk == 3) pr.Position -= new Vector2(0, Mathf.Abs(Mathf.Sin((float)_t * 5.5f)) * ps * 0.14f);
        _faceRect = pr;
        if (Portrait is not null || _face is not null)
        {
            DrawRoundRect(pr.Grow(3), Mg.Ink, 0.2f * ps);
            DrawRoundRect(pr.Grow(1.5f), slot, 0.18f * ps);
            if (_face is not null) DrawRoundRect(pr, slot.Lightened(0.45f), 0.16f * ps);
            else DrawTextureRect(Portrait, pr, false);
            if (rk == 1 || rk == 3)
            {
                var st = MgNameTag.MarkerPoints(4, pr.Position + new Vector2(ps * 0.9f, ps * 0.08f), ps * 0.2f);
                DrawColoredPolygon(st, Mg.Gold);
                DrawPolyline([.. st, st[0]], Mg.Ink, Mathf.Max(1.5f, ps * 0.03f), true);
            }
            else if (rk == 2)
            {
                // sweat drop
                var c = pr.Position + new Vector2(ps * 0.9f, ps * 0.16f);
                float r = ps * 0.11f;
                Vector2[] drop = [c + new Vector2(0, -r * 1.9f), c + new Vector2(r * 0.9f, 0), c + new Vector2(r * 0.6f, r * 0.75f), c + new Vector2(0, r), c + new Vector2(-r * 0.6f, r * 0.75f), c + new Vector2(-r * 0.9f, 0)];
                DrawColoredPolygon(drop, Mg.Ice);
                DrawPolyline([.. drop, drop[0]], Mg.Ink, Mathf.Max(1.5f, ps * 0.03f), true);
            }
        }
        float nx = Portrait is not null || _face is not null ? pad + ps + 5 * u : pad;
        string name = PlayerName;
        float maxW = size.X * 0.56f - nx;      // the pips box sits at the bottom right
        float markW = ts * 1.3f;
        // budget-long names (PLAN §3) shrink to ≥ 80 % before the tag would clip them
        int nts = Ui.Kit.FitSize(name, (int)ts, maxW - markW - ts * 0.7f, font);
        var nsz = font.GetStringSize(name, HorizontalAlignment.Left, -1, nts);
        float tagW = Mathf.Min(maxW, markW + nsz.X + ts * 0.7f);
        var tag = new Rect2(nx, size.Y - pad - th, tagW, th);
        DrawRoundRect(tag.Grow(2.5f), Mg.Ink, th * 0.45f);
        DrawRoundRect(tag, slot, th * 0.42f);
        DrawRoundRect(tag.Grow(-2.5f), Mg.Cream, th * 0.38f);
        var mc = new Vector2(tag.Position.X + markW / 2 + 3, tag.Position.Y + th / 2);
        MgNameTag.DrawMarker(this, Mg.SlotMarker(Slot), mc, markW * 0.36f, slot, Mg.Ink, 0);
        string num = (Slot + 1).ToString();
        int nfs = (int)(ts * (num.Length > 1 ? 0.56f : 0.68f));
        var numSz = font.GetStringSize(num, HorizontalAlignment.Left, -1, nfs);
        DrawString(font, mc + new Vector2(-numSz.X / 2, font.GetAscent(nfs) - font.GetHeight(nfs) / 2), num, HorizontalAlignment.Left, -1, nfs,
            Mg.SlotTextWhite(Slot) ? Colors.White : Mg.Ink);
        float baseY = tag.Position.Y + th / 2 + font.GetAscent(nts) - font.GetHeight(nts) / 2;
        DrawString(font, new Vector2(tag.Position.X + markW + 6, baseY), name, HorizontalAlignment.Left, tagW - markW - 12, nts, Mg.Ink,
            TextServer.JustificationFlag.None, TextServer.Direction.Auto, TextServer.Orientation.Horizontal);

        // faces done (top right): six pips + n/6
        float pip = Mathf.Max(11, 24 * u);
        float gapx = pip * 0.28f;
        float totalW = 6 * pip + 5 * gapx;
        string cnt = $"{Done}/6";
        int cfs = (int)Mathf.Max(20, 40 * u * (1 + 0.4f * _donePunch));
        var csz = font.GetStringSize(cnt, HorizontalAlignment.Left, -1, cfs);
        float boxH = pip + 10 * u + 6;
        float boxW = totalW + csz.X + 26 * u + 10;
        var box = new Rect2(size.X - pad - boxW, size.Y - pad - boxH, boxW, boxH);   // bottom right: the top corners belong to the TV HUD
        DrawRoundRect(box.Grow(2.5f), Mg.Ink, boxH * 0.5f);
        DrawRoundRect(box, new Color(Mg.Cream, 0.96f), boxH * 0.46f);
        float px = box.Position.X + 9 * u + 4;
        float pyc = box.Position.Y + boxH / 2;
        for (int i = 0; i < 6; i++)
        {
            var c = new Vector2(px + pip / 2 + i * (pip + gapx), pyc);
            bool on = i < Done;
            float rr = pip / 2 * (on && i == Done - 1 ? 1 + 0.5f * _donePunch : 1);
            DrawRoundRect(new Rect2(c - new Vector2(rr, rr), new Vector2(rr, rr) * 2), Mg.Ink, rr * 0.5f);
            DrawRoundRect(new Rect2(c - new Vector2(rr, rr) * 0.8f, new Vector2(rr, rr) * 1.6f), on ? new Color("C9692E") : new Color("F6A3AC"), rr * 0.4f);
            if (on)
            {
                DrawLine(c + new Vector2(-rr * 0.4f, 0), c + new Vector2(-rr * 0.08f, rr * 0.34f), Colors.White, Mathf.Max(1.5f, rr * 0.26f), true);
                DrawLine(c + new Vector2(-rr * 0.08f, rr * 0.34f), c + new Vector2(rr * 0.45f, -rr * 0.36f), Colors.White, Mathf.Max(1.5f, rr * 0.26f), true);
            }
        }
        DrawString(font, new Vector2(box.End.X - csz.X - 9 * u - 3, pyc + font.GetAscent(cfs) - font.GetHeight(cfs) / 2), cnt, HorizontalAlignment.Left, -1, cfs, Mg.Ink);

        // cue text
        if (_cue > 0.01f && !Winner)
        {
            string text = I18n.T("mgScenes.sizzle.flip");
            float wob = 1 + 0.08f * Mathf.Sin((float)_t * 14);
            int fs = (int)(Mathf.Max(28, 104 * u) * Mg.EaseOutBack(_cue) * wob);
            DrawToy(font, text, new Vector2(size.X * 0.44f, size.Y * 0.17f + pad), fs, Mg.Gold, Mathf.Min(1, _cue * 3));
        }
        if (_lost > 0 && !Winner)
        {
            string text = I18n.T("mgScenes.sizzle.oops");
            int fs = (int)Mathf.Max(26, 90 * u);
            DrawToy(font, text, new Vector2(size.X * 0.44f, size.Y * 0.17f + pad), fs, Mg.IceLight, Mathf.Min(1, _lost * 3));
        }
        if (Winner)
        {
            // gold ribbon across the top-left corner + big done text
            float k = Mg.EaseOutBack(_win);
            string text = I18n.T("mgScenes.sizzle.done");
            int fs = (int)(Mathf.Max(28, 104 * u) * k);
            DrawToy(font, text, new Vector2(size.X * 0.5f, size.Y * 0.17f + pad), fs, Mg.Gold, 1);
            if (Place > 0)
            {
                // finishing place under DONE (everyone can finish now, so the place is what matters)
                string ord = Place % 100 is >= 11 and <= 13 ? "th"
                    : (Place % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
                string place = I18n.T("mgScenes.sizzle.place").Replace("{n}", Place.ToString()).Replace("{ord}", ord);
                int pfs = (int)(Mathf.Max(20, 60 * u) * k);
                var pc = Place switch { 1 => Mg.Gold, 2 => new Color("C9D3E6"), 3 => new Color("E0935A"), _ => Colors.White };
                DrawToy(font, place, new Vector2(size.X * 0.5f, size.Y * 0.17f + pad + fs * 0.85f), pfs, pc, 1);
            }
            float rw = Mathf.Max(60, 190 * u) * k;
            var a = new Vector2(0, rw); var b = new Vector2(rw, 0);
            float w = rw * 0.3f;
            DrawColoredPolygon([a, b, b + new Vector2(w, 0), a + new Vector2(0, w)], Mg.Gold);
            DrawPolyline([a, b], Mg.Ink, 2.5f, true);
            DrawPolyline([a + new Vector2(0, w), b + new Vector2(w, 0)], Mg.Ink, 2.5f, true);
            var star = MgNameTag.MarkerPoints(4, new Vector2(rw * 0.42f, rw * 0.42f) + new Vector2(w, w) * 0.25f, w * 0.34f);
            DrawColoredPolygon(star, Colors.White);
        }
    }

    private void DrawRoundRect(Rect2 r, Color c, float radius)
    {
        int rr = (int)Mathf.Max(1, radius);
        if (!_boxes.TryGetValue((c, rr), out var sb))
        {
            if (_boxes.Count > 64) _boxes.Clear();
            _boxes[(c, rr)] = sb = new StyleBoxFlat { BgColor = c, CornerRadiusTopLeft = rr, CornerRadiusTopRight = rr, CornerRadiusBottomLeft = rr, CornerRadiusBottomRight = rr, AntiAliasing = true };
        }
        DrawStyleBox(sb, r);
    }

    /// <summary>Toy-letter text: ink outline + white sticker edge, centred.</summary>
    private void DrawToy(Font font, string text, Vector2 center, int fs, Color col, float alpha)
    {
        if (fs < 6) return;
        var sz = font.GetStringSize(text, HorizontalAlignment.Left, -1, fs);
        var pos = new Vector2(center.X - sz.X / 2, center.Y + font.GetAscent(fs) - font.GetHeight(fs) / 2);
        int o1 = Math.Max(3, fs / 6), o2 = Math.Max(2, fs / 12);
        DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, fs, o1 + o2, new Color(1, 1, 1, alpha));
        DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, fs, o1, new Color(Mg.Ink, alpha));
        DrawString(font, pos, text, HorizontalAlignment.Left, -1, fs, new Color(col, alpha));
    }
}
