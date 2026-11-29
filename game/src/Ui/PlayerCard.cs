using System;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Roster card of one player: avatar portrait on a gift-wrap card in the slot colour and pattern, slot marker
/// (shape + number), name plate and a status bauble (ready / waiting / offline / away / late / left / bot).
/// Lays itself out from its size, so the same card works from 36 small tiles to 4 big ones.
/// </summary>
public partial class PlayerCard : Control
{
    private readonly PanelBox _bg = new();
    private readonly PanelBox _plate = new();
    private readonly TextureRect _pic = new();
    private readonly Label _name;
    private readonly SlotMarker _marker = new(0);
    private readonly Bubble _badge = new("check", Pal.Pine);
    private readonly Bubble _bot = new("bot", Pal.Silver);
    private readonly Label _sub;
    private readonly ShaderMaterial _picMat = new();
    private string _avatar = "";
    private bool _grey;

    public int PlayerId { get; private set; } = -1;
    /// <summary>Show the Ready state (practice checklist) instead of only connection problems.</summary>
    public bool ShowReady { get; set; }
    /// <summary>Extra line under the name (points, "+3", …); empty hides it.</summary>
    public string Sub { get => _sub.Text; set { if (_sub.Text != value) { _sub.Text = value; _sub.Visible = value.Length > 0; Layout(); } } }
    public string BadgeGlyph => _badge.Visible ? _badge.Glyph : "";

    public PlayerCard()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _bg.Border(5).Ring(2, new Color(1, 1, 1, 0.7f)).Shadow(10, 6, 0.32f);
        AddChild(_bg);
        _pic.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        _pic.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        _pic.MouseFilter = MouseFilterEnum.Ignore;
        _picMat.Shader = Kit.Shader("round");
        _pic.Material = _picMat;
        AddChild(_pic);
        _plate.Fill(Pal.Snow, Pal.Cream).Border(4).Ring(0).Shadow(4, 3, 0.25f);
        _plate.Pad = 0;
        AddChild(_plate);
        _name = Kit.Text("", 28, Pal.Ink, true, 0, null, HorizontalAlignment.Center);
        _name.ClipText = true;
        _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_name);
        _sub = Kit.Text("", 24, Pal.Ink, true, 0, null, HorizontalAlignment.Center);
        _sub.Visible = false;
        AddChild(_sub);
        AddChild(_marker);
        AddChild(_bot);
        AddChild(_badge);
        _badge.Visible = false;
        _bot.Visible = false;
        _marker.CustomMinimumSize = Vector2.Zero;
        _badge.CustomMinimumSize = Vector2.Zero;
        _bot.CustomMinimumSize = Vector2.Zero;
    }

    public void Bind(PlayerView p, int slot)
    {
        PlayerId = p.Id;
        if (_avatar != p.AvatarId) { _avatar = p.AvatarId; _pic.Texture = Kit.Portrait(p.AvatarId); }
        _marker.Slot = slot;
        var col = Pal.Slot(slot);
        _bg.Fill(col.Lighter(0.22f), col);
        _bg.Pat((Pattern)Pal.SlotPattern(slot) == Pattern.None ? Pattern.Sparkles : (Pattern)Pal.SlotPattern(slot),
            new Color(1, 1, 1, Pal.Tone(slot) == 0 ? 0.14f : 0.3f), 22);
        if (_name.Text != p.Name) { _name.Text = p.Name; FitName(); }
        _bot.Visible = p.IsBot;

        string? glyph = null;
        Color bc = Pal.Pine;
        if (p.Left) { glyph = "door"; bc = new Color("9A93AD"); }
        else if (!p.Connected && !p.IsBot) { glyph = "wifiOff"; bc = Pal.Tangerine; }
        else if (p.Hidden) { glyph = "eye"; bc = Pal.Gold; }
        else if (p.Late) { glyph = "clock"; bc = Pal.Ice; }
        else if (ShowReady) { glyph = p.Ready ? "check" : "hourglass"; bc = p.Ready ? Pal.Pine : Pal.Gold; }
        else if (p.IsProvider) { glyph = "wifi"; bc = Pal.Ice; }
        bool was = _badge.Visible;
        string old = _badge.Glyph;
        _badge.Visible = glyph is not null;
        if (glyph is not null)
        {
            _badge.Set(glyph, bc);
            if ((!was || old != glyph) && IsInsideTree() && glyph is "check") Kit.Punch(_badge, 1.5f);
        }
        bool grey = p.Left;
        if (grey != _grey)
        {
            _grey = grey;
            _picMat.SetShaderParameter("grey", grey ? 1f : 0f);
            _bg.Set("dim", grey ? 0.8f : 0f);
            _name.AddThemeColorOverride("font_color", grey ? Pal.InkSoft : Pal.Ink);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized || what == NotificationReady) Layout();
    }

    private int _nameSize = 28;

    private void Layout()
    {
        float w = Size.X, h = Size.Y;
        if (w < 8 || h < 8) return;
        float pad = Mathf.Clamp(w * 0.07f, 6, 16);
        float plateH = Mathf.Clamp(w * 0.3f, 44, 64);
        float subH = _sub.Visible ? plateH * 0.72f : 0;
        float picSide = Math.Min(w - pad * 2, h - pad * 2 - plateH - subH - pad * 0.4f);
        _bg.Position = Vector2.Zero;
        _bg.Size = Size;
        _bg.Radius(Mathf.Clamp(w * 0.13f, 12, 30));
        _pic.Position = new Vector2((w - picSide) / 2, pad);
        _pic.Size = new Vector2(picSide, picSide);
        _picMat.SetShaderParameter("size", _pic.Size);
        _picMat.SetShaderParameter("radius", picSide * 0.14f);
        float py = pad + picSide + pad * 0.5f;
        float ph = h - py - pad * 0.7f;
        _plate.Position = new Vector2(pad * 0.7f, py);
        _plate.Size = new Vector2(w - pad * 1.4f, ph);
        _plate.Radius(Math.Min(18, ph * 0.3f));
        float nameH = ph - subH;
        _name.Position = new Vector2(pad * 0.7f + 8, py);
        _name.Size = new Vector2(w - pad * 1.4f - 16, nameH);
        _sub.Position = new Vector2(pad * 0.7f + 8, py + nameH - 6);
        _sub.Size = new Vector2(w - pad * 1.4f - 16, subH);
        _nameSize = (int)Mathf.Clamp(nameH * 0.64f, 28, 40);
        _sub.AddThemeFontSizeOverride("font_size", (int)Mathf.Clamp(subH * 0.72f, 22, 32));
        FitName();
        float ms = Mathf.Clamp(w * 0.3f, 36, 62);
        _marker.Position = new Vector2(-ms * 0.2f, -ms * 0.2f);
        _marker.Size = new Vector2(ms, ms);
        float bs = Mathf.Clamp(w * 0.3f, 36, 60);
        _badge.Position = new Vector2(w - bs * 0.8f, -bs * 0.2f);
        _badge.Size = new Vector2(bs, bs);
        _badge.PivotOffset = _badge.Size / 2;
        float os = Mathf.Clamp(w * 0.2f, 26, 44);
        _bot.Position = new Vector2(w - pad - os * 0.9f, pad + picSide - os * 0.9f);
        _bot.Size = new Vector2(os, os);
    }

    private void FitName()
    {
        // shrink long names a little before clipping; never below the 28 px roster minimum of DESIGN §3 unless tiny
        int fs = _nameSize;
        float avail = _name.Size.X;
        if (avail > 0)
            while (fs > 24 && Fonts.Bold.GetStringSize(_name.Text, HorizontalAlignment.Left, -1, fs).X > avail) fs -= 2;
        _name.AddThemeFontSizeOverride("font_size", fs);
    }
}
