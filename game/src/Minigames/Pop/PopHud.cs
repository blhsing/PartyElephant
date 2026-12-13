using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Pop;

namespace PartyElephant.Game.Minigames;

/// <summary>One kart in the Jingle Pop broadcast graphics. Fed by the view every frame. State follows PopFrame (5 knocked out, 6 gone, 7 gremlin, 8 gremlin out, 9 gremlin wound).</summary>
public sealed class PopRow
{
    public int Id, Seat, Balloons, Pops, State, OutOrder;
    public string Name = "";
    /// <summary>Position on the radar in world X/Z (Y of the Vector2 is the world Z).</summary>
    public Vector2 Map;
    public float Heading;
}

/// <summary>A land form on the radar: a filled polygon (world X/Z) at a height, or a ring (the frozen pond). Heights shade it lighter the higher it is.</summary>
public sealed class PopMapShape
{
    public Vector2[]? Poly;
    /// <summary>Ring (pond): centre and radii, drawn as a thick arc. Used when <see cref="Poly"/> is null.</summary>
    public Vector2 Centre;
    public float R0, R1;
    public float Height;
    /// <summary>0 land, 1 ice or water (bluish), 2 rock or landmark (greyer).</summary>
    public int Kind;

    public static PopMapShape Disc(float x, float z, float r, float height, int kind = 0, int segs = 20)
    {
        var p = new Vector2[segs];
        for (int i = 0; i < segs; i++) { float a = Mathf.Tau * i / segs; p[i] = new Vector2(x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r); }
        return new PopMapShape { Poly = p, Height = height, Kind = kind };
    }

    /// <summary>A rectangle (half sizes, heading 0 = north, clockwise).</summary>
    public static PopMapShape Rect(float x, float z, float hx, float hz, float heading, float height, int kind = 0)
    {
        float c = Mathf.Cos(heading), s = Mathf.Sin(heading);
        Vector2 P(float u, float v) => new(x + u * c - v * s, z + u * s + v * c);
        return new PopMapShape { Poly = [P(-hx, -hz), P(hx, -hz), P(hx, hz), P(-hx, hz)], Height = height, Kind = kind };
    }

    public static PopMapShape Ring(float x, float z, float r0, float r1, float height, int kind = 1) => new() { Centre = new Vector2(x, z), R0 = r0, R1 = r1, Height = height, Kind = kind };
}

/// <summary>What the radar draws besides the karts: the arena radius, the land forms, the item boxes.</summary>
public sealed class PopMapData
{
    public float Radius = 60;
    /// <summary>Radii of the ring stages (dim circles).</summary>
    public List<float> Rings = new();
    public List<PopMapShape> Shapes = new();
    public Vector2[] Boxes = [];
    /// <summary>Per box: true while the box is up (gold), false while it is down (dim). Same order as <see cref="Boxes"/>.</summary>
    public bool[] BoxUp = [];
}

/// <summary>An entry of the event ticker.</summary>
public sealed class PopTickerItem
{
    public string Text = "";
    public Color Color = Mg.Gold;
    public double Age;
    public int Seat = -1;
}

/// <summary>
/// The broadcast graphics of a Jingle Pop match, drawn in one Control: the clock and alive pill, the balloon strip (everyone's balloons, gremlins and knocked-out karts; full
/// rows up to 12 players, compact chips beyond), the top-5 standings, the closing-cocoa and Shake banners, the arena radar (right), the event ticker (bottom left) and the camera
/// label. Designed on 1920 x 1080 and scaled with the Control. The bottom centre stays free for the host subtitles; the top left belongs to the round card.
/// </summary>
public partial class PopHud : Control
{
    public List<PopRow> Rows { get; } = new();
    public readonly List<PopTickerItem> Ticker = new();
    public PopMapData Map = new();
    public float Left, TimeLimit, Zr, Zn, Zt = -1, Sk, ArenaRadius = 60;
    public int Alive, Players;
    public bool Started, Ended, ShowMap = true;
    public string CamLabel = "";
    /// <summary>Camera spot and heading on the radar (world X/Z, heading 0 = north), drawn as a small view cone.</summary>
    public Vector2 CamPos; public float CamHeading; public bool CamValid;
    public readonly HashSet<int> Hot = new();
    /// <summary>Split screen: the cells carry the balloons; the strip, standings and map are left out, the clock and banners stay.</summary>
    public bool Compact;

    private const float W = 1920, H = 1080;
    private static readonly Color Panel = new(0.17f, 0.12f, 0.28f, 0.82f), Rim = new(1, 1, 1, 0.9f);
    private static readonly Color Cocoa = new("7A4A2B"), CocoaDark = new("4A2A18");
    private static readonly StyleBoxFlat Sb = new() { AntiAliasing = true };
    private static readonly Vector2[] Unit = MakeUnit(28);
    private static readonly Vector2[] Buf = new Vector2[28];
    private List<PopStripRow> _order = new();
    private readonly List<PopStripIn> _in = new();

    public PopHud()
    {
        Name = "PopHud";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    private static Vector2[] MakeUnit(int n) { var p = new Vector2[n]; for (int i = 0; i < n; i++) { float a = Mathf.Tau * i / n; p[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); } return p; }
    private float K => Mathf.Clamp(Math.Min(Size.X / W, Size.Y / H), 0.4f, 1.4f);

    public override void _Process(double delta)
    {
        for (int i = Ticker.Count - 1; i >= 0; i--)
        {
            Ticker[i].Age += delta;
            if (Ticker[i].Age > 7) Ticker.RemoveAt(i);
        }
        QueueRedraw();
    }

    public void Call(string text, Color color, int seat = -1)
    {
        Ticker.Add(new PopTickerItem { Text = text, Color = color, Seat = seat });
        while (Ticker.Count > 3) Ticker.RemoveAt(0);
    }

    // ------------------------------------------------------------------ drawing helpers

    private void Box(Rect2 r, Color fill, float radius = 18, float border = 3, Color? borderCol = null)
    {
        Sb.BgColor = fill; Sb.BorderColor = borderCol ?? new Color(Mg.Ink, 0.9f);
        int rad = (int)radius;
        Sb.CornerRadiusTopLeft = rad; Sb.CornerRadiusTopRight = rad; Sb.CornerRadiusBottomLeft = rad; Sb.CornerRadiusBottomRight = rad;
        Sb.SetBorderWidthAll((int)border);
        DrawStyleBox(Sb, r);
    }

    private void Text(string s, Vector2 baseline, int size, Color col, HorizontalAlignment align = HorizontalAlignment.Left, float width = -1, int outline = 0)
    {
        var font = Mg.Font;
        if (outline > 0) DrawStringOutline(font, baseline, s, align, width, size, outline, new Color(Mg.Ink, 0.9f));
        DrawString(font, baseline, s, align, width, size, col);
    }

    private static string Fit(string s, int size, float avail)
    {
        var font = Mg.NameFont;
        if (font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X <= avail) return s;
        while (s.Length > 1 && font.GetStringSize(s + "…", HorizontalAlignment.Left, -1, size).X > avail) s = s[..^1];
        return s + "…";
    }

    private static void Ellipse(CanvasItem ci, Vector2 c, float rx, float ry, Color col)
    {
        for (int i = 0; i < Unit.Length; i++) Buf[i] = c + new Vector2(Unit[i].X * rx, Unit[i].Y * ry);
        ci.DrawColoredPolygon(Buf, col);
    }

    /// <summary>A glossy latex balloon: ink outline, shaded body in <paramref name="col"/>, a lighter belly, a window highlight, a knot and a curly string.
    /// <paramref name="r"/> is the half height; <paramref name="alpha"/> fades it (a pop animation, a knocked-out row).</summary>
    public static void DrawBalloon(CanvasItem ci, Vector2 c, float r, Color col, float alpha = 1f)
    {
        float rx = r * 0.82f;
        var ink = new Color(Mg.Ink, 0.9f * alpha);
        var dark = col.Darkened(0.28f); dark.A = alpha;
        var mid = col; mid.A = alpha;
        var lite = col.Lightened(0.28f); lite.A = alpha;
        Ellipse(ci, c, rx + 1.6f, r + 1.6f, ink);
        var kn = new[] { c + new Vector2(0, r * 0.9f), c + new Vector2(-r * 0.2f, r * 1.22f), c + new Vector2(r * 0.2f, r * 1.22f) };
        ci.DrawColoredPolygon(kn, new Color(Mg.Ink, 0.9f * alpha));
        Ellipse(ci, c, rx, r, dark);
        Ellipse(ci, c + new Vector2(-rx * 0.1f, -r * 0.1f), rx * 0.9f, r * 0.9f, mid);
        Ellipse(ci, c + new Vector2(-rx * 0.22f, -r * 0.26f), rx * 0.58f, r * 0.6f, lite);
        Ellipse(ci, c + new Vector2(-rx * 0.38f, -r * 0.42f), rx * 0.2f, r * 0.26f, new Color(1, 1, 1, 0.8f * alpha));
        var knot = new[] { c + new Vector2(0, r * 0.88f), c + new Vector2(-r * 0.15f, r * 1.14f), c + new Vector2(r * 0.15f, r * 1.14f) };
        ci.DrawColoredPolygon(knot, dark);
    }

    /// <summary>A clockwork gremlin face: round tin head, two pointed ears, glowing yellow eyes and a winding key on the side.</summary>
    public static void DrawGremlin(CanvasItem ci, Vector2 c, float r, float alpha = 1f, bool wound = false)
    {
        var ink = new Color(Mg.Ink, 0.9f * alpha);
        var tin = new Color(0.55f, 0.72f, 0.62f, alpha);
        var tinD = new Color(0.34f, 0.5f, 0.42f, alpha);
        ci.DrawColoredPolygon([c + new Vector2(-r * 0.95f, -r * 0.1f), c + new Vector2(-r * 0.55f, -r * 1.05f), c + new Vector2(-r * 0.1f, -r * 0.5f)], ink);
        ci.DrawColoredPolygon([c + new Vector2(r * 0.95f, -r * 0.1f), c + new Vector2(r * 0.55f, -r * 1.05f), c + new Vector2(r * 0.1f, -r * 0.5f)], ink);
        Ellipse(ci, c, r + 1.5f, r + 1.5f, ink);
        Ellipse(ci, c, r, r, tinD);
        Ellipse(ci, c + new Vector2(-r * 0.08f, -r * 0.1f), r * 0.9f, r * 0.9f, tin);
        var eye = wound ? new Color(0.6f, 0.6f, 0.6f, alpha) : new Color(1f, 0.86f, 0.2f, alpha);
        Ellipse(ci, c + new Vector2(-r * 0.36f, -r * 0.1f), r * 0.27f, r * 0.3f, eye);
        Ellipse(ci, c + new Vector2(r * 0.36f, -r * 0.1f), r * 0.27f, r * 0.3f, eye);
        ci.DrawRect(new Rect2(c + new Vector2(-r * 0.36f, r * 0.38f), new Vector2(r * 0.72f, Math.Max(1.5f, r * 0.12f))), ink);
        // winding key
        var kc = c + new Vector2(r * 1.15f, r * 0.2f);
        ci.DrawLine(kc + new Vector2(-r * 0.35f, 0), kc + new Vector2(r * 0.2f, 0), new Color(Mg.Gold, alpha), Math.Max(1.5f, r * 0.14f));
        ci.DrawRect(new Rect2(kc + new Vector2(r * 0.15f, -r * 0.3f), new Vector2(r * 0.14f, r * 0.6f)), new Color(Mg.Gold, alpha));
    }

    private void Badge(Vector2 c, float rad, int seat)
    {
        var slot = Mg.SlotColor(seat);
        MgNameTag.DrawMarker(this, Mg.SlotMarker(seat), c, rad, slot, Mg.Ink, Mg.SlotTone(seat));
        string num = (seat + 1).ToString();
        int ns = Math.Max(10, (int)(rad * 0.84f));
        var nsz = Mg.Font.GetStringSize(num, HorizontalAlignment.Left, -1, ns);
        bool white = Mg.SlotTextWhite(seat);
        var np = new Vector2(c.X - nsz.X / 2, c.Y + Mg.Font.GetAscent(ns) - Mg.Font.GetHeight(ns) / 2 + 1);
        if (white) DrawStringOutline(Mg.Font, np, num, HorizontalAlignment.Left, -1, ns, 3, new Color(Mg.Ink, 0.85f));
        DrawString(Mg.Font, np, num, HorizontalAlignment.Left, -1, ns, white ? Colors.White : Mg.Ink);
    }

    // ------------------------------------------------------------------ main draw

    public override void _Draw()
    {
        float k = K;
        DrawSetTransform(Vector2.Zero, 0, new Vector2(k, k));
        float w = Size.X / k, h = Size.Y / k;
        var font = Mg.Font;
        double ms = Time.GetTicksMsec();
        var zone = PopZoneLogic.Compute(Zr, Zn, Zt, Sk, ArenaRadius);

        // ---- clock and alive pill (top centre)
        float bannerY = 18;
        if (Started || Ended)
        {
            string clock = PopZoneLogic.Clock(Left);
            string alive = I18n.T("mgScenes.pop.alive", ("n", Alive));
            bool low = Left <= 15 && !Ended;
            float cw = font.GetStringSize(clock, HorizontalAlignment.Left, -1, 46).X, aw = font.GetStringSize(alive, HorizontalAlignment.Left, -1, 34).X;
            float pw = cw + aw + 118;
            var pill = new Rect2(w / 2 - pw / 2, 18, pw, 70);
            float pulse = low ? 0.5f + 0.5f * Mathf.Sin((float)ms / 130f) : 0;
            Box(pill, Panel.Lerp(Mg.Berry, pulse * 0.8f), 35, 4, Rim);
            Text(clock, new Vector2(pill.Position.X + 34, pill.Position.Y + 52), 46, low ? Colors.White : Mg.Cream, outline: 6);
            DrawLine(new Vector2(pill.Position.X + 34 + cw + 20, pill.Position.Y + 18), new Vector2(pill.Position.X + 34 + cw + 20, pill.Position.Y + 52), new Color(1, 1, 1, 0.4f), 3);
            Text(alive, new Vector2(pill.Position.X + 34 + cw + 40, pill.Position.Y + 49), 34, Mg.Gold, outline: 5);
            bannerY = 98;
        }
        if (Started && !Ended)
        {
            if (zone.Closing || (zone.Closed && zone.Warning > 0))
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin((float)ms / 110f);
                string s = I18n.T("mgScenes.pop.cocoaRising") + "  -  " + I18n.T("mgScenes.pop.cocoaIn", ("s", Mathf.CeilToInt(zone.SecondsToNext)));
                Banner(w, bannerY, s, CocoaDark.Lerp(Mg.Red, pulse * 0.7f * zone.Warning), 38); bannerY += 66;
            }
            if (zone.ShakeOn)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin((float)ms / 70f);
                string s = I18n.T("mgScenes.pop.shaking") + "  " + I18n.T("mgScenes.pop.shakeEnds", ("s", Mathf.CeilToInt(zone.ShakeLeft)));
                Banner(w, bannerY, s, Mg.Grape.Lerp(Mg.Berry, pulse), 38);
            }
        }

        // ---- balloon strip (left) and standings (right) and radar
        if (!Compact && Rows.Count > 0)
        {
            _in.Clear();
            foreach (var r in Rows) _in.Add(new PopStripIn(r.Id, r.Seat, r.Name, r.Balloons, r.Pops, r.State, r.OutOrder));
            _order = PopStrip.Order(_in);
            var lay = PopStrip.Layout(Rows.Count);
            if (lay.Compact) DrawChips(lay, ms); else DrawRows(lay, ms);
            DrawStandings(w, h);
        }
        if (!Compact && ShowMap && Map.Radius > 1) DrawMap(w, zone, ms);

        // ---- camera label (right, under the map)
        if (CamLabel.Length > 0)
        {
            float cw = font.GetStringSize(CamLabel, HorizontalAlignment.Left, -1, 26).X;
            var r = new Rect2(w - cw - 24 - 36, !Compact && ShowMap && Map.Radius > 1 ? 128 + 270 + 12 : 128, cw + 36, 44);
            Box(r, new Color(Mg.Berry, 0.9f), 22, 3, Rim);
            Text(CamLabel, new Vector2(r.Position.X + 18, r.Position.Y + 32), 26, Colors.White, outline: 4);
        }

        // ---- event ticker (bottom left)
        float ty = h - 250;
        for (int i = Ticker.Count - 1; i >= 0; i--)
        {
            var c = Ticker[i];
            float a = Mathf.Clamp(Math.Min((float)c.Age * 5f, (7f - (float)c.Age) * 2f), 0, 1);
            if (a <= 0.01f) continue;
            float tw = font.GetStringSize(c.Text, HorizontalAlignment.Left, -1, 30).X;
            var r = new Rect2(24, ty - (Ticker.Count - 1 - i) * 52, Math.Min(tw + 44, 640), 46);
            Box(r, new Color(Panel, 0.82f * a), 23, 3, new Color(c.Color, a));
            Text(Fit(c.Text, 30, r.Size.X - 30), new Vector2(r.Position.X + 20, r.Position.Y + 34), 30, new Color(Mg.Cream, a));
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private void Banner(float w, float y, string s, Color fill, int size)
    {
        var font = Mg.Font;
        float tw = font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
        var r = new Rect2(w / 2 - (tw + 56) / 2, y, tw + 56, 58);
        Box(r, fill, 29, 4, Rim);
        Text(s, new Vector2(r.Position.X + 28, r.Position.Y + 43), size, Colors.White, outline: 5);
    }

    private void StripHeader(float px, float py, float pw, string title)
    {
        DrawBalloon(this, new Vector2(px + 26, py + 17), 10, Mg.Red);
        Text(title, new Vector2(px + 48, py + 26), 24, Mg.Cream, outline: 4);
    }

    private void DrawRows(in PopStripLayout lay, double ms)
    {
        float px = 24, py = 128, pw = lay.PanelWidth, rh = lay.RowHeight;
        int fs = 25;
        int groups = 0; var lastG = PopGroup.Alive;
        foreach (var r in _order) { if (r.Group != lastG) { groups++; lastG = r.Group; } }
        float total = 44 + _order.Count * rh + groups * 24 + 10;
        Box(new Rect2(px, py, pw, total), Panel, 20, 3, Rim);
        StripHeader(px, py + 4, pw, I18n.T("mgScenes.pop.balloons"));
        float y = py + 44;
        lastG = PopGroup.Alive;
        foreach (var r in _order)
        {
            if (r.Group != lastG)
            {
                lastG = r.Group;
                string cap = I18n.T(r.Group == PopGroup.Gremlin ? "mgScenes.pop.gremlins" : "mgScenes.pop.out");
                DrawLine(new Vector2(px + 14, y + 12), new Vector2(px + pw - 14, y + 12), new Color(1, 1, 1, 0.25f), 2);
                var cs = Mg.NameFont.GetStringSize(cap, HorizontalAlignment.Left, -1, 17);
                DrawRect(new Rect2(px + pw / 2 - cs.X / 2 - 8, y + 2, cs.X + 16, 20), Panel);
                Text(cap, new Vector2(px + pw / 2 - cs.X / 2, y + 18), 17, new Color(Mg.Frost, 0.8f));
                y += 24;
            }
            var row = new Rect2(px + 8, y, pw - 16, rh - 4);
            bool dim = r.Group != PopGroup.Alive;
            if (r.Group == PopGroup.Alive && r.Rank == 1) Box(row, new Color(Mg.Gold, 0.28f), 12, 0, Colors.Transparent);
            if (Hot.Contains(r.Id)) Box(row, new Color(Mg.Ice, 0.26f + 0.12f * Mathf.Sin((float)ms / 160f)), 12, 3, Mg.Ice);
            float a = dim ? 0.55f : 1f;
            Text(r.Group == PopGroup.Alive ? r.Rank.ToString() : "", new Vector2(px + 14, y + rh * 0.7f), fs, r.Rank <= 3 && !dim ? Mg.Gold : Mg.Cream, HorizontalAlignment.Left, 34, 4);
            Badge(new Vector2(px + 62, y + (rh - 4) / 2f), (rh - 12) * 0.5f, r.Seat);
            Text(Fit(r.Name, fs, 118), new Vector2(px + 92, y + rh * 0.7f), fs, new Color(Mg.Cream, a));
            float bx = px + 224, by = y + (rh - 4) / 2f;
            if (r.Group == PopGroup.Alive)
                for (int b = 0; b < Math.Min(4, r.Balloons); b++) DrawBalloon(this, new Vector2(bx + b * 25, by - 2), 9.5f, Mg.SlotColor(r.Seat));
            else
            {
                DrawGremlin(this, new Vector2(bx + 8, by), 11, a, r.State == 9);
                if (r.Group == PopGroup.Out && r.OutOrder > 0) Text("#" + r.OutOrder, new Vector2(bx + 30, by + 8), 20, new Color(Mg.Frost, 0.7f));
            }
            string pops = r.Pops.ToString();
            Text(pops, new Vector2(px + pw - 20, y + rh * 0.7f), fs - 3, new Color(Mg.Frost, 0.95f * a), HorizontalAlignment.Right, 30);
            y += rh;
        }
    }

    private void DrawChips(in PopStripLayout lay, double ms)
    {
        float px = 24, py = 128, rh = lay.RowHeight, cwid = lay.ChipWidth;
        int rowsN = Math.Min(lay.RowsPerColumn, 18);
        float total = 40 + rowsN * rh + 8;
        Box(new Rect2(px, py, lay.PanelWidth, total), Panel, 20, 3, Rim);
        StripHeader(px, py + 2, lay.PanelWidth, I18n.T("mgScenes.pop.balloons"));
        for (int i = 0; i < _order.Count; i++)
        {
            var r = _order[i];
            var (col, row) = PopStrip.Cell(i, lay);
            if (row >= rowsN) { col += 1; row -= rowsN; }
            float x = px + 6 + col * (cwid + 4), y = py + 38 + row * rh;
            var rect = new Rect2(x, y, cwid, rh - 3);
            bool dim = r.Group != PopGroup.Alive;
            float a = dim ? 0.5f : 1f;
            if (r.Group == PopGroup.Alive && r.Rank == 1) Box(rect, new Color(Mg.Gold, 0.28f), 10, 0, Colors.Transparent);
            if (Hot.Contains(r.Id)) Box(rect, new Color(Mg.Ice, 0.26f + 0.12f * Mathf.Sin((float)ms / 160f)), 10, 2, Mg.Ice);
            Badge(new Vector2(x + 15, y + (rh - 3) / 2f), 11.5f, r.Seat);
            Text(Fit(r.Name, lay.FontSize, 82), new Vector2(x + 33, y + rh * 0.68f), lay.FontSize, new Color(Mg.Cream, a));
            float bx = x + cwid - 70, by = y + (rh - 3) / 2f;
            if (r.Group == PopGroup.Alive)
                for (int b = 0; b < Math.Min(4, r.Balloons); b++) DrawBalloon(this, new Vector2(bx + b * 15.5f, by - 1), 6.4f, Mg.SlotColor(r.Seat));
            else DrawGremlin(this, new Vector2(bx + 52, by), 8, a, r.State == 9);
        }
    }

    private void DrawStandings(float w, float h)
    {
        int n = Math.Min(5, _order.Count(r => r.Group == PopGroup.Alive));
        if (n <= 0) return;
        float pw = 300, px = w - pw - 24, py = 724, rh = 34;
        Box(new Rect2(px, py, pw, 40 + n * rh), Panel, 18, 3, Rim);
        Text(I18n.T("mgScenes.pop.standings"), new Vector2(px + 18, py + 28), 22, new Color(Mg.Frost, 0.9f), outline: 3);
        int shown = 0;
        foreach (var r in _order)
        {
            if (r.Group != PopGroup.Alive) continue;
            float y = py + 38 + shown * rh;
            Text(r.Rank.ToString(), new Vector2(px + 14, y + 25), 24, r.Rank <= 3 ? Mg.Gold : Mg.Cream, HorizontalAlignment.Left, 26, 3);
            Badge(new Vector2(px + 56, y + 16), 12, r.Seat);
            Text(Fit(r.Name, 24, 110), new Vector2(px + 78, y + 25), 24, Mg.Cream);
            for (int b = 0; b < Math.Min(4, r.Balloons); b++) DrawBalloon(this, new Vector2(px + 204 + b * 18, y + 15), 7, Mg.SlotColor(r.Seat));
            Text(r.Pops.ToString(), new Vector2(px + pw - 16, y + 25), 22, new Color(Mg.Frost, 0.9f), HorizontalAlignment.Right, 24);
            if (++shown >= n) break;
        }
    }

    private void DrawMap(float w, in PopZoneState zone, double ms)
    {
        float mw = 300, mh = 270, mx = w - mw - 24, my = 128;
        Box(new Rect2(mx, my, mw, mh), Panel, 20, 3, Rim);
        float rad = Math.Max(1, Map.Radius);
        float sc = Math.Min(mw - 28, mh - 28) / (2 * rad);
        var cen = new Vector2(mx + mw / 2, my + mh / 2);
        Vector2 M(Vector2 p) => cen + p * sc;
        // the arena disc: closed ground is cocoa, the open radius is snow
        DrawCircle(cen, rad * sc + 2, Mg.Ink);
        DrawCircle(cen, rad * sc, zone.Closed ? Cocoa : new Color("DCE8F6"));
        if (zone.Closed) DrawCircle(cen, Math.Max(2, zone.OpenRadius * sc), new Color("DCE8F6"));
        foreach (var r in Map.Rings) if (r < rad - 0.5f) DrawArc(cen, r * sc, 0, Mathf.Tau, 48, new Color(Mg.Ink, 0.12f), 1.2f, true);
        foreach (var s in Map.Shapes.OrderBy(s => s.Height))
        {
            float lift = Mathf.Clamp(s.Height / 9f, 0f, 1f);
            Color c = s.Kind switch
            {
                1 => new Color("8FC4EC").Lerp(new Color("BFE0F8"), lift),
                2 => new Color("A9B0BD").Lerp(new Color("D4D8E0"), lift),
                _ => new Color("EEF4FC").Lerp(new Color("FFFFFF"), lift),
            };
            c.A = s.Height < 0.3f && s.Kind == 0 ? 0.0f : 1f;
            if (s.Poly is { } poly && c.A > 0)
            {
                var pts = new Vector2[poly.Length];
                for (int i = 0; i < poly.Length; i++) pts[i] = M(poly[i]);
                DrawColoredPolygon(pts, c.Darkened(0.12f * (1 - lift)));
                var closed = new Vector2[pts.Length + 1]; pts.CopyTo(closed, 0); closed[^1] = pts[0];
                DrawPolyline(closed, new Color(Mg.Ink, 0.45f), 1.5f, true);
            }
            else if (s.Poly is null)
            {
                float mid = (s.R0 + s.R1) / 2 * sc, wid = (s.R1 - s.R0) * sc;
                DrawArc(M(s.Centre), Math.Max(1, mid), 0, Mathf.Tau, 48, c, Math.Max(2, wid), true);
            }
        }
        // next ring, dashed
        if (zone.NextRadius > 0 && zone.NextRadius < rad)
        {
            float pulse = zone.Warning > 0 ? 0.5f + 0.5f * Mathf.Sin((float)ms / 120f) : 0.35f;
            var col = Cocoa.Lerp(Mg.Red, zone.Warning).Lightened(0.1f * pulse);
            const int dashes = 40;
            for (int i = 0; i < dashes; i += 2) DrawArc(cen, zone.NextRadius * sc, Mathf.Tau * i / dashes, Mathf.Tau * (i + 1) / dashes, 4, col, 2.6f, true);
        }
        // item boxes
        for (int i = 0; i < Map.Boxes.Length; i++)
        {
            bool up = i >= Map.BoxUp.Length || Map.BoxUp[i];
            var p = M(Map.Boxes[i]);
            DrawRect(new Rect2(p - new Vector2(3, 3), new Vector2(6, 6)), up ? Mg.Gold : new Color(Mg.Ink, 0.3f));
        }
        // camera cone
        if (CamValid)
        {
            var p = M(CamPos);
            var f = new Vector2(Mathf.Sin(CamHeading), -Mathf.Cos(CamHeading));
            var rt = new Vector2(-f.Y, f.X);
            DrawColoredPolygon([p, p + f * 26 + rt * 12, p + f * 26 - rt * 12], new Color(1, 1, 1, 0.35f));
            DrawCircle(p, 3.5f, Colors.White);
        }
        // karts
        PopRow? leader = null;
        foreach (var r in Rows) if (r.Balloons > 0 && r.State is not (5 or 6 or 7 or 8 or 9) && (leader is null || r.Balloons > leader.Balloons || (r.Balloons == leader.Balloons && r.Pops > leader.Pops))) leader = r;
        foreach (var r in Rows)
        {
            if (r.State is 5 or 6 or 8) continue;
            var p = M(r.Map);
            var col = Mg.SlotColor(r.Seat);
            if (r.State is 7 or 9)
            {
                float d = 4.2f;
                DrawColoredPolygon([p + new Vector2(0, -d - 1.5f), p + new Vector2(d + 1.5f, 0), p + new Vector2(0, d + 1.5f), p + new Vector2(-d - 1.5f, 0)], Mg.Ink);
                DrawColoredPolygon([p + new Vector2(0, -d), p + new Vector2(d, 0), p + new Vector2(0, d), p + new Vector2(-d, 0)], new Color(0.62f, 0.85f, 0.7f));
                continue;
            }
            float rd = 4.2f + 1.0f * Math.Min(4, r.Balloons);
            bool lead = leader == r;
            DrawCircle(p, rd + 2, Mg.Ink);
            DrawCircle(p, rd, col);
            if (Hot.Contains(r.Id)) DrawArc(p, rd + 5, 0, Mathf.Tau, 20, Mg.Ice, 2.5f, true);
            if (lead) DrawArc(p, rd + 4, 0, Mathf.Tau, 20, Mg.Gold, 3, true);
        }
    }
}

/// <summary>The HUD of one split-screen cell: the player's balloons, the match clock, a banner for knock-out, gremlin and the closing cocoa.</summary>
public partial class PopCellHud : Control
{
    public int Balloons, Pops, Alive, State, Place = 1;
    public float Left, Sk;
    public string PlayerName = "";
    public int Seat;
    /// <summary>The kart is in a closed ring right now (seconds until the next cocoa pop, -1 when safe).</summary>
    public float ZoneWarn = -1;

    public PopCellHud()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        float k = Mathf.Clamp(Math.Min(Size.X / 900f, Size.Y / 500f), 0.45f, 1.3f);
        DrawSetTransform(Vector2.Zero, 0, new Vector2(k, k));
        float w = Size.X / k, h = Size.Y / k;
        var font = Mg.Font;
        // balloons, bottom left
        if (State is not (5 or 6 or 7 or 8 or 9))
            for (int b = 0; b < Math.Min(4, Balloons); b++) PopHud.DrawBalloon(this, new Vector2(34 + b * 38, h - 44), 15, Mg.SlotColor(Seat));
        else PopHud.DrawGremlin(this, new Vector2(40, h - 44), 18, 1f, State == 9);
        // clock and alive, top right
        string t = PopZoneLogic.Clock(Left) + "  " + I18n.T("mgScenes.pop.alive", ("n", Alive));
        float tw = font.GetStringSize(t, HorizontalAlignment.Left, -1, 34).X;
        DrawStringOutline(font, new Vector2(w - tw - 18, 44), t, HorizontalAlignment.Left, -1, 34, 6, new Color(Mg.Ink, 0.9f));
        DrawString(font, new Vector2(w - tw - 18, 44), t, HorizontalAlignment.Left, -1, 34, Mg.Cream);
        // pops, bottom right
        string pops = Pops + " " + I18n.T("mgScenes.pop.pops");
        float pw = font.GetStringSize(pops, HorizontalAlignment.Left, -1, 30).X;
        DrawStringOutline(font, new Vector2(w - pw - 20, h - 24), pops, HorizontalAlignment.Left, -1, 30, 5, new Color(Mg.Ink, 0.9f));
        DrawString(font, new Vector2(w - pw - 20, h - 24), pops, HorizontalAlignment.Left, -1, 30, Mg.Gold);
        string? banner = null; Color bc = Mg.Gold;
        if (State is 5 or 6) { banner = I18n.T("mgScenes.pop.youOut"); bc = Mg.Red; }
        else if (State is 7 or 8 or 9) { banner = I18n.T("mgScenes.pop.youGremlin"); bc = Mg.Pine.Lightened(0.2f); }
        else if (ZoneWarn >= 0) { banner = I18n.T("mgScenes.pop.cocoaClosed") + " " + Mathf.CeilToInt(ZoneWarn); bc = Mg.Tangerine; }
        else if (Sk > 0) { banner = I18n.T("mgScenes.pop.shaking"); bc = Mg.Grape.Lightened(0.3f); }
        if (banner is not null)
        {
            float bw = font.GetStringSize(banner, HorizontalAlignment.Left, -1, 46).X;
            DrawStringOutline(font, new Vector2((w - bw) / 2, h * 0.3f), banner, HorizontalAlignment.Left, -1, 46, 8, new Color(Mg.Ink, 0.9f));
            DrawString(font, new Vector2((w - bw) / 2, h * 0.3f), banner, HorizontalAlignment.Left, -1, 46, bc);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
