using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// The kart pick roster (<see cref="PickScreen"/>): one card per participant with the avatar and slot marker, the name, the real 3D kart in the picked paint
/// (<see cref="PickKarts"/>, over the cards), the talent (<see cref="TalentArt"/>) and a ready bauble. Drawn in code (36 cards stay cheap), laid out best-fit for 1 to 36
/// players: roomy cards (avatar column, name, kart, talent with its name) down to compact ones (avatar and kart over the name and talent disc).
/// A card punches when its player gets ready, its kart hops when the paint changes and settles at the hero angle once ready.
/// </summary>
public partial class PickBoard : Control
{
    private sealed class Card
    {
        public PlayerView P = null!;
        public int Slot, Paint, Talent;
        public bool Ready;
        public double Born = -1, Punch = -1, Changed = -1;
        public double ReadyAt = -10;
        public Texture2D? Pic;
        public string Avatar = "";
    }

    private readonly Dictionary<int, Card> _cards = new();
    private readonly List<int> _order = new();
    private double _t, _animUntil;
    private bool _first = true;
    /// <summary>The kart game of the pick ("rally" or "pop"): the car sheets differ (Rally's own speed tables and scales).</summary>
    private string _game = "rally";
    private Vector2 _cell;
    private int _cols = 1;
    public float Gap { get; set; } = 14;
    /// <summary>Card width / height limits.</summary>
    public float MinAspect { get; set; } = 1.3f;
    public float MaxAspect { get; set; } = 3.0f;
    public float MaxWidth { get; set; } = 620;
    /// <summary>A player got ready since the last sync (the screen plays the sound once for a batch).</summary>
    public int NewlyReady { get; private set; }
    public int Count => _order.Count;
    /// <summary>The card size the layout chose (compact below 150 px tall).</summary>
    public Vector2 CardSize => _cell;

    /// <summary>The real 3D karts drawn over the cards (one viewport for the whole board).</summary>
    private readonly PickKarts _karts = new();
    private readonly Dictionary<int, PickKarts.Slot> _kartSlots = new();

    public PickBoard()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;     // the 3D icons (Icons3D) are drawn well below their 512 px
        _karts.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_karts);
    }

    public void Sync(SessionView s, IEnumerable<PlayerView> players)
    {
        var slots = Players.Slots(s);
        _game = s.Minigame?.Id == "pop" ? "pop" : "rally";
        NewlyReady = 0;
        var list = players.ToList();
        foreach (var gone in _cards.Keys.Where(id => list.All(p => p.Id != id)).ToList()) _cards.Remove(gone);
        _order.Clear();
        int i = 0;
        foreach (var p in list)
        {
            int slot = slots.GetValueOrDefault(p.Id);
            int paint = p.Paint is { } pa && KartPaints.IsValid(pa) ? pa : ((slot % KartPaints.Count) + KartPaints.Count) % KartPaints.Count;
            int talent = Math.Max(0, TalentArt.IndexOf(p.Talent));
            if (!_cards.TryGetValue(p.Id, out var c))
            {
                c = new Card { Born = _t + (_first ? Math.Min(i * 0.03, 0.6) : 0), Paint = paint, Talent = talent, Ready = p.Ready };
                _cards[p.Id] = c;
            }
            else
            {
                if (p.Ready && !c.Ready) { c.Punch = _t; NewlyReady++; }
                if (p.Ready != c.Ready) c.ReadyAt = _t;
                if (paint != c.Paint || talent != c.Talent) c.Changed = _t;
            }
            if (c.Avatar != p.AvatarId) { c.Avatar = p.AvatarId; c.Pic = Kit.Portrait(p.AvatarId); }
            c.P = p; c.Slot = slot; c.Paint = paint; c.Talent = talent; c.Ready = p.Ready;
            _order.Add(p.Id);
            i++;
        }
        foreach (var id in _kartSlots.Keys.Where(id => !_cards.ContainsKey(id)).ToList()) _kartSlots.Remove(id);
        foreach (var id in _order)
        {
            var c = _cards[id];
            if (!_kartSlots.TryGetValue(id, out var ks)) _kartSlots[id] = ks = new PickKarts.Slot { Shown = false };
            ks.Paint = c.Paint; ks.Ready = c.Ready;
            ks.Car = Math.Max(0, RallyCars.All.ToList().FindIndex(x => x.Id == c.P.Car));        // the car the race will use (null: the Dasher)
        }
        _karts.Sync(_kartSlots);
        _first = false;
        _animUntil = _t + 1.0;
        Arrange();
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized) { Arrange(); QueueRedraw(); }
    }

    public override void _Process(double delta)
    {
        _t += delta;
        if (_t < _animUntil) QueueRedraw();
    }

    /// <summary>The column count and card size that give the largest cards within the aspect limits.</summary>
    private void Arrange()
    {
        int n = _order.Count;
        if (n == 0 || Size.X < 10 || Size.Y < 10) return;
        float best = -1;
        for (int cols = 1; cols <= n; cols++)
        {
            int rows = (n + cols - 1) / cols;
            float w = (Size.X - Gap * (cols - 1)) / cols, h = (Size.Y - Gap * (rows - 1)) / rows;
            if (w / h > MaxAspect) w = h * MaxAspect;
            if (w / h < MinAspect) h = w / MinAspect;
            if (w > MaxWidth) { h *= MaxWidth / w; w = MaxWidth; }
            float area = w * h;
            if (area > best + 1) { best = area; _cols = cols; _cell = new Vector2(w, h); }
        }
    }

    private Rect2 CellRect(int i)
    {
        int n = _order.Count, rows = (n + _cols - 1) / _cols;
        int row = i / _cols, col = i % _cols;
        int inRow = row == rows - 1 ? n - row * _cols : _cols;
        float rowW = inRow * _cell.X + (inRow - 1) * Gap;
        float totalH = rows * _cell.Y + (rows - 1) * Gap;
        float y0 = Math.Max(0, (Size.Y - totalH) / 2);
        return new Rect2((Size.X - rowW) / 2 + col * (_cell.X + Gap), y0 + row * (_cell.Y + Gap), _cell);
    }

    public override void _Draw()
    {
        for (int i = 0; i < _order.Count; i++)
        {
            var c = _cards[_order[i]];
            var ks = _kartSlots.GetValueOrDefault(_order[i]);
            if (_t < c.Born) { if (ks is not null) ks.Shown = false; continue; }
            var rect = CellRect(i);
            float k = 1f;
            float u = (float)(_t - c.Born) / 0.32f;
            if (u < 1) { float e = u - 1; k = 0.6f + 0.4f * (1 + 2.70158f * e * e * e + 1.70158f * e * e); }
            if (c.Punch >= 0) { float pu = (float)(_t - c.Punch) / 0.4f; if (pu < 1) k *= 1 + 0.08f * Mathf.Sin(pu * Mathf.Pi); }
            DrawSetTransform(rect.GetCenter(), 0, new Vector2(k, k));
            var kart = DrawCard(c, new Rect2(-rect.Size / 2, rect.Size));
            if (ks is not null)
            {
                ks.Shown = kart.Size.X > 16;
                ks.CardCentre = rect.GetCenter(); ks.Centre = rect.GetCenter() + kart.GetCenter(); ks.K = k;
                _karts.SetArea(kart.Size);
            }
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        _karts.Touch();
    }

    /// <summary>Draws a card around <paramref name="r"/> (centred on the origin) and returns its kart area, where <see cref="PickKarts"/> puts the 3D kart.</summary>
    private Rect2 DrawCard(Card c, Rect2 r)
    {
        float w = r.Size.X, h = r.Size.Y;
        bool compact = h < 150;
        float pad = Mathf.Clamp(h * 0.08f, 7, 16);
        var o = r.Position;
        // the card: cream (mint once ready, a 200 ms blend), ink rim, soft shadow
        float rb = Math.Clamp((float)(_t - c.ReadyAt) / 0.2f, 0, 1);
        var mint = new Color("DDF6E6");
        var sb = new StyleBoxFlat
        {
            BgColor = c.Ready ? Pal.Cream.Lerp(mint, rb) : mint.Lerp(Pal.Cream, rb), BorderColor = c.Ready ? Pal.DeepPine : Pal.Ink, AntiAliasing = true,
            ShadowColor = new Color(Pal.Ink, 0.35f), ShadowSize = 6, ShadowOffset = new Vector2(0, 4),
        };
        sb.SetBorderWidthAll((int)Mathf.Clamp(h * 0.025f, 3, 5));
        sb.SetCornerRadiusAll((int)Mathf.Clamp(h * 0.13f, 12, 28));
        DrawStyleBox(sb, r);
        var font = Fonts.Bold;
        var kart = new Rect2();

        var car = RallyCars.Get(c.P.Car);
        string carName = I18n.IsZh ? car.NameZh : car.NameEn;
        float a; Vector2 ap;
        float talentRow = Mathf.Clamp(h * 0.22f, 34, 50);
        if (!compact)
        {
            // the avatar column: the portrait with the talent under it (the right column is the player's and the car's)
            a = Math.Min(w * 0.34f, h - 2 * pad - talentRow - 4);
            ap = o + new Vector2(pad, pad);
        }
        else
        {
            a = h * 0.56f - pad;
            ap = o + new Vector2(pad, pad);
        }
        DrawAvatar(c, new Rect2(ap, new Vector2(a, a)));
        float ms = Mathf.Clamp(a * 0.42f, 28, 58);
        SlotMarker.Draw(this, new Rect2(ap - new Vector2(ms * 0.3f, ms * 0.3f), new Vector2(ms, ms)), c.Slot);

        if (!compact)
        {
            float x0 = ap.X + a + pad * 1.2f, rw = o.X + w - pad - x0;
            // name (top), leaving room for the ready bauble in the corner
            int nfs = (int)Mathf.Clamp(h * 0.16f, 28, 44);
            float bub = Mathf.Clamp(h * 0.26f, 36, 56);
            int fs = Kit.FitSize(c.P.Name, nfs, rw - bub * 0.55f, font);
            float ny = o.Y + pad + font.GetAscent(fs);
            DrawString(font, new Vector2(x0, ny), c.P.Name, HorizontalAlignment.Left, rw - bub * 0.5f, fs, Pal.Ink);
            float nameW = Math.Min(font.GetStringSize(c.P.Name, HorizontalAlignment.Left, -1, fs).X, rw - bub * 0.5f);
            Swatch(c.Paint, new Vector2(x0 + nameW + 8, ny - font.GetAscent(fs) * 0.36f), h, x0 + rw - bub * 0.5f);
            // talent under the avatar: its disc and its name (the disc alone when the name does not fit at 15 px)
            float tr = Mathf.Clamp(talentRow * 0.36f, 13, 18);
            float ty = ap.Y + a + 4 + talentRow / 2;
            string tn = TalentArt.Name(c.Talent);
            int tf = Kit.FitSize(tn, 17, a - 2 * tr - 5, font, 0.75f);
            bool label = tf >= 15 && font.GetStringSize(tn, HorizontalAlignment.Left, -1, tf).X <= a - 2 * tr - 5;
            float tw = label ? 2 * tr + 5 + font.GetStringSize(tn, HorizontalAlignment.Left, -1, tf).X : 2 * tr;
            var tc = new Vector2(ap.X + (a - tw) / 2 + tr, ty);
            TalentArt.Disc(this, c.Talent, tc, tr);
            if (label) DrawString(font, new Vector2(tc.X + tr + 5, ty + (font.GetAscent(tf) - font.GetDescent(tf)) / 2), tn, HorizontalAlignment.Left, -1, tf, TalentArt.ColorOf(c.Talent).Darkened(0.35f));
            // the car's name under the kart, and its biggest gain and loss when the card is big enough
            int cfs = (int)Mathf.Clamp(h * 0.105f, 17, 28);
            bool cmp = h >= 200 && rw >= 205;
            float bottom = o.Y + h - pad;
            if (cmp)
            {
                DrawComparison(RallyCarSheet.For(car, _game), new Vector2(x0 + rw / 2, bottom - 4), font, 16);
                bottom -= 22;
            }
            int cf = Kit.FitSize(carName, cfs, rw, font, 0.8f);
            DrawString(font, new Vector2(x0, bottom - font.GetDescent(cf)), carName, HorizontalAlignment.Center, rw, cf, Pal.Ink);
            // the kart between the name and the car's name (PickKarts draws it in 3D over the card)
            float ky0 = ny + pad * 0.4f, ky1 = bottom - font.GetAscent(cf) - font.GetDescent(cf) - 2;
            if (ky1 - ky0 > 16) kart = new Rect2(x0, ky0, rw, ky1 - ky0);
        }
        else
        {
            // top band: avatar | kart (to the right edge, the 3D kart needs the room); bottom band: the name, the paint swatch and the talent disc
            float kx0 = ap.X + a + pad * 0.6f, kx1 = o.X + w - pad * 0.6f;
            if (kx1 - kx0 > 16) kart = new Rect2(kx0, ap.Y, kx1 - kx0, a);
            float by = ap.Y + a + pad * 0.3f, bh = o.Y + h - pad * 0.6f - by;
            bool small = h < 120;
            float tr = small ? 17 : 20;
            var tc = new Vector2(o.X + w - pad - tr, by + bh / 2);
            TalentArt.Disc(this, c.Talent, tc, tr);
            // the player's name over the car's name, centred left of the talent disc
            float nw = tc.X - tr - pad * 0.5f - (o.X + pad);
            int fs = Kit.FitSize(c.P.Name, small ? 21 : 25, nw, font, 18f / 25f);
            int cf = Kit.FitSize(carName, small ? 14 : 16, nw, font, 14f / 16f);
            float lh = font.GetAscent(fs) + font.GetDescent(fs), ch = font.GetAscent(cf) + font.GetDescent(cf);
            float top = by + (bh - lh - ch - 1) / 2;
            DrawString(font, new Vector2(o.X + pad, top + font.GetAscent(fs)), c.P.Name, HorizontalAlignment.Center, nw, fs, Pal.Ink);
            DrawString(font, new Vector2(o.X + pad, top + lh + 1 + font.GetAscent(cf)), carName, HorizontalAlignment.Center, nw, cf, new Color("634D70"));
            // the paint swatch on the avatar tile's bottom border (every card has one, whatever the name's length)
            Swatch(c.Paint, new Vector2(ap.X + a / 2 - 9, ap.Y + a - 1), h, float.MaxValue);
        }

        // ready bauble on the top right corner
        float bs = Mathf.Clamp(h * 0.26f, 30, 56);
        Bubble.Draw(this, new Rect2(o + new Vector2(w - bs * 0.78f, -bs * 0.22f), new Vector2(bs, bs)), c.Ready ? "check" : "hourglass", c.Ready ? Pal.Pine : new Color("C9BEDD"));
        return kart;
    }

    /// <summary>The car's biggest gain and loss against the Dasher (RallyCarSheet, from the physics) as "+ Speed   − Accel" in pine and berry, centred
    /// on <paramref name="c"/>.X with the baseline at its Y; the Dasher reads "All-rounder".</summary>
    private void DrawComparison(RallyCarSheet.Sheet s, Vector2 c, Font font, int fs)
    {
        var parts = new List<(string Text, Color Col)>();
        if (s.Pros.Length > 0) parts.Add(("+ " + I18n.T("pick.stat." + s.Pros[0]), new Color("147A47")));
        if (s.Cons.Length > 0) parts.Add(("− " + I18n.T("pick.stat." + s.Cons[0]), new Color("B81F3A")));
        if (parts.Count == 0) parts.Add((I18n.T("pick.allround"), new Color("634D70")));
        const float gap = 14;
        float total = parts.Sum(p => font.GetStringSize(p.Text, HorizontalAlignment.Left, -1, fs).X) + gap * (parts.Count - 1);
        float x = c.X - total / 2;
        foreach (var (text, col) in parts)
        {
            DrawString(font, new Vector2(x, c.Y), text, HorizontalAlignment.Left, -1, fs, col);
            x += font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X + gap;
        }
    }

    /// <summary>The exact paint as a small capsule (dots for the light tones, stripes for the deep ones), left edge at <paramref name="at"/>.X, centred on its Y; skipped when it would pass <paramref name="maxX"/>.</summary>
    private void Swatch(int paint, Vector2 at, float cardH, float maxX)
    {
        var sz = cardH < 140 ? new Vector2(18, 8) : cardH < 220 ? new Vector2(24, 10) : new Vector2(32, 12);
        if (at.X + sz.X > maxX) return;
        var r = new Rect2(at - new Vector2(0, sz.Y / 2), sz);
        var col = Pal.Slot(paint);
        int tone = Pal.Tone(paint);
        var sb = new StyleBoxFlat { BgColor = col, BorderColor = Pal.Ink, AntiAliasing = true };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll((int)(sz.Y / 2));
        DrawStyleBox(sb, r);
        float rr = sz.Y / 2;
        if (tone == 1)
            for (float x = r.Position.X + rr; x < r.End.X - rr * 0.6f; x += sz.Y * 0.9f) DrawCircle(new Vector2(x, r.GetCenter().Y), sz.Y * 0.18f, new Color(1, 1, 1, 0.9f), true, -1, true);
        else if (tone == 2)
        {
            var c2 = col.Lightened(0.35f);
            for (float x = r.Position.X + rr; x < r.End.X - rr; x += sz.Y * 0.8f)
                DrawLine(new Vector2(x - sz.Y * 0.2f, r.End.Y - 2), new Vector2(x + sz.Y * 0.2f, r.Position.Y + 2), c2, Math.Max(1.5f, sz.Y * 0.2f), true);
        }
    }

    private void DrawAvatar(Card c, Rect2 r)
    {
        var col = Pal.Slot(c.Slot);
        var tile = new StyleBoxFlat { BgColor = col.Lighter(0.4f), BorderColor = Pal.Ink, AntiAliasing = true };
        tile.SetBorderWidthAll(3);
        tile.SetCornerRadiusAll((int)(r.Size.X * 0.16f));
        DrawStyleBox(tile, r);
        if (c.Pic is { } pic) DrawTextureRect(pic, r.Grow(-4), false);
    }
}
