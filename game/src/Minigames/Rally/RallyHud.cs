using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>One line of the broadcast standings.</summary>
public sealed class RallyRow
{
    public int Id, Seat, Place, Lap, State;
    public string Name = "";
    public float GapSeconds;
    public bool Finished;
    public float FinishTime;
    public Vector2 Map;           // position on the minimap in world X/Z
    public bool IsLeader => Place == 1;
}

/// <summary>An entry of the event ticker (a callout such as "Ada passes Ben!").</summary>
public sealed class RallyCallout
{
    public string Text = "";
    public Color Color = Mg.Gold;
    public double Age;
    public int Seat = -1;
    /// <summary>The 3D icon at the pill's left (an event, the item or the talent), or none.</summary>
    public PartyElephant.Game.Ui.Icons3D.Ref? Icon;
}

/// <summary>
/// The broadcast graphics of a Jingle Rally race, drawn in one Control: the lap pill, the finish countdown, the standings tower
/// (left), the live track map (right), the event ticker (bottom left) and the camera label. Layout is designed on 1920 x 1080 and scaled
/// down with the Control (the practice window). The bottom centre stays free for the host subtitles; the top left belongs to the round card.
/// </summary>
public partial class RallyHud : Control
{
    public List<RallyRow> Rows { get; } = new();
    public readonly List<RallyCallout> Ticker = new();
    public int Lap = 1, Laps = 3, TotalKarts;
    public float FinishCountdown = -1;
    public string CamLabel = "";
    public Vector2[] Track = [];
    public Vector2 BoundsMin, BoundsMax;
    public bool Ended, Started;
    public double RaceTime;
    public bool ShowMap = true;
    /// <summary>Karts the picture is about (highlight layer): their standings rows pulse.</summary>
    public readonly HashSet<int> Hot = new();
    /// <summary>Split screen: the cells carry place and lap, so the pill and the standings tower are left out (the finish countdown stays).</summary>
    public bool Compact;

    private const float W = 1920, H = 1080, MapW = 420, MapH = 360;
    /// <summary>Top of the replay inset under the map and the camera label (1080p layout).</summary>
    public const float PipTop = 128 + MapH + 12 + 44 + 12;
    private static readonly Color Panel = new(0.17f, 0.12f, 0.28f, 0.82f), Rim = new(1, 1, 1, 0.9f);

    public RallyHud()
    {
        Name = "RallyHud";
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;     // the 3D icons (Icons3D) are drawn well below their 512 px
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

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

    public void Call(string text, Color color, int seat = -1, PartyElephant.Game.Ui.Icons3D.Ref? icon = null)
    {
        Ticker.Add(new RallyCallout { Text = text, Color = color, Seat = seat, Icon = icon });
        while (Ticker.Count > 5) Ticker.RemoveAt(0);
    }

    private void Box(Rect2 r, Color fill, float radius = 18, float border = 3, Color? borderCol = null)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = borderCol ?? new Color(Mg.Ink, 0.9f), AntiAliasing = true,
            CornerRadiusTopLeft = (int)radius, CornerRadiusTopRight = (int)radius, CornerRadiusBottomLeft = (int)radius, CornerRadiusBottomRight = (int)radius,
        };
        sb.SetBorderWidthAll((int)border);
        DrawStyleBox(sb, r);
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

    public override void _Draw()
    {
        float k = K;
        DrawSetTransform(Vector2.Zero, 0, new Vector2(k, k));
        float w = Size.X / k, h = Size.Y / k;

        // ---- lap pill (top centre) and the finish countdown under it
        if (Started || Ended)
        {
            string lap = I18n.T("mgScenes.rally.lap", ("n", Math.Min(Lap, Laps)), ("total", Laps));
            var font = Mg.Font;
            float tw = font.GetStringSize(lap, HorizontalAlignment.Left, -1, 46).X;
            var pill = new Rect2(w / 2 - (tw + 80) / 2, 18, tw + 80, 70);
            if (!Compact)
            {
                Box(pill, Panel, 35, 4, Rim.Darkened(0.0f));
                Text(lap, new Vector2(pill.Position.X + 40, pill.Position.Y + 52), 46, Mg.Cream, outline: 6);
            }
            if (FinishCountdown >= 0 && !Ended)
            {
                int s = Mathf.CeilToInt(FinishCountdown);
                bool urgent = s <= 10;
                float pulse = urgent ? 0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() / 120f) : 0;
                string fin = I18n.T("mgScenes.rally.finishIn", ("s", s));
                float fw = font.GetStringSize(fin, HorizontalAlignment.Left, -1, 40).X;
                var r2 = new Rect2(w / 2 - (fw + 56) / 2, Compact ? 18 : 98, fw + 56, 60);
                Box(r2, Mg.Berry.Lerp(Mg.Red, pulse), 30, 4, Rim);
                Text(fin, new Vector2(r2.Position.X + 28, r2.Position.Y + 44), 40, Colors.White, outline: 5);
            }
        }

        // ---- standings tower (left)
        int rows = Compact ? 0 : Math.Min(Rows.Count, TotalKarts > 12 ? 10 : 12);
        if (rows > 0)
        {
            int rh = TotalKarts > 12 ? 40 : 46;
            int fs = TotalKarts > 12 ? 26 : 30;
            float pw = 372, px = 24, py = 128;
            Box(new Rect2(px, py, pw, rows * rh + 20), Panel, 20, 3, Rim);
            for (int i = 0; i < rows; i++)
            {
                var r = Rows[i];
                float y = py + 10 + i * rh;
                var row = new Rect2(px + 8, y, pw - 16, rh - 4);
                if (r.Place == 1) Box(row, new Color(Mg.Gold, 0.28f), 12, 0, Colors.Transparent);
                if (Hot.Contains(r.Id)) Box(row, new Color(Mg.Ice, 0.26f + 0.12f * Mathf.Sin((float)Time.GetTicksMsec() / 160f)), 12, 3, Mg.Ice);
                Text(r.Place.ToString(), new Vector2(px + 14, y + rh * 0.72f), fs, r.Place <= 3 ? Mg.Gold : Mg.Cream, HorizontalAlignment.Left, 34, 4);
                MgBadge.Draw(this, new Vector2(px + 68, y + (rh - 4) / 2f), (rh - 8) * 0.5f, r.Seat, minText: 16);
                string gap = r.Finished ? FormatTime(r.FinishTime) : r.Place == 1 ? "" : r.State == 6 ? "-" : "+" + r.GapSeconds.ToString("0.0");
                float gw = Mg.Font.GetStringSize(gap, HorizontalAlignment.Left, -1, fs - 4).X;
                float nameW = pw - 116 - (gap.Length > 0 ? gw + 12 : 0) - 14;
                Text(Fit(r.Name, fs, nameW), new Vector2(px + 100, y + rh * 0.72f), fs, r.State >= 5 && !r.Finished ? new Color(Mg.Cream, 0.5f) : Mg.Cream);
                if (gap.Length > 0) Text(gap, new Vector2(px + pw - 18 - gw, y + rh * 0.72f), fs - 4, r.Finished ? Mg.Gold : new Color(Mg.Frost, 0.95f), HorizontalAlignment.Right, gw + 4);
            }
        }

        // ---- track map (right)
        if (ShowMap && Track.Length > 2)
        {
            float mw = MapW, mh = MapH, mx = w - mw - 24, my = 128;
            Box(new Rect2(mx, my, mw, mh), Panel, 20, 3, Rim);
            var size = BoundsMax - BoundsMin;
            float sc = Math.Min((mw - 36) / Math.Max(1, size.X), (mh - 36) / Math.Max(1, size.Y));
            var origin = new Vector2(mx + mw / 2, my + mh / 2) - (BoundsMin + size / 2) * sc;
            Vector2 M(Vector2 p) => origin + p * sc;
            var pts = new Vector2[Track.Length + 1];
            for (int i = 0; i < Track.Length; i++) pts[i] = M(Track[i]);
            pts[^1] = pts[0];
            DrawPolyline(pts, Mg.Ink, 11, true);
            DrawPolyline(pts, new Color("B9B2D6"), 6, true);
            DrawCircle(pts[0], 7, Mg.Snow);
            DrawCircle(pts[0], 4, Mg.Ink);
            for (int i = Rows.Count - 1; i >= 0; i--)
            {
                var r = Rows[i];
                if (r.State == 6) continue;
                var p = M(r.Map);
                // each driver's badge (shape + slot colour + tag, MgBadge): the same badge as in the tower and over the kart
                float rad = r.IsLeader ? 17 : 15;
                bool out_ = r.State is 3 or 4;
                if (r.IsLeader) DrawCircle(p, MgBadge.Radius(r.Seat, rad, 14) + 6, new Color(Mg.Gold, 0.9f));
                MgBadge.Draw(this, p, rad, r.Seat, 1, out_ ? Mg.SlotColor(r.Seat).Lerp(Colors.Gray, 0.5f) : null, minText: 14);
            }
        }

        // ---- camera label (right, under the map)
        if (CamLabel.Length > 0)
        {
            var font = Mg.Font;
            float cw = font.GetStringSize(CamLabel, HorizontalAlignment.Left, -1, 26).X;
            var r = new Rect2(w - cw - 24 - 36, (ShowMap && Track.Length > 2 ? 128 + MapH + 12 : 128), cw + 36, 44);
            Box(r, new Color(Mg.Berry, 0.9f), 22, 3, Rim);
            Text(CamLabel, new Vector2(r.Position.X + 18, r.Position.Y + 32), 26, Colors.White, outline: 4);
        }

        // ---- event ticker (bottom left, above the subtitle strip's corner)
        float ty = h - 250;
        for (int i = Ticker.Count - 1; i >= 0; i--)
        {
            var c = Ticker[i];
            float a = Mathf.Clamp(Math.Min((float)c.Age * 5f, (7f - (float)c.Age) * 2f), 0, 1);
            if (a <= 0.01f) continue;
            var font = Mg.Font;
            float tw = font.GetStringSize(c.Text, HorizontalAlignment.Left, -1, 30).X;
            float ic = c.Icon is null ? 0 : 31;          // room for the 3D icon (40 px, 5 px in, 6 px to the text)
            var r = new Rect2(24, ty - (Ticker.Count - 1 - i) * 52, Math.Min(tw + 44 + ic, 640), 46);
            Box(r, new Color(Panel, 0.82f * a), 23, 3, new Color(c.Color, a));
            if (c.Icon is { } icon && !icon.Draw(this, new Vector2(r.Position.X + 25, r.Position.Y + 23), 40, a)) ic = 0;
            Text(Fit(c.Text, 30, r.Size.X - 30 - ic), new Vector2(r.Position.X + 20 + ic, r.Position.Y + 34), 30, new Color(Mg.Cream, a));
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    public static string FormatTime(float t)
    {
        int m = (int)(t / 60);
        return $"{m}:{t - m * 60:00.00}";
    }
}

/// <summary>The HUD of one split-screen cell: place, lap, speed and a banner for a fall or the finish.</summary>
public partial class RallyCellHud : Control
{
    public int Place = 1, Total = 1, Lap = 1, Laps = 3, State;
    public float Speed;
    public float FinishTime;
    public string PlayerName = "";
    public int Seat;
    public bool WrongWay;
    public float FinishCountdown = -1;
    public int Talent = -1;       // the kart talent (KartTalents index; -1 = none) and its recharge seconds left (0 = ready)
    public float TalentCd;

    public RallyCellHud()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;     // the 3D icons (Icons3D) are drawn well below their 512 px
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        float k = Mathf.Clamp(Math.Min(Size.X / 900f, Size.Y / 500f), 0.45f, 1.3f);
        DrawSetTransform(Vector2.Zero, 0, new Vector2(k, k));
        float w = Size.X / k, h = Size.Y / k;
        var font = Mg.Font;
        // place, big, bottom left
        string pl = Place.ToString();
        DrawStringOutline(font, new Vector2(18, h - 22), pl, HorizontalAlignment.Left, -1, 96, 10, new Color(Mg.Ink, 0.9f));
        DrawString(font, new Vector2(18, h - 22), pl, HorizontalAlignment.Left, -1, 96, Place == 1 ? Mg.Gold : Mg.Cream);
        float pw = font.GetStringSize(pl, HorizontalAlignment.Left, -1, 96).X;
        string of = "/" + Total;
        DrawStringOutline(font, new Vector2(18 + pw + 4, h - 22), of, HorizontalAlignment.Left, -1, 44, 6, new Color(Mg.Ink, 0.9f));
        DrawString(font, new Vector2(18 + pw + 4, h - 22), of, HorizontalAlignment.Left, -1, 44, Mg.Cream);
        // lap, top right
        string lap = I18n.T("mgScenes.rally.lap", ("n", Math.Min(Lap, Laps)), ("total", Laps));
        float lw = font.GetStringSize(lap, HorizontalAlignment.Left, -1, 40).X;
        DrawStringOutline(font, new Vector2(w - lw - 18, 48), lap, HorizontalAlignment.Left, -1, 40, 6, new Color(Mg.Ink, 0.9f));
        DrawString(font, new Vector2(w - lw - 18, 48), lap, HorizontalAlignment.Left, -1, 40, Mg.Cream);
        // the talent, top left: its disc with the recharge ring, its name and "Ready" or the seconds left
        if (Talent >= 0 && State is 0 or 1 or 2) KartTalentFx.DrawCellTalent(this, new Vector2(14, KartTalentFx.CellTop(this, k)), Talent, TalentCd, Time.GetTicksMsec() / 1000.0);
        // speed bar, bottom right
        float bw = 150, bx = w - bw - 22, by = h - 30;
        DrawRect(new Rect2(bx - 3, by - 3, bw + 6, 20), new Color(Mg.Ink, 0.85f));
        DrawRect(new Rect2(bx, by, bw * Mathf.Clamp(Speed / 36f, 0, 1), 14), Speed > 27 ? Mg.Gold : Mg.Ice);
        string kmh = $"{Speed * 3.6f:0}";
        DrawStringOutline(font, new Vector2(bx, by - 8), kmh, HorizontalAlignment.Left, -1, 34, 5, new Color(Mg.Ink, 0.9f));
        DrawString(font, new Vector2(bx, by - 8), kmh, HorizontalAlignment.Left, -1, 34, Mg.Cream);
        // banners
        string? banner = null; Color bc = Mg.Gold;
        if (State == 5) { banner = I18n.T("mgScenes.rally.finished", ("time", RallyHud.FormatTime(FinishTime))); bc = Mg.Gold; }
        else if (State is 3 or 4) { banner = I18n.T("mgScenes.rally.fell"); bc = Mg.Red; }
        else if (WrongWay) { banner = I18n.T("mgScenes.rally.wrongWay"); bc = Mg.Red; }
        if (banner is not null)
        {
            float bwid = font.GetStringSize(banner, HorizontalAlignment.Left, -1, 54).X;
            DrawStringOutline(font, new Vector2((w - bwid) / 2, h * 0.3f), banner, HorizontalAlignment.Left, -1, 54, 8, new Color(Mg.Ink, 0.9f));
            DrawString(font, new Vector2((w - bwid) / 2, h * 0.3f), banner, HorizontalAlignment.Left, -1, 54, bc);
        }
        if (FinishCountdown >= 0 && State != 5)
        {
            string f = I18n.T("mgScenes.rally.finishIn", ("s", Mathf.CeilToInt(FinishCountdown)));
            float fw = font.GetStringSize(f, HorizontalAlignment.Left, -1, 36).X;
            DrawStringOutline(font, new Vector2((w - fw) / 2, 52), f, HorizontalAlignment.Left, -1, 36, 6, new Color(Mg.Ink, 0.9f));
            DrawString(font, new Vector2((w - fw) / 2, 52), f, HorizontalAlignment.Left, -1, 36, Mg.Red.Lightened(0.2f));
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
