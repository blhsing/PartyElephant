using System;
using Godot;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Animated pictogram of how to hold and use the phone for a control scheme: touch stick, stick + dash button,
/// tilt to steer, or hold flat like a pan and flick up.
/// </summary>
public partial class ControlsArt : Control
{
    private ControlScheme _scheme;
    private double _t;

    public ControlsArt(ControlScheme scheme, float size = 220)
    {
        _scheme = scheme;
        CustomMinimumSize = new Vector2(size * 1.25f, size);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public ControlsArt() : this(ControlScheme.Stick) { }

    public ControlScheme Scheme { get => _scheme; set { _scheme = value; QueueRedraw(); } }

    public override void _Process(double delta)
    {
        _t += delta;
        QueueRedraw();
    }

    private void Phone(Vector2 center, float w, float h, float rot, Vector2 scale)
    {
        DrawSetTransform(center, rot, scale);
        var body = new StyleBoxFlat { BgColor = Pal.Midnight, BorderColor = Pal.Ink, AntiAliasing = true, ShadowColor = new Color(Pal.Ink, 0.3f), ShadowSize = 6, ShadowOffset = new Vector2(0, 5) };
        body.SetBorderWidthAll(5);
        body.SetCornerRadiusAll((int)(Math.Min(w, h) * 0.16f));
        DrawStyleBox(body, new Rect2(-w / 2, -h / 2, w, h));
        var screen = new StyleBoxFlat { BgColor = Pal.Cream, AntiAliasing = true };
        screen.SetCornerRadiusAll((int)(Math.Min(w, h) * 0.08f));
        DrawStyleBox(screen, new Rect2(-w / 2 + 10, -h / 2 + 10, w - 20, h - 20));
    }

    private void Arrow(Vector2 from, Vector2 to, Color col, float width = 9)
    {
        var d = (to - from).Normalized();
        var n = new Vector2(-d.Y, d.X);
        DrawLine(from, to - d * width, Pal.Ink, width + 6, true);
        DrawLine(from, to - d * width, col, width, true);
        var tip = new[] { to + d * width * 0.6f, to - d * width * 1.6f + n * width * 1.5f, to - d * width * 1.6f - n * width * 1.5f };
        var outline = new[] { tip[0], tip[1], tip[2], tip[0] };
        DrawPolyline(outline, Pal.Ink, 6, true);
        DrawColoredPolygon(tip, col);
    }

    public override void _Draw()
    {
        var c = Size / 2;
        float u = Size.Y / 220f;
        float t = (float)_t;
        switch (_scheme)
        {
            case ControlScheme.Stick:
            case ControlScheme.StickDash:
            {
                // landscape phone with a stick (and a dash button)
                float w = 250 * u, h = 132 * u;
                Phone(c, w, h, Mathf.Sin(t * 1.3f) * 0.02f, Vector2.One);
                bool dash = _scheme == ControlScheme.StickDash;
                var pad = new Vector2(dash ? -w * 0.22f : 0, 0);
                DrawCircle(pad, 40 * u, new Color("E6DCCB"), true, -1, true);
                DrawArc(pad, 40 * u, 0, Mathf.Tau, 40, Pal.Ink, 4, true);
                var knob = pad + new Vector2(Mathf.Cos(t * 2.2f), Mathf.Sin(t * 2.2f)) * 18 * u;
                DrawCircle(knob, 21 * u, Pal.Ink, true, -1, true);
                DrawCircle(knob, 17 * u, Pal.Ice, true, -1, true);
                DrawCircle(knob + new Vector2(-5, -6) * u, 4 * u, Pal.Snow, true, -1, true);
                if (dash)
                {
                    bool down = Mathf.PosMod(t, 1.4f) < 0.25f;
                    var b = new Vector2(w * 0.24f, down ? 4 * u : 0);
                    if (!down) DrawCircle(b + new Vector2(0, 6 * u), 30 * u, Pal.Berry, true, -1, true);
                    DrawCircle(b, 33 * u, Pal.Ink, true, -1, true);
                    DrawCircle(b, 29 * u, Pal.Red, true, -1, true);
                    DrawArc(b, 20 * u, Mathf.DegToRad(200), Mathf.DegToRad(290), 12, new Color(1, 1, 1, 0.6f), 5 * u, true);
                    if (down) for (int i = 0; i < 6; i++)
                    {
                        float a = i * Mathf.Tau / 6;
                        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        DrawLine(b + d * 40 * u, b + d * 52 * u, Pal.Gold, 5 * u, true);
                    }
                }
                break;
            }
            case ControlScheme.Tilt:
            {
                float a = Mathf.Sin(t * 1.8f) * 0.42f;
                Phone(c + new Vector2(0, 6 * u), 230 * u, 124 * u, a, Vector2.One);
                // little glider on the screen
                DrawColoredPolygon([new Vector2(-34, 8) * u, new Vector2(34, -14) * u, new Vector2(6, 22) * u, new Vector2(-4, 8) * u], Pal.Ice);
                DrawPolyline([new Vector2(-34, 8) * u, new Vector2(34, -14) * u, new Vector2(6, 22) * u, new Vector2(-4, 8) * u, new Vector2(-34, 8) * u], Pal.Ink, 4, true);
                DrawSetTransform(c, 0, Vector2.One);
                DrawArc(new Vector2(0, 6 * u), 150 * u, Mathf.DegToRad(-150), Mathf.DegToRad(-118), 12, Pal.Gold, 9 * u, true);
                DrawArc(new Vector2(0, 6 * u), 150 * u, Mathf.DegToRad(-62), Mathf.DegToRad(-30), 12, Pal.Gold, 9 * u, true);
                Arrow(new Vector2(-128, -72) * u, new Vector2(-142, -44) * u, Pal.Gold, 8 * u);
                Arrow(new Vector2(128, -72) * u, new Vector2(142, -44) * u, Pal.Gold, 8 * u);
                break;
            }
            case ControlScheme.Drive:
            {
                // phone held sideways like a steering wheel, tilting; a kart on the screen, gas on the right, brake on the left
                float a = Mathf.Sin(t * 1.6f) * 0.35f;
                Phone(c + new Vector2(0, 4 * u), 240 * u, 118 * u, a, Vector2.One);
                DrawColoredPolygon([new Vector2(-30, 6) * u, new Vector2(26, 6) * u, new Vector2(34, 18) * u, new Vector2(-30, 18) * u], Pal.Red);
                DrawColoredPolygon([new Vector2(-16, -8) * u, new Vector2(10, -8) * u, new Vector2(22, 6) * u, new Vector2(-22, 6) * u], Pal.Ice);
                DrawCircle(new Vector2(-18, 22) * u, 8 * u, Pal.Ink, true, -1, true);
                DrawCircle(new Vector2(18, 22) * u, 8 * u, Pal.Ink, true, -1, true);
                DrawSetTransform(c, 0, Vector2.One);
                DrawArc(new Vector2(0, 6 * u), 150 * u, Mathf.DegToRad(-150), Mathf.DegToRad(-118), 12, Pal.Gold, 9 * u, true);
                DrawArc(new Vector2(0, 6 * u), 150 * u, Mathf.DegToRad(-62), Mathf.DegToRad(-30), 12, Pal.Gold, 9 * u, true);
                Arrow(new Vector2(150, 50) * u, new Vector2(150, -10) * u, Pal.Pine, 9 * u);
                Arrow(new Vector2(-150, -10) * u, new Vector2(-150, 50) * u, Pal.Red, 9 * u);
                break;
            }
            default: // PanFlick: phone seen from the side, flat, flicking up with a cube above
            {
                float ph = Mathf.PosMod(t, 1.6f) / 1.6f;
                float lift = ph < 0.25f ? Mathf.Sin(ph / 0.25f * Mathf.Pi) : 0;
                float cube = ph < 0.25f ? 0 : Mathf.Sin((ph - 0.25f) / 0.75f * Mathf.Pi);
                var pc = c + new Vector2(0, 52 * u - lift * 26 * u);
                Phone(pc, 240 * u, 30 * u, -lift * 0.16f, Vector2.One);
                DrawSetTransform(c, 0, Vector2.One);
                var cc = new Vector2(0, 16 * u - cube * 84 * u - lift * 26 * u);
                DrawSetTransform(c + cc, cube * Mathf.Pi, Vector2.One);
                var sb = new StyleBoxFlat { BgColor = new Color("C96A4A"), BorderColor = Pal.Ink, AntiAliasing = true };
                sb.SetBorderWidthAll(5);
                sb.SetCornerRadiusAll((int)(8 * u));
                DrawStyleBox(sb, new Rect2(-24 * u, -24 * u, 48 * u, 48 * u));
                DrawLine(new Vector2(-12, -8) * u, new Vector2(12, -8) * u, new Color("6E2F1E"), 4 * u, true);
                DrawLine(new Vector2(-12, 6) * u, new Vector2(12, 6) * u, new Color("6E2F1E"), 4 * u, true);
                DrawSetTransform(c, 0, Vector2.One);
                Arrow(new Vector2(-150, 40) * u, new Vector2(-150, -40) * u, Pal.Gold, 9 * u);
                Arrow(new Vector2(150, 40) * u, new Vector2(150, -40) * u, Pal.Gold, 9 * u);
                break;
            }
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
