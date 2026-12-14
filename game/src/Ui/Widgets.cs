using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>Composite widgets built from the kit (no Godot classes of their own).</summary>
public static class Widgets
{
    /// <summary>Round-cornered picture (portrait or photo) of a fixed size.</summary>
    public static TextureRect Picture(Texture2D? tex, float size, float radiusFraction = 0.16f, bool grey = false)
    {
        var mat = new ShaderMaterial { Shader = Kit.Shader("round") };
        mat.SetShaderParameter("size", new Vector2(size, size));
        mat.SetShaderParameter("radius", size * radiusFraction);
        mat.SetShaderParameter("grey", grey ? 1f : 0f);
        return new TextureRect
        {
            Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore, Material = mat,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
        };
    }

    /// <summary>
    /// A live avatar head (the shared avatar component) on a rounded tile in the avatar's own colour, the animated
    /// counterpart of <see cref="Picture"/>. <paramref name="portrait"/> is the inner portrait: React on it.
    /// </summary>
    public static PanelBox LiveFace(string? avatarId, float size, out Characters.AvatarPortrait portrait, string? situation = null, bool live = true)
    {
        var info = Characters.AvatarFaces.Get(Characters.AvatarFaces.Resolve(avatarId));
        var tc = info?.Color ?? Pal.Frost;
        var tile = new PanelBox().Fill(tc.Lighter(0.45f), tc.Lighter(0.1f)).Radius(size * 0.18f).Border(4).Ring(2, new Color(1, 1, 1, 0.7f)).Shadow(6, 4, 0.3f)
            .Pat(info?.Style == "cool" ? Pattern.Stripes : info?.Style == "evil" ? Pattern.Diamonds : Pattern.Dots, new Color(1, 1, 1, 0.22f), 22);
        tile.SetPad(3, 3, 3, 3);
        tile.CustomMinimumSize = new Vector2(size, size);
        tile.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        tile.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        tile.MouseFilter = Control.MouseFilterEnum.Ignore;
        portrait = AvatarAdapter.Live(avatarId, (int)Math.Clamp(size * 1.2f, 96, 256), live);
        tile.AddChild(portrait);
        if (situation is not null) AvatarAdapter.React(portrait, situation);
        return tile;
    }

    /// <summary>Compact horizontal player tag: slot marker, portrait, name (gift-tag look).</summary>
    /// <param name="stretch">The chip fills the width it is given and the name takes the rest (shrinks, then ellipsis).</param>
    /// <param name="tag">The badge's tag when it is not the live game's (a past game's record).</param>
    public static PanelBox PlayerChip(PlayerView p, int slot, int fontSize = 30, bool marker = true, float maxNameWidth = 0, bool stretch = false, string? tag = null)
    {
        float h = fontSize * 1.5f;
        var chip = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(h * 0.45f).Border(4, p.Left ? Pal.InkSoft : Pal.Slot(slot).Darker(0.35f)).Ring(0).Shadow(6, 4, 0.25f);
        chip.SetPad(8, 5, 18, 5);
        var row = Kit.H(8);
        if (marker) row.AddChild(new SlotMarker(slot, h) { Tag = tag });
        row.AddChild(Picture(Kit.Portrait(p.AvatarId), h, 0.2f, p.Left));
        // names shrink to fit maxNameWidth (FitLabel, down to 60 %) instead of being cut off
        Label name = stretch ? Kit.Name(p.Name, fontSize, p.Left ? Pal.InkSoft : Pal.Ink).Expand()
            : maxNameWidth > 0 ? Kit.Name(p.Name, fontSize, p.Left ? Pal.InkSoft : Pal.Ink, maxNameWidth)
            : Kit.Text(p.Name, fontSize, p.Left ? Pal.InkSoft : Pal.Ink, true);
        row.AddChild(name);
        if (p.IsBot) row.AddChild(BotBadge(p, h * 0.82f));
        chip.AddChild(row);
        return chip;
    }

    /// <summary>The robot badge of a bot, in the colour of its skill, with the skill as tooltip.</summary>
    public static Bubble BotBadge(PlayerView p, float size)
    {
        var skill = p.BotSkill ?? Core.Contracts.BotSkill.Normal;
        var b = new Bubble("bot", BotSkillColor(skill), size) { TooltipText = I18n.T("bots.badge", ("skill", I18n.T("bots.skill." + skill.ToString().ToLowerInvariant()))) };
        b.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return b;
    }

    public static Color BotSkillColor(Core.Contracts.BotSkill? s) => s switch
    {
        Core.Contracts.BotSkill.Easy => Pal.Pine, Core.Contracts.BotSkill.Hard => Pal.Tangerine, Core.Contracts.BotSkill.Expert => Pal.Red, _ => Pal.Ice,
    };

    /// <summary>Perforated ticket with a small caption and a big letter-spaced code (room code, password).</summary>
    public static PanelBox Ticket(string caption, string code, int codeSize = 72, Color? codeColor = null, string? icon = null)
    {
        var t = PanelBox.Ticket();
        t.SetPad(26, 8, 26, 8);
        var cap = Kit.H(10);
        if (icon is not null) cap.AddChild(new Icon(icon, 30, Pal.InkSoft));
        cap.AddChild(Kit.Text(caption, 28, Pal.InkSoft, true));
        var codeLabel = Kit.Text(code, codeSize, codeColor ?? Pal.Ink, false);
        codeLabel.Name = "Code";
        codeLabel.AddThemeFontOverride("font", Spaced(codeSize > 60 ? 6 : 3));
        codeLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        var v = Kit.V(-6, cap, codeLabel);
        t.AddChild(v);
        return t;
    }

    private static readonly Dictionary<int, Font> SpacedFonts = new();

    /// <summary>Fredoka 700 with extra letter spacing (codes, timers).</summary>
    public static Font Spaced(int extra)
    {
        if (SpacedFonts.TryGetValue(extra, out var f)) return f;
        var fv = Fonts.Spaced(extra);
        return SpacedFonts[extra] = fv;
    }

    /// <summary>Row of mutually exclusive candy buttons; returns a setter that highlights the chosen index.</summary>
    public static (HBoxContainer row, Action<int> select) Segmented(string[] labels, int selected, Action<int> chosen, int fontSize = 28)
    {
        var row = Kit.H(10);
        var buttons = new List<CandyButton>();
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            var b = new CandyButton(labels[i], Candy.Neutral, fontSize) { Selected = i == selected };
            b.Pressed += () => chosen(idx);
            buttons.Add(b);
            row.AddChild(b);
        }
        return (row, sel => { for (int i = 0; i < buttons.Count; i++) buttons[i].Selected = i == sel; });
    }

    /// <summary>Round minigame badge drawn in code (docs/DESIGN.md §5) on a coloured disc.</summary>
    public static MinigameBadge Badge(string minigameId, float size = 120) => new(minigameId, size);

    public static Color MinigameColor(string id) => id switch
    {
        "sizzle" => Pal.Tangerine, "glide" => Pal.Ice, "trapdoor" => Pal.Grape, "bumper" => Pal.Gold, "rally" => Pal.Tangerine, _ => Pal.Pink,
    };

    /// <summary>A key cap hint such as [Esc] or [Enter].</summary>
    public static PanelBox KeyCap(string key, int size = 24)
    {
        var p = new PanelBox().Fill(Pal.Snow, new Color("E3DAF0")).Radius(10).Border(3).Ring(0).Shadow(3, 3, 0.3f);
        p.SetPad(12, 2, 12, 4);
        p.AddChild(Kit.Text(key, size, Pal.Ink, true));
        p.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return p;
    }

    /// <summary>Rosette for a place (1 gold, 2 silver, 3 bronze, others cream).</summary>
    public static Bubble PlaceBadge(int place, float size = 56) => new("star", Pal.Place(place), size, place.ToString());
}
