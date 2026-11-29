using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Pine garland along the top edge with bows, hanging baubles and twinkling string lights (DESIGN §4).</summary>
public partial class Garland : Control
{
    private double _t;
    private int _phase;
    public float Span { get; set; } = 320;
    public float Sag { get; set; } = 46;
    public bool Baubles { get; set; } = true;

    public Garland()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        this.Anchor(0, 0, 1, 0, 0, 0, 0, 150);
    }

    public override void _Process(double delta)
    {
        _t += delta;
        int ph = (int)(_t * 2.2);
        if (ph != _phase) { _phase = ph; QueueRedraw(); }
    }

    private static float Hash(int i) => Mathf.PosMod(Mathf.Sin(i * 127.1f) * 43758.5453f, 1f);

    public override void _Draw()
    {
        float w = Size.X;
        if (w < 10) return;
        int spans = Math.Max(2, (int)Math.Round(w / Span));
        float sw = w / spans;
        Vector2 At(float x)
        {
            float u = Mathf.PosMod(x, sw) / sw;
            return new Vector2(x, 14 + Sag * 4 * u * (1 - u));
        }
        // string for the lights (a second, lower swag)
        Vector2 Wire(float x)
        {
            float u = Mathf.PosMod(x + sw / 2, sw) / sw;
            return new Vector2(x, 34 + Sag * 1.5f * 4 * u * (1 - u));
        }
        var wire = new Vector2[(int)(w / 12) + 2];
        for (int i = 0; i < wire.Length; i++) wire[i] = Wire(i * 12);
        DrawPolyline(wire, new Color(Pal.Ink, 0.9f), 3, true);

        // pine: ink underlay, deep, mid, light tufts
        int n = (int)(w / 15) + 2;
        for (int pass = 0; pass < 4; pass++)
            for (int i = -1; i < n; i++)
            {
                var p = At(i * 15f) + new Vector2((Hash(i) - 0.5f) * 8, (Hash(i + 99) - 0.5f) * 12);
                float r = 19 + Hash(i + 7) * 9;
                switch (pass)
                {
                    case 0: DrawCircle(p, r + 5, Pal.Ink, true, -1, true); break;
                    case 1: DrawCircle(p, r, Pal.DeepPine, true, -1, true); break;
                    case 2: DrawCircle(p + new Vector2(-3, -5), r * 0.72f, Pal.Pine, true, -1, true); break;
                    default: if (i % 2 == 0) DrawCircle(p + new Vector2(-6, -9), r * 0.3f, new Color("5FD890"), true, -1, true); break;
                }
            }
        // snow dabs on top
        for (int i = 0; i < n; i += 3)
        {
            var p = At(i * 15f) + new Vector2(0, -15);
            DrawCircle(p, 9 + Hash(i + 31) * 5, new Color(Pal.Frost, 0.95f), true, -1, true);
        }
        // lights
        Color[] cols = [Pal.Gold, Pal.Red, Pal.Ice, Pal.Pink, Pal.Pine.Lighter(0.3f)];
        int k = 0;
        for (float x = 26; x < w; x += 58, k++)
        {
            var p = Wire(x) + new Vector2(0, 9);
            bool on = (k + _phase) % 2 == 0;
            var c = cols[k % cols.Length];
            if (on) DrawCircle(p, 22, new Color(c, 0.22f), true, -1, true);
            DrawCircle(p, 10.5f, Pal.Ink, true, -1, true);
            DrawCircle(p, 7.5f, on ? c.Lighter(0.35f) : c.Darker(0.3f), true, -1, true);
            if (on) DrawCircle(p + new Vector2(-2, -2.5f), 2.4f, Pal.Snow, true, -1, true);
        }
        // baubles hanging from the lowest points, bows on the pins
        for (int s = 0; s <= spans; s++)
        {
            float x = s * sw;
            if (Baubles && s < spans)
            {
                var low = At(x + sw / 2);
                var tex = Kit.Prop(Kit.BaubleProps[s % Kit.BaubleProps.Length]);
                float size = 62 + (s % 3) * 10;
                float len = 18 + (s % 2) * 16;
                DrawLine(low + new Vector2(0, 8), low + new Vector2(0, len + 16), Pal.Ink, 3, true);
                if (tex is not null) DrawTextureRect(tex, new Rect2(low.X - size / 2, low.Y + len, size, size), false);
            }
            var bow = Kit.Prop(s % 2 == 0 ? "bow_red" : "bow_gold");
            if (bow is not null) DrawTextureRect(bow, new Rect2(x - 52, -22, 104, 104), false);
        }
    }
}
