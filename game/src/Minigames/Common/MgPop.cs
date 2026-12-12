using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Comic "BONK!" pops in screen space (a jagged starburst with toy-letter text) for impacts: drawn on the minigame HUD,
/// so the 3D floor never clips them. One control draws all live pops; a few at a time.
/// </summary>
public partial class MgPop : Control
{
    private struct Item
    {
        public Vector2 Pos;
        public float T, Max, Scale, Tilt;
        public string Text;
        public Color Col;
        public int Seed;
    }

    private readonly List<Item> _items = new();
    private int _seed;
    public int MaxLive = 3;
    /// <summary>Rectangles a pop must stay clear of by <see cref="Margin"/> px (name tags and badges, HUD coordinates).</summary>
    public System.Func<IEnumerable<Rect2>>? Exclusions;
    public const float Margin = 12f;
    /// <summary>Opaque pops (cream fill) instead of the old semi-transparent ones.</summary>
    public bool Opaque = true;
    /// <summary>Width of the starburst at scale 1 (HUD px): pass scale = wanted width / BaseWidth.</summary>
    public const float BaseWidth = 185f;

    public MgPop()
    {
        Name = "Pops";
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 15;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Pop at <paramref name="pos"/> (HUD coordinates); scale ≈ 0.6 (small bump) … 1.5 (huge hit).</summary>
    public void Show(Vector2 pos, string text, float scale, Color col)
    {
        if (_items.Count >= MaxLive) return;          // capped: extra hits rely on the ground shockwave
        _seed++;
        _items.Add(new Item
        {
            Pos = pos, T = 0, Max = 0.35f, Scale = scale, Text = text, Col = col, Seed = _seed,
            Tilt = Mathf.DegToRad(((_seed * 37) % 21) - 10),
        });
        QueueRedraw();
    }

    // pop half extent at scale 1 (the burst's widest spikes, with the pop-in overshoot)
    private static Vector2 Half(float scale) => new Vector2(74f * 1.25f * 1.15f, 74f * 1.15f) * scale;

    /// <summary>Moves <paramref name="pos"/> to the nearest spot where the burst keeps <see cref="Margin"/> clear of every
    /// exclusion rectangle (and inside the HUD), searching outwards; false when there is none within reach.</summary>
    private bool Clear(ref Vector2 pos, float scale)
    {
        var half = Half(scale) * 0.8f;      // the visible mass: spikes are thin
        var ex = new List<Rect2>(Exclusions!());
        var area = new Rect2(Vector2.Zero, GetParent() is Control pc ? pc.Size : Size).Grow(-4);
        bool Free(Vector2 p)
        {
            var r = new Rect2(p - half, half * 2);
            if (!area.Encloses(r)) return false;
            r = r.Grow(Margin);
            foreach (var e in ex) if (e.Intersects(r)) return false;
            return true;
        }
        if (Free(pos)) return true;
        for (int ring = 1; ring <= 4; ring++)
        {
            float d = ring * Mathf.Max(half.X, half.Y) * 0.55f;
            Vector2 best = pos; float bestD = float.MaxValue;
            for (int a = 0; a < 16; a++)
            {
                float ang = Mathf.Tau * a / 16;
                var q = pos + new Vector2(Mathf.Cos(ang) * d * 1.3f, Mathf.Sin(ang) * d);
                if (Free(q) && (q - pos).LengthSquared() < bestD) { best = q; bestD = (q - pos).LengthSquared(); }
            }
            if (bestD < float.MaxValue) { pos = best; return true; }
        }
        return false;
    }

    public override void _Process(double delta)
    {
        if (_items.Count == 0) return;
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var it = _items[i];
            it.T += (float)delta;
            if (it.T >= it.Max) _items.RemoveAt(i);
            else _items[i] = it;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = Mg.Font;
        foreach (var it in _items)
        {
            float k = it.T / it.Max;
            float s = it.Scale * Mg.EaseOutBack(Mathf.Min(1, it.T / 0.08f)) * (1 + 0.1f * k);
            float a = (Opaque ? 1f : 0.8f) * Mathf.Clamp((1 - k) / 0.5f, 0, 1);      // semi-transparent, fades over its second half
            if (s <= 0.01f) continue;
            DrawSetTransform(it.Pos + new Vector2(0, -18 * k * it.Scale), it.Tilt, Vector2.One * s);
            // starburst: 12 spikes, jittered per pop
            const int Spikes = 12;
            var pts = new Vector2[Spikes * 2];
            for (int j = 0; j < Spikes * 2; j++)
            {
                float ang = Mathf.Tau * j / (Spikes * 2);
                float jit = 0.85f + 0.3f * Mg.Hash(it.Seed * 31 + j);
                float r = (j % 2 == 0 ? 74f : 46f) * jit;
                pts[j] = new Vector2(Mathf.Cos(ang) * r * 1.25f, Mathf.Sin(ang) * r);
            }
            DrawColoredPolygon(pts, Opaque ? new Color(Mg.Cream, a) : new Color(it.Col, a));
            var outline = new Vector2[pts.Length + 1];
            pts.CopyTo(outline, 0);
            outline[^1] = pts[0];
            DrawPolyline(outline, new Color(Mg.Ink, a), 5f, true);
            if (Opaque) DrawPolyline(outline, new Color(it.Col, a), 2f, true);      // the pop's own colour as an inner keyline
            if (it.Text.Length > 0)
            {
                int fs = 44;
                Vector2 sz = font.GetStringSize(it.Text, HorizontalAlignment.Left, -1, fs);
                var p = new Vector2(-sz.X / 2, font.GetAscent(fs) - font.GetHeight(fs) / 2);
                DrawStringOutline(font, p, it.Text, HorizontalAlignment.Left, -1, fs, 12, new Color(Mg.Ink, a));
                DrawString(font, p, it.Text, HorizontalAlignment.Left, -1, fs, new Color(1, 1, 1, a));
            }
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
