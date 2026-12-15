using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Pop;

namespace PartyElephant.Game.Minigames;

/// <summary>A landmark drawn as a small icon on the radar.</summary>
public enum PopMapIconKind { Tree, House, Tunnel, Workshop, Cannon }

public readonly record struct PopMapIcon(Vector2 At, PopMapIconKind Kind, float Heading = 0f);

/// <summary>
/// The arena radar of the Jingle Pop broadcast (top right), drawn as the snow globe it is: a gold globe rim with a star on top and a wooden base,
/// holly in the panel corners, a snow floor with a procedural frost texture and twinkling glints (cocoa where the ring has closed), the toy
/// train's track, the raised ground with soft shadows, the centre tree and the other landmarks as small icons, the item boxes as little gifts, and
/// every kart as its driver's badge (slot shape, slot colour, initials: the same badge as in the strip and over the kart). A kart that is out is
/// hidden; a gremlin (a player whose balloons are gone) is its badge shape, dimmed, without the initials. Same look and badge sizes as the Rally map (RallyHud). The still
/// part is drawn once on a base layer (<see cref="PopMapBase"/>) and redrawn only when it changes; a frame draws the badges and a few lines.
/// </summary>
public partial class PopHud
{
    public const float MapW = 360, MapH = 330;
    /// <summary>Top of the replay inset under the map and the camera label (1080p layout).</summary>
    public const float PipTop = 128 + MapH + 12 + 44 + 12;

    private NoiseTexture2D? _frost;   // per HUD, freed with it (a static Godot resource outlives the engine at quit)
    private static readonly Vector2[] Unit64 = MakeUnit(64);
    private static readonly Vector2[] DiscPts = new Vector2[64], DiscUv = new Vector2[64];
    private static readonly Color[] One = new Color[1];
    private static readonly Color GoldDark = new("A8781E"), GoldLite = new("FFE9A6"), Holly = new("1F7A44"), HollyLite = new("3FA66A"), Berry = new("D42A3A"),
        Snow0 = new("DCE8F6"), Wood = new("7A4A2B"), WoodLite = new("A8693C");
    private static (Vector2 P, float S, float Ph)[]? _glints;

    /// <summary>A procedural frost and snow-crust texture (cellular noise through a pale ramp), made once.</summary>
    private NoiseTexture2D Frost() => _frost ??= new NoiseTexture2D
    {
        Width = 256, Height = 256, Seamless = true,
        Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.045f, FractalType = FastNoiseLite.FractalTypeEnum.Fbm, FractalOctaves = 3, Seed = 11 },
        ColorRamp = new Gradient { Offsets = [0f, 0.55f, 1f], Colors = [new Color("C9DAEE"), new Color("EEF4FC"), Colors.White] },
    };

    /// <summary>A disc filled with the frost texture tinted by <paramref name="mod"/>.</summary>
    private void FrostDisc(CanvasItem ci, Vector2 c, float r, Color mod)
    {
        for (int i = 0; i < 64; i++) { DiscPts[i] = c + Unit64[i] * r; DiscUv[i] = new Vector2(0.5f, 0.5f) + Unit64[i] * (0.5f * Math.Min(1f, r / 150f)); }
        One[0] = mod;
        ci.DrawPolygon(DiscPts, One, DiscUv, Frost());
    }

    /// <summary>Where the radar sits (1080p layout units): the panel and the globe's centre, radius and metres-to-pixels scale.</summary>
    private void MapLayout(float w, out float mx, out float my, out Vector2 cen, out float R, out float sc)
    {
        mx = w - MapW - 24; my = 128;
        R = Math.Min(MapW, MapH) / 2 - 26;
        sc = R / Math.Max(1, Map.Radius);
        cen = new Vector2(mx + MapW / 2, my + MapH / 2 - 6);
    }

    // ------------------------------------------------------------------ the still part, cached

    private PopMapBase? _mapBase;
    private long _mapSig = long.MinValue;

    /// <summary>Called from _Process: shows the cached base layer while the radar is up and redraws it only when what it shows changed
    /// (the layout, the closed ring, a gift box going up or down). It is most of the radar's drawing, so 36 karts cost only their badges a frame.</summary>
    private void MapBaseStep()
    {
        if (_mapBase is null) { _mapBase = new PopMapBase { Hud = this }; AddChild(_mapBase); }
        bool on = !Compact && ShowMap && Map.Radius > 1;
        _mapBase.Visible = on;
        if (!on) return;
        var zone = PopZoneLogic.Compute(Zr, Zn, Zt, Sk, ArenaRadius);
        long sig = System.HashCode.Combine(Size, Map, zone.Closed, zone.Closed ? Mathf.RoundToInt(zone.OpenRadius * 4) : 0, Map.Boxes.Length);
        for (int i = 0; i < Map.BoxUp.Length; i++) if (Map.BoxUp[i]) sig = sig * 31 + i + 1;
        if (sig == _mapSig) return;
        _mapSig = sig;
        _mapBase.QueueRedraw();
    }

    /// <summary>The radar's still part, drawn on the base layer (behind the HUD's own drawing): the panel and holly, the globe's base and gold
    /// rim, the frosted floor (cocoa outside the open ring), the ring stages, the train's track, the raised ground, the gift boxes, the
    /// landmark icons, the glass's shine and the star.</summary>
    internal void DrawMapBase(CanvasItem ci)
    {
        if (RadarArt.Ready) { DrawMapBaseArt(ci); return; }
        float k = K;
        ci.DrawSetTransform(Vector2.Zero, 0, new Vector2(k, k));
        float w = Size.X / k, mw = MapW, mh = MapH;
        MapLayout(w, out float mx, out float my, out var cen, out float R, out float sc);
        float rad = Math.Max(1, Map.Radius);
        var zone = PopZoneLogic.Compute(Zr, Zn, Zt, Sk, ArenaRadius);
        Vector2 M(Vector2 p) => cen + p * sc;

        Sb.BgColor = Panel; Sb.BorderColor = Rim; Sb.SetCornerRadiusAll(20); Sb.SetBorderWidthAll(3);
        ci.DrawStyleBox(Sb, new Rect2(mx, my, mw, mh));
        // holly in the panel corners
        HollySprig(ci, new Vector2(mx + 22, my + 22), 1f, -0.6f);
        HollySprig(ci, new Vector2(mx + mw - 22, my + 22), 1f, 0.6f + Mathf.Pi);
        HollySprig(ci, new Vector2(mx + 22, my + mh - 24), 0.9f, 0.4f);
        HollySprig(ci, new Vector2(mx + mw - 22, my + mh - 24), 0.9f, -0.4f + Mathf.Pi);

        // the globe's wooden base, behind the glass
        var bt = cen.Y + R * 0.78f;
        ci.DrawColoredPolygon([new Vector2(cen.X - R * 0.62f, bt), new Vector2(cen.X + R * 0.62f, bt), new Vector2(cen.X + R * 0.74f, bt + R * 0.33f), new Vector2(cen.X - R * 0.74f, bt + R * 0.33f)], Mg.Ink);
        ci.DrawColoredPolygon([new Vector2(cen.X - R * 0.6f, bt + 2), new Vector2(cen.X + R * 0.6f, bt + 2), new Vector2(cen.X + R * 0.71f, bt + R * 0.33f - 3), new Vector2(cen.X - R * 0.71f, bt + R * 0.33f - 3)], Wood);
        ci.DrawLine(new Vector2(cen.X - R * 0.66f, bt + R * 0.2f), new Vector2(cen.X + R * 0.66f, bt + R * 0.2f), GoldDark, 3);
        ci.DrawLine(new Vector2(cen.X - R * 0.55f, bt + 6), new Vector2(cen.X + R * 0.55f, bt + 6), new Color(WoodLite, 0.8f), 2);

        // the rim: ink, a gold band with a highlight
        ci.DrawCircle(cen, R + 12, Mg.Ink);
        ci.DrawArc(cen, R + 7, 0, Mathf.Tau, 72, GoldDark, 7, true);
        ci.DrawArc(cen, R + 8, Mathf.Pi * 1.05f, Mathf.Pi * 1.6f, 24, GoldLite, 2.5f, true);
        ci.DrawArc(cen, R + 6, Mathf.Pi * 0.1f, Mathf.Pi * 0.45f, 16, new Color(GoldLite, 0.6f), 2f, true);

        // the floor: frosted snow (cocoa where the ring has closed), a little glow in the middle
        FrostDisc(ci, cen, R, zone.Closed ? new Color("A06A42") : Colors.White);
        if (zone.Closed)
        {
            float open = Math.Max(2, zone.OpenRadius * sc);
            for (int i = 0; i < 3; i++) ci.DrawArc(cen, open + 6 + i * 9, 0, Mathf.Tau, 48, new Color(Cocoa.Darkened(0.25f), 0.35f), 2f, true);   // cocoa ripples
            FrostDisc(ci, cen, open, Colors.White);
            ci.DrawArc(cen, open, 0, Mathf.Tau, 48, new Color(CocoaDark, 0.8f), 2.5f, true);
        }
        ci.DrawCircle(cen, R * 0.45f, new Color(1, 1, 1, 0.12f));
        foreach (var r in Map.Rings)
            if (r < rad - 0.5f)
            {
                const int dashes = 36;
                for (int i = 0; i < dashes; i += 2) ci.DrawArc(cen, r * sc, Mathf.Tau * i / dashes, Mathf.Tau * (i + 1) / dashes, 3, new Color(Mg.Ink, 0.18f), 1.4f, true);
            }

        // the toy train's track: a ballast band, sleepers and two rails
        if (Map.TrackR > 1 && Map.TrackR < rad + 2)
        {
            float tr = Map.TrackR * sc, tw = Math.Max(4f, Map.TrackW * sc);
            ci.DrawArc(cen, tr, 0, Mathf.Tau, 72, new Color("9A8F86"), tw, true);
            for (int i = 0; i < 64; i++) { var u = Unit64[i]; ci.DrawLine(cen + u * (tr - tw * 0.55f), cen + u * (tr + tw * 0.55f), new Color("5C3A22"), 2f); }
            ci.DrawArc(cen, tr - tw * 0.25f, 0, Mathf.Tau, 72, new Color("C7CCD4"), 1.2f, true);
            ci.DrawArc(cen, tr + tw * 0.25f, 0, Mathf.Tau, 72, new Color("C7CCD4"), 1.2f, true);
        }

        // raised ground and ice, highest last, with a soft shadow under what stands up
        foreach (var s in Map.Shapes.OrderBy(s => s.Height))
        {
            float lift = Mathf.Clamp(s.Height / 9f, 0f, 1f);
            Color c = s.Kind switch
            {
                1 => new Color("8FC4EC").Lerp(new Color("BFE0F8"), lift),
                2 => new Color("B9A58E").Lerp(new Color("D8CBB8"), lift),
                _ => new Color("E4EDF8").Lerp(new Color("FFFFFF"), lift),
            };
            if (s.Height < 0.3f && s.Kind == 0) continue;
            if (s.Poly is { } poly)
            {
                var mid = Vector2.Zero; foreach (var q in poly) mid += q;
                if ((mid / poly.Length).Length() > rad) continue;   // ground outside the open arena at this player count
                var pts = new Vector2[poly.Length];
                if (s.Height > 0.5f)
                {
                    var sh = new Vector2(2f, 3f) * (0.6f + lift);
                    for (int i = 0; i < poly.Length; i++) pts[i] = M(poly[i]) + sh;
                    ci.DrawColoredPolygon(pts, new Color(Mg.Ink, 0.22f));
                }
                for (int i = 0; i < poly.Length; i++) pts[i] = M(poly[i]);
                ci.DrawColoredPolygon(pts, c.Darkened(0.1f * (1 - lift)));
                var closed = new Vector2[pts.Length + 1]; pts.CopyTo(closed, 0); closed[^1] = pts[0];
                ci.DrawPolyline(closed, new Color(Mg.Ink, 0.5f), 1.5f, true);
            }
            else if (s.R0 < rad)
            {
                float mid = (s.R0 + s.R1) / 2 * sc, wid = (s.R1 - s.R0) * sc;
                ci.DrawArc(M(s.Centre), Math.Max(1, mid), 0, Mathf.Tau, 64, new Color(c, 0.9f), Math.Max(2, wid), true);
                ci.DrawArc(M(s.Centre), Math.Max(1, mid - wid * 0.2f), Mathf.Pi * 1.1f, Mathf.Pi * 1.45f, 16, new Color(1, 1, 1, 0.7f), 2f, true);   // a shine on the ice
            }
        }

        // item boxes: little gifts while up, a faint dot while down
        for (int i = 0; i < Map.Boxes.Length; i++)
        {
            bool up = i >= Map.BoxUp.Length || Map.BoxUp[i];
            var p = M(Map.Boxes[i]);
            if (!up) { ci.DrawCircle(p, 1.6f, new Color(Mg.Ink, 0.25f)); continue; }
            ci.DrawRect(new Rect2(p - new Vector2(3.6f, 3.6f), new Vector2(7.2f, 7.2f)), new Color(Mg.Ink, 0.85f));
            ci.DrawRect(new Rect2(p - new Vector2(2.6f, 2.6f), new Vector2(5.2f, 5.2f)), new Color("D8283C"));
            ci.DrawRect(new Rect2(p - new Vector2(0.7f, 2.6f), new Vector2(1.4f, 5.2f)), Mg.Gold);
            ci.DrawRect(new Rect2(p - new Vector2(2.6f, 0.7f), new Vector2(5.2f, 1.4f)), Mg.Gold);
        }

        // landmarks
        float ik = Math.Clamp(R / 140f, 0.7f, 1.2f);
        foreach (var ic in Map.Icons)
            if (ic.At.Length() < rad + 6) MapIcon(ci, M(ic.At), ic.Kind, ic.Heading, ik);

        // the glass: a curved shine over the top left; a gold star on top of the rim
        ci.DrawArc(cen, R - 7, Mathf.Pi * 1.08f, Mathf.Pi * 1.42f, 20, new Color(1, 1, 1, 0.38f), 5f, true);
        ci.DrawArc(cen, R - 14, Mathf.Pi * 1.18f, Mathf.Pi * 1.3f, 10, new Color(1, 1, 1, 0.3f), 3f, true);
        Star(ci, new Vector2(cen.X, cen.Y - R - 9), 11, Mg.Gold);
        ci.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>astra's Blender-rendered snow-globe radar (pop/ui/pop_radar_*.png, assets-src/pop/build_radar.py): the photo-snow floor (the
    /// cocoa flood outside the open ring, its swirls fixed to the panel), the rings, track, raised ground as before, rendered gift and landmark
    /// icons, then the brass globe frame (glass glints, turned walnut base, star) and holly sprigs in the corners. Art laid out on a 360 x 330
    /// panel with the globe's centre at (180, 165), radius 139.</summary>
    private void DrawMapBaseArt(CanvasItem ci)
    {
        float k = K;
        ci.DrawSetTransform(Vector2.Zero, 0, new Vector2(k, k));
        float w = Size.X / k, mw = MapW, mh = MapH;
        MapLayout(w, out float mx, out float my, out var cen, out float R, out float sc);
        float rad = Math.Max(1, Map.Radius);
        var zone = PopZoneLogic.Compute(Zr, Zn, Zt, Sk, ArenaRadius);
        Vector2 M(Vector2 p) => cen + p * sc;
        var o = cen - new Vector2(180, 165);             // the art's panel origin
        var full = new Rect2(o, new Vector2(360, 330));

        Sb.BgColor = Panel; Sb.BorderColor = Rim; Sb.SetCornerRadiusAll(20); Sb.SetBorderWidthAll(3);
        ci.DrawStyleBox(Sb, new Rect2(mx, my, mw, mh));
        if (zone.Closed)
        {
            ci.DrawTextureRect(RadarArt.Tex("cocoa")!, full, false);
            float open = Math.Max(2, zone.OpenRadius * sc);
            var snow = RadarArt.Tex("snow")!;
            for (int i = 0; i < 64; i++) { DiscPts[i] = cen + Unit64[i] * open; DiscUv[i] = (DiscPts[i] - o) / new Vector2(360, 330); }
            One[0] = Colors.White;
            ci.DrawPolygon(DiscPts, One, DiscUv, snow);
            ci.DrawArc(cen, open, 0, Mathf.Tau, 48, new Color(CocoaDark, 0.8f), 2.5f, true);
        }
        else ci.DrawTextureRect(RadarArt.Tex("snow")!, full, false);
        foreach (var r in Map.Rings)
            if (r < rad - 0.5f)
            {
                const int dashes = 36;
                for (int i = 0; i < dashes; i += 2) ci.DrawArc(cen, r * sc, Mathf.Tau * i / dashes, Mathf.Tau * (i + 1) / dashes, 3, new Color(Mg.Ink, 0.18f), 1.4f, true);
            }
        if (Map.TrackR > 1 && Map.TrackR < rad + 2)
        {
            float tr = Map.TrackR * sc, tw = Math.Max(4f, Map.TrackW * sc);
            ci.DrawArc(cen, tr, 0, Mathf.Tau, 72, new Color("9A8F86"), tw, true);
            for (int i = 0; i < 64; i++) { var u = Unit64[i]; ci.DrawLine(cen + u * (tr - tw * 0.55f), cen + u * (tr + tw * 0.55f), new Color("5C3A22"), 2f); }
            ci.DrawArc(cen, tr - tw * 0.25f, 0, Mathf.Tau, 72, new Color("C7CCD4"), 1.2f, true);
            ci.DrawArc(cen, tr + tw * 0.25f, 0, Mathf.Tau, 72, new Color("C7CCD4"), 1.2f, true);
        }
        foreach (var s in Map.Shapes.OrderBy(s => s.Height))
        {
            float lift = Mathf.Clamp(s.Height / 9f, 0f, 1f);
            Color c = s.Kind switch
            {
                1 => new Color("8FC4EC").Lerp(new Color("BFE0F8"), lift),
                2 => new Color("B9A58E").Lerp(new Color("D8CBB8"), lift),
                _ => new Color("E4EDF8").Lerp(new Color("FFFFFF"), lift),
            };
            if (s.Height < 0.3f && s.Kind == 0) continue;
            if (s.Poly is { } poly)
            {
                var mid = Vector2.Zero; foreach (var q in poly) mid += q;
                if ((mid / poly.Length).Length() > rad) continue;
                var pts = new Vector2[poly.Length];
                if (s.Height > 0.5f)
                {
                    var sh = new Vector2(2f, 3f) * (0.6f + lift);
                    for (int i = 0; i < poly.Length; i++) pts[i] = M(poly[i]) + sh;
                    ci.DrawColoredPolygon(pts, new Color(Mg.Ink, 0.22f));
                }
                for (int i = 0; i < poly.Length; i++) pts[i] = M(poly[i]);
                ci.DrawColoredPolygon(pts, new Color(c.Darkened(0.1f * (1 - lift)), 0.85f));
                var closed = new Vector2[pts.Length + 1]; pts.CopyTo(closed, 0); closed[^1] = pts[0];
                ci.DrawPolyline(closed, new Color(Mg.Ink, 0.5f), 1.5f, true);
            }
            else if (s.R0 < rad)
            {
                float mid = (s.R0 + s.R1) / 2 * sc, wid = (s.R1 - s.R0) * sc;
                ci.DrawArc(M(s.Centre), Math.Max(1, mid), 0, Mathf.Tau, 64, new Color(c, 0.85f), Math.Max(2, wid), true);
                ci.DrawArc(M(s.Centre), Math.Max(1, mid - wid * 0.2f), Mathf.Pi * 1.1f, Mathf.Pi * 1.45f, 16, new Color(1, 1, 1, 0.7f), 2f, true);
            }
        }
        var gift = RadarArt.Tex("gift")!;
        for (int i = 0; i < Map.Boxes.Length; i++)
        {
            bool up = i >= Map.BoxUp.Length || Map.BoxUp[i];
            var p = M(Map.Boxes[i]);
            if (!up) { ci.DrawCircle(p, 1.6f, new Color(Mg.Ink, 0.25f)); continue; }
            ci.DrawTextureRect(gift, new Rect2(p - new Vector2(5, 5), new Vector2(10, 10)), false);
        }
        float ik = Math.Clamp(R / 140f, 0.7f, 1.2f);
        foreach (var ic in Map.Icons)
        {
            if (ic.At.Length() >= rad + 6) continue;
            var tex = RadarArt.Tex(ic.Kind switch { PopMapIconKind.Tree => "tree", PopMapIconKind.House => "house", PopMapIconKind.Tunnel => "tunnel", PopMapIconKind.Workshop => "workshop", _ => "cannon" });
            float sz = 20f * ik * (ic.Kind == PopMapIconKind.Tree ? 1.25f : 1f);
            if (tex is not null) ci.DrawTextureRect(tex, new Rect2(M(ic.At) - new Vector2(sz, sz) / 2, new Vector2(sz, sz)), false);
            else MapIcon(ci, M(ic.At), ic.Kind, ic.Heading, ik);
        }
        ci.DrawTextureRect(RadarArt.Tex("frame")!, full, false);
        var holly = RadarArt.Tex("holly")!;
        // the sprig mirrored into the other corners (a flip about each corner rect's centre)
        foreach (var (x, y, fx, fy) in new[] { (8f, 24f, 1f, 1f), (320f, 24f, -1f, 1f), (8f, 290f, 1f, -1f), (320f, 290f, -1f, -1f) })
        {
            var c = o + new Vector2(x + 16, y + 16);
            ci.DrawSetTransformMatrix(new Transform2D(new Vector2(k * fx, 0), new Vector2(0, k * fy), c * k));
            ci.DrawTextureRect(holly, new Rect2(-16, -16, 32, 32), false);
        }
        ci.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>The radar art textures (pop/ui/pop_radar_*.png), loaded once per process; Ready when the frame, snow, cocoa, holly and gift exist.</summary>
    private static class RadarArt
    {
        private const string Dir = "res://assets/minigames/pop/ui/pop_radar_";
        private static readonly Dictionary<string, Texture2D?> Cache = new();
        public static Texture2D? Tex(string n)
        {
            if (Cache.TryGetValue(n, out var t) && (t is null || GodotObject.IsInstanceValid(t))) return t;
            return Cache[n] = ResourceLoader.Exists(Dir + n + ".png") ? GD.Load<Texture2D>(Dir + n + ".png") : null;
        }
        public static bool Ready => Tex("frame") is not null && Tex("snow") is not null && Tex("cocoa") is not null && Tex("holly") is not null && Tex("gift") is not null;
    }

    // ------------------------------------------------------------------ the live part, every frame

    /// <summary>Over the cached base: the next ring, glints in the snow, the camera cone and every kart's badge.</summary>
    private void DrawMap(float w, in PopZoneState zone, double ms)
    {
        MapLayout(w, out _, out _, out var cen, out float R, out float sc);
        float rad = Math.Max(1, Map.Radius), t = (float)(ms / 1000.0);
        Vector2 M(Vector2 p) => cen + p * sc;

        // glints in the snow
        _glints ??= MakeGlints();
        foreach (var (p, s, ph) in _glints)
        {
            float tw = 0.5f + 0.5f * Mathf.Sin(t * 2.2f + ph);
            if (tw < 0.55f || p.Length() > 0.95f) continue;
            var q = cen + p * R;
            float a = (tw - 0.55f) / 0.45f, l = s * (0.6f + 0.6f * a);
            DrawLine(q - new Vector2(l, 0), q + new Vector2(l, 0), new Color(1, 1, 1, 0.9f * a), 1.2f, true);
            DrawLine(q - new Vector2(0, l), q + new Vector2(0, l), new Color(1, 1, 1, 0.9f * a), 1.2f, true);
        }

        // the next ring, dashed
        if (zone.NextRadius > 0 && zone.NextRadius < rad)
        {
            float pulse = zone.Warning > 0 ? 0.5f + 0.5f * Mathf.Sin((float)ms / 120f) : 0.35f;
            var col = Cocoa.Lerp(Mg.Red, zone.Warning).Lightened(0.1f * pulse);
            const int dashes = 40;
            for (int i = 0; i < dashes; i += 2) DrawArc(cen, zone.NextRadius * sc, Mathf.Tau * i / dashes, Mathf.Tau * (i + 1) / dashes, 4, col, 3f, true);
        }

        // camera cone
        if (CamValid)
        {
            var p = M(CamPos);
            var f = new Vector2(Mathf.Sin(CamHeading), -Mathf.Cos(CamHeading));
            var rt = new Vector2(-f.Y, f.X);
            DrawColoredPolygon([p, p + f * 30 + rt * 14, p + f * 30 - rt * 14], new Color(1, 1, 1, 0.4f));
            DrawCircle(p, 4f, Mg.Ink);
            DrawCircle(p, 2.6f, Colors.White);
        }

        // karts: each driver's badge; gremlins dimmed underneath, the living above them, the leader on top with a gold ring
        PopRow? leader = null;
        foreach (var r in Rows) if (r.Balloons > 0 && r.State is not (5 or 6 or 7 or 8 or 9) && (leader is null || r.Balloons > leader.Balloons || (r.Balloons == leader.Balloons && r.Pops > leader.Pops))) leader = r;
        float br = Rows.Count > 12 ? 10.5f : 12.5f;
        foreach (var r in Rows)
        {
            if (r.State is not (7 or 9)) continue;
            // the badge's shape alone, dimmed: a gremlin still roams the arena, but its initials would cost a text draw for each of up to 30 gremlins a frame
            MgNameTag.DrawMarker(this, Mg.SlotMarker(r.Seat), M(r.Map), br * 0.75f, new Color(MgBadge.LostColor(Mg.SlotColor(r.Seat)), 0.7f), new Color(Mg.Ink, 0.6f), Mg.SlotTone(r.Seat));
        }
        for (int pass = 0; pass < 2; pass++)
            foreach (var r in Rows)
            {
                if (r.State is 5 or 6 or 7 or 8 or 9 || (pass == 1) != (r == leader)) continue;
                var p = M(r.Map);
                float rr = r == leader ? br + 1.5f : br;
                if (r == leader) DrawCircle(p, MgBadge.Radius(r.Seat, rr, 11) + 5, new Color(Mg.Gold, 0.95f));
                if (Hot.Contains(r.Id)) DrawArc(p, MgBadge.Radius(r.Seat, rr, 11) + 6, 0, Mathf.Tau, 24, Mg.Ice, 2.5f, true);
                MgBadge.Draw(this, p, rr, r.Seat, minText: 11);
            }
    }

    private static (Vector2, float, float)[] MakeGlints()
    {
        var rng = new Random(23);
        var g = new (Vector2, float, float)[26];
        for (int i = 0; i < g.Length; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.Tau, d = Mathf.Sqrt((float)rng.NextDouble());
            g[i] = (new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d, 2f + 2f * (float)rng.NextDouble(), (float)rng.NextDouble() * Mathf.Tau);
        }
        return g;
    }

    private static void Star(CanvasItem ci, Vector2 c, float r, Color col)
    {
        var o = new Vector2[10]; var i_ = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = -Mathf.Pi / 2 + i * Mathf.Pi / 5, rr = i % 2 == 0 ? r : r * 0.45f;
            o[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (rr + 2f);
            i_[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr;
        }
        ci.DrawColoredPolygon(o, Mg.Ink);
        ci.DrawColoredPolygon(i_, col);
        ci.DrawCircle(c + new Vector2(-r * 0.15f, -r * 0.2f), r * 0.18f, new Color(1, 1, 1, 0.7f));
    }

    /// <summary>A sprig of holly: two leaves and three berries.</summary>
    private static void HollySprig(CanvasItem ci, Vector2 c, float s, float ang)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            float a = ang + side * 0.55f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var n = new Vector2(-d.Y, d.X);
            var tip = c + d * 17 * s;
            Vector2[] leaf = [c, c + d * 5 * s + n * 5 * s, c + d * 9 * s + n * 3.5f * s, c + d * 13 * s + n * 5 * s, tip, c + d * 13 * s - n * 5 * s, c + d * 9 * s - n * 3.5f * s, c + d * 5 * s - n * 5 * s];
            var ol = new Vector2[leaf.Length];
            for (int i = 0; i < leaf.Length; i++) ol[i] = leaf[i] + (leaf[i] - (c + d * 8.5f * s)).Normalized() * 1.6f;
            ci.DrawColoredPolygon(ol, Mg.Ink);
            ci.DrawColoredPolygon(leaf, side < 0 ? Holly : HollyLite);
            ci.DrawLine(c + d * 2 * s, tip - d * 2 * s, new Color(1, 1, 1, 0.3f), 1.2f, true);
        }
        Vector2[] bp = [new(-3.2f, -1.5f), new(3.2f, -1.5f), new(0, 3.2f)];
        foreach (var b in bp)
        {
            ci.DrawCircle(c + b * s, 4.2f * s, Mg.Ink);
            ci.DrawCircle(c + b * s, 3f * s, Berry);
            ci.DrawCircle(c + b * s + new Vector2(-1, -1) * s, 1f * s, new Color(1, 1, 1, 0.75f));
        }
    }

    /// <summary>A landmark icon about 20 px tall (scaled by <paramref name="k"/>), ink-outlined so it reads on snow and on cocoa.</summary>
    private static void MapIcon(CanvasItem ci, Vector2 c, PopMapIconKind kind, float heading, float k)
    {
        var ink = Mg.Ink;
        switch (kind)
        {
            case PopMapIconKind.Tree:
                {
                    // three tiers of a lit fir, a trunk, baubles and a star
                    float s = 13f * k;
                    ci.DrawCircle(c, s * 0.95f, new Color(Mg.Ink, 0.22f));
                    ci.DrawRect(new Rect2(c + new Vector2(-s * 0.14f, s * 0.55f), new Vector2(s * 0.28f, s * 0.35f)), WoodLite);
                    for (int i = 0; i < 3; i++)
                    {
                        float top = -s * 0.95f + i * s * 0.42f, wid = s * (0.42f + i * 0.2f), bot = top + s * 0.62f;
                        Vector2[] tri = [c + new Vector2(0, top), c + new Vector2(wid, bot), c + new Vector2(-wid, bot)];
                        Vector2[] tro = [c + new Vector2(0, top - 2), c + new Vector2(wid + 2.2f, bot + 1.2f), c + new Vector2(-wid - 2.2f, bot + 1.2f)];
                        ci.DrawColoredPolygon(tro, ink);
                        ci.DrawColoredPolygon(tri, i % 2 == 0 ? new Color("2E8B57") : new Color("3B9E66"));
                        ci.DrawLine(c + new Vector2(-wid * 0.7f, bot - 1.5f), c + new Vector2(wid * 0.7f, bot - 1.5f), new Color(1, 1, 1, 0.6f), 1.2f);   // snow on the boughs
                    }
                    ci.DrawCircle(c + new Vector2(-s * 0.2f, -s * 0.2f), 1.7f * k, Berry);
                    ci.DrawCircle(c + new Vector2(s * 0.28f, s * 0.12f), 1.7f * k, Mg.Gold);
                    ci.DrawCircle(c + new Vector2(-s * 0.36f, s * 0.42f), 1.7f * k, new Color("4FA8FF"));
                    ci.DrawCircle(c + new Vector2(s * 0.1f, s * 0.5f), 1.7f * k, Berry);
                    Star(ci, c + new Vector2(0, -s * 1.05f), 5.5f * k, Mg.Gold);
                    break;
                }
            case PopMapIconKind.House:
                {
                    // gingerbread house: a biscuit body, an iced roof, a gumdrop door
                    float s = 9f * k;
                    ci.DrawRect(new Rect2(c + new Vector2(-s - 1.5f, -s * 0.2f - 1.5f), new Vector2(2 * s + 3, s * 1.2f + 3)), ink);
                    ci.DrawRect(new Rect2(c + new Vector2(-s, -s * 0.2f), new Vector2(2 * s, s * 1.2f)), new Color("B5713A"));
                    ci.DrawColoredPolygon([c + new Vector2(0, -s * 1.25f), c + new Vector2(s * 1.35f, -s * 0.05f), c + new Vector2(-s * 1.35f, -s * 0.05f)], ink);
                    ci.DrawColoredPolygon([c + new Vector2(0, -s * 1.0f), c + new Vector2(s * 1.08f, -s * 0.2f), c + new Vector2(-s * 1.08f, -s * 0.2f)], new Color("FFF6EC"));
                    ci.DrawRect(new Rect2(c + new Vector2(-s * 0.25f, s * 0.35f), new Vector2(s * 0.5f, s * 0.65f)), Berry);
                    ci.DrawRect(new Rect2(c + new Vector2(-s * 0.78f, s * 0.12f), new Vector2(s * 0.35f, s * 0.35f)), Mg.Gold);
                    ci.DrawRect(new Rect2(c + new Vector2(s * 0.43f, s * 0.12f), new Vector2(s * 0.35f, s * 0.35f)), Mg.Gold);
                    break;
                }
            case PopMapIconKind.Tunnel:
                {
                    // a rock mouth with a dark arch, facing the track's centre
                    float s = 8.5f * k;
                    ci.DrawCircle(c, s + 1.8f, ink);
                    ci.DrawCircle(c, s, new Color("8E8A86"));
                    ci.DrawCircle(c + new Vector2(-s * 0.25f, -s * 0.3f), s * 0.45f, new Color("A9A39C"));
                    ci.DrawCircle(c + new Vector2(0, s * 0.15f), s * 0.52f, new Color("2A2230"));
                    ci.DrawRect(new Rect2(c + new Vector2(-s * 0.52f, s * 0.15f), new Vector2(s * 1.04f, s * 0.6f)), new Color("2A2230"));
                    ci.DrawLine(c + new Vector2(-s * 0.6f, -s * 0.55f), c + new Vector2(s * 0.6f, -s * 0.55f), Colors.White, 2f);   // snow on the crag
                    break;
                }
            case PopMapIconKind.Workshop:
                {
                    float s = 8.5f * k;
                    ci.DrawRect(new Rect2(c + new Vector2(-s - 1.5f, -s * 0.1f - 1.5f), new Vector2(2 * s + 3, s + 3)), ink);
                    ci.DrawRect(new Rect2(c + new Vector2(-s, -s * 0.1f), new Vector2(2 * s, s)), new Color("8A5A3A"));
                    ci.DrawColoredPolygon([c + new Vector2(0, -s * 1.15f), c + new Vector2(s * 1.3f, 0), c + new Vector2(-s * 1.3f, 0)], ink);
                    ci.DrawColoredPolygon([c + new Vector2(0, -s * 0.9f), c + new Vector2(s * 1.05f, -s * 0.12f), c + new Vector2(-s * 1.05f, -s * 0.12f)], new Color("C8283C"));
                    ci.DrawLine(c + new Vector2(-s * 0.7f, -s * 0.5f), c + new Vector2(s * 0.7f, -s * 0.5f), new Color(1, 1, 1, 0.85f), 1.6f);
                    ci.DrawRect(new Rect2(c + new Vector2(-s * 0.22f, s * 0.35f), new Vector2(s * 0.44f, s * 0.55f)), Mg.Gold);
                    break;
                }
            case PopMapIconKind.Cannon:
                {
                    float s = 6f * k;
                    var d = new Vector2(Mathf.Sin(heading), -Mathf.Cos(heading));
                    ci.DrawLine(c, c + d * s * 1.9f, ink, s * 1.1f + 3f);
                    ci.DrawLine(c, c + d * s * 1.8f, new Color("5A6370"), s * 1.1f);
                    ci.DrawCircle(c, s + 1.6f, ink);
                    ci.DrawCircle(c, s, new Color("707B88"));
                    ci.DrawCircle(c + new Vector2(-s * 0.3f, -s * 0.3f), s * 0.35f, new Color(1, 1, 1, 0.45f));
                    break;
                }
        }
    }
}

/// <summary>The radar's cached still part (PopHud.DrawMapBase), drawn behind the HUD's own drawing and redrawn only when it changes.</summary>
public partial class PopMapBase : Control
{
    public PopHud Hud = null!;

    public PopMapBase()
    {
        Name = "MapBase";
        MouseFilter = MouseFilterEnum.Ignore;
        ShowBehindParent = true;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Draw() => Hud.DrawMapBase(this);
}
