using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>Palette and the 36 player slots of docs/DESIGN.md §2 and §6.</summary>
public static class Pal
{
    public static readonly Color Ink = new("3A2348"), Midnight = new("2E2656"), Twilight = new("4B3F8F"), Snow = new("FFFFFF"),
        Cream = new("FFF6E5"), Frost = new("EAF4FF"), Red = new("F2364B"), Berry = new("B81F3A"), Pine = new("27B36A"),
        DeepPine = new("147A47"), Gold = new("FFC93C"), Caramel = new("E08A1E"), Ice = new("38B6FF"), DeepIce = new("1378B8"),
        Pink = new("FF6FA3"), Grape = new("8A5CF6"), DeepGrape = new("5330B0"), Tangerine = new("FF8A1F"),
        Silver = new("C9D3E6"), Bronze = new("E0935A"), Sand = new("EAD9BD"), InkSoft = new("6B5580"),
        Night3 = new("231C45");

    public static Color Shadow => new(Ink, 0.35f);
    public static Color A(this Color c, float a) => new(c, a);

    private static readonly string[] Vivid = ["F2364B", "38B6FF", "FFC93C", "27B36A", "8A5CF6", "FF8A1F", "FF6FA3", "14C8B8", "3D6BFF", "9BD53A", "E24BD6", "B5733C"];
    private static readonly string[] Light = ["FF9AA5", "A5DDFF", "FFE59A", "8FE0B4", "C6B0FB", "FFC48A", "FFB9D2", "8BE6DC", "A3B8FF", "CDEB98", "F2A8EC", "DDB892"];
    private static readonly string[] Deep = ["A3182B", "1378B8", "B38600", "12754A", "5330B0", "B85A00", "C2356E", "0B7F78", "1F3BB3", "5E8F12", "9A2191", "6E4322"];

    /// <summary>Slot colour; <paramref name="slot"/> is 0-based (join order), wraps after 36.</summary>
    public static Color Slot(int slot)
    {
        slot = ((slot % 36) + 36) % 36;
        var set = (slot / 12) switch { 0 => Vivid, 1 => Light, _ => Deep };
        return new Color(set[slot % 12]);
    }

    /// <summary>0 vivid (solid), 1 light (dotted), 2 deep (striped).</summary>
    public static int Tone(int slot) => (((slot % 36) + 36) % 36) / 12;

    /// <summary>0 circle, 1 triangle, 2 square, 3 diamond, 4 star, 5 heart.</summary>
    public static int Shape(int slot)
    {
        slot = ((slot % 36) + 36) % 36;
        return (slot + 2 * (slot / 12)) % 6;
    }

    /// <summary>Text colour that reads on the slot colour.</summary>
    public static Color TextOn(int slot)
    {
        int tone = Tone(slot), hue = ((slot % 12) + 12) % 12;
        if (tone == 2) return Snow;
        if (tone == 0 && hue is 0 or 4 or 8) return Snow;
        return Ink;
    }

    /// <summary>Shader pattern id for the slot tone (0 none, 1 dots, 2 stripes).</summary>
    public static int SlotPattern(int slot) => Tone(slot);

    public static Color Darker(this Color c, float k = 0.25f) => new(c.R * (1 - k) * 0.96f, c.G * (1 - k) * 0.9f, c.B * (1 - k), c.A);
    public static Color Lighter(this Color c, float k = 0.25f) => c.Lerp(Snow, k);

    public static Color Place(int place) => place switch { 1 => Gold, 2 => Silver, 3 => Bronze, _ => Cream };

    public static readonly Color[] Party = [Red, Gold, Pine, Ice, Pink, Grape, Tangerine, Snow];
}

/// <summary>Player helpers shared by the screens.</summary>
public static class Players
{
    /// <summary>The server's stable seat (PlayerView.Slot, 0..35); null when a view carries none (negative).</summary>
    private static int? ServerSlot(PlayerView p) => p.Slot >= 0 ? p.Slot : null;

    /// <summary>0-based slot of a player: the server's stable slot, else the position in join order.</summary>
    public static int SlotOf(SessionView s, int playerId)
    {
        int i = 0;
        foreach (var p in s.Players.OrderBy(p => p.JoinSeq))
        {
            if (p.Id == playerId) return ServerSlot(p) ?? i;
            i++;
        }
        return 0;
    }

    public static Dictionary<int, int> Slots(SessionView s)
    {
        var d = new Dictionary<int, int>();
        int i = 0;
        foreach (var p in s.Players.OrderBy(p => p.JoinSeq)) { d[p.Id] = ServerSlot(p) ?? i; i++; }
        return d;
    }

    public static PlayerView? Find(SessionView s, int? id) => id is null ? null : s.Players.FirstOrDefault(p => p.Id == id);
    public static string Name(SessionView s, int? id) => Find(s, id)?.Name ?? (id is null ? "-" : "#" + id);
}
