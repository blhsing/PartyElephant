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
            float a = 0.8f * Mathf.Clamp((1 - k) / 0.5f, 0, 1);      // semi-transparent, fades over its second half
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
            DrawColoredPolygon(pts, new Color(it.Col, a));
            var outline = new Vector2[pts.Length + 1];
            pts.CopyTo(outline, 0);
            outline[^1] = pts[0];
            DrawPolyline(outline, new Color(Mg.Ink, a), 5f, true);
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
