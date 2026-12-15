using System;
using Godot;
using PartyElephant.Game.Minigames;

namespace PartyElephant.Game.Highlights;

/// <summary>
/// The broadcast graphics of the highlight layer, drawn over a game's HUD in one Control (designed on 1920 x 1080 and scaled like the game's own HUD):
/// the event bug (top right), the lower-third with the name of the player in the moment (bottom, left of the subtitles' middle), the REPLAY stamp with
/// speed read-out and a frame, the picture-in-picture inset (right column under the map) with its LIVE or ACTION tag, the "top moments" card of the
/// end reel, modest post effects (speed lines, a lens flare glint) and the snowflake-and-ribbon wipe between live and replay. The game fills the fields;
/// nothing here knows about karts. Jingle Pop uses the same Control.
/// </summary>
public partial class HighlightOverlay : Control
{
    private const float W = 1920, H = 1080;
    private static readonly Color Panel = new(0.17f, 0.12f, 0.28f, 0.88f), Rim = new(1, 1, 1, 0.92f);

    // ---- wipe
    /// <summary>0..1 how much of the picture the wipe covers.</summary>
    public float Coverage;
    private float _lastCoverage;
    private bool _revealing;

    // ---- replay stamp
    public bool ReplayOn;
    public string ReplayLabel = "", ReplayDetail = "";
    /// <summary>Seat of the player the replay is about (their badge leads the detail line); -1 = none.</summary>
    public int ReplaySeat = -1;
    /// <summary>Right edge of the replay stamp (design pixels, 1920 wide); a game with a wide clock pill in the middle moves it left.</summary>
    public float StampRight = 830;
    public float ReplaySpeed = 1;
    public float ReplayProgress;
    /// <summary>The reel before the results: the stamp reads "TOP MOMENTS" in gold instead of the red REPLAY.</summary>
    public bool ReelMode;

    // ---- picture in picture
    public SubViewport? PipView;
    public bool PipOn;
    public string PipLabel = "";
    public Color PipColor = Mg.Ice;
    /// <summary>Right-column position of the inset (design pixels); the game moves it when its HUD differs.</summary>
    public Vector2 PipPos = new(W - 24 - 420, 466);
    public Vector2 PipSize = new(420, 236);
    private float _pipA;

    // ---- bug, lower third, reel card
    private string _bug = "", _ltTitle = "", _ltSub = "", _cardTop = "", _cardTitle = "", _cardSub = "";
    private Color _bugCol = Mg.Gold, _ltCol = Mg.Gold, _cardCol = Mg.Gold;
    private int _bugSeat = -1, _ltSeat = -1, _cardSeat = -1;
    private Ui.Icons3D.Ref? _bugIcon, _ltIcon, _cardIcon;
    /// <summary>The 3D icon of the replay detail line (the highlight's kind), or none.</summary>
    public Ui.Icons3D.Ref? ReplayIcon;
    private double _bugAge = 99, _bugLen, _ltAge = 99, _ltLen, _cardAge = 99, _cardLen;

    // ---- post effects
    public float SpeedLines;
    private Vector2 _flarePos;
    private float _flareA;
    private double _t;

    public HighlightOverlay()
    {
        Name = "HighlightOverlay";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;     // the 3D icons are drawn well below their 512 px
    }

    private float K => Mathf.Clamp(Math.Min(Size.X / W, Size.Y / H), 0.4f, 1.4f);

    /// <summary>The 3D icon of a highlight kind (Icons3D event set) for the bug, lower third, reel card and replay line.</summary>
    public static Ui.Icons3D.Ref? IconOf(HlKind k) => Ui.Icons3D.Ref.Event(k switch
    {
        HlKind.Overtake => "overtake", HlKind.LeadChange or HlKind.LastLapLead => "leadChange", HlKind.Crash or HlKind.BigHit or HlKind.ItemHit => "crash",
        HlKind.Jump => "jump", HlKind.Shortcut => "shortcut", HlKind.ItemPickup or HlKind.ItemUse => "itemBox", HlKind.Fall => "fall", HlKind.Respawn => "respawn",
        HlKind.BoostChain => "boost", HlKind.Finish => "finish", HlKind.PhotoFinish => "photoFinish", HlKind.BalloonPop or HlKind.Elimination => "pop", HlKind.Steal => "steal",
        _ => "overtake",
    });

    public void ShowBug(string text, Color c, int seat, double seconds = 3.4, Ui.Icons3D.Ref? icon = null) { _bugIcon = icon; _bug = text; _bugCol = c; _bugSeat = seat; _bugAge = 0; _bugLen = seconds; }
    public void ShowLowerThird(string title, string sub, Color c, int seat, double seconds = 4.2, Ui.Icons3D.Ref? icon = null) { _ltIcon = icon; _ltTitle = title; _ltSub = sub; _ltCol = c; _ltSeat = seat; _ltAge = 0; _ltLen = seconds; }
    public void ShowCard(string top, string title, string sub, Color c, int seat, double seconds, Ui.Icons3D.Ref? icon = null) { _cardIcon = icon; _cardTop = top; _cardTitle = title; _cardSub = sub; _cardCol = c; _cardSeat = seat; _cardAge = 0; _cardLen = seconds; }
    public void HideCard() => _cardAge = 99;
    public void HideLowerThird() => _ltAge = 99;
    public bool LowerThirdOn => _ltAge < _ltLen;
    public bool BugOn => _bugAge < _bugLen;
    public bool PipVisible => _pipA > 0.02f;

    /// <summary>A short lens-flare glint at a screen position (in the Control's own pixels).</summary>
    public void Flare(Vector2 screenPos, float strength = 1f) { _flarePos = screenPos; _flareA = Mathf.Clamp(strength, 0, 1); }

    public override void _Process(double delta)
    {
        _t += delta;
        _bugAge += delta; _ltAge += delta; _cardAge += delta;
        _flareA = Math.Max(0, _flareA - (float)delta * 3.2f);
        _revealing = Coverage < _lastCoverage - 0.001f ? true : Coverage > _lastCoverage + 0.001f ? false : _revealing;
        _lastCoverage = Coverage;
        _pipA = Mathf.MoveToward(_pipA, PipOn ? 1 : 0, (float)delta * 5f);
        QueueRedraw();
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

    private void Text(string s, Vector2 baseline, int size, Color col, int outline = 0, HorizontalAlignment align = HorizontalAlignment.Left, float width = -1)
    {
        var font = Mg.Font;
        if (outline > 0) DrawStringOutline(font, baseline, s, align, width, size, outline, new Color(Mg.Ink, 0.9f));
        DrawString(font, baseline, s, align, width, size, col);
    }

    private static string Fit(string s, int size, float avail)
    {
        var font = Mg.Font;
        if (font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X <= avail) return s;
        while (s.Length > 1 && font.GetStringSize(s + "…", HorizontalAlignment.Left, -1, size).X > avail) s = s[..^1];
        return s + "…";
    }

    private static float Fade(double age, double len, double inS = 0.18, double outS = 0.35) =>
        (float)Math.Clamp(Math.Min(age / inS, (len - age) / outS), 0, 1);

    public override void _Draw()
    {
        float k = K;
        DrawSetTransform(Vector2.Zero, 0, new Vector2(k, k));
        float w = Size.X / k, h = Size.Y / k;

        DrawSpeedLines(w, h);
        DrawPip(w, h);
        DrawBug(w, h);
        DrawLowerThird(w, h);
        DrawCard(w, h);
        DrawReplay(w, h);
        if (_flareA > 0.02f) DrawFlare(w, h);
        if (Coverage > 0.003f) DrawWipe(w, h);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    // ------------------------------------------------------------------ picture in picture

    private void DrawPip(float w, float h)
    {
        if (PipView is null || _pipA < 0.02f) return;
        var r = new Rect2(PipPos, PipSize);
        float a = _pipA;
        var tex = PipView.GetTexture();
        DrawRect(r.Grow(5), new Color(Mg.Ink, 0.95f * a));
        DrawTextureRect(tex, r, false, new Color(1, 1, 1, a));
        DrawRect(r.Grow(5), new Color(PipColor, a), false, 5);
        if (PipLabel.Length > 0)
        {
            float tw = Mg.Font.GetStringSize(PipLabel, HorizontalAlignment.Left, -1, 24).X;
            var tag = new Rect2(r.Position.X + 10, r.Position.Y + 10, tw + 36, 36);
            Box(tag, new Color(PipColor.Darkened(0.35f), 0.95f * a), 18, 2, new Color(Rim, a));
            DrawCircle(new Vector2(tag.Position.X + 16, tag.Position.Y + 18), 5, new Color(Colors.White, a * (0.55f + 0.45f * Mathf.Sin((float)_t * 6f))));
            Text(PipLabel, new Vector2(tag.Position.X + 28, tag.Position.Y + 27), 24, new Color(Colors.White, a), 3);
        }
    }

    // ------------------------------------------------------------------ bug and lower third

    private void DrawBug(float w, float h)
    {
        if (_bugAge >= _bugLen || _bug.Length == 0) return;
        float a = Fade(_bugAge, _bugLen);
        float slide = (1 - a) * 40;
        var font = Mg.Font;
        float tw = font.GetStringSize(_bug, HorizontalAlignment.Left, -1, 34).X;
        float ic = _bugIcon is { } ? 50 : 0;
        float bw = tw + 44 + (_bugSeat >= 0 ? 48 : 0) + ic;
        var r = new Rect2(w - 24 - bw + slide, 20, bw, 58);
        Box(r, new Color(_bugCol.Darkened(0.45f), 0.94f * a), 29, 4, new Color(Rim, a));
        float x = r.Position.X + 22;
        if (_bugIcon is { } bi && bi.Draw(this, new Vector2(x + 20, r.Position.Y + 29), 50, a)) x += ic;
        if (_bugSeat >= 0)
        {
            MgBadge.Draw(this, new Vector2(x + 16, r.Position.Y + 29), 18, _bugSeat, a, minText: 14);
            x += 48;
        }
        Text(_bug, new Vector2(x, r.Position.Y + 41), 34, new Color(Colors.White, a), 5);
    }

    private void DrawLowerThird(float w, float h)
    {
        if (_ltAge >= _ltLen) return;
        float a = Fade(_ltAge, _ltLen, 0.25, 0.4);
        float slide = (1 - Mg.Smooth(a)) * 120;
        var font = Mg.Font;
        float tw = Math.Max(font.GetStringSize(_ltTitle, HorizontalAlignment.Left, -1, 44).X, font.GetStringSize(_ltSub, HorizontalAlignment.Left, -1, 30).X);
        float lic = _ltIcon is { } ? 78 : 0;
        float bw = Math.Min(Math.Max(tw + 70 + (_ltSeat >= 0 ? 70 : 0) + lic, 420), 900);
        var r = new Rect2(700 - slide, h - 262, bw, 100);
        Box(new Rect2(r.Position.X + 6, r.Position.Y + 8, r.Size.X, r.Size.Y), new Color(0, 0, 0, 0.25f * a), 22, 0, Colors.Transparent);
        Box(r, new Color(Panel, 0.95f * a), 22, 4, new Color(_ltCol, a));
        DrawRect(new Rect2(r.Position.X + 14, r.Position.Y + 14, 10, r.Size.Y - 28), new Color(_ltCol, a));
        float x = r.Position.X + 40;
        if (_ltIcon is { } li && li.Draw(this, new Vector2(x + 30, r.Position.Y + r.Size.Y / 2), 76, a)) x += lic;
        if (_ltSeat >= 0)
        {
            MgBadge.Draw(this, new Vector2(x + 26, r.Position.Y + r.Size.Y / 2), 28, _ltSeat, a, minText: 20);
            x += 70;
        }
        float avail = r.Position.X + r.Size.X - x - 24;
        Text(Fit(_ltTitle, 44, avail), new Vector2(x, r.Position.Y + 48), 44, new Color(Mg.Cream, a), 6);
        if (_ltSub.Length > 0) Text(Fit(_ltSub, 30, avail), new Vector2(x, r.Position.Y + 86), 30, new Color(_ltCol.Lightened(0.25f), a), 4);
    }

    private void DrawCard(float w, float h)
    {
        if (_cardAge >= _cardLen) return;
        float a = Fade(_cardAge, _cardLen, 0.3, 0.3);
        var font = Mg.Font;
        float tw = Math.Max(font.GetStringSize(_cardTitle, HorizontalAlignment.Left, -1, 56).X, font.GetStringSize(_cardTop, HorizontalAlignment.Left, -1, 34).X);
        float cic = _cardIcon is { } ? 84 : 0;
        float bw = Math.Min(Math.Max(tw + 90 + (_cardSeat >= 0 ? 76 : 0) + cic, 560), 1080);
        var r = new Rect2((w - bw) / 2, h - 300, bw, 130);
        Box(r, new Color(Panel, 0.95f * a), 28, 5, new Color(_cardCol, a));
        float x = r.Position.X + 40;
        Text(_cardTop, new Vector2(x, r.Position.Y + 42), 34, new Color(_cardCol, a), 5);
        if (_cardIcon is { } ci && ci.Draw(this, new Vector2(x + 34, r.Position.Y + 84), 80, a)) x += cic;
        if (_cardSeat >= 0)
        {
            MgBadge.Draw(this, new Vector2(x + 28, r.Position.Y + 88), 28, _cardSeat, a, minText: 20);
            x += 76;
        }
        Text(Fit(_cardTitle, 56, r.Position.X + r.Size.X - x - 30), new Vector2(x, r.Position.Y + 102), 56, new Color(Mg.Cream, a), 7);
        if (_cardSub.Length > 0)
        {
            float sw = font.GetStringSize(_cardSub, HorizontalAlignment.Left, -1, 30).X;
            Text(_cardSub, new Vector2(r.Position.X + r.Size.X - sw - 30, r.Position.Y + 42), 30, new Color(Mg.Frost, a), 4);
        }
    }

    // ------------------------------------------------------------------ replay stamp

    private void DrawReplay(float w, float h)
    {
        if (!ReplayOn) return;
        var col = ReelMode ? Mg.Gold : Mg.Red;
        // a frame round the picture, so a replay never reads as live
        DrawRect(new Rect2(3, 3, w - 6, h - 6), new Color(col, 0.85f), false, 6);
        var font = Mg.Font;
        string label = ReplayLabel;
        float tw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 46).X;
        float sx = StampRight - (tw + 118);
        var r = new Rect2(sx, 22, tw + 118, 74);
        Box(r, new Color(col.Darkened(0.2f), 0.96f), 37, 4, Rim);
        float pulse = 0.55f + 0.45f * Mathf.Sin((float)_t * 7f);
        DrawCircle(new Vector2(r.Position.X + 34, r.Position.Y + 37), 11, new Color(Colors.White, pulse));
        Text(label, new Vector2(r.Position.X + 58, r.Position.Y + 54), 46, Colors.White, 6);
        // detail line (what it is) and the slow-motion read-out
        string det = ReplayDetail;
        if (ReplaySpeed < 0.95f) det = (det.Length > 0 ? det + "   " : "") + $"{ReplaySpeed:0.00}x";
        if (det.Length > 0)
        {
            float dw = font.GetStringSize(det, HorizontalAlignment.Left, -1, 28).X;
            float bx = ReplaySeat >= 0 ? 44 : 0;      // the badge of the player the replay is about, before the line
            float rx = ReplayIcon is { } ? 42 : 0;     // and the highlight's icon
            var r2 = new Rect2(StampRight - (dw + 40 + bx + rx), 104, dw + 40 + bx + rx, 44);
            Box(r2, new Color(Panel, 0.9f), 22, 3, Rim);
            if (ReplayIcon is { } ri && !ri.Draw(this, new Vector2(r2.Position.X + 30, r2.Position.Y + 22), 42)) rx = 0;
            if (ReplaySeat >= 0) MgBadge.Draw(this, new Vector2(r2.Position.X + 30 + rx, r2.Position.Y + 22), 17, ReplaySeat, minText: 14);
            Text(det, new Vector2(r2.Position.X + 20 + bx + rx, r2.Position.Y + 32), 28, Mg.Cream, 4);
        }
        // progress bar along the top edge
        DrawRect(new Rect2(0, 0, w * Mathf.Clamp(ReplayProgress, 0, 1), 6), new Color(col.Lightened(0.2f), 0.95f));
    }

    // ------------------------------------------------------------------ post effects

    private void DrawSpeedLines(float w, float h)
    {
        if (SpeedLines < 0.02f) return;
        var c = new Vector2(w / 2, h / 2);
        float rmax = c.Length() * 1.05f;
        int seed = (int)(_t * 14);
        for (int i = 0; i < 34; i++)
        {
            float hash = Mathf.Abs(Mathf.Sin((i + 1) * 12.9898f + seed * 78.233f) * 43758.5453f) % 1f;
            float ang = (i + hash * 0.8f) / 34f * Mathf.Tau;
            float r1 = rmax * (0.62f + 0.18f * hash), r2 = rmax * (0.9f + 0.12f * hash);
            var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.62f);
            DrawLine(c + d * r1, c + d * r2, new Color(1, 1, 1, 0.16f * SpeedLines * (0.5f + hash)), 2 + 3 * hash, true);
        }
    }

    private void DrawFlare(float w, float h)
    {
        float a = _flareA;
        var p = _flarePos / K;
        var c = new Vector2(w / 2, h / 2);
        DrawCircle(p, 70, new Color(1, 0.95f, 0.75f, 0.10f * a));
        DrawCircle(p, 34, new Color(1, 0.97f, 0.85f, 0.2f * a));
        DrawCircle(p, 12, new Color(1, 1, 1, 0.5f * a));
        DrawRect(new Rect2(p.X - 300, p.Y - 3, 600, 6), new Color(0.75f, 0.9f, 1f, 0.35f * a));
        var dir = c - p;
        DrawCircle(p + dir * 0.35f, 26, new Color(0.6f, 0.8f, 1f, 0.12f * a));
        DrawCircle(p + dir * 0.7f, 40, new Color(1, 0.8f, 0.5f, 0.08f * a));
    }

    // ------------------------------------------------------------------ wipe

    private static readonly Color[] Ribbon = [new("B81F3A"), new("FFFFFF"), new("27B36A"), new("FFFFFF")];

    /// <summary>Ribbons sweep across (red, white and green, like gift ribbon) behind a spinning snowflake. Entering they sweep left to right and
    /// cover the picture; leaving they carry on to the right and uncover it.</summary>
    private void DrawWipe(float w, float h)
    {
        const int bands = 9;
        float bh = h / bands + 2;
        float skew = 90;
        float c = Coverage;
        for (int i = 0; i < bands; i++)
        {
            float local = Mathf.Clamp((c - i * 0.035f) / (1 - bands * 0.035f), 0, 1);
            local = Mg.Smooth(local);
            float y = i * (h / bands);
            float edge = local * (w + skew * 2) - skew;
            float x0 = _revealing ? edge : -skew, x1 = _revealing ? w + skew : edge;
            if (x1 - x0 < 1) continue;
            var col = Ribbon[i % Ribbon.Length];
            DrawColoredPolygon([new Vector2(x0, y), new Vector2(x1 + skew * 0.5f, y), new Vector2(x1, y + bh), new Vector2(x0 - skew * 0.5f, y + bh)], col);
            DrawLine(new Vector2(x1 + skew * 0.5f, y), new Vector2(x1, y + bh), new Color(Mg.Ink, 0.8f), 4, true);
        }
        // the snowflake, biggest while the screen is covered
        float sc = Mg.Smooth(Mathf.Clamp(c * 1.25f, 0, 1));
        if (sc > 0.02f)
        {
            var ctr = new Vector2(w / 2, h / 2);
            float rad = sc * h * 0.5f;
            float rot = (float)_t * 2.2f + c * 3f;
            for (int arm = 0; arm < 6; arm++)
            {
                float ang = rot + arm * Mathf.Tau / 6;
                var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var n = new Vector2(-d.Y, d.X);
                DrawLine(ctr, ctr + d * rad, new Color(Mg.Ink, 0.9f), 26 * sc + 6, true);
                DrawLine(ctr, ctr + d * rad, Mg.Frost, 16 * sc + 3, true);
                for (int b = 1; b <= 2; b++)
                {
                    var bp = ctr + d * rad * (0.38f * b);
                    float bl = rad * 0.26f * (1.05f - 0.25f * b);
                    foreach (float sgn in new[] { -1f, 1f })
                    {
                        var tip = bp + (d * 0.62f + n * sgn * 0.78f).Normalized() * bl;
                        DrawLine(bp, tip, new Color(Mg.Ink, 0.9f), 20 * sc + 4, true);
                        DrawLine(bp, tip, Mg.Frost, 11 * sc + 2, true);
                    }
                }
            }
            DrawCircle(ctr, 30 * sc, new Color(Mg.Ink, 0.9f));
            DrawCircle(ctr, 21 * sc, Mg.Snow);
        }
    }
}
