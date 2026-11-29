using System;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// One row of the results / ranking board, drawn in code: place or rank bauble, slot marker, portrait, name,
/// "+points" chip, running total and a rank-change arrow. The screen animates its fields and position.
/// </summary>
public partial class RankRow : Control
{
    private int _badge;
    private float _total, _gainK, _deltaK;
    private int? _gain;
    private int _delta;
    private bool _grey;
    private Texture2D? _portrait;

    public PlayerView Player { get; private set; } = null!;
    public int Slot { get; private set; }

    public RankRow(PlayerView p, int slot)
    {
        Player = p;
        Slot = slot;
        _portrait = Kit.Portrait(p.AvatarId);
        _grey = p.Left;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public RankRow() { MouseFilter = MouseFilterEnum.Ignore; }

    private Characters.AvatarPortrait? _live;

    /// <summary>
    /// Shows the avatar through the shared avatar component instead of the still tile, so it can react (rank change).
    /// <paramref name="everyFrame"/> false re-renders only on a change (big boards).
    /// </summary>
    public void UseLiveAvatar(bool everyFrame)
    {
        if (_live is not null || Player is null) return;
        _live = AvatarAdapter.Live(Player.AvatarId, 128, everyFrame);
        if (_grey) _live.Modulate = new Color(0.75f, 0.75f, 0.8f, 0.8f);
        AddChild(_live);
        Resized += PlaceLive;
        PlaceLive();
        QueueRedraw();
    }

    /// <summary>Expression + gesture of the live avatar (no-op with a still tile).</summary>
    public void React(string situation) => AvatarAdapter.React(_live, situation);

    public bool HasLiveAvatar => _live is not null;

    private void PlaceLive()
    {
        if (_live is null) return;
        float h = Size.Y;
        float x = h * 1.04f + 2 + h * 0.7f + 4;
        // a head-and-shoulders picture reads best a little larger than the row, overlapping its top edge
        float ps = h * 1.12f;
        _live.Position = new Vector2(x - (ps - (h - 10)) / 2, h - ps - 3);
        _live.Size = new Vector2(ps, ps);
    }

    /// <summary>Number in the bauble (round place or overall rank); 0 hides it.</summary>
    public int Badge { get => _badge; set { if (_badge == value) return; _badge = value; QueueRedraw(); } }
    public float Total { get => _total; set { _total = value; QueueRedraw(); } }
    /// <summary>Points gained this round (null = did not take part).</summary>
    public int? Gain { get => _gain; set { _gain = value; QueueRedraw(); } }
    /// <summary>0..1 pop-in of the gain chip.</summary>
    public float GainK { get => _gainK; set { _gainK = value; QueueRedraw(); } }
    /// <summary>Rank change (positive = moved up).</summary>
    public int Delta { get => _delta; set { _delta = value; QueueRedraw(); } }
    public float DeltaK { get => _deltaK; set { _deltaK = value; QueueRedraw(); } }
    public bool Medal { get; set; } = true;
    public string NotPlayedText { get; set; } = "–";

    public override void _Draw()
    {
        if (Player is null) return;
        float w = Size.X, h = Size.Y;
        if (w < 20 || h < 10) return;
        var medal = Medal && _badge is >= 1 and <= 3 ? Pal.Place(_badge) : Pal.Cream;
        var bg = new StyleBoxFlat
        {
            BgColor = _grey ? new Color("DAD4E3") : _badge is >= 1 and <= 3 && Medal ? medal.Lerp(Pal.Snow, 0.62f) : Pal.Cream,
            BorderColor = _grey ? Pal.InkSoft : Pal.Ink, AntiAliasing = true,
            ShadowColor = new Color(Pal.Ink, 0.3f), ShadowSize = 5, ShadowOffset = new Vector2(0, 4),
        };
        bg.SetBorderWidthAll(4);
        bg.SetCornerRadiusAll((int)(h / 2));
        DrawStyleBox(bg, new Rect2(h * 0.35f, 0, w - h * 0.35f, h));
        // slot colour stripe behind the portrait
        var stripe = new StyleBoxFlat { BgColor = _grey ? new Color("B9B2C8") : Pal.Slot(Slot), AntiAliasing = true };
        stripe.SetCornerRadiusAll((int)(h / 2 - 4));
        DrawStyleBox(stripe, new Rect2(h * 0.35f + 4, 4, h * 1.9f, h - 8));

        float x = 0;
        float bs = h * 1.04f;
        if (_badge > 0) Bubble.Draw(this, new Rect2(x, (h - bs) / 2, bs, bs), "star", _grey ? new Color("B9B2C8") : medal, _badge.ToString());
        x += bs + 2;
        float ms = h * 0.7f;
        SlotMarker.Draw(this, new Rect2(x, (h - ms) / 2, ms, ms), Slot);
        x += ms + 4;
        float ps = h - 10;
        if (_portrait is not null && _live is null) DrawTextureRect(_portrait, new Rect2(x, 5, ps, ps), false, _grey ? new Color(0.75f, 0.75f, 0.8f, 0.8f) : Colors.White);
        x += ps + 12;
        if (Player.IsBot)
        {
            // robot badge before the name, in the colour of the bot's skill
            float bb = h * 0.56f;
            Bubble.Draw(this, new Rect2(x, (h - bb) / 2, bb, bb), "bot", _grey ? new Color("B9B2C8") : Widgets.BotSkillColor(Player.BotSkill));
            x += bb + 6;
        }

        var bold = Fonts.Bold;
        var black = Fonts.Black;
        int fs = (int)Mathf.Clamp(h * 0.56f, 22, 36);
        // right side: delta arrow, total, gain chip
        float right = w - h * 0.4f;
        float arrowW = h * 1.05f;
        if (_delta != 0 && _deltaK > 0.01f)
        {
            var col = _delta > 0 ? Pal.Pine : Pal.Red;
            float a = h * 0.44f * _deltaK;
            Icon.Draw(this, _delta > 0 ? "up" : "down", new Rect2(right - arrowW + 2, (h - a) / 2, a, a), col);
            DrawString(black, new Vector2(right - arrowW + a + 4, h / 2 + fs * 0.28f), Math.Abs(_delta).ToString(), HorizontalAlignment.Left, -1, (int)(fs * 0.78f), col);
        }
        right -= arrowW;
        float totalW = h * 1.35f;
        string total = ((int)Math.Round(_total)).ToString();
        int tfs = (int)(fs * 1.18f);
        var tsz = black.GetStringSize(total, HorizontalAlignment.Left, -1, tfs);
        DrawString(black, new Vector2(right - tsz.X, h / 2 + (black.GetAscent(tfs) - black.GetDescent(tfs)) / 2), total, HorizontalAlignment.Left, -1, tfs, _grey ? Pal.InkSoft : Pal.Ink);
        right -= totalW;
        if (_gainK > 0.01f)
        {
            string g = _gain is { } gv ? "+" + gv : NotPlayedText;
            int gfs = (int)(fs * 0.86f);
            var gs = bold.GetStringSize(g, HorizontalAlignment.Left, -1, gfs);
            float cw = gs.X + 22, chh = h * 0.66f;
            float k = _gainK;
            var center = new Vector2(right - cw / 2, h / 2);
            DrawSetTransform(center, 0, new Vector2(k, k));
            var chip = new StyleBoxFlat { BgColor = _gain is null ? new Color("C9BEDD") : _gain > 0 ? Pal.Pine : new Color("B9B2C8"), BorderColor = Pal.Ink, AntiAliasing = true };
            chip.SetBorderWidthAll(3);
            chip.SetCornerRadiusAll((int)(chh / 2));
            DrawStyleBox(chip, new Rect2(-cw / 2, -chh / 2, cw, chh));
            var gp = new Vector2(-gs.X / 2, (bold.GetAscent(gfs) - bold.GetDescent(gfs)) / 2);
            DrawStringOutline(bold, gp, g, HorizontalAlignment.Left, -1, gfs, 6, Pal.Ink);
            DrawString(bold, gp, g, HorizontalAlignment.Left, -1, gfs, Pal.Snow);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            right -= cw + 8;
        }
        else right -= 8;
        float nameW = right - x;
        int nfs = fs;
        while (nfs > 20 && bold.GetStringSize(Player.Name, HorizontalAlignment.Left, -1, nfs).X > nameW) nfs -= 2;
        DrawString(bold, new Vector2(x, h / 2 + (bold.GetAscent(nfs) - bold.GetDescent(nfs)) / 2), Player.Name, HorizontalAlignment.Left, nameW, nfs,
            _grey ? Pal.InkSoft : Pal.Ink);
    }
}
