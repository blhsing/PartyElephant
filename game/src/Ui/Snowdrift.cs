using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Scalloped snow drift along the bottom edge (two layers, Frost) with a few decorations sitting on it.</summary>
public partial class Snowdrift : Control
{
    public float Height { get; set; } = 96;
    /// <summary>Props standing on the drift: (prop name, x as fraction of the width, size px).</summary>
    public (string prop, float x, float size)[] Props { get; set; } = [];

    public Snowdrift()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        this.Anchor(0, 1, 1, 1, 0, -220, 0, 0);
    }

    private float Top(float x, int layer)
    {
        float h = Size.Y;
        float b = layer == 0 ? Height * 1.25f : Height * 0.82f;
        float ph = layer * 1.7f;
        return h - b - 20 * Mathf.Sin(x / 210f + ph) - 12 * Mathf.Sin(x / 83f + ph * 2.3f) - 6 * Mathf.Sin(x / 37f + ph);
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        if (w < 10) return;
        for (int layer = 0; layer < 2; layer++)
        {
            int n = (int)(w / 16) + 2;
            var pts = new Vector2[n + 2];
            for (int i = 0; i < n; i++) pts[i] = new Vector2(i * 16, Top(i * 16, layer));
            pts[n] = new Vector2((n - 1) * 16, h + 4);
            pts[n + 1] = new Vector2(0, h + 4);
            DrawColoredPolygon(pts, layer == 0 ? new Color("B9D3F5") : Pal.Frost);
            var line = new Vector2[n];
            Array.Copy(pts, line, n);
            DrawPolyline(line, layer == 0 ? new Color("D4E5FB") : Pal.Snow, 5, true);
            if (layer == 0)
                foreach (var (prop, fx, size) in Props)
                {
                    var tex = Kit.Prop(prop);
                    float x = fx * w;
                    if (tex is not null) DrawTextureRect(tex, new Rect2(x - size / 2, Top(x, 1) - size * 0.86f, size, size), false);
                }
        }
    }
}
