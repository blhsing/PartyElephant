using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// The 3D icons of the kart games, rendered in Blender from textured models (assets-src/ui/icons3d/build_icons.py, art: astra, stage 3):
/// <c>res://assets/ui/icons3d/&lt;set&gt;/&lt;id&gt;.png</c>, 512 px, transparent, one studio for all. Sets: <c>badge</c> (rally, pop),
/// <c>talent</c> (KartTalents ids), <c>pop</c> (PopItems.Names), <c>rally</c> (RallyItems.Names), <c>event</c> (overtake, leadChange, finish, pop,
/// fall, crash, critterHit, boost). The phone has the same renders as 128 px WebP (web/play/img/icons3d, export_web.py).
/// A missing icon is null (the caller keeps its code-drawn art), logged once.
/// </summary>
public static class Icons3D
{
    private static readonly Dictionary<string, Texture2D?> Cache = new();

    public static Texture2D? Get(string set, string id)
    {
        string key = set + "/" + id;
        if (Cache.TryGetValue(key, out var t)) return t;
        string path = $"res://assets/ui/icons3d/{key}.png";
        t = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        if (t is null) Log.Warn("ui", "missing 3D icon " + path);
        return Cache[key] = t;
    }

    /// <summary>Draws an icon centred on <paramref name="c"/>, <paramref name="size"/> px square; false when it is missing.</summary>
    public static bool Draw(CanvasItem ci, string set, string id, Vector2 c, float size, float alpha = 1f)
    {
        if (Get(set, id) is not { } tex) return false;
        ci.DrawTextureRect(tex, new Rect2(c - new Vector2(size, size) / 2, new Vector2(size, size)), false, new Color(1, 1, 1, alpha));
        return true;
    }

    /// <summary>A ticker / pill icon: the set and id, or null for none.</summary>
    public readonly record struct Ref(string Set, string Id)
    {
        public static Ref? Event(string id) => new Ref("event", id);
        public static Ref? Talent(int talent) => talent is >= 0 and < TalentArt.Count ? new Ref("talent", PartyElephant.Core.Minigames.KartTalents.Ids[talent]) : null;
        public bool Draw(CanvasItem ci, Vector2 c, float size, float alpha = 1f) => Icons3D.Draw(ci, Set, Id, c, size, alpha);
    }
}
